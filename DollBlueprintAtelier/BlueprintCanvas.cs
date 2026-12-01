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

    /// <summary>Zooms so <paramref name="b"/> (world mm) fills the canvas, e.g. a focused part (D19).</summary>
    public void FitTo(DollBlueprintAtelier.Geometry.RectMm b)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0 || b.Width <= 0 || b.Height <= 0) return;
        _scale = Math.Clamp(Math.Min(ActualWidth / b.Width, ActualHeight / b.Height) * 0.95, 0.2, 60);
        _offset = new Vector(
            ActualWidth / 2 - (b.X + b.Width / 2) * _scale,
            ActualHeight / 2 - (b.Y + b.Height / 2) * _scale);
        InvalidateVisual();
    }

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
                {
                    // A dot with a small ↔ across it: dragged sideways, it sets the joint's diameter
                    var fill = selected ? Brushes.OrangeRed : hover ? Brushes.SkyBlue : new SolidColorBrush(Color.FromRgb(190, 110, 40));
                    var arrows = new StreamGeometry();
                    using (var g = arrows.Open())
                    {
                        foreach (int s in new[] { -1, 1 })
                        {
                            g.BeginFigure(new Point(p.X + s * 10, p.Y), true, true);
                            g.LineTo(new Point(p.X + s * 6.5, p.Y - 3), true, false);
                            g.LineTo(new Point(p.X + s * 6.5, p.Y + 3), true, false);
                        }
                    }
                    dc.DrawLine(new Pen(fill, 1), new Point(p.X - 7, p.Y), new Point(p.X + 7, p.Y));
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

        // Scale bar so the zoom level is readable
        double barMm = _scale > 4 ? 10 : _scale > 1.2 ? 50 : 100;
        var bar0 = new Point(16, ActualHeight - 16);
        var pen = new Pen(Brushes.Black, 1.5);
        dc.DrawLine(pen, bar0, bar0 + new Vector(barMm * _scale, 0));
        dc.DrawLine(pen, bar0, bar0 + new Vector(0, -5));
        dc.DrawLine(pen, bar0 + new Vector(barMm * _scale, 0), bar0 + new Vector(barMm * _scale, -5));
        DrawText(dc, $"{barMm:0} mm（画面上の目安）", bar0 + new Vector(barMm * _scale + 6, 4), 11, Brushes.Black, TextAlignment.Left);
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
        System.Windows.Media.Imaging.BitmapSource bmp;
        try
        {
            bmp = UnderlayImages.CachedPlane(image, v.Underlay);
        }
        catch (Exception ex) when (ex is NotSupportedException or ArgumentException or FormatException or InvalidOperationException)
        {
            return; // a broken image must not stop the editor from drawing
        }
        var tl = ToScreen(new Vec2(v.WorldRect.X, v.WorldRect.Y));
        var br = ToScreen(new Vec2(v.WorldRect.Right, v.WorldRect.Bottom));
        var rect = new Rect(tl, br);
        var c1 = ToScreen(new Vec2(v.Clip.X, v.Clip.Y));
        var c2 = ToScreen(new Vec2(v.Clip.Right, v.Clip.Bottom));
        dc.PushClip(new RectangleGeometry(Rect.Intersect(new Rect(c1, c2), new Rect(0, 0, ActualWidth, ActualHeight)) is { IsEmpty: false } clip ? clip : new Rect()));
        dc.PushOpacity(v.Opacity);
        if (v.FlipX) dc.PushTransform(new ScaleTransform(-1, 1, rect.X + rect.Width / 2, 0));
        dc.DrawImage(bmp, rect);
        if (v.FlipX) dc.Pop();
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

    private static bool Same(Handle? a, Handle? b) => a is not null && b is not null && EditorSession.SameItem(a, b);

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
        _session.BeginDrag(hit);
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
        var hover = Pick(pos);
        if (!Same(hover, _hover))
        {
            _hover = hover;
            Cursor = hover is null ? Cursors.Arrow : hover.Kind == HandleKind.Landmark ? Cursors.SizeNS : Cursors.Hand;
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
        if (_panStart is { } panFrom && e.ChangedButton is MouseButton.Right or MouseButton.Middle)
        {
            _panStart = null;
            ReleaseMouseCapture();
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
                    _session.SelectInRect(new DollBlueprintAtelier.Geometry.RectMm(Math.Min(a.X, c.X), Math.Min(a.Y, c.Y), Math.Abs(c.X - a.X), Math.Abs(c.Y - a.Y)), _boxAdd);
                }
            }
            InvalidateVisual();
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
        if (e.Key == Key.Escape && _session?.Fitting is not null)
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
            // focus, so text boxes keep their arrow keys. World y points down, like the screen.
            double step = (Keyboard.Modifiers & ModifierKeys.Control) != 0 ? EditorSession.NudgeSmallMm : EditorSession.NudgeMm;
            var delta = e.Key switch
            {
                Key.Left => new Vec2(-step, 0),
                Key.Right => new Vec2(step, 0),
                Key.Up => new Vec2(0, -step),
                _ => new Vec2(0, step),
            };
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
            _offset = new Vector(pos.X - world.X * _scale, pos.Y - world.Y * _scale);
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
