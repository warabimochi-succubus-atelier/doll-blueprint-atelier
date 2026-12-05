using DollBlueprintAtelier.Geometry;

namespace DollBlueprintAtelier.Imaging;

/// <summary>
/// Raw 32-bit pixels (4 bytes per pixel, rows top to bottom). The channel order is whatever the platform uses (BGRA
/// on WPF, RGBA in a browser canvas): the operations here treat the four channels alike. Decoding and encoding stay
/// on the platform side, so Core needs no image library.
/// </summary>
public sealed class PixelImage
{
    public PixelImage(int width, int height, byte[]? pixels = null)
    {
        int count = ByteCount(width, height);
        Width = width;
        Height = height;
        Pixels = pixels ?? new byte[count];
        if (Pixels.Length != count) throw new ArgumentException("画素の数が大きさと合いません。");
    }

    /// <summary>Bytes for <paramref name="width"/> × <paramref name="height"/> pixels, refusing sizes an array can't hold.</summary>
    /// <exception cref="ArgumentException">The size is not positive or too large.</exception>
    public static int ByteCount(int width, int height)
    {
        if (width <= 0 || height <= 0) throw new ArgumentException("画像の大きさが正しくありません。");
        long n = (long)width * height * 4;
        if (n > Array.MaxLength) throw new ArgumentException($"画像が大きすぎます（{width} × {height} px）。");
        return (int)n;
    }

    public int Width { get; }
    public int Height { get; }
    public byte[] Pixels { get; }
    public int Stride => Width * 4;

    /// <summary>Turns the image clockwise by <paramref name="quarterTurns"/> × 90°.</summary>
    public PixelImage Rotate(int quarterTurns)
    {
        int q = ((quarterTurns % 4) + 4) % 4;
        if (q == 0) return this;
        int w = q % 2 == 0 ? Width : Height, h = q % 2 == 0 ? Height : Width;
        var dst = new PixelImage(w, h);
        for (int y = 0; y < Height; y++)
            for (int x = 0; x < Width; x++)
            {
                (int nx, int ny) = q switch
                {
                    1 => (Height - 1 - y, x),
                    2 => (Width - 1 - x, Height - 1 - y),
                    _ => (y, Width - 1 - x),
                };
                Buffer.BlockCopy(Pixels, (y * Width + x) * 4, dst.Pixels, (ny * w + nx) * 4, 4);
            }
        return dst;
    }
}

/// <summary>Straightens a photographed rectangle into a top-down image (SPEC 5.1).</summary>
public static class Rectifier
{
    /// <summary>Upper limit of the straightened image's long side, px (keeps memory and time small).</summary>
    public const int MaxOutputPixels = 3000;
    public const double PreferredPixelsPerMm = 8;

    /// <summary>Resolution used for a rectangle of the given size.</summary>
    public static double PixelsPerMm(double widthMm, double heightMm) =>
        Math.Min(PreferredPixelsPerMm, MaxOutputPixels / Math.Max(widthMm, heightMm));

    /// <summary>
    /// The part of <paramref name="src"/> inside <paramref name="corners"/> (TL, TR, BR, BL in source pixels) as a
    /// <paramref name="widthMm"/> × <paramref name="heightMm"/> rectangle seen from straight above, at
    /// <see cref="PixelsPerMm"/>. Bilinear sampling; outside the source is white.
    /// </summary>
    public static PixelImage Rectify(PixelImage src, IReadOnlyList<Vec2> corners, double widthMm, double heightMm)
    {
        double ppm = PixelsPerMm(widthMm, heightMm);
        int w = Math.Max(1, (int)Math.Round(widthMm * ppm)), h = Math.Max(1, (int)Math.Round(heightMm * ppm));
        var toSource = Homography.RectToQuad(widthMm, heightMm, corners);
        var dst = new PixelImage(w, h);
        Parallel.For(0, h, y =>
        {
            for (int x = 0; x < w; x++)
            {
                var p = toSource.Map(new Vec2((x + 0.5) / ppm, (y + 0.5) / ppm));
                Sample(src, p.X - 0.5, p.Y - 0.5, dst.Pixels, (y * w + x) * 4);
            }
        });
        return dst;
    }

    private static void Sample(PixelImage src, double fx, double fy, byte[] dst, int di)
    {
        if (fx < -1 || fy < -1 || fx > src.Width || fy > src.Height)
        {
            dst[di] = dst[di + 1] = dst[di + 2] = dst[di + 3] = 255;
            return;
        }
        int x0 = (int)Math.Floor(fx), y0 = (int)Math.Floor(fy);
        double tx = fx - x0, ty = fy - y0;
        for (int c = 0; c < 4; c++)
        {
            double v00 = Px(src, x0, y0, c), v10 = Px(src, x0 + 1, y0, c);
            double v01 = Px(src, x0, y0 + 1, c), v11 = Px(src, x0 + 1, y0 + 1, c);
            double v = (v00 * (1 - tx) + v10 * tx) * (1 - ty) + (v01 * (1 - tx) + v11 * tx) * ty;
            dst[di + c] = (byte)Math.Clamp(Math.Round(v), 0, 255);
        }
    }

    private static byte Px(PixelImage img, int x, int y, int c)
    {
        x = Math.Clamp(x, 0, img.Width - 1);
        y = Math.Clamp(y, 0, img.Height - 1);
        return img.Pixels[(y * img.Width + x) * 4 + c];
    }
}
