using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

namespace DDD;

public sealed class App : Application
{
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    private static string? _themeMode;
    private static bool _watchingSystem;

    /// <summary>"Light", "Dark", or anything else to follow Windows (live, when the Windows theme changes).</summary>
    public static void ApplyTheme(string? theme)
    {
        if (Current == null)
            return;
        _themeMode = theme;
        var platform = Current.PlatformSettings;
        if (platform != null && !_watchingSystem)
        {
            _watchingSystem = true;
            platform.ColorValuesChanged += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                if (_themeMode is not ("Light" or "Dark"))
                    ApplyTheme(_themeMode);
            });
        }
        // resolved explicitly: going back from Light/Dark to ThemeVariant.Default does not re-read the OS theme
        Current.RequestedThemeVariant = theme switch
        {
            "Light" => ThemeVariant.Light,
            "Dark" => ThemeVariant.Dark,
            _ => platform?.GetColorValues().ThemeVariant == PlatformThemeVariant.Light ? ThemeVariant.Light : ThemeVariant.Dark,
        };
    }

    /// <summary>The argument after <paramref name="name"/>, if any.</summary>
    private static string? Value(string[] args, string name)
    {
        int i = Array.FindIndex(args, a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            string[] args = desktop.Args ?? [];
            bool demo = args.Contains("--demo", StringComparer.OrdinalIgnoreCase);
            var settings = demo ? Settings.ForDemo(Settings.Load()) : Settings.Load();
            ApplyTheme(settings.Theme);
            desktop.MainWindow = new MainWindow(settings,
                scanOnOpen: args.Contains("--scan", StringComparer.OrdinalIgnoreCase),
                demo: demo,
                aboutOnOpen: args.Contains("--about", StringComparer.OrdinalIgnoreCase))
            {
                StartTab = Value(args, "--tab"),
                StartSelection = Value(args, "--select"),
            };
        }
        base.OnFrameworkInitializationCompleted();
    }
}
