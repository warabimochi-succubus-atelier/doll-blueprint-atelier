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
        // Arm (D11): elbow near the waist, wrist near the crotch, hand about 0.135 of the chin height long
        [LandmarkId.Elbow] = 0.70,
        [LandmarkId.Wrist] = 0.55,
        [LandmarkId.Fingertip] = 0.415,
    };

    /// <summary>Joint as fractions of the total height: diameter, front x, side z, and the line it follows.</summary>
    public sealed record JointRatio(LandmarkId Landmark, double YOffset, double Diameter, double X, double Z, bool Paired);

    public static readonly IReadOnlyDictionary<JointId, JointRatio> Joints = new Dictionary<JointId, JointRatio>
    {
        [JointId.Neck] = new(LandmarkId.Neck, 0, 0.038, 0, 0, false),
        // Arm joints sit on the arm's reference lines, so the arm parts are cut at the joint centers (D11)
        [JointId.Shoulder] = new(LandmarkId.Shoulder, 0, 0.045, 0.085, 0, true),
        [JointId.Elbow] = new(LandmarkId.Elbow, 0, 0.032, 0.105, 0, true),
        [JointId.Wrist] = new(LandmarkId.Wrist, 0, 0.022, 0.11, 0, true),
        [JointId.Hip] = new(LandmarkId.Hip, 0, 0.065, 0.045, 0, true),
        [JointId.Knee] = new(LandmarkId.Knee, 0, 0.048, 0.032, 0.005, true),
        [JointId.Ankle] = new(LandmarkId.Ankle, 0, 0.030, 0.028, 0, true),
        [JointId.Waist] = new(LandmarkId.Waist, 0, 0.060, 0, 0, false),
    };

    /// <summary>One control point row: t from the part's bottom line, then distances from the axis.</summary>
    public readonly record struct ContourRow(double T, double FrontOuter, double FrontInner, double SideFront, double SideBack);

    /// <summary>
    /// Contour points of each part from its bottom line (t = 0) up to its top line (t = 1): distance from the part's
    /// axis as a fraction of the total height. Neighboring parts share the same width and depth at the joint between
    /// them, so the outlines meet.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<ContourRow>> Contours = new Dictionary<string, IReadOnlyList<ContourRow>>
    {
        // Chest: waist (t = 0) to neck joint (t = 1). Symmetric: the front value is the half width from the body's
        // center line (no inner contour). Bust around t = 0.55, shoulders around t = 0.87, then in to the neck.
        ["chest"] = new ContourRow[]
        {
            new(0.00, 0.064, 0, 0.045, 0.040),
            new(0.30, 0.070, 0, 0.050, 0.042),
            new(0.55, 0.078, 0, 0.064, 0.050),
            new(0.75, 0.083, 0, 0.058, 0.055),
            new(0.87, 0.080, 0, 0.042, 0.048),
            new(0.95, 0.040, 0, 0.028, 0.034),
            new(1.00, 0.020, 0, 0.020, 0.020),
        },
        // Hips: crotch (t = 0) to waist (t = 1). The leg openings run from the crotch up to the hip joints; the
        // buttocks are deepest at the back around t = 0.3.
        ["pelvis"] = new ContourRow[]
        {
            new(0.00, 0.012, 0, 0.020, 0.034),
            new(0.15, 0.050, 0, 0.038, 0.066),
            new(0.32, 0.082, 0, 0.046, 0.076),
            new(0.55, 0.084, 0, 0.050, 0.070),
            new(0.80, 0.073, 0, 0.048, 0.055),
            new(1.00, 0.064, 0, 0.045, 0.040),
        },
        // Upper arm: elbow (t = 0) to shoulder joint (t = 1)
        ["upperarm"] = new ContourRow[]
        {
            new(0.00, 0.017, 0.015, 0.016, 0.017),
            new(0.30, 0.019, 0.017, 0.018, 0.019),
            new(0.60, 0.022, 0.019, 0.020, 0.021),
            new(0.85, 0.024, 0.020, 0.022, 0.023),
            new(1.00, 0.022, 0.018, 0.022, 0.023),
        },
        // Forearm: wrist (t = 0) to elbow (t = 1); thickest a little below the elbow
        ["forearm"] = new ContourRow[]
        {
            new(0.00, 0.011, 0.010, 0.012, 0.011),
            new(0.40, 0.015, 0.013, 0.016, 0.015),
            new(0.75, 0.018, 0.016, 0.018, 0.018),
            new(1.00, 0.017, 0.015, 0.016, 0.017),
        },
        // Hand: fingertips (t = 0) to wrist (t = 1). Palm toward the body: the front view shows the thickness, the
        // side view the width (front = thumb side)
        ["hand"] = new ContourRow[]
        {
            new(0.00, 0.004, 0.004, 0.010, 0.010),
            new(0.30, 0.008, 0.008, 0.020, 0.019),
            new(0.60, 0.011, 0.010, 0.024, 0.020),
            new(0.85, 0.011, 0.010, 0.020, 0.016),
            new(1.00, 0.011, 0.010, 0.012, 0.011),
        },
        // Thigh: knee (t = 0) to hip joint (t = 1)
        ["thigh"] = new ContourRow[]
        {
            new(0.00, 0.027, 0.024, 0.028, 0.030),
            new(0.25, 0.034, 0.029, 0.036, 0.032),
            new(0.50, 0.042, 0.036, 0.046, 0.040),
            new(0.75, 0.048, 0.040, 0.050, 0.046),
            new(1.00, 0.050, 0.040, 0.048, 0.050),
        },
        // Shin: ankle (t = 0) to knee (t = 1). The calf is widest at the back, about 70 % of the way up.
        ["shin"] = new ContourRow[]
        {
            new(0.00, 0.016, 0.015, 0.017, 0.019),
            new(0.25, 0.019, 0.017, 0.017, 0.021),
            new(0.50, 0.024, 0.021, 0.019, 0.030),
            new(0.70, 0.027, 0.025, 0.022, 0.035),
            new(0.85, 0.027, 0.025, 0.024, 0.034),
            new(1.00, 0.027, 0.024, 0.028, 0.030),
        },
        // Foot: sole (t = 0) to ankle (t = 1). Side front runs from the sole under the toes, around the toe tip and
        // over the instep; side back from the sole under the heel around the heel. Measured from the ankle's plumb line.
        ["foot"] = new ContourRow[]
        {
            new(0.00, 0.034, 0.024, 0.104, 0.018),
            new(0.15, 0.036, 0.026, 0.117, 0.028),
            new(0.40, 0.032, 0.024, 0.094, 0.027),
            new(0.70, 0.024, 0.019, 0.050, 0.022),
            new(1.00, 0.016, 0.015, 0.018, 0.019),
        },
    };

    /// <summary>
    /// Side-view sole line between the heel end (u = 0) and the toe end (u = 1): lift above the sole line as a fraction
    /// of the total height. The heel and the ball of the foot stay on the floor; the arch rises between them.
    /// </summary>
    public static readonly IReadOnlyList<(double U, double Lift)> SoleProfile = new[]
    {
        (0.22, 0.0),
        (0.48, 0.009),
        (0.72, 0.0),
    };

    /// <summary>
    /// Sole outline seen from below, once around from the heel along the outer side to the toe and back along the inner
    /// side: u along the foot (0 heel, 1 toe tip), s across it (1 = widest outer side of the front view, −1 = widest
    /// inner side). Widest at the ball of the foot, narrow at the inner arch, the big toe furthest forward.
    /// </summary>
    public static readonly IReadOnlyList<(double U, double S)> SoleOutline = new[]
    {
        (0.00, 0.00),
        (0.06, 0.50),
        (0.30, 0.60),
        (0.68, 0.95),
        (0.86, 0.75),
        (0.97, 0.20),
        (1.00, -0.40),
        (0.93, -0.88),
        (0.72, -1.00),
        (0.48, -0.55),
        (0.20, -0.62),
        (0.05, -0.42),
    };

    /// <summary>
    /// Palm shape (D11), once around from the wrist: up the thumb side, round the thumb, into the notch between thumb
    /// and fingers, down to the fingertips and back up the little-finger side. u from the wrist (0) to the fingertips
    /// (1), s across (1 = widest thumb side of the side view, −1 = widest little-finger side).
    /// </summary>
    public static readonly IReadOnlyList<(double U, double S)> PalmOutline = new[]
    {
        (0.00, 0.55),
        (0.20, 0.85),
        (0.40, 1.00),
        (0.58, 0.95),
        (0.62, 0.75),
        (0.50, 0.58),
        (0.38, 0.40),
        (0.55, 0.42),
        (0.85, 0.38),
        (1.00, -0.05),
        (0.93, -0.60),
        (0.66, -0.95),
        (0.35, -1.00),
        (0.00, -0.60),
    };

    /// <summary>Default gauge heights per part (t from the part's bottom line). Labels run on across parts.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<(string Label, double T)>> Sections =
        new Dictionary<string, IReadOnlyList<(string Label, double T)>>
        {
            ["chest"] = new[] { ("G", 0.75), ("H", 0.55), ("I", 0.30) },
            ["pelvis"] = new[] { ("J", 0.80), ("K", 0.55), ("L", 0.32) },
            ["upperarm"] = new[] { ("M", 0.80), ("N", 0.50), ("O", 0.20) },
            ["forearm"] = new[] { ("P", 0.75), ("Q", 0.45), ("R", 0.20) },
            ["thigh"] = new[] { ("A", 0.75), ("B", 0.50), ("C", 0.25) },
            ["shin"] = new[] { ("D", 0.70), ("E", 0.45), ("F", 0.20) },
            // The foot has no gauges (SPEC 11.1 D8)
        };
}
