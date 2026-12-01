using System.Diagnostics;
using System.Drawing.Imaging;
using System.Net;
using ScanIt.Core;
using ScanIt.Scanning;

namespace ScanIt;

public sealed class MainForm : Form
{
    static readonly int[] PrinterColumnWidths = [130, 180, 260, 130, 120];

    // ---- Find printers tab ----
    readonly Button btnDiscover = new() { Text = "Search network", AutoSize = true };
    readonly Button btnStopDiscover = new() { Text = "Stop", AutoSize = true, Enabled = false };
    readonly TextBox txtIp = new() { PlaceholderText = "e.g. 192.168.1.50", Width = 150 };
    readonly Button btnAddIp = new() { Text = "Add by IP", AutoSize = true };
    readonly Button btnUsePrinter = new() { Text = "Scan from selected  →", AutoSize = true, Enabled = false };
    readonly ProgressBar discoverProgress = new() { Width = 220, Height = 22 };
    readonly Label lblDiscover = new() { AutoSize = true, Text = "Click \"Search network\" to find printers on your Wi-Fi/LAN." };
    readonly ListView lvPrinters = new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, MultiSelect = false, HideSelection = false, GridLines = true,
    };

    // ---- Scan tab ----
    readonly ComboBox cboDevice = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly Button btnRefresh = new() { Text = "Refresh scanners", AutoSize = true };
    readonly ComboBox cboSource = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly ComboBox cboColor = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly ComboBox cboDpi = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly ComboBox cboPaper = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    readonly Button btnScan = new() { Text = "Scan", Width = 145, Height = 36 };
    readonly Button btnCancelScan = new() { Text = "Cancel", Width = 145, Height = 36, Enabled = false };
    readonly ListBox lstPages = new() { Width = 300, Height = 150, IntegralHeight = false };
    readonly Button btnRemovePage = new() { Text = "Remove page", Width = 145 };
    readonly Button btnClearPages = new() { Text = "Clear all", Width = 145 };
    readonly Button btnSave = new() { Text = "Save…", Width = 300, Height = 36 };
    readonly Label lblScan = new() { AutoSize = true, MaximumSize = new Size(300, 0), Text = "Ready." };
    readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(64, 64, 64) };

    readonly TabControl tabs = new() { Dock = DockStyle.Fill };
    readonly TabPage tabFind = new("1. Find printers");
    readonly TabPage tabScan = new("2. Scan");

    readonly List<PrinterInfo> printers = new();
    readonly List<PageImage> pages = new();
    CancellationTokenSource? discoverCts, scanCts;
    bool discovering;

    public MainForm()
    {
        Text = "ScanIt — printer finder & scanner";
        Width = 1000;
        Height = 680;
        MinimumSize = new Size(820, 560);
        StartPosition = FormStartPosition.CenterScreen;
        Font = new Font("Segoe UI", 9.5f);

        BuildFindTab();
        BuildScanTab();
        tabs.TabPages.Add(tabFind);
        tabs.TabPages.Add(tabScan);
        Controls.Add(tabs);

        foreach (var paper in PaperSize.All) cboPaper.Items.Add(paper);
        cboPaper.SelectedIndex = 0;
        cboColor.Items.AddRange(["Color", "Grayscale"]);
        cboColor.SelectedIndex = 0;

        Shown += async (_, _) => await RefreshDevicesAsync();
        FormClosing += (_, _) => { discoverCts?.Cancel(); scanCts?.Cancel(); };
        UpdatePageButtons();
    }

    // =====================================================================
    //  Layout
    // =====================================================================

    void BuildFindTab()
    {
        var top = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(8), WrapContents = true };
        top.Controls.AddRange([btnDiscover, btnStopDiscover, discoverProgress, Spacer(), txtIp, btnAddIp, Spacer(), btnUsePrinter]);

        var status = new Panel { Dock = DockStyle.Bottom, Height = 30, Padding = new Padding(10, 6, 10, 0) };
        status.Controls.Add(lblDiscover);

        string[] headers = ["IP address", "Name", "Model", "Printer ports", "Network scan"];
        for (int i = 0; i < headers.Length; i++) lvPrinters.Columns.Add(headers[i], PrinterColumnWidths[i]);

        tabFind.Controls.Add(lvPrinters);
        tabFind.Controls.Add(status);
        tabFind.Controls.Add(top);

        btnDiscover.Click += async (_, _) => await DiscoverAsync();
        btnStopDiscover.Click += (_, _) => discoverCts?.Cancel();
        btnAddIp.Click += async (_, _) => await AddByIpAsync();
        txtIp.KeyDown += async (_, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; await AddByIpAsync(); } };
        lvPrinters.SelectedIndexChanged += (_, _) => btnUsePrinter.Enabled = lvPrinters.SelectedItems.Count == 1;
        lvPrinters.DoubleClick += (_, _) => UseSelectedPrinter();
        btnUsePrinter.Click += (_, _) => UseSelectedPrinter();
    }

    void BuildScanTab()
    {
        var left = new FlowLayoutPanel
        {
            Dock = DockStyle.Left, Width = 330, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(10),
        };

        left.Controls.Add(Caption("Scanner"));
        left.Controls.Add(cboDevice);
        left.Controls.Add(btnRefresh);
        left.Controls.Add(Caption("Source"));
        left.Controls.Add(cboSource);
        left.Controls.Add(Caption("Color"));
        left.Controls.Add(cboColor);
        left.Controls.Add(Caption("Resolution (DPI)"));
        left.Controls.Add(cboDpi);
        left.Controls.Add(Caption("Paper size"));
        left.Controls.Add(cboPaper);
        left.Controls.Add(Row(btnScan, btnCancelScan));
        left.Controls.Add(Caption("Scanned pages"));
        left.Controls.Add(lstPages);
        left.Controls.Add(Row(btnRemovePage, btnClearPages));
        left.Controls.Add(btnSave);
        left.Controls.Add(lblScan);

        tabScan.Controls.Add(preview);
        tabScan.Controls.Add(left);

        btnRefresh.Click += async (_, _) => await RefreshDevicesAsync();
        cboDevice.SelectedIndexChanged += (_, _) => OnDeviceChanged();
        btnScan.Click += async (_, _) => await ScanAsync();
        btnCancelScan.Click += (_, _) => { scanCts?.Cancel(); lblScan.Text = "Cancelling after the current page…"; };
        lstPages.SelectedIndexChanged += (_, _) => ShowPreview();
        btnRemovePage.Click += (_, _) => RemoveSelectedPage();
        btnClearPages.Click += (_, _) => ClearPages();
        btnSave.Click += (_, _) => SavePages();
    }

    static Label Caption(string text) => new() { Text = text, AutoSize = true, Margin = new Padding(0, 10, 0, 2), Font = new Font("Segoe UI", 9f, FontStyle.Bold) };
    static Control Spacer() => new Panel { Width = 16, Height = 1 };

    static FlowLayoutPanel Row(params Control[] controls)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 8, 0, 0) };
        row.Controls.AddRange(controls);
        return row;
    }

    // =====================================================================
    //  Find printers
    // =====================================================================

    async Task DiscoverAsync()
    {
        discoverCts = new CancellationTokenSource();
        discovering = true;
        SetDiscovering(true);
        lvPrinters.Items.Clear();
        printers.Clear();

        var progress = new Progress<NetworkScanner.ScanProgress>(p =>
        {
            if (p.Found != null) AddPrinter(p.Found);
            if (!discovering) return;
            discoverProgress.Maximum = Math.Max(1, p.Total);
            discoverProgress.Value = Math.Min(p.Done, discoverProgress.Maximum);
            lblDiscover.Text = $"Checking {p.Done} of {p.Total} addresses…  found {printers.Count} printer(s)";
        });

        try
        {
            var found = await NetworkScanner.ScanAsync(progress, discoverCts.Token);
            foreach (var p in found) AddPrinter(p);
            lblDiscover.Text = found.Count == 0
                ? "No printers found. Make sure the printer is on and on the same network, or add it by IP."
                : $"Done. Found {found.Count} printer(s); {found.Count(p => p.Escl != null)} support network scanning.";
        }
        catch (OperationCanceledException)
        {
            lblDiscover.Text = $"Stopped. Found {printers.Count} printer(s) so far.";
        }
        catch (Exception ex)
        {
            lblDiscover.Text = "Search failed.";
            MessageBox.Show(this, ex.Message, "ScanIt", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            discovering = false;
            SetDiscovering(false);
            discoverProgress.Value = 0;
            await RefreshDevicesAsync();
        }
    }

    void SetDiscovering(bool on)
    {
        btnDiscover.Enabled = !on;
        btnAddIp.Enabled = !on;
        btnStopDiscover.Enabled = on;
        UseWaitCursor = on;
    }

    async Task AddByIpAsync()
    {
        if (!IPAddress.TryParse(txtIp.Text.Trim(), out var ip))
        {
            MessageBox.Show(this, "Enter a valid IP address, like 192.168.1.50.", "ScanIt", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        btnAddIp.Enabled = false;
        lblDiscover.Text = $"Checking {ip}…";
        try
        {
            var info = await NetworkScanner.ProbeAsync(ip, requirePrinterPort: false, CancellationToken.None);
            if (info == null)
            {
                lblDiscover.Text = $"No printer or scanner answered at {ip}.";
                return;
            }
            printers.RemoveAll(p => p.Ip.Equals(ip));
            foreach (ListViewItem it in lvPrinters.Items)
                if (((PrinterInfo)it.Tag!).Ip.Equals(ip)) { it.Remove(); break; }
            AddPrinter(info);
            lblDiscover.Text = info.Escl != null
                ? $"Added {info.DisplayName}. It supports network scanning."
                : $"Added {info.DisplayName}. It doesn't expose network scanning (eSCL/AirScan).";
            await RefreshDevicesAsync();
        }
        finally
        {
            btnAddIp.Enabled = !discovering;
        }
    }

    void AddPrinter(PrinterInfo p)
    {
        if (printers.Any(x => x.Ip.Equals(p.Ip))) return;
        printers.Add(p);
        var item = new ListViewItem(p.Ip.ToString()) { Tag = p };
        item.SubItems.Add(p.HostName ?? "");
        item.SubItems.Add(p.Model ?? "(unknown)");
        item.SubItems.Add(p.OpenPorts.Count == 0 ? "—" : string.Join(", ", p.OpenPorts.Select(PortName)));
        item.SubItems.Add(p.Escl != null ? "Yes (eSCL)" : "No");
        if (p.Escl != null) item.ForeColor = Color.DarkGreen;

        // keep the list sorted by IP
        int index = 0;
        uint key = p.Ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? NetworkScanner.ToUInt(p.Ip) : uint.MaxValue;
        while (index < lvPrinters.Items.Count)
        {
            var other = (PrinterInfo)lvPrinters.Items[index].Tag!;
            uint otherKey = other.Ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? NetworkScanner.ToUInt(other.Ip) : uint.MaxValue;
            if (otherKey > key) break;
            index++;
        }
        lvPrinters.Items.Insert(index, item);
    }

    static string PortName(int port) => port switch
    {
        9100 => "RAW 9100",
        631 => "IPP 631",
        515 => "LPD 515",
        _ => port.ToString(),
    };

    void UseSelectedPrinter()
    {
        if (lvPrinters.SelectedItems.Count != 1) return;
        var p = (PrinterInfo)lvPrinters.SelectedItems[0].Tag!;
        if (p.Escl == null)
        {
            MessageBox.Show(this,
                $"{p.DisplayName} doesn't offer driverless network scanning (eSCL/AirScan).\n\n" +
                "If its driver is installed in Windows, it will show in the Scanner list as [USB/Driver].",
                "ScanIt", MessageBoxButtons.OK, MessageBoxIcon.Information);
            tabs.SelectedTab = tabScan;
            return;
        }
        foreach (var item in cboDevice.Items)
        {
            if (item is EsclDevice d && d.Printer.Ip.Equals(p.Ip)) { cboDevice.SelectedItem = item; break; }
        }
        tabs.SelectedTab = tabScan;
    }

    // =====================================================================
    //  Scan
    // =====================================================================

    async Task RefreshDevicesAsync()
    {
        var previous = (cboDevice.SelectedItem as IScanDevice)?.DisplayName;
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
                lblScan.Text = "Couldn't list Windows scanners: " + ex.Message;
            }

            cboDevice.BeginUpdate();
            cboDevice.Items.Clear();
            foreach (var d in devices) cboDevice.Items.Add(d);
            cboDevice.EndUpdate();

            if (devices.Count == 0)
            {
                cboSource.Items.Clear();
                cboDpi.Items.Clear();
                lblScan.Text = "No scanners yet. Search the network on tab 1, or plug in a scanner and click Refresh.";
            }
            else
            {
                int idx = devices.FindIndex(d => d.DisplayName == previous);
                cboDevice.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            btnRefresh.Enabled = true;
        }
    }

    void OnDeviceChanged()
    {
        if (cboDevice.SelectedItem is not IScanDevice d) return;

        cboSource.Items.Clear();
        if (d.HasFlatbed) cboSource.Items.Add("Flatbed (glass)");
        if (d.HasFeeder) cboSource.Items.Add("Document feeder (ADF)");
        cboSource.SelectedIndex = 0;

        int previousDpi = cboDpi.SelectedItem is int x ? x : 300;
        cboDpi.Items.Clear();
        foreach (var r in d.Resolutions) cboDpi.Items.Add(r);
        var best = d.Resolutions.OrderBy(r => Math.Abs(r - previousDpi)).First();
        cboDpi.SelectedItem = best;
        lblScan.Text = "Ready.";
    }

    async Task ScanAsync()
    {
        if (cboDevice.SelectedItem is not IScanDevice device)
        {
            MessageBox.Show(this, "Pick a scanner first. Search the network on tab 1, or click Refresh scanners.",
                "ScanIt", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var options = new ScanOptions(
            Source: (cboSource.SelectedItem as string)?.StartsWith("Document") == true ? ScanSource.Feeder : ScanSource.Flatbed,
            Color: cboColor.SelectedIndex == 0,
            Dpi: cboDpi.SelectedItem is int dpi ? dpi : 300,
            Paper: (PaperSize)cboPaper.SelectedItem!);

        scanCts = new CancellationTokenSource();
        SetScanning(true);
        var progress = new Progress<string>(s => lblScan.Text = s);
        try
        {
            var newPages = await device.ScanAsync(options, progress, scanCts.Token);
            foreach (var p in newPages)
            {
                pages.Add(p);
                lstPages.Items.Add($"Page {pages.Count}  —  {p.Width}×{p.Height} px, {p.Dpi} dpi");
            }
            lstPages.SelectedIndex = lstPages.Items.Count - 1;
            lblScan.Text = $"Scanned {newPages.Count} page(s). {pages.Count} page(s) ready to save.";
        }
        catch (OperationCanceledException)
        {
            lblScan.Text = "Scan cancelled.";
        }
        catch (Exception ex)
        {
            lblScan.Text = "Scan failed.";
            MessageBox.Show(this, ex.Message, "Scan failed", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            SetScanning(false);
        }
    }

    void SetScanning(bool on)
    {
        btnScan.Enabled = !on;
        btnCancelScan.Enabled = on;
        cboDevice.Enabled = cboSource.Enabled = cboColor.Enabled = cboDpi.Enabled = cboPaper.Enabled = btnRefresh.Enabled = !on;
        UseWaitCursor = on;
        UpdatePageButtons();
        if (on) btnSave.Enabled = btnRemovePage.Enabled = btnClearPages.Enabled = false;
    }

    void ShowPreview()
    {
        var old = preview.Image;
        preview.Image = lstPages.SelectedIndex >= 0 ? ImageUtil.CreatePreview(pages[lstPages.SelectedIndex], 1600) : null;
        old?.Dispose();
        UpdatePageButtons();
    }

    void RemoveSelectedPage()
    {
        int i = lstPages.SelectedIndex;
        if (i < 0) return;
        pages.RemoveAt(i);
        RebuildPageList(Math.Min(i, pages.Count - 1));
    }

    void ClearPages()
    {
        if (pages.Count == 0) return;
        if (MessageBox.Show(this, $"Remove all {pages.Count} scanned page(s)?", "ScanIt",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        pages.Clear();
        RebuildPageList(-1);
    }

    void RebuildPageList(int select)
    {
        lstPages.Items.Clear();
        for (int i = 0; i < pages.Count; i++)
            lstPages.Items.Add($"Page {i + 1}  —  {pages[i].Width}×{pages[i].Height} px, {pages[i].Dpi} dpi");
        lstPages.SelectedIndex = select;
        if (select < 0) ShowPreview();
    }

    void UpdatePageButtons()
    {
        btnSave.Enabled = pages.Count > 0;
        btnClearPages.Enabled = pages.Count > 0;
        btnRemovePage.Enabled = lstPages.SelectedIndex >= 0;
    }

    void SavePages()
    {
        if (pages.Count == 0) return;
        using var dlg = new SaveFileDialog
        {
            Filter = "PDF document (*.pdf)|*.pdf|JPEG image (*.jpg)|*.jpg|PNG image (*.png)|*.png",
            FileName = $"Scan_{DateTime.Now:yyyy-MM-dd_HHmmss}",
            InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            Title = pages.Count > 1 ? $"Save {pages.Count} pages" : "Save scan",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            string path = dlg.FileName;
            var saved = new List<string>();
            switch (dlg.FilterIndex)
            {
                case 1:
                    PdfWriter.Write(path, pages);
                    saved.Add(path);
                    break;
                default:
                    bool png = dlg.FilterIndex == 3;
                    for (int i = 0; i < pages.Count; i++)
                    {
                        string target = pages.Count == 1 ? path
                            : Path.Combine(Path.GetDirectoryName(path)!, $"{Path.GetFileNameWithoutExtension(path)}_{i + 1}{Path.GetExtension(path)}");
                        if (png)
                        {
                            using var bmp = ImageUtil.Load(pages[i]);
                            bmp.Save(target, ImageFormat.Png);
                        }
                        else
                        {
                            File.WriteAllBytes(target, pages[i].Jpeg);
                        }
                        saved.Add(target);
                    }
                    break;
            }

            lblScan.Text = saved.Count == 1 ? $"Saved {Path.GetFileName(saved[0])}" : $"Saved {saved.Count} files.";
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{saved[0]}\"") { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "Couldn't save", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
