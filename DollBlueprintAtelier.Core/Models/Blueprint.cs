using System.Text.Json;
using System.Text.Json.Serialization;

namespace DollBlueprintAtelier.Models;

/// <summary>
/// One doll design (SPEC 4.1). All lengths are millimetres; y is measured upward from the sole (y = 0).
/// Mutable on purpose: the editor changes it in place and keeps undo snapshots as JSON.
/// </summary>
public sealed class Blueprint
{
    public const string FormatName = "doll-blueprint-atelier";
    public const int CurrentSchemaVersion = 1;

    public string Format { get; set; } = FormatName;
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public string Unit { get; set; } = "mm";

    public BlueprintMeta Meta { get; set; } = new();
    public DesignParams Params { get; set; } = new();

    /// <summary>Height (y, mm) of every reference line.</summary>
    public Dictionary<LandmarkId, double> Landmarks { get; set; } = new();

    public Dictionary<JointId, Joint> Joints { get; set; } = new();

    /// <summary>Contours by id, e.g. "thigh.front.outer" (see <see cref="Parts.PartCatalog"/>).</summary>
    public Dictionary<string, Contour> Contours { get; set; } = new();

    /// <summary>The underside of the foot: curved side-view sole and the sole outline (SPEC 6.3, D9).</summary>
    public FootSole FootSole { get; set; } = new();

    /// <summary>The palm shape (SPEC 6.3, D11).</summary>
    public PalmShape Palm { get; set; } = new();

    /// <summary>Placeholder eyes for placing them (SPEC 6.3, D16). Null in files saved before they existed.</summary>
    public EyeGuide? Eye { get; set; }

    /// <summary>Jaw line and mouth guides on the head (SPEC 6.3, D20). Null in files saved before they existed.</summary>
    public FaceGuide? Face { get; set; }

    /// <summary>The ear guide (SPEC 6.3, D22). Null in files saved before it existed.</summary>
    public EarGuide? Ear { get; set; }

    /// <summary>The eyebrow guide (SPEC 6.3, D23). Null in files saved before it existed.</summary>
    public BrowGuide? Brow { get; set; }

    public PrintSettings Print { get; set; } = new();

    /// <summary>Paper drafts behind the views (SPEC 5.1), at most one per view.</summary>
    public Dictionary<ViewKind, Underlay> Underlays { get; set; } = new();

    /// <summary>Images embedded in the file, by id. Kept last so the readable part of the JSON comes first.</summary>
    public Dictionary<string, EmbeddedImage> Images { get; set; } = new();

    /// <summary>Keys this version does not know; kept so a newer file is not damaged by saving it here.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Extra { get; set; }

    public double Y(LandmarkId id) => Landmarks.TryGetValue(id, out double y) ? y : 0;
}

public sealed class BlueprintMeta
{
    public string Name { get; set; } = "無題";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.Now;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.Now;
}

public sealed class DesignParams
{
    /// <summary>Total height, crown to sole, mm.</summary>
    public double TotalHeight { get; set; } = 420;
    public double HeadsTall { get; set; } = 6.5;
}

/// <summary>A ball joint: a circle in both views (SPEC 4.3).</summary>
public sealed class Joint
{
    /// <summary>True when the joint exists on both sides (all but the neck).</summary>
    public bool Paired { get; set; }
    /// <summary>Reference line the joint height follows.</summary>
    public LandmarkId Landmark { get; set; }
    /// <summary>Height of the center above (+) or below (−) <see cref="Landmark"/>, mm.</summary>
    public double YOffset { get; set; }
    /// <summary>Center in the front view (distance from the body center line, edited half), mm.</summary>
    public double X { get; set; }
    /// <summary>Center in the side view, mm.</summary>
    public double Z { get; set; }
    public double Diameter { get; set; }
}

/// <summary>
/// A spline outline on one side of a part's axis (SPEC 4.4). The axis runs from the center of
/// <see cref="AxisFrom"/> to the center of <see cref="AxisTo"/>; each point's distance is measured from it.
/// </summary>
public sealed class Contour
{
    public ViewKind View { get; set; }
    public ContourSide Side { get; set; }
    public JointId AxisFrom { get; set; }
    public JointId AxisTo { get; set; }
    /// <summary>Control points ordered from the lower reference line upward (increasing height).</summary>
    public List<ControlPoint> Points { get; set; } = new();
}

/// <summary>
/// A spline control point whose height is tied to two reference lines (SPEC 4.4), so moving a line moves the point
/// in both views.
/// </summary>
public sealed class ControlPoint
{
    /// <summary>Lower reference line.</summary>
    public LandmarkId From { get; set; }
    /// <summary>Upper reference line.</summary>
    public LandmarkId To { get; set; }
    /// <summary>0 = at <see cref="From"/>, 1 = at <see cref="To"/>.</summary>
    public double T { get; set; }
    /// <summary>Distance from the part's axis, mm (always ≥ 0; the contour's side gives the direction).</summary>
    public double Offset { get; set; }

    public ControlPoint() { }

    public ControlPoint(LandmarkId from, LandmarkId to, double t, double offset)
    {
        From = from; To = to; T = t; Offset = offset;
    }

    public ControlPoint Clone() => new(From, To, T, Offset);
}

public enum PaperKind { A4, A3, Letter }

public enum PaperOrientation { Auto, Portrait, Landscape }

/// <summary>Limits shared by editing and reading a design.</summary>
public static class DesignLimits
{
    /// <summary>
    /// Largest absolute value (mm, or mm per pixel for a draft's scale) editing may put into the design: 100 m, far
    /// beyond any doll, and a tenth of what a design file may hold (<see cref="Services.BlueprintJson.MaxAbsNumber"/>),
    /// so whatever is typed, dragged or fitted still saves as a file the app can open again.
    /// </summary>
    public const double MaxValue = 100_000;

    public static double Clamp(double v) => double.IsNaN(v) ? 0 : Math.Clamp(v, -MaxValue, MaxValue);
}

public sealed class PrintSettings
{
    public PaperKind Paper { get; set; } = PaperKind.A4;
    public PaperOrientation Orientation { get; set; } = PaperOrientation.Auto;
    public double MarginMm { get; set; } = 10;
    public double OverlapMm { get; set; } = 10;

    /// <summary>Range kept for <see cref="MarginMm"/> and <see cref="OverlapMm"/> (the app has no box for them; a file may).</summary>
    public const double MaxMarginMm = 30, MaxOverlapMm = 30;

    /// <summary>
    /// Puts values a file from elsewhere may hold back into range: a negative glue strip would leave gaps between
    /// tiled pages, a paper size number the app does not know would fail only when printing.
    /// </summary>
    public void Normalize()
    {
        if (!Enum.IsDefined(Paper)) Paper = PaperKind.A4;
        if (!Enum.IsDefined(Orientation)) Orientation = PaperOrientation.Auto;
        MarginMm = Math.Clamp(MarginMm, 0, MaxMarginMm);
        OverlapMm = Math.Clamp(OverlapMm, 0, MaxOverlapMm);
    }
}
