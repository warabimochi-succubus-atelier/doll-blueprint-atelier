namespace DollBlueprintAtelier.Geometry;

/// <summary>A 2D point or vector, mm.</summary>
public readonly record struct Vec2(double X, double Y)
{
    public static Vec2 operator +(Vec2 a, Vec2 b) => new(a.X + b.X, a.Y + b.Y);
    public static Vec2 operator -(Vec2 a, Vec2 b) => new(a.X - b.X, a.Y - b.Y);
    public static Vec2 operator *(Vec2 a, double k) => new(a.X * k, a.Y * k);
    public static Vec2 operator *(double k, Vec2 a) => new(a.X * k, a.Y * k);
    public static Vec2 operator /(Vec2 a, double k) => new(a.X / k, a.Y / k);
    public double Length => Math.Sqrt(X * X + Y * Y);
    public static double Distance(Vec2 a, Vec2 b) => (a - b).Length;
    public static Vec2 Lerp(Vec2 a, Vec2 b, double t) => a + (b - a) * t;
    public override string ToString() => $"({X:0.###}, {Y:0.###})";
}

/// <summary>One cubic Bézier segment.</summary>
public readonly record struct CubicBezier(Vec2 P0, Vec2 C1, Vec2 C2, Vec2 P1)
{
    public Vec2 At(double t)
    {
        double u = 1 - t;
        return P0 * (u * u * u) + C1 * (3 * u * u * t) + C2 * (3 * u * t * t) + P1 * (t * t * t);
    }
}

/// <summary>Axis-aligned rectangle (mm).</summary>
public readonly record struct RectMm(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;
    public double Bottom => Y + Height;

    public static RectMm FromPoints(IEnumerable<Vec2> points)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in points)
        {
            minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y);
            maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y);
        }
        return minX > maxX ? default : new RectMm(minX, minY, maxX - minX, maxY - minY);
    }

    public RectMm Union(RectMm o)
    {
        double x = Math.Min(X, o.X), y = Math.Min(Y, o.Y);
        return new RectMm(x, y, Math.Max(Right, o.Right) - x, Math.Max(Bottom, o.Bottom) - y);
    }

    public RectMm Inflate(double d) => new(X - d, Y - d, Width + 2 * d, Height + 2 * d);
}
