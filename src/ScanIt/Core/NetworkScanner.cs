using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace ScanIt.Core;

public static class NetworkScanner
{
    /// <summary>RAW/JetDirect, IPP, LPD.</summary>
    public static readonly int[] PrinterPorts = [9100, 631, 515];

    public sealed record ScanProgress(int Done, int Total, PrinterInfo? Found);

    /// <summary>All host addresses on the local IPv4 subnets (anything bigger than /24 is limited to our /24).</summary>
    public static List<IPAddress> GetCandidateHosts()
    {
        var nics = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up
                        && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
            .ToList();

        // Prefer real LAN adapters (those with a default gateway) over virtual ones (Hyper-V, VirtualBox, WSL).
        var withGateway = nics.Where(n => n.GetIPProperties().GatewayAddresses
            .Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))).ToList();
        if (withGateway.Count > 0) nics = withGateway;

        var hosts = new SortedSet<uint>();
        var own = new HashSet<uint>();
        foreach (var nic in nics)
        {
            foreach (var ua in nic.GetIPProperties().UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(ua.Address)) continue;
                uint ip = ToUInt(ua.Address);
                if ((ip >> 16) == 0xA9FE) continue; // 169.254.x.x link-local
                int prefix = Math.Max(ua.PrefixLength, 24);
                if (prefix > 30) continue;
                uint mask = uint.MaxValue << (32 - prefix);
                uint net = ip & mask, broadcast = net | ~mask;
                own.Add(ip);
                for (uint h = net + 1; h < broadcast; h++) hosts.Add(h);
            }
        }
        hosts.ExceptWith(own);
        return hosts.Select(FromUInt).ToList();
    }

    public static async Task<List<PrinterInfo>> ScanAsync(IProgress<ScanProgress>? progress, CancellationToken ct)
    {
        var hosts = GetCandidateHosts();
        if (hosts.Count == 0)
            throw new InvalidOperationException("No active IPv4 network was found. Connect to Wi-Fi or Ethernet and try again.");

        var results = new ConcurrentBag<PrinterInfo>();
        int done = 0;
        progress?.Report(new ScanProgress(0, hosts.Count, null));

        await Parallel.ForEachAsync(hosts,
            new ParallelOptions { MaxDegreeOfParallelism = 128, CancellationToken = ct },
            async (ip, token) =>
            {
                var info = await ProbeAsync(ip, requirePrinterPort: true, token);
                if (info != null) results.Add(info);
                progress?.Report(new ScanProgress(Interlocked.Increment(ref done), hosts.Count, info));
            });

        return results.OrderBy(r => ToUInt(r.Ip)).ToList();
    }

    /// <summary>Checks one address. Returns null if nothing printer-like answers.</summary>
    public static async Task<PrinterInfo?> ProbeAsync(IPAddress ip, bool requirePrinterPort, CancellationToken ct)
    {
        var portChecks = PrinterPorts.Select(async p => (Port: p, Open: await IsPortOpenAsync(ip, p, 700, ct))).ToArray();
        var open = (await Task.WhenAll(portChecks)).Where(x => x.Open).Select(x => x.Port).ToList();
        if (open.Count == 0 && requirePrinterPort) return null;

        var snmpTask = GetSnmpInfoAsync(ip, ct);
        var dnsTask = ResolveNameAsync(ip, ct);
        var esclTask = EsclClient.ProbeAsync(ip, ct);
        await Task.WhenAll(snmpTask, dnsTask, esclTask);

        var (hrDescr, sysDescr, sysName) = snmpTask.Result;
        var escl = esclTask.Result;
        if (open.Count == 0 && escl == null && hrDescr == null && sysDescr == null) return null;

        return new PrinterInfo
        {
            Ip = ip,
            OpenPorts = open,
            Escl = escl,
            Model = escl?.MakeAndModel ?? hrDescr ?? Shorten(sysDescr),
            HostName = dnsTask.Result ?? sysName,
        };
    }

    public static async Task<bool> IsPortOpenAsync(IPAddress ip, int port, int timeoutMs, CancellationToken ct)
    {
        using var client = new TcpClient(ip.AddressFamily);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            await client.ConnectAsync(ip, port, cts.Token);
            return true;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            return false;
        }
    }

    static async Task<(string? HrDescr, string? SysDescr, string? SysName)> GetSnmpInfoAsync(IPAddress ip, CancellationToken ct)
    {
        string[] oids = [Snmp.HrDeviceDescr1, Snmp.SysDescr, Snmp.SysName];
        var r = await Snmp.GetAsync(ip, oids, version: 1, ct: ct);      // v2c
        if (r.Count == 0)
            r = await Snmp.GetAsync(ip, [Snmp.SysDescr], version: 0, ct: ct); // v1 fallback
        r.TryGetValue(Snmp.HrDeviceDescr1, out var hr);
        r.TryGetValue(Snmp.SysDescr, out var sd);
        r.TryGetValue(Snmp.SysName, out var sn);
        return (hr, sd, sn);
    }

    static async Task<string?> ResolveNameAsync(IPAddress ip, CancellationToken ct)
    {
        try
        {
            var lookup = Dns.GetHostEntryAsync(ip);
            var finished = await Task.WhenAny(lookup, Task.Delay(1500, ct));
            if (finished == lookup && lookup.IsCompletedSuccessfully)
            {
                string name = lookup.Result.HostName;
                if (!string.IsNullOrWhiteSpace(name) && name != ip.ToString()) return name;
            }
        }
        catch { /* no reverse DNS */ }
        return null;
    }

    static string? Shorten(string? s) => s == null ? null : s.Length <= 80 ? s : s[..77] + "…";

    public static uint ToUInt(IPAddress ip) => BinaryPrimitives.ReadUInt32BigEndian(ip.GetAddressBytes());

    public static IPAddress FromUInt(uint v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(b, v);
        return new IPAddress(b);
    }
}
