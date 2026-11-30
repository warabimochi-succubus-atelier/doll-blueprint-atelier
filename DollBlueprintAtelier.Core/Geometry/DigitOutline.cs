namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// Outline points around a finger or a toe (SPEC 6.3, D14). Used only to build the default hand and sole outlines (and
/// to convert older files); after that the outline is a plain list of points edited like any other.
/// </summary>
public static class DigitOutline
{
    private static readonly double S45 = Math.Sqrt(0.5);

    /// <summary>
    /// Points around a digit whose center line runs through <paramref name="spine"/> (base first, tip last, knuckles
    /// between), <paramref name="width"/> wide: the base corner on the side opposite the normal, that side at each
    /// knuckle, a round tip (two 45° points and the tip), the normal's side back to its base corner. The normal is the
    /// direction turned a quarter turn: (−d.y, d.x).
    /// </summary>
    public static List<Vec2> Points(IReadOnlyList<Vec2> spine, double width)
    {
        if (spine.Count < 2) return new List<Vec2>(spine);
        var dirs = new List<Vec2>();
        for (int i = 1; i < spine.Count; i++)
        {
            var v = spine[i] - spine[i - 1];
            dirs.Add(v / Math.Max(v.Length, 1e-9));
        }
        double r = width / 2;
        var d = dirs[^1];
        var n = NormalOf(d);
        double lastLen = Vec2.Distance(spine[^2], spine[^1]);
        var center = spine[^1] - d * Math.Min(r, lastLen);

        var pts = Side(spine, dirs, -1, r, center);
        pts.Add(center + (n * -S45 + d * S45) * r);
        pts.Add(center + d * r);
        pts.Add(center + (n * S45 + d * S45) * r);
        var other = Side(spine, dirs, 1, r, center);
        other.Reverse();
        pts.AddRange(other);
        return pts;
    }

    /// <summary>
    /// Appends a digit's points to an outline. Next to the previous digit, the two base corners that meet in the cleft
    /// become one point between them, so the curve does not loop there.
    /// </summary>
    public static void Append(List<Vec2> outline, IReadOnlyList<Vec2> digit, bool afterDigit)
    {
        if (afterDigit && outline.Count > 0 && digit.Count > 0)
        {
            outline[^1] = Vec2.Lerp(outline[^1], digit[0], 0.5);
            outline.AddRange(digit.Skip(1));
        }
        else outline.AddRange(digit);
    }

    private static Vec2 NormalOf(Vec2 d) => new(-d.Y, d.X);

    /// <summary>
    /// One side from the base corner to where the round tip starts: offset by half the width at the base, at each
    /// knuckle (along the bisector, so the width holds through a bend) and at the tip arc's center.
    /// </summary>
    private static List<Vec2> Side(IReadOnlyList<Vec2> spine, IReadOnlyList<Vec2> dirs, int side, double r, Vec2 center)
    {
        double off = r * side;
        var pts = new List<Vec2> { spine[0] + NormalOf(dirs[0]) * off };
        for (int k = 1; k < dirs.Count; k++)
        {
            var a = NormalOf(dirs[k - 1]);
            var b = NormalOf(dirs[k]);
            var m = a + b;
            m = m.Length < 1e-6 ? b : m / m.Length;
            double cos = Math.Max(0.5, m.X * b.X + m.Y * b.Y);
            pts.Add(spine[k] + m * (off / cos));
        }
        pts.Add(center + NormalOf(dirs[^1]) * off);
        return pts;
    }
}
