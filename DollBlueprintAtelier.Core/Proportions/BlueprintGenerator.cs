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
        foreach (var (id, r) in ProportionTable.Joints) bp.Joints[id] = NewJoint(r, total);

        bp.Contours = new Dictionary<string, Contour>();
        bp.Sections = new List<Section>();
        foreach (var part in PartCatalog.All) AddPartDefaults(bp, part);
        bp.FootSole = DefaultFootSole(total);
        bp.Palm = DefaultPalm();
    }

    /// <summary>Default palm shape (D11).</summary>
    public static PalmShape DefaultPalm() => new()
    {
        WristThumb = new ShapePoint(ProportionTable.PalmWristThumb.U, ProportionTable.PalmWristThumb.S),
        WristLittle = new ShapePoint(ProportionTable.PalmWristLittle.U, ProportionTable.PalmWristLittle.S),
        LittleEdge = new ShapePoint(ProportionTable.PalmLittleEdge.U, ProportionTable.PalmLittleEdge.S),
        Web = new ShapePoint(ProportionTable.PalmWeb.U, ProportionTable.PalmWeb.S),
        Hypothenar = new ShapePoint(ProportionTable.PalmHypothenar.U, ProportionTable.PalmHypothenar.S),
        Thenar = new ShapePoint(ProportionTable.PalmThenar.U, ProportionTable.PalmThenar.S),
        Fingers = ProportionTable.Fingers.Select(x =>
        {
            var finger = new Finger { Id = x.Id, U = x.U, S = x.S, Width = x.Width };
            finger.SetStraight(x.Length, x.Angle);
            return finger;
        }).ToList(),
    };

    /// <summary>Default curved sole and sole outline (SPEC 6.3, D9).</summary>
    public static FootSole DefaultFootSole(double totalHeight) => new()
    {
        Profile = ProportionTable.SoleProfile.Select(p => new SoleProfilePoint(p.U, Round(p.Lift * totalHeight))).ToList(),
        Outline = ProportionTable.SoleOutline.Select(p => new ShapePoint(p.U, p.S)).ToList(),
    };

    /// <summary>
    /// Adds default contours and sections for parts the design does not have yet, e.g. a file saved before the shin
    /// and foot existed (SPEC 11.1 D8), and the default sole when it is missing (D9). Parts already in the design are
    /// left as they are. Returns true when it added any.
    /// </summary>
    public static bool EnsureParts(Blueprint bp)
    {
        bool added = false;
        added |= EnsureArmLandmarks(bp);
        // Joints added in later versions (e.g. the waist joint of the torso)
        foreach (var (id, r) in ProportionTable.Joints)
        {
            if (bp.Joints.ContainsKey(id)) continue;
            bp.Joints[id] = NewJoint(r, bp.Params.TotalHeight);
            added = true;
        }
        foreach (var part in PartCatalog.All)
        {
            if (part.ContourIds.All(bp.Contours.ContainsKey)) continue;
            foreach (var id in part.ContourIds) bp.Contours.Remove(id);
            bp.Sections.RemoveAll(s => s.Part == part.Id);
            AddPartDefaults(bp, part);
            added = true;
        }
        // Files saved with the earlier mitten palm (D11) have no fingers: they get the five-finger default (D12)
        // Files saved before the sole outline existed have an empty one
        if (bp.FootSole is null || bp.FootSole.IsEmpty)
        {
            bp.FootSole = DefaultFootSole(bp.Params.TotalHeight);
            added = true;
        }
        bp.FootSole.Profile.Sort((a, b) => a.U.CompareTo(b.U));
        if (bp.Palm is null || bp.Palm.IsEmpty)
        {
            bp.Palm = DefaultPalm();
            added = true;
        }
        // Files saved before the knuckles (D13): straight fingers become phalanges, the two new palm points get defaults
        foreach (var finger in bp.Palm.Fingers) added |= finger.Migrate();
        var defaults = DefaultPalm();
        if (bp.Palm.Hypothenar is { U: 0, S: 0 }) { bp.Palm.Hypothenar = defaults.Hypothenar; added = true; }
        if (bp.Palm.Thenar is { U: 0, S: 0 }) { bp.Palm.Thenar = defaults.Thenar; added = true; }
        return added;
    }

    private static void AddPartDefaults(Blueprint bp, PartDefinition part)
    {
        if (!ProportionTable.Contours.TryGetValue(part.Id, out var rows)) return;
        double total = bp.Params.TotalHeight;
        var c = new Dictionary<string, Contour>
        {
            [part.FrontOuter] = NewContour(ViewKind.Front, ContourSide.Positive, part),
            [part.SideFront] = NewContour(ViewKind.Side, ContourSide.Positive, part),
            [part.SideBack] = NewContour(ViewKind.Side, ContourSide.Negative, part),
        };
        // A symmetric part has no inner front contour: it is the mirror of the outer one
        if (!part.Symmetric) c[part.FrontInner] = NewContour(ViewKind.Front, ContourSide.Negative, part);
        foreach (var row in rows)
        {
            Add(part.FrontOuter, row.T, row.FrontOuter);
            if (!part.Symmetric) Add(part.FrontInner, row.T, row.FrontInner);
            Add(part.SideFront, row.T, row.SideFront);
            Add(part.SideBack, row.T, row.SideBack);
        }
        foreach (var (id, contour) in c) bp.Contours[id] = contour;

        if (ProportionTable.Sections.TryGetValue(part.Id, out var sections))
            bp.Sections.AddRange(sections.Select(s => new Section { Part = part.Id, Label = s.Label, From = part.Bottom, To = part.Top, T = s.T }));

        void Add(string contourId, double t, double ratio) =>
            c[contourId].Points.Add(new ControlPoint(part.Bottom, part.Top, t, Round(ratio * total)));
    }

    /// <summary>
    /// Files from before the arm's reference lines (D11): put the elbow and wrist lines where those joints are, tie the
    /// joints to them, and add the fingertip line a hand's length below the wrist.
    /// </summary>
    private static bool EnsureArmLandmarks(Blueprint bp)
    {
        bool added = false;
        double chin = bp.Y(LandmarkId.Chin);
        foreach (var (lm, jid) in new[] { (LandmarkId.Elbow, JointId.Elbow), (LandmarkId.Wrist, JointId.Wrist) })
        {
            if (bp.Landmarks.ContainsKey(lm)) continue;
            double y = bp.Joints.TryGetValue(jid, out var j)
                ? bp.Y(j.Landmark) + j.YOffset
                : chin * ProportionTable.BodyFractions[lm];
            bp.Landmarks[lm] = Round(y);
            if (j is not null)
            {
                j.Landmark = lm;
                j.YOffset = 0;
            }
            added = true;
        }
        if (!bp.Landmarks.ContainsKey(LandmarkId.Fingertip))
        {
            double hand = chin * (ProportionTable.BodyFractions[LandmarkId.Wrist] - ProportionTable.BodyFractions[LandmarkId.Fingertip]);
            bp.Landmarks[LandmarkId.Fingertip] = Round(Math.Max(1, bp.Y(LandmarkId.Wrist) - hand));
            added = true;
        }
        return added;
    }

    private static Joint NewJoint(ProportionTable.JointRatio r, double total) => new()
    {
        Paired = r.Paired,
        Landmark = r.Landmark,
        YOffset = Round(r.YOffset * total),
        Diameter = Round(r.Diameter * total),
        X = Round(r.X * total),
        Z = Round(r.Z * total),
    };

    private static Contour NewContour(ViewKind view, ContourSide side, PartDefinition part) => new()
    {
        View = view,
        Side = side,
        AxisFrom = part.AxisFrom,
        AxisTo = part.AxisTo,
    };

    /// <summary>Starting values are kept to 0.1 mm so the JSON stays readable.</summary>
    private static double Round(double mm) => Math.Round(mm, 1);
}
