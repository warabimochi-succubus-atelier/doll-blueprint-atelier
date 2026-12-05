using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Vec2 = DollBlueprintAtelier.Geometry.Vec2;

namespace DollBlueprintAtelier;

/// <summary>
/// Shows a photo fitted to the control and lets the user click (then drag) the four corners of a rectangle, in image
/// pixel coordinates. Wheel zooms around the cursor and right / middle drag pans, for placing corners precisely.
/// </summary>
public sealed class CornerPicker : FrameworkElement
{
    private static readonly string[] Labels = { "左上", "右上", "右下", "左下" };
    private BitmapSource? _image;
    private readonly List<Vec2> _corners = new();
    private int _dragIndex = -1;
    private double _scale = 1;
    private Vector _offset;
    private Point? _panStart;
    private Vector _panOffsetStart;
    private bool _fitted;

    public CornerPicker()
    {
        ClipToBounds = true;
        Focusable = true;
        SizeChanged += (_, _) => { if (!_fitted) Fit(); };
    }

    public IReadOnlyList<Vec2> Corners => _corners;
    private bool _pickingEnabled = true;

    /// <summary>Whether corners are shown and can be placed; changing it redraws so the corners and hint appear or go.</summary>
    public bool PickingEnabled
    {
        get => _pickingEnabled;
        set
        {
            if (_pickingEnabled == value) return;
            _pickingEnabled = value;
            if (!value) { _dragIndex = -1; Cursor = Cursors.Arrow; }
            InvalidateVisual();
        }
    }
    public event EventHandler? CornersChanged;

    public void SetImage(BitmapSource image)
    {
        _image = image;
        _fitted = false;
        Fit();
    }

    public void ClearCorners()
    {
        _corners.Clear();
        CornersChanged?.Invoke(this, EventArgs.Empty);
        InvalidateVisual();
    }

    private void Fit()
    {
        if (_image is null || ActualWidth <= 0) { InvalidateVisual(); return; }
        _scale = Math.Min(ActualWidth / _image.PixelWidth, ActualHeight / _image.PixelHeight) * 0.96;
        _offset = new Vector((ActualWidth - _image.PixelWidth * _scale) / 2, (ActualHeight - _image.PixelHeight * _scale) / 2);
        _fitted = true;
        InvalidateVisual();
    }

    private Point ToScreen(Vec2 p) => new(p.X * _scale + _offset.X, p.Y * _scale + _offset.Y);
    private Vec2 ToImage(Point p) => new((p.X - _offset.X) / _scale, (p.Y - _offset.Y) / _scale);

    protected override void OnRender(DrawingContext dc)
    {
        // The dark preview background of Doll Iris Atelier (BgDark in App.xaml)
        dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x1E, 0x20, 0x26)), null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_image is null) return;
        dc.DrawImage(_image, new Rect(_offset.X, _offset.Y, _image.PixelWidth * _scale, _image.PixelHeight * _scale));
        if (!PickingEnabled) return;

        var line = new Pen(Brushes.DeepSkyBlue, 2);
        for (int i = 0; i + 1 < _corners.Count; i++) dc.DrawLine(line, ToScreen(_corners[i]), ToScreen(_corners[i + 1]));
        if (_corners.Count == 4) dc.DrawLine(line, ToScreen(_corners[3]), ToScreen(_corners[0]));
        for (int i = 0; i < _corners.Count; i++)
        {
            var p = ToScreen(_corners[i]);
            dc.DrawEllipse(Brushes.White, new Pen(Brushes.OrangeRed, 2), p, 6, 6);
            var ft = new FormattedText(Labels[i], CultureInfo.GetCultureInfo("ja-JP"), FlowDirection.LeftToRight,
                new Typeface("Yu Gothic UI"), 13, Brushes.White, 1.0);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(170, 0, 0, 0)), null, new Rect(p.X + 8, p.Y - 20, ft.Width + 6, ft.Height));
            dc.DrawText(ft, new Point(p.X + 11, p.Y - 20));
        }
        if (_corners.Count < 4)
        {
            var hint = new FormattedText($"次は「{Labels[_corners.Count]}」をクリック", CultureInfo.GetCultureInfo("ja-JP"),
                FlowDirection.LeftToRight, new Typeface("Yu Gothic UI"), 15, Brushes.White, 1.0);
            dc.DrawRectangle(new SolidColorBrush(Color.FromArgb(190, 0, 0, 0)), null, new Rect(8, 8, hint.Width + 12, hint.Height + 6));
            dc.DrawText(hint, new Point(14, 11));
        }
    }

    private bool _panKeyHeld;
    private MouseButton _panButton;

    private static void PanKeyChanged() { }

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
            return;
        }
        if (e.ChangedButton != MouseButton.Left || _image is null || !PickingEnabled) return;
        int near = Nearest(pos);
        if (near >= 0) _dragIndex = near;
        else if (_corners.Count < 4)
        {
            _corners.Add(Clamp(ToImage(pos)));
            _dragIndex = _corners.Count - 1;
            CornersChanged?.Invoke(this, EventArgs.Empty);
        }
        CaptureMouse();
        InvalidateVisual();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var pos = e.GetPosition(this);
        if (_panStart is { } s)
        {
            _offset = _panOffsetStart + (pos - s);
            InvalidateVisual();
            return;
        }
        if (_dragIndex >= 0)
        {
            _corners[_dragIndex] = Clamp(ToImage(pos));
            CornersChanged?.Invoke(this, EventArgs.Empty);
            InvalidateVisual();
            return;
        }
        Cursor = _panKeyHeld ? Cursors.SizeAll
            : PickingEnabled && (Nearest(pos) >= 0 || _corners.Count < 4) ? Cursors.Cross : Cursors.Arrow;
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        if (_panStart is not null && e.ChangedButton != _panButton) return;
        _panStart = null;
        _dragIndex = -1;
        ReleaseMouseCapture();
        if (_panKeyHeld) Cursor = Cursors.SizeAll;
    }

    /// <summary>
    /// The mouse was taken away mid-drag (Alt+Tab, another window): the mouse-up will never come, so the drag or pan
    /// ends here, or the corner / view would keep following the cursor with no button held.
    /// </summary>
    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        _panStart = null;
        _dragIndex = -1;
        Cursor = _panKeyHeld ? Cursors.SizeAll : Cursors.Arrow;
    }

    /// <summary>Same as the editor: wheel / two-finger swipe pans, Ctrl+wheel / pinch zooms.</summary>
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        var pos = e.GetPosition(this);
        if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            var img = ToImage(pos);
            _scale = Math.Clamp(_scale * Math.Pow(1.15, e.Delta / 120.0), 0.02, 20);
            _offset = new Vector(pos.X - img.X * _scale, pos.Y - img.Y * _scale);
        }
        else if ((Keyboard.Modifiers & ModifierKeys.Shift) != 0)
            _offset += new Vector(e.Delta * 0.5, 0);
        else
            _offset += new Vector(0, e.Delta * 0.5);
        InvalidateVisual();
        e.Handled = true;
    }

    private int Nearest(Point screen)
    {
        for (int i = 0; i < _corners.Count; i++)
            if ((ToScreen(_corners[i]) - screen).Length < 10) return i;
        return -1;
    }

    private Vec2 Clamp(Vec2 p) => _image is null ? p
        : new Vec2(Math.Clamp(p.X, 0, _image.PixelWidth), Math.Clamp(p.Y, 0, _image.PixelHeight));
}
