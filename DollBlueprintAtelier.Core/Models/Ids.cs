namespace DollBlueprintAtelier.Models;

/// <summary>Height reference lines shared by the front and side views (SPEC 4.2), from top to bottom.</summary>
public enum LandmarkId
{
    Crown,
    Chin,
    Neck,
    Shoulder,
    Chest,
    Waist,
    Hip,
    Crotch,
    Knee,
    Ankle,
    Sole,
    /// <summary>Arm reference lines (SPEC 4.2, D11): a chain of their own below the shoulder.</summary>
    Elbow,
    Wrist,
    Fingertip,
}

/// <summary>Ball joints (SPEC 4.3).</summary>
public enum JointId
{
    Neck,
    Shoulder,
    Elbow,
    Wrist,
    Hip,
    Knee,
    Ankle,
    /// <summary>Between chest and hips (SPEC 11.1 D10).</summary>
    Waist,
}

/// <summary>Which drawing a contour belongs to.</summary>
public enum ViewKind
{
    /// <summary>Front view: horizontal axis is x (body center = 0, the edited half is x ≥ 0).</summary>
    Front,
    /// <summary>Side view: horizontal axis is z (front of the body = +z).</summary>
    Side,
}

/// <summary>
/// Which side of the part's axis a contour lies on. Front view: <see cref="Positive"/> = outer, <see cref="Negative"/> =
/// inner. Side view: <see cref="Positive"/> = front (belly side), <see cref="Negative"/> = back.
/// </summary>
public enum ContourSide
{
    Positive,
    Negative,
}

public static class Names
{
    /// <summary>The body's reference lines from top to bottom (crown to sole).</summary>
    public static readonly IReadOnlyList<LandmarkId> LandmarksTopDown = new[]
    {
        LandmarkId.Crown, LandmarkId.Chin, LandmarkId.Neck, LandmarkId.Shoulder, LandmarkId.Chest, LandmarkId.Waist,
        LandmarkId.Hip, LandmarkId.Crotch, LandmarkId.Knee, LandmarkId.Ankle, LandmarkId.Sole,
    };

    /// <summary>The arm's reference lines from top to bottom. Kept in order among themselves, not against the body's.</summary>
    public static readonly IReadOnlyList<LandmarkId> ArmChain = new[]
    {
        LandmarkId.Shoulder, LandmarkId.Elbow, LandmarkId.Wrist, LandmarkId.Fingertip,
    };

    /// <summary>Order chains a reference line belongs to (the shoulder is in both).</summary>
    public static IEnumerable<IReadOnlyList<LandmarkId>> ChainsOf(LandmarkId id)
    {
        if (LandmarksTopDown.Contains(id)) yield return LandmarksTopDown;
        if (ArmChain.Contains(id)) yield return ArmChain;
    }

    /// <summary>Lines only the arm uses (drawn and labeled on the right, away from the body's labels).</summary>
    public static bool IsArmOnly(LandmarkId id) => id is LandmarkId.Elbow or LandmarkId.Wrist or LandmarkId.Fingertip;

    public static IEnumerable<LandmarkId> AllLandmarks => LandmarksTopDown.Concat(ArmChain.Where(IsArmOnly));

    public static string Japanese(LandmarkId id) => id switch
    {
        LandmarkId.Crown => "頭頂",
        LandmarkId.Chin => "あご",
        LandmarkId.Neck => "首",
        LandmarkId.Shoulder => "肩",
        LandmarkId.Chest => "胸",
        LandmarkId.Waist => "ウエスト",
        LandmarkId.Hip => "股関節",
        LandmarkId.Crotch => "股下",
        LandmarkId.Knee => "膝",
        LandmarkId.Ankle => "足首",
        LandmarkId.Sole => "足裏",
        LandmarkId.Elbow => "肘",
        LandmarkId.Wrist => "手首",
        LandmarkId.Fingertip => "指先",
        _ => id.ToString(),
    };

    public static string Japanese(JointId id) => id switch
    {
        JointId.Neck => "首関節",
        JointId.Shoulder => "肩関節",
        JointId.Elbow => "肘関節",
        JointId.Wrist => "手首関節",
        JointId.Hip => "股関節",
        JointId.Knee => "膝関節",
        JointId.Ankle => "足首関節",
        JointId.Waist => "ウエスト関節",
        _ => id.ToString(),
    };
}
