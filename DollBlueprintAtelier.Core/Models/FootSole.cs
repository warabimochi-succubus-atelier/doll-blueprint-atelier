namespace DollBlueprintAtelier.Models;

/// <summary>
/// The underside of the foot (SPEC 6.3, 11.1 D9): the curved sole line of the side view and the sole outline seen from
/// below. Both are stored as fractions of the foot's length and width, so they stretch with the front and side views.
/// </summary>
public sealed class FootSole
{
    /// <summary>
    /// Interior points of the side-view sole line, ordered from the heel end to the toe end. The two ends are the
    /// bottom ends of the side-view contours and are not stored.
    /// </summary>
    public List<SoleProfilePoint> Profile { get; set; } = new();

    /// <summary>Points of the closed sole outline seen from below, in order around it.</summary>
    public List<ShapePoint> Outline { get; set; } = new();

    public bool IsEmpty => Outline.Count < 3;
}

/// <summary>
/// The palm shape (SPEC 6.3, D11): a mitten outline (four fingers together, the thumb apart) stored as fractions, so it
/// stretches with the hand. U runs from the wrist (0) to the fingertips (1); S across the hand, positive toward the
/// thumb (the side view's front), 1 = the side view's widest front side, −1 = its widest back side.
/// </summary>
public sealed class PalmShape
{
    public List<ShapePoint> Outline { get; set; } = new();

    public bool IsEmpty => Outline.Count < 3;
}

/// <summary>A point of the side-view sole line.</summary>
/// <param name="U">Position between the heel end (0) and the toe end (1).</param>
/// <param name="Lift">Height above the sole line (y = 0), mm, never below it.</param>
public sealed class SoleProfilePoint
{
    public double U { get; set; }
    public double Lift { get; set; }

    public SoleProfilePoint() { }
    public SoleProfilePoint(double u, double lift) { U = u; Lift = lift; }
}

/// <summary>A point of a shape stored as fractions of a frame: the sole outline (D9) or the palm shape (D11).</summary>
/// <param name="U">Along the foot: 0 = back of the heel, 1 = tip of the toe (from the side view).</param>
/// <param name="S">Across the foot: 0 = on the center line, 1 = as far out as the front view's outer side, −1 = as far in as its inner side.</param>
public sealed class ShapePoint
{
    public double U { get; set; }
    public double S { get; set; }

    public ShapePoint() { }
    public ShapePoint(double u, double s) { U = u; S = s; }
}
