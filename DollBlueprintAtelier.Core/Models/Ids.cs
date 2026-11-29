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
    public static readonly IReadOnlyList<LandmarkId> LandmarksTopDown = Enum.GetValues<LandmarkId>();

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
