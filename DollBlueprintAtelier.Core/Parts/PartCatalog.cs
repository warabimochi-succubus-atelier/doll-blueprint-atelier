using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier.Parts;

/// <summary>
/// A printable part (SPEC 6.3): the stretch between two reference lines, the joints at its ends, and its contours
/// (front outer / inner, side front / back). The outline is closed by straight lines at the top and bottom reference
/// lines.
/// </summary>
/// <param name="BottomJoint">Joint at the bottom end, or null when the part ends at a reference line (foot, hips).</param>
/// <param name="TopJoint">Joint at the top end, or null when the part ends at a reference line (the head's crown).</param>
/// <param name="Symmetric">
/// Symmetric about the body's center line (the torso, SPEC 11.1 D10): the front view has one contour, the right half,
/// mirrored for the left half; the whole piece is printed.
/// </param>
/// <param name="ExtraJoints">Joints drawn on the part besides its ends (shoulders on the chest, hips on the hips).</param>
/// <param name="CutNote">How the ends are cut, printed on the template.</param>
/// <param name="PalmSide">
/// The side view is the hand outline (SPEC 11.1 D15), not a pair of contours: the part has front contours only.
/// </param>
public sealed record PartDefinition(
    string Id,
    string Name,
    LandmarkId Bottom,
    LandmarkId Top,
    JointId? BottomJoint,
    JointId? TopJoint,
    bool Paired,
    string CutNote,
    bool Symmetric = false,
    IReadOnlyList<JointId>? ExtraJoints = null,
    bool PalmSide = false)
{
    public string FrontOuter => $"{Id}.front.outer";
    public string FrontInner => $"{Id}.front.inner";
    public string SideFront => $"{Id}.side.front";
    public string SideBack => $"{Id}.side.back";

    /// <summary>
    /// The part's contours; a symmetric part has no inner front contour (it is the mirror of the outer one), and the
    /// hand has no side contours (its side view is the hand outline).
    /// </summary>
    public IEnumerable<string> ContourIds
    {
        get
        {
            yield return FrontOuter;
            if (!Symmetric) yield return FrontInner;
            if (PalmSide) yield break;
            yield return SideFront;
            yield return SideBack;
        }
    }

    /// <summary>Joints at the part's ends (one for a part ending at a reference line).</summary>
    public IEnumerable<JointId> Joints => new[] { BottomJoint, TopJoint }.Where(j => j is not null).Select(j => j!.Value);

    /// <summary>
    /// The joint the part's axis is tied to when it has only one (foot, hand, hips: the top one; head: the bottom one).
    /// </summary>
    public JointId AxisJoint => TopJoint ?? BottomJoint ?? throw new InvalidOperationException($"{Id} has no joint");

    public IReadOnlyList<JointId> OtherJoints => ExtraJoints ?? Array.Empty<JointId>();

    /// <summary>Joint the axis starts from (the bottom joint, or the only one).</summary>
    public JointId AxisFrom => BottomJoint ?? AxisJoint;

    /// <summary>Joint the axis ends at (the top joint, or the only one).</summary>
    public JointId AxisTo => TopJoint ?? AxisJoint;

    /// <summary>Label of a contour of this part for the panel, e.g. "すね 側面・後".</summary>
    public string ContourLabel(string contourId) => contourId switch
    {
        _ when contourId == FrontOuter => Symmetric ? $"{Name} 正面（右半分）" : $"{Name} 正面・外側",
        _ when contourId == FrontInner => $"{Name} 正面・内側",
        _ when contourId == SideFront => $"{Name} 側面・前",
        _ when contourId == SideBack => $"{Name} 側面・後",
        _ => contourId,
    };
}

public static class PartCatalog
{
    /// <summary>Head: crown down to the neck joint center, neck included (SPEC 11.1 D12).</summary>
    public static readonly PartDefinition Head = new(
        Id: "head", Name: "頭",
        Bottom: LandmarkId.Neck, Top: LandmarkId.Crown,
        BottomJoint: JointId.Neck, TopJoint: null,
        Paired: false,
        CutNote: "上端は頭頂、下端は首関節の中心で切っています。",
        Symmetric: true);

    /// <summary>Chest: waist joint center up to the neck joint center (SPEC 11.1 D10).</summary>
    public static readonly PartDefinition Chest = new(
        Id: "chest", Name: "胸",
        Bottom: LandmarkId.Waist, Top: LandmarkId.Neck,
        BottomJoint: JointId.Waist, TopJoint: JointId.Neck,
        Paired: false,
        CutNote: "上端は首関節の中心、下端はウエスト関節の中心で切っています。",
        Symmetric: true,
        ExtraJoints: new[] { JointId.Shoulder });

    /// <summary>Hips: waist joint center down to the crotch (SPEC 11.1 D10).</summary>
    public static readonly PartDefinition Pelvis = new(
        Id: "pelvis", Name: "腰",
        Bottom: LandmarkId.Crotch, Top: LandmarkId.Waist,
        BottomJoint: null, TopJoint: JointId.Waist,
        Paired: false,
        CutNote: "上端はウエスト関節の中心、下端は股下で切っています。",
        Symmetric: true,
        ExtraJoints: new[] { JointId.Hip });

    /// <summary>Upper arm: shoulder joint center to elbow joint center (SPEC 11.1 D11).</summary>
    public static readonly PartDefinition UpperArm = new(
        Id: "upperarm", Name: "上腕",
        Bottom: LandmarkId.Elbow, Top: LandmarkId.Shoulder,
        BottomJoint: JointId.Elbow, TopJoint: JointId.Shoulder,
        Paired: true,
        CutNote: "上下の端は関節の中心で切っています。");

    /// <summary>Forearm: elbow joint center to wrist joint center (SPEC 11.1 D11).</summary>
    public static readonly PartDefinition Forearm = new(
        Id: "forearm", Name: "前腕",
        Bottom: LandmarkId.Wrist, Top: LandmarkId.Elbow,
        BottomJoint: JointId.Wrist, TopJoint: JointId.Elbow,
        Paired: true,
        CutNote: "上下の端は関節の中心で切っています。");

    /// <summary>
    /// Hand: wrist joint center to the fingertips, palm toward the body (SPEC 11.1 D11). The palm shape is drawn
    /// beside the side view and scaled to the hand.
    /// </summary>
    public static readonly PartDefinition Hand = new(
        Id: "hand", Name: "手",
        Bottom: LandmarkId.Fingertip, Top: LandmarkId.Wrist,
        BottomJoint: null, TopJoint: JointId.Wrist,
        Paired: true,
        CutNote: "上端は手首関節の中心、下端は指先です（手のひらを体に向けた向き）。",
        PalmSide: true);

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
    /// over the instep and around the toe, the back contour around the heel; the sole is curved (D9).
    /// </summary>
    public static readonly PartDefinition Foot = new(
        Id: "foot", Name: "足",
        Bottom: LandmarkId.Sole, Top: LandmarkId.Ankle,
        BottomJoint: null, TopJoint: JointId.Ankle,
        Paired: true,
        CutNote: "上端は足首関節の中心、下端は足裏です。");

    /// <summary>All parts, from the top of the body down.</summary>
    public static readonly IReadOnlyList<PartDefinition> All = new[] { Head, Chest, Pelvis, UpperArm, Forearm, Hand, Thigh, Shin, Foot };

    public static PartDefinition? Find(string id) => All.FirstOrDefault(p => p.Id == id);

    public static PartDefinition? OfContour(string contourId) => All.FirstOrDefault(p => p.ContourIds.Contains(contourId));
}
