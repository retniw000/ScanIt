using System.Net;

namespace ScanIt.Core;

public enum ScanSource { Flatbed, Feeder }

public sealed record PaperSize(string Name, double WidthIn, double HeightIn)
{
    public override string ToString() => Name;

    public static readonly PaperSize[] All =
    [
        new("A4", 8.27, 11.69),
        new("Letter", 8.5, 11.0),
        new("Legal", 8.5, 14.0),
    ];
}

public sealed record ScanOptions(ScanSource Source, bool Color, int Dpi, PaperSize Paper);

/// <summary>One scanned page, always stored as a baseline JPEG.</summary>
public sealed record PageImage(byte[] Jpeg, int Width, int Height, int Components, int Dpi);

public sealed class EsclCapabilities
{
    public string BaseUrl { get; set; } = "";
    public string Version { get; set; } = "2.0";
    public string? MakeAndModel { get; set; }
    public bool HasPlaten { get; set; }
    public bool HasAdf { get; set; }
    public bool UsesDocumentFormatExt { get; set; }
    public List<int> Resolutions { get; set; } = new();
    public List<string> ColorModes { get; set; } = new();
    /// <summary>Sizes are in 1/300 inch, as reported by the scanner (0 = unknown).</summary>
    public int PlatenMaxWidth { get; set; }
    public int PlatenMaxHeight { get; set; }
    public int AdfMaxWidth { get; set; }
    public int AdfMaxHeight { get; set; }
}

public sealed class PrinterInfo
{
    public required IPAddress Ip { get; init; }
    public string? HostName { get; set; }
    public string? Model { get; set; }
    public List<int> OpenPorts { get; set; } = new();
    public EsclCapabilities? Escl { get; set; }

    public string DisplayName => Model ?? HostName ?? Ip.ToString();
}
