using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier;

/// <summary>
/// Choosing how a draft photo is used (SPEC 5.1): which view, its orientation, and the four corners and real size of a
/// rectangle on the paper for straightening a photo taken at an angle.
/// </summary>
public partial class UnderlayImportWindow : Window
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private readonly EmbeddedImage _image;
    private int _rotation;

    public UnderlayImportWindow(EmbeddedImage image)
    {
        InitializeComponent();
        _image = image;
        FileNameText.Text = $"{image.FileName}（{image.PixelWidth} × {image.PixelHeight} px）";
        RectPresetBox.SelectedIndex = 0;
        Picker.CornersChanged += (_, _) => { MessageText.Text = ""; PreviewImage.Source = null; };
        SpacePanKey.Attach(this, Picker, held => Picker.PanKeyHeld = held);
        ShowRotated();
    }

    /// <summary>Settings for the new draft (corners and size when straightening); set when the dialog returns true.</summary>
    public Underlay? Result { get; private set; }

    public IReadOnlyList<ViewKind> Views =>
        BothRadio.IsChecked == true ? new[] { ViewKind.Front, ViewKind.Side }
        : SideRadio.IsChecked == true ? new[] { ViewKind.Side }
        : new[] { ViewKind.Front };

    private void ShowRotated()
    {
        var u = new Underlay { Rotation = _rotation };
        Picker.SetImage(UnderlayImages.Plane(_image, u));
        Picker.ClearCorners();
        PreviewImage.Source = null;
    }

    private void RotateLeft_Click(object sender, RoutedEventArgs e) { _rotation = (_rotation + 3) % 4; ShowRotated(); }
    private void RotateRight_Click(object sender, RoutedEventArgs e) { _rotation = (_rotation + 1) % 4; ShowRotated(); }
    private void ResetCorners_Click(object sender, RoutedEventArgs e) => Picker.ClearCorners();

    private void RectifyCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (RectifyPanel is null) return;
        bool on = RectifyCheck.IsChecked == true;
        RectifyPanel.IsEnabled = on;
        Picker.PickingEnabled = on;
        MessageText.Text = "";
    }

    private void RectPresetBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RectPresetBox.SelectedItem is not ComboBoxItem { Tag: string tag } || tag == "custom") return;
        var parts = tag.Split(',');
        RectWidthBox.Text = parts[0];
        RectHeightBox.Text = parts[1];
    }

    /// <summary>The draft settings from the inputs, or null with a message shown.</summary>
    private Underlay? Build()
    {
        var u = new Underlay { Rotation = _rotation };
        if (RectifyCheck.IsChecked != true) return u;

        if (Picker.Corners.Count < 4)
        {
            MessageText.Text = $"角をあと {4 - Picker.Corners.Count} つクリックしてください（左上→右上→右下→左下）。";
            return null;
        }
        if (!double.TryParse(RectWidthBox.Text, NumberStyles.Float, Inv, out double w) || w <= 0 ||
            !double.TryParse(RectHeightBox.Text, NumberStyles.Float, Inv, out double h) || h <= 0)
        {
            MessageText.Text = "長方形の幅と高さを mm の数値で入力してください。";
            return null;
        }
        try
        {
            Homography.EnsureConvexQuad(Picker.Corners);
        }
        catch (ArgumentException ex)
        {
            MessageText.Text = ex.Message;
            return null;
        }
        u.Corners = Picker.Corners.ToList();
        u.RectWidthMm = w;
        u.RectHeightMm = h;
        return u;
    }

    private void Preview_Click(object sender, RoutedEventArgs e)
    {
        var u = Build();
        if (u is null || !u.IsRectified) return;
        PreviewImage.Source = UnderlayImages.Plane(_image, u);
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        var u = Build();
        if (u is null) return;
        Result = u;
        DialogResult = true;
    }
}
