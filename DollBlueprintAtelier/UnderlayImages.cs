using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DollBlueprintAtelier.Imaging;
using DollBlueprintAtelier.Models;

namespace DollBlueprintAtelier;

/// <summary>
/// Image decoding and encoding for drafts (SPEC 5.1) on WPF. The geometry (straightening, placement) is in Core; this
/// only turns files into pixels and back.
/// </summary>
public static class UnderlayImages
{
    public const int MaxLongSide = 3000;

    /// <summary>
    /// Largest embedded image (long side, px) <see cref="Decode"/> accepts. The app itself stores at most
    /// <see cref="MaxLongSide"/>; a file from elsewhere could hold a small PNG that expands to gigabytes.
    /// </summary>
    public const int MaxEmbeddedLongSide = 6000;

    /// <summary>
    /// Largest image file <see cref="Load"/> accepts before shrinking it: room for big phone and scanner images, while
    /// refusing one that would need gigabytes to open.
    /// </summary>
    public const int MaxSourceLongSide = 20000;
    public const long MaxSourcePixels = 150_000_000;
    public const string FileFilter = "画像 (*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.webp;*.heic)|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.webp;*.heic|すべてのファイル|*.*";

    /// <summary>
    /// Reads an image file for embedding: turned upright by its EXIF orientation (phone photos), shrunk to at most
    /// <see cref="MaxLongSide"/> px on the long side, and stored as JPEG.
    /// </summary>
    /// <exception cref="NotSupportedException">The file is not an image Windows can read.</exception>
    public static EmbeddedImage Load(string path)
    {
        BitmapFrame frame;
        try
        {
            using var fs = File.OpenRead(path);
            CheckSize(fs, MaxSourceLongSide, MaxSourcePixels);
            fs.Position = 0;
            var decoder = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            frame = decoder.Frames[0];
        }
        catch (Exception ex) when (ex is FileFormatException or NotSupportedException or ArgumentException or InvalidOperationException
                                       or OverflowException or OutOfMemoryException)
        {
            throw new NotSupportedException("この画像は読み込めません（JPEG・PNG などにしてください）: " + ex.Message, ex);
        }

        BitmapSource bmp = frame;
        int orientation = ReadOrientation(frame);
        bmp = ApplyOrientation(bmp, orientation);

        double scale = Math.Min(1.0, MaxLongSide / (double)Math.Max(bmp.PixelWidth, bmp.PixelHeight));
        if (scale < 1) bmp = new TransformedBitmap(bmp, new ScaleTransform(scale, scale));
        bmp = new FormatConvertedBitmap(bmp, PixelFormats.Bgr24, null, 0);

        var enc = new JpegBitmapEncoder { QualityLevel = 90 };
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var ms = new MemoryStream();
        enc.Save(ms);
        return new EmbeddedImage
        {
            FileName = Path.GetFileName(path),
            MediaType = "image/jpeg",
            PixelWidth = bmp.PixelWidth,
            PixelHeight = bmp.PixelHeight,
            Data = Convert.ToBase64String(ms.ToArray()),
        };
    }

    /// <summary>
    /// Reads only the image's header, so an oversized image is refused before its pixels are allocated (a small file
    /// can expand to gigabytes).
    /// </summary>
    /// <exception cref="NotSupportedException">The image is empty or larger than the limits.</exception>
    private static void CheckSize(Stream stream, int maxLongSide, long maxPixels)
    {
        var probe = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        if (probe.Frames.Count == 0) throw new NotSupportedException("画像が空です。");
        var f = probe.Frames[0];
        if (f.PixelWidth <= 0 || f.PixelHeight <= 0 || Math.Max(f.PixelWidth, f.PixelHeight) > maxLongSide ||
            (long)f.PixelWidth * f.PixelHeight > maxPixels)
            throw new NotSupportedException($"画像が大きすぎます（{f.PixelWidth} × {f.PixelHeight} px）。");
    }

    private static int ReadOrientation(BitmapFrame frame)
    {
        try
        {
            if (frame.Metadata is BitmapMetadata md && md.ContainsQuery("System.Photo.Orientation") &&
                md.GetQuery("System.Photo.Orientation") is ushort o)
                return o;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException or ArgumentException)
        {
            // No readable metadata: use the image as it is
        }
        return 1;
    }

    /// <summary>EXIF orientation 1–8 → upright image.</summary>
    private static BitmapSource ApplyOrientation(BitmapSource bmp, int orientation)
    {
        Transform? t = orientation switch
        {
            2 => new ScaleTransform(-1, 1),
            3 => new RotateTransform(180),
            4 => new ScaleTransform(1, -1),
            5 => new TransformGroup { Children = { new RotateTransform(90), new ScaleTransform(-1, 1) } },
            6 => new RotateTransform(90),
            7 => new TransformGroup { Children = { new RotateTransform(270), new ScaleTransform(-1, 1) } },
            8 => new RotateTransform(270),
            _ => null,
        };
        return t is null ? bmp : new TransformedBitmap(bmp, t);
    }

    /// <exception cref="NotSupportedException">The image is larger than <see cref="MaxEmbeddedLongSide"/>.</exception>
    public static BitmapSource Decode(EmbeddedImage image)
    {
        byte[] bytes = Convert.FromBase64String(image.Data);

        using (var header = new MemoryStream(bytes, writable: false))
            CheckSize(header, MaxEmbeddedLongSide, (long)MaxEmbeddedLongSide * MaxEmbeddedLongSide);

        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.StreamSource = new MemoryStream(bytes, writable: false);
        bi.EndInit();
        bi.Freeze();
        return bi;
    }

    public static PixelImage ToPixels(BitmapSource src)
    {
        var bgra = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var px = new byte[PixelImage.ByteCount(bgra.PixelWidth, bgra.PixelHeight)];
        bgra.CopyPixels(px, bgra.PixelWidth * 4, 0);
        return new PixelImage(bgra.PixelWidth, bgra.PixelHeight, px);
    }

    public static BitmapSource ToBitmap(PixelImage img)
    {
        var bmp = BitmapSource.Create(img.Width, img.Height, 96, 96, PixelFormats.Bgra32, null, img.Pixels, img.Stride);
        bmp.Freeze();
        return bmp;
    }

    /// <summary>The image as the draft's plane: rotated, then straightened when the draft has corners.</summary>
    public static BitmapSource Plane(EmbeddedImage image, Underlay u)
    {
        var pixels = ToPixels(Decode(image)).Rotate(u.Rotation);
        if (u.IsRectified) pixels = Rectifier.Rectify(pixels, u.Corners!, u.RectWidthMm, u.RectHeightMm);
        return ToBitmap(pixels);
    }

    // null: the image could not be read, remembered so it is not decoded again on every frame
    private static readonly Dictionary<string, BitmapSource?> Cache = new();

    /// <summary>
    /// <see cref="Plane"/>, kept while its inputs stay the same (straightening takes a moment); null when the image
    /// is broken or too large, which is also kept, so a broken draft costs one try instead of one per redraw.
    /// </summary>
    public static BitmapSource? CachedPlane(EmbeddedImage image, Underlay u)
    {
        string key = $"{u.ImageId}|{u.Rotation}|{u.RectWidthMm}|{u.RectHeightMm}|" +
                     (u.Corners is null ? "-" : string.Join(";", u.Corners.Select(c => $"{c.X:0.##},{c.Y:0.##}")));
        if (!Cache.TryGetValue(key, out var bmp))
        {
            if (Cache.Count > 8) Cache.Clear();
            try
            {
                bmp = Plane(image, u);
            }
            catch (Exception ex) when (ex is NotSupportedException or ArgumentException or FormatException or InvalidOperationException
                                           or OverflowException or OutOfMemoryException or IOException)
            {
                bmp = null;
            }
            Cache[key] = bmp;
        }
        return bmp;
    }

    public static Size SizeOf(BitmapSource b) => new(b.PixelWidth, b.PixelHeight);
}
