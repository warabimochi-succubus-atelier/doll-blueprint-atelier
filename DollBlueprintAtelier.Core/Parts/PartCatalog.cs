using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Parts;

/// <summary>
/// A printable part (SPEC 6.3): the stretch between two reference lines, the joints at its ends, and its four
/// contours (front outer / inner, side front / back).
/// </summary>
public sealed record PartDefinition(
    string Id,
    string Name,
    LandmarkId Bottom,
    LandmarkId Top,
    JointId BottomJoint,
    JointId TopJoint,
    bool Paired,
    string FrontOuter,
    string FrontInner,
    string SideFront,
    string SideBack)
{
    public IEnumerable<string> ContourIds => new[] { FrontOuter, FrontInner, SideFront, SideBack };
}

public static class PartCatalog
{
    /// <summary>Thigh: hip joint center to knee joint center (SPEC 11.1 D4).</summary>
    public static readonly PartDefinition Thigh = new(
        Id: "thigh",
        Name: "太もも",
        Bottom: LandmarkId.Knee,
        Top: LandmarkId.Hip,
        BottomJoint: JointId.Knee,
        TopJoint: JointId.Hip,
        Paired: true,
        FrontOuter: "thigh.front.outer",
        FrontInner: "thigh.front.inner",
        SideFront: "thigh.side.front",
        SideBack: "thigh.side.back");

    public static readonly IReadOnlyList<PartDefinition> All = new[] { Thigh };

    public static PartDefinition? Find(string id) => All.FirstOrDefault(p => p.Id == id);
}
