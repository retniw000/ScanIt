using System.Text.Json;

namespace ScanIt;

/// <summary>User settings, stored in %AppData%\ScanIt\settings.json.</summary>
public sealed class AppSettings
{
    public bool AutoSave { get; set; } = true;
    public string SaveFolder { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "ScanIt");
    public string Format { get; set; } = "pdf";
    public int Dpi { get; set; } = 300;
    public bool Grayscale { get; set; }
    public bool Feeder { get; set; }
    public string Paper { get; set; } = "A4";
    public string? LastDevice { get; set; }
    /// <summary>IPs of network scanners found before, reconnected on startup.</summary>
    public List<string> KnownPrinters { get; set; } = new();

    static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ScanIt");
    static string FilePath => Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath));
                if (s != null)
                {
                    if (Array.IndexOf(Scanning.Saver.Formats, s.Format) < 0) s.Format = "pdf";
                    if (string.IsNullOrWhiteSpace(s.SaveFolder)) s.SaveFolder = new AppSettings().SaveFolder;
                    s.Dpi = Math.Clamp(s.Dpi, 50, Core.EsclClient.MaxDpi);
                    return s;
                }
            }
        }
        catch { /* corrupt file: fall back to defaults */ }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch { /* settings are best effort */ }
    }
}
