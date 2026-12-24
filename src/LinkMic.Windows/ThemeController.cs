using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace LinkMic.Windows;

internal sealed class ThemeController(MainWindow window)
{
    private readonly string settingsPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LinkMic", "theme.txt");
    private string? preference;

    public string Preference => preference ??= ReadPreference();
    public bool HighContrast => SystemInformation.HighContrast;
    public string EffectiveMode => HighContrast ? "HighContrast"
        : Preference == "Dark" || Preference == "System" && UsesDarkSystemTheme() ? "Dark" : "Light";
    public UiPalette Colors { get; private set; } = UiPalette.Light;

    public void SetPreference(string value, bool persist)
    {
        preference = Normalize(value);
        Apply();
        if (!persist) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(settingsPath)!);
            File.WriteAllText(settingsPath, preference);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    public void Apply()
    {
        string mode = EffectiveMode;
        Colors = mode switch
        {
            "HighContrast" => UiPalette.HighContrast,
            "Dark" => UiPalette.Dark,
            _ => UiPalette.Light
        };
        window.PaintTheme(Colors);
        if (window.IsHandleCreated && OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000))
        {
            const int immersiveDarkMode = 20;
            int dark = mode == "Dark" ? 1 : 0;
            _ = DwmSetWindowAttribute(window.Handle, immersiveDarkMode, ref dark, sizeof(int));
        }
    }

    private string ReadPreference()
    {
        try { return File.Exists(settingsPath) ? Normalize(File.ReadAllText(settingsPath).Trim()) : "System"; }
        catch (IOException) { return "System"; }
        catch (UnauthorizedAccessException) { return "System"; }
    }

    private static string Normalize(string value) => value is "Light" or "Dark" ? value : "System";

    private static bool UsesDarkSystemTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch (System.Security.SecurityException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}

internal readonly record struct UiPalette(Color Canvas, Color Sidebar, Color Surface, Color Text, Color Muted,
    Color Border, Color Input, Color Accent, Color AccentText, Color Selected, Color SelectedText)
{
    public static readonly UiPalette Light = new(
        Rgb(0xF3F5F7), Rgb(0xE9EEF3), Color.White, Rgb(0x1A2530), Rgb(0x465665),
        Rgb(0xBDCAD5), Rgb(0xF2F6FA), Rgb(0x00695C), Color.White, Rgb(0xD2ECE8), Rgb(0x004239));

    public static readonly UiPalette Dark = new(
        Rgb(0x171D24), Rgb(0x141A20), Rgb(0x222C35), Rgb(0xEDF2F7), Rgb(0xB3C1CE),
        Rgb(0x4D5F6D), Rgb(0x18232B), Rgb(0x71D3C6), Rgb(0x102520), Rgb(0x254945), Rgb(0xA7EFE1));

    public static UiPalette HighContrast => new(
        SystemColors.Window, SystemColors.Window, SystemColors.Window, SystemColors.WindowText,
        SystemColors.WindowText, SystemColors.WindowText, SystemColors.Window, SystemColors.Highlight,
        SystemColors.HighlightText, SystemColors.Highlight, SystemColors.HighlightText);

    private static Color Rgb(int value) => Color.FromArgb(255, (value >> 16) & 255, (value >> 8) & 255, value & 255);
}
