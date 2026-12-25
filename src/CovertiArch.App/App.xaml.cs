using System.IO;
using System.Windows;
using System.Windows.Media;

namespace CovertiArch.App;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    private static readonly string Preference = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CovertiArch", "theme.txt");

    public bool DarkMode { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        bool dark = false;
        try { dark = File.Exists(Preference) && File.ReadAllText(Preference).Trim() == "Dark"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        ApplyTheme(dark);
        base.OnStartup(e);
    }

    public bool SetDarkMode(bool enabled)
    {
        ApplyTheme(enabled);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Preference)!);
            File.WriteAllText(Preference, enabled ? "Dark" : "Light");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
    }

    private void ApplyTheme(bool dark)
    {
        DarkMode = dark;
        // WPF still marks its runtime Fluent theme selector as experimental in .NET 10.
#pragma warning disable WPF0001
        ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;
#pragma warning restore WPF0001
        void Brush(string key, string light, string night)
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(dark ? night : light));
            brush.Freeze();
            Resources[key] = brush;
        }
        Brush("WindowSurface", "#F2F5FA", "#10151E");
        Brush("CardSurface", "#FFFFFF", "#1B2230");
        Brush("CardBorder", "#E0E6EF", "#303B4D");
        Brush("MainText", "#17233D", "#EFF4FF");
        Brush("SecondaryText", "#52627A", "#B8C6DB");
        Brush("SubtleSurface", "#F2F6FC", "#242F41");
        Brush("HoverSurface", "#E9F0FA", "#303F55");
        Brush("SelectedSurface", "#E4EEFF", "#233F65");
        Brush("SelectedText", "#163E87", "#DBEBFF");
        Brush("DropSurface", "#F1F6FF", "#192C47");
        Brush("DropBorder", "#BDD2FC", "#365C90");
        Brush("ActionText", "#2459CA", "#91C3FF");
        Brush("WorkspaceSurface", "#E1E7EF", "#0C1017");
        Brush("LocalIndicator", "#087C65", "#66DCC1");
    }
}

