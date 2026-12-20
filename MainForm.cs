using Microsoft.Win32;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;

namespace HPPCMaster;

public sealed class MainForm : Form
{
    readonly Color bg = Color.FromArgb(5, 12, 31);
    readonly Color navy = Color.FromArgb(235, 245, 255);
    readonly Color blue = Color.FromArgb(0, 174, 255);
    readonly Color muted = Color.FromArgb(151, 177, 211);
    Panel sidebar = new(), content = new(), topbar = new();
    Label pageTitle = new(), pageHint = new();
    string currentPage = "Tổng quan";
    string themeMode = "Theo Windows";
    ComboBox? themeSelector;
    System.Windows.Forms.Timer? themeWatcher;
    readonly string themeSettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HPPCMaster", "theme-settings.json");
    bool applyingTheme;
    List<CleanupItem> cleanupItems = new();
    DataGridView processGrid = new(), startupGrid = new();
    Label dashboardRam = new(), dashboardDisk = new(), dashboardStatus = new();
    readonly List<float> dashboardRamHistory = new();
    readonly List<float> dashboardDiskHistory = new();
    string lastOptimizationComparison = "Chưa có dữ liệu trước/sau tối ưu.";
    System.Windows.Forms.Timer? ramMonitorTimer;
    Label? ramLiveStatus;
    Label? ramUsageValue;
    ProgressBar? ramUsageBar;
    CheckedListBox? ramAutoCloseList;
    NumericUpDown? ramThreshold;
    NumericUpDown? ramInterval;
    CheckBox? ramAutoEnabled;
    bool ramThresholdWasHigh;
    readonly string ramSettingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "HPPCMaster", "ram-settings.json");
    sealed class RamSettings { public bool AutoEnabled { get; set; } public int Threshold { get; set; } = 85; public int IntervalSeconds { get; set; } = 10; public List<string> AllowedProcessNames { get; set; } = new(); } 
    RamSettings ramSettings = new();

    public MainForm()
    {
        Text = "HP PC MASTER 4.0 • SMART TOTAL OPTIMIZER";
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96F, 96F);
        MinimumSize = new Size(1050, 700);
        Size = new Size(1180, 780);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = bg;
        Font = new Font("Segoe UI", 9.5f);
        BuildShell();
        ShowDashboard();
        ApplyThemeToWindow();
        themeWatcher = new System.Windows.Forms.Timer { Interval = 5000 };
        themeWatcher.Tick += (_, _) =>
        {
            if (themeMode == "Theo Windows") ApplyThemeToWindow();
        };
        themeWatcher.Start();
        FormClosed += (_, _) => themeWatcher?.Stop();
    }

    void BuildShell()
    {
        sidebar = new Panel { Dock = DockStyle.Left, Width = 235, BackColor = Color.FromArgb(7, 25, 67), Padding = new Padding(14, 18, 14, 14) };
        var brand = new Label { Text = "◈  HP PC MASTER", ForeColor = Color.White, Font = new Font("Segoe UI", 16, FontStyle.Bold), Dock = DockStyle.Top, Height = 58, TextAlign = ContentAlignment.MiddleLeft };
        sidebar.Controls.Add(brand);
        var nav = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 12, 0, 0) };
        sidebar.Controls.Add(nav);
        sidebar.Controls.SetChildIndex(nav, 0);
        AddNav(nav, "Tổng quan", "⌂");
        AddNav(nav, "One Click Optimizer", "✦");
        AddNav(nav, "Dọn dẹp ổ C", "▣");
        AddNav(nav, "Dọn rác toàn máy", "✦");
        AddNav(nav, "Tối ưu RAM", "▤");
        AddNav(nav, "Ứng dụng chạy nền", "◉");
        AddNav(nav, "Ứng dụng khởi động", "↗");
        AddNav(nav, "Phân tích dung lượng", "▥");
        AddNav(nav, "Sức khỏe SSD", "▣");
        AddNav(nav, "Sửa lỗi Windows", "⚙");
        AddNav(nav, "Theo dõi hiệu năng", "◷");
        AddNav(nav, "Hướng dẫn & an toàn", "?");
        var footer = new Label { Text = "Windows 11  •  Safe Mode\nKhông tự xóa dữ liệu cá nhân", ForeColor = Color.FromArgb(180, 194, 216), Dock = DockStyle.Bottom, Height = 55, TextAlign = ContentAlignment.MiddleLeft };
        sidebar.Controls.Add(footer);

        var shell = new Panel { Dock = DockStyle.Fill, BackColor = bg, Padding = new Padding(24, 18, 24, 18) };
        topbar = new Panel { Dock = DockStyle.Top, Height = 76, BackColor = bg };
        pageTitle = new Label { Text = "Tổng quan", Font = new Font("Segoe UI", 21, FontStyle.Bold), ForeColor = navy, Dock = DockStyle.Top, Height = 38 };
        pageHint = new Label { Text = "Theo dõi tình trạng máy tính và chọn tác vụ cần thực hiện.", ForeColor = muted, Dock = DockStyle.Top, Height = 28 };
        topbar.Controls.Add(pageHint); topbar.Controls.Add(pageTitle);
        themeSelector = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Width = 165,
            Height = 30,
            Font = new Font("Segoe UI", 9f, FontStyle.Bold),
            Anchor = AnchorStyles.Top | AnchorStyles.Right,
            Location = new Point(Math.Max(10, shell.ClientSize.Width - 190), 10)
        };
        themeSelector.Items.AddRange(new object[] { "Tối", "Sáng", "Theo Windows" });
        LoadThemePreference();
        themeSelector.SelectedItem = themeMode;
        themeSelector.SelectedIndexChanged += (_, _) =>
        {
            if (applyingTheme || themeSelector.SelectedItem is not string selected) return;
            themeMode = selected;
            SaveThemePreference();
            ApplyThemeToWindow();
        };
        topbar.Controls.Add(themeSelector);
        topbar.Resize += (_, _) =>
        {
            if (themeSelector != null) themeSelector.Location = new Point(Math.Max(10, topbar.ClientSize.Width - themeSelector.Width), 10);
        };
        content = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = bg };
        shell.Controls.Add(content); shell.Controls.Add(topbar);
        Controls.Add(shell); Controls.Add(sidebar);
    }

    void AddNav(FlowLayoutPanel nav, string name, string icon)
    {
        var b = new RoundButton { Text = icon + "   " + name, Width = 205, Height = 43, Radius = 12, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(14,0,0,0), FillColor = Color.FromArgb(7, 25, 67), ForeColor = Color.White, Font = new Font("Segoe UI", 10, FontStyle.Bold), Margin = new Padding(0, 4, 0, 4), FlatAppearance = { BorderSize = 0 } };
        b.Click += (_,_) => { foreach (Control c in nav.Controls) if (c is RoundButton rb) rb.FillColor = Color.FromArgb(7, 25, 67); b.FillColor = Color.FromArgb(0, 112, 175); b.Invalidate(); Navigate(name); };
        nav.Controls.Add(b);
    }

    void Navigate(string name)
    {
        if(name!="Tối ưu RAM") ramMonitorTimer?.Stop();
        currentPage = name;
        pageTitle.Text = name;
        pageHint.Text = name switch {
            "Dọn dẹp ổ C" => "Quét file tạm, xem dung lượng và xác nhận trước khi xóa.",
            "Dọn rác toàn máy" => "Dọn các vị trí rác phổ biến an toàn; không đụng tới tài liệu cá nhân.",
            "Tối ưu RAM" => "Tìm ứng dụng dùng nhiều RAM và giảm ứng dụng tự chạy cùng Windows.",
            "Ứng dụng chạy nền" => "Xem tiến trình đang chạy. Tiến trình hệ thống sẽ được cảnh báo.",
            "Ứng dụng khởi động" => "Bật/tắt mục tự khởi động; thay đổi có thể hoàn tác.",
            "Phân tích dung lượng" => "Tìm thư mục và tệp lớn để bạn tự quyết định xử lý.",
            "Sức khỏe SSD" => "Kiểm tra trạng thái ổ đĩa, dung lượng và tối ưu TRIM an toàn.",
            "Sửa lỗi Windows" => "Tạo điểm khôi phục và chạy công cụ sửa chữa chính chủ của Windows.",
            "Theo dõi hiệu năng" => "Theo dõi CPU, RAM, ổ C và tiến trình đang dùng tài nguyên.",
            "Hướng dẫn & an toàn" => "Giải thích chức năng, giới hạn và cách sử dụng an toàn.",
            _ => "Theo dõi tình trạng máy tính và chọn tác vụ cần thực hiện."
        };
        content.Controls.Clear();
        switch(name) {
            case "Tổng quan": ShowDashboard(); break;
            case "One Click Optimizer": ShowOptimizer(); break;
            case "Dọn dẹp ổ C": ShowCleanup(false); break;
            case "Dọn rác toàn máy": ShowCleanup(true); break;
            case "Tối ưu RAM": ShowRam(); break;
            case "Ứng dụng chạy nền": ShowProcesses(); break;
            case "Ứng dụng khởi động": ShowStartup(); break;
            case "Phân tích dung lượng": ShowDiskAnalyzer(); break;
            case "Sức khỏe SSD": ShowDriveHealth(); break;
            case "Sửa lỗi Windows": ShowRepairTools(); break;
            case "Theo dõi hiệu năng": ShowPerformance(); break;
            default: ShowHelp(); break;
        }
        ApplyThemeToWindow();
    }

    void LoadThemePreference()
    {
        try
        {
            if (File.Exists(themeSettingsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(themeSettingsPath));
                if (doc.RootElement.TryGetProperty("mode", out var mode))
                {
                    var value = mode.GetString();
                    if (value is "Tối" or "Sáng" or "Theo Windows") themeMode = value;
                }
            }
        }
        catch { themeMode = "Theo Windows"; }
    }

    void SaveThemePreference()
    {
        try
        {
            var dir = Path.GetDirectoryName(themeSettingsPath)!;
            Directory.CreateDirectory(dir);
            File.WriteAllText(themeSettingsPath, JsonSerializer.Serialize(new { mode = themeMode }));
        }
        catch { }
    }

    bool IsDarkThemeActive()
    {
        if (themeMode == "Tối") return true;
        if (themeMode == "Sáng") return false;
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\\Microsoft\\Windows\\CurrentVersion\\Themes\\Personalize");
            return Convert.ToInt32(key?.GetValue("AppsUseLightTheme", 1) ?? 1) == 0;
        }
        catch { return false; }
    }

    void ApplyThemeToWindow()
    {
        if (IsDisposed || !IsHandleCreated) return;
        bool dark = IsDarkThemeActive();
        Color surface = dark ? Color.FromArgb(5, 12, 31) : Color.FromArgb(243, 247, 253);
        Color panelSurface = dark ? Color.FromArgb(10, 25, 56) : Color.White;
        Color sideSurface = dark ? Color.FromArgb(7, 25, 67) : Color.FromArgb(229, 237, 249);
        Color primaryText = dark ? Color.FromArgb(235, 245, 255) : Color.FromArgb(24, 39, 63);
        Color secondaryText = dark ? Color.FromArgb(151, 177, 211) : Color.FromArgb(91, 108, 132);
        BackColor = surface;
        if (sidebar != null) sidebar.BackColor = sideSurface;
        if (content != null) content.BackColor = surface;
        if (topbar != null) topbar.BackColor = surface;
        if (pageTitle != null) pageTitle.ForeColor = primaryText;
        if (pageHint != null) pageHint.ForeColor = secondaryText;
        if (themeSelector != null)
        {
            applyingTheme = true;
            themeSelector.BackColor = panelSurface;
            themeSelector.ForeColor = primaryText;
            themeSelector.SelectedItem = themeMode;
            applyingTheme = false;
        }
        foreach (Control c in Controls) ApplyThemeRecursive(c, dark, surface, panelSurface, sideSurface, primaryText, secondaryText);
        Invalidate(true);
    }

    void ApplyThemeRecursive(Control control, bool dark, Color surface, Color panelSurface, Color sideSurface, Color primaryText, Color secondaryText)
    {
        if (control == sidebar) { control.BackColor = sideSurface; }
        else if (control == content || control == topbar) { control.BackColor = surface; }
        else if (control is DataGridView grid)
        {
            grid.BackgroundColor = panelSurface;
            grid.GridColor = dark ? Color.FromArgb(39, 61, 91) : Color.FromArgb(216, 225, 238);
            grid.DefaultCellStyle.BackColor = dark ? Color.FromArgb(10, 25, 56) : Color.White;
            grid.DefaultCellStyle.ForeColor = primaryText;
            grid.DefaultCellStyle.SelectionBackColor = dark ? Color.FromArgb(0, 112, 175) : Color.FromArgb(190, 226, 250);
            grid.DefaultCellStyle.SelectionForeColor = dark ? Color.White : Color.FromArgb(15, 40, 70);
            grid.ColumnHeadersDefaultCellStyle.BackColor = dark ? Color.FromArgb(7, 25, 67) : Color.FromArgb(222, 234, 248);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = primaryText;
            grid.EnableHeadersVisualStyles = false;
        }
        else if (control is RoundButton rb)
        {
            rb.ForeColor = dark ? Color.White : Color.FromArgb(20, 43, 73);
            if (rb.FillColor == Color.FromArgb(7, 25, 67) || rb.FillColor == Color.FromArgb(10, 25, 56))
                rb.FillColor = dark ? Color.FromArgb(7, 25, 67) : Color.FromArgb(222, 234, 248);
            rb.Invalidate();
        }
        else if (control is Label label)
        {
            if (label.ForeColor.GetBrightness() > 0.68f) label.ForeColor = primaryText;
            else if (label.ForeColor.GetBrightness() > 0.35f && label.ForeColor.B < 180) label.ForeColor = secondaryText;
        }
        else if (control is Panel || control is FlowLayoutPanel || control is TableLayoutPanel)
        {
            if (control.BackColor.GetBrightness() < 0.22f)
                control.BackColor = dark ? panelSurface : Color.White;
        }
        else if (control is Button button)
        {
            button.ForeColor = dark ? Color.White : Color.FromArgb(20, 43, 73);
        }
        foreach (Control child in control.Controls)
            ApplyThemeRecursive(child, dark, surface, panelSurface, sideSurface, primaryText, secondaryText);
    }

    void ShowDashboard()
    {
        content.Controls.Clear();
        var flow = NewFlow();
        var ram = GetRam();
        var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        dashboardRam = AddStat(flow, "RAM đang sử dụng", $"{ram.used:0.0} / {ram.total:0.0} GB", "Theo dõi áp lực bộ nhớ");
        dashboardDisk = AddStat(flow, "Ổ hệ thống còn trống", $"{drive.AvailableFreeSpace/1024d/1024/1024:0.0} GB", $"Tổng dung lượng {drive.TotalSize/1024d/1024/1024:0.0} GB");
        dashboardStatus = AddStat(flow, "Trạng thái", "Chưa phân tích", "Chạy One Click để kiểm tra");
        content.Controls.Add(flow);

        var hero = new Panel { Width = 900, Height = 172, BackColor = Color.FromArgb(10, 25, 56), Padding = new Padding(20), Margin = new Padding(0, 4, 0, 16) };
        hero.Controls.Add(new Label { Text = "HP PC MASTER 4.0", Font = new Font("Segoe UI", 22, FontStyle.Bold), ForeColor = navy, Location = new Point(20, 16), AutoSize = true });
        hero.Controls.Add(new Label { Text = "SMART TOTAL OPTIMIZER  •  LIGHT PREMIUM", Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = blue, Location = new Point(22, 56), AutoSize = true });
        hero.Controls.Add(new Label { Text = "Phân tích CPU, RAM, ổ hệ thống và dữ liệu tạm. Bạn luôn được xem kết quả và xác nhận trước khi dọn dẹp.", Font = new Font("Segoe UI", 10), ForeColor = muted, Location = new Point(22, 84), Size = new Size(800, 42) });
        var launch = Button("MỞ ONE CLICK OPTIMIZER", blue, 245); launch.Location = new Point(22, 128); launch.Click += (_, _) => Navigate("One Click Optimizer"); hero.Controls.Add(launch);
        content.Controls.Add(hero);

        var card = Card(900, 154);
        card.Controls.Add(Head("Nguyên tắc tối ưu an toàn"));
        card.Controls.Add(Body("• Không tự tắt Windows Defender, Windows Update, driver hoặc dịch vụ hệ thống.\n• Không kill cưỡng ép tiến trình và không xóa file cá nhân.\n• File tạm đang được sử dụng sẽ được bỏ qua.\n• RAM cache của Windows không bị coi là rác."));
        content.Controls.Add(card);

        var chartRow = new FlowLayoutPanel { Dock=DockStyle.Top, Height=238, WrapContents=false, AutoScroll=true, BackColor=bg, Padding=new Padding(0,8,0,8) };
        var ramPie = CreateMetricChart("RAM • TỶ LỆ SỬ DỤNG", "pie", 290);
        var usageBars = CreateMetricChart("SO SÁNH RAM / Ổ C", "bar", 360);
        chartRow.Controls.Add(ramPie); chartRow.Controls.Add(usageBars); content.Controls.Add(chartRow);
        var history = CreateMetricChart("BIỂU ĐỒ SÓNG • LỊCH SỬ RAM VÀ Ổ C", "line", 670);
        history.Height=245; content.Controls.Add(history);
        var compare = Card(900,88); compare.Controls.Add(Head("SO SÁNH TRƯỚC / SAU TỐI ƯU"));
        compare.Controls.Add(new Label { Text=lastOptimizationComparison, ForeColor=muted, Location=new Point(18,48), Size=new Size(850,32), AutoEllipsis=true }); content.Controls.Add(compare);
        SampleDashboardMetrics();
        var sampler = new System.Windows.Forms.Timer { Interval=5000 };
        sampler.Tick += (_,_) => { if(currentPage=="Tổng quan" && !IsDisposed) { SampleDashboardMetrics(); ramPie.Invalidate(); usageBars.Invalidate(); history.Invalidate(); } else sampler.Stop(); };
        sampler.Start();
    }

    Panel CreateMetricChart(string title, string kind, int width)
    {
        var panel=new Panel { Width=width, Height=220, BackColor=Color.FromArgb(9,25,58), Margin=new Padding(0,0,12,0) };
        panel.Paint += (_,e) => {
            var g=e.Graphics; g.SmoothingMode=SmoothingMode.AntiAlias;
            using var titleBrush=new SolidBrush(Color.FromArgb(220,238,255)); using var gridPen=new Pen(Color.FromArgb(35,75,125));
            g.DrawString(title, new Font("Segoe UI",9,FontStyle.Bold), titleBrush, 14,12);
            var drive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)??"C:\\");
            var ram=GetRam(); float rp=ram.total>0?(float)Math.Clamp(ram.used/ram.total,0,1):0; float dp=drive.TotalSize>0?(float)Math.Clamp((double)(drive.TotalSize-drive.AvailableFreeSpace)/drive.TotalSize,0,1):0;
            if(kind=="pie") {
                var rect=new Rectangle(24,48,126,126); using var free=new SolidBrush(Color.FromArgb(25,65,105)); using var used=new SolidBrush(Color.FromArgb(0,195,230));
                g.FillPie(free,rect,-90,360); g.FillPie(used,rect,-90,360*rp); using var hole=new SolidBrush(panel.BackColor); g.FillEllipse(hole, new Rectangle(53,77,68,68));
                g.DrawString($"{rp*100:0}%",new Font("Segoe UI",17,FontStyle.Bold),titleBrush,64,96);
                g.DrawString($"Đang dùng {ram.used:0.00} GB / {ram.total:0.00} GB",new Font("Segoe UI",9),titleBrush,166,72);
                g.DrawString($"Còn khả dụng khoảng {Math.Max(0,ram.total-ram.used):0.00} GB",new Font("Segoe UI",9),new SolidBrush(muted),166,101);
            } else if(kind=="bar") {
                int x=24,y=58,w=width-48,h=30; g.DrawString("RAM",new Font("Segoe UI",9,FontStyle.Bold),titleBrush,x,y-18);
                g.FillRectangle(new SolidBrush(Color.FromArgb(0,190,220)),x,y,(int)(w*rp),h); g.DrawRectangle(gridPen,x,y,w,h); g.DrawString($"{rp*100:0}%",new Font("Segoe UI",9,FontStyle.Bold),titleBrush,x+w+4,y+6);
                y=132; g.DrawString("Ổ C đã dùng",new Font("Segoe UI",9,FontStyle.Bold),titleBrush,x,y-18); g.FillRectangle(new SolidBrush(Color.FromArgb(90,120,235)),x,y,(int)(w*dp),h); g.DrawRectangle(gridPen,x,y,w,h); g.DrawString($"{dp*100:0}%",new Font("Segoe UI",9,FontStyle.Bold),titleBrush,x+w+4,y+6);
            } else {
                var area=new Rectangle(28,48,width-50,150); for(int i=0;i<4;i++){int yy=area.Top+i*area.Height/3;g.DrawLine(gridPen,area.Left,yy,area.Right,yy);}
                DrawSeries(g,dashboardRamHistory,area,Color.FromArgb(0,205,240)); DrawSeries(g,dashboardDiskHistory,area,Color.FromArgb(130,145,255));
                g.DrawString("RAM",new Font("Segoe UI",8),new SolidBrush(Color.FromArgb(0,205,240)),area.Left,area.Bottom-2); g.DrawString("Ổ C",new Font("Segoe UI",8),new SolidBrush(Color.FromArgb(150,165,255)),area.Left+48,area.Bottom-2);
            }
        };
        return panel;
    }
    void DrawSeries(Graphics g,List<float> values,Rectangle area,Color color)
    {
        if(values.Count<2)return; var pts=new List<PointF>(); for(int i=0;i<values.Count;i++)pts.Add(new PointF(area.Left+i*(float)area.Width/(values.Count-1),area.Bottom-values[i]*area.Height));
        using var pen=new Pen(color,2.5f); g.DrawLines(pen,pts.ToArray());
    }
    void SampleDashboardMetrics()
    {
        var r=GetRam(); var d=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)??"C:\\");
        dashboardRamHistory.Add(r.total>0?(float)Math.Clamp(r.used/r.total,0,1):0); dashboardDiskHistory.Add(d.TotalSize>0?(float)Math.Clamp((double)(d.TotalSize-d.AvailableFreeSpace)/d.TotalSize,0,1):0);
        if(dashboardRamHistory.Count>30)dashboardRamHistory.RemoveAt(0); if(dashboardDiskHistory.Count>30)dashboardDiskHistory.RemoveAt(0);
    }

    CancellationTokenSource? optimizerCts;
    Label? optimizerStatus;
    TextBox? optimizerReport;
    RoundButton? optimizerScanButton;
    RoundButton? optimizerCleanButton;
    OptimizerEngine.Assessment? lastAssessment;

    RadioButton? optimizerNormalMode;
    RadioButton? optimizerDeepMode;
    Label? optimizerModeHint;

    void ShowOptimizer()
    {
        content.Controls.Clear();
        var intro = Card(940, 112);
        intro.Controls.Add(Head("ONE CLICK OPTIMIZER"));
        intro.Controls.Add(Body("Chọn một trong hai chế độ. HP PC MASTER phân tích trước, hiển thị hành động và chỉ thực hiện sau khi bạn xác nhận."));
        content.Controls.Add(intro);

        var modes = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 132, WrapContents = false, AutoScroll = true, BackColor = bg, Padding = new Padding(0, 4, 0, 8) };
        var normalCard = Card(420, 108); normalCard.Margin = new Padding(0, 0, 14, 0);
        optimizerNormalMode = new RadioButton { Text = "TÙY CHỌN 1  •  TỐI ƯU THÔNG THƯỜNG", Checked = true, AutoSize = true, ForeColor = Color.FromArgb(220, 242, 255), Font = new Font("Segoe UI", 10, FontStyle.Bold), Location = new Point(16, 16) };
        normalCard.Controls.Add(optimizerNormalMode);
        normalCard.Controls.Add(new Label { Text = "Dọn TEMP/cache có thể tạo lại; phân tích RAM, CPU, ổ C. Không đóng ứng dụng hoặc thay đổi dịch vụ hệ thống.", ForeColor = muted, Location = new Point(18, 48), Size = new Size(380, 48) });
        var deepCard = Card(420, 108); deepCard.Margin = new Padding(0, 0, 14, 0);
        optimizerDeepMode = new RadioButton { Text = "TÙY CHỌN 2  •  TỐI ƯU CHUYÊN SÂU", AutoSize = true, ForeColor = Color.FromArgb(220, 242, 255), Font = new Font("Segoe UI", 10, FontStyle.Bold), Location = new Point(16, 16) };
        deepCard.Controls.Add(optimizerDeepMode);
        deepCard.Controls.Add(new Label { Text = "Ngoài dọn TEMP, rà soát ứng dụng nền không thiết yếu và đề nghị đóng mềm. Dịch vụ Windows thiết yếu luôn được bảo vệ.", ForeColor = muted, Location = new Point(18, 48), Size = new Size(380, 48) });
        modes.Controls.Add(normalCard); modes.Controls.Add(deepCard); content.Controls.Add(modes);

        optimizerModeHint = new Label { Text = "Đang chọn: Tối ưu thông thường", Dock = DockStyle.Top, Height = 30, ForeColor = Color.FromArgb(0, 205, 255), Font = new Font("Segoe UI", 9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        optimizerNormalMode.CheckedChanged += (_, _) => { if (optimizerNormalMode.Checked) { optimizerDeepMode.Checked = false; optimizerModeHint.Text = "Đang chọn: Tối ưu thông thường"; } };
        optimizerDeepMode.CheckedChanged += (_, _) => { if (optimizerDeepMode.Checked) { optimizerNormalMode.Checked = false; optimizerModeHint.Text = "Đang chọn: Tối ưu chuyên sâu • có bước xác nhận đóng ứng dụng"; } };
        content.Controls.Add(optimizerModeHint);

        var metrics = NewFlow(); metrics.Height = 132;
        var m = GetRam(); var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\");
        AddStat(metrics, "RAM ĐANG DÙNG", $"{(m.total > 0 ? m.used / m.total * 100 : 0):0}%", $"{m.used:0.00} / {m.total:0.00} GB");
        AddStat(metrics, "Ổ C CÒN TRỐNG", $"{d.AvailableFreeSpace / 1073741824d:0.0} GB", $"Tổng {d.TotalSize / 1073741824d:0.0} GB");
        AddStat(metrics, "CPU", "Chưa đo", "Đo khi phân tích");
        content.Controls.Add(metrics);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 62, WrapContents = true, BackColor = bg, Padding = new Padding(0, 8, 0, 4) };
        optimizerScanButton = Button("PHÂN TÍCH HỆ THỐNG", Color.FromArgb(0, 145, 230), 190);
        optimizerCleanButton = Button("TỐI ƯU NGAY", Color.FromArgb(0, 190, 210), 170);
        var cancel = Button("DỪNG", Color.FromArgb(65, 88, 125), 90); cancel.Enabled = false;
        var autoStart = new CheckBox { Text = "Chạy cùng Windows", AutoSize = true, ForeColor = Color.FromArgb(220, 238, 255), Margin = new Padding(12, 14, 4, 4) };
        autoStart.Checked = IsAutoStartEnabled(); autoStart.CheckedChanged += (_, _) => SetAutoStart(autoStart.Checked);
        toolbar.Controls.AddRange(new Control[] { optimizerScanButton, optimizerCleanButton, cancel, autoStart }); content.Controls.Add(toolbar);

        optimizerStatus = new Label { Text = "Sẵn sàng. Chọn chế độ rồi nhấn TỐI ƯU NGAY hoặc PHÂN TÍCH HỆ THỐNG.", Dock = DockStyle.Top, Height = 38, ForeColor = Color.FromArgb(220, 238, 255), Font = new Font("Segoe UI", 9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        content.Controls.Add(optimizerStatus);
        optimizerReport = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Top, Height = 300, BorderStyle = BorderStyle.FixedSingle, BackColor = Color.FromArgb(6, 17, 41), ForeColor = Color.FromArgb(200, 230, 255), Font = new Font("Consolas", 10), Text = "HP PC MASTER • ONE CLICK OPTIMIZER\r\n\r\nChưa chạy phân tích." };
        content.Controls.Add(optimizerReport);

        optimizerScanButton.Click += async (_, _) => await RunOptimizerAnalysis(cancel);
        cancel.Click += (_, _) => { optimizerCts?.Cancel(); optimizerStatus.Text = "Đang yêu cầu dừng…"; };
        optimizerCleanButton.Click += async (_, _) => await RunOptimizerNow(cancel, optimizerDeepMode.Checked);
    }

    async Task RunOptimizerAnalysis(RoundButton cancel)
    {
        if (optimizerCts != null) return;
        optimizerCts = new CancellationTokenSource(); var token = optimizerCts.Token;
        optimizerScanButton!.Enabled = false; optimizerCleanButton!.Enabled = false; cancel.Enabled = true;
        optimizerStatus!.Text = "Đang đo CPU, RAM, ổ C và quét dữ liệu tạm…";
        try
        {
            var result = await Task.Run(() => new OptimizerEngine().Analyze(token), token);
            if (IsDisposed || optimizerReport == null || optimizerReport.IsDisposed) return;
            lastAssessment = result; optimizerStatus.Text = "Phân tích hoàn tất. Chưa có thay đổi nào được thực hiện.";
            optimizerReport.Text = BuildOptimizerReport(result);
        }
        catch (OperationCanceledException) { if (optimizerStatus != null) optimizerStatus.Text = "Đã dừng phân tích theo yêu cầu."; }
        catch (Exception ex) { if (optimizerStatus != null) optimizerStatus.Text = "Phân tích chưa hoàn tất: " + ex.Message; }
        finally { optimizerCts?.Dispose(); optimizerCts = null; if (!IsDisposed) { optimizerScanButton!.Enabled = true; optimizerCleanButton!.Enabled = true; cancel.Enabled = false; } }
    }

    async Task RunOptimizerNow(RoundButton cancel, bool deepMode)
    {
        if (optimizerCts != null) { MessageBox.Show("Đang có tác vụ khác chạy. Hãy đợi hoặc nhấn DỪNG."); return; }
        if (lastAssessment == null)
        {
            optimizerStatus!.Text = "Đang phân tích nhanh trước khi tối ưu…";
            optimizerCleanButton!.Enabled = false; optimizerScanButton!.Enabled = false;
            try { lastAssessment = await Task.Run(() => new OptimizerEngine().Analyze(CancellationToken.None)); optimizerReport!.Text = BuildOptimizerReport(lastAssessment); }
            catch (Exception ex) { optimizerStatus!.Text = "Không thể phân tích: " + ex.Message; optimizerCleanButton.Enabled = true; optimizerScanButton.Enabled = true; return; }
            finally { if (!IsDisposed) { optimizerCleanButton!.Enabled = true; optimizerScanButton!.Enabled = true; } }
        }
        var appCandidates = deepMode ? GetClosableBackgroundApps() : new List<(int Pid, string Name)>();
        long estimate = lastAssessment.UserTempBytes + lastAssessment.WindowsTempBytes;
        string modeText = deepMode ? "TỐI ƯU CHUYÊN SÂU" : "TỐI ƯU THÔNG THƯỜNG";
        string appText = deepMode ? $"\nỨng dụng nền có thể yêu cầu đóng mềm: {appCandidates.Count}" : "";
        string safeNote = "\n\nKhông tắt Defender, Firewall, Windows Update, driver, dịch vụ thiết yếu, không kill tiến trình hệ thống. File đang sử dụng sẽ được bỏ qua.";
        if (MessageBox.Show($"{modeText}\n\nDọn TEMP/cache ước tính: {Fmt(estimate)}{appText}{safeNote}\n\nTiếp tục?", "Xác nhận One Click Optimizer", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

        optimizerCleanButton!.Enabled = false; optimizerScanButton!.Enabled = false; cancel.Enabled = false;
        var beforeRam=GetRam(); var beforeDrive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)??"C:\\"); long beforeFree=beforeDrive.AvailableFreeSpace;
        try
        {
            var cleaned = await Task.Run(() => new OptimizerEngine().CleanTemporaryFiles(CancellationToken.None));
            int closed = 0, closeSkipped = 0;
            if (deepMode)
            {
                foreach (var app in appCandidates)
                {
                    try
                    {
                        using var proc = Process.GetProcessById(app.Pid);
                        if (proc.HasExited) continue;
                        if (proc.CloseMainWindow())
                        {
                            if (proc.WaitForExit(1800)) closed++; else closeSkipped++;
                        }
                        else closeSkipped++;
                    }
                    catch { closeSkipped++; }
                }
            }
            optimizerStatus!.Text = $"{modeText} hoàn tất • giải phóng {Fmt(cleaned.BytesFreed)} • đóng mềm {closed} ứng dụng • bỏ qua {cleaned.Skipped + closeSkipped} mục.";
            var afterRam=GetRam(); var afterDrive=new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)??"C:\\"); long afterFree=afterDrive.AvailableFreeSpace;
            lastOptimizationComparison=$"RAM trước {beforeRam.used:0.00} GB → sau {afterRam.used:0.00} GB ({beforeRam.used-afterRam.used:+0.00;-0.00;0.00} GB thay đổi) • Ổ C trống trước {beforeFree/1073741824d:0.00} GB → sau {afterFree/1073741824d:0.00} GB (+{(afterFree-beforeFree)/1073741824d:0.00} GB).";
            optimizerReport!.AppendText($"\r\n\r\nKẾT QUẢ {modeText}\r\nFile TEMP đã xóa: {cleaned.Deleted:N0}\r\nDung lượng giải phóng: {Fmt(cleaned.BytesFreed)}\r\nỨng dụng đã đóng mềm: {closed}\r\nMục bỏ qua: {cleaned.Skipped + closeSkipped}\r\n{lastOptimizationComparison}\r\nDịch vụ Windows thiết yếu: được bảo vệ, không thay đổi.");
            lastAssessment = null;
        }
        catch (Exception ex) { optimizerStatus!.Text = "Tối ưu gặp lỗi: " + ex.Message; }
        finally { if (!IsDisposed) { optimizerCleanButton!.Enabled = true; optimizerScanButton!.Enabled = true; } }
    }

    List<(int Pid, string Name)> GetClosableBackgroundApps()
    {
        var result = new List<(int, string)>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.Id == Environment.ProcessId || p.HasExited || IsSystemProcess(p.ProcessName, p.Id)) continue;
                string path = p.MainModule?.FileName ?? "";
                if (string.IsNullOrWhiteSpace(path) || path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;
                if (p.MainWindowHandle == IntPtr.Zero) result.Add((p.Id, p.ProcessName));
            }
            catch { }
            finally { p.Dispose(); }
        }
        return result.DistinctBy(x => x.Item1).Take(40).ToList();
    }

    bool IsAutoStartEnabled()
    {
        try { using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false); return key?.GetValue("HPPCMaster") != null; } catch { return false; }
    }
    void SetAutoStart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", true);
            if (enabled) key.SetValue("HPPCMaster", "\"" + Application.ExecutablePath + "\"");
            else key.DeleteValue("HPPCMaster", false);
            MessageBox.Show(enabled ? "Đã bật khởi chạy HP PC MASTER cùng Windows. Ứng dụng không tự dọn file hay tắt dịch vụ khi khởi động." : "Đã tắt khởi chạy cùng Windows.", "HP PC MASTER");
        }
        catch (Exception ex) { MessageBox.Show("Không thể cập nhật khởi động cùng Windows: " + ex.Message); }
    }

    string BuildOptimizerReport(OptimizerEngine.Assessment a)
    {
        string cpu = a.CpuPercent < 0 ? "Không khả dụng" : $"{a.CpuPercent:0}%";
        var lines = new List<string> {
            "HP PC MASTER • SMART TOTAL OPTIMIZER", "=====================================", "",
            $"CPU: {cpu}", $"RAM: {a.RamUsedGb:0.00} / {a.RamTotalGb:0.00} GB ({a.RamPercent:0}%)",
            $"Ổ hệ thống: còn {a.DiskFreeGb:0.00} / {a.DiskTotalGb:0.00} GB ({a.DiskFreePercent:0}% trống)", "",
            "DỮ LIỆU TẠM CÓ THỂ XEM XÉT", $"User Temp: {Fmt(a.UserTempBytes)}", $"Windows Temp: {Fmt(a.WindowsTempBytes)}",
            $"Số file đọc được: {a.TempFiles:N0}", $"Mục không truy cập được/bỏ qua khi quét: {a.LockedOrSkipped:N0}", "",
            "KHUYẾN NGHỊ"
        };
        lines.AddRange(a.Recommendations.Select((x, i) => $"{i + 1}. {x}"));
        lines.AddRange(new[] { "", "AN TOÀN: Đây là phân tích nhanh, không phải kiểm toán toàn bộ ổ đĩa.", "Không có dịch vụ, tiến trình hoặc thiết lập Windows nào bị thay đổi trong lần phân tích." });
        return string.Join(Environment.NewLine, lines);
    }

    FlowLayoutPanel NewFlow() => new() { Dock = DockStyle.Top, Height = 145, FlowDirection = FlowDirection.LeftToRight, WrapContents = false, AutoScroll = true, Padding = new Padding(0,0,0,8) };
    Label AddStat(Control parent, string title, string value, string sub)
    {
        var c = Card(250, 112); c.Margin = new Padding(0,0,14,0);
        c.Controls.Add(new Label { Text=title, ForeColor=muted, Location=new Point(16,12), AutoSize=true });
        var v = new Label { Text=value, ForeColor=navy, Font=new Font("Segoe UI",18,FontStyle.Bold), Location=new Point(16,36), AutoSize=true };
        c.Controls.Add(v); c.Controls.Add(new Label { Text=sub, ForeColor=muted, Location=new Point(16,78), AutoSize=true });
        parent.Controls.Add(c); return v;
    }
    Panel Card(int width, int height)
    {
        var card = new Panel { Width=Math.Min(width, Math.Max(250, content.ClientSize.Width-40)), Height=height, BackColor=Color.FromArgb(10, 25, 56), Padding=new Padding(16), Margin=new Padding(0,0,0,14), BorderStyle=BorderStyle.FixedSingle };
        card.Paint += (_, e) => { using var pen = new Pen(Color.FromArgb(35, 0, 190, 255), 1); e.Graphics.DrawRectangle(pen, 0, 0, card.Width-1, card.Height-1); };
        return card;
    }
    Label Head(string text) => new() { Text=text, Font=new Font("Segoe UI",13,FontStyle.Bold), ForeColor=navy, Location=new Point(16,12), AutoSize=true };
    Label Body(string text) => new() { Text=text, Font=new Font("Segoe UI",10), ForeColor=muted, Location=new Point(18,52), Size=new Size(Math.Max(500, content.ClientSize.Width-90),100), AutoEllipsis=false };
    RoundButton Button(string text, Color color, int width=180)
    {
        return new RoundButton { Text=text, Width=width, Height=42, Radius=14, FillColor=color, ForeColor=Color.White, Font=new Font("Segoe UI",9.5f,FontStyle.Bold), Cursor=Cursors.Hand, FlatStyle=FlatStyle.Flat, FlatAppearance={BorderSize=0} };
    }

    CancellationTokenSource? diskScanCts;
    bool diskScanRunning;
    string diskScanMessage = "Chưa quét ổ C.";
    DiskScanResult? lastDiskScanResult;
    List<CleanupItem>? lastDiskScanItems;
    bool lastDiskScanWasDeep;
    DataGridView? diskGrid;
    Label? diskScanStatus;
    Label? diskTotalValue;
    Label? diskSafeValue;
    Label? diskReviewValue;
    Label? diskLargeValue;

    void ShowCleanup(bool whole)
    {
        content.Controls.Clear();
        cleanupItems = lastDiskScanResult != null && lastDiskScanItems != null ? lastDiskScanItems : BuildCleanupItems(whole);
        var page = new Panel { Dock = DockStyle.Fill, BackColor = bg, AutoScroll = true, Padding = new Padding(4) };
        content.Controls.Add(page);

        var hero = new Panel { Dock = DockStyle.Top, Height = 116, BackColor = Color.FromArgb(7, 30, 78), Padding = new Padding(22) };
        hero.Paint += (_, e) => { using var b = new LinearGradientBrush(hero.ClientRectangle, Color.FromArgb(42, 91, 205), Color.FromArgb(105, 70, 205), 0f); e.Graphics.FillRectangle(b, hero.ClientRectangle); };
        hero.Controls.Add(new Label { Text = whole ? "SMART CLEANUP CENTER" : "C DRIVE • SMART ANALYZER", ForeColor = Color.White, Font = new Font("Segoe UI", 18, FontStyle.Bold), Location = new Point(22, 14), AutoSize = true, BackColor = Color.Transparent });
        hero.Controls.Add(new Label { Text = "QUÉT NHANH để dọn cache an toàn • PHÂN TÍCH SÂU để tìm file lớn • Không tự xóa dữ liệu cá nhân", ForeColor = Color.FromArgb(230, 238, 255), Font = new Font("Segoe UI", 9.5f), Location = new Point(24, 55), Size = new Size(1000, 38), BackColor = Color.Transparent });
        page.Controls.Add(hero);

        var stats = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 102, Padding = new Padding(0, 10, 0, 4), WrapContents = false, AutoScroll = true, BackColor = bg };
        diskTotalValue = AddDiskStat(stats, "ĐÃ PHÂN TÍCH", lastDiskScanResult == null ? "Chưa quét" : Fmt(lastDiskScanResult.TotalBytes), Color.FromArgb(49, 105, 220));
        diskSafeValue = AddDiskStat(stats, "CÓ THỂ DỌN", lastDiskScanResult == null ? "0 MB" : Fmt(lastDiskScanResult.SafeBytes), Color.FromArgb(24, 166, 120));
        diskReviewValue = AddDiskStat(stats, "CẦN XEM XÉT", lastDiskScanResult == null ? "0 MB" : Fmt(lastDiskScanResult.ReviewBytes), Color.FromArgb(230, 151, 35));
        diskLargeValue = AddDiskStat(stats, "FILE LỚN", lastDiskScanResult == null ? "0" : lastDiskScanResult.LargeFiles.Count.ToString("N0"), Color.FromArgb(143, 86, 210));
        page.Controls.Add(stats);

        var toolbar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 6, 0, 4), WrapContents = true, BackColor = bg };
        var quick = Button("QUÉT NHANH", Color.FromArgb(24, 156, 119), 140);
        var deep = Button("PHÂN TÍCH SÂU Ổ C", Color.FromArgb(42, 105, 225), 190);
        var clean = Button("DỌN NHANH / MỤC CHỌN", Color.FromArgb(220, 75, 90), 195);
        var stop = Button("DỪNG QUÉT", Color.FromArgb(95, 105, 130), 120);
        var openStorage = Button("CÀI ĐẶT BỘ NHỚ", Color.FromArgb(20, 155, 150), 160);
        toolbar.Controls.AddRange(new Control[] { quick, deep, clean, stop, openStorage }); page.Controls.Add(toolbar);

        diskScanStatus = new Label { Text = diskScanRunning ? diskScanMessage : diskScanMessage, Dock = DockStyle.Top, Height = 42, ForeColor = navy, Font = new Font("Segoe UI", 9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true };
        page.Controls.Add(diskScanStatus);
        diskGrid = new DataGridView { Dock=DockStyle.Top, Height=360, BackgroundColor=Color.FromArgb(10, 25, 56), BorderStyle=BorderStyle.None, AllowUserToAddRows=false, AllowUserToDeleteRows=false, RowHeadersVisible=false, AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells, SelectionMode=DataGridViewSelectionMode.FullRowSelect, EnableHeadersVisualStyles=false, Font=new Font("Segoe UI",9), ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize, ScrollBars=ScrollBars.Both };
        diskGrid.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(13, 64, 112); diskGrid.ColumnHeadersDefaultCellStyle.ForeColor=Color.FromArgb(225,242,255); diskGrid.DefaultCellStyle.BackColor=Color.FromArgb(10,25,56); diskGrid.DefaultCellStyle.ForeColor=Color.FromArgb(215,232,250); diskGrid.DefaultCellStyle.SelectionBackColor=Color.FromArgb(0,95,150); diskGrid.DefaultCellStyle.SelectionForeColor=Color.White; diskGrid.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(12,32,68); diskGrid.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9,FontStyle.Bold); diskGrid.RowTemplate.Height=38; diskGrid.DefaultCellStyle.WrapMode=DataGridViewTriState.True; diskGrid.DefaultCellStyle.Padding=new Padding(4);
        diskGrid.Columns.Add(new DataGridViewCheckBoxColumn { Name="Select", HeaderText="Chọn", FillWeight=38 });
        diskGrid.Columns.Add(new DataGridViewTextBoxColumn { Name="Group", HeaderText="Nhóm dữ liệu", FillWeight=100, ReadOnly=true });
        diskGrid.Columns.Add(new DataGridViewTextBoxColumn { Name="Safety", HeaderText="Khuyến nghị", FillWeight=115, ReadOnly=true });
        diskGrid.Columns.Add(new DataGridViewTextBoxColumn { Name="Path", HeaderText="Vị trí", FillWeight=300, ReadOnly=true });
        diskGrid.Columns.Add(new DataGridViewTextBoxColumn { Name="Size", HeaderText="Dung lượng", FillWeight=75, ReadOnly=true });
        diskGrid.Columns[3].DefaultCellStyle.WrapMode=DataGridViewTriState.True;
        page.Controls.Add(diskGrid);
        var footer = new Panel { Dock = DockStyle.Top, Height = 78, BackColor = Color.FromArgb(9, 34, 75), Padding = new Padding(12) };
        footer.Controls.Add(new Label { Text = "QUÉT NHANH: chỉ kiểm tra TEMP/cache có thể tạo lại. PHÂN TÍCH SÂU: đọc toàn bộ vị trí có thể truy cập, chỉ báo cáo file lớn. Không xóa Downloads, Desktop, Documents, WinSxS, DriverStore hoặc dữ liệu ứng dụng.", ForeColor = navy, Font = new Font("Segoe UI", 9), Dock = DockStyle.Fill, AutoEllipsis = true }); page.Controls.Add(footer);

        void RenderSavedResult(DiskScanResult result, bool deepResult)
        {
            if (diskGrid == null || diskGrid.IsDisposed) return;
            diskGrid.Rows.Clear();
            if (deepResult)
            {
                foreach (var item in cleanupItems)
                {
                    int row = diskGrid.Rows.Add(false, item.Title, "AN TOÀN CÓ ĐIỀU KIỆN", item.Path, Fmt(item.SizeBytes));
                    diskGrid.Rows[row].Tag = item; diskGrid.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(10, 57, 63);
                }
                foreach (var file in result.LargeFiles.OrderByDescending(x => x.SizeBytes))
                {
                    int row = diskGrid.Rows.Add(false, "File lớn / cần kiểm tra", file.Safety, file.Path, Fmt(file.SizeBytes));
                    diskGrid.Rows[row].Tag = null; diskGrid.Rows[row].Cells[0].ReadOnly = true;
                    diskGrid.Rows[row].DefaultCellStyle.BackColor = file.IsPersonal ? Color.FromArgb(66, 48, 28) : Color.FromArgb(39, 35, 70);
                }
            }
            else
            {
                foreach (var item in cleanupItems)
                {
                    int row = diskGrid.Rows.Add(false, item.Title, "Có thể dọn sau khi kiểm tra", item.Path, Fmt(item.SizeBytes));
                    diskGrid.Rows[row].Tag = item; diskGrid.Rows[row].DefaultCellStyle.BackColor = Color.FromArgb(10, 57, 63);
                }
            }
        }
        if (lastDiskScanResult != null) RenderSavedResult(lastDiskScanResult, lastDiskScanWasDeep);
        if (diskScanRunning) { stop.Enabled = true; quick.Enabled = deep.Enabled = false; }
        else stop.Enabled = false;
        stop.Click += (_, _) => { diskScanCts?.Cancel(); diskScanMessage = "Đang yêu cầu dừng quét…"; if (diskScanStatus != null) diskScanStatus.Text = diskScanMessage; };
        openStorage.Click += (_, _) => StartProcessSafe("ms-settings:storagesense", "");
        clean.Click += (_, _) => CleanDiskGridSelection();

        async Task StartScan(bool deepScan)
        {
            if (diskScanRunning) return;
            diskScanRunning = true; diskScanCts = new CancellationTokenSource();
            quick.Enabled = deep.Enabled = clean.Enabled = false; stop.Enabled = true;
            diskScanMessage = deepScan ? "Đang phân tích sâu ổ C… Bạn có thể chuyển sang trang khác, quá trình vẫn chạy." : "Đang quét nhanh thư mục TEMP/cache…";
            diskScanStatus.Text = diskScanMessage;
            var token = diskScanCts.Token;
            var scanItems = cleanupItems.ToList();
            var progress = new Progress<string>(m => { diskScanMessage = m; if (!IsDisposed && !page.IsDisposed && diskScanStatus != null && !diskScanStatus.IsDisposed) diskScanStatus.Text = m; });
            try
            {
                DiskScanResult result;
                if (deepScan) result = await Task.Run(() => ScanDriveC(scanItems, token, progress), token);
                else result = await Task.Run(() => ScanQuickCleanup(scanItems, token, progress), token);
                lastDiskScanResult = result; lastDiskScanItems = scanItems; lastDiskScanWasDeep = deepScan;
                diskScanMessage = deepScan
                    ? $"Hoàn tất phân tích sâu: {result.FilesScanned:N0} file • {result.FoldersScanned:N0} thư mục • {result.AccessDenied:N0} vị trí bị chặn."
                    : $"Quét nhanh hoàn tất: {result.FilesScanned:N0} file TEMP • dung lượng có thể xem xét {Fmt(result.SafeBytes)}.";
                if (!IsDisposed && !page.IsDisposed && content.Controls.Contains(page))
                {
                    diskTotalValue!.Text = Fmt(result.TotalBytes); diskSafeValue!.Text = Fmt(result.SafeBytes); diskReviewValue!.Text = Fmt(result.ReviewBytes); diskLargeValue!.Text = result.LargeFiles.Count.ToString("N0");
                    RenderSavedResult(result, deepScan); diskScanStatus!.Text = diskScanMessage;
                }
            }
            catch (OperationCanceledException) { diskScanMessage = "Đã dừng quét theo yêu cầu. Kết quả chưa đầy đủ; hãy chạy lại khi cần."; if (!page.IsDisposed && diskScanStatus != null) diskScanStatus.Text = diskScanMessage; }
            catch (Exception ex) { diskScanMessage = "Quét chưa hoàn tất: " + ex.Message; if (!page.IsDisposed && diskScanStatus != null) diskScanStatus.Text = diskScanMessage; }
            finally
            {
                diskScanRunning = false; diskScanCts?.Dispose(); diskScanCts = null;
                if (!IsDisposed && !page.IsDisposed) { quick.Enabled = deep.Enabled = clean.Enabled = true; stop.Enabled = false; }
            }
        }
        quick.Click += async (_, _) => await StartScan(false);
        deep.Click += async (_, _) => await StartScan(true);
    }

    DiskScanResult ScanQuickCleanup(List<CleanupItem> candidates, CancellationToken token, IProgress<string> progress)
    {
        var result = new DiskScanResult();
        foreach (var item in candidates)
        {
            token.ThrowIfCancellationRequested(); long size = 0; long files = 0; long skipped = 0;
            if (!Directory.Exists(item.Path)) continue;
            var stack = new Stack<string>(); stack.Push(item.Path);
            while (stack.Count > 0)
            {
                token.ThrowIfCancellationRequested(); string dir = stack.Pop();
                try
                {
                    foreach (string f in Directory.EnumerateFiles(dir))
                    {
                        try { var fi = new FileInfo(f); if ((fi.Attributes & FileAttributes.ReparsePoint) != 0) { skipped++; continue; } size += fi.Length; files++; }
                        catch { skipped++; }
                    }
                    foreach (string sub in Directory.EnumerateDirectories(dir))
                    {
                        try { if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) == 0) stack.Push(sub); else skipped++; }
                        catch { skipped++; }
                    }
                }
                catch { skipped++; }
            }
            item.SizeBytes = size; result.SafeBytes += size; result.TotalBytes += size; result.FilesScanned += files; result.AccessDenied += skipped;
            progress.Report($"Đang quét nhanh: {item.Title} • {Fmt(size)}");
        }
        return result;
    }

    Label AddDiskStat(FlowLayoutPanel parent, string title, string value, Color accent)
    {
        var card = new Panel { Width = 190, Height = 84, BackColor = Color.FromArgb(10, 25, 56), Margin = new Padding(0, 0, 12, 0), Padding = new Padding(12) };
        card.Paint += (_, e) => { using var b = new SolidBrush(accent); e.Graphics.FillRectangle(b, 0, 0, 6, card.Height); };
        card.Controls.Add(new Label { Text = title, ForeColor = muted, Font = new Font("Segoe UI", 8, FontStyle.Bold), Location = new Point(16, 10), AutoSize = true });
        var v = new Label { Text = value, ForeColor = accent, Font = new Font("Segoe UI", 16, FontStyle.Bold), Location = new Point(16, 34), AutoSize = true };
        card.Controls.Add(v); parent.Controls.Add(card); return v;
    }

    List<CleanupItem> BuildCleanupItems(bool whole)
    {
        var userTemp = Environment.GetEnvironmentVariable("TEMP") ?? Path.GetTempPath();
        var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var items = new List<CleanupItem>
        {
            new("Temp người dùng", userTemp, "File tạm của tài khoản Windows", false),
            new("Windows Temp", Path.Combine(win, "Temp"), "File tạm hệ thống; file đang dùng sẽ bỏ qua", false),
            new("DirectX Shader Cache", Path.Combine(local, "D3DSCache"), "Cache đồ họa có thể được tạo lại", false),
            new("CrashDumps người dùng", Path.Combine(local, "CrashDumps"), "Báo cáo sự cố ứng dụng", false)
        };
        return items.Where(x => Directory.Exists(x.Path) && IsPathInsideC(x.Path)).ToList();
    }

    DiskScanResult ScanDriveC(List<CleanupItem> candidates, CancellationToken token, IProgress<string> progress)
    {
        var result = new DiskScanResult();
        var queue = new Stack<string>();
        queue.Push(@"C:\");
        var top = new PriorityQueue<DiskFile, long>();
        var candidateSizes = candidates.ToDictionary(x => x, _ => 0L);
        var personalRoots = new[] { Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), Environment.GetFolderPath(Environment.SpecialFolder.MyMusic), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") };
        while (queue.Count > 0)
        {
            token.ThrowIfCancellationRequested();
            var dir = queue.Pop();
            try
            {
                var di = new DirectoryInfo(dir);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                foreach (var sub in Directory.EnumerateDirectories(dir))
                {
                    try { var a = File.GetAttributes(sub); if ((a & FileAttributes.ReparsePoint) == 0) queue.Push(sub); }
                    catch { result.AccessDenied++; }
                }
                foreach (var path in Directory.EnumerateFiles(dir))
                {
                    try
                    {
                        var fi = new FileInfo(path); if (!fi.Exists) continue;
                        long size = fi.Length; result.TotalBytes += size; result.FilesScanned++;
                        foreach (var item in candidates) if (IsSameOrChild(path, item.Path)) candidateSizes[item] += size;
                        bool personal = personalRoots.Any(root => !string.IsNullOrWhiteSpace(root) && IsSameOrChild(path, root));
                        bool protectedPath = IsWindowsProtected(path);
                        if (personal) result.PersonalBytes += size;
                        else if (protectedPath) result.SystemAppBytes += size;
                        else result.OtherBytes += size;
                        string safety = personal ? "DỮ LIỆU CÁ NHÂN – KHÔNG XÓA" : protectedPath ? "WINDOWS / ỨNG DỤNG – BẢO VỆ" : "CHỈ BÁO CÁO – KIỂM TRA TRƯỚC";
                        if (size >= 100L * 1024 * 1024)
                        {
                            var item = new DiskFile(path, size, safety, personal);
                            if (top.Count < 300) top.Enqueue(item, size);
                            else if (top.TryPeek(out _, out long min) && size > min) { top.Dequeue(); top.Enqueue(item, size); }
                        }
                    }
                    catch { result.AccessDenied++; }
                }
                result.FoldersScanned++;
                if (result.FoldersScanned % 500 == 0) progress.Report($"Đang quét… {result.FoldersScanned:N0} thư mục • {result.FilesScanned:N0} file đã đọc");
            }
            catch { result.AccessDenied++; }
        }
        foreach (var item in candidates) item.SizeBytes = candidateSizes[item];
        result.SafeBytes = candidateSizes.Values.Sum();
        result.LargeFiles = top.UnorderedItems.Select(x => x.Element).ToList();
        result.ReviewBytes = Math.Max(0, result.TotalBytes - result.SafeBytes);
        return result;
    }

    bool IsSameOrChild(string path, string root)
    {
        try { var fullPath = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar); var fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar); return fullPath.Equals(fullRoot, StringComparison.OrdinalIgnoreCase) || fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase); }
        catch { return false; }
    }
    bool IsPathInsideC(string path) => IsSameOrChild(path, @"C:\");
    bool IsWindowsProtected(string path)
    {
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        var pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        var pd = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        return IsSameOrChild(path, windows) || IsSameOrChild(path, pf) || (!string.IsNullOrWhiteSpace(pf86) && IsSameOrChild(path, pf86)) || IsSameOrChild(path, pd) || path.StartsWith(@"C:\System Volume Information", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"C:\$Recycle.Bin", StringComparison.OrdinalIgnoreCase);
    }

    void CleanDiskGridSelection()
    {
        if (diskGrid == null || diskGrid.Rows.Count == 0) { MessageBox.Show("Hãy quét ổ C trước."); return; }
        var selected = diskGrid.Rows.Cast<DataGridViewRow>().Where(r => r.Tag is CleanupItem && Convert.ToBoolean(r.Cells[0].Value ?? false)).Select(r => (CleanupItem)r.Tag!).ToList();
        if (selected.Count == 0) { MessageBox.Show("Chưa chọn thư mục tạm nào để dọn. Các file lớn và dữ liệu cá nhân chỉ được phân tích, không xóa tại đây."); return; }
        string summary = string.Join("\n", selected.Select(x => $"• {x.Title}: {Fmt(x.SizeBytes)}\n  {x.Path}"));
        if (MessageBox.Show("Sẽ xóa nội dung bên trong các thư mục tạm sau (không xóa chính thư mục):\n\n" + summary + "\n\nFile đang sử dụng sẽ được bỏ qua. Bạn có chắc chắn?", "Xác nhận dọn ổ C", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
        int deleted = 0, skipped = 0;
        foreach (var item in selected)
        {
            if (!IsPathInsideC(item.Path) || !Directory.Exists(item.Path)) { skipped++; continue; }
            try
            {
                foreach (var file in Directory.EnumerateFiles(item.Path, "*", SearchOption.AllDirectories).ToList())
                {
                    try { if ((File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) { skipped++; continue; } File.SetAttributes(file, FileAttributes.Normal); File.Delete(file); deleted++; }
                    catch { skipped++; }
                }
                foreach (var dir in Directory.EnumerateDirectories(item.Path, "*", SearchOption.AllDirectories).OrderByDescending(x => x.Length).ToList())
                    try { Directory.Delete(dir, false); } catch { skipped++; }
            }
            catch { skipped++; }
        }
        MessageBox.Show($"Đã dọn xong.\nFile đã xóa: {deleted:N0}\nFile/thư mục bỏ qua: {skipped:N0}\n\nCác mục cá nhân, ứng dụng và Windows không bị xóa.", "HP PC MASTER", MessageBoxButtons.OK, MessageBoxIcon.Information);
        lastDiskScanResult = null; lastDiskScanItems = null;
        ShowCleanup(currentPage == "Dọn rác toàn máy");
    }

    void ShowRam()
    {
        content.Controls.Clear();
        LoadRamSettings();
        var r=GetRam();
        var top=Card(900,155);
        top.Controls.Add(Head("RAM SMART CENTER"));
        top.Controls.Add(new Label { Text="Giám sát bộ nhớ, phát hiện ứng dụng dùng nhiều RAM và chỉ gửi yêu cầu đóng mềm tới ứng dụng bạn đã cho phép. Không ép xóa RAM hoặc kết thúc tiến trình Windows.", Location=new Point(18,48), Size=new Size(850,36), ForeColor=muted, Font=new Font("Segoe UI",9) });
        ramUsageValue=new Label { Text=$"{r.used:0.00} / {r.total:0.00} GB  ({(r.total>0?r.used/r.total*100:0):0}%)", Location=new Point(20,88), AutoSize=true, ForeColor=navy, Font=new Font("Segoe UI",16,FontStyle.Bold) };
        top.Controls.Add(ramUsageValue);
        ramUsageBar=new ProgressBar { Location=new Point(20,121), Size=new Size(830,16), Minimum=0, Maximum=100, Value=(int)Math.Clamp(r.total>0?r.used/r.total*100:0,0,100) };
        top.Controls.Add(ramUsageBar);
        content.Controls.Add(top);

        var settings=Card(900,190); settings.Location=new Point(20,170);
        settings.Controls.Add(Head("Tự động tối ưu RAM"));
        ramAutoEnabled=new CheckBox { Text="Bật giám sát và tối ưu tự động", Checked=ramSettings.AutoEnabled, Location=new Point(20,53), AutoSize=true, ForeColor=navy, Font=new Font("Segoe UI",10,FontStyle.Bold) };
        settings.Controls.Add(ramAutoEnabled);
        settings.Controls.Add(new Label { Text="Ngưỡng RAM cao:", Location=new Point(20,91), AutoSize=true, ForeColor=muted });
        ramThreshold=new NumericUpDown { Minimum=75, Maximum=95, Increment=1, Value=Math.Clamp(ramSettings.Threshold,75,95), Location=new Point(145,87), Width=65 };
        settings.Controls.Add(ramThreshold);
        settings.Controls.Add(new Label { Text="%", Location=new Point(218,91), AutoSize=true, ForeColor=muted });
        settings.Controls.Add(new Label { Text="Chu kỳ:", Location=new Point(260,91), AutoSize=true, ForeColor=muted });
        ramInterval=new NumericUpDown { Minimum=5, Maximum=60, Increment=5, Value=Math.Clamp(ramSettings.IntervalSeconds,5,60), Location=new Point(315,87), Width=60 };
        settings.Controls.Add(ramInterval);
        settings.Controls.Add(new Label { Text="giây", Location=new Point(380,91), AutoSize=true, ForeColor=muted });
        ramLiveStatus=new Label { Text="Trạng thái: "+(ramSettings.AutoEnabled?"Đang giám sát":"Đang tắt"), Location=new Point(20,128), Size=new Size(820,25), ForeColor=ramSettings.AutoEnabled?Color.FromArgb(34,145,105):muted, Font=new Font("Segoe UI",9,FontStyle.Bold) };
        settings.Controls.Add(ramLiveStatus);
        var save=Button("Lưu & áp dụng",blue,155); save.Location=new Point(660,82); settings.Controls.Add(save);
        save.Click+=(_,_)=>{
            ramSettings.AutoEnabled=ramAutoEnabled.Checked;
            ramSettings.Threshold=(int)ramThreshold.Value;
            ramSettings.IntervalSeconds=(int)(ramInterval?.Value??10);
            SaveRamSettings();
            ConfigureRamMonitor();
            UpdateRamLiveStatus("Đã lưu cấu hình tự động tối ưu.");
        };
        content.Controls.Add(settings);

        var allow=Card(900,245); allow.Location=new Point(20,375);
        allow.Controls.Add(Head("Danh sách ứng dụng được phép đóng mềm"));
        allow.Controls.Add(new Label { Text="Chỉ chọn ứng dụng bạn nhận diện và thường không cần chạy nền. Khi vượt ngưỡng, ứng dụng chỉ gửi yêu cầu đóng bình thường; không cưỡng ép kết thúc tiến trình hệ thống.", Location=new Point(18,48), Size=new Size(850,35), ForeColor=muted, Font=new Font("Segoe UI",9) });
        ramAutoCloseList=new CheckedListBox { Location=new Point(20,91), Size=new Size(600,130), CheckOnClick=true, Font=new Font("Segoe UI",9), IntegralHeight=false };
        allow.Controls.Add(ramAutoCloseList);
        var refresh=Button("Quét ứng dụng",blue,145); refresh.Location=new Point(640,92); allow.Controls.Add(refresh);
        var manual=Button("Tối ưu ngay",Color.FromArgb(34,145,105),145); manual.Location=new Point(640,143); allow.Controls.Add(manual);
        refresh.Click+=(_,_)=>RefreshRamCandidates();
        manual.Click+=(_,_)=>RunManualRamOptimization();
        content.Controls.Add(allow);

        var tools=Card(900,155); tools.Location=new Point(20,635);
        tools.Controls.Add(Head("Công cụ hỗ trợ"));
        var processes=Button("Quản lý tiến trình",Color.FromArgb(95,110,132),175); processes.Location=new Point(20,52); processes.Click+=(_,_)=>Navigate("Ứng dụng chạy nền"); tools.Controls.Add(processes);
        var startup=Button("Ứng dụng khởi động",Color.FromArgb(95,110,132),185); startup.Location=new Point(210,52); startup.Click+=(_,_)=>Navigate("Ứng dụng khởi động"); tools.Controls.Add(startup);
        var task=Button("Task Manager",Color.FromArgb(95,110,132),145); task.Location=new Point(410,52); task.Click+=(_,_)=>StartProcessSafe("taskmgr.exe",""); tools.Controls.Add(task);
        var page=Button("Bộ nhớ ảo (Pagefile)",Color.FromArgb(95,110,132),190); page.Location=new Point(570,52); page.Click+=(_,_)=>StartProcessSafe("sysdm.cpl","");
        tools.Controls.Add(page);
        var resource=Button("Resource Monitor",Color.FromArgb(95,110,132),175); resource.Location=new Point(20,103); resource.Click+=(_,_)=>StartProcessSafe("resmon.exe",""); tools.Controls.Add(resource);
        var diagnostic=Button("Chẩn đoán RAM",Color.FromArgb(95,110,132),165); diagnostic.Location=new Point(210,103); diagnostic.Click+=(_,_)=>StartProcessSafe("mdsched.exe",""); tools.Controls.Add(diagnostic);
        content.Controls.Add(tools);

        RefreshRamCandidates();
        ConfigureRamMonitor();
    }

    void LoadRamSettings()
    {
        try {
            if(File.Exists(ramSettingsPath)) ramSettings=JsonSerializer.Deserialize<RamSettings>(File.ReadAllText(ramSettingsPath))??new RamSettings();
        } catch { ramSettings=new RamSettings(); }
    }
    void SaveRamSettings()
    {
        try {
            Directory.CreateDirectory(Path.GetDirectoryName(ramSettingsPath)!);
            if(ramAutoCloseList!=null) ramSettings.AllowedProcessNames=ramAutoCloseList.CheckedItems.Cast<string>().Select(x=>x.Split("  (PID ")[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            File.WriteAllText(ramSettingsPath,JsonSerializer.Serialize(ramSettings,new JsonSerializerOptions{WriteIndented=true}));
        } catch(Exception ex) { MessageBox.Show("Không lưu được cài đặt RAM: "+ex.Message); }
    }
    void RefreshRamCandidates()
    {
        if(ramAutoCloseList==null) return;
        var old=ramAutoCloseList.CheckedItems.Cast<string>().Select(x=>x.Split("  (PID ")[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        old.UnionWith(ramSettings.AllowedProcessNames);
        ramAutoCloseList.Items.Clear();
        var candidates=Process.GetProcesses().Select(p=>{
            long mem=0; string name=p.ProcessName; int pid=p.Id; bool protectedProcess=IsSystemProcess(name,pid);
            try { mem=p.WorkingSet64; } catch {}
            return (p,name,pid,mem,protectedProcess);
        }).Where(x=>!x.protectedProcess && x.mem>30L*1024*1024)
          .OrderByDescending(x=>x.mem).Take(50).ToList();
        foreach(var x in candidates) {
            string item=$"{x.name}  (PID {x.pid})  —  {x.mem/1024d/1024d:0} MB";
            int index=ramAutoCloseList.Items.Add(item,old.Contains(x.name));
        }
        SaveRamSettings();
        UpdateRamLiveStatus($"Đã quét {candidates.Count} ứng dụng không thuộc danh sách bảo vệ. Chọn ứng dụng để cho phép đóng mềm tự động.");
    }
    List<string> GetAllowedRamProcessNames()
    {
        if(ramAutoCloseList==null) return ramSettings.AllowedProcessNames;
        return ramAutoCloseList.CheckedItems.Cast<string>().Select(x=>x.Split("  (PID ")[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    void ConfigureRamMonitor()
    {
        ramMonitorTimer?.Stop();
        ramMonitorTimer?.Dispose();
        if(ramAutoEnabled==null || !ramAutoEnabled.Checked) {
            if(ramLiveStatus!=null) UpdateRamLiveStatus("Giám sát tự động đang tắt. Bấm Lưu & áp dụng để thay đổi.");
            return;
        }
        ramMonitorTimer=new System.Windows.Forms.Timer { Interval=Math.Clamp(ramSettings.IntervalSeconds,5,60)*1000 };
        ramMonitorTimer.Tick+=(_,_)=>CheckRamThreshold();
        ramMonitorTimer.Start();
        CheckRamThreshold();
    }
    void CheckRamThreshold()
    {
        var r=GetRam(); double percent=r.total>0?r.used/r.total*100:0;
        if(ramUsageValue!=null) ramUsageValue.Text=$"{r.used:0.00} / {r.total:0.00} GB  ({percent:0}%)";
        if(ramUsageBar!=null) ramUsageBar.Value=(int)Math.Clamp(percent,0,100);
        int threshold=ramThreshold!=null?(int)ramThreshold.Value:ramSettings.Threshold;
        if(percent>=threshold && !ramThresholdWasHigh) {
            ramThresholdWasHigh=true;
            var allowed=GetAllowedRamProcessNames();
            if(allowed.Count>0) {
                int closed=RequestGracefulClose(allowed);
                UpdateRamLiveStatus($"RAM {percent:0}% vượt ngưỡng {threshold}%. Đã gửi yêu cầu đóng mềm {closed} ứng dụng được bạn cho phép. Không ép đóng.");
            } else {
                UpdateRamLiveStatus($"RAM {percent:0}% vượt ngưỡng {threshold}%. Chưa có ứng dụng nào được cấp quyền đóng tự động; hãy kiểm tra danh sách bên dưới.");
                System.Media.SystemSounds.Exclamation.Play();
            }
        } else if(percent<threshold-5) {
            ramThresholdWasHigh=false;
            UpdateRamLiveStatus($"Đang giám sát: RAM {percent:0}% • ngưỡng cảnh báo {threshold}%.");
        }
    }
    int RequestGracefulClose(IEnumerable<string> allowedNames)
    {
        int requested=0;
        foreach(var name in allowedNames) {
            foreach(var p in Process.GetProcessesByName(name)) {
                try {
                    if(IsSystemProcess(p.ProcessName,p.Id)) continue;
                    if(p.MainWindowHandle!=IntPtr.Zero && p.CloseMainWindow()) requested++;
                } catch {}
                finally { p.Dispose(); }
            }
        }
        return requested;
    }
    void RunManualRamOptimization()
    {
        SaveRamSettings();
        var allowed=GetAllowedRamProcessNames();
        if(allowed.Count==0) { MessageBox.Show("Hãy chọn ít nhất một ứng dụng mà bạn biết rõ và không cần chạy nền.","Chưa chọn ứng dụng",MessageBoxButtons.OK,MessageBoxIcon.Information); return; }
        if(MessageBox.Show("HP PC MASTER sẽ gửi yêu cầu đóng bình thường tới các ứng dụng bạn đã chọn. Ứng dụng có thể hỏi lưu dữ liệu. Không có tiến trình nào bị cưỡng ép kết thúc.\n\nTiếp tục?","Xác nhận tối ưu RAM",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
        int count=RequestGracefulClose(allowed);
        UpdateRamLiveStatus($"Đã gửi yêu cầu đóng mềm tới {count} cửa sổ ứng dụng. Kiểm tra và lưu dữ liệu nếu ứng dụng yêu cầu.");
    }
    void UpdateRamLiveStatus(string text)
    {
        if(ramLiveStatus!=null && !ramLiveStatus.IsDisposed) ramLiveStatus.Text="Trạng thái: "+text;
    }

    protected override void OnFormClosed(FormClosedEventArgs e) { ramMonitorTimer?.Stop(); ramMonitorTimer?.Dispose(); base.OnFormClosed(e); }

    void ShowProcesses()
    {
        content.Controls.Clear();
        var intro=Card(900,85); intro.Controls.Add(Head("Tiến trình đang chạy")); intro.Controls.Add(Body("Danh sách sắp xếp theo RAM sử dụng. Nút Kết thúc chỉ hoạt động sau xác nhận. Tiến trình hệ thống quan trọng sẽ bị chặn hoặc cảnh báo."));
        content.Controls.Add(intro);
        processGrid=MakeGrid(new[]{"Ứng dụng / tiến trình","PID","RAM (MB)","Phân loại","Thao tác"});
        processGrid.Dock=DockStyle.Top; processGrid.Height=430; processGrid.Columns[0].FillWeight=115; processGrid.Columns[1].FillWeight=55; processGrid.Columns[2].FillWeight=75; processGrid.Columns[3].FillWeight=130; processGrid.Columns[4].FillWeight=80; content.Controls.Add(processGrid);
        var refresh=Button("Làm mới",blue,120); refresh.Location=new Point(20,515); refresh.Click+=(_,_)=>LoadProcesses(); content.Controls.Add(refresh);
        LoadProcesses();
    }

    DataGridView MakeGrid(string[] headers)
    {
        var g=new DataGridView { BackgroundColor=Color.FromArgb(10, 25, 56), BorderStyle=BorderStyle.None, AllowUserToAddRows=false, AllowUserToDeleteRows=false, ReadOnly=true, RowHeadersVisible=false, AutoSizeColumnsMode=DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode=DataGridViewAutoSizeRowsMode.AllCells, SelectionMode=DataGridViewSelectionMode.FullRowSelect, EnableHeadersVisualStyles=false, Font=new Font("Segoe UI",9), Dock=DockStyle.Top, ColumnHeadersHeightSizeMode=DataGridViewColumnHeadersHeightSizeMode.AutoSize, ScrollBars=ScrollBars.Both };
        g.ColumnHeadersDefaultCellStyle.BackColor=Color.FromArgb(15, 49, 91); g.ColumnHeadersDefaultCellStyle.ForeColor=Color.FromArgb(225, 242, 255); g.ColumnHeadersDefaultCellStyle.Font=new Font("Segoe UI",9,FontStyle.Bold); g.RowTemplate.Height=38; g.DefaultCellStyle.WrapMode=DataGridViewTriState.True; g.DefaultCellStyle.BackColor=Color.FromArgb(10,25,56); g.DefaultCellStyle.ForeColor=Color.FromArgb(215,232,250); g.DefaultCellStyle.SelectionBackColor=Color.FromArgb(0,95,150); g.DefaultCellStyle.SelectionForeColor=Color.White; g.AlternatingRowsDefaultCellStyle.BackColor=Color.FromArgb(12,32,68); g.RowTemplate.MinimumHeight=42; g.DefaultCellStyle.Padding=new Padding(4);
        foreach(var h in headers) g.Columns.Add(h,h);
        return g;
    }

    void LoadProcesses()
    {
        processGrid.Rows.Clear();
        var ps=Process.GetProcesses().Select(p=> { long mem=0; try{mem=p.WorkingSet64;}catch{} return (p,mem); }).OrderByDescending(x=>x.mem).Take(100).ToList();
        foreach(var x in ps) {
            string name=x.p.ProcessName; bool risky=IsSystemProcess(name,x.p.Id);
            int row=processGrid.Rows.Add(name,x.p.Id,(x.mem/1024d/1024d).ToString("N1"),risky?"Hệ thống / cần thận trọng":"Ứng dụng / tiến trình");
            processGrid.Rows[row].Tag=x.p.Id;
            if(risky) processGrid.Rows[row].DefaultCellStyle.ForeColor=Color.FromArgb(255,145,130);
            var btn=new DataGridViewButtonCell { Value=risky?"Được bảo vệ":"Kết thúc" }; processGrid.Rows[row].Cells[4]=btn;
        }
        processGrid.CellClick -= ProcessGridCellClick; processGrid.CellClick += ProcessGridCellClick;
    }
    void ProcessGridCellClick(object? s, DataGridViewCellEventArgs e)
    {
        if(e.RowIndex<0 || e.ColumnIndex!=4) return;
        int pid=(int)processGrid.Rows[e.RowIndex].Tag;
        string name=processGrid.Rows[e.RowIndex].Cells[0].Value?.ToString()??"";
        if(IsSystemProcess(name,pid)) { MessageBox.Show("Đây có thể là tiến trình hệ thống hoặc thành phần quan trọng. HP PC MASTER không cho kết thúc mục này.","Cảnh báo hệ thống",MessageBoxButtons.OK,MessageBoxIcon.Warning); return; }
        if(MessageBox.Show($"Kết thúc tiến trình {name} (PID {pid})?\nDữ liệu chưa lưu trong ứng dụng có thể mất.","Xác nhận",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes) return;
        try { Process.GetProcessById(pid).Kill(); MessageBox.Show("Đã gửi lệnh kết thúc tiến trình."); } catch(Exception ex) { MessageBox.Show("Không thể kết thúc: "+ex.Message); }
        LoadProcesses();
    }
    bool IsSystemProcess(string name,int pid)
    {
        string[] protectedNames={"system","registry","smss","csrss","wininit","services","lsass","winlogon","svchost","fontdrvhost","dwm","explorer","spoolsv","audiodg","sihost","runtimebroker","taskhostw","securityhealthservice","msmpeng","searchindexer"};
        if(pid<=4 || protectedNames.Contains(name,StringComparer.OrdinalIgnoreCase)) return true;
        try { var p=Process.GetProcessById(pid); string path=p.MainModule?.FileName??""; return path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows),StringComparison.OrdinalIgnoreCase); } catch { return true; }
    }

    void ShowStartup()
    {
        content.Controls.Clear();
        var intro=Card(Math.Max(900, content.ClientSize.Width-40),100); intro.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right; intro.Controls.Add(Head("Quản lý ứng dụng tự khởi động")); intro.Controls.Add(Body("Bật/tắt mục Run trong Registry và thư mục Startup của tài khoản hiện tại. Các mục có tên giống thành phần Windows hoặc đường dẫn hệ thống được cảnh báo và không cho tắt trực tiếp."));
        content.Controls.Add(intro);
        var toolbar = new FlowLayoutPanel { Dock=DockStyle.Top, Height=54, WrapContents=false, BackColor=bg, Padding=new Padding(0,6,0,4) };
        var refresh=Button("LÀM MỚI DANH SÁCH",blue,190); toolbar.Controls.Add(refresh); content.Controls.Add(toolbar);
        startupGrid=MakeGrid(new[]{"Tên","Lệnh khởi chạy","Nguồn","Cảnh báo","Trạng thái","Thao tác"});
        startupGrid.Dock=DockStyle.Top; startupGrid.Height=430; startupGrid.Columns[0].FillWeight=90; startupGrid.Columns[1].FillWeight=250; startupGrid.Columns[2].FillWeight=85; startupGrid.Columns[3].FillWeight=75; startupGrid.Columns[4].FillWeight=75; startupGrid.Columns[5].FillWeight=65; startupGrid.Columns[1].DefaultCellStyle.WrapMode=DataGridViewTriState.True; startupGrid.Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right; content.Controls.Add(startupGrid);
        refresh.Click+=(_,_)=>LoadStartup();
        LoadStartup();
    }

    record StartupEntry(string Name,string Command,string Source,string ValueName,bool Disabled,bool Risk);
    List<StartupEntry> startupEntries=new();
    void LoadStartup()
    {
        startupGrid.Rows.Clear(); startupEntries.Clear();
        ReadRunKey(Registry.CurrentUser,@"Software\Microsoft\Windows\CurrentVersion\Run","HKCU Run",false);
        ReadRunKey(Registry.LocalMachine,@"Software\Microsoft\Windows\CurrentVersion\Run","HKLM Run",false);
        ReadRunKey(Registry.CurrentUser,@"Software\HPPCMaster\DisabledStartup","HKCU Run",true);
        string folder=Environment.GetFolderPath(Environment.SpecialFolder.Startup);
        if(Directory.Exists(folder)) foreach(var f in Directory.GetFiles(folder)) startupEntries.Add(new(Path.GetFileNameWithoutExtension(f),f,"Startup folder",f,false,IsRiskyStartup(f)));
        foreach(var e in startupEntries) {
            int i=startupGrid.Rows.Add(e.Name,e.Command,e.Source,e.Risk?"CẢNH BÁO":"—",e.Disabled?"Đã tắt":"Đang bật",e.Disabled?"Bật lại":"Tắt");
            startupGrid.Rows[i].Tag=e;
            if(e.Risk) startupGrid.Rows[i].DefaultCellStyle.ForeColor=Color.FromArgb(255,145,130);
        }
        startupGrid.CellClick-=StartupCellClick; startupGrid.CellClick+=StartupCellClick;
    }
    void ReadRunKey(RegistryKey root,string path,string source,bool disabled)
    {
        try {
            using var key=root.OpenSubKey(path,false);
            if(key==null) return;
            foreach(string n in key.GetValueNames()) {
                string cmd=key.GetValue(n)?.ToString()??"";
                startupEntries.Add(new(n,cmd,source,n,disabled,IsRiskyStartup(n+" "+cmd)));
            }
        } catch {}
    }
    bool IsRiskyStartup(string s)
    {
        string x=s.ToLowerInvariant();
        return new[]{"windows","microsoft","defender","securityhealth","intel","amd","nvidia","realtek","synaptics","touchpad","audio","driver","system32"}.Any(x.Contains);
    }
    void StartupCellClick(object? s,DataGridViewCellEventArgs e)
    {
        if(e.RowIndex<0 || e.ColumnIndex!=5) return;
        var item=(StartupEntry)startupGrid.Rows[e.RowIndex].Tag!;
        if(item.Risk) { MessageBox.Show("Mục này có dấu hiệu liên quan Windows, bảo mật hoặc driver. Hãy giữ nguyên nếu bạn không chắc chắn.","Cảnh báo ứng dụng hệ thống",MessageBoxButtons.OK,MessageBoxIcon.Warning); return; }
        if(item.Source=="Startup folder") {
            MessageBox.Show("Để tránh di chuyển nhầm shortcut, mục Startup folder được hiển thị nhưng không chỉnh sửa tại phiên bản này. Dùng Task Manager > Startup apps để quản lý.","Hướng dẫn"); return;
        }
        bool disable=!item.Disabled;
        string prompt=disable?"Tắt mục tự khởi động này? Ứng dụng vẫn có thể được mở thủ công.":"Bật lại mục tự khởi động này?";
        if(MessageBox.Show(prompt,"Xác nhận",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes) return;
        try {
            string live=@"Software\Microsoft\Windows\CurrentVersion\Run";
            string off=@"Software\HPPCMaster\DisabledStartup";
            RegistryKey root=item.Source=="HKLM Run"?Registry.LocalMachine:Registry.CurrentUser;
            if(disable) {
                using var src=root.OpenSubKey(live,false);
                object? val=src?.GetValue(item.ValueName);
                if(val==null) throw new Exception("Không tìm thấy mục gốc.");
                using var dst=root.CreateSubKey(off,true); dst.SetValue(item.ValueName,val,RegistryValueKind.String);
                using var del=root.OpenSubKey(live,true); del?.DeleteValue(item.ValueName,false);
            } else {
                using var src=root.OpenSubKey(off,false);
                object? val=src?.GetValue(item.ValueName);
                if(val==null) throw new Exception("Không tìm thấy bản sao để khôi phục.");
                using var dst=root.CreateSubKey(live,true); dst.SetValue(item.ValueName,val,RegistryValueKind.String);
                using var del=root.OpenSubKey(off,true); del?.DeleteValue(item.ValueName,false);
            }
            LoadStartup();
        } catch(Exception ex) { MessageBox.Show("Không thể thay đổi. Có thể cần chạy ứng dụng bằng quyền quản trị.\n"+ex.Message); }
    }


    void ShowDiskAnalyzer()
    {
        content.Controls.Clear();
        var page = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = bg, Padding = new Padding(4) };
        content.Controls.Add(page);
        var intro = Card(940, 104); intro.Dock = DockStyle.Top;
        intro.Controls.Add(Head("PHÂN TÍCH CHUYÊN SÂU Ổ C"));
        intro.Controls.Add(Body("Ưu tiên quét hồ sơ người dùng trước: Desktop, Downloads, Documents, Pictures, Videos và AppData. Báo cáo dung lượng theo thư mục/loại file; chỉ xóa trực tiếp mục được xác định an toàn."));
        page.Controls.Add(intro);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 94, WrapContents = true, AutoScroll = true, BackColor = bg, Padding = new Padding(0, 8, 0, 4) };
        var scan = Button("QUÉT HỒ SƠ NGƯỜI DÙNG", blue, 220);
        var appScan = Button("QUÉT ỨNG DỤNG / APPDATA", Color.FromArgb(0, 160, 180), 225);
        var delete = Button("XÓA MỤC ĐÃ CHỌN", Color.FromArgb(205, 65, 82), 180);
        var move = Button("CHUYỂN DỮ LIỆU C → Ổ KHÁC", Color.FromArgb(24, 156, 119), 235);
        actions.Controls.AddRange(new Control[] { scan, appScan, delete, move }); page.Controls.Add(actions);

        var status = new Label { Text = "Chưa quét. Chọn quét hồ sơ người dùng hoặc AppData/cache.", Dock = DockStyle.Top, Height = 38, ForeColor = Color.FromArgb(220, 238, 255), Font = new Font("Segoe UI", 9, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
        page.Controls.Add(status);
        var grid = new DataGridView { Dock = DockStyle.Top, Height = 430, BackgroundColor = Color.FromArgb(10,25,56), BorderStyle = BorderStyle.None, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect, EnableHeadersVisualStyles = false, Font = new Font("Segoe UI", 9), ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize, ScrollBars = ScrollBars.Both };
        grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(13,64,112); grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        grid.DefaultCellStyle.BackColor = Color.FromArgb(10,25,56); grid.DefaultCellStyle.ForeColor = Color.FromArgb(215,232,250); grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0,95,150); grid.DefaultCellStyle.SelectionForeColor = Color.White;
        grid.Columns.Add(new DataGridViewCheckBoxColumn { Name="Pick", HeaderText="Chọn", FillWeight=34 });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name="Path", HeaderText="Thư mục / tệp", FillWeight=260, ReadOnly=true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name="Size", HeaderText="Dung lượng", FillWeight=62, ReadOnly=true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name="Type", HeaderText="Loại", FillWeight=48, ReadOnly=true });
        grid.Columns.Add(new DataGridViewTextBoxColumn { Name="Advice", HeaderText="Phân loại", FillWeight=100, ReadOnly=true });
        grid.Columns.Add(new DataGridViewButtonColumn { Name="DeleteOne", HeaderText="Thao tác", Text="XÓA", UseColumnTextForButtonValue=true, FillWeight=48 });
        page.Controls.Add(grid);

        var footer = new Label { Dock=DockStyle.Top, Height=54, ForeColor=muted, Text="Lưu ý: tài liệu, ảnh, video, file tải về và dữ liệu ứng dụng không được tự coi là rác. Chỉ các file trong thư mục TEMP/cache đã nhận diện mới có nút xóa hoạt động.", AutoSize=false };
        page.Controls.Add(footer);
        var results = new List<(string Path, long Bytes, string Type, bool Safe, string Advice)>();
        void AddRows(IEnumerable<(string Path,long Bytes,string Type,bool Safe,string Advice)> rows)
        {
            results = rows.OrderByDescending(x=>x.Bytes).ToList(); grid.Rows.Clear();
            foreach (var x in results)
            {
                int i=grid.Rows.Add(false,x.Path,Fmt(x.Bytes),string.IsNullOrWhiteSpace(x.Type)?"(không rõ)":x.Type,x.Advice,"XÓA");
                grid.Rows[i].Tag=x; grid.Rows[i].Cells[5].ReadOnly=!x.Safe;
                if(x.Safe) grid.Rows[i].DefaultCellStyle.BackColor=Color.FromArgb(10,58,62);
                else grid.Rows[i].DefaultCellStyle.BackColor=Color.FromArgb(39,35,70);
            }
            status.Text=$"Đã tìm thấy {results.Count:N0} mục • Tổng dung lượng trong danh sách: {Fmt(results.Sum(x=>x.Bytes))} • Mục xóa an toàn: {results.Count(x=>x.Safe)}";
        }
        async Task ScanRoots(bool includeCache)
        {
            scan.Enabled=appScan.Enabled=false; Cursor=Cursors.WaitCursor; status.Text="Đang quét hồ sơ người dùng…"; grid.Rows.Clear();
            try
            {
                var roots=new List<string>{Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),Environment.GetFolderPath(Environment.SpecialFolder.MyMusic),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),"Downloads")};
                string local=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if(includeCache) { roots.Add(Path.Combine(local,"Temp")); roots.Add(Path.Combine(local,"Microsoft","Windows","INetCache")); roots.Add(Path.Combine(local,"Microsoft","Windows","Explorer")); }
                roots=roots.Where(x=>!string.IsNullOrWhiteSpace(x)&&Directory.Exists(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var appRoots=includeCache?new[]{local,Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86)}.Where(x=>!string.IsNullOrWhiteSpace(x)&&Directory.Exists(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList():new List<string>();
                var found=await Task.Run(()=>{
                    var list=new List<(string Path,long Bytes,string Type,bool Safe,string Advice)>();
                    if(includeCache) foreach(var appRoot in appRoots) {
                        try { foreach(var dir in Directory.GetDirectories(appRoot)) { try { var di=new DirectoryInfo(dir); if((di.Attributes&FileAttributes.ReparsePoint)!=0)continue; long size=SafeDirectorySize(dir); list.Add((dir,size,"(thư mục)",false,"DỮ LIỆU ỨNG DỤNG – xem xét / gỡ bằng trình gỡ cài đặt")); } catch{} } } catch{}
                    }
                    foreach(var root in roots){
                        try { foreach(var f in Directory.EnumerateFiles(root,"*",SearchOption.AllDirectories)) {
                            try { var fi=new FileInfo(f); if(!fi.Exists)continue; string full=fi.FullName; bool safe=includeCache && (IsSameOrChild(full,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp")) || IsSameOrChild(full,Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","Windows","INetCache")));
                                list.Add((full,fi.Length,fi.Extension,safe,safe?"TEMP/CACHE – có thể xóa":"DỮ LIỆU NGƯỜI DÙNG – kiểm tra trước"));
                            } catch{} }
                        } catch{} }
                    return list.OrderByDescending(x=>x.Bytes).Take(1500).ToList();
                });
                AddRows(found);
            }
            catch(Exception ex){status.Text="Quét lỗi: "+ex.Message;}
            finally{Cursor=Cursors.Default;scan.Enabled=appScan.Enabled=true;}
        }
        scan.Click+=async(_,_)=>await ScanRoots(false);
        appScan.Click+=async(_,_)=>await ScanRoots(true);
        grid.CellContentClick+=(_,e)=>{
            if(e.RowIndex<0||e.ColumnIndex!=grid.Columns["DeleteOne"].Index)return;
            if(grid.Rows[e.RowIndex].Tag is not ValueTuple<string,long,string,bool,string> item || !item.Item4){MessageBox.Show("Mục này là dữ liệu người dùng hoặc chưa được xác định an toàn. Không thể xóa trực tiếp.","Được bảo vệ");return;}
            DeleteSafeFile(item.Item1, status);
            if(File.Exists(item.Item1)){status.Text="Không thể xóa file (có thể đang được sử dụng hoặc thiếu quyền).";} else {grid.Rows.RemoveAt(e.RowIndex);status.Text="Đã xóa file cache được chọn.";}
        };
        delete.Click+=(_,_)=>{
            var selected=grid.Rows.Cast<DataGridViewRow>().Where(r=>Convert.ToBoolean(r.Cells[0].Value??false)).ToList();
            if(selected.Count==0){MessageBox.Show("Hãy tích chọn các mục trước. Chỉ mục TEMP/cache an toàn mới được xóa.");return;}
            var safe=selected.Where(r=>r.Tag is ValueTuple<string,long,string,bool,string> t && t.Item4).ToList();
            if(safe.Count==0){MessageBox.Show("Các mục đã chọn là dữ liệu cá nhân hoặc chưa đủ điều kiện xóa.");return;}
            if(MessageBox.Show($"Xóa {safe.Count} file TEMP/cache đã chọn? Các file đang dùng sẽ được bỏ qua.","Xác nhận xóa",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
            int ok=0,skip=0; foreach(var r in safe){var t=((string,long,string,bool,string))r.Tag!; if(DeleteSafeFile(t.Item1,null))ok++;else skip++;}
            status.Text=$"Đã xóa {ok} file • Bỏ qua {skip} file."; foreach(var r in safe)if(r.Index>=0)grid.Rows.Remove(r);
        };
        move.Click+=async(_,_)=>await MoveUserDataToAnotherDrive(status);
    }

    bool DeleteSafeFile(string path, Label? statusLabel)
    {
        try
        {
            string temp=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Temp");
            string cache=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Microsoft","Windows","INetCache");
            if(!IsSameOrChild(path,temp)&&!IsSameOrChild(path,cache))return false;
            if(!File.Exists(path))return true;
            File.SetAttributes(path,FileAttributes.Normal); File.Delete(path); return !File.Exists(path);
        }
        catch { return false; }
    }

    async Task MoveUserDataToAnotherDrive(Label status)
    {
        string profile=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        using var sourcePicker=new FolderBrowserDialog{Description="Chọn thư mục dữ liệu cá nhân trên ổ C cần chuyển (Desktop, Documents, Downloads, Pictures hoặc Videos).",ShowNewFolderButton=false};
        if(sourcePicker.ShowDialog(this)!=DialogResult.OK)return;
        string source=Path.GetFullPath(sourcePicker.SelectedPath);
        string[] allowed={Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),Environment.GetFolderPath(Environment.SpecialFolder.MyPictures),Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),Path.Combine(profile,"Downloads")};
        if(!allowed.Any(x=>!string.IsNullOrWhiteSpace(x)&&IsSameOrChild(source,x)) || IsSameOrChild(source,Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)) || IsSameOrChild(source,Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))
        { MessageBox.Show("Chỉ cho phép chuyển thư mục dữ liệu cá nhân. Không chuyển AppData, Windows hoặc thư mục cài đặt ứng dụng vì có thể làm hỏng chương trình."); return; }
        using var destPicker=new FolderBrowserDialog{Description="Chọn thư mục đích trên ổ khác (D:, E:...).",ShowNewFolderButton=true};
        if(destPicker.ShowDialog(this)!=DialogResult.OK)return;
        string destRoot=Path.GetFullPath(destPicker.SelectedPath); string srcRoot=Path.GetPathRoot(source)??"C:\\"; string dstRoot=Path.GetPathRoot(destRoot)??"";
        if(string.Equals(srcRoot,dstRoot,StringComparison.OrdinalIgnoreCase)){MessageBox.Show("Ổ đích phải khác ổ nguồn C:. ");return;}
        string destination=Path.Combine(destRoot,Path.GetFileName(source)); if(IsSameOrChild(destination,source)||IsSameOrChild(source,destination)){MessageBox.Show("Thư mục đích không hợp lệ.");return;}
        try
        {
            if(ContainsReparsePoint(source)){MessageBox.Show("Thư mục có liên kết/junction. Để tránh di chuyển nhầm dữ liệu ngoài thư mục, HP PC MASTER từ chối thao tác này.");return;}
            long bytes=await Task.Run(()=>DirectorySize(source)); var drive=new DriveInfo(dstRoot); if(drive.AvailableFreeSpace<bytes*1.1){MessageBox.Show("Ổ đích không đủ dung lượng trống (cần dư tối thiểu 10%).");return;}
            if(Directory.Exists(destination)){MessageBox.Show("Thư mục đích đã tồn tại. Hãy chọn thư mục đích khác để tránh ghi đè.");return;}
            if(MessageBox.Show($"Sao chép dữ liệu trước khi xóa bản gốc?\n\nNguồn: {source}\nĐích: {destination}\nDung lượng: {Fmt(bytes)}\n\nSau khi sao chép sẽ kiểm tra số file và tổng dung lượng. Bản gốc chỉ bị xóa nếu bạn xác nhận lần nữa.","Xác nhận chuyển dữ liệu",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
            status.Text="Đang sao chép dữ liệu…"; await Task.Run(()=>CopyDirectorySafe(source,destination));
            var verify=await Task.Run(()=> (Bytes:DirectorySize(destination), SourceFiles:SafeDirectoryFileCount(source), DestFiles:SafeDirectoryFileCount(destination))); long copied=verify.Bytes; int sourceFiles=verify.SourceFiles; int destFiles=verify.DestFiles;
            if(bytes!=copied||sourceFiles!=destFiles){MessageBox.Show("Kiểm tra bản sao chưa khớp. Giữ nguyên dữ liệu gốc; không xóa nguồn.");status.Text="Sao chép chưa xác minh – bản gốc được giữ lại.";return;}
            if(MessageBox.Show($"Đã xác minh bản sao: {Fmt(copied)}, {destFiles:N0} file. Bạn có muốn xóa thư mục nguồn để giải phóng ổ C không?", "Xác nhận lần cuối",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)==DialogResult.Yes){Directory.Delete(source,true);status.Text=$"Đã chuyển dữ liệu sang {dstRoot} và xóa bản gốc.";} else status.Text="Đã sao chép và xác minh; bản gốc vẫn được giữ lại.";
        }
        catch(Exception ex){status.Text="Không thể chuyển dữ liệu: "+ex.Message;MessageBox.Show("Không hoàn tất chuyển dữ liệu. Bản gốc không được tự ý xóa.\n"+ex.Message);}
    }

    long DirectorySize(string path) => SafeDirectorySize(path);
    long SafeDirectorySize(string path)
    {
        long total=0; var pending=new Stack<string>(); pending.Push(path);
        while(pending.Count>0){string current=pending.Pop();try{foreach(string f in Directory.GetFiles(current))try{total+=new FileInfo(f).Length;}catch{} foreach(string d in Directory.GetDirectories(current)){try{var di=new DirectoryInfo(d);if((di.Attributes&FileAttributes.ReparsePoint)==0)pending.Push(d);}catch{}}}catch{}}
        return total;
    }
    int SafeDirectoryFileCount(string path)
    {
        int count=0; var pending=new Stack<string>(); pending.Push(path); while(pending.Count>0){var current=pending.Pop();try{count+=Directory.GetFiles(current).Length;foreach(var d in Directory.GetDirectories(current)){try{var di=new DirectoryInfo(d);if((di.Attributes&FileAttributes.ReparsePoint)==0)pending.Push(d);}catch{}}}catch{}} return count;
    }
    bool ContainsReparsePoint(string path)
    {
        var pending=new Stack<string>();pending.Push(path);while(pending.Count>0){var current=pending.Pop();try{foreach(var d in Directory.GetDirectories(current)){var di=new DirectoryInfo(d);if((di.Attributes&FileAttributes.ReparsePoint)!=0)return true;pending.Push(d);}foreach(var f in Directory.GetFiles(current))if((File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0)return true;}catch{}}return false;
    }
    void CopyDirectorySafe(string source,string destination)
    {
        Directory.CreateDirectory(destination);
        foreach(string file in Directory.GetFiles(source)){string target=Path.Combine(destination,Path.GetFileName(file));File.Copy(file,target,false);}
        foreach(string dir in Directory.GetDirectories(source)){var di=new DirectoryInfo(dir);if((di.Attributes&FileAttributes.ReparsePoint)!=0)continue;CopyDirectorySafe(dir,Path.Combine(destination,di.Name));}
    }

    void ShowDriveHealth()
    {
        content.Controls.Clear();
        var d=new DriveInfo("C");
        var intro=Card(900,130); intro.Controls.Add(Head("Thông tin ổ C"));
        intro.Controls.Add(Body($"Tổng dung lượng: {d.TotalSize/1024d/1024/1024:0.0} GB\nCòn trống: {d.AvailableFreeSpace/1024d/1024/1024:0.0} GB\nĐã sử dụng: {(d.TotalSize-d.AvailableFreeSpace)/1024d/1024/1024:0.0} GB\nDung lượng trống không đồng nghĩa với sức khỏe phần cứng SSD."));
        content.Controls.Add(intro);
        var info=Card(900,120); info.Location=new Point(20,145); info.Controls.Add(Head("Tình trạng phần cứng"));
        info.Controls.Add(Body("Windows có thể cung cấp dự đoán tình trạng ổ đĩa nếu firmware/driver hỗ trợ. Kết quả có thể không khả dụng trên một số SSD."));
        content.Controls.Add(info);
        var check=Button("Kiểm tra trạng thái ổ đĩa",blue,220); check.Location=new Point(20,285); content.Controls.Add(check);
        var trim=Button("Tối ưu TRIM cho SSD",Color.FromArgb(34,145,105),200); trim.Location=new Point(255,285); content.Controls.Add(trim);
        var open=Button("Mở Optimize Drives",Color.FromArgb(95,110,132),190); open.Location=new Point(470,285); open.Click+=(_,_)=>OpenUri("dfrgui"); content.Controls.Add(open);
        check.Click+=(_,_)=>{
            string output=RunPowerShell("Get-PhysicalDisk | Select-Object FriendlyName,MediaType,HealthStatus,OperationalStatus,Size | Format-Table -AutoSize");
            MessageBox.Show(string.IsNullOrWhiteSpace(output)?"Windows không trả về thông tin ổ vật lý; driver/thiết bị có thể không hỗ trợ.":output,"Thông tin ổ đĩa");
        };
        trim.Click+=(_,_)=>{
            if(MessageBox.Show("Gửi lệnh ReTrim cho ổ C nếu thiết bị hỗ trợ. Không xóa tệp cá nhân. Tiếp tục?","Xác nhận TRIM",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            string output=RunPowerShell("Optimize-Volume -DriveLetter C -ReTrim -Verbose");
            MessageBox.Show(string.IsNullOrWhiteSpace(output)?"Đã gửi lệnh TRIM. Kiểm tra Optimize Drives nếu cần xác nhận.":output,"Kết quả TRIM");
        };
    }

    void ShowRepairTools()
    {
        content.Controls.Clear();
        var intro=Card(900,112); intro.Controls.Add(Head("Bảo trì và sửa lỗi Windows"));
        intro.Controls.Add(Body("Dùng công cụ chính chủ của Microsoft. Cắm sạc, đóng ứng dụng và sao lưu dữ liệu quan trọng. SFC/DISM có thể mất nhiều thời gian; không tắt máy giữa chừng."));
        content.Controls.Add(intro);
        var restore=Button("Tạo điểm khôi phục",blue,190); restore.Location=new Point(20,145); content.Controls.Add(restore);
        var sfc=Button("SFC – kiểm tra file hệ thống",Color.FromArgb(34,145,105),245); sfc.Location=new Point(225,145); content.Controls.Add(sfc);
        var dism=Button("DISM – sửa Windows Image",Color.FromArgb(34,145,105),225); dism.Location=new Point(485,145); content.Controls.Add(dism);
        var dns=Button("Làm mới DNS",Color.FromArgb(95,110,132),150); dns.Location=new Point(725,145); content.Controls.Add(dns);
        var text=Card(900,220); text.Location=new Point(20,205); text.Controls.Add(Head("Trình tự khuyến nghị"));
        text.Controls.Add(Body("1. Tạo điểm khôi phục nếu System Protection đã bật.\n2. Chạy DISM /Online /Cleanup-Image /RestoreHealth.\n3. Chạy sfc /scannow.\n4. Khởi động lại nếu Windows yêu cầu.\n5. Chỉ làm mới DNS khi gặp lỗi mạng; thao tác này không tăng RAM."));
        content.Controls.Add(text);
        restore.Click+=(_,_)=>{
            if(MessageBox.Show("Thử tạo điểm khôi phục Windows. Yêu cầu System Protection đã bật và có thể cần quyền quản trị. Tiếp tục?","Tạo điểm khôi phục",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
            string output=RunPowerShell("Checkpoint-Computer -Description 'HP PC MASTER before maintenance' -RestorePointType 'MODIFY_SETTINGS'");
            MessageBox.Show(string.IsNullOrWhiteSpace(output)?"Đã gửi yêu cầu. Windows có thể từ chối nếu System Protection tắt hoặc giới hạn tần suất.":output,"Điểm khôi phục");
        };
        sfc.Click+=(_,_)=>RunElevatedConsole("sfc.exe","/scannow","SFC sẽ mở cửa sổ quản trị. Không tắt máy khi đang chạy.");
        dism.Click+=(_,_)=>RunElevatedConsole("dism.exe","/Online /Cleanup-Image /RestoreHealth","DISM sẽ mở cửa sổ quản trị, có thể tải/sửa thành phần Windows và mất khá lâu.");
        dns.Click+=(_,_)=>{
            if(MessageBox.Show("Xóa bộ nhớ đệm DNS cục bộ. Tiếp tục?","Làm mới DNS",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;
            try { Process.Start(new ProcessStartInfo("ipconfig.exe","/flushdns"){UseShellExecute=true,Verb="runas"}); } catch(Exception ex){MessageBox.Show(ex.Message);}
        };
    }

    void ShowPerformance()
    {
        content.Controls.Clear();
        var intro=Card(900,92); intro.Controls.Add(Head("Theo dõi hiệu năng"));
        intro.Controls.Add(Body("Bấm Làm mới để cập nhật CPU/RAM/ổ C. Không giám sát nền liên tục để tiết kiệm tài nguyên trên máy RAM 4GB."));
        content.Controls.Add(intro);
        var cpu=NewMetricCard("CPU"); var ram=NewMetricCard("RAM"); var disk=NewMetricCard("Ổ C");
        cpu.Location=new Point(20,115); ram.Location=new Point(295,115); disk.Location=new Point(570,115);
        content.Controls.Add(cpu); content.Controls.Add(ram); content.Controls.Add(disk);
        var refresh=Button("Làm mới chỉ số",blue,180); refresh.Location=new Point(20,260); content.Controls.Add(refresh);
        var task=Button("Mở Task Manager",Color.FromArgb(95,110,132),180); task.Location=new Point(215,260); task.Click+=(_,_)=>StartProcessSafe("taskmgr.exe",""); content.Controls.Add(task);
        Action update=()=>{
            var m=GetRam(); var d=new DriveInfo("C"); double cp=GetCpuLoad();
            cpu.Controls["value"].Text=cp<0?"N/A":cp.ToString("0")+"%";
            ram.Controls["value"].Text=$"{(m.total>0?m.used/m.total*100:0):0}%";
            disk.Controls["value"].Text=$"{(d.TotalSize>0?(d.TotalSize-d.AvailableFreeSpace)/(double)d.TotalSize*100:0):0}%";
            cpu.Controls["sub"].Text="Mức sử dụng bộ xử lý";
            ram.Controls["sub"].Text=$"{m.used:0.00} / {m.total:0.00} GB";
            disk.Controls["sub"].Text=$"{d.AvailableFreeSpace/1024d/1024/1024:0.0} GB còn trống";
        };
        refresh.Click+=(_,_)=>update(); update();
    }

    Panel NewMetricCard(string name)
    {
        var c=Card(250,125);
        c.Controls.Add(new Label{Text=name,Location=new Point(16,12),AutoSize=true,ForeColor=muted});
        c.Controls.Add(new Label{Name="value",Text="—",Location=new Point(16,40),AutoSize=true,ForeColor=navy,Font=new Font("Segoe UI",22,FontStyle.Bold)});
        c.Controls.Add(new Label{Name="sub",Text="Chưa cập nhật",Location=new Point(16,88),AutoSize=true,ForeColor=muted});
        return c;
    }
    double GetCpuLoad()
    {
        try { using var q=new System.Diagnostics.PerformanceCounter("Processor","% Processor Time","_Total"); q.NextValue(); System.Threading.Thread.Sleep(300); return q.NextValue(); }
        catch { return -1; }
    }
    string RunPowerShell(string command)
    {
        try {
            var psi=new ProcessStartInfo("powershell.exe","-NoProfile -ExecutionPolicy Bypass -Command \""+command.Replace("\"","\\\"")+"\""){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
            using var proc=Process.Start(psi); if(proc==null)return "Không khởi chạy được PowerShell.";
            string output=proc.StandardOutput.ReadToEnd(); string error=proc.StandardError.ReadToEnd(); proc.WaitForExit(20000);
            return string.IsNullOrWhiteSpace(output)?error:output;
        } catch(Exception ex){return ex.Message;}
    }
    void RunElevatedConsole(string file,string args,string warning)
    {
        if(MessageBox.Show(warning+"\n\nTiếp tục?","Xác nhận bảo trì",MessageBoxButtons.YesNo,MessageBoxIcon.Warning)!=DialogResult.Yes)return;
        try { Process.Start(new ProcessStartInfo(file,args){UseShellExecute=true,Verb="runas"}); } catch(Exception ex){MessageBox.Show("Không thể chạy công cụ: "+ex.Message);}
    }
    void StartProcessSafe(string file,string args)
    {
        try { Process.Start(new ProcessStartInfo(file,args){UseShellExecute=true}); } catch(Exception ex){MessageBox.Show(ex.Message);}
    }

    void ShowHelp()
    {
        content.Controls.Clear();
        string text="HƯỚNG DẪN SỬ DỤNG\n\n"+
        "1. DỌN DẸP Ổ C: quét toàn bộ file/thư mục có thể truy cập, xem nhóm file lớn và vị trí chiếm dung lượng. Chỉ thư mục Temp/cache được đánh dấu có thể dọn; dữ liệu cá nhân, Windows và ứng dụng chỉ được báo cáo/bảo vệ.\n\n"+
        "2. DỌN RÁC TOÀN MÁY: gồm thư mục Temp tài khoản, Windows Temp và một số cache/báo cáo có thể tạo lại. Các mục tùy chọn được bỏ chọn mặc định.\n\n"+
        "3. THÙNG RÁC: xóa vĩnh viễn. Chỉ dùng sau khi kiểm tra nội dung Thùng rác.\n\n"+
        "4. TỐI ƯU RAM SMART CENTER: bật giám sát, đặt ngưỡng RAM 75–95%, chọn chu kỳ 5–60 giây và đánh dấu các ứng dụng bạn cho phép đóng mềm. Khi vượt ngưỡng, app chỉ gửi yêu cầu đóng bình thường tới cửa sổ ứng dụng đã chọn; không cưỡng ép Kill, không đụng tiến trình Windows. Tự động giám sát chỉ chạy khi trang Tối ưu RAM đang mở.\n\n"+
        "5. ỨNG DỤNG CHẠY NỀN: danh sách tiến trình đang chạy; tiến trình hệ thống được cảnh báo/bảo vệ. Không kết thúc tiến trình nếu không biết chức năng.\n\n"+
        "6. ỨNG DỤNG KHỞI ĐỘNG: tắt mục Run sẽ không gỡ cài đặt ứng dụng; có thể bật lại trong HP PC MASTER. Một số ứng dụng có cơ chế tự khởi động riêng.\n\n"+
        "7. PHÂN TÍCH DUNG LƯỢNG: quét thư mục người dùng để tìm tệp lớn. Chỉ xem báo cáo, không tự xóa.\n\n"+
        "8. SỨC KHỎE SSD: xem dung lượng, truy vấn HealthStatus nếu driver hỗ trợ và chạy ReTrim cho SSD.\n\n"+
        "9. SỬA LỖI WINDOWS: tạo điểm khôi phục nếu Windows cho phép, chạy SFC/DISM trong cửa sổ quản trị, làm mới DNS khi cần.\n\n"+
        "10. THEO DÕI HIỆU NĂNG: cập nhật CPU/RAM/ổ C theo yêu cầu, không giám sát nền liên tục.\n\n"+
        "AN TOÀN: không xóa Downloads, Desktop, Documents, Pictures, Videos, Windows.old hoặc WinSxS thủ công. Không tắt Defender, Windows Update, dịch vụ, driver, âm thanh, touchpad hay Pagefile.\n\n"+
        "GIỚI HẠN: công cụ không tự động tăng RAM vật lý. Với máy 4GB, nâng lên 8GB nếu máy hỗ trợ là cải thiện đáng kể nhất.";
        var c=Card(900,590); c.Controls.Add(new Label{Text=text,Location=new Point(18,18),Size=new Size(840,540),ForeColor=navy,Font=new Font("Segoe UI",10)}); content.Controls.Add(c);
    }

    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Auto)]
    struct MEMORYSTATUSEX
    {
        public uint dwLength, dwMemoryLoad;
        public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile;
        public ulong ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
    }
    [DllImport("kernel32.dll", CharSet=CharSet.Auto, SetLastError=true)]
    static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX lpBuffer);
    (double used,double total) GetRam()
    {
        try {
            var m=new MEMORYSTATUSEX { dwLength=(uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
            if(!GlobalMemoryStatusEx(ref m)) return (0,0);
            double total=m.ullTotalPhys/1024d/1024/1024;
            double avail=m.ullAvailPhys/1024d/1024/1024;
            return (total-avail,total);
        } catch { return (0,0); }
    }
    long FolderSize(string path)
    {
        long sum=0; try { if(Directory.Exists(path)) foreach(var f in Directory.EnumerateFiles(path,"*",SearchOption.AllDirectories)) try{sum+=new FileInfo(f).Length;}catch{} }catch{} return sum;
    }
    string Fmt(long b) => b < 1024L*1024 ? $"{b/1024d:0} KB" : b < 1024L*1024*1024 ? $"{b/1024d/1024:0.00} MB" : $"{b/1024d/1024/1024:0.00} GB";
    void OpenUri(string uri) { try { Process.Start(new ProcessStartInfo(uri){UseShellExecute=true}); } catch(Exception ex){MessageBox.Show(ex.Message);} }
}

sealed class DiskScanResult { public long TotalBytes, SafeBytes, ReviewBytes, PersonalBytes, SystemAppBytes, OtherBytes; public long FilesScanned, FoldersScanned, AccessDenied; public List<DiskFile> LargeFiles = new(); }
sealed record DiskFile(string Path, long SizeBytes, string Safety, bool IsPersonal);

sealed class CleanupItem
{
    public string Title,Path,Description; public bool DefaultSelected; public long SizeBytes; public CheckBox? CheckBox;
    public CleanupItem(string title,string path,string description,bool selected){Title=title;Path=path;Description=description;DefaultSelected=selected;}
}

public sealed class RoundButton : Button
{
    public int Radius {get;set;}=14;
    public Color FillColor {get;set;}=Color.RoyalBlue;
    public RoundButton(){FlatStyle=FlatStyle.Flat; FlatAppearance.BorderSize=0; BackColor=Color.Transparent; UseVisualStyleBackColor=false;}
    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.SmoothingMode=SmoothingMode.AntiAlias;
        var r=ClientRectangle; r.Width--; r.Height--;
        using var path=Rounded(r,Radius);
        using var brush=new SolidBrush(Enabled?FillColor:Color.LightGray);
        e.Graphics.FillPath(brush,path);
        TextRenderer.DrawText(e.Graphics,Text,Font,r,ForeColor,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.EndEllipsis);
    }
    GraphicsPath Rounded(Rectangle r,int radius)
    {
        int d=radius*2; var p=new GraphicsPath();
        p.AddArc(r.X,r.Y,d,d,180,90); p.AddArc(r.Right-d,r.Y,d,d,270,90);
        p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90); p.AddArc(r.X,r.Bottom-d,d,d,90,90); p.CloseFigure(); return p;
    }
}
