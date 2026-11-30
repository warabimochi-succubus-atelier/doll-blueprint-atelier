namespace DollBlueprintAtelier.Models;

/// <summary>
/// Placeholder eyes for placing them (SPEC 6.3, 11.1 D16): a simple picture of an eye (white, iris, pupil) drawn on
/// the head in the front view (both eyes, the doll's left one edited and the other mirrored) and the side view. Not a
/// cut line; printed as a thin guide.
/// </summary>
public sealed class EyeGuide
{
    /// <summary>Height of the eye's center: 0 = the chin line, 1 = the crown. Moves with those lines.</summary>
    public double T { get; set; }
    /// <summary>Front view: distance of the eye's center from the body's center line, mm.</summary>
    public double X { get; set; }
    /// <summary>Side view: distance of the eye's center in front of the neck joint center, mm.</summary>
    public double Z { get; set; }
    /// <summary>Width of the eye (corner to corner), mm. The height and the iris follow from it.</summary>
    public double Width { get; set; }
}
