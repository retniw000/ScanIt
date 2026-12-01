using System.Globalization;
using System.Text;

namespace ScanIt.Core;

/// <summary>Writes a PDF with one JPEG image per page (no external libraries).</summary>
public static class PdfWriter
{
    public static void Write(string path, IReadOnlyList<PageImage> pages)
    {
        using var fs = File.Create(path);
        Write(fs, pages);
    }

    public static void Write(Stream s, IReadOnlyList<PageImage> pages)
    {
        if (pages.Count == 0) throw new ArgumentException("No pages to save.");

        int n = pages.Count;
        int totalObjects = 2 + 3 * n;
        var offsets = new long[totalObjects + 1];
        long start = s.Position;

        void W(string text) => s.Write(Encoding.ASCII.GetBytes(text));
        static string F(double d) => d.ToString("0.###", CultureInfo.InvariantCulture);

        W("%PDF-1.4\n");
        s.Write([(byte)'%', 0xE2, 0xE3, 0xCF, 0xD3, (byte)'\n']);

        offsets[1] = s.Position - start;
        W("1 0 obj\n<< /Type /Catalog /Pages 2 0 R >>\nendobj\n");

        string kids = string.Join(" ", Enumerable.Range(0, n).Select(i => $"{3 + i * 3} 0 R"));
        offsets[2] = s.Position - start;
        W($"2 0 obj\n<< /Type /Pages /Kids [{kids}] /Count {n} >>\nendobj\n");

        for (int i = 0; i < n; i++)
        {
            var p = pages[i];
            int pageObj = 3 + i * 3, contentObj = pageObj + 1, imageObj = pageObj + 2;
            int dpi = p.Dpi > 0 ? p.Dpi : 300;
            string w = F(p.Width * 72.0 / dpi), h = F(p.Height * 72.0 / dpi);

            offsets[pageObj] = s.Position - start;
            W($"{pageObj} 0 obj\n<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {w} {h}] " +
              $"/Resources << /XObject << /Im0 {imageObj} 0 R >> >> /Contents {contentObj} 0 R >>\nendobj\n");

            string content = $"q {w} 0 0 {h} 0 0 cm /Im0 Do Q\n";
            offsets[contentObj] = s.Position - start;
            W($"{contentObj} 0 obj\n<< /Length {content.Length} >>\nstream\n{content}endstream\nendobj\n");

            string colorSpace = p.Components switch
            {
                1 => "/DeviceGray",
                4 => "/DeviceCMYK /Decode [1 0 1 0 1 0 1 0]",
                _ => "/DeviceRGB",
            };
            offsets[imageObj] = s.Position - start;
            W($"{imageObj} 0 obj\n<< /Type /XObject /Subtype /Image /Width {p.Width} /Height {p.Height} " +
              $"/ColorSpace {colorSpace} /BitsPerComponent 8 /Filter /DCTDecode /Length {p.Jpeg.Length} >>\nstream\n");
            s.Write(p.Jpeg);
            W("\nendstream\nendobj\n");
        }

        long xref = s.Position - start;
        var sb = new StringBuilder();
        sb.Append($"xref\n0 {totalObjects + 1}\n0000000000 65535 f \n");
        for (int k = 1; k <= totalObjects; k++)
            sb.Append(offsets[k].ToString("D10", CultureInfo.InvariantCulture)).Append(" 00000 n \n");
        sb.Append($"trailer\n<< /Size {totalObjects + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        W(sb.ToString());
    }
}
