using DDD.Core;

namespace DDD;

/// <summary>
/// A made-up PC and scan result for screenshots and trying the interface (DDD.exe --demo):
/// nothing is read from this computer and nothing is downloaded.
/// </summary>
internal static class Demo
{
    public static ScanResult Result()
    {
        var system = new SystemInfo
        {
            Manufacturer = "Example Computers",
            Model = "Example Desktop",
            BoardManufacturer = "Example Boards",
            BoardProduct = "Z790 Gaming",
            BiosVersion = "1.40",
            BiosDate = new DateTime(2026, 3, 12),
            OsName = "Microsoft Windows 11 Pro",
            OsBuild = 26200,
            OsRevision = 7171,
        };

        var devices = new List<DeviceInfo>
        {
            Dev("gpu", "NVIDIA GeForce RTX 4070", "Display", "NVIDIA", "32.0.15.9612", 2026, 8, 20, @"PCI\VEN_10DE&DEV_2786&SUBSYS_00000000&REV_A1", "oem12.inf"),
            Dev("igpu", "Intel(R) UHD Graphics 770", "Display", "Intel Corporation", "32.0.101.7088", 2026, 6, 17, @"PCI\VEN_8086&DEV_4680&SUBSYS_00000000&REV_0C", "oem33.inf"),
            Dev("wifi", "Intel(R) Wi-Fi 6E AX211 160MHz", "Net", "Intel", "23.60.1.2", 2025, 11, 2, @"PCI\VEN_8086&DEV_7A70&SUBSYS_00948086&REV_11", "oem41.inf"),
            Dev("bt", "Intel(R) Wireless Bluetooth(R)", "Bluetooth", "Intel Corporation", "23.60.0.1", 2025, 11, 2, @"USB\VID_8087&PID_0033&REV_0000", "oem44.inf"),
            Dev("lan", "Intel(R) Ethernet Controller I226-V", "Net", "Intel", "2.1.5.12", 2026, 3, 24, @"PCI\VEN_8086&DEV_125C&SUBSYS_00000000&REV_04", "oem20.inf"),
            Dev("audio", "Realtek High Definition Audio", "Media", "Realtek Semiconductor Corp.", "6.0.9600.1", 2025, 9, 9, @"HDAUDIO\FUNC_01&VEN_10EC&DEV_0897&SUBSYS_00000000&REV_1001", "oem51.inf"),
            Dev("mei", "Intel(R) Management Engine Interface #1", "System", "Intel", "2540.8.0.0", 2025, 10, 1, @"PCI\VEN_8086&DEV_7A68&SUBSYS_00000000&REV_11", "oem8.inf"),
            Dev("smbus", "Intel(R) SMBus - 7A23", "System", "INTEL", "10.1.46.5", 1968, 7, 18, @"PCI\VEN_8086&DEV_7A23&SUBSYS_00000000&REV_11", "oem3.inf"),
            Dev("nvme", "Standard NVM Express Controller", "SCSIAdapter", "Microsoft", "10.0.26100.7171", 2006, 6, 21, @"PCI\VEN_144D&DEV_A80C&SUBSYS_00000000&REV_00", "stornvme.inf"),
            Dev("usb", "USB Root Hub (USB 3.0)", "USB", "Microsoft", "10.0.26100.7171", 2006, 6, 21, @"USB\ROOT_HUB30&VID8086&PID7A60&REV0011", "usbhub3.inf"),
            Dev("mouse", "HID-compliant mouse", "Mouse", "Microsoft", "10.0.26100.1", 2006, 6, 21, @"HID\VID_046D&PID_C52B&REV_1211&MI_01&Col01", "msmouse.inf"),
        };

        var findings = new List<Finding>
        {
            new()
            {
                Kind = UpdateKind.Driver, Status = FindingStatus.UpdateAvailable, Source = "NVIDIA",
                Device = "NVIDIA GeForce RTX 4070", Category = "Display", DeviceInstanceId = "gpu",
                InstalledVersion = "596.12", InstalledDate = new DateTime(2026, 8, 20),
                AvailableVersion = "621.24", AvailableDate = new DateTime(2026, 11, 11),
                Title = "GeForce Game Ready Driver 621.24", Provider = "NVIDIA", Severity = "WHQL",
                Size = 1_100_000_000,
                Notes = "Game Ready for the newest releases\n" +
                        "This new Game Ready Driver provides the best experience for the latest games and adds support for new DLSS titles.\n\n" +
                        "Fixed Gaming Bugs\n• Stutter in some DirectX 12 games when frame generation is on\n\n" +
                        "Fixed General Bugs\n• Incorrect colors with some HDR video playback\n• Display may flicker after waking from sleep on high-refresh monitors\n\n" +
                        "Also offered:\n• Windows Update: 32.0.15.9640 (2026-10-02)",
                DownloadUrl = "https://example.com/demo/621.24-desktop-win10-win11-64bit.exe",
                InfoUrl = "https://www.nvidia.com/en-us/drivers/",
            },
            new()
            {
                Kind = UpdateKind.Driver, Status = FindingStatus.UpdateAvailable, Source = "Update Catalog",
                Device = "Intel(R) Wi-Fi 6E AX211 160MHz", Category = "Net", DeviceInstanceId = "wifi",
                InstalledVersion = "23.60.1.2", InstalledDate = new DateTime(2025, 11, 2),
                AvailableVersion = "24.70.0.4", AvailableDate = new DateTime(2026, 7, 31),
                Title = "Intel Corporation Net Driver Update (24.70.0.4)", Provider = "Intel Corporation", Size = 9_800_000,
                DownloadUrl = "https://example.com/demo/wifi_24.70.0.4.cab",
                Notes = "Intel Corporation Net driver update released in July 2026\n\n" +
                        "Newer driver from Intel: 24.70.0.4 (installed: 23.60.1.2).\n" +
                        "Made for: Intel(R) Wi-Fi 6E AX211 160MHz, Intel(R) Wi-Fi 6E AX210 160MHz\n" +
                        "Windows versions: Windows 11 Client, version 24H2 and later, Servicing Drivers",
                InfoUrl = "https://www.catalog.update.microsoft.com/",
            },
            new()
            {
                Kind = UpdateKind.Driver, Status = FindingStatus.UpdateAvailable, Source = "Update Catalog + Windows Update",
                Device = "Intel(R) Wireless Bluetooth(R)", Category = "Bluetooth", DeviceInstanceId = "bt",
                InstalledVersion = "23.60.0.1", InstalledDate = new DateTime(2025, 11, 2),
                AvailableVersion = "24.70.0.4", AvailableDate = new DateTime(2026, 7, 31),
                Title = "Intel Corporation Bluetooth Driver Update (24.70.0.4)", Provider = "Intel Corporation", Size = 3_100_000,
                DownloadUrl = "https://example.com/demo/bluetooth_24.70.0.4.cab",
                Severity = "Optional",
                Notes = "Intel Corporation Bluetooth driver update released in July 2026\n\n" +
                        "Windows Update offers this as an optional driver update (Settings › Windows Update › Advanced options › Optional updates).",
                InfoUrl = "https://www.catalog.update.microsoft.com/",
            },
            new()
            {
                Kind = UpdateKind.Driver, Status = FindingStatus.UpdateAvailable, Source = "Update Catalog",
                Device = "Intel(R) Management Engine Interface #1", Category = "System", DeviceInstanceId = "mei",
                InstalledVersion = "2540.8.0.0", InstalledDate = new DateTime(2025, 10, 1),
                AvailableVersion = "2603.9.4.0", AvailableDate = new DateTime(2026, 1, 12),
                Title = "Intel - System - 2603.9.4.0", Provider = "Intel", Size = 1_400_000,
                DownloadUrl = "https://example.com/demo/mei_2603.9.4.0.cab",
                Notes = "Intel System driver update released in January 2026\n\nNewer driver from Intel: 2603.9.4.0 (installed: 2540.8.0.0).",
                InfoUrl = "https://www.catalog.update.microsoft.com/",
            },
            new()
            {
                Kind = UpdateKind.Bios, Status = FindingStatus.CheckManually, Source = "Example Boards",
                Device = "BIOS – Example Boards Z790 Gaming", Category = "BIOS",
                InstalledVersion = "1.40", InstalledDate = new DateTime(2026, 3, 12),
                Title = "Example Boards Z790 Gaming BIOS", Provider = "Example Boards",
                Notes = "Installed: BIOS 1.40 from 2026-03-12 on Example Boards Z790 Gaming.\n\n" +
                        "This board maker does not publish a BIOS catalog that programs can read, so DDD can't tell whether a newer version exists. " +
                        "Open the support page and compare the newest version there with the installed one.",
                InfoUrl = "https://example.com/",
            },
            Current("lan", "Intel(R) Ethernet Controller I226-V", "Net", "2.1.5.12", "Update Catalog"),
            Current("igpu", "Intel(R) UHD Graphics 770", "Display", "32.0.101.7088", "Update Catalog"),
            Current("audio", "Realtek High Definition Audio", "Media", "6.0.9600.1", "Update Catalog"),
            Current("smbus", "Intel(R) SMBus - 7A23", "System", "10.1.46.5", "Update Catalog"),
        };
        return new ScanResult(system, devices, Scanner.Merge(findings), [], new DateTime(2026, 11, 17, 14, 0, 0));
    }

    /// <summary>Example download states for the Download column (nothing is downloaded).</summary>
    public static void FakeDownloads(ScanResult result, Func<Finding, DDD.Core.Install.DownloadItem> track)
    {
        foreach (var f in result.Findings.Where(f => f.DownloadUrl != null))
        {
            var item = track(f);
            if (f.Source == "NVIDIA")
                item.Set(DDD.Core.Install.DownloadState.Ready, "Installer signed by NVIDIA Corporation.");
            else if (f.Device.Contains("Wi-Fi", StringComparison.Ordinal))
                item.Set(DDD.Core.Install.DownloadState.Downloading, "", 42);
            else if (f.Device.Contains("Bluetooth", StringComparison.Ordinal))
                item.Set(DDD.Core.Install.DownloadState.Installed, "Installed with pnputil.");
        }
    }

    private static DeviceInfo Dev(string id, string name, string cls, string provider, string version, int y, int m, int d, string hwid, string inf) => new()
    {
        InstanceId = id,
        Name = name,
        DeviceClass = cls,
        Provider = provider,
        Manufacturer = provider,
        VersionText = version,
        DriverDate = new DateTime(y, m, d),
        HardwareIds = [hwid],
        InfName = inf,
    };

    private static Finding Current(string id, string name, string cls, string version, string source) => new()
    {
        Kind = UpdateKind.Driver,
        Status = FindingStatus.UpToDate,
        Source = source,
        Device = name,
        Category = cls,
        DeviceInstanceId = id,
        InstalledVersion = version,
        AvailableVersion = version,
        Notes = $"The newest driver for this device is {version}; the installed one is the same.",
    };

    /// <summary>Made-up installed packages for the winget and Chocolatey tabs.</summary>
    public static List<DDD.Core.Packages.PackageInfo> Packages(string manager) => manager == DDD.Core.Packages.WingetManager.ManagerName
        ?
        [
            Pkg(manager, "7-Zip 26.00 (x64)", "7zip.7zip", "26.00", "26.01"),
            Pkg(manager, "Mozilla Firefox (x64 en-US)", "Mozilla.Firefox", "148.0", "149.0.1"),
            Pkg(manager, "Notepad++ (64-bit x64)", "Notepad++.Notepad++", "8.9.1", ""),
            Pkg(manager, "PowerShell 7-x64", "Microsoft.PowerShell", "7.6.2", "7.7.0"),
            Pkg(manager, "VLC media player", "VideoLAN.VLC", "3.0.23", ""),
            Pkg(manager, "Git", "Git.Git", "2.53.0", "2.54.0", pin: DDD.Core.Packages.PinKind.Pinning),
            Pkg(manager, "Python 3.13", "Python.Python.3.13", "3.13.9", "3.13.11", pin: DDD.Core.Packages.PinKind.Gating, pinnedVersion: "3.13.*"),
            Pkg(manager, "Node.js LTS", "OpenJS.NodeJS.LTS", "24.11.0", "26.0.0", pin: DDD.Core.Packages.PinKind.Gating, pinnedVersion: "24.*"),
            Pkg(manager, "Example Backup Agent", "Example.BackupAgent", "5.2.0", "6.0.0", pin: DDD.Core.Packages.PinKind.Blocking),
            Pkg(manager, "Visual Studio Code", "Microsoft.VisualStudioCode", "1.112.0", ""),
            Pkg(manager, "KeePassXC", "KeePassXCTeam.KeePassXC", "2.7.12", "", pin: DDD.Core.Packages.PinKind.Pinning),
            Pkg(manager, "Windows Terminal", "Microsoft.WindowsTerminal", "1.24.3", "1.24.4", source: "msstore"),
            Pkg(manager, "Example Game Launcher", @"ARP\Machine\X64\Example Launcher", "4.2", "", source: ""),
        ]
        :
        [
            Pkg(manager, "chocolatey", "chocolatey", "2.7.0", "2.7.2", source: "chocolatey"),
            Pkg(manager, "ffmpeg", "ffmpeg", "8.0.1", "", source: "chocolatey"),
            Pkg(manager, "nodejs-lts", "nodejs-lts", "24.11.0", "24.12.0", source: "chocolatey", pin: DDD.Core.Packages.PinKind.Pinning, pinnedVersion: "24.11.0"),
            Pkg(manager, "python3", "python3", "3.14.1", "", source: "chocolatey"),
            Pkg(manager, "git", "git", "2.53.0", "2.54.0", source: "chocolatey"),
            Pkg(manager, "everything", "everything", "1.4.1.1028", "1.4.1.1029", source: "chocolatey"),
            Pkg(manager, "sysinternals", "sysinternals", "2026.10.14", "", source: "chocolatey"),
            Pkg(manager, "yt-dlp", "yt-dlp", "2026.11.20", "2026.12.03", source: "chocolatey"),
        ];

    /// <summary>A made-up "winget show" / "choco info" for the details pane.</summary>
    public static string Show(DDD.Core.Packages.PackageInfo p)
    {
        if (!p.Manageable)
            return "winget lists this app because it is installed, but no winget source has it, so winget can't upgrade it.";
        string version = p.Available.Length > 0 ? p.Available : p.Version;
        return p.Manager == DDD.Core.Packages.WingetManager.ManagerName
            ? $"Found {p.Name} [{p.Id}]\nVersion: {version}\nPublisher: Example Publisher\nPublisher Url: https://example.com\n"
              + "Author: Example Publisher\n"
              + $"Description: Made-up package details for the demo: winget show prints the publisher, license, homepage and release notes here.\n"
              + $"Homepage: https://example.com/{p.Id.ToLowerInvariant()}\nLicense: Example License\n"
              + $"Release Notes:\n- Fixed a crash when opening very large files\n- Faster start-up\n- Updated translations\n"
              + $"Installer:\n  Installer Type: inno\n  Installer Url: https://example.com/download/{p.Id.ToLowerInvariant()}-{version}-x64.exe"
            : $"{p.Id} {version} [Approved]\n Title: {p.Name} | Published: 2026-11-28\n Package approved by an example moderator.\n"
              + $" Number of Downloads: 1234567 | Downloads for this version: 4321\n Package url https://community.chocolatey.org/packages/{p.Id}\n"
              + $" Tags: example demo\n Software Site: https://example.com\n Summary: Made-up package details for the demo.\n"
              + $" Description: choco info prints the package's summary, links and release notes here.\n"
              + $" Release Notes: https://example.com/{p.Id}/releases/{version}";
    }

    public static List<DDD.Core.Packages.PackageInfo> Search(string manager, string query) =>
    [
        Pkg(manager, query + " (example)", "Example." + query, "1.0.0", "", search: true),
        Pkg(manager, query + " Portable (example)", "Example." + query + ".Portable", "1.0.0", "", search: true),
    ];

    private static DDD.Core.Packages.PackageInfo Pkg(string manager, string name, string id, string version, string available,
        DDD.Core.Packages.PinKind pin = DDD.Core.Packages.PinKind.None, string source = "winget", bool search = false, string pinnedVersion = "") => new()
    {
        Manager = manager,
        Name = name,
        Id = id,
        Version = version,
        Available = available,
        Source = source,
        Pin = pin,
        PinnedVersion = pinnedVersion,
        FromSearch = search,
    };
}
