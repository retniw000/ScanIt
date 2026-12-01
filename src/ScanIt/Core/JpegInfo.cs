namespace ScanIt.Core;

public static class JpegInfo
{
    public static bool IsJpeg(byte[] data) => data.Length > 4 && data[0] == 0xFF && data[1] == 0xD8;

    /// <summary>Reads width, height and component count from the JPEG SOF marker.</summary>
    public static bool TryRead(byte[] d, out int width, out int height, out int components)
    {
        width = height = components = 0;
        if (!IsJpeg(d)) return false;
        int pos = 2;
        while (pos + 4 <= d.Length)
        {
            if (d[pos] != 0xFF) return false;
            byte marker = d[pos + 1];
            pos += 2;
            if (marker == 0xFF) { pos--; continue; }                         // fill byte
            if (marker == 0x01 || (marker >= 0xD0 && marker <= 0xD8)) continue; // no length
            if (marker == 0xD9 || marker == 0xDA) return false;               // EOI / SOS before SOF
            int len = (d[pos] << 8) | d[pos + 1];
            bool isSof = marker >= 0xC0 && marker <= 0xCF && marker != 0xC4 && marker != 0xC8 && marker != 0xCC;
            if (isSof)
            {
                if (pos + 8 > d.Length) return false;
                height = (d[pos + 3] << 8) | d[pos + 4];
                width = (d[pos + 5] << 8) | d[pos + 6];
                components = d[pos + 7];
                return width > 0 && height > 0;
            }
            pos += len;
        }
        return false;
    }
}
