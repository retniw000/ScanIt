using ScanIt.Core;

namespace ScanIt.Scanning;

public static class Saver
{
    public static readonly string[] Formats = ["pdf", "jpg", "png"];

    public static string BaseName(DateTime t) => $"Scan_{t:yyyy-MM-dd_HHmmss}";

    /// <summary>Auto-save: writes into <paramref name="folder"/>, never overwriting existing files.</summary>
    public static List<string> SaveToFolder(IReadOnlyList<PageImage> pages, string folder, string format, string baseName)
    {
        Directory.CreateDirectory(folder);
        return SaveAs(pages, Path.Combine(folder, baseName + "." + format), format, unique: true);
    }

    /// <summary>
    /// PDF: one file with every page. JPG/PNG: one file per page (name_p1, name_p2, … when there are several).
    /// </summary>
    public static List<string> SaveAs(IReadOnlyList<PageImage> pages, string path, string format, bool unique)
    {
        if (pages.Count == 0) throw new ArgumentException("There are no pages to save.");
        var saved = new List<string>();
        format = format.ToLowerInvariant();

        if (format == "pdf")
        {
            string target = unique ? Unique(path) : path;
            PdfWriter.Write(target, pages);
            saved.Add(target);
            return saved;
        }

        string dir = Path.GetDirectoryName(path) ?? ".";
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = "." + format;
        for (int i = 0; i < pages.Count; i++)
        {
            string target = Path.Combine(dir, pages.Count == 1 ? name + ext : $"{name}_p{i + 1}{ext}");
            if (unique) target = Unique(target);
            if (format == "png") ImageUtil.SavePng(pages[i], target);
            else File.WriteAllBytes(target, pages[i].Jpeg);
            saved.Add(target);
        }
        return saved;
    }

    static string Unique(string path)
    {
        if (!File.Exists(path)) return path;
        string dir = Path.GetDirectoryName(path) ?? ".";
        string name = Path.GetFileNameWithoutExtension(path);
        string ext = Path.GetExtension(path);
        for (int n = 2; ; n++)
        {
            string candidate = Path.Combine(dir, $"{name} ({n}){ext}");
            if (!File.Exists(candidate)) return candidate;
        }
    }
}
