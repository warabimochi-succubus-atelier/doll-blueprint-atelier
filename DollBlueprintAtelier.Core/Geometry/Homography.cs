namespace DollBlueprintAtelier.Geometry;

/// <summary>
/// Projective transform of the plane (SPEC 5.1): straightens a photo of a rectangle taken at an angle.
/// x' = (h0 x + h1 y + h2) / (h6 x + h7 y + 1), y' = (h3 x + h4 y + h5) / (h6 x + h7 y + 1).
/// </summary>
public sealed class Homography
{
    private readonly double[] _h;

    private Homography(double[] h) => _h = h;

    /// <summary>The transform taking each <paramref name="from"/> point to the matching <paramref name="to"/> point.</summary>
    /// <exception cref="ArgumentException">Fewer than 4 points, or 3 of them on one line.</exception>
    public static Homography FromPoints(IReadOnlyList<Vec2> from, IReadOnlyList<Vec2> to)
    {
        if (from.Count != 4 || to.Count != 4) throw new ArgumentException("4 点が必要です。");
        var a = new double[8, 9];
        for (int i = 0; i < 4; i++)
        {
            double x = from[i].X, y = from[i].Y, u = to[i].X, v = to[i].Y;
            int r = 2 * i;
            a[r, 0] = x; a[r, 1] = y; a[r, 2] = 1; a[r, 6] = -x * u; a[r, 7] = -y * u; a[r, 8] = u;
            a[r + 1, 3] = x; a[r + 1, 4] = y; a[r + 1, 5] = 1; a[r + 1, 6] = -x * v; a[r + 1, 7] = -y * v; a[r + 1, 8] = v;
        }
        return new Homography(Solve(a));
    }

    /// <summary>Maps the corners of a <paramref name="width"/> × <paramref name="height"/> rectangle (TL, TR, BR, BL) to <paramref name="quad"/>.</summary>
    public static Homography RectToQuad(double width, double height, IReadOnlyList<Vec2> quad)
    {
        EnsureConvexQuad(quad);
        return FromPoints(new[] { new Vec2(0, 0), new Vec2(width, 0), new Vec2(width, height), new Vec2(0, height) }, quad);
    }

    /// <summary>
    /// Checks that four corners, taken in order, form a convex quadrilateral (no three on a line, not crossed).
    /// A rectangle photographed from any angle always does; clicking the corners in the wrong order does not.
    /// </summary>
    /// <exception cref="ArgumentException">With a message for the user.</exception>
    public static void EnsureConvexQuad(IReadOnlyList<Vec2> quad)
    {
        if (quad.Count != 4) throw new ArgumentException("4 つの角が必要です。");
        double size = Math.Max(RectMm.FromPoints(quad).Width, RectMm.FromPoints(quad).Height);
        int sign = 0;
        for (int i = 0; i < 4; i++)
        {
            Vec2 a = quad[i], b = quad[(i + 1) % 4], c = quad[(i + 2) % 4];
            double cross = (b.X - a.X) * (c.Y - b.Y) - (b.Y - a.Y) * (c.X - b.X);
            if (Math.Abs(cross) < 1e-3 * size * size)
                throw new ArgumentException("3 つの角が一直線に並んでいます。長方形の 4 つの角をクリックしてください。");
            int s = Math.Sign(cross);
            if (sign != 0 && s != sign)
                throw new ArgumentException("角の順番が正しくありません。左上→右上→右下→左下の順にクリックしてください。");
            sign = s;
        }
    }

    public Vec2 Map(Vec2 p)
    {
        double w = _h[6] * p.X + _h[7] * p.Y + 1;
        return new Vec2((_h[0] * p.X + _h[1] * p.Y + _h[2]) / w, (_h[3] * p.X + _h[4] * p.Y + _h[5]) / w);
    }

    /// <summary>Gaussian elimination with partial pivoting on the 8 × 9 augmented matrix.</summary>
    private static double[] Solve(double[,] a)
    {
        const int n = 8;
        for (int c = 0; c < n; c++)
        {
            int pivot = c;
            for (int r = c + 1; r < n; r++)
                if (Math.Abs(a[r, c]) > Math.Abs(a[pivot, c])) pivot = r;
            if (Math.Abs(a[pivot, c]) < 1e-12)
                throw new ArgumentException("4 点のうち 3 点が一直線に並んでいるか、同じ点があります。");
            if (pivot != c)
                for (int k = 0; k <= n; k++) (a[c, k], a[pivot, k]) = (a[pivot, k], a[c, k]);
            for (int r = 0; r < n; r++)
            {
                if (r == c) continue;
                double f = a[r, c] / a[c, c];
                if (f == 0) continue;
                for (int k = c; k <= n; k++) a[r, k] -= f * a[c, k];
            }
        }
        var h = new double[n];
        for (int i = 0; i < n; i++) h[i] = a[i, n] / a[i, i];
        return h;
    }
}
