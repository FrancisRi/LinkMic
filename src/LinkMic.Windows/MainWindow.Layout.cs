using LinkMic.Core;

namespace LinkMic.Windows;

public sealed partial class MainWindow
{
    private enum PaintRole { Sidebar, Card, Muted, PairingCode, Accent }

    private readonly ListBox Navigation = new() { Name = "Navigation", BorderStyle = BorderStyle.None, IntegralHeight = false, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 42 };
    private readonly Panel pageHost = new() { AutoScroll = true, Padding = new Padding(22, 0, 22, 8) };
    private readonly Control?[] pages = new Control?[4];
    private readonly Label PageTitle = LabelFor("", "PageTitle");
    private readonly Label pageSubtitle = Secondary("");
    private readonly Label StateBadge = LabelFor("●  未连接");
    private readonly Label StatusText = LabelFor("准备就绪。请在手机端打开 LinkMic。", "StatusText");
    private readonly Button StartButton = ActionButton("开始接收", "StartButton", 112);
    private readonly Button StopButton = ActionButton("断开", "StopButton", 76);
    private readonly RadioButton BluetoothMode = new() { Text = "蓝牙", AutoSize = true, Checked = true, Margin = new Padding(0, 3, 22, 3) };
    private readonly RadioButton WifiMode = new() { Name = "WifiMode", Text = "Wi-Fi", AutoSize = true };
    private readonly TableLayoutPanel BluetoothPanel = Stack();
    private readonly TableLayoutPanel WifiPanel = Stack();
    private readonly ComboBox Devices = Choice("已配对的手机", "Display");
    private readonly TextBox BluetoothAddress = new() { AccessibleName = "手机蓝牙地址", PlaceholderText = "例如 AA:BB:CC:DD:EE:FF" };
    private readonly TextBox LocalAddresses = new() { ReadOnly = true, AccessibleName = "电脑局域网地址" };
    private readonly TextBox PairCode = new() { Name = "PairCode", ReadOnly = true, TextAlign = HorizontalAlignment.Center, AccessibleName = "六位配对码", Tag = PaintRole.PairingCode };
    private readonly Button RegenerateCodeButton = ActionButton("更换配对码", "RegenerateCodeButton");
    private readonly ComboBox Outputs = Choice("音频输出设备", "Name", "Outputs");
    private readonly Button OutputsRefreshButton = ActionButton("刷新", "OutputsRefreshButton");
    private readonly Label OutputHint = Secondary("", "OutputHint");
    private readonly TrackBar Gain = new() { Minimum = 0, Maximum = 20, Value = 10, TickStyle = TickStyle.None, AutoSize = false, Height = 32, AccessibleName = "输入音量增益" };
    private readonly CheckBox Muted = new() { Name = "Muted", Text = "静音", AutoSize = true };
    private readonly CheckBox NoiseReduction = new() { Name = "NoiseReduction", Text = "RNNoise 背景降噪", AutoSize = true };
    private readonly Label NoiseReductionHint = Secondary("");
    private readonly ProgressBar Meter = new() { Maximum = 100, Height = 7, AccessibleName = "输入音量电平" };
    private readonly Label AudioStats = Secondary("48 kHz · 单声道 · 等待音频", "AudioStats");
    private Label? pairedDevicesInfo;
    private TextBox? logText;
    private ComboBox? themeChoice;
    private Button? forgetDevicesButton;
    private Font titleFont = null!, sectionFont = null!, codeFont = null!;
    private Icon? appIcon;
    private Bitmap? logo;

    private static readonly string[] PageTitles = ["连接与音频", "使用指南", "运行日志", "设置"];
    private static readonly string[] PageSubtitles =
    [
        "通过蓝牙或 Wi-Fi，让手机成为电脑的麦克风。",
        "从连接手机，到在会议软件中使用。",
        "查看最近的连接状态与设备信息。",
        "个性化 LinkMic 的外观。"
    ];

    private void InitializeLayout()
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "LinkMic";
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1080, 800);
        MinimumSize = new Size(805, 570);
        titleFont = new Font(Font.FontFamily, 22, FontStyle.Bold);
        sectionFont = new Font(Font.FontFamily, 12, FontStyle.Bold);
        codeFont = new Font("Consolas", 25, FontStyle.Bold);
        using (var iconStream = typeof(MainWindow).Assembly.GetManifestResourceStream("LinkMic.AppIcon")!)
        {
            appIcon = new Icon(iconStream, new Size(48, 48));
            Icon = appIcon;
            logo = appIcon.ToBitmap();
        }

        var root = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Fill, Margin = Padding.Empty };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 188));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.Controls.Add(BuildSidebar(), 0, 0);
        root.Controls.Add(BuildMainPanel(), 1, 0);
        Controls.Add(root);
        ResumeLayout(true);
    }

    private Control BuildSidebar()
    {
        var sidebar = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, Margin = Padding.Empty, Padding = new Padding(12, 18, 12, 14),
            ColumnCount = 1, RowCount = 3, Tag = PaintRole.Sidebar
        };
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        var picture = new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Size = new Size(36, 36), Margin = new Padding(0, 0, 8, 0) };
        var brand = Stack(new Label { Text = "LinkMic", Font = sectionFont, AutoSize = true }, Secondary("手机麦克风"));
        sidebar.Controls.Add(Row(picture, brand), 0, 0);

        Navigation.AccessibleName = "页面导航";
        Navigation.Items.AddRange(PageTitles);
        Navigation.DrawItem += DrawNavigation;
        Navigation.Dock = DockStyle.Fill;
        Navigation.Margin = new Padding(0, 16, 0, 6);
        sidebar.Controls.Add(Navigation, 0, 1);
        sidebar.Controls.Add(Secondary($"LinkMic {typeof(MainWindow).Assembly.GetName().Version!.ToString(3)}"), 0, 2);
        return sidebar;
    }

    private Control BuildMainPanel()
    {
        var main = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, Dock = DockStyle.Fill, Margin = Padding.Empty };
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        main.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        main.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        PageTitle.Font = titleFont;
        StateBadge.Padding = new Padding(8, 5, 8, 5);
        var header = Split(Stack(PageTitle, pageSubtitle), StateBadge);
        header.Padding = new Padding(20, 18, 20, 8);
        main.Controls.Add(header, 0, 0);

        pageHost.Dock = DockStyle.Fill;
        pageHost.Margin = Padding.Empty;
        main.Controls.Add(pageHost, 0, 1);

        StartButton.Tag = PaintRole.Accent;
        StartButton.Click += StartClicked;
        StartButton.EnabledChanged += (_, _) => ApplyButtonPalette(StartButton, appearance?.Colors ?? UiPalette.Light);
        StopButton.Enabled = false;
        StopButton.Click += (_, _) => receiver?.RequestStop();
        StatusText.Anchor = AnchorStyles.Left | AnchorStyles.Right;
        StatusText.Tag = PaintRole.Muted;
        var footer = Split(StatusText, Row(StopButton, StartButton));
        footer.Padding = new Padding(20, 8, 20, 8);
        main.Controls.Add(footer, 0, 2);
        return main;
    }

    private void Navigate()
    {
        int index = Navigation.SelectedIndex;
        if (index < 0) return;
        pageHost.SuspendLayout();
        try
        {
            if (pages[index] is null)
            {
                var page = index switch
                {
                    1 => BuildGuidePage(),
                    2 => BuildLogsPage(),
                    3 => BuildSettingsPage(),
                    _ => BuildConnectPage()
                };
                pages[index] = page;
                pageHost.Controls.Add(page);
            }
            for (int i = 0; i < pages.Length; i++)
                if (pages[i] is { } page) page.Visible = i == index;
            pageHost.AutoScrollPosition = Point.Empty;
        }
        finally { pageHost.ResumeLayout(true); }
        PageTitle.Text = PageTitles[index];
        pageSubtitle.Text = PageSubtitles[index];
        UpdateAudioStatsVisibility();
        if (index == 3) RefreshPairingState();
        appearance.Apply();
    }

    private Control BuildConnectPage()
    {
        WifiMode.CheckedChanged += ModeChanged;
        var refreshBluetooth = ActionButton("刷新");
        refreshBluetooth.Click += RefreshBluetooth;
        Devices.SelectedIndexChanged += (_, _) =>
        {
            if (Devices.SelectedItem is PairedPhone phone) BluetoothAddress.Text = phone.Address;
        };
        var addressDetails = ActionButton("手动输入蓝牙地址");
        var addressField = Stack(BluetoothAddress);
        addressField.Visible = false;
        addressDetails.Click += (_, _) => addressField.Visible = !addressField.Visible;
        Rows(BluetoothPanel, Secondary("已配对的手机"), Split(Devices, refreshBluetooth), Row(addressDetails), addressField);
        Rows(WifiPanel, Secondary("本机局域网地址"), LocalAddresses, Secondary("在手机输入此地址，接收端口为 42791。"));
        WifiPanel.Visible = false;

        var connection = Card(Section("连接方式"), Row(BluetoothMode, WifiMode), BluetoothPanel, WifiPanel);
        PairCode.Font = codeFont;
        RegenerateCodeButton.Click += (_, _) => { if (receiver is null) PairCode.Text = Pairing.NewCode(); };
        var pairing = Card(Section("首次配对"), Secondary("新手机首次连接时输入此码"),
            PairCode, RegenerateCodeButton, Secondary("已配对设备下次免输码"));
        var top = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top, Margin = Padding.Empty };
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 67));
        top.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33));
        connection.Dock = pairing.Dock = DockStyle.Fill;
        connection.Margin = new Padding(0, 0, 10, 10);
        pairing.Margin = new Padding(0, 0, 0, 10);
        top.Controls.Add(connection, 0, 0);
        top.Controls.Add(pairing, 1, 0);

        var drivers = ActionButton("驱动文件");
        drivers.Click += OpenDriverFiles;
        OutputsRefreshButton.Click += (_, _) => RefreshOutputDevices();
        Outputs.SelectedIndexChanged += (_, _) =>
        {
            if (Outputs.SelectedItem is OutputDevice output) OutputHint.Text = output.Hint;
        };
        var output = Card(Split(Section("麦克风输出"), drivers), Secondary("选择接收手机声音的音频设备"),
            Split(Outputs, OutputsRefreshButton), OutputHint);

        Gain.ValueChanged += (_, _) => { if (receiver is not null) receiver.Gain = Gain.Value / 10d; };
        Muted.CheckedChanged += (_, _) => { if (receiver is not null) receiver.Muted = Muted.Checked; };
        Meter.Width = 120;
        Meter.Margin = new Padding(3, 10, 12, 0);
        var sound = Card(Split(Section("输入音量"), Muted), Gain, Row(NoiseReduction),
            NoiseReductionHint, Row(Meter, AudioStats));
        return Stack(top, output, sound);
    }

    private Control BuildGuidePage()
    {
        var drivers = ActionButton("打开驱动文件夹");
        drivers.Click += OpenDriverFiles;
        return Stack(
            Card(Section("通过蓝牙连接"), LabelFor("1. 在 Windows 蓝牙设置中与手机完成配对。\n2. 手机 LinkMic 选择蓝牙，首次连接输入配对码，点击开始。\n3. 电脑刷新设备、选择手机，点击开始接收。\n已配对设备再次连接时无需输入配对码。")),
            Card(Section("通过 Wi-Fi 连接"), LabelFor("电脑与手机连接同一网络。电脑先选择 Wi-Fi 并开始接收。手机填写电脑地址，首次连接输入配对码，再点击开始。首次连接可能需要允许 Windows 防火墙的专用网络访问。")),
            Card(Section("在会议软件中使用"), LabelFor("1. 点击“驱动文件”，单独解压 VB-CABLE 原版 ZIP。\n2. 阅读 readme.txt，以管理员身份运行 VBCABLE_Setup_x64.exe，点击 Install Driver，再重启电脑。\n3. LinkMic 选择 CABLE Input，会议或录音软件选择 CABLE Output。普通扬声器用于监听。"),
                Row(drivers), Secondary("VB-CABLE 由 VB-Audio 提供，是 donationware。原版包单独安装，保留原名及许可。")));
    }

    private Control BuildLogsPage()
    {
        logText = new TextBox
        {
            Text = sessionLog, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Height = 385, AccessibleName = "运行日志"
        };
        return Card(Secondary("连接状态和设备错误会显示在这里，日志不保存音频或配对码。"), logText);
    }

    private Control BuildSettingsPage()
    {
        themeChoice = Choice("界面主题");
        themeChoice.Items.AddRange(["跟随 Windows", "浅色", "深色"]);
        themeChoice.SelectedIndex = ThemeIndex(appearance.Preference);
        themeChoice.SelectedIndexChanged += (_, _) =>
        {
            string preference = themeChoice.SelectedIndex switch { 1 => "Light", 2 => "Dark", _ => "System" };
            if (preference != appearance.Preference) SetAppearance(preference);
        };
        pairedDevicesInfo = Secondary("");
        forgetDevicesButton = ActionButton("忘记已配对设备", "ForgetDevicesButton");
        forgetDevicesButton.Enabled = receiver is null;
        forgetDevicesButton.Click += ForgetDevices;
        return Stack(
            Card(Section("应用主题"), Secondary("选择浅色、深色，或跟随 Windows"), themeChoice),
            Card(Section("已配对设备"), pairedDevicesInfo, Row(forgetDevicesButton)),
            Card(Section("关于 LinkMic"), LabelFor($"Windows {typeof(MainWindow).Assembly.GetName().Version!.ToString(3)} · Android 0.2.5"),
                Secondary("VB-CABLE 由 VB-Audio 提供：vb-audio.com/Cable/ · shop.vb-audio.com")));
    }

    private void DrawNavigation(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0) return;
        var colors = appearance?.Colors ?? UiPalette.Light;
        bool selected = (e.State & DrawItemState.Selected) != 0;
        using var fill = new SolidBrush(selected ? colors.Selected : colors.Sidebar);
        e.Graphics.FillRectangle(fill, e.Bounds);
        if (selected)
        {
            using var marker = new SolidBrush(colors.Accent);
            e.Graphics.FillRectangle(marker, e.Bounds.Left, e.Bounds.Top + 7, 3, e.Bounds.Height - 14);
        }
        var textBounds = Rectangle.FromLTRB(e.Bounds.Left + 13, e.Bounds.Top, e.Bounds.Right - 5, e.Bounds.Bottom);
        Color foreground = selected ? colors.SelectedText : colors.Text;
        TextRenderer.DrawText(e.Graphics, PageTitles[e.Index], Navigation.Font, textBounds, foreground,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        e.DrawFocusRectangle();
    }

    internal void PaintTheme(UiPalette colors)
    {
        ApplyPalette(this, colors, colors.Canvas);
        ApplyStatusBadge();
        Navigation.Invalidate();
    }

    private void ApplyStatusBadge()
    {
        var colors = appearance?.Colors ?? UiPalette.Light;
        StateBadge.BackColor = connected ? colors.Selected : colors.Sidebar;
        StateBadge.ForeColor = connected ? colors.SelectedText : colors.Muted;
    }

    private static void ApplyPalette(Control control, UiPalette colors, Color background)
    {
        control.BackColor = control.Tag switch
        {
            PaintRole.Sidebar => colors.Sidebar,
            PaintRole.Card => colors.Surface,
            PaintRole.PairingCode => colors.Input,
            _ when control is TextBox or ComboBox => colors.Input,
            _ => background
        };
        control.ForeColor = control.Tag is PaintRole.Muted ? colors.Muted : colors.Text;
        if (control is Button button) ApplyButtonPalette(button, colors);
        foreach (Control child in control.Controls) ApplyPalette(child, colors, control.BackColor);
    }

    private static void ApplyButtonPalette(Button button, UiPalette colors)
    {
        bool primary = button.Tag is PaintRole.Accent && button.Enabled;
        button.BackColor = primary ? colors.Accent : colors.Input;
        button.ForeColor = primary ? colors.AccentText : colors.Text;
        button.FlatAppearance.BorderColor = primary ? colors.Accent : colors.Border;
        button.FlatAppearance.MouseOverBackColor = primary ? colors.Accent : colors.Selected;
    }

    private Label Section(string title) => new() { Text = title, Font = sectionFont, AutoSize = true, Margin = new Padding(3, 3, 3, 7) };

    private static Label LabelFor(string text, string name = "") => new() { Text = text, Name = name, AutoSize = true };

    private static Label Secondary(string text, string name = "") => new() { Text = text, Name = name, AutoSize = true, Tag = PaintRole.Muted };

    private static Button ActionButton(string text, string name = "", int minimumWidth = 0) => new()
    {
        Text = text, Name = name, AutoSize = true, UseVisualStyleBackColor = false,
        FlatStyle = FlatStyle.Flat, MinimumSize = new Size(minimumWidth, 30), Padding = new Padding(7, 2, 7, 2)
    };

    private static ComboBox Choice(string label, string member = "", string name = "") => new()
    {
        AccessibleName = label, Name = name, DropDownStyle = ComboBoxStyle.DropDownList, DisplayMember = member, FlatStyle = FlatStyle.Flat
    };

    private static TableLayoutPanel Stack(params Control[] items)
    {
        var stack = new TableLayoutPanel
        {
            ColumnCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top, Margin = Padding.Empty
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Rows(stack, items);
        return stack;
    }

    private static void Rows(TableLayoutPanel stack, params Control[] items)
    {
        foreach (var item in items)
        {
            item.Dock = DockStyle.Top;
            stack.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            stack.Controls.Add(item, 0, stack.RowCount++);
        }
    }

    private static TableLayoutPanel Card(params Control[] items)
    {
        var card = Stack(items);
        card.Tag = PaintRole.Card;
        card.Padding = new Padding(13);
        card.Margin = new Padding(0, 0, 0, 10);
        return card;
    }

    private static FlowLayoutPanel Row(params Control[] items)
    {
        var row = new FlowLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false,
            Margin = Padding.Empty, Dock = DockStyle.Top
        };
        row.Controls.AddRange(items);
        return row;
    }

    private static TableLayoutPanel Split(Control left, Control right)
    {
        var row = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 1, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            Dock = DockStyle.Top, Margin = Padding.Empty
        };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        row.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        left.Dock = DockStyle.Top;
        right.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        row.Controls.Add(left, 0, 0);
        row.Controls.Add(right, 1, 0);
        return row;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (!disposing) return;
        titleFont?.Dispose();
        sectionFont?.Dispose();
        codeFont?.Dispose();
        logo?.Dispose();
        appIcon?.Dispose();
    }
}
