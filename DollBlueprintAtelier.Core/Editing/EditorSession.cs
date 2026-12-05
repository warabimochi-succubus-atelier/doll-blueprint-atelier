using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Parts;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;
using DollBlueprintAtelier.Underlays;

namespace DollBlueprintAtelier.Editing;

/// <summary>A value shown in the selection panel (SPEC 5: every selected item can also be typed in mm).</summary>
public sealed record EditableValue(string Label, string Unit, Func<double> Get, Action<double> Set);

/// <summary>A button for the selected item in the panel (e.g. "grow the jaw out of this point").</summary>
public sealed record EditorAction(string Label, Action Run);

/// <summary>
/// The editing logic shared by the desktop app and the later browser version (SPEC 9.1): hit testing, turning a drag
/// into model values, keeping the reference lines in order, and undo / redo. The UI only draws <see cref="Scene"/>
/// and passes pointer positions in world mm.
/// </summary>
public sealed class EditorSession
{
    public const double MinGapMm = 1;
    public const double MinOffsetMm = 0.5;
    public const double MinDiameterMm = 2;
    private const int MaxUndo = 200;

    private readonly Stack<string> _undo = new();
    private readonly Stack<string> _redo = new();
    private Handle? _dragging;

    public EditorSession(Blueprint blueprint)
    {
        Blueprint = blueprint;
        RememberImages();
        Scene = EditorScene.Build(blueprint, _hiddenParts, _lockedParts, _hiddenLabels);
    }

    /// <summary>
    /// Every image the design has held since it was opened. Undo snapshots leave the images out (they are large and
    /// never change), so an undo that brings a draft back takes its image from here: the draft may have been removed
    /// and its image pruned on saving, or the design replaced (regenerated) since.
    /// </summary>
    private readonly Dictionary<string, EmbeddedImage> _knownImages = new();

    private void RememberImages()
    {
        foreach (var (id, image) in Blueprint.Images) _knownImages[id] = image;
    }

    public Blueprint Blueprint { get; private set; }
    public EditorScene Scene { get; private set; }
    public Handle? Selected { get; private set; }
    public bool CanUndo => _undo.Count > 0;
    public bool CanRedo => _redo.Count > 0;
    public bool IsDirty { get; set; }

    /// <summary>Raised after any change to the design or the selection.</summary>
    public event EventHandler? Changed;

    public Handle? HitTest(Vec2 world, double toleranceMm)
    {
        Handle? best = null;
        double bestD = toleranceMm;
        foreach (var h in Scene.Handles)
        {
            // A reference line can be grabbed anywhere along it (from its handle inward), but anything else nearby wins
            bool alongLine = h.Kind == HandleKind.Landmark &&
                (Names.IsArmOnly(h.Landmark) ? world.X <= h.Position.X : world.X >= h.Position.X);
            double d = alongLine
                ? Math.Abs(h.Position.Y - world.Y) * 1.6
                : Vec2.Distance(h.Position, world);
            // Control points win over joints and lines when close together
            if (h.Kind == HandleKind.ControlPoint) d *= 0.7;
            if (d < bestD)
            {
                bestD = d;
                best = h;
            }
        }
        return best;
    }

    /// <summary>
    /// The handle nearest to <paramref name="world"/> measured in screen pixels (<paramref name="pxPerMm"/> is the
    /// zoom), or null when none is within <paramref name="tolerancePx"/>, so a click on an empty spot still box
    /// selects or pans. Locked and hidden parts have no handles, so they are never picked. Same weighting as
    /// <see cref="HitTest"/>: control points win over joints and lines when close together.
    /// </summary>
    public Handle? NearestHandle(Vec2 world, double pxPerMm, double tolerancePx) =>
        pxPerMm > 0 ? HitTest(world, tolerancePx / pxPerMm) : null;

    /// <summary>
    /// The handles the editor draws (SPEC 5). <see cref="HandleDisplay.All"/> draws every handle.
    /// <see cref="HandleDisplay.Nearest"/> keeps the outlines clear: only the selected handles, the one under the
    /// cursor (<paramref name="hover"/>) and the reference lines' markers, which sit beside the views and name the lines.
    /// </summary>
    public IEnumerable<Handle> HandlesToDraw(Handle? hover, HandleDisplay display)
    {
        foreach (var h in Scene.Handles)
        {
            if (display == HandleDisplay.All || h.Kind == HandleKind.Landmark || IsSelected(h) ||
                (hover is not null && SameItem(h, hover)))
                yield return h;
        }
    }

    private readonly List<Handle> _selection = new();
    private List<(Handle Handle, Vec2 Start)>? _group;
    // Where the drag began (the cursor, world mm) and where the dragged item was then: it moves by how far the cursor
    // has gone since, so a point picked a little off its center does not jump onto the cursor
    private Vec2 _grabAt;
    private Vec2 _dragStart;
    // The state before the drag, kept back until the drag first moves something: a click that only selects is no
    // undo step
    private string? _undoBeforeDrag;

    /// <summary>
    /// Every selected item (SPEC 5, D15). Several can be selected only among outline points: contour control points,
    /// the sole line and sole outline points, and the hand outline points. <see cref="Selected"/> is the last one picked.
    /// </summary>
    public IReadOnlyList<Handle> Selection => _selection;

    /// <summary>Whether a handle can be part of a multiple selection and moved with others.</summary>
    public static bool Groupable(Handle h) =>
        h.Kind is HandleKind.ControlPoint or HandleKind.SoleProfile or HandleKind.SoleOutline or HandleKind.PalmPoint;

    public bool IsSelected(Handle h) => _selection.Any(x => SameItem(x, h));

    /// <summary>Selects one item only (or nothing).</summary>
    public void Select(Handle? handle)
    {
        _selection.Clear();
        if (handle is not null) _selection.Add(handle);
        Selected = handle;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Ctrl / Shift + click: adds an outline point to the selection, or takes it out.</summary>
    public void ToggleSelect(Handle handle)
    {
        if (!Groupable(handle))
        {
            Select(handle);
            return;
        }
        _selection.RemoveAll(x => !Groupable(x));
        int i = _selection.FindIndex(x => SameItem(x, handle));
        if (i >= 0) _selection.RemoveAt(i);
        else _selection.Add(handle);
        Selected = _selection.Count > 0 ? _selection[^1] : null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Box select: the outline points inside <paramref name="rect"/> (world mm), added to the selection or replacing it.</summary>
    public void SelectInRect(RectMm rect, bool add)
    {
        if (!add) _selection.Clear();
        _selection.RemoveAll(x => !Groupable(x));
        foreach (var h in Scene.Handles)
        {
            if (!Groupable(h) || IsSelected(h)) continue;
            var p = h.Position;
            if (p.X >= rect.X && p.X <= rect.Right && p.Y >= rect.Y && p.Y <= rect.Bottom) _selection.Add(h);
        }
        Selected = _selection.Count > 0 ? _selection[^1] : null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Starts dragging <paramref name="handle"/>, grabbed at <paramref name="grabAt"/> (world mm; by default its own
    /// position). When it is one of several selected outline points they all move together by the same amount;
    /// otherwise it alone is selected and moved. Everything moves by how far <see cref="DragTo"/> is from the grab,
    /// so a point grabbed off its center keeps that distance from the cursor instead of jumping onto it.
    /// </summary>
    public void BeginDrag(Handle handle, Vec2? grabAt = null)
    {
        _undoBeforeDrag = Snapshot();
        _dragging = handle;
        _dragStart = handle.Position;
        _grabAt = grabAt ?? handle.Position;
        if (Groupable(handle) && _selection.Count > 1 && IsSelected(handle))
        {
            _group = _selection.Select(x => (x, x.Position)).ToList();
        }
        else
        {
            _group = null;
            _selection.Clear();
            _selection.Add(handle);
        }
        Selected = handle;
        // A click without moving never reaches DragTo: tell the side panel about the new selection now
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void DragTo(Vec2 world)
    {
        if (_dragging is null) return;
        var delta = world - _grabAt;
        // The first move makes the drag an undo step; a mouse that has not moved yet changes nothing
        if (_undoBeforeDrag is not null)
        {
            if (delta.X == 0 && delta.Y == 0) return;
            PushUndo(_undoBeforeDrag);
            _undoBeforeDrag = null;
        }
        if (_group is null)
        {
            Apply(_dragging, _dragStart + delta);
        }
        else
        {
            // The points in front (in the direction of the move) go first, so points kept in order along a line
            // (a contour's heights, the sole line) do not hold each other back
            foreach (var (h, start) in _group.OrderByDescending(g => g.Start.X * delta.X + g.Start.Y * delta.Y))
                Apply(h, start + delta);
        }
        Rebuild();
        // Keep the selection on the same items (their positions moved)
        RefreshSelection();
        _dragging = FindSame(_dragging) ?? _dragging;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void EndDrag()
    {
        _dragging = null;
        _group = null;
        _undoBeforeDrag = null;
    }

    /// <summary>
    /// Ends the drag in progress and puts back what it moved (Esc while dragging). Leaves no redo step behind: the
    /// cancelled drag is as if it never happened.
    /// </summary>
    public void CancelDrag()
    {
        bool moved = DragMoved;
        EndDrag();
        if (moved) UndoWithoutRedo();
    }

    /// <summary>Whether the drag in progress has moved anything yet (a click that only selects has not).</summary>
    public bool DragMoved => _dragging is not null && _undoBeforeDrag is null;

    /// <summary>Arrow-key step (mm): plain, and with Ctrl.</summary>
    public const double NudgeMm = 1, NudgeSmallMm = 0.1;

    /// <summary>
    /// Moves the selected items by <paramref name="delta"/> (world mm; y points down, so "up on screen" is −y), as if
    /// they had been dragged that far: the same limits apply (reference lines keep <see cref="MinGapMm"/>, points stay
    /// in order). Each call is one undo step unless <paramref name="continuing"/> (a held key's repeats join the
    /// first press). Returns false when nothing is selected or a drag is in progress.
    /// </summary>
    public bool NudgeSelected(Vec2 delta, bool continuing = false)
    {
        if (_dragging is not null || _selection.Count == 0) return false;
        if (!continuing || !CanUndo) PushUndo();
        // Like a group drag: the points in front (in the direction of the move) go first
        foreach (var h in _selection.OrderByDescending(h => h.Position.X * delta.X + h.Position.Y * delta.Y).ToList())
            Apply(h, h.Position + delta);
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Adds an outline point where <paramref name="world"/> is on an editable curve (SPEC 5, D18): a contour, the side
    /// view's sole line, the sole outline or the hand outline, between the two points around it. The new point is
    /// selected. Returns false when no curve is that close.
    /// </summary>
    public bool InsertPointAt(Vec2 world, double toleranceMm)
    {
        var bp = Blueprint;
        (HandleKind Kind, string? ContourId, int Segment, double Distance)? best = null;
        foreach (var (kind, contourId, pts, closed) in Curves())
        {
            var curve = closed ? CatmullRom.ToBeziersClosed(pts) : CatmullRom.ToBeziers(pts);
            for (int i = 0; i < curve.Count; i++)
            {
                double d = Enumerable.Range(0, 25).Min(k => Vec2.Distance(curve[i].At(k / 24.0), world));
                if (d < toleranceMm && (best is null || d < best.Value.Distance)) best = (kind, contourId, i, d);
            }
        }
        if (best is not { } b) return false;
        // Points kept in order along a line need room between their neighbours
        if (b.Kind == HandleKind.ControlPoint)
        {
            var c = bp.Contours[b.ContourId!];
            if (c.Points[b.Segment + 1].T - c.Points[b.Segment].T < 0.03) return false;
        }
        if (b.Kind == HandleKind.SoleProfile)
        {
            var prof = bp.FootSole.Profile;
            double lo = b.Segment > 0 ? prof[b.Segment - 1].U : 0, hi = b.Segment < prof.Count ? prof[b.Segment].U : 1;
            if (hi - lo < 0.05) return false;
        }

        PushUndo();
        int index = b.Segment + 1; // between point Segment and the next one
        switch (b.Kind)
        {
            case HandleKind.ControlPoint:
            {
                var c = bp.Contours[b.ContourId!];
                var a = c.Points[b.Segment];
                var n = c.Points[b.Segment + 1];
                c.Points.Insert(index, new ControlPoint(a.From, a.To, (a.T + n.T) / 2, (a.Offset + n.Offset) / 2));
                ShiftJawAnchor(b.ContourId!, index, +1);
                break;
            }
            case HandleKind.SoleProfile:
                // The curve's points include the two fixed ends: segment i runs between interior points i − 1 and i
                index = b.Segment;
                bp.FootSole.Profile.Insert(index, new SoleProfilePoint());
                break;
            case HandleKind.SoleOutline:
                bp.FootSole.Outline.Insert(index, new ShapePoint());
                break;
            case HandleKind.PalmPoint:
                bp.Palm.Points.Insert(index, new HandPoint());
                break;
        }
        // Place it exactly where clicked (and within its neighbours' order) as if it had been dragged there
        Rebuild();
        var handle = Scene.Handles.FirstOrDefault(h => h.Kind == b.Kind && h.ContourId == b.ContourId && h.Index == index);
        if (handle is not null)
        {
            if (b.Kind == HandleKind.SoleProfile)
            {
                // Its order along the foot comes from its neighbours; start between them
                var prof = bp.FootSole.Profile;
                double lo = index > 0 ? prof[index - 1].U : 0, hi = index < prof.Count - 1 ? prof[index + 1].U : 1;
                prof[index].U = (lo + hi) / 2;
            }
            Apply(handle, world);
            Rebuild();
            handle = FindSame(handle);
        }
        IsDirty = true;
        _selection.Clear();
        if (handle is not null) _selection.Add(handle);
        Selected = handle;
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    /// <summary>
    /// Deletes the selected outline points (SPEC 5, D18). The ends that hold a curve in place stay: a contour's two end
    /// points (on the joint lines) and the hand outline's two wrist corners; an outline keeps at least 3 points.
    /// Returns a message when some points could not be deleted, else null.
    /// </summary>
    public string? DeleteSelected()
    {
        var bp = Blueprint;
        var targets = _selection.Where(Groupable).ToList();
        if (targets.Count == 0) return null;
        int kept = 0;
        bool changed = false;
        foreach (var group in targets.GroupBy(h => (h.Kind, h.ContourId)))
        {
            var indices = group.Select(h => h.Index).Distinct().OrderByDescending(i => i).ToList();
            int count = group.Key.Kind switch
            {
                HandleKind.ControlPoint => bp.Contours[group.Key.ContourId!].Points.Count,
                HandleKind.SoleProfile => bp.FootSole.Profile.Count,
                HandleKind.SoleOutline => bp.FootSole.Outline.Count,
                _ => bp.Palm.Points.Count,
            };
            bool fixedEnds = group.Key.Kind is HandleKind.ControlPoint or HandleKind.PalmPoint;
            int min = group.Key.Kind switch { HandleKind.ControlPoint => 2, HandleKind.SoleProfile => 0, _ => 3 };
            foreach (int i in indices)
            {
                if ((fixedEnds && (i == 0 || i == count - 1)) || count <= min)
                {
                    kept++;
                    continue;
                }
                if (!changed) PushUndo();
                changed = true;
                switch (group.Key.Kind)
                {
                    case HandleKind.ControlPoint:
                        bp.Contours[group.Key.ContourId!].Points.RemoveAt(i);
                        ShiftJawAnchor(group.Key.ContourId!, i, -1);
                        break;
                    case HandleKind.SoleProfile: bp.FootSole.Profile.RemoveAt(i); break;
                    case HandleKind.SoleOutline: bp.FootSole.Outline.RemoveAt(i); break;
                    default: bp.Palm.Points.RemoveAt(i); break;
                }
                count--;
            }
        }
        if (changed)
        {
            IsDirty = true;
            Rebuild();
            _selection.Clear();
            Selected = null;
            Changed?.Invoke(this, EventArgs.Empty);
        }
        return kept == 0 ? null
            : $"{kept} 点は消せませんでした（輪郭の両端の点・手首の角の点は残します。輪郭は 3 点より少なくできません）。";
    }

    /// <summary>The editable curves of the scene in world space, through the points their handles stand for.</summary>
    private IEnumerable<(HandleKind Kind, string? ContourId, List<Vec2> Points, bool Closed)> Curves()
    {
        foreach (var g in Scene.Handles.Where(Groupable).GroupBy(h => (h.Kind, h.ContourId)))
        {
            var pts = g.OrderBy(h => h.Index).Select(h => h.Position).ToList();
            switch (g.Key.Kind)
            {
                case HandleKind.SoleProfile when FootGeometry.Frame(Blueprint) is { } f:
                {
                    // The sole line also runs through its two fixed ends
                    var all = FootGeometry.ProfilePoints(Blueprint, f);
                    pts.Insert(0, Scene.ToWorld(all[0], ViewKind.Side));
                    pts.Add(Scene.ToWorld(all[^1], ViewKind.Side));
                    yield return (g.Key.Kind, null, pts, false);
                    break;
                }
                case HandleKind.SoleProfile:
                    break;
                default:
                    if (pts.Count >= 2) yield return (g.Key.Kind, g.Key.ContourId, pts, g.Key.Kind == HandleKind.SoleOutline);
                    break;
            }
        }
    }

    /// <summary>After the scene is rebuilt: the selection's handles at their new positions; gone ones drop out.</summary>
    private void RefreshSelection()
    {
        var keep = _selection.Select(FindSame).Where(h => h is not null).Select(h => h!).ToList();
        _selection.Clear();
        _selection.AddRange(keep);
        Selected = Selected is null ? null : FindSame(Selected);
        if (Selected is null && _selection.Count > 0) Selected = _selection[^1];
    }

    /// <summary>Whether two handles grab the same item (positions may differ after a change).</summary>
    public static bool SameItem(Handle a, Handle b) =>
        a.Kind == b.Kind && a.ContourId == b.ContourId && a.Index == b.Index && a.Landmark == b.Landmark &&
        a.Joint == b.Joint && a.View == b.View;

    private void Apply(Handle h, Vec2 world)
    {
        // A drag may go on far off the drawing (the view panned with the wheel meanwhile): kept where a file can hold it
        world = new Vec2(DesignLimits.Clamp(world.X), DesignLimits.Clamp(world.Y));
        var bp = Blueprint;
        double y = -world.Y;
        switch (h.Kind)
        {
            case HandleKind.Landmark:
                SetLandmark(h.Landmark, y);
                break;
            case HandleKind.ControlPoint:
            {
                var c = bp.Contours[h.ContourId!];
                var p = c.Points[h.Index];
                // The end points stay on the joint centers' reference lines; only interior points move up and down
                if (h.Index > 0 && h.Index < c.Points.Count - 1)
                {
                    double y0 = bp.Y(p.From), y1 = bp.Y(p.To);
                    if (Math.Abs(y1 - y0) > 1e-9)
                    {
                        double lo = c.Points[h.Index - 1].T + 0.01, hi = c.Points[h.Index + 1].T - 0.01;
                        p.T = Math.Clamp((y - y0) / (y1 - y0), lo, hi);
                    }
                }
                double py = BlueprintGeometry.PointY(bp, p);
                double axis = BlueprintGeometry.AxisAt(bp, c.AxisFrom, c.AxisTo, c.View, py);
                double viewX = Scene.ViewX(world.X, c.View);
                double sign = c.Side == ContourSide.Positive ? 1 : -1;
                // The axis is found along the line between two joints: when they sit at almost the same height it runs
                // nearly flat and the distance from it can come out huge, so it is held within the design's limits
                p.Offset = Math.Max(MinOffsetMm, DesignLimits.Clamp(sign * (viewX - axis)));
                break;
            }
            case HandleKind.JointCenter:
            {
                var j = bp.Joints[h.Joint];
                j.YOffset = y - bp.Y(j.Landmark);
                if (h.View == ViewKind.Front)
                    j.X = j.Paired ? Math.Max(0, world.X) : 0;
                else
                    j.Z = Scene.ViewX(world.X, ViewKind.Side);
                break;
            }
            case HandleKind.JointDiameter:
            {
                var j = bp.Joints[h.Joint];
                j.Diameter = Math.Max(MinDiameterMm, 2 * Math.Abs(world.X - j.X));
                break;
            }
            case HandleKind.SoleProfile when FootGeometry.Frame(bp) is { } f:
            {
                var p = bp.FootSole.Profile[h.Index];
                double z = Scene.ViewX(world.X, ViewKind.Side);
                double span = f.ToeEndZ - f.HeelEndZ;
                if (Math.Abs(span) > 1e-6)
                    p.U = Math.Clamp((z - f.HeelEndZ) / span, ProfileMin(h.Index), ProfileMax(h.Index));
                p.Lift = Math.Max(0, y - bp.Y(LandmarkId.Sole));
                break;
            }
            case HandleKind.PalmPoint when HandGeometry.Frame(bp) is { } hf:
            {
                var q = HandGeometry.FromSide(hf, new Vec2(Scene.ViewX(world.X, ViewKind.Side), y));
                var p = bp.Palm.Points[h.Index];
                p.U = q.U;
                p.X = q.X;
                break;
            }
            case HandleKind.EyeCenter when bp.Eye is { } eye:
            {
                double span = bp.Y(LandmarkId.Crown) - bp.Y(LandmarkId.Chin);
                if (Math.Abs(span) > 1e-9) eye.T = Math.Clamp((y - bp.Y(LandmarkId.Chin)) / span, 0, 1);
                if (h.View == ViewKind.Front) eye.X = Math.Max(0, world.X);
                else eye.Z = Scene.ViewX(world.X, ViewKind.Side) - EyeGeometry.AxisZ(bp);
                break;
            }
            case HandleKind.JawPoint when bp.Face is { } face:
            {
                var list = h.View == ViewKind.Front ? face.JawFront : face.JawSide;
                var p = list[h.Index];
                p.T = FaceGeometry.T(bp, y);
                if (h.View == ViewKind.Front)
                    p.X = h.Index == list.Count - 1 ? 0 : Math.Max(0, world.X); // the chin stays on the center line
                else
                    p.X = Scene.ViewX(world.X, ViewKind.Side) - EyeGeometry.AxisZ(bp);
                break;
            }
            case HandleKind.BrowCenter when bp.Brow is { } brow:
                brow.T = FaceGeometry.T(bp, y);
                brow.X = Math.Max(0, world.X);
                break;
            case HandleKind.BrowTail when bp.Brow is { } brow:
            {
                var c = BrowGeometry.Center(bp, brow);
                brow.Width = Math.Clamp(2 * (world.X - c.X), 1, bp.Params.TotalHeight * 0.2);
                brow.Tilt = Math.Clamp(2 * (y - c.Y), -brow.Width, brow.Width);
                break;
            }
            case HandleKind.EarCenter when bp.Ear is { } ear:
                ear.T = FaceGeometry.T(bp, y);
                ear.Z = Scene.ViewX(world.X, ViewKind.Side) - EyeGeometry.AxisZ(bp);
                break;
            case HandleKind.EarSize when bp.Ear is { } ear:
                ear.Height = Math.Clamp(2 * (FaceGeometry.Y(bp, ear.T) - y), 1, bp.Params.TotalHeight * 0.2);
                break;
            case HandleKind.MouthCenter when bp.Face is { } face:
                face.MouthT = FaceGeometry.T(bp, y);
                if (h.View == ViewKind.Side) face.MouthZ = Scene.ViewX(world.X, ViewKind.Side) - EyeGeometry.AxisZ(bp);
                break;
            case HandleKind.MouthSize when bp.Face is { } face:
                face.MouthWidth = Math.Clamp(2 * Math.Abs(world.X), 1, bp.Params.TotalHeight * 0.15);
                break;
            case HandleKind.EyeSize when bp.Eye is { } eye:
                eye.Width = Math.Clamp(2 * Math.Abs(world.X - eye.X), 1, bp.Params.TotalHeight * 0.2);
                break;
            case HandleKind.SoleOutline when FootGeometry.Frame(bp) is { } f && !double.IsNaN(Scene.SoleCenterY):
            {
                var frac = FootGeometry.OutlineFraction(f, Scene.SoleFromWorld(world));
                var p = bp.FootSole.Outline[h.Index];
                p.U = frac.U;
                p.S = frac.S;
                break;
            }
        }
        IsDirty = true;
    }

    /// <summary>Sole-line points stay in order from heel to toe, a little apart and off the two ends.</summary>
    private double ProfileMin(int i) => i > 0 ? Blueprint.FootSole.Profile[i - 1].U + 0.02 : 0.02;
    private double ProfileMax(int i) => i < Blueprint.FootSole.Profile.Count - 1 ? Blueprint.FootSole.Profile[i + 1].U - 0.02 : 0.98;

    /// <summary>Moves a reference line, kept between its neighbors; the sole stays at 0 and the crown is the total height.</summary>
    public void SetLandmark(LandmarkId id, double y)
    {
        if (id == LandmarkId.Sole) return;
        // Kept between its neighbors in every chain it belongs to (the shoulder is in the body's and the arm's)
        double max = BlueprintGenerator.MaxTotalHeight, min = MinGapMm;
        foreach (var chain in Names.ChainsOf(id))
        {
            int i = chain.ToList().IndexOf(id);
            if (i > 0 && Blueprint.Landmarks.ContainsKey(chain[i - 1])) max = Math.Min(max, Blueprint.Y(chain[i - 1]) - MinGapMm);
            if (i < chain.Count - 1 && Blueprint.Landmarks.ContainsKey(chain[i + 1])) min = Math.Max(min, Blueprint.Y(chain[i + 1]) + MinGapMm);
        }
        y = Math.Clamp(y, min, Math.Max(min, max));
        Blueprint.Landmarks[id] = y;
        if (id == LandmarkId.Crown) Blueprint.Params.TotalHeight = y;
        IsDirty = true;
    }

    /// <summary>Values of the selected item for the numeric panel.</summary>
    public IReadOnlyList<EditableValue> SelectedValues()
    {
        if (_selection.Count > 1) return Array.Empty<EditableValue>();
        var h = Selected;
        var bp = Blueprint;
        if (h is null) return Array.Empty<EditableValue>();
        switch (h.Kind)
        {
            case HandleKind.Landmark:
                return new[] { Value("高さ（足裏から）", "mm", () => bp.Y(h.Landmark), v => SetLandmark(h.Landmark, v)) };
            case HandleKind.ControlPoint:
            {
                var c = bp.Contours[h.ContourId!];
                var p = c.Points[h.Index];
                var list = new List<EditableValue>();
                if (h.Index > 0 && h.Index < c.Points.Count - 1)
                    list.Add(Value($"{Names.Japanese(p.From)}→{Names.Japanese(p.To)} の位置", "%", () => p.T * 100,
                        v => p.T = Math.Clamp(v / 100, c.Points[h.Index - 1].T + 0.01, c.Points[h.Index + 1].T - 0.01)));
                list.Add(Value("軸からの距離", "mm", () => p.Offset, v => p.Offset = Math.Max(MinOffsetMm, v)));
                return list;
            }
            case HandleKind.JointCenter:
            case HandleKind.JointDiameter:
            {
                var j = bp.Joints[h.Joint];
                var list = new List<EditableValue>
                {
                    Value("直径", "mm", () => j.Diameter, v => j.Diameter = Math.Max(MinDiameterMm, v)),
                    Value($"高さ（{Names.Japanese(j.Landmark)}からのずれ）", "mm", () => j.YOffset, v => j.YOffset = v),
                };
                if (j.Paired) list.Add(Value("正面の位置（中心線から）", "mm", () => j.X, v => j.X = Math.Max(0, v)));
                list.Add(Value("側面の位置（＋が前）", "mm", () => j.Z, v => j.Z = v));
                return list;
            }
            case HandleKind.SoleProfile:
            {
                var p = bp.FootSole.Profile[h.Index];
                int i = h.Index;
                return new[]
                {
                    Value("かかと→つま先 の位置", "%", () => p.U * 100, v => p.U = Math.Clamp(v / 100, ProfileMin(i), ProfileMax(i))),
                    Value("足裏の線からの持ち上がり", "mm", () => p.Lift, v => p.Lift = Math.Max(0, v)),
                };
            }
            case HandleKind.PalmPoint:
            {
                var p = bp.Palm.Points[h.Index];
                return new[]
                {
                    Value("高さの位置（手首関節の中心 0〜指先 100）", "%", () => p.U * 100, v => p.U = Math.Clamp(v / 100, 0, 1)),
                    Value("手首関節の中心から（前・親指側＋、後ろ−）", "mm", () => p.X, v => p.X = v),
                };
            }
            case HandleKind.EyeCenter or HandleKind.EyeSize when bp.Eye is { } eye:
                return new[]
                {
                    Value("高さ（あご 0〜頭頂 100）", "%", () => eye.T * 100, v => eye.T = Math.Clamp(v / 100, 0, 1)),
                    Value("正面：中心線から目の中心まで", "mm", () => eye.X, v => eye.X = Math.Max(0, v)),
                    Value("側面：首関節の中心から前へ", "mm", () => eye.Z, v => eye.Z = v),
                    Value("目の幅（目頭〜目じり）", "mm", () => eye.Width, v => eye.Width = Math.Clamp(v, 1, bp.Params.TotalHeight * 0.2)),
                };
            case HandleKind.JawPoint when bp.Face is { } face:
            {
                bool front = h.View == ViewKind.Front;
                var list = front ? face.JawFront : face.JawSide;
                var p = list[h.Index];
                var values = new List<EditableValue>
                {
                    Value("高さ（あご 0〜頭頂 100、あごより下は −）", "%", () => p.T * 100, v => p.T = Math.Clamp(v / 100, FaceGeometry.MinT, 1)),
                };
                if (!front || h.Index < list.Count - 1)
                    values.Add(front
                        ? Value("中心線から", "mm", () => p.X, v => p.X = Math.Max(0, v))
                        : Value("首関節の中心から前へ", "mm", () => p.X, v => p.X = v));
                return values;
            }
            case HandleKind.BrowCenter or HandleKind.BrowTail when bp.Brow is { } brow:
                return new[]
                {
                    Value("高さ（あご 0〜頭頂 100）", "%", () => brow.T * 100, v => brow.T = Math.Clamp(v / 100, FaceGeometry.MinT, 1)),
                    Value("中心線から眉の真ん中まで", "mm", () => brow.X, v => brow.X = Math.Max(0, v)),
                    Value("眉の長さ（眉頭〜眉じり）", "mm", () => brow.Width, v => brow.Width = Math.Clamp(v, 1, bp.Params.TotalHeight * 0.2)),
                    Value("眉じりの上がり（下がりは −）", "mm", () => brow.Tilt, v => brow.Tilt = v),
                };
            case HandleKind.EarCenter or HandleKind.EarSize when bp.Ear is { } ear:
                return new[]
                {
                    Value("高さ（あご 0〜頭頂 100）", "%", () => ear.T * 100, v => ear.T = Math.Clamp(v / 100, FaceGeometry.MinT, 1)),
                    Value("側面：首関節の中心から前へ（後ろは −）", "mm", () => ear.Z, v => ear.Z = v),
                    Value("耳の高さ（上〜耳たぶ）", "mm", () => ear.Height, v => ear.Height = Math.Clamp(v, 1, bp.Params.TotalHeight * 0.2)),
                };
            case HandleKind.MouthCenter or HandleKind.MouthSize when bp.Face is { } face:
                return new[]
                {
                    Value("高さ（あご 0〜頭頂 100）", "%", () => face.MouthT * 100, v => face.MouthT = Math.Clamp(v / 100, FaceGeometry.MinT, 1)),
                    Value("口の幅", "mm", () => face.MouthWidth, v => face.MouthWidth = Math.Clamp(v, 1, bp.Params.TotalHeight * 0.15)),
                    Value("側面：首関節の中心から前へ", "mm", () => face.MouthZ, v => face.MouthZ = v),
                };
            case HandleKind.SoleOutline:
            {
                var p = bp.FootSole.Outline[h.Index];
                return new[]
                {
                    Value("長さ方向の位置（かかと 0〜つま先 100）", "%", () => p.U * 100, v => p.U = Math.Clamp(v / 100, 0, 1)),
                    Value("幅の割合（外側＋・内側−、正面図の一番広いところが 100）", "%", () => p.S * 100, v => p.S = Math.Clamp(v / 100, -1, 1)),
                };
            }
        }
        return Array.Empty<EditableValue>();
    }

    /// <summary>
    /// Buttons for the selected item: on a control point of the head's front outline or profile, "grow the jaw line
    /// out of this point" (D20); on a joint, or a contour's end point at a joint, fitting the joint and the outline of
    /// each part ending there to each other (D26).
    /// </summary>
    public IReadOnlyList<EditorAction> SelectedActions()
    {
        if (_selection.Count != 1 || Selected is not { } h) return Array.Empty<EditorAction>();
        var actions = new List<EditorAction>();
        if (h.Kind == HandleKind.ControlPoint && Blueprint.Face is { } face)
        {
            if (h.ContourId == FaceGeometry.AnchorContour(ViewKind.Front) && face.JawFrontFrom != h.Index)
                actions.Add(new EditorAction("あごの線（正面）をこの点から出す", () => SetJawAnchor(ViewKind.Front, h.Index)));
            if (h.ContourId == FaceGeometry.AnchorContour(ViewKind.Side) && face.JawSideFrom != h.Index)
                actions.Add(new EditorAction("あごの線（側面）をこの点から出す", () => SetJawAnchor(ViewKind.Side, h.Index)));
        }
        foreach (var end in JointEndsOf(h))
        {
            string joint = Names.Japanese(end.Joint);
            if (!_lockedParts.Contains(end.Part.Id))
                actions.Add(new EditorAction($"{end.Part.Name}の輪郭を{joint}の球に合わせる", () => FitContoursToJoint(end)));
            actions.Add(new EditorAction($"{joint}の球を{end.Part.Name}の輪郭に合わせる", () => FitJointToContours(end)));
        }
        return actions;
    }

    /// <summary>The joint ends a handle stands for: every part ending at a selected joint, or the part a contour end point closes.</summary>
    private IEnumerable<JointEnd> JointEndsOf(Handle h)
    {
        if (h.Kind is HandleKind.JointCenter or HandleKind.JointDiameter)
            return JointFit.EndsAt(h.Joint).Where(e => Blueprint.Joints.ContainsKey(e.Joint));
        if (h.Kind == HandleKind.ControlPoint && Blueprint.Contours.TryGetValue(h.ContourId!, out var c) &&
            JointFit.EndOfPoint(h.ContourId!, h.Index, c.Points.Count) is { } end && Blueprint.Joints.ContainsKey(end.Joint))
            return new[] { end };
        return Array.Empty<JointEnd>();
    }

    /// <summary>
    /// Puts the end points of <paramref name="end"/>'s part on the joint's circle in both views (D26). One undo step.
    /// Does nothing to a locked part. Returns false when nothing changed.
    /// </summary>
    public bool FitContoursToJoint(JointEnd end)
    {
        if (_lockedParts.Contains(end.Part.Id)) return false;
        PushUndo();
        if (JointFit.FitContoursToJoint(Blueprint, end, MinOffsetMm) == 0)
        {
            _undo.Pop();
            return false;
        }
        AfterFit();
        return true;
    }

    /// <summary>
    /// Sets the joint's diameter so its circle touches the nearest end point of <paramref name="end"/>'s part (D26): the
    /// ball stays inside the outline in both views. The center stays. One undo step. Returns false when nothing changed.
    /// </summary>
    public bool FitJointToContours(JointEnd end)
    {
        if (JointFit.DiameterFromContours(Blueprint, end) is not { } d || !Blueprint.Joints.TryGetValue(end.Joint, out var j))
            return false;
        PushUndo();
        j.Diameter = Math.Max(MinDiameterMm, DesignLimits.Clamp(d));
        AfterFit();
        return true;
    }

    private void AfterFit()
    {
        IsDirty = true;
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SetJawAnchor(ViewKind view, int index)
    {
        if (Blueprint.Face is not { } face) return;
        PushUndo();
        if (view == ViewKind.Front) face.JawFrontFrom = index; else face.JawSideFrom = index;
        IsDirty = true;
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Keeps the jaw on the same outline point when the head's outline gets a point inserted (<paramref name="delta"/>
    /// +1) or deleted (−1) at <paramref name="index"/>. A deleted anchor moves to the point that takes its place.
    /// </summary>
    private void ShiftJawAnchor(string contourId, int index, int delta)
    {
        if (Blueprint.Face is not { } face) return;
        int count = Blueprint.Contours.TryGetValue(contourId, out var c) ? c.Points.Count : 0;
        int Shift(int a)
        {
            if (delta > 0 && a >= index) a++;
            else if (delta < 0 && a > index) a--;
            return Math.Clamp(a, 0, Math.Max(0, count - 1));
        }
        if (contourId == FaceGeometry.AnchorContour(ViewKind.Front)) face.JawFrontFrom = Shift(face.JawFrontFrom);
        if (contourId == FaceGeometry.AnchorContour(ViewKind.Side)) face.JawSideFrom = Shift(face.JawSideFrom);
    }

    /// <summary>Title of the selected item for the panel.</summary>
    public string SelectedTitle()
    {
        var h = Selected;
        if (_selection.Count > 1) return $"{_selection.Count} 点を選択中（どれかをドラッグすると、まとめて動きます）";
        if (h is null) return "（点・線・関節をクリックして選択）";
        return h.Kind switch
        {
            HandleKind.Landmark => $"基準線：{Names.Japanese(h.Landmark)}",
            HandleKind.ControlPoint => $"制御点：{ContourName(h.ContourId!)} {h.Index + 1} 番目" + JawNote(h),
            HandleKind.JointCenter or HandleKind.JointDiameter => $"関節：{Names.Japanese(h.Joint)}",
            HandleKind.SoleProfile => $"足裏の線（側面） {h.Index + 1} 番目",
            HandleKind.SoleOutline => $"足裏の形 {h.Index + 1} 番目（長さは側面図、幅は正面図に合わせて伸び縮み）",
            HandleKind.EyeCenter => "仮の目（位置。正面は左右対称、型紙には細い線で印刷）",
            HandleKind.EyeSize => "仮の目（幅）",
            HandleKind.JawPoint => h.View == ViewKind.Front
                ? (h.Index == Blueprint.Face!.JawFront.Count - 1 ? "あごの線（正面）：あご先" : $"あごの線（正面） {h.Index + 1} 番目（左右対称）")
                : $"あごの線（側面） {h.Index + 1} 番目",
            HandleKind.BrowCenter => "眉の当たり（位置。左右対称、側面図は目の上に出ます）",
            HandleKind.BrowTail => "眉の当たり（長さと眉じりの上がり）",
            HandleKind.EarCenter => "耳の当たり（位置。正面図には頭の輪郭の両側に出ます）",
            HandleKind.EarSize => "耳の当たり（大きさ）",
            HandleKind.MouthCenter => "口の当たり（位置）",
            HandleKind.MouthSize => "口の当たり（幅）",
            HandleKind.PalmPoint => $"手（側面・手のひらの形） {h.Index + 1} 番目",
            _ => "",
        };
    }

    /// <summary>"(the jaw line grows out of here)" for the outline point a jaw is anchored to.</summary>
    private string JawNote(Handle h) => Blueprint.Face is { } face &&
        ((h.ContourId == FaceGeometry.AnchorContour(ViewKind.Front) && face.JawFrontFrom == h.Index) ||
         (h.ContourId == FaceGeometry.AnchorContour(ViewKind.Side) && face.JawSideFrom == h.Index))
        ? "（あごの線がここから出ています）"
        : "";

    private static string ContourName(string id) => PartCatalog.OfContour(id)?.ContourLabel(id) ?? id;

    private EditableValue Value(string label, string unit, Func<double> get, Action<double> set) =>
        new(label, unit, get, v =>
        {
            PushUndo();
            set(DesignLimits.Clamp(v)); // a typed 1e9 would make the saved file one the app refuses to open
            IsDirty = true;
            Rebuild();
            RefreshSelection();
            Changed?.Invoke(this, EventArgs.Empty);
        });

    /// <summary>Replaces the whole design (open, new, regenerate); undo returns to the previous one.</summary>
    public void Replace(Blueprint bp, bool keepUndo = true)
    {
        if (keepUndo) PushUndo();
        else { _undo.Clear(); _redo.Clear(); _knownImages.Clear(); }
        Blueprint = bp;
        RememberImages();
        Selected = null;
        _selection.Clear();
        Rebuild();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The design as JSON without the embedded image data, for undo.</summary>
    private string Snapshot()
    {
        var images = Blueprint.Images;
        Blueprint.Images = new();
        try { return BlueprintJson.Serialize(Blueprint); }
        finally { Blueprint.Images = images; }
    }

    // ---- Drafts behind the views (SPEC 5.1) ----

    /// <summary>A fit in progress: the user is clicking points on a draft.</summary>
    public sealed record PendingFit(ViewKind View, UnderlayFit Fit, double DistanceMm, List<Vec2> ViewPoints)
    {
        public int Needed => UnderlayMath.PointsNeeded(Fit);
    }

    public PendingFit? Fitting { get; private set; }

    /// <summary>Adds an image and shows it behind each of <paramref name="views"/>, placed as a starting point.</summary>
    public void ImportUnderlay(EmbeddedImage image, Underlay template, IEnumerable<ViewKind> views)
    {
        PushUndo();
        string id = "img-" + Guid.NewGuid().ToString("N")[..12];
        Blueprint.Images[id] = image;
        _knownImages[id] = image;
        foreach (var view in views)
        {
            var u = template.Clone();
            u.ImageId = id;
            UnderlayMath.PlaceInitially(u, image, Blueprint.Params.TotalHeight);
            Blueprint.Underlays[view] = u;
        }
        AfterUnderlayChange();
    }

    public void RemoveUnderlay(ViewKind view)
    {
        if (!Blueprint.Underlays.ContainsKey(view)) return;
        PushUndo();
        Blueprint.Underlays.Remove(view);
        if (Fitting?.View == view) Fitting = null;
        AfterUnderlayChange();
    }

    /// <summary>
    /// Changes display settings of a view's draft. Mirroring flips the image inside the same rectangle, so the
    /// draft stays where it is on screen.
    /// </summary>
    public void SetUnderlayDisplay(ViewKind view, bool? visible = null, double? opacity = null, bool? flipX = null)
    {
        if (!Blueprint.Underlays.TryGetValue(view, out var u)) return;
        PushUndo();
        if (visible is { } v) u.Visible = v;
        if (opacity is { } o) u.Opacity = Math.Clamp(o, 0.05, 1);
        if (flipX is { } f) u.FlipX = f;
        AfterUnderlayChange();
    }

    /// <summary>Starts a fit: the next clicks on the canvas go to <see cref="AddFitPoint"/>.</summary>
    public void StartFit(ViewKind view, UnderlayFit fit, double distanceMm = 0)
    {
        if (!Blueprint.Underlays.ContainsKey(view)) return;
        Fitting = new PendingFit(view, fit, distanceMm, new List<Vec2>());
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void CancelFit()
    {
        Fitting = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Records a clicked point (world mm) for the fit in progress and applies the fit once enough points are in.
    /// Returns an error message when the points cannot be used (the fit is then cancelled and nothing changes).
    /// </summary>
    public string? AddFitPoint(Vec2 world)
    {
        if (Fitting is not { } f) return null;
        f.ViewPoints.Add(new Vec2(world.X - Scene.ShiftOf(f.View), -world.Y));
        if (f.ViewPoints.Count < f.Needed)
        {
            Changed?.Invoke(this, EventArgs.Empty);
            return null;
        }
        Fitting = null;
        var u = Blueprint.Underlays[f.View];
        if (!Blueprint.Images.TryGetValue(u.ImageId, out var image))
        {
            Changed?.Invoke(this, EventArgs.Empty);
            return "この下書きの画像がファイルに入っていないため、合わせられません。下書きを読み込み直してください。";
        }
        var (pw, _) = UnderlayMath.PlaneSize(u, image);
        var before = u.Clone();
        PushUndo();
        try
        {
            UnderlayMath.Fit(u, pw, f.Fit, f.ViewPoints, Blueprint.Params.TotalHeight, f.DistanceMm);
            AfterUnderlayChange();
            return null;
        }
        catch (ArgumentException ex)
        {
            Blueprint.Underlays[f.View] = before;
            _undo.Pop();
            Changed?.Invoke(this, EventArgs.Empty);
            return ex.Message;
        }
    }

    /// <summary>World positions of the points clicked so far in the fit in progress.</summary>
    public IEnumerable<Vec2> FitPointsWorld() => Fitting is { } f
        ? f.ViewPoints.Select(p => new Vec2(p.X + Scene.ShiftOf(f.View), -p.Y)).ToList()
        : Enumerable.Empty<Vec2>();

    private ViewKind? _movingUnderlay;
    // The state before the move, kept back until the draft first moves: a Shift + click that moves nothing is no undo step
    private string? _undoBeforeMove;

    /// <summary>Starts moving the draft of the view under <paramref name="world"/> (Shift + drag); false when there is none.</summary>
    public bool BeginUnderlayMove(Vec2 world)
    {
        var view = Scene.ViewAt(world.X);
        if (!Blueprint.Underlays.TryGetValue(view, out var u) || !u.Visible) return false;
        _undoBeforeMove = Snapshot();
        _movingUnderlay = view;
        return true;
    }

    public void MoveUnderlayBy(Vec2 worldDelta)
    {
        if (_movingUnderlay is not { } view || (worldDelta.X == 0 && worldDelta.Y == 0)) return;
        if (_undoBeforeMove is not null)
        {
            PushUndo(_undoBeforeMove);
            _undoBeforeMove = null;
        }
        var u = Blueprint.Underlays[view];
        u.OffsetX = DesignLimits.Clamp(u.OffsetX + worldDelta.X);
        u.OffsetY = DesignLimits.Clamp(u.OffsetY - worldDelta.Y);
        AfterUnderlayChange();
    }

    public void EndUnderlayMove()
    {
        _movingUnderlay = null;
        _undoBeforeMove = null;
    }

    /// <summary>Ends the draft move in progress and puts the draft back where it was (Esc while moving it).</summary>
    public void CancelUnderlayMove()
    {
        bool moved = _movingUnderlay is not null && _undoBeforeMove is null;
        EndUnderlayMove();
        if (moved) UndoWithoutRedo();
    }

    /// <summary>Undo whose step is not offered for redo (a gesture taken back, not an edit undone).</summary>
    private void UndoWithoutRedo()
    {
        Undo();
        _redo.Pop();
    }

    /// <summary>Scale and position of a view's draft for the numeric panel.</summary>
    public IReadOnlyList<EditableValue> UnderlayValues(ViewKind view)
    {
        if (!Blueprint.Underlays.TryGetValue(view, out var u)) return Array.Empty<EditableValue>();
        string unit = u.IsRectified ? "倍" : "mm/px";
        return new[]
        {
            UnderlayValue("倍率", unit, () => u.Scale, v => u.Scale = Math.Max(UnderlayMath.MinScale, v)),
            UnderlayValue("左上の位置（横）", "mm", () => u.OffsetX, v => u.OffsetX = v),
            UnderlayValue("左上の位置（高さ）", "mm", () => u.OffsetY, v => u.OffsetY = v),
        };
    }

    private EditableValue UnderlayValue(string label, string unit, Func<double> get, Action<double> set) =>
        new(label, unit, get, v =>
        {
            PushUndo();
            set(DesignLimits.Clamp(v));
            AfterUnderlayChange();
        });

    /// <summary>Drops embedded images no draft uses any more (call before saving, to keep the file small).</summary>
    public void PruneImages()
    {
        var used = Blueprint.Underlays.Values.Select(u => u.ImageId).ToHashSet();
        foreach (var id in Blueprint.Images.Keys.Where(id => !used.Contains(id)).ToList())
            Blueprint.Images.Remove(id);
    }

    private void AfterUnderlayChange()
    {
        IsDirty = true;
        Rebuild();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Undo() => Swap(_undo, _redo);
    public void Redo() => Swap(_redo, _undo);

    private void Swap(Stack<string> from, Stack<string> to)
    {
        if (from.Count == 0) return;
        // Undo / redo in the middle of a drag (Ctrl+Z with the button held) ends the drag first: it would otherwise go
        // on moving items of the design just brought back
        EndDrag();
        EndUnderlayMove();
        to.Push(Snapshot());
        // Images are not in the snapshots (they are large and never change); keep the current ones
        var images = Blueprint.Images;
        Blueprint = BlueprintJson.Deserialize(from.Pop(), trusted: true);
        Blueprint.Images = images;
        // A draft coming back brings its image back, even if it was pruned or replaced away since
        foreach (var u in Blueprint.Underlays.Values)
            if (!images.ContainsKey(u.ImageId) && _knownImages.TryGetValue(u.ImageId, out var image))
                images[u.ImageId] = image;
        IsDirty = true;
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void PushUndo() => PushUndo(Snapshot());

    private void PushUndo(string before)
    {
        _undo.Push(before);
        _redo.Clear();
        if (_undo.Count > MaxUndo)
        {
            var keep = _undo.Take(MaxUndo).Reverse().ToList();
            _undo.Clear();
            foreach (var s in keep) _undo.Push(s);
        }
    }

    public void Rebuild() => Scene = EditorScene.Build(Blueprint, _hiddenParts, _lockedParts, _hiddenLabels);

    private readonly HashSet<string> _hiddenParts = new();
    private readonly HashSet<string> _lockedParts = new();

    /// <summary>Parts shown but not editable (display only: not saved, not affecting printing).</summary>
    public IReadOnlySet<string> LockedParts => _lockedParts;

    public void SetPartEditable(string partId, bool editable)
    {
        if (editable) _lockedParts.Remove(partId); else _lockedParts.Add(partId);
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Focus on one part (SPEC 5, D19): every part is shown, and all but this one are locked (drawn faint), so only its
    /// points can be grabbed while the parts around it stay in view. A one-off change of the show / edit settings, not
    /// a mode: changing a part's checkbox afterwards just changes that setting. Reference lines and joints stay editable
    /// (they belong to no part).
    /// </summary>
    public void FocusPart(string partId)
    {
        _hiddenParts.Clear();
        _lockedParts.Clear();
        foreach (var p in PartCatalog.All)
            if (p.Id != partId) _lockedParts.Add(p.Id);
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Every part shown and editable (the 全体 row's 集中).</summary>
    public void FocusAll()
    {
        _hiddenParts.Clear();
        _lockedParts.Clear();
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Parts hidden in the editor (display only: not saved, not affecting printing).</summary>
    public IReadOnlySet<string> HiddenParts => _hiddenParts;

    public void SetPartVisible(string partId, bool visible)
    {
        if (visible) _hiddenParts.Remove(partId); else _hiddenParts.Add(partId);
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private readonly HashSet<LabelKind> _hiddenLabels = new();

    /// <summary>Groups of guides left out of the editor (display only: not saved, not affecting printing).</summary>
    public IReadOnlySet<LabelKind> HiddenLabels => _hiddenLabels;

    /// <summary>
    /// Shows or hides a group of guides (SPEC 5): a reference line goes with its label and its grab handle, so a
    /// hidden line cannot be grabbed.
    /// </summary>
    public void SetLabelsVisible(LabelKind kind, bool visible)
    {
        if (!(visible ? _hiddenLabels.Remove(kind) : _hiddenLabels.Add(kind))) return;
        Rebuild();
        RefreshSelection();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Notify listeners after a change made directly to <see cref="Blueprint"/> (e.g. print settings).</summary>
    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private Handle? FindSame(Handle h) => Scene.Handles.FirstOrDefault(x => SameItem(x, h));
}
