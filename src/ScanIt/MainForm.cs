using System.Diagnostics;
using System.Net;
using ScanIt.Core;
using ScanIt.Scanning;
using ScanIt.UI;

namespace ScanIt;

public sealed class MainForm : Form
{
    enum StatusKind { Info, Busy, Success, Error }

    readonly AppSettings settings = AppSettings.Load();

    // ---- shell ----
    readonly Panel sidebar = new() { Dock = DockStyle.Left, Width = 224, BackColor = Theme.Sidebar, Padding = new Padding(16, 18, 16, 16) };
    readonly Panel content = new() { Dock = DockStyle.Fill, BackColor = Theme.Window, Padding = new Padding(28, 22, 28, 18) };
    readonly NavButton navScan = new(Theme.Glyphs.Scan, "Scan");
    readonly NavButton navPrinters = new(Theme.Glyphs.Print, "Printers");
    readonly NavButton navSettings = new(Theme.Glyphs.Settings, "Settings");
    readonly Panel pageScan = new() { Dock = DockStyle.Fill, BackColor = Theme.Window };
    readonly Panel pagePrinters = new() { Dock = DockStyle.Fill, BackColor = Theme.Window };
    readonly Panel pageSettings = new() { Dock = DockStyle.Fill, BackColor = Theme.Window };

    // ---- status bar ----
    readonly SlimProgress statusProgress = new() { Dock = DockStyle.Top, Height = 2 };
    readonly Label statusGlyph = Theme.MakeLabel(Theme.Glyphs.Info, Theme.Icon(10f), Theme.SubText, Theme.Sidebar);
    readonly Label statusText = Theme.MakeLabel("Ready", Theme.Small, Theme.SubText, Theme.Sidebar);
    readonly LinkLabel statusLink = new()
    {
        Text = "Show in folder", AutoSize = true, Font = Theme.Small, BackColor = Theme.Sidebar, Visible = false,
        LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentHover, VisitedLinkColor = Theme.Accent,
        LinkBehavior = LinkBehavior.HoverUnderline, Margin = new Padding(12, 0, 0, 0),
    };
    string? statusPath;

    // ---- scan page ----
    readonly SelectBox cboDevice = new() { Dock = DockStyle.Fill, Placeholder = "No scanners found", Margin = new Padding(0) };
    readonly ModernButton btnRefresh = new() { Glyph = Theme.Glyphs.Refresh, Size = new Size(36, 36), Kind = ButtonKind.Secondary, Margin = new Padding(8, 0, 0, 0) };
    readonly Label lblDeviceKind = Theme.MakeLabel("", Theme.Small, Theme.SubText, Theme.Surface);
    readonly Segmented segSource = new() { Dock = DockStyle.Top };
    readonly Segmented segColor = new() { Dock = DockStyle.Top };
    readonly SelectBox cboDpi = new() { Dock = DockStyle.Top, Formatter = o => $"{o} dpi" };
    readonly SelectBox cboPaper = new() { Dock = DockStyle.Top };
    readonly ToggleSwitch tglAutoSave = new();
    readonly Label lblAutoSavePath = Theme.MakeLabel("", Theme.Small, Theme.SubText, Theme.Surface, autoSize: false);
    readonly ModernButton btnScan = new() { Text = "Scan", Glyph = Theme.Glyphs.Scan, Kind = ButtonKind.Primary, Dock = DockStyle.Top, Height = 46 };
    readonly PreviewCanvas preview = new() { Dock = DockStyle.Fill };
    readonly Label lblPageInfo = Theme.MakeLabel("No pages", Theme.Small, Theme.SubText, Theme.Surface);
    readonly ModernButton btnSaveAs = new() { Text = "Save as…", Glyph = Theme.Glyphs.SaveAs, Kind = ButtonKind.Ghost };
    readonly ModernButton btnOpenFolder = new() { Text = "Open folder", Glyph = Theme.Glyphs.Folder, Kind = ButtonKind.Ghost };
    readonly ModernButton btnClear = new() { Text = "Clear", Glyph = Theme.Glyphs.Delete, Kind = ButtonKind.Ghost };
    readonly FlowLayoutPanel tray = new()
    {
        Dock = DockStyle.Bottom, Height = 150, BackColor = Theme.Surface, WrapContents = false, AutoScroll = true,
        FlowDirection = FlowDirection.LeftToRight, Padding = new Padding(2, 10, 2, 0),
    };

    // ---- printers page ----
    readonly ModernButton btnDiscover = new() { Text = "Search network", Glyph = Theme.Glyphs.Search, Kind = ButtonKind.Primary };
    readonly ModernTextBox txtIp = new() { Width = 230, Margin = new Padding(16, 0, 8, 0) };
    readonly ModernButton btnAddIp = new() { Text = "Add", Glyph = Theme.Glyphs.Add, Kind = ButtonKind.Secondary };
    readonly SlimProgress discoverProgress = new() { Dock = DockStyle.Top, Height = 3, Visible = false };
    readonly Label lblDiscover = Theme.MakeLabel("Search your Wi-Fi/LAN for printers, or add one by its IP address.", Theme.Body, Theme.SubText, Theme.Window, autoSize: false);
    readonly FlowLayoutPanel printerList = new()
    {
        Dock = DockStyle.Fill, BackColor = Theme.Window, WrapContents = false, AutoScroll = true,
        FlowDirection = FlowDirection.TopDown, Padding = new Padding(0, 4, 0, 0),
    };
    readonly Label lblNoPrinters = Theme.MakeLabel("No printers yet.\nClick \"Search network\" to look for printers on your network.",
        Theme.Body, Theme.SubText, Theme.Window, autoSize: false);

    // ---- settings page ----
    readonly ToggleSwitch tglAutoSave2 = new();
    readonly ModernTextBox txtFolder = new() { Dock = DockStyle.Fill, Margin = new Padding(0) };
    readonly ModernButton btnBrowse = new() { Text = "Browse…", Kind = ButtonKind.Secondary, Margin = new Padding(8, 0, 0, 0) };
    readonly ModernButton btnOpenFolder2 = new() { Text = "Open", Glyph = Theme.Glyphs.Folder, Kind = ButtonKind.Ghost, Margin = new Padding(4, 0, 0, 0) };
    readonly Segmented segFormat = new() { Width = 300 };
    readonly Label lblFormatHint = Theme.MakeLabel("", Theme.Small, Theme.SubText, Theme.Surface);
    readonly Label lblNamePreview = Theme.MakeLabel("", Theme.Small, Theme.SubText, Theme.Surface);

    // ---- state ----
    readonly List<PrinterInfo> printers = new();
    readonly List<PageImage> pages = new();
    readonly List<ThumbTile> tiles = new();
    int selectedPage = -1;
    int previewVersion;
    CancellationTokenSource? discoverCts, scanCts;
    bool updatingUi;

    public MainForm()
    {
        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "ScanIt";
        Size = new Size(1220, 800);
        MinimumSize = new Size(1000, 660);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Theme.Window;
        ForeColor = Theme.Text;
        Font = Theme.Body;

        SuspendLayout();
        BuildScanPage();
        BuildPrintersPage();
        BuildSettingsPage();
        content.Controls.Add(pageScan);
        content.Controls.Add(pagePrinters);
        content.Controls.Add(pageSettings);
        Controls.Add(content);
        Controls.Add(BuildStatusBar());
        Controls.Add(BuildSidebar());
        ResumeLayout(true);

        ShowPage(pageScan);
        ApplySettingsToUi();
        UpdatePageUi();

        Shown += async (_, _) =>
        {
            await ReconnectSavedPrintersAsync();
            await RefreshDevicesAsync();
        };
        FormClosing += (_, _) =>
        {
            discoverCts?.Cancel();
            scanCts?.Cancel();
            settings.Save();
        };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.StyleWindow(Handle);
    }

    T Scaled<T>(T control) where T : Control
    {
        float s = DeviceDpi / 96f;
        if (Math.Abs(s - 1f) > 0.01f) control.Scale(new SizeF(s, s));
        return control;
    }

    // =====================================================================
    //  Shell
    // =====================================================================

    Control BuildSidebar()
    {
        var logo = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Theme.Sidebar };
        logo.Paint += (_, e) =>
        {
            var g = e.Graphics;
            Theme.PrepareGraphics(g);
            var badge = new Rectangle(4, 8, 38, 38);
            Theme.FillRound(g, Theme.Accent, badge, 10);
            Theme.DrawGlyph(g, Theme.Glyphs.Scan, 14f, Color.White, badge);
            using var f = Theme.Display(17f);
            TextRenderer.DrawText(g, "ScanIt", f, new Rectangle(52, 4, 160, 46), Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        };

        var nav = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            BackColor = Theme.Sidebar, Padding = new Padding(0, 14, 0, 0),
        };
        nav.Controls.AddRange([navScan, navPrinters, navSettings]);
        navScan.Click += (_, _) => ShowPage(pageScan);
        navPrinters.Click += (_, _) => ShowPage(pagePrinters);
        navSettings.Click += (_, _) => ShowPage(pageSettings);

        string version = Application.ProductVersion.Split('+')[0];
        var footer = Theme.MakeLabel($"Version {version}\nRAW · IPP · LPD · SNMP · eSCL · WIA", Theme.Small, Theme.Disabled, Theme.Sidebar, autoSize: false);
        footer.Dock = DockStyle.Bottom;
        footer.Height = 40;

        sidebar.Controls.Add(nav);
        sidebar.Controls.Add(logo);
        sidebar.Controls.Add(footer);
        return sidebar;
    }

    Control BuildStatusBar()
    {
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Theme.Sidebar };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar, WrapContents = false, Padding = new Padding(16, 8, 16, 0) };
        statusGlyph.Margin = new Padding(0, 1, 8, 0);
        statusText.Margin = new Padding(0);
        statusText.AutoEllipsis = true;
        flow.Controls.AddRange([statusGlyph, statusText, statusLink]);
        statusLink.LinkClicked += (_, _) => RevealInExplorer(statusPath);
        bar.Controls.Add(flow);
        bar.Controls.Add(statusProgress);
        return bar;
    }

    void ShowPage(Panel page)
    {
        foreach (var p in new[] { pageScan, pagePrinters, pageSettings }) p.Visible = p == page;
        navScan.Selected = page == pageScan;
        navPrinters.Selected = page == pagePrinters;
        navSettings.Selected = page == pageSettings;
    }

    static Control Header(string title, string subtitle, Color back)
    {
        var panel = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = back };
        var t = Theme.MakeLabel(title, Theme.Title, Theme.Text, back);
        t.Location = new Point(0, 0);
        var s = Theme.MakeLabel(subtitle, Theme.Body, Theme.SubText, back);
        s.Location = new Point(2, 42);
        panel.Controls.AddRange([t, s]);
        return panel;
    }

    static Label Caption(string text) =>
        new()
        {
            Text = text.ToUpperInvariant(), Font = Theme.Caption, ForeColor = Theme.SubText, BackColor = Theme.Surface,
            AutoSize = true, Margin = new Padding(0, 14, 0, 6), UseMnemonic = false,
        };

    static Panel Gap(int height, Color back) => new() { Dock = DockStyle.Top, Height = height, BackColor = back };

    void SetStatus(string text, StatusKind kind = StatusKind.Info, string? revealPath = null)
    {
        statusText.Text = text;
        (statusGlyph.Text, statusGlyph.ForeColor) = kind switch
        {
            StatusKind.Busy => (Theme.Glyphs.Sync, Theme.Accent),
            StatusKind.Success => (Theme.Glyphs.Accept, Theme.Success),
            StatusKind.Error => (Theme.Glyphs.Error, Theme.Danger),
            _ => (Theme.Glyphs.Info, Theme.SubText),
        };
        statusText.ForeColor = kind == StatusKind.Error ? Theme.Danger : kind == StatusKind.Success ? Theme.Text : Theme.SubText;
        statusProgress.Indeterminate = kind == StatusKind.Busy;
        statusPath = revealPath;
        statusLink.Visible = revealPath != null;
        statusText.MaximumSize = new Size(Math.Max(200, ClientSize.Width - 420), 0);
    }

    static void RevealInExplorer(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (File.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            else if (Directory.Exists(path))
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        }
        catch { }
    }

    void OpenSaveFolder()
    {
        try
        {
            Directory.CreateDirectory(settings.SaveFolder);
            RevealInExplorer(settings.SaveFolder);
        }
        catch (Exception ex)
        {
            SetStatus("Couldn't open the folder: " + ex.Message, StatusKind.Error);
        }
    }

    // =====================================================================
    //  Scan page
    // =====================================================================

    void BuildScanPage()
    {
        // ---- left: settings card ----
        var settingsCard = new Card { Dock = DockStyle.Left, Width = 340, Padding = new Padding(20, 8, 20, 20) };

        var deviceRow = new TableLayoutPanel { Dock = DockStyle.Top, Height = 36, ColumnCount = 2, RowCount = 1, BackColor = Theme.Surface, Margin = new Padding(0) };
        deviceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        deviceRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 44));
        deviceRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        deviceRow.Controls.Add(cboDevice, 0, 0);
        deviceRow.Controls.Add(btnRefresh, 1, 0);
        btnRefresh.Dock = DockStyle.Right;

        lblDeviceKind.AutoSize = false;
        lblDeviceKind.Dock = DockStyle.Top;
        lblDeviceKind.Height = 22;
        lblDeviceKind.TextAlign = ContentAlignment.BottomLeft;

        var autoRow = new Panel { Dock = DockStyle.Top, Height = 52, BackColor = Theme.Surface };
        tglAutoSave.Location = new Point(0, 4);
        var autoTitle = Theme.MakeLabel("Auto-save", Theme.Button, Theme.Text, Theme.Surface);
        autoTitle.Location = new Point(54, 4);
        autoTitle.Cursor = Cursors.Hand;
        autoTitle.Click += (_, _) => ShowPage(pageSettings);
        lblAutoSavePath.SetBounds(54, 26, 240, 20);
        lblAutoSavePath.AutoEllipsis = true;
        lblAutoSavePath.Cursor = Cursors.Hand;
        lblAutoSavePath.Click += (_, _) => ShowPage(pageSettings);
        autoRow.Controls.AddRange([tglAutoSave, autoTitle, lblAutoSavePath]);
        autoRow.Resize += (_, _) =>
        {
            int x = tglAutoSave.Right + 10;
            autoTitle.Left = x;
            lblAutoSavePath.SetBounds(x, autoTitle.Bottom + 2, Math.Max(40, autoRow.Width - x), lblAutoSavePath.Font.Height + 4);
        };

        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 46 + 16 + 52, BackColor = Theme.Surface };
        bottom.Controls.Add(btnScan);
        bottom.Controls.Add(Gap(16, Theme.Surface));
        bottom.Controls.Add(autoRow);

        // Dock=Top stacks bottom-up, so add in reverse visual order.
        Control[] stack =
        [
            CaptionPanel("Scanner"), deviceRow, lblDeviceKind,
            CaptionPanel("Source"), segSource,
            CaptionPanel("Color"), segColor,
            CaptionPanel("Resolution"), cboDpi,
            CaptionPanel("Paper size"), cboPaper,
        ];
        for (int i = stack.Length - 1; i >= 0; i--) settingsCard.Controls.Add(stack[i]);
        settingsCard.Controls.Add(bottom);

        // ---- right: preview card ----
        var previewCard = new Card { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 16) };
        var previewHeader = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = Theme.Surface };
        var previewTitle = Theme.MakeLabel("Preview", Theme.CardTitle, Theme.Text, Theme.Surface);
        previewTitle.Location = new Point(4, 4);
        lblPageInfo.Location = new Point(6, 28);
        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Right, AutoSize = true, FlowDirection = FlowDirection.LeftToRight, WrapContents = false,
            BackColor = Theme.Surface, Padding = new Padding(0, 4, 0, 0),
        };
        actions.Controls.AddRange([btnSaveAs.FitWidth(), btnOpenFolder.FitWidth(), btnClear.FitWidth()]);
        previewHeader.Controls.AddRange([previewTitle, lblPageInfo, actions]);

        Theme.DarkScrollbars(tray);
        previewCard.Controls.Add(preview);
        previewCard.Controls.Add(Gap(12, Theme.Surface));
        previewCard.Controls.Add(previewHeader);
        previewCard.Controls.Add(tray);

        pageScan.Controls.Add(previewCard);
        pageScan.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 20, BackColor = Theme.Window });
        pageScan.Controls.Add(settingsCard);
        pageScan.Controls.Add(Header("Scan", "Pick a scanner, set it up, and press Scan.", Theme.Window));

        // ---- events ----
        cboPaper.SetItems(PaperSize.All);
        segColor.SetOptions(["Color", "Grayscale"], 0);
        segSource.SetOptions(["Flatbed"], 0);

        btnRefresh.Click += async (_, _) => await RefreshDevicesAsync();
        cboDevice.SelectedIndexChanged += (_, _) => OnDeviceChanged();
        segSource.SelectedIndexChanged += (_, _) => { if (!updatingUi) { settings.Feeder = segSource.SelectedText == "Feeder"; settings.Save(); } };
        segColor.SelectedIndexChanged += (_, _) => { if (!updatingUi) { settings.Grayscale = segColor.SelectedIndex == 1; settings.Save(); } };
        cboDpi.SelectedIndexChanged += (_, _) => { if (!updatingUi && cboDpi.SelectedItem is int d) { settings.Dpi = d; settings.Save(); } };
        cboPaper.SelectedIndexChanged += (_, _) => { if (!updatingUi && cboPaper.SelectedItem is PaperSize p) { settings.Paper = p.Name; settings.Save(); } };
        tglAutoSave.CheckedChanged += (_, _) => SetAutoSave(tglAutoSave.Checked);
        btnScan.Click += async (_, _) => await ScanOrCancelAsync();
        btnSaveAs.Click += (_, _) => SaveAllAs();
        btnOpenFolder.Click += (_, _) => OpenSaveFolder();
        btnClear.Click += (_, _) => ClearPages();
    }

    static Panel CaptionPanel(string text)
    {
        var p = new Panel { Dock = DockStyle.Top, Height = 34, BackColor = Theme.Surface };
        var l = Caption(text);
        l.Location = new Point(0, 14);
        p.Controls.Add(l);
        return p;
    }

    void ApplySettingsToUi()
    {
        updatingUi = true;
        try
        {
            segColor.SelectedIndex = settings.Grayscale ? 1 : 0;
            int paperIdx = Array.FindIndex(PaperSize.All, p => p.Name == settings.Paper);
            cboPaper.SelectedIndex = paperIdx >= 0 ? paperIdx : 0;
            tglAutoSave.Checked = settings.AutoSave;
            tglAutoSave2.Checked = settings.AutoSave;
            txtFolder.Value = settings.SaveFolder;
            segFormat.SelectedIndex = Math.Max(0, Array.IndexOf(Saver.Formats, settings.Format));
        }
        finally
        {
            updatingUi = false;
        }
        UpdateAutoSaveLabels();
    }

    void SetAutoSave(bool on)
    {
        if (updatingUi) return;
        settings.AutoSave = on;
        settings.Save();
        updatingUi = true;
        tglAutoSave.Checked = on;
        tglAutoSave2.Checked = on;
        updatingUi = false;
        UpdateAutoSaveLabels();
    }

    void UpdateAutoSaveLabels()
    {
        string fmt = settings.Format.ToUpperInvariant();
        lblAutoSavePath.Text = settings.AutoSave ? $"{fmt} → {settings.SaveFolder}" : "Off. Use \"Save as…\" to keep scans.";
        lblAutoSavePath.ForeColor = settings.AutoSave ? Theme.SubText : Theme.Warning;
        lblFormatHint.Text = settings.Format == "pdf"
            ? "One PDF per scan. Pages from the feeder go into the same file."
            : $"One {fmt} file per page.";
        lblNamePreview.Text = "Files are named like  " + Saver.BaseName(DateTime.Now) +
                              (settings.Format == "pdf" ? ".pdf" : $"_p1.{settings.Format}");
    }

    async Task RefreshDevicesAsync()
    {
        btnRefresh.Enabled = false;
        try
        {
            var devices = new List<IScanDevice>();
            devices.AddRange(printers.Where(p => p.Escl != null).Select(p => new EsclDevice(p)));
            try
            {
                devices.AddRange(await WiaDevice.ListAsync());
            }
            catch (Exception ex)
            {
                SetStatus("Couldn't list Windows scanners: " + ex.Message, StatusKind.Error);
            }

            string? want = (cboDevice.SelectedItem as IScanDevice)?.DisplayName ?? settings.LastDevice;
            int idx = devices.FindIndex(d => d.DisplayName == want);
            cboDevice.SetItems(devices, idx >= 0 ? idx : 0);
            if (devices.Count == 0)
            {
                lblDeviceKind.Text = "Search the network on the Printers page, or plug in a scanner.";
                segSource.SetOptions(["Flatbed"], 0);
                cboDpi.SetItems(Array.Empty<object>());
            }
        }
        finally
        {
            btnRefresh.Enabled = scanCts == null;
        }
    }

    void OnDeviceChanged()
    {
        if (cboDevice.SelectedItem is not IScanDevice d) return;
        updatingUi = true;
        try
        {
            lblDeviceKind.Text = d.Kind == "Network" ? "Network scanner (eSCL / AirScan), no driver needed" : "Installed in Windows (WIA driver)";

            var sources = new List<string>();
            if (d.HasFlatbed) sources.Add("Flatbed");
            if (d.HasFeeder) sources.Add("Feeder");
            int srcIdx = settings.Feeder ? sources.IndexOf("Feeder") : 0;
            segSource.SetOptions(sources.ToArray(), Math.Max(0, srcIdx));

            var res = d.Resolutions.Where(r => r <= EsclClient.MaxDpi).ToList();
            if (res.Count == 0) res = EsclClient.StandardResolutions.ToList();
            int best = res.OrderBy(r => Math.Abs(r - settings.Dpi)).ThenByDescending(r => r).First();
            cboDpi.SetItems(res.Cast<object>(), res.IndexOf(best));
        }
        finally
        {
            updatingUi = false;
        }
        settings.LastDevice = d.DisplayName;
        settings.Save();
    }

    async Task ScanOrCancelAsync()
    {
        if (scanCts != null)
        {
            scanCts.Cancel();
            SetStatus("Cancelling after the current page…", StatusKind.Busy);
            return;
        }
        if (cboDevice.SelectedItem is not IScanDevice device)
        {
            SetStatus("Pick a scanner first. Search the network on the Printers page, or click refresh.", StatusKind.Error);
            return;
        }

        var options = new ScanOptions(
            Source: segSource.SelectedText == "Feeder" ? ScanSource.Feeder : ScanSource.Flatbed,
            Color: segColor.SelectedIndex == 0,
            Dpi: cboDpi.SelectedItem is int dpi ? dpi : 300,
            Paper: cboPaper.SelectedItem as PaperSize ?? PaperSize.All[0]);

        scanCts = new CancellationTokenSource();
        SetScanning(true);
        var progress = new Progress<string>(s => SetStatus(s, StatusKind.Busy));
        try
        {
            SetStatus($"Scanning at {options.Dpi} dpi…", StatusKind.Busy);
            var newPages = await device.ScanAsync(options, progress, scanCts.Token);
            if (newPages.Count == 0)
            {
                SetStatus("The scanner didn't return any pages.", StatusKind.Error);
                return;
            }

            await AddPagesAsync(newPages);

            if (settings.AutoSave)
            {
                SetStatus("Saving…", StatusKind.Busy);
                string folder = settings.SaveFolder, format = settings.Format, name = Saver.BaseName(DateTime.Now);
                try
                {
                    var saved = await Task.Run(() => Saver.SaveToFolder(newPages, folder, format, name));
                    SetStatus(saved.Count == 1
                            ? $"Saved {Path.GetFileName(saved[0])}  ({newPages.Count} page{(newPages.Count == 1 ? "" : "s")})"
                            : $"Saved {saved.Count} files to {folder}",
                        StatusKind.Success, saved[0]);
                }
                catch (Exception ex)
                {
                    SetStatus("Scanned, but auto-save failed: " + ex.Message, StatusKind.Error);
                }
            }
            else
            {
                SetStatus($"Scanned {newPages.Count} page(s). Auto-save is off, so use \"Save as…\" to keep them.");
            }
        }
        catch (OperationCanceledException)
        {
            SetStatus("Scan cancelled.");
        }
        catch (Exception ex)
        {
            SetStatus(ex.Message, StatusKind.Error);
        }
        finally
        {
            scanCts.Dispose();
            scanCts = null;
            SetScanning(false);
        }
    }

    void SetScanning(bool on)
    {
        btnScan.Text = on ? "Cancel" : "Scan";
        btnScan.Glyph = on ? Theme.Glyphs.Cancel : Theme.Glyphs.Scan;
        btnScan.Kind = on ? ButtonKind.Danger : ButtonKind.Primary;
        cboDevice.Enabled = segSource.Enabled = segColor.Enabled = cboDpi.Enabled = cboPaper.Enabled = btnRefresh.Enabled = !on;
        UpdatePageUi();
    }

    async Task AddPagesAsync(List<PageImage> newPages)
    {
        var thumbs = await Task.Run(() => newPages.Select(p => ImageUtil.CreatePreview(p, 240)).ToList());
        tray.SuspendLayout();
        for (int i = 0; i < newPages.Count; i++)
        {
            pages.Add(newPages[i]);
            var tile = Scaled(new ThumbTile(thumbs[i], pages.Count));
            tile.TileClicked += (s, _) => SelectPage(tiles.IndexOf((ThumbTile)s!));
            tile.DeleteClicked += (s, _) => RemovePage(tiles.IndexOf((ThumbTile)s!));
            tiles.Add(tile);
            tray.Controls.Add(tile);
        }
        tray.ResumeLayout();
        SelectPage(pages.Count - 1);
        tray.ScrollControlIntoView(tiles[^1]);
    }

    async void SelectPage(int index)
    {
        if (index < 0 || index >= pages.Count)
        {
            selectedPage = -1;
            var old = preview.Image;
            preview.Image = null;
            old?.Dispose();
            UpdatePageUi();
            return;
        }

        selectedPage = index;
        for (int i = 0; i < tiles.Count; i++) tiles[i].Selected = i == index;
        UpdatePageUi();

        int version = ++previewVersion;
        var page = pages[index];
        int maxSide = Math.Max(800, Math.Max(preview.Width, preview.Height) * 2);
        try
        {
            var bmp = await Task.Run(() => ImageUtil.CreatePreview(page, maxSide));
            if (version != previewVersion) { bmp.Dispose(); return; }
            var old = preview.Image;
            preview.Image = bmp;
            old?.Dispose();
        }
        catch (Exception ex)
        {
            SetStatus("Couldn't show the page: " + ex.Message, StatusKind.Error);
        }
    }

    void RemovePage(int index)
    {
        if (index < 0 || index >= pages.Count || scanCts != null) return;
        pages.RemoveAt(index);
        var tile = tiles[index];
        tiles.RemoveAt(index);
        tray.Controls.Remove(tile);
        tile.Dispose();
        for (int i = 0; i < tiles.Count; i++) tiles[i].PageNumber = i + 1;
        tray.Invalidate(true);
        SelectPage(Math.Min(index, pages.Count - 1));
    }

    void ClearPages()
    {
        if (pages.Count == 0 || scanCts != null) return;
        string note = settings.AutoSave ? "\n\nFiles that were already auto-saved are kept." : "";
        if (MessageBox.Show(this, $"Remove all {pages.Count} page(s) from the preview?{note}", "ScanIt",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        pages.Clear();
        tray.Controls.Clear();
        foreach (var t in tiles) t.Dispose();
        tiles.Clear();
        SelectPage(-1);
        SetStatus("Preview cleared.");
    }

    void UpdatePageUi()
    {
        bool busy = scanCts != null;
        lblPageInfo.Text = pages.Count == 0 ? "No pages yet"
            : selectedPage >= 0
                ? $"Page {selectedPage + 1} of {pages.Count}  ·  {pages[selectedPage].Width}×{pages[selectedPage].Height} px  ·  {pages[selectedPage].Dpi} dpi"
                : $"{pages.Count} page(s)";
        btnSaveAs.Enabled = pages.Count > 0 && !busy;
        btnClear.Enabled = pages.Count > 0 && !busy;
        tray.Visible = pages.Count > 0;
    }

    void SaveAllAs()
    {
        if (pages.Count == 0) return;
        using var dlg = new SaveFileDialog
        {
            Filter = "PDF document (*.pdf)|*.pdf|JPEG image (*.jpg)|*.jpg|PNG image (*.png)|*.png",
            FilterIndex = Math.Max(0, Array.IndexOf(Saver.Formats, settings.Format)) + 1,
            FileName = Saver.BaseName(DateTime.Now),
            InitialDirectory = Directory.Exists(settings.SaveFolder) ? settings.SaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Title = pages.Count > 1 ? $"Save all {pages.Count} pages" : "Save scan",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            string format = Saver.Formats[Math.Clamp(dlg.FilterIndex - 1, 0, Saver.Formats.Length - 1)];
            var saved = Saver.SaveAs(pages.ToList(), dlg.FileName, format, unique: false);
            SetStatus(saved.Count == 1 ? $"Saved {Path.GetFileName(saved[0])}" : $"Saved {saved.Count} files", StatusKind.Success, saved[0]);
        }
        catch (Exception ex)
        {
            SetStatus("Couldn't save: " + ex.Message, StatusKind.Error);
        }
    }

    // =====================================================================
    //  Printers page
    // =====================================================================

    void BuildPrintersPage()
    {
        var toolbar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top, Height = 44, BackColor = Theme.Window, WrapContents = false, Padding = new Padding(0),
        };
        txtIp.Box.PlaceholderText = "Add by IP, e.g. 192.168.1.50";
        toolbar.Controls.AddRange([btnDiscover.FitWidth(170), txtIp, btnAddIp.FitWidth()]);

        lblDiscover.Dock = DockStyle.Top;
        lblDiscover.Height = 34;
        lblDiscover.TextAlign = ContentAlignment.MiddleLeft;

        lblNoPrinters.Dock = DockStyle.Fill;
        lblNoPrinters.TextAlign = ContentAlignment.MiddleCenter;

        Theme.DarkScrollbars(printerList);
        printerList.Resize += (_, _) => FitPrinterCards();
        printerList.ControlAdded += (_, _) => FitPrinterCards();

        pagePrinters.Controls.Add(printerList);
        pagePrinters.Controls.Add(lblNoPrinters);
        pagePrinters.Controls.Add(Gap(6, Theme.Window));
        pagePrinters.Controls.Add(lblDiscover);
        pagePrinters.Controls.Add(discoverProgress);
        pagePrinters.Controls.Add(Gap(10, Theme.Window));
        pagePrinters.Controls.Add(toolbar);
        pagePrinters.Controls.Add(Header("Printers", "Printers and scanners on your network.", Theme.Window));
        UpdatePrinterEmptyState();

        btnDiscover.Click += async (_, _) => await DiscoverOrStopAsync();
        btnAddIp.Click += async (_, _) => await AddByIpAsync();
        txtIp.Box.KeyDown += async (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;
            await AddByIpAsync();
        };
    }

    void FitPrinterCards()
    {
        int w = printerList.ClientSize.Width - printerList.Padding.Horizontal - 2;
        foreach (Control c in printerList.Controls) c.Width = Math.Max(300, w);
    }

    void UpdatePrinterEmptyState()
    {
        bool empty = printers.Count == 0;
        lblNoPrinters.Visible = empty;
        printerList.Visible = !empty;
    }

    async Task DiscoverOrStopAsync()
    {
        if (discoverCts != null)
        {
            discoverCts.Cancel();
            return;
        }

        discoverCts = new CancellationTokenSource();
        btnDiscover.Text = "Stop";
        btnDiscover.Glyph = Theme.Glyphs.Stop;
        btnDiscover.Kind = ButtonKind.Danger;
        btnAddIp.Enabled = false;
        discoverProgress.Visible = true;
        discoverProgress.Value = 0;
        SetStatus("Searching the network…", StatusKind.Busy);

        bool running = true;
        var progress = new Progress<NetworkScanner.ScanProgress>(p =>
        {
            if (p.Found != null) AddPrinter(p.Found);
            if (!running) return;
            discoverProgress.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total;
            lblDiscover.Text = $"Checking {p.Done} of {p.Total} addresses…   {printers.Count} printer(s) found";
        });

        try
        {
            var found = await NetworkScanner.ScanAsync(progress, discoverCts.Token);
            foreach (var p in found) AddPrinter(p);
            int scanners = found.Count(p => p.Escl != null);
            lblDiscover.Text = found.Count == 0
                ? "No printers found. Check that the printer is on the same network, or add it by IP."
                : $"Found {found.Count} printer(s). {scanners} can scan over the network.";
            SetStatus(lblDiscover.Text, found.Count == 0 ? StatusKind.Info : StatusKind.Success);
        }
        catch (OperationCanceledException)
        {
            lblDiscover.Text = $"Search stopped. {printers.Count} printer(s) found so far.";
            SetStatus(lblDiscover.Text);
        }
        catch (Exception ex)
        {
            lblDiscover.Text = ex.Message;
            SetStatus(ex.Message, StatusKind.Error);
        }
        finally
        {
            running = false;
            discoverCts.Dispose();
            discoverCts = null;
            btnDiscover.Text = "Search network";
            btnDiscover.Glyph = Theme.Glyphs.Search;
            btnDiscover.Kind = ButtonKind.Primary;
            btnAddIp.Enabled = true;
            discoverProgress.Visible = false;
            RememberPrinters();
            await RefreshDevicesAsync();
        }
    }

    async Task AddByIpAsync()
    {
        if (!IPAddress.TryParse(txtIp.Value.Trim(), out var ip))
        {
            SetStatus("Enter a valid IP address, like 192.168.1.50.", StatusKind.Error);
            return;
        }
        btnAddIp.Enabled = false;
        SetStatus($"Checking {ip}…", StatusKind.Busy);
        try
        {
            var info = await NetworkScanner.ProbeAsync(ip, requirePrinterPort: false, CancellationToken.None);
            if (info == null)
            {
                SetStatus($"No printer or scanner answered at {ip}.", StatusKind.Error);
                return;
            }
            RemovePrinter(ip);
            AddPrinter(info);
            txtIp.Value = "";
            RememberPrinters();
            await RefreshDevicesAsync();
            SetStatus(info.Escl != null
                ? $"Added {info.DisplayName}. It can scan over the network."
                : $"Added {info.DisplayName}. It doesn't support network scanning (eSCL/AirScan).",
                info.Escl != null ? StatusKind.Success : StatusKind.Info);
        }
        finally
        {
            btnAddIp.Enabled = discoverCts == null;
        }
    }

    void AddPrinter(PrinterInfo p)
    {
        if (printers.Any(x => x.Ip.Equals(p.Ip))) return;
        printers.Add(p);
        printers.Sort((a, b) => Key(a).CompareTo(Key(b)));

        var card = Scaled(new PrinterCard(p));
        card.ScanClicked += (_, _) => UsePrinter(p);
        printerList.Controls.Add(card);
        printerList.Controls.SetChildIndex(card, printers.IndexOf(p));
        UpdatePrinterEmptyState();
        FitPrinterCards();

        static uint Key(PrinterInfo x) =>
            x.Ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? NetworkScanner.ToUInt(x.Ip) : uint.MaxValue;
    }

    void RemovePrinter(IPAddress ip)
    {
        printers.RemoveAll(p => p.Ip.Equals(ip));
        foreach (var card in printerList.Controls.OfType<PrinterCard>().Where(c => c.Printer.Ip.Equals(ip)).ToList())
        {
            printerList.Controls.Remove(card);
            card.Dispose();
        }
        UpdatePrinterEmptyState();
    }

    void UsePrinter(PrinterInfo p)
    {
        int idx = -1;
        for (int i = 0; i < cboDevice.Items.Count; i++)
            if (cboDevice.Items[i] is EsclDevice d && d.Printer.Ip.Equals(p.Ip)) { idx = i; break; }
        if (idx >= 0) cboDevice.SelectedIndex = idx;
        ShowPage(pageScan);
    }

    void RememberPrinters()
    {
        var ips = printers.Where(p => p.Escl != null).Select(p => p.Ip.ToString());
        settings.KnownPrinters = settings.KnownPrinters.Concat(ips).Distinct().TakeLast(20).ToList();
        settings.Save();
    }

    async Task ReconnectSavedPrintersAsync()
    {
        var ips = settings.KnownPrinters
            .Select(s => IPAddress.TryParse(s, out var ip) ? ip : null)
            .OfType<IPAddress>()
            .ToList();
        if (ips.Count == 0)
        {
            SetStatus("Ready. Search the network on the Printers page to find scanners.");
            return;
        }

        SetStatus($"Reconnecting to {ips.Count} saved scanner(s)…", StatusKind.Busy);
        var results = await Task.WhenAll(ips.Select(ip => NetworkScanner.ProbeAsync(ip, requirePrinterPort: false, CancellationToken.None)));
        var online = results.OfType<PrinterInfo>().ToList();
        foreach (var p in online) AddPrinter(p);
        SetStatus(online.Count == 0
            ? "Ready. Saved scanners are offline. Search the network to find them again."
            : $"Ready. {online.Count} saved scanner(s) online.",
            online.Count == 0 ? StatusKind.Info : StatusKind.Success);
    }

    // =====================================================================
    //  Settings page
    // =====================================================================

    void BuildSettingsPage()
    {
        var card = new Card { Dock = DockStyle.Top, Height = 330, Padding = new Padding(24, 18, 24, 18) };

        var title = Theme.MakeLabel("Auto-save", Theme.CardTitle, Theme.Text, Theme.Surface);
        title.Location = new Point(24, 20);
        var desc = Theme.MakeLabel("Save every scan automatically, as soon as it finishes.", Theme.Body, Theme.SubText, Theme.Surface);
        desc.Location = new Point(24, 46);

        var folderCaption = Caption("Save to");
        folderCaption.Location = new Point(24, 92);
        var folderRow = new TableLayoutPanel { ColumnCount = 3, RowCount = 1, BackColor = Theme.Surface, Height = 36, Margin = new Padding(0) };
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        folderRow.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        folderRow.Controls.Add(txtFolder, 0, 0);
        folderRow.Controls.Add(btnBrowse.FitWidth(), 1, 0);
        folderRow.Controls.Add(btnOpenFolder2.FitWidth(), 2, 0);
        folderRow.SetBounds(24, 116, 600, 36);
        txtFolder.Box.ReadOnly = true;
        txtFolder.Box.BackColor = Theme.Input;

        var formatCaption = Caption("File format");
        formatCaption.Location = new Point(24, 170);
        segFormat.SetOptions(["PDF", "JPG", "PNG"], 0);
        segFormat.Location = new Point(24, 194);
        lblFormatHint.Location = new Point(24, 238);
        lblNamePreview.Location = new Point(24, 262);

        card.Controls.AddRange([title, desc, tglAutoSave2, folderCaption, folderRow, formatCaption, segFormat, lblFormatHint, lblNamePreview]);
        card.Resize += (_, _) =>
        {
            tglAutoSave2.Location = new Point(card.Width - 24 - tglAutoSave2.Width, 30);
            folderRow.Width = Math.Max(300, card.Width - 48);
        };

        var about = new Card { Dock = DockStyle.Top, Height = 120, Padding = new Padding(24, 18, 24, 18) };
        var aboutTitle = Theme.MakeLabel("About ScanIt", Theme.CardTitle, Theme.Text, Theme.Surface);
        aboutTitle.Location = new Point(24, 20);
        var aboutText = Theme.MakeLabel(
            "Finds printers through RAW 9100, IPP 631, LPD 515, SNMP and reverse DNS.\n" +
            "Scans over the network with eSCL / AirScan (no driver) or through Windows WIA drivers, up to 1200 dpi.\n" +
            "Settings are stored in %AppData%\\ScanIt.",
            Theme.Body, Theme.SubText, Theme.Surface);
        aboutText.Location = new Point(24, 48);
        about.Controls.AddRange([aboutTitle, aboutText]);

        pageSettings.Controls.Add(about);
        pageSettings.Controls.Add(Gap(16, Theme.Window));
        pageSettings.Controls.Add(card);
        pageSettings.Controls.Add(Header("Settings", "Choose where and how your scans are saved.", Theme.Window));

        tglAutoSave2.CheckedChanged += (_, _) => SetAutoSave(tglAutoSave2.Checked);
        segFormat.SelectedIndexChanged += (_, _) =>
        {
            if (updatingUi) return;
            settings.Format = Saver.Formats[segFormat.SelectedIndex];
            settings.Save();
            UpdateAutoSaveLabels();
        };
        btnBrowse.Click += (_, _) => BrowseFolder();
        btnOpenFolder2.Click += (_, _) => OpenSaveFolder();
    }

    void BrowseFolder()
    {
        using var dlg = new FolderBrowserDialog
        {
            Description = "Choose where ScanIt saves your scans",
            UseDescriptionForTitle = true,
            SelectedPath = Directory.Exists(settings.SaveFolder) ? settings.SaveFolder : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            ShowNewFolderButton = true,
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        settings.SaveFolder = dlg.SelectedPath;
        settings.Save();
        txtFolder.Value = settings.SaveFolder;
        UpdateAutoSaveLabels();
        SetStatus("Scans will be saved to " + settings.SaveFolder, StatusKind.Success);
    }
}
