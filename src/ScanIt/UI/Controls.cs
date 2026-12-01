namespace ScanIt.UI;

/// <summary>Base for fully owner-drawn controls.</summary>
public abstract class PaintedControl : Control
{
    protected bool Hover { get; private set; }
    protected bool Pressed { get; private set; }

    protected PaintedControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        ForeColor = Theme.Text;
        Font = Theme.Body;
    }

    protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBack(this));
        Theme.PrepareGraphics(g);
        Draw(g);
    }

    protected abstract void Draw(Graphics g);
}

public enum ButtonKind { Primary, Secondary, Ghost, Danger }

public sealed class ModernButton : PaintedControl
{
    ButtonKind kind = ButtonKind.Secondary;
    string? glyph;

    public ButtonKind Kind { get => kind; set { kind = value; Invalidate(); } }
    public string? Glyph { get => glyph; set { glyph = value; Invalidate(); } }
    public int Radius { get; set; } = 8;

    public ModernButton()
    {
        Size = new Size(120, 36);
        Font = Theme.Button;
        Cursor = Cursors.Hand;
        Margin = new Padding(0, 0, 8, 0);
    }

    /// <summary>Resize the width to fit the text and glyph.</summary>
    public ModernButton FitWidth(int minWidth = 0)
    {
        int w = TextRenderer.MeasureText(Text, Font).Width + 32;
        if (!string.IsNullOrEmpty(glyph)) w += 24;
        Width = Math.Max(minWidth, w);
        return this;
    }

    protected override void Draw(Graphics g)
    {
        Color back, fore, border = Color.Empty;
        switch (kind)
        {
            case ButtonKind.Primary:
                back = Pressed ? Theme.AccentPressed : Hover ? Theme.AccentHover : Theme.Accent;
                fore = Color.White;
                break;
            case ButtonKind.Danger:
                back = Pressed ? Color.FromArgb(220, 80, 95) : Hover ? Color.FromArgb(255, 120, 132) : Theme.Danger;
                fore = Color.White;
                break;
            case ButtonKind.Ghost:
                back = Pressed ? Theme.Input : Hover ? Theme.SurfaceHover : Color.Empty;
                fore = Theme.Text;
                break;
            default:
                back = Pressed ? Theme.Input : Hover ? Theme.InputHover : Theme.Input;
                fore = Theme.Text;
                border = Theme.Border;
                break;
        }
        if (!Enabled)
        {
            back = kind == ButtonKind.Ghost ? Color.Empty : Theme.WithAlpha(Theme.Input, 160);
            fore = Theme.Disabled;
            border = Color.Empty;
        }

        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (!back.IsEmpty) Theme.FillRound(g, back, r, Radius);
        if (!border.IsEmpty) Theme.DrawRound(g, border, r, Radius);

        // content: [glyph] text, centred
        int textW = string.IsNullOrEmpty(Text) ? 0 : TextRenderer.MeasureText(g, Text, Font, Size.Empty, TextFormatFlags.NoPadding).Width;
        int glyphW = string.IsNullOrEmpty(glyph) ? 0 : (int)(Font.Size * 1.9f);
        int gap = glyphW > 0 && textW > 0 ? 6 : 0;
        int x = (Width - textW - glyphW - gap) / 2;
        if (glyphW > 0)
        {
            Theme.DrawGlyph(g, glyph!, Font.Size, fore, new Rectangle(x, 0, glyphW, Height));
            x += glyphW + gap;
        }
        if (textW > 0)
        {
            TextRenderer.DrawText(g, Text, Font, new Rectangle(x, 0, textW + 2, Height), fore,
                TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }
    }
}

/// <summary>Pill-shaped segmented control (e.g. Flatbed | Feeder).</summary>
public sealed class Segmented : PaintedControl
{
    string[] options = [];
    int selected;
    int hoverIndex = -1;

    public event EventHandler? SelectedIndexChanged;

    public Segmented()
    {
        Height = 36;
        Cursor = Cursors.Hand;
        Font = Theme.Button;
    }

    public void SetOptions(string[] newOptions, int select)
    {
        options = newOptions;
        selected = options.Length == 0 ? 0 : Math.Clamp(select, 0, options.Length - 1);
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value == selected || value < 0 || value >= options.Length) return;
            selected = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public string? SelectedText => options.Length > 0 ? options[selected] : null;

    int IndexAt(int x) => options.Length == 0 ? -1 : Math.Clamp(x * options.Length / Math.Max(1, Width), 0, options.Length - 1);

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexAt(e.X);
        if (i != hoverIndex) { hoverIndex = i; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e) { hoverIndex = -1; base.OnMouseLeave(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Enabled && e.Button == MouseButtons.Left) SelectedIndex = IndexAt(e.X);
        base.OnMouseClick(e);
    }

    protected override void Draw(Graphics g)
    {
        var outer = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Theme.Input, outer, 8);
        Theme.DrawRound(g, Theme.Border, outer, 8);
        if (options.Length == 0) return;

        float segW = (Width - 6f) / options.Length;
        for (int i = 0; i < options.Length; i++)
        {
            var seg = new RectangleF(3 + i * segW, 3, segW, Height - 6);
            bool isSel = i == selected;
            if (isSel)
                Theme.FillRound(g, Enabled ? Theme.Accent : Theme.Border, seg, 6);
            else if (i == hoverIndex && Enabled)
                Theme.FillRound(g, Theme.InputHover, seg, 6);

            Color fore = !Enabled ? Theme.Disabled : isSel ? Color.White : i == hoverIndex ? Theme.Text : Theme.SubText;
            TextRenderer.DrawText(g, options[i], Font, Rectangle.Round(seg), fore,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}

public sealed class ToggleSwitch : PaintedControl
{
    bool on;
    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        Size = new Size(44, 24);
        Cursor = Cursors.Hand;
    }

    public bool Checked
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        if (Enabled && e.Button == MouseButtons.Left) Checked = !Checked;
        base.OnMouseClick(e);
    }

    protected override void Draw(Graphics g)
    {
        float h = Height - 2;
        var track = new RectangleF(0.5f, 0.5f, Width - 1.5f, h);
        Color trackColor = on ? (Hover ? Theme.AccentHover : Theme.Accent) : (Hover ? Theme.InputHover : Theme.Input);
        Theme.FillRound(g, trackColor, track, h / 2);
        if (!on) Theme.DrawRound(g, Theme.Border, track, h / 2);

        float knob = h - 8;
        float x = on ? Width - knob - 5 : 4.5f;
        using var b = new SolidBrush(on ? Color.White : Theme.SubText);
        g.FillEllipse(b, x, 4.5f, knob, knob);
    }
}

/// <summary>Thin progress line; determinate or indeterminate.</summary>
public sealed class SlimProgress : PaintedControl
{
    readonly System.Windows.Forms.Timer timer = new() { Interval = 16 };
    double value;
    bool indeterminate;
    float phase;

    public SlimProgress()
    {
        Height = 3;
        timer.Tick += (_, _) =>
        {
            phase += 0.012f;
            if (phase > 1.35f) phase = -0.35f;
            Invalidate();
        };
    }

    public double Value { get => value; set { this.value = Math.Clamp(value, 0, 1); Invalidate(); } }

    public bool Indeterminate
    {
        get => indeterminate;
        set { indeterminate = value; timer.Enabled = value; Invalidate(); }
    }

    protected override void Draw(Graphics g)
    {
        using (var track = new SolidBrush(Theme.WithAlpha(Theme.Border, 120)))
            g.FillRectangle(track, 0, 0, Width, Height);
        using var fill = new SolidBrush(Theme.Accent);
        if (indeterminate)
            g.FillRectangle(fill, phase * Width, 0, Width * 0.3f, Height);
        else if (value > 0)
            g.FillRectangle(fill, 0, 0, (float)(Width * value), Height);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) timer.Dispose();
        base.Dispose(disposing);
    }
}

/// <summary>Rounded surface that hosts other controls.</summary>
public class Card : Panel
{
    public int Radius { get; set; } = 12;
    public bool ShowBorder { get; set; } = true;

    public Card()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Surface;
        ForeColor = Theme.Text;
        Padding = new Padding(16);
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Theme.ParentBack(this));
        Theme.PrepareGraphics(g);
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, BackColor, r, Radius);
        if (ShowBorder) Theme.DrawRound(g, Theme.Border, r, Radius);
    }
}

/// <summary>Dropdown with a dark popup menu (replaces the light system ComboBox).</summary>
public sealed class SelectBox : PaintedControl
{
    readonly List<object> items = new();
    readonly ContextMenuStrip menu;
    int selected = -1;
    bool open;

    public event EventHandler? SelectedIndexChanged;
    public Func<object, string>? Formatter { get; set; }
    public string Placeholder { get; set; } = "";

    public SelectBox()
    {
        Height = 36;
        Cursor = Cursors.Hand;
        menu = new ContextMenuStrip
        {
            Renderer = new DarkMenuRenderer(),
            ShowImageMargin = false,
            ShowCheckMargin = false,
            BackColor = Theme.Input,
            ForeColor = Theme.Text,
            Font = Theme.Body,
            Padding = new Padding(2, 4, 2, 4),
        };
        menu.Opened += (_, _) => { open = true; Theme.RoundPopup(menu.Handle); Invalidate(); };
        menu.Closed += (_, _) => { open = false; Invalidate(); };
    }

    public IReadOnlyList<object> Items => items;

    public void SetItems(IEnumerable<object> newItems, int select = 0)
    {
        items.Clear();
        items.AddRange(newItems);
        selected = items.Count == 0 ? -1 : Math.Clamp(select, 0, items.Count - 1);
        Invalidate();
        SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
    }

    public int SelectedIndex
    {
        get => selected;
        set
        {
            if (value == selected || value < -1 || value >= items.Count) return;
            selected = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public object? SelectedItem => selected >= 0 && selected < items.Count ? items[selected] : null;

    string Format(object o) => Formatter?.Invoke(o) ?? o.ToString() ?? "";

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (!Enabled || e.Button != MouseButtons.Left || items.Count == 0) return;

        menu.Items.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            int index = i;
            var mi = new ToolStripMenuItem(Format(items[i]))
            {
                AutoSize = false,
                Size = new Size(Math.Max(80, Width - 8), Math.Max(28, Height - 6)),
                ForeColor = i == selected ? Theme.Accent : Theme.Text,
                Font = i == selected ? Theme.Button : Theme.Body,
                Padding = new Padding(4, 0, 4, 0),
            };
            mi.Click += (_, _) => SelectedIndex = index;
            menu.Items.Add(mi);
        }
        menu.Show(this, new Point(0, Height + 4));
    }

    protected override void Draw(Graphics g)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, !Enabled ? Theme.WithAlpha(Theme.Input, 160) : (Hover || open) ? Theme.InputHover : Theme.Input, r, 8);
        Theme.DrawRound(g, open ? Theme.Accent : Theme.Border, r, 8);

        string text = SelectedItem is { } item ? Format(item) : Placeholder;
        Color fore = !Enabled ? Theme.Disabled : SelectedItem == null ? Theme.SubText : Theme.Text;
        TextRenderer.DrawText(g, text, Font, new Rectangle(12, 0, Width - 44, Height), fore,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        Theme.DrawGlyph(g, Theme.Glyphs.ChevronDown, 8f, Enabled ? Theme.SubText : Theme.Disabled, new Rectangle(Width - 32, 0, 24, Height));
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) menu.Dispose();
        base.Dispose(disposing);
    }
}

sealed class DarkMenuRenderer : ToolStripProfessionalRenderer
{
    public DarkMenuRenderer() : base(new DarkColors()) { RoundedEdges = false; }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        using var b = new SolidBrush(Theme.Input);
        e.Graphics.FillRectangle(b, e.AffectedBounds);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using var p = new Pen(Theme.Border);
        e.Graphics.DrawRectangle(p, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected) return;
        Theme.PrepareGraphics(e.Graphics);
        Theme.FillRound(e.Graphics, Theme.SurfaceHover, new RectangleF(2, 1, e.Item.Width - 4, e.Item.Height - 2), 6);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.ForeColor;
        base.OnRenderItemText(e);
    }
}

sealed class DarkColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground => Theme.Input;
    public override Color MenuBorder => Theme.Border;
    public override Color MenuItemBorder => Theme.SurfaceHover;
    public override Color MenuItemSelected => Theme.SurfaceHover;
    public override Color ImageMarginGradientBegin => Theme.Input;
    public override Color ImageMarginGradientMiddle => Theme.Input;
    public override Color ImageMarginGradientEnd => Theme.Input;
    public override Color SeparatorDark => Theme.Border;
    public override Color SeparatorLight => Theme.Border;
}

/// <summary>Borderless TextBox inside a rounded frame.</summary>
public sealed class ModernTextBox : PaintedControl
{
    public TextBox Box { get; } = new()
    {
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Input,
        ForeColor = Theme.Text,
        Font = Theme.Body,
    };

    public ModernTextBox()
    {
        Height = 36;
        Cursor = Cursors.IBeam;
        Controls.Add(Box);
        Box.GotFocus += (_, _) => Invalidate();
        Box.LostFocus += (_, _) => Invalidate();
    }

    public string Value { get => Box.Text; set => Box.Text = value; }

    protected override void OnMouseClick(MouseEventArgs e) { Box.Focus(); base.OnMouseClick(e); }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Box.SetBounds(12, (Height - Box.PreferredHeight) / 2, Math.Max(10, Width - 24), Box.PreferredHeight);
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        Box.Enabled = Enabled;
        base.OnEnabledChanged(e);
    }

    protected override void Draw(Graphics g)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Theme.Input, r, 8);
        Theme.DrawRound(g, Box.Focused ? Theme.Accent : Theme.Border, r, 8);
    }
}

/// <summary>Small rounded status badge.</summary>
public sealed class Pill : PaintedControl
{
    Color tint;

    public Pill(string text, Color tint)
    {
        this.tint = tint;
        Font = Theme.Caption;
        Text = text;
        var size = TextRenderer.MeasureText(text, Font);
        Size = new Size(size.Width + 20, size.Height + 8);
    }

    public Color Tint { get => tint; set { tint = value; Invalidate(); } }

    protected override void Draw(Graphics g)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Theme.WithAlpha(tint, 38), r, Height / 2f);
        TextRenderer.DrawText(g, Text, Font, ClientRectangle, tint,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

/// <summary>Sidebar navigation item.</summary>
public sealed class NavButton : PaintedControl
{
    bool selected;
    public string Glyph { get; }

    public NavButton(string glyph, string text)
    {
        Glyph = glyph;
        Text = text;
        Size = new Size(192, 42);
        Margin = new Padding(0, 0, 0, 4);
        Cursor = Cursors.Hand;
        Font = Theme.Button;
    }

    public bool Selected { get => selected; set { selected = value; Invalidate(); } }

    protected override void Draw(Graphics g)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        if (selected) Theme.FillRound(g, Color.FromArgb(36, 36, 46), r, 8);
        else if (Hover) Theme.FillRound(g, Color.FromArgb(28, 28, 34), r, 8);
        if (selected) Theme.FillRound(g, Theme.Accent, new RectangleF(0, Height * 0.28f, 3, Height * 0.44f), 1.5f);

        Theme.DrawGlyph(g, Glyph, 12f, selected ? Theme.Accent : Hover ? Theme.Text : Theme.SubText, new Rectangle(10, 0, 30, Height));
        TextRenderer.DrawText(g, Text, Font, new Rectangle(46, 0, Width - 50, Height), selected || Hover ? Theme.Text : Theme.SubText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
    }
}

/// <summary>Large preview area with an empty state.</summary>
public sealed class PreviewCanvas : PaintedControl
{
    Image? image;
    public string EmptyTitle { get; set; } = "Nothing scanned yet";
    public string EmptyHint { get; set; } = "Pick a scanner and press Scan. Pages show up here.";

    public Image? Image { get => image; set { image = value; Invalidate(); } }

    protected override void Draw(Graphics g)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Theme.Canvas, r, 10);

        if (image == null)
        {
            int cy = Height / 2;
            Theme.DrawGlyph(g, Theme.Glyphs.Scan, 34f, Theme.Border, new Rectangle(0, cy - 90, Width, 70));
            using var titleFont = Theme.Semibold(12f);
            TextRenderer.DrawText(g, EmptyTitle, titleFont, new Rectangle(0, cy - 10, Width, 28), Theme.Text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            TextRenderer.DrawText(g, EmptyHint, Theme.Body, new Rectangle(20, cy + 18, Width - 40, 40), Theme.SubText,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.Top | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }

        const int margin = 24;
        float avW = Width - margin * 2, avH = Height - margin * 2;
        if (avW < 10 || avH < 10) return;
        float scale = Math.Min(avW / image.Width, avH / image.Height);
        float w = image.Width * scale, h = image.Height * scale;
        var dest = new RectangleF((Width - w) / 2, (Height - h) / 2, w, h);

        using (var shadow = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            g.FillRectangle(shadow, dest.X + 4, dest.Y + 6, dest.Width, dest.Height);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(image, dest);
    }
}

/// <summary>Page thumbnail in the tray, with a delete button on hover.</summary>
public sealed class ThumbTile : PaintedControl
{
    bool selected;
    public Image Thumb { get; }
    public int PageNumber { get; set; }

    public event EventHandler? TileClicked;
    public event EventHandler? DeleteClicked;

    public ThumbTile(Image thumb, int pageNumber)
    {
        Thumb = thumb;
        PageNumber = pageNumber;
        Size = new Size(96, 128);
        Margin = new Padding(0, 0, 10, 0);
        Cursor = Cursors.Hand;
        Font = Theme.Small;
    }

    public bool Selected { get => selected; set { selected = value; Invalidate(); } }

    Rectangle DeleteRect => new(Width - 30, 6, 24, 24);

    protected override void OnMouseMove(MouseEventArgs e) { Invalidate(); base.OnMouseMove(e); }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;
        if (DeleteRect.Contains(e.Location)) DeleteClicked?.Invoke(this, EventArgs.Empty);
        else TileClicked?.Invoke(this, EventArgs.Empty);
    }

    protected override void Draw(Graphics g)
    {
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        Theme.FillRound(g, Hover ? Theme.SurfaceHover : Theme.Input, r, 8);

        var area = new RectangleF(8, 8, Width - 16, Height - 34);
        float scale = Math.Min(area.Width / Thumb.Width, area.Height / Thumb.Height);
        float w = Thumb.Width * scale, h = Thumb.Height * scale;
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
        g.DrawImage(Thumb, area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h);

        TextRenderer.DrawText(g, $"Page {PageNumber}", Font, new Rectangle(0, Height - 26, Width, 22),
            selected ? Theme.Text : Theme.SubText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        if (selected) Theme.DrawRound(g, Theme.Accent, new RectangleF(1, 1, Width - 2.5f, Height - 2.5f), 8, 2f);

        if (Hover)
        {
            var d = DeleteRect;
            bool overDelete = d.Contains(PointToClient(Cursor.Position));
            using var b = new SolidBrush(overDelete ? Theme.Danger : Color.FromArgb(200, 20, 20, 24));
            g.FillEllipse(b, d);
            Theme.DrawGlyph(g, Theme.Glyphs.Cancel, 7f, Color.White, d);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Thumb.Dispose();
        base.Dispose(disposing);
    }
}
