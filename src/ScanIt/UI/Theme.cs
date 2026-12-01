using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ScanIt.UI;

static class Theme
{
    // ---- palette (dark, Fluent-inspired) ----
    public static readonly Color Window = Color.FromArgb(22, 22, 26);
    public static readonly Color Sidebar = Color.FromArgb(16, 16, 20);
    public static readonly Color Surface = Color.FromArgb(32, 32, 38);
    public static readonly Color SurfaceHover = Color.FromArgb(44, 44, 52);
    public static readonly Color Input = Color.FromArgb(40, 40, 48);
    public static readonly Color InputHover = Color.FromArgb(50, 50, 60);
    public static readonly Color Border = Color.FromArgb(56, 56, 66);
    public static readonly Color Canvas = Color.FromArgb(14, 14, 18);
    public static readonly Color Text = Color.FromArgb(240, 240, 245);
    public static readonly Color SubText = Color.FromArgb(150, 150, 165);
    public static readonly Color Disabled = Color.FromArgb(95, 95, 108);
    public static readonly Color Accent = Color.FromArgb(91, 141, 255);
    public static readonly Color AccentHover = Color.FromArgb(118, 160, 255);
    public static readonly Color AccentPressed = Color.FromArgb(70, 120, 235);
    public static readonly Color Success = Color.FromArgb(52, 211, 153);
    public static readonly Color Warning = Color.FromArgb(251, 191, 36);
    public static readonly Color Danger = Color.FromArgb(248, 96, 112);

    // ---- icon glyphs (Segoe Fluent Icons / Segoe MDL2 Assets share code points) ----
    public static class Glyphs
    {
        public const string Scan = "";
        public const string Print = "";
        public const string Settings = "";
        public const string Search = "";
        public const string Refresh = "";
        public const string Save = "";
        public const string SaveAs = "";
        public const string Folder = "";
        public const string Delete = "";
        public const string Cancel = "";
        public const string Add = "";
        public const string ChevronDown = "";
        public const string Accept = "";
        public const string Info = "";
        public const string Error = "";
        public const string Sync = "";
        public const string Stop = "";
        public const string Document = "";
        public const string Picture = "";
        public const string Wifi = "";
    }

    // ---- fonts ----
    static readonly string[] Installed = new InstalledFontCollection().Families.Select(f => f.Name).ToArray();
    static string Pick(params string[] names) =>
        names.FirstOrDefault(n => Installed.Contains(n, StringComparer.OrdinalIgnoreCase)) ?? "Segoe UI";

    static readonly string UiFamily = Pick("Segoe UI Variable Text", "Segoe UI");
    static readonly string SemiboldFamily = Pick("Segoe UI Variable Text Semibold", "Segoe UI Semibold", "Segoe UI");
    static readonly string DisplayFamily = Pick("Segoe UI Variable Display Semibold", "Segoe UI Semibold", "Segoe UI");
    public static readonly string IconFamily = Pick("Segoe Fluent Icons", "Segoe MDL2 Assets");

    public static Font Ui(float size, FontStyle style = FontStyle.Regular) => new(UiFamily, size, style);
    public static Font Semibold(float size) => new(SemiboldFamily, size, SemiboldFamily == "Segoe UI" ? FontStyle.Bold : FontStyle.Regular);
    public static Font Display(float size) => new(DisplayFamily, size, DisplayFamily == "Segoe UI" ? FontStyle.Bold : FontStyle.Regular);
    public static Font Icon(float size) => new(IconFamily, size);

    public static readonly Font Body = Ui(10f);
    public static readonly Font Small = Ui(9f);
    public static readonly Font Caption = Semibold(8.25f);
    public static readonly Font Button = Semibold(10f);
    public static readonly Font Title = Display(20f);
    public static readonly Font CardTitle = Semibold(11.5f);

    // ---- drawing helpers ----
    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 1f)
        {
            path.AddRectangle(r);
            return path;
        }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void FillRound(Graphics g, Color color, RectangleF r, float radius)
    {
        using var path = RoundRect(r, radius);
        using var brush = new SolidBrush(color);
        g.FillPath(brush, path);
    }

    public static void DrawRound(Graphics g, Color color, RectangleF r, float radius, float width = 1f)
    {
        using var path = RoundRect(r, radius);
        using var pen = new Pen(color, width);
        g.DrawPath(pen, path);
    }

    public static Color WithAlpha(Color c, int alpha) => Color.FromArgb(alpha, c.R, c.G, c.B);

    /// <summary>First opaque background up the parent chain (for painting rounded corners).</summary>
    public static Color ParentBack(Control c)
    {
        for (var p = c.Parent; p != null; p = p.Parent)
            if (p.BackColor.A == 255) return p.BackColor;
        return Window;
    }

    public static void PrepareGraphics(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }

    public static void DrawGlyph(Graphics g, string glyph, float size, Color color, Rectangle bounds)
    {
        using var f = Icon(size);
        TextRenderer.DrawText(g, glyph, f, bounds, color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
    }

    public static Label MakeLabel(string text, Font font, Color color, Color back, bool autoSize = true) => new()
    {
        Text = text,
        Font = font,
        ForeColor = color,
        BackColor = back,
        AutoSize = autoSize,
        UseMnemonic = false,
        Margin = new Padding(0),
    };

    // ---- native window styling (Windows 10 1809+ / Windows 11) ----
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    static void SetAttr(IntPtr hwnd, int attr, int value)
    {
        try { DwmSetWindowAttribute(hwnd, attr, ref value, sizeof(int)); } catch { }
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    /// <summary>Dark title bar, rounded corners and a caption colour that matches the app.</summary>
    public static void StyleWindow(IntPtr hwnd)
    {
        SetAttr(hwnd, 20, 1);                   // DWMWA_USE_IMMERSIVE_DARK_MODE
        SetAttr(hwnd, 19, 1);                   // same, older Windows 10 builds
        SetAttr(hwnd, 33, 2);                   // DWMWA_WINDOW_CORNER_PREFERENCE = round
        SetAttr(hwnd, 35, ColorRef(Sidebar));   // DWMWA_CAPTION_COLOR (Windows 11)
        SetAttr(hwnd, 36, ColorRef(Text));      // DWMWA_TEXT_COLOR (Windows 11)
    }

    public static void RoundPopup(IntPtr hwnd) => SetAttr(hwnd, 33, 3); // round small

    /// <summary>Dark scrollbars for scrollable panels.</summary>
    public static void DarkScrollbars(Control c)
    {
        void Apply()
        {
            try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
        }
        if (c.IsHandleCreated) Apply();
        else c.HandleCreated += (_, _) => Apply();
    }
}
