using System.Runtime.InteropServices;
using ScanIt.Core;

namespace ScanIt.Scanning;

/// <summary>
/// Scanner installed in Windows (USB or network with a vendor driver), driven through the
/// built-in WIA Automation library (wiaaut.dll). Late-bound COM, so no interop assembly is needed.
/// </summary>
public sealed class WiaDevice(string deviceId, string name) : IScanDevice
{
    const string FormatJpeg = "{B96B3CAE-0728-11D3-9D7B-0000F81EF32E}";
    const string FormatBmp = "{B96B3CAB-0728-11D3-9D7B-0000F81EF32E}";

    // WIA property IDs
    const int DocumentHandlingSelect = 3088, Pages = 3096;
    const int CurrentIntent = 6146, XRes = 6147, YRes = 6148, XStart = 6149, YStart = 6150, XExtent = 6151, YExtent = 6152;

    // WIA error codes
    const uint PaperEmpty = 0x80210003, PaperJam = 0x80210002, PaperProblem = 0x80210004,
               Offline = 0x80210005, Busy = 0x80210006, CoverOpen = 0x80210016,
               DeviceNotAvailable = 0x80210015, LampOff = 0x80210017;

    public string DeviceId { get; } = deviceId;
    public string DisplayName => $"[USB/Driver] {name}";
    public string ShortName => name;
    public string Kind => "USB / driver";
    public bool HasFlatbed => true;
    public bool HasFeeder => true; // WIA can't tell cheaply without waking the device; we report a clear error instead.
    public IReadOnlyList<int> Resolutions => EsclClient.StandardResolutions;
    public override string ToString() => ShortName;

    public static Task<List<WiaDevice>> ListAsync() => Sta.Run(() =>
    {
        var list = new List<WiaDevice>();
        var type = Type.GetTypeFromProgID("WIA.DeviceManager");
        if (type == null) return list;
        dynamic mgr = Activator.CreateInstance(type)!;
        foreach (dynamic info in mgr.DeviceInfos)
        {
            if ((int)info.Type != 1) continue; // 1 = ScannerDeviceType
            string id = (string)info.DeviceID;
            string devName = "Scanner";
            foreach (dynamic p in info.Properties)
                if ((string)p.Name == "Name") { devName = Convert.ToString(p.Value) ?? devName; break; }
            list.Add(new WiaDevice(id, devName));
        }
        return list;
    });

    public Task<List<PageImage>> ScanAsync(ScanOptions o, IProgress<string> progress, CancellationToken ct) => Sta.Run(() =>
    {
        var type = Type.GetTypeFromProgID("WIA.DeviceManager")
            ?? throw new InvalidOperationException("Windows Image Acquisition (WIA) is not available on this PC.");
        dynamic mgr = Activator.CreateInstance(type)!;

        dynamic? device = null;
        progress.Report("Connecting to scanner…");
        try
        {
            foreach (dynamic info in mgr.DeviceInfos)
                if ((string)info.DeviceID == DeviceId) { device = info.Connect(); break; }
        }
        catch (COMException ex) { throw new InvalidOperationException(Describe(ex), ex); }
        if (device == null) throw new InvalidOperationException("The scanner is not connected anymore. Click Refresh.");

        bool feeder = o.Source == ScanSource.Feeder;
        if (feeder)
        {
            if (!TrySet(device.Properties, DocumentHandlingSelect, 1))
                throw new InvalidOperationException("This scanner has no document feeder. Choose Flatbed.");
            TrySet(device.Properties, Pages, 1);
        }
        else
        {
            TrySet(device.Properties, DocumentHandlingSelect, 2);
        }

        dynamic? item = null;
        foreach (dynamic it in device.Items) { item = it; break; }
        if (item == null) throw new InvalidOperationException("The scanner didn't expose a scan source.");

        // Intent first: it resets the other settings to the intent's defaults.
        TrySet(item.Properties, CurrentIntent, o.Color ? 1 : 2);
        // Snap to the nearest resolution the driver accepts (not every scanner does 1200 dpi).
        int dpi = SetNearest(item.Properties, XRes, Math.Min(o.Dpi, EsclClient.MaxDpi));
        if (dpi <= 0) dpi = o.Dpi;
        SetNearest(item.Properties, YRes, dpi);
        if (dpi != o.Dpi) progress.Report($"This scanner doesn't support {o.Dpi} dpi, using {dpi} dpi.");
        TrySet(item.Properties, XStart, 0);
        TrySet(item.Properties, YStart, 0);
        TrySet(item.Properties, XExtent, (int)(o.Paper.WidthIn * dpi), clampToMax: true);
        TrySet(item.Properties, YExtent, (int)(o.Paper.HeightIn * dpi), clampToMax: true);

        var pages = new List<PageImage>();
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            progress.Report($"Scanning page {pages.Count + 1}…");
            dynamic image;
            try
            {
                image = Transfer(item);
            }
            catch (COMException ex) when ((uint)ex.HResult == PaperEmpty)
            {
                if (feeder && pages.Count > 0) break; // feeder finished
                throw new InvalidOperationException(feeder
                    ? "The document feeder is empty. Load pages and try again."
                    : "No paper detected.", ex);
            }
            catch (COMException ex)
            {
                throw new InvalidOperationException(Describe(ex), ex);
            }

            string tmp = Path.Combine(Path.GetTempPath(), $"scanit_{Guid.NewGuid():N}.{(string)image.FileExtension}");
            try
            {
                image.SaveFile(tmp);
                pages.Add(ImageUtil.ToPage(File.ReadAllBytes(tmp), dpi));
            }
            finally
            {
                try { File.Delete(tmp); } catch { }
            }

            if (!feeder) break;
        }
        return pages;
    });

    static dynamic Transfer(dynamic item)
    {
        try
        {
            return item.Transfer(FormatJpeg);
        }
        catch (COMException ex) when (!IsDeviceError(ex))
        {
            return item.Transfer(FormatBmp); // some drivers only hand out BMP
        }
    }

    static bool IsDeviceError(COMException ex) => (uint)ex.HResult is
        PaperEmpty or PaperJam or PaperProblem or Offline or Busy or CoverOpen or DeviceNotAvailable or LampOff;

    static bool TrySet(dynamic properties, int id, int value, bool clampToMax = false)
    {
        try
        {
            foreach (dynamic p in properties)
            {
                if ((int)p.PropertyID != id) continue;
                int v = value;
                if (clampToMax)
                {
                    try { int max = (int)p.SubTypeMax; if (max > 0 && v > max) v = max; } catch { }
                }
                p.Value = v;
                return true;
            }
        }
        catch { }
        return false;
    }

    /// <summary>Sets a property to the allowed value closest to <paramref name="wanted"/>. Returns the value set, or -1.</summary>
    static int SetNearest(dynamic properties, int id, int wanted)
    {
        try
        {
            foreach (dynamic p in properties)
            {
                if ((int)p.PropertyID != id) continue;
                int v = wanted;
                try
                {
                    int subType = (int)p.SubType; // 1 = range, 2 = list
                    if (subType == 2)
                    {
                        var allowed = new List<int>();
                        foreach (object x in p.SubTypeValues) allowed.Add(Convert.ToInt32(x));
                        if (allowed.Count > 0)
                            v = allowed.OrderBy(a => Math.Abs(a - wanted)).ThenByDescending(a => a).First();
                    }
                    else if (subType == 1)
                    {
                        int min = (int)p.SubTypeMin, max = (int)p.SubTypeMax;
                        if (max >= min) v = Math.Clamp(wanted, min, max);
                    }
                }
                catch { /* no subtype info, try the value as-is */ }
                p.Value = v;
                return v;
            }
        }
        catch { }
        return -1;
    }

    static string Describe(COMException ex) => (uint)ex.HResult switch
    {
        PaperJam => "Paper jam. Clear the scanner and try again.",
        PaperProblem => "There is a problem with the paper in the scanner.",
        Offline or DeviceNotAvailable => "The scanner is offline or turned off.",
        Busy => "The scanner is busy. Wait a moment and try again.",
        CoverOpen => "The scanner cover is open.",
        LampOff => "The scanner lamp is off or warming up. Try again in a moment.",
        _ => $"Scanner error: {ex.Message} (0x{ex.HResult:X8})",
    };
}

static class Sta
{
    /// <summary>WIA is an STA COM library, so run it on its own STA thread.</summary>
    public static Task<T> Run<T>(Func<T> fn)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { tcs.SetResult(fn()); }
            catch (Exception e) { tcs.SetException(e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }
}
