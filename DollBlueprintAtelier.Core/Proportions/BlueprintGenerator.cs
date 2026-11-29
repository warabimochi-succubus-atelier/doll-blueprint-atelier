using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;

namespace DollBlueprintAtelier.Proportions;

/// <summary>Builds the starting skeleton from the scale and heads-tall value (SPEC 4.5).</summary>
public static class BlueprintGenerator
{
    public const double MinTotalHeight = 50;
    public const double MaxTotalHeight = 2000;
    public const double MinHeadsTall = 2;
    public const double MaxHeadsTall = 10;

    /// <summary>A new design for a preset ("1/3", "1/4", "1/6") or "custom" with <paramref name="totalHeight"/>.</summary>
    public static Blueprint Create(string scalePreset, double headsTall, double? totalHeight = null)
    {
        double h = totalHeight ?? (ProportionTable.ScalePresets.TryGetValue(scalePreset, out double preset) ? preset : 420);
        var bp = new Blueprint
        {
            Params = new DesignParams { ScalePreset = scalePreset, TotalHeight = h, HeadsTall = headsTall },
        };
        Regenerate(bp);
        return bp;
    }

    /// <summary>Replaces the reference lines, joints, contours and sections from <see cref="Blueprint.Params"/>.</summary>
    public static void Regenerate(Blueprint bp)
    {
        var p = bp.Params;
        p.TotalHeight = Math.Clamp(p.TotalHeight, MinTotalHeight, MaxTotalHeight);
        p.HeadsTall = Math.Clamp(p.HeadsTall, MinHeadsTall, MaxHeadsTall);
        double total = p.TotalHeight;
        double chin = total - total / p.HeadsTall;

        bp.Landmarks = new Dictionary<LandmarkId, double>
        {
            [LandmarkId.Crown] = total,
            [LandmarkId.Chin] = chin,
            [LandmarkId.Sole] = 0,
        };
        foreach (var (id, f) in ProportionTable.BodyFractions)
            bp.Landmarks[id] = Round(chin * f);

        bp.Joints = new Dictionary<JointId, Joint>();
        foreach (var (id, r) in ProportionTable.Joints)
        {
            bp.Joints[id] = new Joint
            {
                Paired = r.Paired,
                Landmark = r.Landmark,
                YOffset = Round(r.YOffset * total),
                Diameter = Round(r.Diameter * total),
                X = Round(r.X * total),
                Z = Round(r.Z * total),
            };
        }

        var thigh = PartCatalog.Thigh;
        bp.Contours = new Dictionary<string, Contour>
        {
            [thigh.FrontOuter] = NewContour(ViewKind.Front, ContourSide.Positive, thigh),
            [thigh.FrontInner] = NewContour(ViewKind.Front, ContourSide.Negative, thigh),
            [thigh.SideFront] = NewContour(ViewKind.Side, ContourSide.Positive, thigh),
            [thigh.SideBack] = NewContour(ViewKind.Side, ContourSide.Negative, thigh),
        };
        foreach (var row in ProportionTable.Thigh)
        {
            Add(thigh.FrontOuter, row.T, row.FrontOuter);
            Add(thigh.FrontInner, row.T, row.FrontInner);
            Add(thigh.SideFront, row.T, row.SideFront);
            Add(thigh.SideBack, row.T, row.SideBack);
        }

        bp.Sections = ProportionTable.ThighSections
            .Select(s => new Section { Part = thigh.Id, Label = s.Label, From = thigh.Bottom, To = thigh.Top, T = s.T })
            .ToList();

        void Add(string contourId, double t, double ratio) =>
            bp.Contours[contourId].Points.Add(new ControlPoint(thigh.Bottom, thigh.Top, t, Round(ratio * total)));
    }

    private static Contour NewContour(ViewKind view, ContourSide side, PartDefinition part) => new()
    {
        View = view,
        Side = side,
        AxisFrom = part.BottomJoint,
        AxisTo = part.TopJoint,
    };

    /// <summary>Starting values are kept to 0.1 mm so the JSON stays readable.</summary>
    private static double Round(double mm) => Math.Round(mm, 1);
}
