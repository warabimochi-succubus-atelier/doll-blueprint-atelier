using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DollBlueprintAtelier.Editing;
using Core = DollBlueprintAtelier.Drawing;
using Vec2 = DollBlueprintAtelier.Geometry.Vec2;

namespace DollBlueprintAtelier;

/// <summary>
/// Draws <see cref="EditorScene"/> and passes the mouse to <see cref="EditorSession"/> (SPEC 9.1: the editing logic
/// lives in Core). Left drag moves a handle, right / middle drag pans, the wheel zooms around the cursor.
/// </summary>
public sealed class BlueprintCanvas : FrameworkElement
{
    private const double HitTolerancePx = 9;
    private const double HandleRadiusPx = 4.5;

    private EditorSession? _session;
    private double _scale = 2; // px per mm
    private Vector _offset;    // screen position of world (0, 0)
    private Point? _panStart;
    private Vector _panOffsetStart;
    private bool _dragging;
    private Handle? _hover;

    public EditorSession? Session
    {
        get => _session;
        set
        {
            if (_session is not null) _session.Changed -= OnChanged;
            _session = value;
            if (_session is not null) _session.Changed += OnChanged;
            FitToView();
        }
    }

    public BlueprintCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
        SizeChanged += (_, e) =>
        {
            if (e.PreviousSize.Width == 0) FitToView(); else InvalidateVisual();
        };
    }

    private void OnChanged(object? sender, EventArgs e) => InvalidateVisual();

    public void FitToView()
    {
        if (_session is null || ActualWidth <= 0 || ActualHeight <= 0)
        {
            InvalidateVisual();
            return;
        }
        var b = _session.Scene.Bounds;
        _scale = Math.Min(ActualWidth / b.Width, ActualHeight / b.Height) * 0.95;
        _offset = new Vector(
            ActualWidth / 2 - (b.X + b.Width / 2) * _scale,
            ActualHeight / 2 - (b.Y + b.Height / 2) * _scale);
        InvalidateVisual();
    }

    private Point ToScreen(Vec2 p) => new(p.X * _scale + _offset.X, p.Y * _scale + _offset.Y);
    private Vec2 ToWorld(Point p) => new((p.X - _offset.X) / _scale, (p.Y - _offset.Y) / _scale);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_session is null) return;
        var scene = _session.Scene;

        DrawMmGrid(dc);
        foreach (var item in scene.Items) DrawItem(dc, item);

        foreach (var h in scene.Handles)
        {
            var p = ToScreen(h.Position);
            bool selected = Same(h, _session.Selected), hover = Same(h, _hover);
            switch (h.Kind)
            {
                case HandleKind.ControlPoint:
                    dc.DrawEllipse(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White,
                        new Pen(new SolidColorBrush(Color.FromRgb(30, 70, 160)), 1.5), p, HandleRadiusPx, HandleRadiusPx);
                    break;
                case HandleKind.Landmark:
                    var tri = new StreamGeometry();
                    using (var g = tri.Open())
                    {
                        g.BeginFigure(new Point(p.X, p.Y), true, true);
                        // Points left at the line's start, so it does not cover the label to its left
                        g.LineTo(new Point(p.X + 9, p.Y - 5), true, false);
                        g.LineTo(new Point(p.X + 9, p.Y + 5), true, false);
                    }
                    dc.DrawGeometry(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.Gray, null, tri);
                    if (selected || hover)
                        dc.DrawLine(new Pen(selected ? Brushes.OrangeRed : Brushes.SkyBlue, 1.5), p, new Point(ActualWidth, p.Y));
                    break;
                case HandleKind.JointCenter:
                    dc.DrawRectangle(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White,
                        new Pen(new SolidColorBrush(Color.FromRgb(190, 110, 40)), 1.2), new Rect(p.X - 3.5, p.Y - 3.5, 7, 7));
                    break;
                case HandleKind.JointDiameter:
                    dc.DrawEllipse(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : new SolidColorBrush(Color.FromRgb(190, 110, 40)),
                        null, p, 3, 3);
                    break;
                case HandleKind.Section:
                    dc.DrawRectangle(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : new SolidColorBrush(Color.FromRgb(40, 140, 90)),
                        null, new Rect(p.X - 3, p.Y - 3, 6, 6));
                    break;
            }
        }

        // Scale bar so the zoom level is readable
        double barMm = _scale > 4 ? 10 : _scale > 1.2 ? 50 : 100;
        var bar0 = new Point(16, ActualHeight - 16);
        var pen = new Pen(Brushes.Black, 1.5);
        dc.DrawLine(pen, bar0, bar0 + new Vector(barMm * _scale, 0));
        dc.DrawLine(pen, bar0, bar0 + new Vector(0, -5));
        dc.DrawLine(pen, bar0 + new Vector(barMm * _scale, 0), bar0 + new Vector(barMm * _scale, -5));
        DrawText(dc, $"{barMm:0} mm（画面上の目安）", bar0 + new Vector(barMm * _scale + 6, 4), 11, Brushes.Black, TextAlignment.Left);
    }

    /// <summary>Light 10 mm grid in world space (only when zoomed in enough to be useful).</summary>
    private void DrawMmGrid(DrawingContext dc)
    {
        if (_scale * 10 < 6) return;
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(238, 238, 238)), 1);
        pen.Freeze();
        var tl = ToWorld(new Point(0, 0));
        var br = ToWorld(new Point(ActualWidth, ActualHeight));
        for (double x = Math.Floor(tl.X / 10) * 10; x <= br.X; x += 10)
        {
            double sx = ToScreen(new Vec2(x, 0)).X;
            dc.DrawLine(pen, new Point(sx, 0), new Point(sx, ActualHeight));
        }
        for (double y = Math.Floor(tl.Y / 10) * 10; y <= br.Y; y += 10)
        {
            double sy = ToScreen(new Vec2(0, y)).Y;
            dc.DrawLine(pen, new Point(0, sy), new Point(ActualWidth, sy));
        }
    }

    private void DrawItem(DrawingContext dc, Core.DrawItem item)
    {
        switch (item)
        {
            case Core.PathItem p:
            {
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    bool open = false;
                    foreach (var s in p.Path.Segments)
                    {
                        switch (s.Kind)
                        {
                            case Core.SegmentKind.Move:
                                g.BeginFigure(ToScreen(s.P), p.Fill is not null, false);
                                open = true;
                                break;
                            case Core.SegmentKind.Line when open:
                                g.LineTo(ToScreen(s.P), true, false);
                                break;
                            case Core.SegmentKind.Cubic when open:
                                g.BezierTo(ToScreen(s.C1), ToScreen(s.C2), ToScreen(s.P), true, false);
                                break;
                            case Core.SegmentKind.Close when open:
                                g.LineTo(ToScreen(StartOfLastFigure(p.Path.Segments, s)), true, false);
                                break;
                        }
                    }
                }
                geo.Freeze();
                Pen? pen = null;
                if (p.Stroke is { } st)
                {
                    pen = new Pen(Brush(st.Color), st.Width);
                    if (st.Dash is { Count: > 0 } d) pen.DashStyle = new DashStyle(d.Select(v => v / st.Width), 0);
                }
                dc.DrawGeometry(p.Fill is { } f ? Brush(f) : null, pen, geo);
                break;
            }
            case Core.TextItem t:
                DrawText(dc, t.Text, ToScreen(t.Position), t.SizeMm, Brush(t.Color),
                    t.Anchor switch { Core.TextAnchor.Middle => TextAlignment.Center, Core.TextAnchor.End => TextAlignment.Right, _ => TextAlignment.Left },
                    t.Bold);
                break;
        }
    }

    private static Vec2 StartOfLastFigure(List<Core.PathSegment> segs, Core.PathSegment close)
    {
        int i = segs.IndexOf(close);
        for (; i >= 0; i--) if (segs[i].Kind == Core.SegmentKind.Move) return segs[i].P;
        return default;
    }

    private static void DrawText(DrawingContext dc, string text, Point baseline, double sizePx, Brush brush, TextAlignment align, bool bold = false)
    {
        var ft = new FormattedText(text, CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Yu Gothic UI, Meiryo UI, Segoe UI"), FontStyles.Normal, bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal),
            sizePx, brush, 1.0) { TextAlignment = align };
        dc.DrawText(ft, new Point(baseline.X, baseline.Y - ft.Baseline));
    }

    private static readonly Dictionary<Core.Rgb, SolidColorBrush> Brushes_ = new();

    private static SolidColorBrush Brush(Core.Rgb c)
    {
        if (!Brushes_.TryGetValue(c, out var b))
        {
            b = new SolidColorBrush(Color.FromRgb(c.R, c.G, c.B));
            b.Freeze();
            Brushes_[c] = b;
        }
        return b;
    }

    private static bool Same(Handle? a, Handle? b) => a is not null && b is not null &&
        a.Kind == b.Kind && a.ContourId == b.ContourId && a.Index == b.Index && a.Landmark == b.Landmark && a.Joint == b.Joint && a.View == b.View;

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var pos = e.GetPosition(this);
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        {
            _panStart = pos;
            _panOffsetStart = _offset;
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton != MouseButton.Left || _session is null) return;
        var hit = _session.HitTest(ToWorld(pos), HitTolerancePx / _scale);
        if (hit is null)
        {
            _session.Select(null);
            return;
        }
        _session.BeginDrag(hit);
        _session.Select(_session.Selected);
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (_panStart is { } start)
        {
            _offset = _panOffsetStart + (pos - start);
            InvalidateVisual();
            return;
        }
        if (_session is null) return;
        if (_dragging)
        {
            _session.DragTo(ToWorld(pos));
            return;
        }
        var hover = _session.HitTest(ToWorld(pos), HitTolerancePx / _scale);
        if (!Same(hover, _hover))
        {
            _hover = hover;
            Cursor = hover is null ? Cursors.Arrow : hover.Kind == HandleKind.Landmark || hover.Kind == HandleKind.Section ? Cursors.SizeNS : Cursors.Hand;
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panStart is not null && e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        {
            _panStart = null;
            ReleaseMouseCapture();
            return;
        }
        if (_dragging && e.ChangedButton == MouseButton.Left)
        {
            _dragging = false;
            _session?.EndDrag();
            ReleaseMouseCapture();
            DragCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Raised when a drag ends (used for autosave).</summary>
    public event EventHandler? DragCompleted;

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var pos = e.GetPosition(this);
        var world = ToWorld(pos);
        double factor = e.Delta > 0 ? 1.15 : 1 / 1.15;
        _scale = Math.Clamp(_scale * factor, 0.2, 60);
        _offset = new Vector(pos.X - world.X * _scale, pos.Y - world.Y * _scale);
        InvalidateVisual();
        e.Handled = true;
    }
}
