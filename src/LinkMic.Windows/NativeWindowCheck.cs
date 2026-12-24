using System.Runtime.InteropServices;
using System.Text.Json;

namespace LinkMic.Windows;

internal static class NativeWindowCheck
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WindowRect { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        public uint Size;
        public int Width, Height;
        public ushort Planes, BitCount;
        public uint Compression, SizeImage;
        public int XPelsPerMeter, YPelsPerMeter;
        public uint ColorsUsed, ColorsImportant;
    }

    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmFlush();
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr hwnd, out WindowRect bounds);
    [DllImport("user32.dll")] private static extern IntPtr GetWindowDC(IntPtr hwnd);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] private static extern bool PostMessage(IntPtr hwnd, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr value);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern int GetDIBits(IntPtr dc, IntPtr bitmap, uint first, uint count, [Out] byte[] buffer, ref BitmapInfo info, uint usage);

    internal static void Invoke(Button button)
    {
        button.PerformClick();
    }

    internal static Task RequestCloseAsync(MainWindow window)
    {
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.FormClosed += (_, _) => closed.TrySetResult();
        const uint wmClose = 0x0010;
        if (!PostMessage(window.Handle, wmClose, IntPtr.Zero, IntPtr.Zero))
            throw new Exception("Could not request a native window close.");
        return closed.Task;
    }

    public static async Task RunAsync(MainWindow window, string directory)
    {
        var frames = new List<object>();
        var hwnd = window.Handle;
        var originalSize = window.ClientSize;
        long style = GetWindowLongPtr(hwnd, -16).ToInt64();
        const long nativeFrame = 0x00C00000 | 0x00040000 | 0x00010000 | 0x00020000 | 0x00080000;
        bool layered = (GetWindowLongPtr(hwnd, -20).ToInt64() & 0x00080000) != 0;
        if ((style & nativeFrame) != nativeFrame || layered || window.FormBorderStyle != FormBorderStyle.Sizable)
            throw new Exception("Native caption, resizing, minimize/maximize buttons or composition were lost.");

        foreach (string mode in new[] { "Light", "Dark" })
        {
            window.SetAppearance(mode, persist: false);
            await WaitForCompositionAsync(window);
            int darkResult = DwmGetWindowAttribute(hwnd, 20, out int dark, sizeof(int));
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000) && !window.Appearance.HighContrast
                && (darkResult != 0 || dark != (mode == "Dark" ? 1 : 0)))
                throw new Exception($"Native caption theme did not follow {mode}.");
            bool captured = Capture(hwnd, Path.Combine(directory, $"windows11-{mode.ToLowerInvariant()}-window.png"));
            frames.Add(new { mode, nativeDarkCaption = dark, darkCaptionHResult = darkResult, nativeFrameCaptured = captured });
        }

        var navigation = window.FindControl<ListBox>("Navigation");
        var start = window.FindControl<Button>("StartButton");
        foreach (var (index, title) in new[] { (3, "设置"), (1, "使用指南"), (2, "运行日志"), (0, "连接与音频") })
        {
            navigation.SelectedIndex = index;
            await App.WaitForLayoutAsync(window);
            if (window.FindControl<Label>("PageTitle").Text != title || !start.Visible)
                throw new Exception("Navigation lost its heading or persistent session controls.");
        }

        window.WindowState = FormWindowState.Maximized;
        await App.WaitForLayoutAsync(window);
        if (window.WindowState != FormWindowState.Maximized) throw new Exception("Native maximization failed.");
        window.WindowState = FormWindowState.Normal;
        if (window.WindowState != FormWindowState.Normal) throw new Exception("Native restore failed.");
        window.WindowState = FormWindowState.Minimized;
        await App.WaitForLayoutAsync(window);
        if (window.WindowState != FormWindowState.Minimized) throw new Exception("Native minimization failed.");
        window.WindowState = FormWindowState.Normal;
        await App.WaitForLayoutAsync(window);
        if (window.WindowState != FormWindowState.Normal) throw new Exception("Native restore failed after minimizing.");

        if (window.MinimumSize.Width <= 0 || window.MinimumSize.Height <= 0)
            throw new Exception("Native window minimum size is missing.");
        window.Size = window.MinimumSize;
        await WaitForCompositionAsync(window);
        var client = window.RectangleToScreen(window.ClientRectangle);
        var button = start.RectangleToScreen(start.ClientRectangle);
        if (!client.Contains(button) || start.Height == 0 || !start.Visible)
            throw new Exception("Session controls are clipped at the minimum window size.");
        Capture(hwnd, Path.Combine(directory, "windows11-compact-window.png"));
        window.ClientSize = originalSize;
        window.SetAppearance("System", persist: false);
        await File.WriteAllTextAsync(Path.Combine(directory, "native-window-results.json"), JsonSerializer.Serialize(new
        {
            passed = true, nativeCaptionButtons = true, nativeResizeFrame = true, layeredTransparency = layered,
            solidBackground = true,
            maximizeRestorePassed = true, minimizeRestorePassed = true, minimumSizeControlsVisible = true, navigationPassed = true, frames,
            snapFlyoutManuallyTested = false, physicalMonitorDpiSwitchTested = false,
            highContrastPhysicallyTested = window.Appearance.HighContrast,
            note = "Native Win32 checks are independent of the content preview."
        }, new JsonSerializerOptions { WriteIndented = true }));
    }

    private static async Task WaitForCompositionAsync(Form window)
    {
        await App.WaitForLayoutAsync(window);
        // Allow the native window theme and backdrop animations to settle before capturing.
        await Task.Delay(350);
        DwmFlush();
    }

    private static bool Capture(IntPtr hwnd, string path)
    {
        if (!GetWindowRect(hwnd, out var rect)) return false;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        IntPtr screen = GetWindowDC(hwnd), memory = IntPtr.Zero, bitmap = IntPtr.Zero, previous = IntPtr.Zero;
        try
        {
            if (screen == IntPtr.Zero) return false;
            memory = CreateCompatibleDC(screen);
            bitmap = CreateCompatibleBitmap(screen, width, height);
            if (memory == IntPtr.Zero || bitmap == IntPtr.Zero) return false;
            previous = SelectObject(memory, bitmap);
            if (!PrintWindow(hwnd, memory, 2)) return false;
            SelectObject(memory, previous);
            previous = IntPtr.Zero;
            var info = new BitmapInfo
            {
                Size = (uint)Marshal.SizeOf<BitmapInfo>(),
                Width = width,
                Height = -height,
                Planes = 1,
                BitCount = 32
            };
            byte[] pixels = new byte[checked(width * height * 4)];
            if (GetDIBits(screen, bitmap, 0, (uint)height, pixels, ref info, 0) != height) return false;
            App.SavePng(path, pixels, width, height);
            return true;
        }
        finally
        {
            if (previous != IntPtr.Zero) SelectObject(memory, previous);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            if (memory != IntPtr.Zero) DeleteDC(memory);
            if (screen != IntPtr.Zero) ReleaseDC(hwnd, screen);
        }
    }
}
