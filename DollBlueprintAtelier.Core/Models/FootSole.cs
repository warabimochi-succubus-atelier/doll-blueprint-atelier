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
/// The palm shape (SPEC 6.3, D11, D12, D13): six palm points and five fingers, stored as fractions so the shape stretches
/// with the hand. U runs from the wrist (0) to the fingertips (1); S across the hand, positive toward the thumb (the
/// side view's front), 1 = the side view's widest front side, −1 = its widest back side.
/// </summary>
public sealed class PalmShape
{
    public static readonly string[] FingerOrder = { "little", "ring", "middle", "index", "thumb" };

    /// <summary>Wrist, thumb side.</summary>
    public ShapePoint WristThumb { get; set; } = new();
    /// <summary>Wrist, little-finger side.</summary>
    public ShapePoint WristLittle { get; set; } = new();
    /// <summary>The palm's little-finger edge, between the wrist and the little finger.</summary>
    public ShapePoint LittleEdge { get; set; } = new();
    /// <summary>The web between the index finger and the thumb.</summary>
    public ShapePoint Web { get; set; } = new();
    /// <summary>
    /// The heel of the hand on the little-finger side (小指球), between the wrist and <see cref="LittleEdge"/> (D13).
    /// Files saved before it existed read it as (0, 0) and get the default.
    /// </summary>
    public ShapePoint Hypothenar { get; set; } = new();
    /// <summary>The ball of the thumb (母指球), between the thumb and the wrist (D13). Missing in older files as above.</summary>
    public ShapePoint Thenar { get; set; } = new();

    /// <summary>The five fingers from the little finger to the thumb (<see cref="FingerOrder"/>).</summary>
    public List<Finger> Fingers { get; set; } = new();

    public bool IsEmpty => Fingers.Count != FingerOrder.Length;

    /// <summary>The palm points in order around the outline (the editor's handle order).</summary>
    public IEnumerable<ShapePoint> PalmPoints => new[] { WristLittle, Hypothenar, LittleEdge, Web, Thenar, WristThumb };
}

/// <summary>
/// A finger of the palm shape (SPEC 6.3, D12, D13): a base point and a chain of phalanges from the base to the tip
/// (the thumb has 2, the other fingers 3), so the finger can bend at its knuckles.
/// </summary>
public sealed class Finger
{
    public string Id { get; set; } = "";
    /// <summary>Base center along the hand (0 wrist, 1 fingertips).</summary>
    public double U { get; set; }
    /// <summary>Base center across the hand (as <see cref="PalmShape"/>).</summary>
    public double S { get; set; }
    /// <summary>Width as a fraction of the hand's width (side view, front + back).</summary>
    public double Width { get; set; }
    /// <summary>The phalanges from the base to the tip.</summary>
    public List<Phalanx> Phalanges { get; set; } = new();

    /// <summary>Whole length (base to tip) as a fraction of the hand's length.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public double TotalLength => Phalanges.Sum(p => p.Length);

    /// <summary>Phalanges per finger: 2 for the thumb, 3 for the others.</summary>
    public static int PhalanxCount(string id) => id == "thumb" ? 2 : 3;

    /// <summary>How a straight finger's length is split among its phalanges, base first.</summary>
    public static double[] PhalanxRatios(string id) => id == "thumb" ? new[] { 0.55, 0.45 } : new[] { 0.45, 0.30, 0.25 };

    /// <summary>Earlier files (D12): one straight segment of this length (fraction of the hand's length). Read only, for migration.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Length { get; set; }
    /// <summary>Earlier files (D12): the straight finger's direction in degrees. Read only, for migration.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public double? Angle { get; set; }

    /// <summary>Splits a straight finger of <paramref name="length"/> pointing at <paramref name="angle"/> into phalanges.</summary>
    public void SetStraight(double length, double angle)
    {
        var ratios = PhalanxRatios(Id);
        Phalanges = ratios.Select((r, i) => new Phalanx(length * r, i == 0 ? angle : 0)).ToList();
    }

    /// <summary>Upgrades a finger saved before the knuckles existed (D12 → D13). Returns whether it changed.</summary>
    public bool Migrate()
    {
        bool changed = Length is not null || Angle is not null;
        if (Phalanges.Count != PhalanxCount(Id))
        {
            double length = Length ?? (TotalLength > 0 ? TotalLength : 0.35);
            double angle = Angle ?? (Phalanges.Count > 0 ? Phalanges[0].Bend : 0);
            SetStraight(length, angle);
            changed = true;
        }
        Length = null;
        Angle = null;
        return changed;
    }

    public static string Japanese(string id) => id switch
    {
        "thumb" => "親指",
        "index" => "人差し指",
        "middle" => "中指",
        "ring" => "薬指",
        "little" => "小指",
        _ => id,
    };
}

/// <summary>A phalanx of a finger (D13).</summary>
public sealed class Phalanx
{
    /// <summary>Length as a fraction of the hand's length (wrist to fingertips).</summary>
    public double Length { get; set; }
    /// <summary>
    /// Turn in degrees at the knuckle where this phalanx starts, positive toward the thumb side. For the first
    /// phalanx it is the finger's direction (0 = toward the fingertips); for the others, the bend relative to the
    /// previous phalanx.
    /// </summary>
    public double Bend { get; set; }

    public Phalanx() { }
    public Phalanx(double length, double bend) { Length = length; Bend = bend; }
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
