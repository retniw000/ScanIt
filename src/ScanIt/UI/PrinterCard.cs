using ScanIt.Core;

namespace ScanIt.UI;

/// <summary>One row in the printer list.</summary>
public sealed class PrinterCard : Card
{
    readonly Label title, subtitle;
    readonly Pill pill;
    readonly ModernButton button;

    public PrinterInfo Printer { get; }
    public event EventHandler? ScanClicked;

    public PrinterCard(PrinterInfo p)
    {
        Printer = p;
        Height = 76;
        Margin = new Padding(0, 0, 0, 10);
        Padding = new Padding(0);

        bool canScan = p.Escl != null;
        title = Theme.MakeLabel(p.Model ?? "Unknown printer", Theme.CardTitle, Theme.Text, Theme.Surface, autoSize: false);
        title.AutoEllipsis = true;

        string ports = string.Join(", ", p.OpenPorts.Select(port => port switch
        {
            9100 => "RAW",
            631 => "IPP",
            515 => "LPD",
            _ => port.ToString(),
        }));
        var parts = new[] { p.Ip.ToString(), p.HostName, ports.Length > 0 ? ports : null }.Where(s => !string.IsNullOrWhiteSpace(s));
        subtitle = Theme.MakeLabel(string.Join("   ·   ", parts), Theme.Small, Theme.SubText, Theme.Surface, autoSize: false);
        subtitle.AutoEllipsis = true;

        pill = new Pill(canScan ? "Network scan ready" : "Print only", canScan ? Theme.Success : Theme.SubText);

        button = new ModernButton
        {
            Text = canScan ? "Scan" : "Needs driver",
            Glyph = canScan ? Theme.Glyphs.Scan : null,
            Kind = canScan ? ButtonKind.Primary : ButtonKind.Secondary,
            Enabled = canScan,
            Width = 132,
        };
        button.Click += (_, _) => ScanClicked?.Invoke(this, EventArgs.Empty);

        Controls.AddRange([title, subtitle, pill, button]);
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (button == null) return; // called from base constructor
        button.Location = new Point(Width - 18 - button.Width, (Height - button.Height) / 2);
        pill.Location = new Point(button.Left - 14 - pill.Width, (Height - pill.Height) / 2);
        int x = 80 * DeviceDpi / 96;
        int w = Math.Max(40, pill.Left - x - 16);
        int th = title.Font.Height + 4, sh = subtitle.Font.Height + 2;
        int top = (Height - th - sh) / 2;
        title.SetBounds(x, top, w, th);
        subtitle.SetBounds(x, top + th, w, sh);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        Theme.PrepareGraphics(g);
        int size = 44 * DeviceDpi / 96;
        var icon = new Rectangle(20 * DeviceDpi / 96, (Height - size) / 2, size, size);
        Theme.FillRound(g, Theme.WithAlpha(Printer.Escl != null ? Theme.Accent : Theme.SubText, 40), icon, 12);
        Theme.DrawGlyph(g, Theme.Glyphs.Print, 15f, Printer.Escl != null ? Theme.Accent : Theme.SubText, icon);
    }
}
