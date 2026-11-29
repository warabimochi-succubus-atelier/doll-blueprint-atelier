using DollBlueprintAtelier.Geometry;

namespace DollBlueprintAtelier.Models;

/// <summary>An image embedded in the design file (SPEC 5.1), referenced by id from <see cref="Underlay"/>.</summary>
public sealed class EmbeddedImage
{
    public string FileName { get; set; } = "";
    /// <summary>"image/jpeg" or "image/png".</summary>
    public string MediaType { get; set; } = "image/jpeg";
    public int PixelWidth { get; set; }
    public int PixelHeight { get; set; }
    /// <summary>The encoded image, Base64.</summary>
    public string Data { get; set; } = "";
}

/// <summary>
/// A paper draft shown behind one view for tracing (SPEC 5.1). The image is first straightened onto a "plane"
/// (top-left origin, y down): with <see cref="Corners"/> the plane is the rectangle of
/// <see cref="RectWidthMm"/> × <see cref="RectHeightMm"/> in mm; without them it is the image itself in pixels.
/// The plane is then placed in the view by <see cref="Scale"/>, <see cref="OffsetX"/> / <see cref="OffsetY"/> and
/// <see cref="FlipX"/>.
/// </summary>
public sealed class Underlay
{
    public string ImageId { get; set; } = "";

    /// <summary>
    /// Pixel positions (in the image after <see cref="Rotation"/>) of the rectangle's corners in the order top-left,
    /// top-right, bottom-right, bottom-left; null when the image is used as it is (scans).
    /// </summary>
    public List<Vec2>? Corners { get; set; }
    public double RectWidthMm { get; set; }
    public double RectHeightMm { get; set; }

    /// <summary>Quarter turns clockwise applied to the image before anything else (0–3).</summary>
    public int Rotation { get; set; }

    /// <summary>View millimetres per plane unit (1 when the plane is already in mm and drawn at actual size).</summary>
    public double Scale { get; set; } = 1;
    /// <summary>View position (x or z, mm) of the plane's top-left corner.</summary>
    public double OffsetX { get; set; }
    /// <summary>View height (y up, mm) of the plane's top-left corner.</summary>
    public double OffsetY { get; set; }
    public bool FlipX { get; set; }

    public double Opacity { get; set; } = 0.5;
    public bool Visible { get; set; } = true;

    public bool IsRectified => Corners is { Count: 4 } && RectWidthMm > 0 && RectHeightMm > 0;

    public Underlay Clone() => new()
    {
        ImageId = ImageId,
        Corners = Corners?.ToList(),
        RectWidthMm = RectWidthMm,
        RectHeightMm = RectHeightMm,
        Rotation = Rotation,
        Scale = Scale,
        OffsetX = OffsetX,
        OffsetY = OffsetY,
        FlipX = FlipX,
        Opacity = Opacity,
        Visible = Visible,
    };
}
