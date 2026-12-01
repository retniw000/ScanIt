using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ScanIt.Core;

/// <summary>
/// Minimal SNMP v1/v2c GET client (just enough BER to read printer model strings).
/// </summary>
public static class Snmp
{
    public const string SysDescr = "1.3.6.1.2.1.1.1.0";
    public const string SysName = "1.3.6.1.2.1.1.5.0";
    public const string HrDeviceDescr1 = "1.3.6.1.2.1.25.3.2.1.3.1";

    /// <param name="version">0 = SNMPv1, 1 = SNMPv2c</param>
    public static async Task<Dictionary<string, string?>> GetAsync(
        IPAddress ip, string[] oids, int version = 1, string community = "public",
        int timeoutMs = 800, int port = 161, CancellationToken ct = default)
    {
        var result = new Dictionary<string, string?>();
        int reqId = Random.Shared.Next(1, int.MaxValue);
        byte[] request = BuildGet(version, community, reqId, oids);

        using var udp = new UdpClient(ip.AddressFamily);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(timeoutMs);
        try
        {
            await udp.SendAsync(request, new IPEndPoint(ip, port), cts.Token);
            while (true)
            {
                var res = await udp.ReceiveAsync(cts.Token);
                if (TryParse(res.Buffer, reqId, result)) break;
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { /* timeout */ }
        catch (SocketException) { /* ICMP port unreachable etc. */ }
        return result;
    }

    // ---------- encoding ----------

    public static byte[] BuildGet(int version, string community, int reqId, string[] oids)
    {
        var varbinds = oids.Select(o => Tlv(0x30, Tlv(0x06, EncodeOid(o)), [0x05, 0x00])).ToArray();
        var pdu = Tlv(0xA0, Int(reqId), Int(0), Int(0), Tlv(0x30, varbinds));
        return Tlv(0x30, Int(version), Tlv(0x04, Encoding.ASCII.GetBytes(community)), pdu);
    }

    static byte[] Tlv(byte tag, params byte[][] parts)
    {
        int bodyLen = parts.Sum(p => p.Length);
        byte[] len = bodyLen < 0x80 ? [(byte)bodyLen]
                   : bodyLen < 0x100 ? [0x81, (byte)bodyLen]
                   : [0x82, (byte)(bodyLen >> 8), (byte)bodyLen];
        var buf = new byte[1 + len.Length + bodyLen];
        buf[0] = tag;
        len.CopyTo(buf, 1);
        int pos = 1 + len.Length;
        foreach (var p in parts) { p.CopyTo(buf, pos); pos += p.Length; }
        return buf;
    }

    static byte[] Int(int v)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(b, v);
        int i = 0;
        while (i < 3 && ((b[i] == 0x00 && (b[i + 1] & 0x80) == 0) || (b[i] == 0xFF && (b[i + 1] & 0x80) != 0)))
            i++;
        return Tlv(0x02, b[i..]);
    }

    static byte[] EncodeOid(string oid)
    {
        var parts = oid.Split('.').Select(uint.Parse).ToArray();
        var bytes = new List<byte> { (byte)(parts[0] * 40 + parts[1]) };
        foreach (var sub in parts.Skip(2))
        {
            var tmp = new Stack<byte>();
            uint v = sub;
            tmp.Push((byte)(v & 0x7F));
            v >>= 7;
            while (v > 0) { tmp.Push((byte)(0x80 | (v & 0x7F))); v >>= 7; }
            bytes.AddRange(tmp);
        }
        return bytes.ToArray();
    }

    // ---------- decoding ----------

    readonly record struct Node(byte Tag, int Start, int Len);

    static Node Read(byte[] b, ref int pos)
    {
        byte tag = b[pos++];
        int len = b[pos++];
        if ((len & 0x80) != 0)
        {
            int n = len & 0x7F;
            len = 0;
            for (int i = 0; i < n; i++) len = (len << 8) | b[pos++];
        }
        int start = pos;
        if (start + len > b.Length) throw new FormatException("Truncated BER");
        pos += len;
        return new Node(tag, start, len);
    }

    public static bool TryParse(byte[] b, int expectedReqId, Dictionary<string, string?> result)
    {
        try
        {
            int pos = 0;
            var msg = Read(b, ref pos);
            if (msg.Tag != 0x30) return false;
            pos = msg.Start;
            Read(b, ref pos);                     // version
            Read(b, ref pos);                     // community
            var pdu = Read(b, ref pos);
            if (pdu.Tag != 0xA2) return false;    // GetResponse
            pos = pdu.Start;
            var reqId = Read(b, ref pos);
            if (DecodeInt(b, reqId) != expectedReqId) return false;
            Read(b, ref pos);                     // error-status
            Read(b, ref pos);                     // error-index
            var list = Read(b, ref pos);
            pos = list.Start;
            int end = list.Start + list.Len;
            while (pos < end)
            {
                var vb = Read(b, ref pos);
                int p = vb.Start;
                var oid = Read(b, ref p);
                var val = Read(b, ref p);
                result[DecodeOid(b, oid)] = DecodeValue(b, val);
            }
            return true;
        }
        catch (Exception e) when (e is FormatException or IndexOutOfRangeException)
        {
            return false;
        }
    }

    static long DecodeInt(byte[] b, Node n)
    {
        long v = (n.Len > 0 && (b[n.Start] & 0x80) != 0) ? -1 : 0;
        for (int i = 0; i < n.Len; i++) v = (v << 8) | b[n.Start + i];
        return v;
    }

    static string DecodeOid(byte[] b, Node n)
    {
        if (n.Len == 0) return "";
        var sb = new StringBuilder();
        sb.Append(b[n.Start] / 40).Append('.').Append(b[n.Start] % 40);
        ulong v = 0;
        for (int i = 1; i < n.Len; i++)
        {
            byte x = b[n.Start + i];
            v = (v << 7) | (uint)(x & 0x7F);
            if ((x & 0x80) == 0) { sb.Append('.').Append(v); v = 0; }
        }
        return sb.ToString();
    }

    static string? DecodeValue(byte[] b, Node n) => n.Tag switch
    {
        0x04 => CleanString(Encoding.UTF8.GetString(b, n.Start, n.Len)),
        0x02 or 0x41 or 0x42 or 0x43 => DecodeInt(b, n).ToString(),
        0x06 => DecodeOid(b, n),
        _ => null, // NULL, noSuchObject (0x80), noSuchInstance (0x81), endOfMibView (0x82)
    };

    static string? CleanString(string s)
    {
        s = new string(s.Where(c => c >= ' ' || c == '\t').ToArray()).Trim();
        return s.Length == 0 ? null : s;
    }
}
