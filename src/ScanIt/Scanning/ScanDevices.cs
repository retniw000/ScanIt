using ScanIt.Core;

namespace ScanIt.Scanning;

public interface IScanDevice
{
    string DisplayName { get; }
    /// <summary>Short label for the UI (without the connection prefix).</summary>
    string ShortName { get; }
    string Kind { get; }
    bool HasFlatbed { get; }
    bool HasFeeder { get; }
    IReadOnlyList<int> Resolutions { get; }
    Task<List<PageImage>> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct);
}

/// <summary>Network scanner reached over eSCL / AirScan (no driver needed).</summary>
public sealed class EsclDevice(PrinterInfo printer) : IScanDevice
{
    public PrinterInfo Printer { get; } = printer;
    EsclCapabilities Caps => Printer.Escl!;

    public string DisplayName => $"[Network] {Printer.DisplayName} ({Printer.Ip})";
    public string ShortName => $"{Printer.DisplayName}  ·  {Printer.Ip}";
    public string Kind => "Network";
    public bool HasFlatbed => Caps.HasPlaten || !Caps.HasAdf;
    public bool HasFeeder => Caps.HasAdf;
    public IReadOnlyList<int> Resolutions =>
        Caps.Resolutions.Count > 0 ? Caps.Resolutions : EsclClient.StandardResolutions;

    public async Task<List<PageImage>> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct)
    {
        var (pages, dpi) = await EsclClient.ScanAsync(Caps, options, progress, ct);
        progress.Report("Processing pages…");
        return await Task.Run(() => pages.Select(p => ImageUtil.ToPage(p, dpi)).ToList(), ct);
    }

    public override string ToString() => ShortName;
}
