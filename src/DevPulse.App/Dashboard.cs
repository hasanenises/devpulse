using System.Drawing.Drawing2D;
using System.Text;
using DevPulse.Core;

namespace DevPulse.App;

internal sealed class Dashboard : Form
{
    private static readonly Color Bg = Color.FromArgb(13, 18, 30);
    private static readonly Color Surface = Color.FromArgb(23, 31, 48);
    private static readonly Color TextColor = Color.FromArgb(234, 240, 249);
    private static readonly Color Muted = Color.FromArgb(159, 176, 203);
    private static readonly Color Cyan = Color.FromArgb(72, 217, 204);
    private static readonly Color Violet = Color.FromArgb(173, 150, 255);
    private static readonly Color Amber = Color.FromArgb(250, 194, 99);
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
    private readonly WindowsSampler sampler = new();
    private readonly List<Snapshot> history = new();
    private readonly MetricCard cpuCard = new("İŞLEMCİ", Cyan);
    private readonly MetricCard ramCard = new("BELLEK", Violet);
    private readonly MetricCard diskCard = new("FİZİKSEL DİSK", Amber);
    private readonly DataGridView grid = new BufferedGrid();
    private readonly TextBox filter = new();
    private readonly ComboBox sort = new();
    private readonly Label title = LabelOf("DEV PULSE", 23, FontStyle.Bold, TextColor);
    private readonly Label status = LabelOf("Ölçüm bekleniyor", 9, FontStyle.Regular, Muted);
    private readonly Label findingTitle = LabelOf("Ölçüm bekleniyor", 14, FontStyle.Bold, Cyan);
    private readonly Label findingBody = LabelOf("İlk örnekler toplanıyor…", 10, FontStyle.Regular, Muted);
    private readonly Label diskDetail = LabelOf("", 10, FontStyle.Regular, Muted);
    private readonly Button pause = ButtonOf("Duraklat", Surface, TextColor);
    private bool busy, closed, paused;

    public Dashboard()
    {
        Text = "DevPulse • Windows Performans Analizi"; BackColor = Bg; ForeColor = TextColor;
        Font = new Font("Segoe UI", 10); StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1120, 690); MinimumSize = new Size(820, 560);
        AutoScaleMode = AutoScaleMode.Dpi;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18, 12, 18, 12), RowCount = 6, ColumnCount = 1, BackColor = Bg };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 128));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 30));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        Controls.Add(layout);

        var header = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Margin = new Padding(0), BackColor = Bg };
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 270));
        var branding = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0) };
        title.AutoSize = true; title.Margin = new Padding(0);
        branding.Controls.Add(title);
        var subtitle = LabelOf("CANLI SİSTEM MONİTÖRÜ   •   v1.0", 9, FontStyle.Bold, Muted);
        subtitle.AutoSize = true; subtitle.Margin = new Padding(2, 0, 0, 0); branding.Controls.Add(subtitle);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Padding = new Padding(0, 5, 0, 0) };
        var export = ButtonOf("CSV dışa aktar", Color.FromArgb(34, 86, 92), TextColor); export.Width = 128;
        export.Click += Export; pause.Width = 108; pause.Click += (_, _) => TogglePause();
        actions.Controls.Add(export); actions.Controls.Add(pause);
        header.Controls.Add(branding, 0, 0); header.Controls.Add(actions, 1, 0);
        layout.Controls.Add(header, 0, 0);

        var cards = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, Margin = new Padding(0) };
        for (int i = 0; i < 3; i++) cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
        cards.Controls.Add(cpuCard, 0, 0); cards.Controls.Add(ramCard, 1, 0); cards.Controls.Add(diskCard, 2, 0);
        layout.Controls.Add(cards, 0, 1);
        diskDetail.Dock = DockStyle.Fill; diskDetail.TextAlign = ContentAlignment.MiddleLeft; diskDetail.Margin = new Padding(4, 0, 0, 0);
        layout.Controls.Add(diskDetail, 0, 2);

        var controls = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0, 3, 0, 0) };
        var procLabel = LabelOf("ÇALIŞAN İŞLEMLER", 11, FontStyle.Bold, TextColor); procLabel.AutoSize = true; procLabel.Margin = new Padding(1, 7, 12, 0);
        controls.Controls.Add(procLabel);
        filter.Width = 220; filter.PlaceholderText = "İşlem adı veya PID"; filter.BackColor = Surface; filter.ForeColor = TextColor; filter.BorderStyle = BorderStyle.FixedSingle; filter.Margin = new Padding(0, 5, 12, 0);
        filter.TextChanged += (_, _) => RenderGrid(); controls.Controls.Add(filter);
        sort.DropDownStyle = ComboBoxStyle.DropDownList; sort.BackColor = Surface; sort.ForeColor = TextColor; sort.FlatStyle = FlatStyle.Flat; sort.Width = 160;
        sort.Items.AddRange(new object[] { "CPU (azalan)", "RAM (azalan)", "I/O (azalan)", "Ad (A–Z)" }); sort.SelectedIndex = 2; sort.SelectedIndexChanged += (_, _) => RenderGrid(); sort.Margin = new Padding(0, 4, 0, 0);
        controls.Controls.Add(sort); layout.Controls.Add(controls, 0, 3);
        ConfigureGrid(); layout.Controls.Add(grid, 0, 4);

        var info = new TableLayoutPanel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(12, 8, 12, 6), Margin = new Padding(0, 10, 0, 0), RowCount = 3, ColumnCount = 1 };
        info.RowStyles.Add(new RowStyle(SizeType.Absolute, 25)); info.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); info.RowStyles.Add(new RowStyle(SizeType.Absolute, 20));
        findingTitle.Dock = DockStyle.Fill; findingBody.Dock = DockStyle.Fill; status.Dock = DockStyle.Fill;
        info.Controls.Add(findingTitle, 0, 0); info.Controls.Add(findingBody, 0, 1); info.Controls.Add(status, 0, 2); layout.Controls.Add(info, 0, 5);

        timer.Tick += async (_, _) => await SampleAsync();
        Shown += async (_, _) => { timer.Start(); await SampleAsync(); };
        FormClosed += (_, _) => { closed = true; timer.Stop(); timer.Dispose(); if (!busy) sampler.Dispose(); };
    }

    private static Label LabelOf(string text, float size, FontStyle style, Color color) => new() { Text = text, Font = new Font("Segoe UI", size, style), ForeColor = color, BackColor = Color.Transparent };
    private static Button ButtonOf(string label, Color background, Color foreground) => new() { Text = label, BackColor = background, ForeColor = foreground, FlatStyle = FlatStyle.Flat, Height = 34, Margin = new Padding(5, 6, 0, 0), Cursor = Cursors.Hand, FlatAppearance = { BorderSize = 0 } };
    private static string Pct(double? n) => n is double x ? $"{x:0}%" : "—";
    private static string Number(double? n, string unit = "") => n is double x ? $"{x:0.0}{unit}" : "—";
    private void ConfigureGrid()
    {
        grid.Dock = DockStyle.Fill; grid.Margin = new Padding(0); grid.BackgroundColor = Surface; grid.BorderStyle = BorderStyle.None;
        grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.ReadOnly = true;
        grid.RowHeadersVisible = false; grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false;
        grid.EnableHeadersVisualStyles = false; grid.ColumnHeadersHeight = 32; grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(32,42,62), ForeColor = Muted, Font = new Font("Segoe UI", 9, FontStyle.Bold), SelectionBackColor = Surface };
        grid.DefaultCellStyle = new DataGridViewCellStyle { BackColor = Surface, ForeColor = TextColor, SelectionBackColor = Color.FromArgb(43,64,87), SelectionForeColor = TextColor, Font = new Font("Segoe UI", 10) };
        grid.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(27, 36, 54);
        grid.GridColor = Color.FromArgb(39, 50, 70); grid.RowTemplate.Height = 27; grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        foreach (var (name,weight) in new[] {("İşlem", 32f),("PID", 12f),("CPU %", 14f),("RAM MiB", 17f),("I/O MiB/sn", 25f)})
            grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = name, FillWeight = weight, SortMode = DataGridViewColumnSortMode.NotSortable });
        grid.AccessibleName = "Çalışan işlemler, CPU bellek ve toplam işlem G/Ç";
    }
    private async Task SampleAsync()
    {
        if (busy || paused || closed) return;
        busy = true;
        try
        {
            var s = await Task.Run(sampler.Collect);
            if (closed || IsDisposed) return;
            history.Add(s);
            if (history.Count > 300) history.RemoveAt(0);
            if (paused) return;
            var previous = history.TakeLast(45).ToArray();
            cpuCard.Update(Pct(s.CpuPercent), "Toplam işlemci yükü", previous.Select(x => x.CpuPercent));
            ramCard.Update(Pct(s.MemoryPercent), $"{Number(s.FreeMemoryMiB / 1024, " GB")} kullanılabilir", previous.Select(x => x.MemoryPercent));
            diskCard.Update(Pct(s.DiskBusyPercent), $"Kuyruk: {Number(s.DiskQueue)}", previous.Select(x => x.DiskBusyPercent));
            diskDetail.Text = $"Disk R: {Number(s.DiskReadMiBs, " MiB/sn")}     W: {Number(s.DiskWriteMiBs, " MiB/sn")}     Okuma gecikmesi: {Number(s.ReadLatencyMs," ms")}     Yazma: {Number(s.WriteLatencyMs," ms")}";
            var f = Diagnostics.Analyze(history);
            findingTitle.Text = f.Title; findingTitle.ForeColor = f.Elevated ? Amber : Cyan;
            findingBody.Text = f.Detail;
            status.Text = $"Son örnek: {s.Time:HH:mm:ss}  •  {s.Processes.Count} işlem  •  I/O: disk, ağ veya cihaz trafiği olabilir.  •  Yönetici gerektirmez.";
            RenderGrid();
        }
        catch (Exception ex)
        {
            if (!closed && !IsDisposed) status.Text = $"Ölçüm alınamadı ({ex.GetType().Name}). Sonraki örnek tekrar denenecek.";
        }
        finally
        {
            busy = false;
            if (closed) sampler.Dispose();
        }
    }
    private void RenderGrid()
    {
        if (history.Count == 0 || grid.IsDisposed) return;
        string query = filter.Text.Trim();
        IEnumerable<ProcessSample> processes = history[^1].Processes.Where(p => string.IsNullOrEmpty(query) || p.Name.Contains(query, StringComparison.OrdinalIgnoreCase) || p.Id.ToString().Contains(query));
        processes = sort.SelectedIndex switch
        {
            0 => processes.OrderByDescending(p => p.CpuPercent).ThenBy(p => p.Name),
            1 => processes.OrderByDescending(p => p.MemoryMiB).ThenBy(p => p.Name),
            3 => processes.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            _ => processes.OrderByDescending(p => p.IoMiBs).ThenBy(p => p.Name)
        };
        string? selectedPid = grid.CurrentRow?.Cells[1].Value?.ToString();
        int scroll = grid.FirstDisplayedScrollingRowIndex;
        grid.SuspendLayout();
        try
        {
            grid.Rows.Clear();
            foreach (var p in processes.Take(500))
            {
                int i = grid.Rows.Add(p.Name, p.Id.ToString(), Number(p.CpuPercent), Number(p.MemoryMiB), Number(p.IoMiBs));
                if (p.Id.ToString() == selectedPid) grid.Rows[i].Selected = true;
            }
            if (scroll >= 0 && scroll < grid.Rows.Count) grid.FirstDisplayedScrollingRowIndex = scroll;
        }
        finally { grid.ResumeLayout(); }
    }
    private void TogglePause()
    {
        paused = !paused;
        pause.Text = paused ? "Devam et" : "Duraklat";
        if (paused) { timer.Stop(); status.Text = "Ölçüm duraklatıldı; son değerler korunuyor."; }
        else { timer.Start(); _ = SampleAsync(); }
    }
    private void Export(object? sender, EventArgs e)
    {
        if (history.Count == 0) { MessageBox.Show("Önce birkaç ölçüm alınmasını bekle.", "DevPulse"); return; }
        using var dialog = new SaveFileDialog { Filter = "CSV files (*.csv)|*.csv", FileName = $"DevPulse-{DateTime.Now:yyyyMMdd-HHmm}.csv", AddExtension = true, DefaultExt = "csv", OverwritePrompt = true };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try { File.WriteAllText(dialog.FileName, Diagnostics.ExportCsv(history), new UTF8Encoding(true)); status.Text = $"CSV kaydedildi: {Path.GetFileName(dialog.FileName)}"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show("Dosya kaydedilemedi. Başka bir konum seç.", "DevPulse"); }
    }

    private sealed class BufferedGrid : DataGridView { public BufferedGrid() { DoubleBuffered = true; } }
    private sealed class MetricCard : Panel
    {
        private readonly Color accent;
        private readonly Label caption, value, detail;
        private readonly Sparkline graph;
        public MetricCard(string key, Color accent)
        {
            this.accent = accent; BackColor = Surface; Dock = DockStyle.Fill; Margin = new Padding(0, 0, 9, 0); Padding = new Padding(12, 9, 12, 8);
            caption = LabelOf(key, 9, FontStyle.Bold, Muted); value = LabelOf("—", 27, FontStyle.Bold, TextColor); detail = LabelOf("", 9, FontStyle.Regular, Muted);
            var panel = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Margin = new Padding(0), BackColor = Surface };
            panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 18)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 47)); panel.RowStyles.Add(new RowStyle(SizeType.Absolute, 20)); panel.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (var label in new[] { caption, value, detail }) { label.Dock = DockStyle.Fill; label.Margin = new Padding(0); }
            graph = new Sparkline(accent) { Dock = DockStyle.Fill, Margin = new Padding(0) };
            panel.Controls.Add(caption, 0, 0); panel.Controls.Add(value, 0, 1); panel.Controls.Add(detail, 0, 2); panel.Controls.Add(graph, 0, 3); Controls.Add(panel);
        }
        public void Update(string valueText, string detailText, IEnumerable<double?> data)
        { value.Text = valueText; value.ForeColor = accent; detail.Text = detailText; graph.SetPoints(data.ToArray()); }
    }
    private sealed class Sparkline : Control
    {
        private double?[] points = Array.Empty<double?>(); private readonly Color color;
        public Sparkline(Color hue) { color = hue; DoubleBuffered = true; BackColor = Surface; }
        public void SetPoints(double?[] values) { points = values; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e); if (Width < 4 || Height < 4 || points.Length < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using var line = new Pen(color, 2);
            using var baseline = new Pen(Color.FromArgb(52,64,87), 1);
            e.Graphics.DrawLine(baseline, 0, Height - 2, Width, Height - 2);
            for (int i=1;i<points.Length;i++)
            {
                if (points[i-1] is not double a || points[i] is not double b) continue;
                float X(int n) => n * (Width - 2f) / (points.Length - 1);
                float Y(double n) => (float)((Height - 3) * (1 - Math.Clamp(n,0,100) / 100));
                e.Graphics.DrawLine(line, X(i-1), Y(a), X(i), Y(b));
            }
        }
    }
}
