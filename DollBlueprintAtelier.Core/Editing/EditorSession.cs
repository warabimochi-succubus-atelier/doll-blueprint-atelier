using DollBlueprintAtelier.Geometry;
using DollBlueprintAtelier.Models;
using DollBlueprintAtelier.Proportions;
using DollBlueprintAtelier.Services;

namespace DollBlueprintAtelier.Editing;

/// <summary>A value shown in the selection panel (SPEC 5: every selected item can also be typed in mm).</summary>
public sealed record EditableValue(string Label, string Unit, Func<double> Get, Action<double> Set);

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
        Scene = EditorScene.Build(blueprint);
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
            // A reference line can be grabbed anywhere along it, but anything else nearby wins
            double d = h.Kind == HandleKind.Landmark && world.X >= h.Position.X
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

    public void Select(Handle? handle)
    {
        Selected = handle;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void BeginDrag(Handle handle)
    {
        PushUndo();
        _dragging = handle;
        Selected = handle;
    }

    public void DragTo(Vec2 world)
    {
        if (_dragging is null) return;
        Apply(_dragging, world);
        Rebuild();
        // Keep the selection on the same item (its position moved)
        Selected = FindSame(_dragging);
        _dragging = Selected ?? _dragging;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void EndDrag() => _dragging = null;

    private void Apply(Handle h, Vec2 world)
    {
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
                double viewX = world.X - (c.View == ViewKind.Side ? Scene.SideShift : 0);
                double sign = c.Side == ContourSide.Positive ? 1 : -1;
                p.Offset = Math.Max(MinOffsetMm, sign * (viewX - axis));
                break;
            }
            case HandleKind.JointCenter:
            {
                var j = bp.Joints[h.Joint];
                j.YOffset = y - bp.Y(j.Landmark);
                if (h.View == ViewKind.Front)
                    j.X = j.Paired ? Math.Max(0, world.X) : 0;
                else
                    j.Z = world.X - Scene.SideShift;
                break;
            }
            case HandleKind.JointDiameter:
            {
                var j = bp.Joints[h.Joint];
                j.Diameter = Math.Max(MinDiameterMm, 2 * Math.Abs(world.X - j.X));
                break;
            }
            case HandleKind.Section:
            {
                var s = bp.Sections[h.Index];
                double y0 = bp.Y(s.From), y1 = bp.Y(s.To);
                if (Math.Abs(y1 - y0) > 1e-9) s.T = Math.Clamp((y - y0) / (y1 - y0), 0.02, 0.98);
                break;
            }
        }
        IsDirty = true;
    }

    /// <summary>Moves a reference line, kept between its neighbors; the sole stays at 0 and the crown is the total height.</summary>
    public void SetLandmark(LandmarkId id, double y)
    {
        if (id == LandmarkId.Sole) return;
        var order = Names.LandmarksTopDown;
        int i = order.ToList().IndexOf(id);
        double max = i > 0 ? Blueprint.Y(order[i - 1]) - MinGapMm : BlueprintGenerator.MaxTotalHeight;
        double min = Blueprint.Y(order[i + 1]) + MinGapMm;
        y = Math.Clamp(y, min, max);
        Blueprint.Landmarks[id] = y;
        if (id == LandmarkId.Crown) Blueprint.Params.TotalHeight = y;
        IsDirty = true;
    }

    /// <summary>Values of the selected item for the numeric panel.</summary>
    public IReadOnlyList<EditableValue> SelectedValues()
    {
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
            case HandleKind.Section:
            {
                var s = bp.Sections[h.Index];
                return new[] { Value($"{Names.Japanese(s.From)}→{Names.Japanese(s.To)} の位置", "%", () => s.T * 100,
                    v => s.T = Math.Clamp(v / 100, 0.02, 0.98)) };
            }
        }
        return Array.Empty<EditableValue>();
    }

    /// <summary>Title of the selected item for the panel.</summary>
    public string SelectedTitle()
    {
        var h = Selected;
        if (h is null) return "（点・線・関節をクリックして選択）";
        return h.Kind switch
        {
            HandleKind.Landmark => $"基準線：{Names.Japanese(h.Landmark)}",
            HandleKind.ControlPoint => $"制御点：{ContourName(h.ContourId!)} {h.Index + 1} 番目",
            HandleKind.JointCenter or HandleKind.JointDiameter => $"関節：{Names.Japanese(h.Joint)}",
            HandleKind.Section => $"断面{Blueprint.Sections[h.Index].Label} の高さ",
            _ => "",
        };
    }

    private static string ContourName(string id) => id switch
    {
        "thigh.front.outer" => "太もも 正面・外側",
        "thigh.front.inner" => "太もも 正面・内側",
        "thigh.side.front" => "太もも 側面・前",
        "thigh.side.back" => "太もも 側面・後",
        _ => id,
    };

    private EditableValue Value(string label, string unit, Func<double> get, Action<double> set) =>
        new(label, unit, get, v =>
        {
            PushUndo();
            set(v);
            IsDirty = true;
            Rebuild();
            Selected = Selected is null ? null : FindSame(Selected) ?? Selected;
            Changed?.Invoke(this, EventArgs.Empty);
        });

    /// <summary>Replaces the whole design (open, new, regenerate); undo returns to the previous one.</summary>
    public void Replace(Blueprint bp, bool keepUndo = true)
    {
        if (keepUndo) PushUndo();
        else { _undo.Clear(); _redo.Clear(); }
        Blueprint = bp;
        Selected = null;
        Rebuild();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Undo() => Swap(_undo, _redo);
    public void Redo() => Swap(_redo, _undo);

    private void Swap(Stack<string> from, Stack<string> to)
    {
        if (from.Count == 0) return;
        to.Push(BlueprintJson.Serialize(Blueprint));
        Blueprint = BlueprintJson.Deserialize(from.Pop());
        IsDirty = true;
        Rebuild();
        Selected = Selected is null ? null : FindSame(Selected);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void PushUndo()
    {
        _undo.Push(BlueprintJson.Serialize(Blueprint));
        _redo.Clear();
        if (_undo.Count > MaxUndo)
        {
            var keep = _undo.Take(MaxUndo).Reverse().ToList();
            _undo.Clear();
            foreach (var s in keep) _undo.Push(s);
        }
    }

    public void Rebuild() => Scene = EditorScene.Build(Blueprint);

    /// <summary>Notify listeners after a change made directly to <see cref="Blueprint"/> (e.g. print settings).</summary>
    public void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private Handle? FindSame(Handle h) => Scene.Handles.FirstOrDefault(x =>
        x.Kind == h.Kind && x.ContourId == h.ContourId && x.Index == h.Index && x.Landmark == h.Landmark &&
        x.Joint == h.Joint && x.View == h.View);
}
