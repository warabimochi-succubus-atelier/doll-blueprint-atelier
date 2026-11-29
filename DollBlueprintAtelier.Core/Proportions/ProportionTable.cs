using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Proportions;

/// <summary>
/// Starting proportions (SPEC 4.5). These are this project's own rough values, worked out from the general
/// figure-drawing canon (body below the chin about 7 heads, crotch at half the height, and so on) and simplified for
/// a ball-jointed doll. They are not taken from anyone's blueprint. Tune them here after test prints.
/// </summary>
public static class ProportionTable
{
    /// <summary>Total heights of the scale presets, mm.</summary>
    public static readonly IReadOnlyDictionary<string, double> ScalePresets = new Dictionary<string, double>
    {
        ["1/3"] = 600,
        ["1/4"] = 420,
        ["1/6"] = 270,
    };

    /// <summary>
    /// Height of each reference line as a fraction of the chin height (sole = 0, chin = 1). The head (crown to chin)
    /// comes from the heads-tall value, so the body keeps its shape when the head size changes.
    /// </summary>
    public static readonly IReadOnlyDictionary<LandmarkId, double> BodyFractions = new Dictionary<LandmarkId, double>
    {
        [LandmarkId.Neck] = 0.975,
        [LandmarkId.Shoulder] = 0.94,
        [LandmarkId.Chest] = 0.86,
        [LandmarkId.Waist] = 0.72,
        [LandmarkId.Hip] = 0.60,
        [LandmarkId.Crotch] = 0.57,
        [LandmarkId.Knee] = 0.29,
        [LandmarkId.Ankle] = 0.045,
    };

    /// <summary>Joint as fractions of the total height: diameter, front x, side z, and the line it follows.</summary>
    public sealed record JointRatio(LandmarkId Landmark, double YOffset, double Diameter, double X, double Z, bool Paired);

    public static readonly IReadOnlyDictionary<JointId, JointRatio> Joints = new Dictionary<JointId, JointRatio>
    {
        [JointId.Neck] = new(LandmarkId.Neck, 0, 0.038, 0, 0, false),
        [JointId.Shoulder] = new(LandmarkId.Shoulder, -0.012, 0.045, 0.085, 0, true),
        [JointId.Elbow] = new(LandmarkId.Waist, 0, 0.032, 0.095, 0, true),
        [JointId.Wrist] = new(LandmarkId.Crotch, 0, 0.022, 0.10, 0, true),
        [JointId.Hip] = new(LandmarkId.Hip, 0, 0.065, 0.045, 0, true),
        [JointId.Knee] = new(LandmarkId.Knee, 0, 0.048, 0.032, 0.005, true),
        [JointId.Ankle] = new(LandmarkId.Ankle, 0, 0.030, 0.028, 0, true),
    };

    /// <summary>
    /// Thigh contour points from the knee (t = 0) up to the hip joint (t = 1): distance from the leg axis as a
    /// fraction of the total height.
    /// </summary>
    public static readonly IReadOnlyList<(double T, double FrontOuter, double FrontInner, double SideFront, double SideBack)> Thigh =
        new[]
        {
            (0.00, 0.027, 0.024, 0.028, 0.030),
            (0.25, 0.034, 0.029, 0.036, 0.032),
            (0.50, 0.042, 0.036, 0.046, 0.040),
            (0.75, 0.048, 0.040, 0.050, 0.046),
            (1.00, 0.050, 0.040, 0.048, 0.050),
        };

    /// <summary>Default gauge heights on the thigh (t from the knee): lower, middle, upper.</summary>
    public static readonly IReadOnlyList<(string Label, double T)> ThighSections = new[]
    {
        ("A", 0.75),
        ("B", 0.50),
        ("C", 0.25),
    };
}
