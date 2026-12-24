using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using LinkMic.Core;

namespace LinkMic.Windows;

public sealed partial class MainWindow : Form
{
    private readonly Func<Receiver> receiverFactory;
    private readonly ThemeController appearance;
    private Receiver? receiver;
    private Task? running;
    private bool closeRequested;
    private volatile bool showAudioStats;
    private long displayedSeconds = -1;
    private string sessionLog = "";
    private bool connected;

    public MainWindow() : this(() => new Receiver()) { }

    internal MainWindow(Func<Receiver> receiverFactory)
    {
        this.receiverFactory = receiverFactory;
        InitializeLayout();
        appearance = new ThemeController(this);
        Navigation.SelectedIndexChanged += (_, _) => Navigate();
        Navigation.SelectedIndex = 0;
        PairCode.Text = Pairing.NewCode();
        RefreshOutputDevices();

        NoiseReduction.Enabled = RnNoiseProcessor.IsAvailable(out string libraryError);
        NoiseReduction.Checked = NoiseReduction.Enabled && NoiseReductionSettings.Load();
        UpdateNoiseReductionHint();
        if (!NoiseReduction.Enabled) Diagnostics.Write("rnnoise-unavailable", new InvalidOperationException(libraryError));
        NoiseReduction.CheckedChanged += NoiseReductionChanged;
    }

    internal ThemeController Appearance => appearance;
    internal Task SessionCompletion => running ?? Task.CompletedTask;
    internal bool SessionActive => receiver is not null;

    internal T FindControl<T>(string name) where T : Control =>
        Controls.Find(name, true).OfType<T>().Single();

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var workArea = Screen.FromControl(this).WorkingArea;
        MinimumSize = new Size(Math.Min(MinimumSize.Width, workArea.Width), Math.Min(MinimumSize.Height, workArea.Height));
        Size = new Size(Math.Min(Width, workArea.Width), Math.Min(Height, workArea.Height));
        appearance.Apply();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        UpdateAudioStatsVisibility();
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        if (message.Msg is 0x001A or 0x031A) appearance?.Apply();
    }

    private void UpdateAudioStatsVisibility() =>
        showAudioStats = Navigation?.SelectedIndex == 0 && WindowState != FormWindowState.Minimized;

    internal void SetAppearance(string preference, bool persist = true)
    {
        appearance.SetPreference(preference, persist);
        if (themeChoice is not null)
            themeChoice.SelectedIndex = ThemeIndex(appearance.Preference);
    }

    private static int ThemeIndex(string preference) => preference == "Light" ? 1 : preference == "Dark" ? 2 : 0;

    private void UpdateNoiseReductionHint() => NoiseReductionHint.Text = !NoiseReduction.Enabled
        ? "降噪组件不可用，请使用完整 Windows 更新包。"
        : NoiseReduction.Checked ? "开启 · 抑制背景噪声，可随时关闭。" : "关闭 · 保留原始声音，可在连接时切换。";

    private void NoiseReductionChanged(object? sender, EventArgs e)
    {
        if (receiver is not null) receiver.NoiseReductionEnabled = NoiseReduction.Checked;
        UpdateNoiseReductionHint();
        try { NoiseReductionSettings.Save(NoiseReduction.Checked); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Diagnostics.Write("audio-settings-save", error);
            Log("降噪开关已生效，但偏好未能保存。");
        }
    }

    private void RefreshPairingState()
    {
        if (pairedDevicesInfo is null) return;
        try { pairedDevicesInfo.Text = $"已记住 {DeviceTrustStore.Count} 台手机；下次连接自动校验身份。"; }
        catch (Exception error)
        {
            pairedDevicesInfo.Text = "配对记录不可读取，可忘记设备后重新配对。";
            Diagnostics.Write("device-trust-read", error);
        }
    }

    private void ForgetDevices(object? sender, EventArgs e)
    {
        if (receiver is not null) return;
        var result = MessageBox.Show(this, "忘记后，这些手机下次连接需要重新输入配对码。", "忘记已配对设备",
            MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (result != DialogResult.OK) return;
        try
        {
            DeviceTrustStore.ForgetAll();
            PairCode.Text = Pairing.NewCode();
            RefreshPairingState();
            SetStatus("已忘记设备，下次连接请重新配对。");
        }
        catch (Exception error)
        {
            Diagnostics.Write("device-trust-reset", error);
            SetStatus("无法忘记设备：" + error.Message);
        }
    }

    private void RefreshOutputDevices()
    {
        if (receiver is not null) return;
        try
        {
            var previous = Outputs.SelectedItem as OutputDevice;
            var devices = WaveOutput.Devices();
            Outputs.DataSource = devices;
            Outputs.SelectedItem = devices.FirstOrDefault(output => previous is not null &&
                output.Id == previous.Id && output.DeviceName == previous.DeviceName && output.Driver == previous.Driver) ?? devices[0];
            if (!devices.Any(output => output.Cable))
                OutputHint.Text = "会议麦克风需要 VB-CABLE：点击“驱动文件”查看安装说明，安装重启后刷新设备。";
        }
        catch (Exception error)
        {
            Diagnostics.Write("audio-device-refresh", error);
            Log(error.Message);
        }
    }

    private void OpenDriverFiles(object? sender, EventArgs e)
    {
        string path = Path.Combine(AppContext.BaseDirectory, "drivers", "vb-cable");
        if (!Directory.Exists(path))
        {
            Navigation.SelectedIndex = 1;
            SetStatus("请使用完整 Windows ZIP，VB-CABLE 官方地址为 https://vb-audio.com/Cable/");
            return;
        }
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true }); }
        catch (Exception error)
        {
            Diagnostics.Write("driver-folder", error);
            SetStatus("无法打开驱动文件夹：" + error.Message);
        }
    }

    private void ModeChanged(object? sender, EventArgs e)
    {
        bool wifi = WifiMode.Checked;
        WifiPanel.Visible = wifi;
        BluetoothPanel.Visible = !wifi;
        if (wifi) RefreshLocalAddresses();
    }

    private void RefreshLocalAddresses()
    {
        try
        {
            var addresses = NetworkInterface.GetAllNetworkInterfaces()
                .Where(adapter => adapter.OperationalStatus == OperationalStatus.Up)
                .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
                .Select(entry => entry.Address)
                .Where(address => address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
                .Distinct().ToArray();
            LocalAddresses.Text = addresses.Length == 0
                ? "未找到局域网 IPv4 地址，请检查网络连接。"
                : string.Join(" / ", addresses.Select(address => address.ToString()));
        }
        catch (NetworkInformationException error)
        {
            LocalAddresses.Text = "无法读取局域网地址，请检查网络连接。";
            Diagnostics.Write("wifi-address-refresh", error);
        }
    }

    private async void RefreshBluetooth(object? sender, EventArgs e)
    {
        if (sender is not Button button) return;
        button.Enabled = false;
        try
        {
            var devices = await Task.Run(Receiver.PairedDevices);
            if (IsDisposed) return;
            Devices.DataSource = devices;
            Devices.SelectedIndex = devices.Count == 0 ? -1 : 0;
            Log("已刷新配对设备。");
        }
        catch (Exception error)
        {
            if (!IsDisposed) SetStatus("蓝牙不可用：" + error.Message);
        }
        finally { if (!IsDisposed) button.Enabled = true; }
    }

    private async void StartClicked(object? sender, EventArgs e)
    {
        if (receiver is not null || closeRequested) return;
        running = ReceiveAsync();
        await running;
    }

    private async Task ReceiveAsync()
    {
        if (Outputs.SelectedItem is not OutputDevice output) { SetStatus("请选择音频输出设备。"); return; }
        bool wifi = WifiMode.Checked;
        string address = BluetoothAddress.Text;
        if (!wifi && address.Replace(":", "").Replace("-", "").Length != 12)
        {
            SetStatus("请先选择已配对手机或填写蓝牙地址。");
            return;
        }
        if (wifi) RefreshLocalAddresses();

        var current = receiverFactory();
        receiver = current;
        current.Gain = Gain.Value / 10d;
        current.Muted = Muted.Checked;
        current.NoiseReductionEnabled = NoiseReduction.Enabled && NoiseReduction.Checked;
        var ui = SynchronizationContext.Current ?? throw new InvalidOperationException("The UI dispatcher is unavailable.");

        current.AudioProcessingError += message => ui.Post(_ =>
        {
            if (receiver != current) return;
            NoiseReduction.Checked = false;
            NoiseReductionHint.Text = message;
            Log(message);
        }, null);
        current.Status += message => ui.Post(_ =>
        {
            if (receiver != current) return;
            SetStatus(message);
            if (connected) RefreshPairingState();
        }, null);
        current.Stats += stats =>
        {
            if (!showAudioStats) return;
            ui.Post(_ =>
            {
                if (receiver != current || !showAudioStats) return;
                Meter.Value = (int)Math.Round(stats.Level * Meter.Maximum);
                long seconds = (long)stats.ConnectedFor.TotalSeconds;
                if (seconds == displayedSeconds) return;
                displayedSeconds = seconds;
                AudioStats.Text = $"已连接 {seconds / 3600:00}:{seconds / 60 % 60:00}:{seconds % 60:00} · 48 kHz";
            }, null);
        };

        displayedSeconds = -1;
        AudioStats.Text = "48 kHz · 单声道 · 等待连接";
        SetBusy(true);
        OutputHint.Text = output.Hint;
        string code = PairCode.Text;
        try { await Task.Run(() => current.RunAsync(wifi, address, code, output)); SetStatus("已断开连接。"); }
        catch (Exception) when (current.IsStopping) { SetStatus("已断开连接。"); }
        catch (OperationCanceledException error)
        {
            Diagnostics.Write("session-timeout", error);
            SetStatus("连接超时。");
        }
        catch (Exception error)
        {
            Diagnostics.Write("session-error", error);
            SetStatus("连接结束：" + error.Message);
        }
        finally
        {
            current.Dispose();
            receiver = null;
            SetBusy(false);
            Meter.Value = 0;
        }
    }

    private void SetBusy(bool busy)
    {
        StartButton.Enabled = Outputs.Enabled = OutputsRefreshButton.Enabled = !busy;
        BluetoothMode.Enabled = WifiMode.Enabled = PairCode.Enabled = RegenerateCodeButton.Enabled = !busy;
        if (forgetDevicesButton is not null) forgetDevicesButton.Enabled = !busy;
        StopButton.Enabled = busy;
        if (!busy) SetBadge(false, "●  未连接");
    }

    private void SetBadge(bool isConnected, string text)
    {
        connected = isConnected;
        StateBadge.Text = text;
        ApplyStatusBadge();
    }

    private void SetStatus(string message)
    {
        StatusText.Text = message;
        bool isConnected = message.StartsWith("已连接", StringComparison.Ordinal);
        SetBadge(isConnected, isConnected ? "●  已连接" : receiver is null ? "●  未连接" : "●  会话中");
        Log(message);
    }

    private void Log(string message)
    {
        if (sessionLog.Length > 16000) sessionLog = sessionLog[^8000..];
        sessionLog += $"{DateTime.Now:HH:mm:ss}  {message}{Environment.NewLine}";
        if (logText is null) return;
        logText.Text = sessionLog;
        logText.SelectionStart = logText.TextLength;
        logText.ScrollToCaret();
    }

    protected override async void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.Cancel || running is null || running.IsCompleted) return;
        e.Cancel = true;
        if (closeRequested) return;
        closeRequested = true;
        receiver?.RequestStop();
        try { await running; }
        finally { BeginInvoke(Close); }
    }
}
