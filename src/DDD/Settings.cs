using System.Text.Json;

namespace DDD;

/// <summary>Remembered choices, in settings.json (%APPDATA%\DDD, or Data\ next to the program when portable).</summary>
public sealed class Settings
{
    public bool WindowsUpdate { get; set; } = true;
    public bool Catalog { get; set; } = true;
    public bool Nvidia { get; set; } = true;
    public bool Bios { get; set; } = true;
    public bool OemDrivers { get; set; } = true;
    public bool PreferMaker { get; set; } = true;
    public bool IncludeMicrosoftDrivers { get; set; }
    public bool NvidiaStudio { get; set; }
    public bool ShowUpToDate { get; set; }

    /// <summary>Package managers (winget, Chocolatey) whose "Upgrade all" also takes pinned packages.</summary>
    public List<string> IncludePinned { get; set; } = [];

    /// <summary>Where downloads are kept; null = a temporary folder (%TEMP%\DDD\downloads).</summary>
    public string? DownloadFolder { get; set; }

    /// <summary>"System", "Dark" or "Light".</summary>
    public string Theme { get; set; } = "Dark";

    public double? Width { get; set; }
    public double? Height { get; set; }
    public int? X { get; set; }
    public int? Y { get; set; }
    public bool Maximized { get; set; }
    public double? DetailWidth { get; set; }

    /// <summary>The demo's settings: shown but never written.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Throwaway { get; private init; }

    /// <summary>
    /// Settings for DDD.exe --demo: the defaults (dark), so screenshots look the same on every PC,
    /// at a fixed size, opened where DDD was last placed. Nothing the demo changes is saved.
    /// </summary>
    public static Settings ForDemo(Settings real) => new() { X = real.X, Y = real.Y, Width = 1520, Height = 960, Theme = "Dark", Throwaway = true };

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string FilePath { get; } = Path.Combine(DDD.Core.AppPaths.SettingsFolder, "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Options) ?? new Settings();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // a broken settings file just means defaults
        }
        return new Settings();
    }

    public void Save()
    {
        if (Throwaway)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // not worth bothering the user about
        }
    }
}
