using DollBlueprintAtelier.Geometry;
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
        bp.FootSole = DefaultFootSole(bp);
        bp.Palm = DefaultPalm(bp);
        bp.Eye = EyeGeometry.Default(bp);
        bp.Face = FaceGeometry.Default(bp);
        bp.Ear = EarGeometry.Default(bp);
        bp.Brow = BrowGeometry.Default(bp);
    }

    private static ShapePoint Sp((double U, double S) p) => new(p.U, p.S);

    /// <summary>The default fingers (D12, D13), from which the default hand outline is built.</summary>
    public static List<Finger> DefaultFingers() => ProportionTable.Fingers.Select(x =>
    {
        var finger = new Finger { Id = x.Id, U = x.U, S = x.S, Width = x.Width };
        finger.SetStraight(x.Length, x.Angle);
        return finger;
    }).ToList();

    /// <summary>The default palm points, in the order <see cref="HandGeometry.FromFingers"/> takes them.</summary>
    private static ShapePoint[] DefaultPalmPoints() => new[]
    {
        Sp(ProportionTable.PalmWristLittle), Sp(ProportionTable.PalmHypothenar), Sp(ProportionTable.PalmLittleEdge),
        Sp(ProportionTable.PalmWeb), Sp(ProportionTable.PalmThenar), Sp(ProportionTable.PalmWristThumb),
    };

    /// <summary>
    /// The hand's width in the side view (front, back from the wrist joint center, mm) by the proportion table: what
    /// the default palm points' fractions stand for.
    /// </summary>
    private static (double Front, double Back) DefaultHandWidths(Blueprint bp)
    {
        var rows = ProportionTable.Contours["hand"];
        double total = bp.Params.TotalHeight;
        return (rows.Max(r => r.SideFront) * total, rows.Max(r => r.SideBack) * total);
    }

    /// <summary>Default hand outline with five fingers (D14), sized to the design's hand.</summary>
    public static PalmShape DefaultPalm(Blueprint bp)
    {
        var (front, back) = DefaultHandWidths(bp);
        return new PalmShape
        {
            Points = HandGeometry.Frame(bp) is { } f ? HandGeometry.FromFingers(f, front, back, DefaultPalmPoints(), DefaultFingers()) : new(),
        };
    }

    /// <summary>
    /// The hand's width as files before D15 had it: the widest front and back of the side view's two hand contours,
    /// from the wrist joint center. Falls back to the default widths.
    /// </summary>
    private static (double Front, double Back) LegacyHandWidths(Blueprint bp)
    {
        var hand = PartCatalog.Hand;
        if (bp.Contours.TryGetValue(hand.SideFront, out var sf) && bp.Contours.TryGetValue(hand.SideBack, out var sb) &&
            sf.Points.Count >= 2 && sb.Points.Count >= 2 && bp.Joints.ContainsKey(hand.AxisJoint))
        {
            double z = BlueprintGeometry.JointCenter(bp, hand.AxisJoint, ViewKind.Side).X;
            return (Math.Max(0.1, BlueprintGeometry.Sampled(bp, sf).Max(p => p.X - z)),
                Math.Max(0.1, BlueprintGeometry.Sampled(bp, sb).Max(p => z - p.X)));
        }
        return DefaultHandWidths(bp);
    }

    /// <summary>Default curved sole (D9) and sole outline with five toes (D14), sized to the design's foot.</summary>
    public static FootSole DefaultFootSole(Blueprint bp) => new()
    {
        Profile = ProportionTable.SoleProfile.Select(p => new SoleProfilePoint(p.U, Round(p.Lift * bp.Params.TotalHeight))).ToList(),
        Outline = FootGeometry.Frame(bp) is { } f ? DefaultSoleOutline(f) : ProportionTable.LegacySoleOutline.Select(Sp).ToList(),
    };

    /// <summary>The sole outline with five toes (D14): outer side, the toes from the little toe to the big toe, inner side.</summary>
    public static List<ShapePoint> DefaultSoleOutline(FootFrame f)
    {
        var pts = ProportionTable.SoleOutlineOuter.Select(Sp).ToList();
        double width = f.OuterWidth + f.InnerWidth;
        var toes = new List<Vec2>();
        foreach (var t in ProportionTable.Toes)
        {
            double a = t.Angle * Math.PI / 180;
            var dir = new Vec2(Math.Cos(a), Math.Sin(a)); // sole space: x toward the toes, y toward the outer side
            var tip = FootGeometry.OutlinePoint(f, new ShapePoint(t.U, t.S));
            var spine = new[] { tip - dir * (t.Length * f.Length), tip };
            // The digit's points run inner side first (its normal is the outer side); the outline runs outer to inner
            var toe = DigitOutline.Points(spine, t.Width * width);
            toe.Reverse();
            DigitOutline.Append(toes, toe, afterDigit: toes.Count > 0);
        }
        pts.AddRange(toes.Select(p => FootGeometry.OutlineFraction(f, p)));
        pts.AddRange(ProportionTable.SoleOutlineInner.Select(Sp));
        return pts;
    }

    /// <summary>Turns a hand saved as palm points and fingers (D12, D13) into outline points (D14, D15).</summary>
    private static List<HandPoint> HandFromLegacy(Blueprint bp, PalmShape palm)
    {
        if (HandGeometry.Frame(bp) is not { } f) return new();
        var (front, back) = LegacyHandWidths(bp);
        var d = DefaultPalmPoints();
        var points = new[] { palm.WristLittle ?? d[0], palm.Hypothenar ?? d[1], palm.LittleEdge ?? d[2], palm.Web ?? d[3], palm.Thenar ?? d[4], palm.WristThumb ?? d[5] };
        if (palm.Fingers is not { Count: 5 } fingers) return DefaultPalm(bp).Points;
        foreach (var finger in fingers) finger.Migrate();
        return HandGeometry.FromFingers(f, front, back, points, fingers, knuckles: true);
    }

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
        // Files saved before the sole outline existed have an empty one
        if (bp.FootSole is null || bp.FootSole.IsEmpty)
        {
            bp.FootSole = DefaultFootSole(bp);
            added = true;
        }
        else if (IsLegacyDefaultSole(bp.FootSole) && FootGeometry.Frame(bp) is { } ff)
        {
            // An untouched sole outline from before the toes (D9) gets the toes (D14); an edited one is kept
            bp.FootSole.Outline = DefaultSoleOutline(ff);
            added = true;
        }
        bp.FootSole.Profile.Sort((a, b) => a.U.CompareTo(b.U));
        bp.Palm ??= new PalmShape();
        if (bp.Palm.IsEmpty)
        {
            // Files saved with fingers as a base, knuckles and a width (D12, D13) are turned into points (D14); the
            // earlier mitten palm (D11) and missing palms get the default five-finger hand
            bp.Palm.Points = HandFromLegacy(bp, bp.Palm);
            added = true;
        }
        if (bp.Palm.HasLegacy)
        {
            bp.Palm.ClearLegacy();
            added = true;
        }
        // Files saved in D14 have the across positions as fractions of the old side view hand's width: into mm (D15)
        if (bp.Palm.Points.Any(p => p.S is not null))
        {
            var (front, back) = LegacyHandWidths(bp);
            foreach (var p in bp.Palm.Points)
            {
                if (p.S is { } s) p.X = s >= 0 ? s * front : s * back;
                p.S = null;
            }
            added = true;
        }
        // Files saved before the placeholder eyes (D16)
        if (bp.Eye is null)
        {
            bp.Eye = EyeGeometry.Default(bp);
            added = true;
        }
        // Files saved before the eyebrow guide (D23)
        if (bp.Brow is null || bp.Brow.Width <= 0)
        {
            bp.Brow = BrowGeometry.Default(bp);
            added = true;
        }
        // Files saved before the ear guide (D22)
        if (bp.Ear is null || bp.Ear.Height <= 0)
        {
            bp.Ear = EarGeometry.Default(bp);
            added = true;
        }
        // Files saved before the jaw line and mouth guides (D20)
        if (bp.Face is null || bp.Face.JawFront.Count < 1 || bp.Face.JawSide.Count < 1)
        {
            bp.Face = FaceGeometry.Default(bp);
            added = true;
        }
        // The hand's side view is its outline now (D15): the old side contours go, once the conversions above used them
        var hand = PartCatalog.Hand;
        if (bp.Contours.Remove(hand.SideFront) | bp.Contours.Remove(hand.SideBack)) added = true;
        return added;
    }

    private static bool IsLegacyDefaultSole(FootSole sole)
    {
        var legacy = ProportionTable.LegacySoleOutline;
        return sole.Outline.Count == legacy.Count &&
            sole.Outline.Zip(legacy).All(x => Math.Abs(x.First.U - x.Second.U) < 1e-9 && Math.Abs(x.First.S - x.Second.S) < 1e-9);
    }

    private static void AddPartDefaults(Blueprint bp, PartDefinition part)
    {
        if (!ProportionTable.Contours.TryGetValue(part.Id, out var rows)) return;
        double total = bp.Params.TotalHeight;
        var c = new Dictionary<string, Contour>
        {
            [part.FrontOuter] = NewContour(ViewKind.Front, ContourSide.Positive, part),
        };
        if (!part.PalmSide)
        {
            c[part.SideFront] = NewContour(ViewKind.Side, ContourSide.Positive, part);
            c[part.SideBack] = NewContour(ViewKind.Side, ContourSide.Negative, part);
        }
        // A symmetric part has no inner front contour: it is the mirror of the outer one
        if (!part.Symmetric) c[part.FrontInner] = NewContour(ViewKind.Front, ContourSide.Negative, part);
        foreach (var row in rows)
        {
            Add(part.FrontOuter, row.T, row.FrontOuter);
            if (!part.Symmetric) Add(part.FrontInner, row.T, row.FrontInner);
            if (part.PalmSide) continue;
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
