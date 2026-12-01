using System.Windows.Media;
using System.Windows.Media.Imaging;
using ScanIt.Core;
using DrawingBitmap = System.Drawing.Bitmap;
using DrawingPixelFormat = System.Drawing.Imaging.PixelFormat;
using ImageLockMode = System.Drawing.Imaging.ImageLockMode;

namespace ScanIt.Scanning;

/// <summary>
/// Image handling through WIC (Windows Imaging Component). WIC can decode JPEGs at a reduced
/// size, which keeps previews fast and memory-friendly even for 1200 dpi pages (~140 MP).
/// </summary>
public static class ImageUtil
{
    /// <summary>Turns whatever the scanner returned (JPEG, BMP, PNG, TIFF) into a JPEG page.</summary>
    public static PageImage ToPage(byte[] data, int dpi)
    {
        if (JpegInfo.TryRead(data, out int w, out int h, out int comps))
            return new PageImage(data, w, h, comps, dpi);

        using var input = new MemoryStream(data);
        BitmapSource src = BitmapFrame.Create(input, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);

        var target = IsGray(src) ? PixelFormats.Gray8 : PixelFormats.Bgr24;
        if (src.Format != target)
            src = new FormatConvertedBitmap(src, target, null, 0);

        var encoder = new JpegBitmapEncoder { QualityLevel = 90 };
        encoder.Frames.Add(BitmapFrame.Create(src));
        using var output = new MemoryStream();
        encoder.Save(output);
        byte[] jpeg = output.ToArray();

        JpegInfo.TryRead(jpeg, out w, out h, out comps);
        return new PageImage(jpeg, w, h, comps, dpi);
    }

    static bool IsGray(BitmapSource src)
    {
        var f = src.Format;
        if (f == PixelFormats.Gray8 || f == PixelFormats.Gray16 || f == PixelFormats.Gray4 ||
            f == PixelFormats.Gray2 || f == PixelFormats.BlackWhite || f == PixelFormats.Gray32Float)
            return true;
        var palette = src.Palette;
        return palette != null && palette.Colors.Count > 0 && palette.Colors.All(c => c.R == c.G && c.G == c.B);
    }

    /// <summary>Downscaled copy for on-screen preview / thumbnails.</summary>
    public static DrawingBitmap CreatePreview(PageImage page, int maxSide)
    {
        using var ms = new MemoryStream(page.Jpeg);
        var bi = new BitmapImage();
        bi.BeginInit();
        bi.CacheOption = BitmapCacheOption.OnLoad;
        bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        bi.StreamSource = ms;
        if (page.Width >= page.Height) bi.DecodePixelWidth = Math.Min(maxSide, Math.Max(1, page.Width));
        else bi.DecodePixelHeight = Math.Min(maxSide, Math.Max(1, page.Height));
        bi.EndInit();
        bi.Freeze();

        var src = new FormatConvertedBitmap(bi, PixelFormats.Bgr32, null, 0);
        int w = src.PixelWidth, h = src.PixelHeight;
        var bmp = new DrawingBitmap(w, h, DrawingPixelFormat.Format32bppRgb);
        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, DrawingPixelFormat.Format32bppRgb);
        try
        {
            src.CopyPixels(System.Windows.Int32Rect.Empty, data.Scan0, data.Stride * h, data.Stride);
        }
        finally
        {
            bmp.UnlockBits(data);
        }
        return bmp;
    }

    public static void SavePng(PageImage page, string path)
    {
        using var ms = new MemoryStream(page.Jpeg);
        var frame = BitmapFrame.Create(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(frame);
        using var fs = File.Create(path);
        encoder.Save(fs);
    }
}
