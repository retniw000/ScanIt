using ScanIt.Core;

namespace ScanIt.Scanning;

public interface IScanDevice
{
    string DisplayName { get; }
    bool HasFlatbed { get; }
    bool HasFeeder { get; }
    IReadOnlyList<int> Resolutions { get; }
    Task<List<PageImage>> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct);
}

/// <summary>Network scanner reached over eSCL / AirScan (no driver needed).</summary>
public sealed class EsclDevice(PrinterInfo printer) : IScanDevice
{
    static readonly int[] DefaultResolutions = [100, 150, 200, 300, 600];

    public PrinterInfo Printer { get; } = printer;
    EsclCapabilities Caps => Printer.Escl!;

    public string DisplayName => $"[Network] {Printer.DisplayName} ({Printer.Ip})";
    public bool HasFlatbed => Caps.HasPlaten || !Caps.HasAdf;
    public bool HasFeeder => Caps.HasAdf;
    public IReadOnlyList<int> Resolutions => Caps.Resolutions.Count > 0 ? Caps.Resolutions : DefaultResolutions;

    public async Task<List<PageImage>> ScanAsync(ScanOptions options, IProgress<string> progress, CancellationToken ct)
    {
        var (pages, dpi) = await EsclClient.ScanAsync(Caps, options, progress, ct);
        return await Task.Run(() => pages.Select(p => ImageUtil.ToPage(p, dpi)).ToList(), ct);
    }

    public override string ToString() => DisplayName;
}
