using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using DollBlueprintAtelier.Editing;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Underlays;
using Core = DollBlueprintAtelier.Drawing;
using Vec2 = DollBlueprintAtelier.Geometry.Vec2;

namespace DollBlueprintAtelier;

/// <summary>
/// Draws <see cref="EditorScene"/> and passes the mouse to <see cref="EditorSession"/> (SPEC 9.1: the editing logic
/// lives in Core). Left drag moves a handle, right / middle drag pans, a right click on a handle opens its menu, the
/// wheel zooms around the cursor.
/// </summary>
public sealed class BlueprintCanvas : FrameworkElement
{
    /// <summary>Reach of a click on a point when every point is drawn, and for telling a point from a line (double-click).</summary>
    private const double HitTolerancePx = 9;
    /// <summary>Reach when points are hidden: the nearest point within this lights up and a click picks it.</summary>
    private const double NearestTolerancePx = 16;
    private const double HandleRadiusPx = 4.5;
    private const double SmallHandleRadiusPx = 3;

    private EditorSession? _session;
    private double _scale = 2; // px per mm
    private Vector _offset;    // screen position of world (0, 0)
    private int _rotation;     // degrees clockwise on screen: 0, 90, 180 or 270
    private bool _mirror;      // left and right swapped on screen
    private Point? _panStart;
    private Vector _panOffsetStart;
    private bool _dragging;
    private Handle? _hover;
    private HandleDisplay _handleDisplay = HandleDisplay.Nearest;

    /// <summary>
    /// Which points are drawn (SPEC 5): by default only the one nearest the cursor and the selected ones, so the
    /// outlines stay clear; <see cref="HandleDisplay.All"/> draws every point as before.
    /// </summary>
    public HandleDisplay HandleDisplay
    {
        get => _handleDisplay;
        set
        {
            _handleDisplay = value;
            InvalidateVisual();
        }
    }

    private double PickTolerancePx => _handleDisplay == HandleDisplay.Nearest ? NearestTolerancePx : HitTolerancePx;

    private Handle? Pick(Point pos) => _session?.NearestHandle(ToWorld(pos), _scale, PickTolerancePx);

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

    /// <summary>
    /// Zooms so <paramref name="b"/> fills the canvas turned by <paramref name="rotation"/> degrees clockwise (0, 90,
    /// 180 or 270). Left / right mirroring (<see cref="Mirror"/>) is kept.
    /// </summary>
    public void FitTo(DollBlueprintAtelier.Geometry.RectMm b, int rotation)
    {
        _rotation = ((rotation % 360) + 360) % 360 / 90 * 90;
        if (ActualWidth <= 0 || ActualHeight <= 0 || b.Width <= 0 || b.Height <= 0)
        {
            InvalidateVisual();
            return;
        }
        bool sideways = _rotation is 90 or 270;
        double w = sideways ? b.Height : b.Width, h = sideways ? b.Width : b.Height;
        _scale = Math.Clamp(Math.Min(ActualWidth / w, ActualHeight / h) * 0.95, 0.2, 60);
        var c = Linear().Transform(new Point(b.X + b.Width / 2, b.Y + b.Height / 2));
        _offset = new Vector(ActualWidth / 2 - c.X, ActualHeight / 2 - c.Y);
        InvalidateVisual();
    }

    /// <summary>
    /// Zooms so <paramref name="b"/> (world mm) fills the canvas, e.g. a focused part (D19). Only the zoom changes: the
    /// view keeps how it is turned and mirrored.
    /// </summary>
    public void FitTo(DollBlueprintAtelier.Geometry.RectMm b) => FitTo(b, _rotation);

    /// <summary>Shows the whole design, keeping how the view is turned and mirrored.</summary>
    public void FitToView()
    {
        if (_session is null)
        {
            InvalidateVisual();
            return;
        }
        FitTo(_session.Scene.Bounds, _rotation);
    }

    /// <summary>How far the view is turned clockwise: 0, 90, 180 or 270 degrees.</summary>
    public int Rotation => _rotation;

    /// <summary>
    /// Turns the view by a quarter turn (<paramref name="clockwise"/> or back) around the middle of the canvas, e.g.
    /// to edit the palm (fingers hanging down: twice) or the sole (toes to the left: once clockwise) fingers up. Only
    /// the screen turns: the design and its printout stay as they are.
    /// </summary>
    public void Rotate(bool clockwise)
    {
        var center = new Point(ActualWidth / 2, ActualHeight / 2);
        var world = ToWorld(center);
        _rotation = (_rotation + (clockwise ? 90 : 270)) % 360;
        var c = Linear().Transform(new Point(world.X, world.Y));
        _offset = new Vector(center.X - c.X, center.Y - c.Y);
        InvalidateVisual();
    }

    /// <summary>
    /// Shows the design mirrored left to right, to judge its balance with fresh eyes, as with a drawing held up to a
    /// mirror. Only the screen is mirrored: the design, its printout and the text stay as they are.
    /// </summary>
    public bool Mirror
    {
        get => _mirror;
        set
        {
            if (_mirror == value) return;
            // Keep what is at the middle of the canvas in place
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            var world = ToWorld(center);
            _mirror = value;
            var c = Linear().Transform(new Point(world.X, world.Y));
            _offset = new Vector(center.X - c.X, center.Y - c.Y);
            InvalidateVisual();
        }
    }

    /// <summary>World mm → screen px without the pan: zoom, turn, then mirror on screen.</summary>
    private Matrix Linear()
    {
        var m = Matrix.Identity;
        m.Rotate(_rotation);
        if (_mirror) m.Scale(-1, 1);
        m.Scale(_scale, _scale);
        return m;
    }

    private Matrix WorldToScreen()
    {
        var m = Linear();
        m.Translate(_offset.X, _offset.Y);
        return m;
    }

    private Point ToScreen(Vec2 p) => WorldToScreen().Transform(new Point(p.X, p.Y));

    private Vec2 ToWorld(Point p)
    {
        var m = WorldToScreen();
        m.Invert();
        var w = m.Transform(p);
        return new Vec2(w.X, w.Y);
    }

    /// <summary>Unit vector on screen along world +x (the direction the reference lines run).</summary>
    private Vector ScreenX()
    {
        var v = Linear().Transform(new Vector(1, 0));
        v.Normalize();
        return v;
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_session is null) return;
        var scene = _session.Scene;

        DrawMmGrid(dc);
        foreach (var u in scene.Underlays) DrawUnderlay(dc, u);
        foreach (var item in scene.Items) DrawItem(dc, item);

        foreach (var h in _session.HandlesToDraw(_hover, _handleDisplay))
        {
            var p = ToScreen(h.Position);
            bool selected = _session.IsSelected(h), hover = Same(h, _hover);
            switch (h.Kind)
            {
                case HandleKind.ControlPoint:
                case HandleKind.SoleProfile:
                    dc.DrawEllipse(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White,
                        new Pen(new SolidColorBrush(Color.FromRgb(30, 70, 160)), 1.5), p, HandleRadiusPx, HandleRadiusPx);
                    break;
                case HandleKind.SoleOutline:
                case HandleKind.PalmPoint:
                    // The hand and sole outlines have many points close together: drawn smaller
                    dc.DrawEllipse(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White,
                        new Pen(new SolidColorBrush(Color.FromRgb(30, 70, 160)), 1.2), p, SmallHandleRadiusPx, SmallHandleRadiusPx);
                    break;
                case HandleKind.Landmark:
                {
                    // Points back along the line at its start, so it does not cover the label before it
                    var along = ScreenX();
                    var across = new Vector(-along.Y, along.X);
                    var tri = new StreamGeometry();
                    using (var g = tri.Open())
                    {
                        g.BeginFigure(p, true, true);
                        g.LineTo(p + along * 9 - across * 5, true, false);
                        g.LineTo(p + along * 9 + across * 5, true, false);
                    }
                    dc.DrawGeometry(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.Gray, null, tri);
                    if (selected || hover)
                        dc.DrawLine(new Pen(selected ? Brushes.OrangeRed : Brushes.SkyBlue, 1.5), p, p + along * (ActualWidth + ActualHeight));
                    break;
                }
                case HandleKind.JointCenter:
                    dc.DrawRectangle(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White,
                        new Pen(new SolidColorBrush(Color.FromRgb(190, 110, 40)), 1.2), new Rect(p.X - 3.5, p.Y - 3.5, 7, 7));
                    break;
                case HandleKind.JointDiameter:
                {
                    // A dot with a small ↔ across it: dragged sideways, it sets the joint's diameter
                    var fill = selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : new SolidColorBrush(Color.FromRgb(190, 110, 40));
                    var along = ScreenX();
                    var across = new Vector(-along.Y, along.X);
                    var arrows = new StreamGeometry();
                    using (var g = arrows.Open())
                    {
                        foreach (int s in new[] { -1, 1 })
                        {
                            g.BeginFigure(p + along * (s * 10), true, true);
                            g.LineTo(p + along * (s * 6.5) - across * 3, true, false);
                            g.LineTo(p + along * (s * 6.5) + across * 3, true, false);
                        }
                    }
                    dc.DrawLine(new Pen(fill, 1), p - along * 7, p + along * 7);
                    dc.DrawGeometry(fill, null, arrows);
                    dc.DrawEllipse(fill, new Pen(Brushes.White, 1), p, 3.5, 3.5);
                    break;
                }
                case HandleKind.JawPoint:
                    dc.DrawEllipse(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White,
                        new Pen(new SolidColorBrush(Color.FromRgb(90, 60, 130)), 1.3), p, SmallHandleRadiusPx, SmallHandleRadiusPx);
                    break;
                case HandleKind.EyeCenter:
                case HandleKind.MouthCenter:
                case HandleKind.EarCenter:
                case HandleKind.BrowCenter:
                {
                    var eyePen = new Pen(new SolidColorBrush(Color.FromRgb(90, 60, 130)), 1.5);
                    var fill = selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : Brushes.White;
                    var diamond = new StreamGeometry();
                    using (var g = diamond.Open())
                    {
                        g.BeginFigure(new Point(p.X, p.Y - 5), true, true);
                        g.LineTo(new Point(p.X + 5, p.Y), true, false);
                        g.LineTo(new Point(p.X, p.Y + 5), true, false);
                        g.LineTo(new Point(p.X - 5, p.Y), true, false);
                    }
                    dc.DrawGeometry(fill, eyePen, diamond);
                    break;
                }
                case HandleKind.EyeSize:
                case HandleKind.MouthSize:
                case HandleKind.EarSize:
                case HandleKind.BrowTail:
                    dc.DrawEllipse(selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : new SolidColorBrush(Color.FromRgb(90, 60, 130)),
                        null, p, 3, 3);
                    break;
            }
        }

        DrawFitPrompt(dc);
        DrawViewBadge(dc);

        // Scale bar so the zoom level is readable
        double barMm = _scale > 4 ? 10 : _scale > 1.2 ? 50 : 100;
        var bar0 = new Point(16, ActualHeight - 16);
        var pen = new Pen(Brushes.Black, 1.5);
        dc.DrawLine(pen, bar0, bar0 + new Vector(barMm * _scale, 0));
        dc.DrawLine(pen, bar0, bar0 + new Vector(0, -5));
        dc.DrawLine(pen, bar0 + new Vector(barMm * _scale, 0), bar0 + new Vector(barMm * _scale, -5));
        DrawText(dc, $"{barMm:0} mm", bar0 + new Vector(barMm * _scale + 6, 4), 11, Brushes.Black, TextAlignment.Left);
        if (_boxStart is { } bs)
        {
            var box = new Rect(bs, _boxEnd);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(30, 30, 110, 220)),
                new Pen(new SolidColorBrush(Color.FromRgb(30, 110, 220)), 1) { DashStyle = DashStyles.Dash }, box);
        }
    }

    /// <summary>A draft behind a view (SPEC 5.1), clipped to that view's half of the canvas.</summary>
    private void DrawUnderlay(DrawingContext dc, UnderlayView v)
    {
        if (_session is null || !_session.Blueprint.Images.TryGetValue(v.ImageId, out var image)) return;
        // A broken or oversized image must not stop the editor from drawing
        if (UnderlayImages.CachedPlane(image, v.Underlay) is not { } bmp) return;
        // Drawn in world mm through the view's matrix, so it turns and mirrors with the outlines
        var rect = new Rect(v.WorldRect.X, v.WorldRect.Y, v.WorldRect.Width, v.WorldRect.Height);
        dc.PushTransform(new MatrixTransform(WorldToScreen()));
        dc.PushClip(new RectangleGeometry(new Rect(v.Clip.X, v.Clip.Y, Math.Max(0, v.Clip.Width), Math.Max(0, v.Clip.Height))));
        dc.PushOpacity(v.Opacity);
        if (v.FlipX) dc.PushTransform(new ScaleTransform(-1, 1, rect.X + rect.Width / 2, 0));
        dc.DrawImage(bmp, rect);
        if (v.FlipX) dc.Pop();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    /// <summary>Markers for the points clicked so far and what to click next, while a draft is being fitted.</summary>
    private void DrawFitPrompt(DrawingContext dc)
    {
        if (_session?.Fitting is not { } f) return;
        var pen = new Pen(Brushes.Magenta, 1.5);
        foreach (var w in _session.FitPointsWorld())
        {
            var p = ToScreen(w);
            dc.DrawLine(pen, p + new Vector(-10, 0), p + new Vector(10, 0));
            dc.DrawLine(pen, p + new Vector(0, -10), p + new Vector(0, 10));
            dc.DrawEllipse(null, pen, p, 5, 5);
        }
        string view = f.View == ViewKind.Front ? "正面" : "側面";
        string what = (f.Fit, f.ViewPoints.Count) switch
        {
            (UnderlayFit.Sole, _) => "足裏（側面は足首の真下）",
            (UnderlayFit.CrownAndSole, 0) => "頭頂",
            (UnderlayFit.CrownAndSole, _) => "足裏（側面は足首の真下）",
            (UnderlayFit.Distance, 0) => $"{f.DistanceMm:0.#} mm の線の一方の端",
            _ => "もう一方の端",
        };
        var ft = new FormattedText($"{view}の下書き：{what}をクリック（Esc で中止）", CultureInfo.GetCultureInfo("ja-JP"),
            FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 15, Brushes.White, 1.0);
        dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(210, 150, 0, 120)), null, new Rect(10, 10, ft.Width + 16, ft.Height + 8));
        dc.DrawText(ft, new Point(18, 14));
    }

    /// <summary>Top right: says the view is mirrored or turned, so it is not taken for the normal one.</summary>
    private void DrawViewBadge(DrawingContext dc)
    {
        var parts = new List<string>();
        if (_rotation != 0) parts.Add(_rotation == 180 ? "半回転" : _rotation == 90 ? "右に 90° 回転" : "左に 90° 回転");
        if (_mirror) parts.Add("左右反転");
        if (parts.Count == 0) return;
        var ft = new FormattedText("表示：" + string.Join("・", parts), CultureInfo.GetCultureInfo("ja-JP"),
            FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 13, Brushes.White, 1.0);
        var box = new Rect(ActualWidth - ft.Width - 26, 10, ft.Width + 16, ft.Height + 8);
        dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(215, 30, 58, 95)), null, box, 4, 4);
        dc.DrawText(ft, new Point(box.X + 8, box.Y + 4));
    }

    /// <summary>Light 10 mm grid in world space (only when zoomed in enough to be useful).</summary>
    private void DrawMmGrid(DrawingContext dc)
    {
        if (_scale * 10 < 6) return;
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(238, 238, 238)), 1);
        pen.Freeze();
        // The canvas's corners in world mm (the view may be turned or mirrored, always by quarter turns)
        var a = ToWorld(new Point(0, 0));
        var b = ToWorld(new Point(ActualWidth, ActualHeight));
        double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
        for (double x = Math.Floor(x0 / 10) * 10; x <= x1; x += 10)
            dc.DrawLine(pen, ToScreen(new Vec2(x, y0)), ToScreen(new Vec2(x, y1)));
        for (double y = Math.Floor(y0 / 10) * 10; y <= y1; y += 10)
            dc.DrawLine(pen, ToScreen(new Vec2(x0, y)), ToScreen(new Vec2(x1, y)));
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
            {
                // Text is never turned or mirrored, so it stays readable; when the view runs right to left it is
                // aligned the other way, so it still sits on the same side of what it labels
                bool reversed = ScreenX().X < -0.5;
                DrawText(dc, t.Text, ToScreen(t.Position), t.SizeMm, Brush(t.Color),
                    t.Anchor switch
                    {
                        Core.TextAnchor.Middle => TextAlignment.Center,
                        Core.TextAnchor.End => reversed ? TextAlignment.Left : TextAlignment.Right,
                        _ => reversed ? TextAlignment.Right : TextAlignment.Left,
                    },
                    t.Bold);
                break;
            }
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

    /// <summary>Frozen brushes by color; shared by canvases that may draw on different threads (the tests do).</summary>
    private static readonly ConcurrentDictionary<Core.Rgb, SolidColorBrush> Brushes_ = new();

    private static SolidColorBrush Brush(Core.Rgb c) => Brushes_.GetOrAdd(c, static k =>
    {
        var b = new SolidColorBrush(Color.FromRgb(k.R, k.G, k.B));
        b.Freeze();
        return b;
    });

    private static bool Same(Handle? a, Handle? b) => a is not null && b is not null && EditorSession.SameItem(a, b);

    private bool _panKeyHeld;
    private MouseButton _panButton;

    /// <summary>A point lit up by the cursor goes dark while Space is held: a left click would not pick it.</summary>
    private void PanKeyChanged()
    {
        if (_panKeyHeld && _hover is not null)
        {
            _hover = null;
            InvalidateVisual();
        }
    }

    /// <summary>
    /// Space is held over the canvas: a left drag pans instead of picking, and the cursor says so (the four-way
    /// arrow; WPF has no open hand). Set by <see cref="SpacePanKey"/>.
    /// </summary>
    public bool PanKeyHeld
    {
        get => _panKeyHeld;
        set
        {
            _panKeyHeld = value;
            if (_panStart is null) Cursor = value ? Cursors.SizeAll : Cursors.Arrow;
            PanKeyChanged();
        }
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        Focus();
        var pos = e.GetPosition(this);
        // Right / middle drag pans; so does a left drag with Space held (SpacePanKey)
        if (e.ChangedButton is MouseButton.Right or MouseButton.Middle || (e.ChangedButton == MouseButton.Left && _panKeyHeld))
        {
            _panButton = e.ChangedButton;
            _panStart = pos;
            _panOffsetStart = _offset;
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (e.ChangedButton != MouseButton.Left || _session is null) return;
        if (_session.Fitting is not null)
        {
            string? error = _session.AddFitPoint(ToWorld(pos));
            if (error is not null) FitError?.Invoke(this, error);
            else if (_session.Fitting is null) DragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        var hit = Pick(pos);
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
        // Double-click on a curve (not on a point): add a point there. Judged with the small reach, so a curve can be
        // double-clicked close to a hidden point
        if (e.ClickCount == 2 && _session.NearestHandle(ToWorld(pos), _scale, HitTolerancePx) is null && !ctrl && !shift)
        {
            if (_session.InsertPointAt(ToWorld(pos), HitTolerancePx * 1.5 / _scale))
                DragCompleted?.Invoke(this, EventArgs.Empty);
            e.Handled = true;
            return;
        }
        // Ctrl / Shift + click on a point: add it to the selection or take it out
        if (hit is not null && (ctrl || shift))
        {
            _session.ToggleSelect(hit);
            e.Handled = true;
            return;
        }
        // Shift + drag elsewhere moves a draft
        if (shift && _session.BeginUnderlayMove(ToWorld(pos)))
        {
            _movingUnderlayFrom = ToWorld(pos);
            CaptureMouse();
            e.Handled = true;
            return;
        }
        if (hit is null)
        {
            // Drag on an empty spot: box select (Ctrl / Shift adds to the selection); a plain click clears it
            _boxStart = pos;
            _boxEnd = pos;
            _boxAdd = ctrl || shift;
            CaptureMouse();
            e.Handled = true;
            return;
        }
        // Grabbed where the cursor is: the point keeps its distance from the cursor (it may be up to the pick reach away)
        _session.BeginDrag(hit, ToWorld(pos));
        _dragging = true;
        CaptureMouse();
        e.Handled = true;
    }

    private Point? _boxStart;
    private Point _boxEnd;
    private bool _boxAdd;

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
        if (_movingUnderlayFrom is { } from)
        {
            var now = ToWorld(pos);
            _session.MoveUnderlayBy(now - from);
            _movingUnderlayFrom = now;
            return;
        }
        if (_session.Fitting is not null)
        {
            Cursor = Cursors.Cross;
            return;
        }
        if (_dragging)
        {
            _session.DragTo(ToWorld(pos));
            return;
        }
        if (_boxStart is not null)
        {
            _boxEnd = pos;
            InvalidateVisual();
            return;
        }
        if (_panKeyHeld)
        {
            // Ready to pan: no point lights up, as a left drag will not pick one
            Cursor = Cursors.SizeAll;
            return;
        }
        var hover = Pick(pos);
        if (!Same(hover, _hover))
        {
            _hover = hover;
            Cursor = hover is null ? Cursors.Arrow
                : hover.Kind == HandleKind.Landmark ? (Math.Abs(ScreenX().X) > 0.5 ? Cursors.SizeNS : Cursors.SizeWE)
                : Cursors.Hand;
            InvalidateVisual();
        }
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        // A hidden point lit up by the cursor goes away with it (not while dragging, when the mouse is captured)
        if (_hover is not null && !IsMouseCaptured)
        {
            _hover = null;
            InvalidateVisual();
        }
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panStart is { } panFrom && e.ChangedButton == _panButton)
        {
            _panStart = null;
            ReleaseMouseCapture();
            if (_panKeyHeld) Cursor = Cursors.SizeAll;
            // A right click without moving opens the menu of the point / joint under the cursor
            var pos = e.GetPosition(this);
            if (e.ChangedButton == MouseButton.Right && (pos - panFrom).Length < 3) ShowContextMenu(pos);
            return;
        }
        if (_movingUnderlayFrom is not null && e.ChangedButton == MouseButton.Left)
        {
            _movingUnderlayFrom = null;
            _session?.EndUnderlayMove();
            ReleaseMouseCapture();
            DragCompleted?.Invoke(this, EventArgs.Empty);
            return;
        }
        if (_boxStart is { } b0 && e.ChangedButton == MouseButton.Left)
        {
            _boxStart = null;
            ReleaseMouseCapture();
            if (_session is not null)
            {
                if (Math.Abs(_boxEnd.X - b0.X) < 3 && Math.Abs(_boxEnd.Y - b0.Y) < 3)
                {
                    if (!_boxAdd) _session.Select(null);
                }
                else
                {
                    var a = ToWorld(b0);
                    var c = ToWorld(_boxEnd);
                    // Still an upright box in world mm: the view only turns by quarter turns
                    _session.SelectInRect(new DollBlueprintAtelier.Geometry.RectMm(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Abs(c.X - a.X), Math.Abs(c.Y - a.Y)), _boxAdd);
                }
            }
            InvalidateVisual();
            return;
        }
        if (_dragging && e.ChangedButton == MouseButton.Left)
        {
            _dragging = false;
            // A click that only selected a point changed nothing: no autosave
            bool moved = _session?.DragMoved == true;
            _session?.EndDrag();
            ReleaseMouseCapture();
            if (moved) DragCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// The mouse was taken away mid-gesture (Alt+Tab, another window, a dialog): the mouse-up will never come, so the
    /// gesture ends here as if the button had been let go. Otherwise the point, the draft or the view would keep
    /// following the cursor with no button held. After a normal mouse-up the state is already cleared and this does
    /// nothing.
    /// </summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_panStart is not null)
        {
            _panStart = null;
            Cursor = _panKeyHeld ? Cursors.SizeAll : Cursors.Arrow;
        }
        if (_movingUnderlayFrom is not null)
        {
            _movingUnderlayFrom = null;
            _session?.EndUnderlayMove();
            DragCompleted?.Invoke(this, EventArgs.Empty);
        }
        if (_boxStart is not null)
        {
            _boxStart = null; // a box not finished selects nothing
            InvalidateVisual();
        }
        if (_dragging)
        {
            _dragging = false;
            bool moved = _session?.DragMoved == true;
            _session?.EndDrag();
            if (moved) DragCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Esc while a point or a draft is being dragged: it goes back to where the drag began and the drag ends (the
    /// button may still be held; moving the mouse then changes nothing). Returns false when nothing was being dragged.
    /// </summary>
    private bool CancelGesture()
    {
        if (_session is null) return false;
        if (_dragging)
        {
            _dragging = false;
            _session.CancelDrag();
        }
        else if (_movingUnderlayFrom is not null)
        {
            _movingUnderlayFrom = null;
            _session.CancelUnderlayMove();
        }
        else return false;
        ReleaseMouseCapture();
        Notice?.Invoke(this, "ドラッグを取り消しました。");
        return true;
    }

    /// <summary>
    /// Selects the handle under <paramref name="pos"/> and shows its actions (the panel's buttons, e.g. fitting a joint
    /// and a part's outline to each other) as a menu. Nothing happens when there is no handle or it has no actions.
    /// </summary>
    private void ShowContextMenu(Point pos)
    {
        if (_session is null || _session.Fitting is not null) return;
        var hit = Pick(pos);
        if (hit is null) return;
        if (!_session.IsSelected(hit) || _session.Selection.Count != 1) _session.Select(hit);
        var actions = _session.SelectedActions();
        if (actions.Count == 0) return;
        var menu = new System.Windows.Controls.ContextMenu { PlacementTarget = this };
        foreach (var a in actions)
        {
            var item = new System.Windows.Controls.MenuItem { Header = a.Label };
            item.Click += (_, _) =>
            {
                a.Run();
                DragCompleted?.Invoke(this, EventArgs.Empty);
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    /// <summary>Deletes the selected outline points; a message for any that must stay goes to <see cref="Notice"/>.</summary>
    public void DeleteSelected()
    {
        if (_session is null) return;
        int before = _session.Selection.Count;
        string? message = _session.DeleteSelected();
        if (message is not null) Notice?.Invoke(this, message);
        if (_session.Selection.Count != before) DragCompleted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Raised with a short message for the status line.</summary>
    public event EventHandler<string>? Notice;

    /// <summary>Raised when a drag or a draft fit ends (used for autosave).</summary>
    public event EventHandler? DragCompleted;

    /// <summary>Raised with a message when clicked points cannot fit a draft.</summary>
    public event EventHandler<string>? FitError;

    private Vec2? _movingUnderlayFrom;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && CancelGesture())
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _session?.Fitting is not null)
        {
            _session.CancelFit();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape && _session is not null)
        {
            _session.Select(null);
            e.Handled = true;
        }
        else if (e.Key is Key.Delete or Key.Back && _session is not null && !_dragging)
        {
            DeleteSelected();
            e.Handled = true;
        }
        else if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down && _session is not null && !_dragging &&
                 _session.Fitting is null && _session.Selection.Count > 0)
        {
            // Arrow keys move the selection: 1 mm, Ctrl 0.1 mm. The canvas only gets keys while it has
            // focus, so text boxes keep their arrow keys. They move it the way the arrow points on screen, also
            // when the view is turned or mirrored.
            double step = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? EditorSession.NudgeSmallMm : EditorSession.NudgeMm;
            var screen = e.Key switch
            {
                Key.Left => new Vector(-1, 0),
                Key.Right => new Vector(1, 0),
                Key.Up => new Vector(0, -1),
                _ => new Vector(0, 1),
            };
            var inverse = Linear();
            inverse.Invert();
            var w = inverse.Transform(screen);
            w.Normalize();
            var delta = new Vec2(Math.Round(w.X) * step, Math.Round(w.Y) * step);
            _nudged |= _session.NudgeSelected(delta, continuing: e.IsRepeat);
            e.Handled = true;
        }
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        // Save once the arrow key is let go, not on every repeat
        if (_nudged && e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            _nudged = false;
            DragCompleted?.Invoke(this, EventArgs.Empty);
        }
    }

    private bool _nudged;

    /// <summary>
    /// Wheel (a touchpad's two-finger swipe) pans; Shift+wheel pans sideways; Ctrl+wheel (a touchpad pinch, which
    /// Windows sends as Ctrl+wheel) zooms around the cursor (SPEC 5, 11.1 D10).
    /// </summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var pos = e.GetPosition(this);
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            var world = ToWorld(pos);
            // Small steps follow a pinch smoothly; a mouse notch (120) zooms by about 15 %
            double factor = Math.Pow(1.15, e.Delta / 120.0);
            _scale = Math.Clamp(_scale * factor, 0.2, 60);
            var c = Linear().Transform(new Point(world.X, world.Y));
            _offset = new Vector(pos.X - c.X, pos.Y - c.Y);
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            _offset += new Vector(e.Delta * WheelPanPixels, 0);
        else
            _offset += new Vector(0, e.Delta * WheelPanPixels);
        InvalidateVisual();
        e.Handled = true;
    }

    /// <summary>Screen pixels panned per wheel unit (a mouse notch of 120 moves 60 px).</summary>
    private const double WheelPanPixels = 0.5;

    private System.Windows.Interop.HwndSource? _hwnd;

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        Loaded -= HookHorizontalWheel;
        Loaded += HookHorizontalWheel;
    }

    /// <summary>
    /// WPF has no event for the horizontal wheel (WM_MOUSEHWHEEL), which a touchpad sends for a sideways two-finger
    /// swipe; listen for it on the window.
    /// </summary>
    private void HookHorizontalWheel(object? sender, RoutedEventArgs e)
    {
        if (_hwnd is not null) return;
        _hwnd = PresentationSource.FromVisual(this) as System.Windows.Interop.HwndSource;
        _hwnd?.AddHook(WndProc);
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_MOUSEHWHEEL = 0x020E;
        if (msg == WM_MOUSEHWHEEL && IsMouseOver)
        {
            int delta = (short)((wParam.ToInt64() >> 16) & 0xFFFF);
            _offset -= new Vector(delta * WheelPanPixels, 0);
            InvalidateVisual();
            handled = true;
        }
        return IntPtr.Zero;
    }
}
