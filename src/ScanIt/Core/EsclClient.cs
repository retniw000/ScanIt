using System.Globalization;
using System.Net;
using System.Text;
using System.Xml.Linq;

namespace ScanIt.Core;

/// <summary>
/// eSCL / AirScan client — the driverless network scan protocol used by most
/// HP, Canon, Epson, Brother, Xerox, Kyocera and Ricoh multifunction printers.
/// </summary>
public static class EsclClient
{
    static readonly HttpClient Http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(3),
        UseProxy = false, // printers are on the LAN, never go through a proxy
        // Printers ship with self-signed certificates, so HTTPS on the LAN can't be validated.
        SslOptions = { RemoteCertificateValidationCallback = (_, _, _, _) => true },
    })
    {
        Timeout = TimeSpan.FromMinutes(20), // 1200 dpi colour pages can take a long time
    };

    /// <summary>Base URLs where printers commonly expose eSCL. Port can be overridden for testing.</summary>
    public static IEnumerable<string> CandidateBaseUrls(string host) =>
    [
        $"http://{host}/eSCL",
        $"https://{host}/eSCL",
        $"http://{host}:8080/eSCL",
    ];

    public static async Task<EsclCapabilities?> ProbeAsync(IPAddress ip, CancellationToken ct = default)
    {
        string host = ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{ip}]" : ip.ToString();
        foreach (var baseUrl in CandidateBaseUrls(host))
        {
            var caps = await TryGetCapabilitiesAsync(baseUrl, ct);
            if (caps != null) return caps;
        }
        return null;
    }

    public static async Task<EsclCapabilities?> TryGetCapabilitiesAsync(string baseUrl, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            using var resp = await Http.GetAsync(baseUrl + "/ScannerCapabilities", cts.Token);
            if (!resp.IsSuccessStatusCode) return null;
            string xml = await resp.Content.ReadAsStringAsync(cts.Token);
            if (!xml.Contains("ScannerCapabilities", StringComparison.Ordinal)) return null;
            return ParseCapabilities(xml, baseUrl);
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return null;
        }
    }

    static IEnumerable<XElement> D(XContainer c, string localName) =>
        c.Descendants().Where(e => e.Name.LocalName == localName);

    static int FirstInt(XContainer? c, string localName) =>
        c == null ? 0 :
        D(c, localName).Select(e => int.TryParse(e.Value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0)
                       .FirstOrDefault(v => v > 0);

    public static EsclCapabilities ParseCapabilities(string xml, string baseUrl)
    {
        var doc = XDocument.Parse(xml.Trim('﻿', ' ', '\r', '\n', '\t'));
        var platen = D(doc, "PlatenInputCaps").FirstOrDefault();
        var adf = D(doc, "AdfSimplexInputCaps").FirstOrDefault() ?? D(doc, "AdfDuplexInputCaps").FirstOrDefault();

        var root = doc.Root!;
        string? version = root.Elements().FirstOrDefault(e => e.Name.LocalName == "Version")?.Value.Trim();

        return new EsclCapabilities
        {
            BaseUrl = baseUrl,
            Version = string.IsNullOrEmpty(version) ? "2.0" : version,
            MakeAndModel = D(doc, "MakeAndModel").FirstOrDefault()?.Value.Trim() is { Length: > 0 } m ? m : null,
            HasPlaten = platen != null,
            HasAdf = adf != null,
            UsesDocumentFormatExt = D(doc, "DocumentFormatExt").Any(),
            Resolutions = ParseResolutions(doc),
            ColorModes = D(doc, "ColorMode").Select(e => e.Value.Trim()).Where(s => s.Length > 0).Distinct().ToList(),
            PlatenMaxWidth = FirstInt(platen, "MaxWidth"),
            PlatenMaxHeight = FirstInt(platen, "MaxHeight"),
            AdfMaxWidth = FirstInt(adf, "MaxWidth"),
            AdfMaxHeight = FirstInt(adf, "MaxHeight"),
        };
    }

    /// <summary>Standard resolutions offered in the UI. The app caps scanning at 1200 dpi.</summary>
    public static readonly int[] StandardResolutions = [75, 100, 150, 200, 300, 600, 1200];
    public const int MaxDpi = 1200;

    static List<int> ParseResolutions(XDocument doc)
    {
        // Discrete values (most scanners)
        var set = new SortedSet<int>(D(doc, "DiscreteResolution")
            .SelectMany(r => D(r, "XResolution"))
            .Select(e => int.TryParse(e.Value.Trim(), out var v) ? v : 0)
            .Where(v => v > 0));

        // Ranges (some Canon/Epson models): offer the standard values that fall inside
        foreach (var range in D(doc, "XResolutionRange"))
        {
            int min = FirstInt(range, "Min"), max = FirstInt(range, "Max");
            if (max <= 0) continue;
            foreach (var v in StandardResolutions)
                if (v >= min && v <= max) set.Add(v);
        }
        set.RemoveWhere(v => v > MaxDpi);
        return set.ToList();
    }

    public static int PickResolution(EsclCapabilities caps, int wanted) =>
        caps.Resolutions.Count == 0 ? wanted
            : caps.Resolutions.OrderBy(r => Math.Abs(r - wanted)).ThenByDescending(r => r).First();

    public static string BuildScanSettings(EsclCapabilities caps, ScanOptions o, int dpi)
    {
        bool feeder = o.Source == ScanSource.Feeder;
        int maxW = feeder ? caps.AdfMaxWidth : caps.PlatenMaxWidth;
        int maxH = feeder ? caps.AdfMaxHeight : caps.PlatenMaxHeight;
        int w = (int)Math.Round(o.Paper.WidthIn * 300);
        int h = (int)Math.Round(o.Paper.HeightIn * 300);
        if (maxW > 0) w = Math.Min(w, maxW);
        if (maxH > 0) h = Math.Min(h, maxH);

        string colorMode = o.Color ? "RGB24" : "Grayscale8";
        string format = caps.UsesDocumentFormatExt
            ? "<scan:DocumentFormatExt>image/jpeg</scan:DocumentFormatExt>"
            : "<pwg:DocumentFormat>image/jpeg</pwg:DocumentFormat>";

        return $"""
            <?xml version="1.0" encoding="UTF-8"?>
            <scan:ScanSettings xmlns:scan="http://schemas.hp.com/imaging/escl/2011/05/03" xmlns:pwg="http://www.pwg.org/schemas/2010/12/sm">
              <pwg:Version>{caps.Version}</pwg:Version>
              <scan:Intent>Document</scan:Intent>
              <pwg:ScanRegions>
                <pwg:ScanRegion>
                  <pwg:ContentRegionUnits>escl:ThreeHundredthsOfInches</pwg:ContentRegionUnits>
                  <pwg:XOffset>0</pwg:XOffset>
                  <pwg:YOffset>0</pwg:YOffset>
                  <pwg:Width>{w}</pwg:Width>
                  <pwg:Height>{h}</pwg:Height>
                </pwg:ScanRegion>
              </pwg:ScanRegions>
              {format}
              <pwg:InputSource>{(feeder ? "Feeder" : "Platen")}</pwg:InputSource>
              <scan:ColorMode>{colorMode}</scan:ColorMode>
              <scan:XResolution>{dpi}</scan:XResolution>
              <scan:YResolution>{dpi}</scan:YResolution>
            </scan:ScanSettings>
            """;
    }

    /// <summary>Runs a scan job and returns the raw page images plus the resolution actually used.</summary>
    public static async Task<(List<byte[]> Pages, int Dpi)> ScanAsync(
        EsclCapabilities caps, ScanOptions o, IProgress<string>? progress, CancellationToken ct)
    {
        int dpi = PickResolution(caps, o.Dpi);
        var baseUri = new Uri(caps.BaseUrl.TrimEnd('/') + "/");

        progress?.Report("Starting scan job…");
        string xml = BuildScanSettings(caps, o, dpi);
        using var content = new StringContent(xml, Encoding.UTF8, "text/xml");
        using var post = await Http.PostAsync(new Uri(baseUri, "ScanJobs"), content, ct);

        if (post.StatusCode == HttpStatusCode.ServiceUnavailable)
            throw new InvalidOperationException("The scanner is busy. Wait for it to finish and try again.");
        if (post.StatusCode == HttpStatusCode.Conflict)
            throw new InvalidOperationException(o.Source == ScanSource.Feeder
                ? "The document feeder is empty. Load pages and try again."
                : "The scanner rejected the job (is the lid/feeder in use?).");
        if (!post.IsSuccessStatusCode)
            throw new InvalidOperationException($"The scanner rejected the scan job (HTTP {(int)post.StatusCode} {post.ReasonPhrase}).");

        Uri jobUri = ResolveJobUri(baseUri, post.Headers.Location)
            ?? throw new InvalidOperationException("The scanner didn't return a job location.");

        var pages = new List<byte[]>();
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                progress?.Report($"Scanning page {pages.Count + 1}…");
                byte[]? page = await NextDocumentAsync(jobUri, ct);
                if (page == null)
                {
                    if (pages.Count == 0)
                        throw new InvalidOperationException(o.Source == ScanSource.Feeder
                            ? "The document feeder is empty. Load pages and try again."
                            : "The scanner finished without returning a page.");
                    break;
                }
                pages.Add(page);
                if (o.Source == ScanSource.Flatbed) break;
            }
        }
        finally
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                using var _ = await Http.DeleteAsync(jobUri, cts.Token);
            }
            catch { /* best effort */ }
        }

        progress?.Report($"Received {pages.Count} page(s).");
        return (pages, dpi);
    }

    static async Task<byte[]?> NextDocumentAsync(Uri jobUri, CancellationToken ct)
    {
        var next = new Uri(jobUri.ToString().TrimEnd('/') + "/NextDocument");
        for (int attempt = 0; attempt < 600; attempt++)
        {
            using var resp = await Http.GetAsync(next, ct);
            switch (resp.StatusCode)
            {
                case HttpStatusCode.OK:
                    return await resp.Content.ReadAsByteArrayAsync(ct);
                case HttpStatusCode.NotFound:
                case HttpStatusCode.Gone:
                    return null; // no more pages
                case HttpStatusCode.ServiceUnavailable:
                    await Task.Delay(1000, ct); // still warming up / scanning
                    continue;
                case HttpStatusCode.Conflict:
                    throw new InvalidOperationException("The scanner reported a paper jam or the feeder is empty.");
                default:
                    throw new InvalidOperationException($"Scanner error while fetching the page (HTTP {(int)resp.StatusCode}).");
            }
        }
        throw new TimeoutException("The scanner took too long to return the page.");
    }

    public static Uri? ResolveJobUri(Uri baseUri, Uri? location)
    {
        if (location == null) return null;
        // Printers sometimes return an absolute URL with a hostname or port we can't reach,
        // so keep our own scheme/host/port and take only the path.
        string path = location.IsAbsoluteUri ? location.PathAndQuery : location.OriginalString;
        if (!path.StartsWith('/'))
            path = baseUri.AbsolutePath.TrimEnd('/') + "/" + path;
        return new Uri(baseUri, path);
    }
}
