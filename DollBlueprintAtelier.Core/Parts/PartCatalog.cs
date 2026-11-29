using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Parts;

/// <summary>
/// A printable part (SPEC 6.3): the stretch between two reference lines, the joints at its ends, and its four
/// contours (front outer / inner, side front / back). The outline is closed by straight lines at the top and bottom
/// reference lines.
/// </summary>
/// <param name="BottomJoint">Joint at the bottom end, or null when the part ends at the sole (the foot).</param>
/// <param name="CutNote">How the ends are cut, printed on the template.</param>
public sealed record PartDefinition(
    string Id,
    string Name,
    LandmarkId Bottom,
    LandmarkId Top,
    JointId? BottomJoint,
    JointId TopJoint,
    bool Paired,
    string CutNote)
{
    public string FrontOuter => $"{Id}.front.outer";
    public string FrontInner => $"{Id}.front.inner";
    public string SideFront => $"{Id}.side.front";
    public string SideBack => $"{Id}.side.back";

    public IEnumerable<string> ContourIds => new[] { FrontOuter, FrontInner, SideFront, SideBack };

    /// <summary>Joints at the part's ends (one for the foot).</summary>
    public IEnumerable<JointId> Joints => BottomJoint is { } b ? new[] { b, TopJoint } : new[] { TopJoint };

    /// <summary>Joint the axis starts from: the bottom joint, or the top one for a part ending at the sole.</summary>
    public JointId AxisFrom => BottomJoint ?? TopJoint;

    /// <summary>Label of a contour of this part for the panel, e.g. "すね 側面・後".</summary>
    public string ContourLabel(string contourId) => contourId switch
    {
        _ when contourId == FrontOuter => $"{Name} 正面・外側",
        _ when contourId == FrontInner => $"{Name} 正面・内側",
        _ when contourId == SideFront => $"{Name} 側面・前",
        _ when contourId == SideBack => $"{Name} 側面・後",
        _ => contourId,
    };
}

public static class PartCatalog
{
    /// <summary>Thigh: hip joint center to knee joint center (SPEC 11.1 D4).</summary>
    public static readonly PartDefinition Thigh = new(
        Id: "thigh", Name: "太もも",
        Bottom: LandmarkId.Knee, Top: LandmarkId.Hip,
        BottomJoint: JointId.Knee, TopJoint: JointId.Hip,
        Paired: true,
        CutNote: "上下の端は関節の中心で切っています。");

    /// <summary>Shin: knee joint center to ankle joint center (SPEC 11.1 D8).</summary>
    public static readonly PartDefinition Shin = new(
        Id: "shin", Name: "すね",
        Bottom: LandmarkId.Ankle, Top: LandmarkId.Knee,
        BottomJoint: JointId.Ankle, TopJoint: JointId.Knee,
        Paired: true,
        CutNote: "上下の端は関節の中心で切っています。");

    /// <summary>
    /// Foot: ankle joint center down to the sole, toes included (SPEC 11.1 D8). In the side view the front contour runs
    /// over the instep and around the toe, the back contour around the heel; both end on the flat sole.
    /// </summary>
    public static readonly PartDefinition Foot = new(
        Id: "foot", Name: "足",
        Bottom: LandmarkId.Sole, Top: LandmarkId.Ankle,
        BottomJoint: null, TopJoint: JointId.Ankle,
        Paired: true,
        CutNote: "上端は足首関節の中心で切り、下端は平らな足裏です。");

    public static readonly IReadOnlyList<PartDefinition> All = new[] { Thigh, Shin, Foot };

    public static PartDefinition? Find(string id) => All.FirstOrDefault(p => p.Id == id);

    public static PartDefinition? OfContour(string contourId) => All.FirstOrDefault(p => p.ContourIds.Contains(contourId));
}
