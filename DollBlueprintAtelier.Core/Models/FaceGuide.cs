namespace DollBlueprintAtelier.Models;

/// <summary>
/// Guides on the head for placing the face (SPEC 6.3, 11.1 D20): the jaw line, which the head's outline does not show
/// because the head includes the neck, and the mouth. Like the placeholder eyes they are not cut lines; they print
/// as thin guides.
/// </summary>
public sealed class FaceGuide
{
    /// <summary>
    /// Front view: the jaw grows out of this control point of the head's front outline (the cheek), so it moves with
    /// it. Index into the points of <c>head.front.outer</c>.
    /// </summary>
    public int JawFrontFrom { get; set; }

    /// <summary>
    /// Front view: the jaw's own points after the outline point, down to the chin on the center line (the last point,
    /// its x always 0). The other side is the mirror.
    /// </summary>
    public List<GuidePoint> JawFront { get; set; } = new();

    /// <summary>Side view: the jaw grows out of this control point of the head's profile (<c>head.side.front</c>, the chin).</summary>
    public int JawSideFrom { get; set; }

    /// <summary>Side view: the jaw's own points after the profile point, back to under the ear.</summary>
    public List<GuidePoint> JawSide { get; set; } = new();

    /// <summary>Height of the mouth: 0 = the chin line, 1 = the crown.</summary>
    public double MouthT { get; set; }
    /// <summary>Front view: width of the mouth, mm.</summary>
    public double MouthWidth { get; set; }
    /// <summary>Side view: the mouth's distance in front of the neck joint center, mm.</summary>
    public double MouthZ { get; set; }
}

/// <summary>A point of a face guide.</summary>
public sealed class GuidePoint
{
    /// <summary>Height: 0 = the chin line, 1 = the crown (below the chin line it is negative).</summary>
    public double T { get; set; }
    /// <summary>Front view: mm from the body's center line. Side view: mm in front of the neck joint center.</summary>
    public double X { get; set; }

    public GuidePoint() { }
    public GuidePoint(double t, double x) { T = t; X = x; }
}

/// <summary>
/// The ear guide (SPEC 6.3, 11.1 D22): placed in the side view (where the ear's shape shows); the front view shows it
/// as small bumps on both sides of the head's outline at the same heights. Not a cut line; printed as a thin guide.
/// </summary>
public sealed class EarGuide
{
    /// <summary>Height of the ear's center: 0 = the chin line, 1 = the crown.</summary>
    public double T { get; set; }
    /// <summary>Side view: the ear's center in front of the neck joint center, mm (behind it is negative).</summary>
    public double Z { get; set; }
    /// <summary>Height of the ear (top to lobe), mm.</summary>
    public double Height { get; set; }
}

/// <summary>
/// The eyebrow guide (SPEC 6.3, 11.1 D23): placed in the front view (the doll's left one edited, the other mirrored);
/// the side view shows it above the eye at the same height. Not a cut line; printed as a thin guide.
/// </summary>
public sealed class BrowGuide
{
    /// <summary>Height of the eyebrow's middle: 0 = the chin line, 1 = the crown.</summary>
    public double T { get; set; }
    /// <summary>Front view: the eyebrow's middle from the body's center line, mm.</summary>
    public double X { get; set; }
    /// <summary>Length of the eyebrow (inner end to tail), mm.</summary>
    public double Width { get; set; }
    /// <summary>How much higher the tail is than the inner end, mm (lower is negative).</summary>
    public double Tilt { get; set; }
}
