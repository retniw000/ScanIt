using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using ScanIt.Core;

namespace ScanIt.Scanning;

public static class ImageUtil
{
    /// <summary>Turns whatever the scanner returned (JPEG, BMP, PNG, TIFF) into a JPEG page.</summary>
    public static PageImage ToPage(byte[] data, int dpi)
    {
        if (JpegInfo.TryRead(data, out int w, out int h, out int comps))
            return new PageImage(data, w, h, comps, dpi);

        using var ms = new MemoryStream(data);
        using var src = Image.FromStream(ms);
        using var bmp = new Bitmap(src.Width, src.Height, PixelFormat.Format24bppRgb);
        bmp.SetResolution(dpi, dpi);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.White);
            g.DrawImage(src, 0, 0, src.Width, src.Height);
        }
        return new PageImage(EncodeJpeg(bmp, 90), bmp.Width, bmp.Height, 3, dpi);
    }

    public static byte[] EncodeJpeg(Image img, long quality)
    {
        var codec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        using var ps = new EncoderParameters(1);
        ps.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
        using var ms = new MemoryStream();
        img.Save(ms, codec, ps);
        return ms.ToArray();
    }

    public static Bitmap Load(PageImage page)
    {
        using var ms = new MemoryStream(page.Jpeg);
        using var img = Image.FromStream(ms);
        return new Bitmap(img);
    }

    /// <summary>Downscaled copy for on-screen preview (full 600 dpi pages are huge).</summary>
    public static Bitmap CreatePreview(PageImage page, int maxSide)
    {
        using var ms = new MemoryStream(page.Jpeg);
        using var img = Image.FromStream(ms);
        double scale = Math.Min(1.0, (double)maxSide / Math.Max(img.Width, img.Height));
        int w = Math.Max(1, (int)(img.Width * scale)), h = Math.Max(1, (int)(img.Height * scale));
        var bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
        using var g = Graphics.FromImage(bmp);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.DrawImage(img, 0, 0, w, h);
        return bmp;
    }
}
