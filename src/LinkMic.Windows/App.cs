using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace LinkMic.Windows;

internal static class App
{
    [STAThread]
    public static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();
        bool runCheck = args.Length >= 2 && ErrorFile(args[0]) is not null;
        Application.SetUnhandledExceptionMode(runCheck ? UnhandledExceptionMode.CatchException : UnhandledExceptionMode.ThrowException);
        Application.ThreadException += (_, error) => Diagnostics.Write("dispatcher-unhandled", error.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, error) => Diagnostics.Write("process-unhandled", error.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, error) => Diagnostics.Write("task-unobserved", error.Exception);

        if (!runCheck)
        {
            using var window = new MainWindow();
            Application.Run(window);
            return 0;
        }

        using var context = new ApplicationContext();
        using var dispatcher = new Control();
        _ = dispatcher.Handle;
        int exitCode = 1;
        dispatcher.BeginInvoke(async () =>
        {
            try { exitCode = await RunCheckAsync(args[0], args[1], args.ElementAtOrDefault(2)); }
            finally { context.ExitThread(); }
        });
        Application.Run(context);
        return exitCode;
    }

    private static string? ErrorFile(string command) => command switch
    {
        "--rnnoise-check" => "rnnoise-error.txt",
        "--pairing-store-check" => "device-trust-store-error.txt",
        "--output-check" => "output-routing-error.txt",
        "--disconnect-check" => "disconnect-error.txt",
        "--integration-check" => "windows-receiver-error.txt",
        "--theme-check" => "theme-error.txt",
        "--rnnoise-availability" or "--audio-devices" or "--bluetooth-check" or "--render-preview" => "",
        _ => null
    };

    private static async Task<int> RunCheckAsync(string command, string path, string? mode)
    {
        MainWindow? window = null;
        int exitCode = 0;
        try
        {
            switch (command)
            {
                case "--rnnoise-check":
                    await RnNoiseCheck.RunAsync(path);
                    break;
                case "--rnnoise-availability":
                    bool available = RnNoiseProcessor.IsAvailable(out string reason);
                    window = new MainWindow();
                    File.WriteAllText(path, JsonSerializer.Serialize(new { available, uiEnabled = window.FindControl<CheckBox>("NoiseReduction").Enabled, reason }));
                    break;
                case "--pairing-store-check":
                    DeviceTrustStoreCheck.Run(path);
                    break;
                case "--output-check":
                    OutputRoutingCheck.Run(path);
                    break;
                case "--audio-devices":
                    File.WriteAllText(path, JsonSerializer.Serialize(WaveOutput.Devices(), new JsonSerializerOptions { WriteIndented = true }));
                    break;
                case "--disconnect-check":
                    await DisconnectCheck.RunAsync(path);
                    break;
                case "--bluetooth-check":
                    await CheckBluetoothAsync(path);
                    break;
                case "--integration-check":
                    await IntegrationCheck.RunAsync(path);
                    break;
                case "--theme-check":
                    window = new MainWindow();
                    window.Show();
                    await ThemeCheck.RunAsync(window, path);
                    break;
                case "--render-preview":
                    window = new MainWindow();
                    window.SetAppearance(mode == "dark" ? "Dark" : "Light", persist: false);
                    window.Show();
                    await RenderPreviewAsync(window, path);
                    break;
            }
        }
        catch (Exception error)
        {
            exitCode = 1;
            Diagnostics.Write(command, error);
            if (ErrorFile(command) is { Length: > 0 } errorFile)
                File.WriteAllText(Path.Combine(path, errorFile), error.ToString());
        }
        finally
        {
            window?.Dispose();
        }
        return exitCode;
    }

    private static async Task CheckBluetoothAsync(string path)
    {
        object result;
        try
        {
            var devices = await Task.Run(Receiver.PairedDevices);
            result = new { available = true, pairedDeviceCount = devices.Count, connectionTested = false };
        }
        catch (Exception error) { result = new { available = false, error = error.Message, connectionTested = false }; }
        File.WriteAllText(path, JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
    }

    internal static async Task WaitForLayoutAsync(Form window)
    {
        await Task.Yield();
        if (!window.IsDisposed) window.PerformLayout();
    }

    internal static async Task RenderPreviewAsync(MainWindow window, string path, int width = 1080, int height = 800)
    {
        var originalSize = window.ClientSize;
        try
        {
            window.ClientSize = new Size(width * window.DeviceDpi / 96, height * window.DeviceDpi / 96);
            await WaitForLayoutAsync(window);
            var content = window.Controls[0];
            using var bitmap = new Bitmap(content.Width, content.Height);
            content.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
            bitmap.Save(path, ImageFormat.Png);
        }
        finally { window.ClientSize = originalSize; }
    }

    internal static void SavePng(string path, byte[] pixels, int width, int height)
    {
        using var bitmap = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        var frame = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
        try
        {
            for (int row = 0; row < height; row++)
                Marshal.Copy(pixels, row * width * 4, frame.Scan0 + row * frame.Stride, width * 4);
        }
        finally { bitmap.UnlockBits(frame); }
        bitmap.Save(path, ImageFormat.Png);
    }
}
