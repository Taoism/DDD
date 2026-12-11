using System.Globalization;
using System.Text;
using DDD.Core;
using DDD.Core.Sources;

namespace DDD.Cli;

internal static class Program
{
    private const string Usage = """
        ddd-cli - Drivers, Drivers, Drivers: finds newer drivers and BIOS for this PC.

        Usage:
          ddd-cli scan [options]    check for updates (default)
          ddd-cli devices           list devices and their installed drivers
          ddd-cli system            show the PC's model, board, BIOS and Windows build
          ddd-cli model MAKER ID    list what Dell/HP/Lenovo publish for a model: MAKER is dell, hp or lenovo;
                                    ID is the Dell system SKU, HP platform ID or Lenovo machine type
          ddd-cli packages [--upgrades] [--winget|--choco]
                                    list what winget and Chocolatey installed, with newer versions
          ddd-cli search TEXT [--winget|--choco]
                                    search the winget and Chocolatey repositories
          ddd-cli upgrade (--all | ID...) [--include-pinned] [--winget|--choco]
                                    upgrade every package with a newer version, or the ones named;
                                    --include-pinned also takes packages with an ordinary pin (winget:
                                    not blocking pins or versions outside a version pin; Chocolatey 2.3+)
          ddd-cli pin ID... [--blocking | --version 1.2.*] [--winget|--choco]
                                    pin packages: left out of upgrade --all; --blocking (winget) stops every
                                    upgrade, --version (winget) allows only matching versions
          ddd-cli unpin ID... [--winget|--choco]
                                    remove the pins

        Scan options:
          --json                 print the full result as JSON
          --html FILE            also write an HTML report to FILE
          --all                  also list devices that are up to date
          --no-wu                skip Windows Update
          --no-catalog           skip the Microsoft Update Catalog
          --no-nvidia            skip NVIDIA
          --no-bios              skip the BIOS check
          --no-oem               skip the PC maker's driver catalog (Dell, HP, Lenovo)
          --no-prefer            pick the highest version instead of the device maker's driver
          --ms-drivers           also look up vendor drivers for devices on Microsoft's built-in drivers
          --studio               NVIDIA Studio driver instead of Game Ready
          --fresh                ignore catalog searches cached in the last 6 hours
          --download             download, check and extract every update found (into %TEMP%\DDD\downloads);
                                 installing is done from the DDD app
          --download-to DIR      like --download, but keep the packages in DIR; each gets a .sha256 file and
                                 is not downloaded again while it still matches
        """;

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string command = args.Length > 0 && !args[0].StartsWith('-') ? args[0].ToLowerInvariant() : "scan";
        var flags = args.Where(a => a.StartsWith("--", StringComparison.Ordinal)).Select(a => a.ToLowerInvariant()).ToHashSet();
        if (flags.Contains("--help") || command is "help" or "-h" or "/?")
        {
            Console.WriteLine(Usage);
            return 0;
        }

        try
        {
            switch (command)
            {
                case "system":
                    PrintSystem(SystemInventory.GetSystemInfo());
                    return 0;
                case "devices":
                    PrintDevices(SystemInventory.GetDevices());
                    return 0;
                case "model" when args.Length >= 3:
                    return await ModelAsync(args[1], args[2]);
                case "packages":
                    return await PackagesAsync(Managers(flags), null, flags.Contains("--upgrades"));
                case "search" when args.Length >= 2 && !args[1].StartsWith('-'):
                    return await PackagesAsync(Managers(flags), args[1], false);
                case "upgrade":
                    return await UpgradeAsync(Managers(flags), Positional(args), flags);
                case "pin" or "unpin":
                    return await PinAsync(Managers(flags), Positional(args), command == "unpin", args, flags);
                case "scan":
                    return await ScanAsync(args, flags);
                default:
                    await Console.Error.WriteLineAsync($"Unknown command '{command}'.\n");
                    await Console.Error.WriteLineAsync(Usage);
                    return 2;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            await Console.Error.WriteLineAsync("Error: " + ex.Message);
            return 1;
        }
    }

    private static async Task<int> ScanAsync(string[] args, HashSet<string> flags)
    {
        int toIndex = Array.FindIndex(args, a => a.Equals("--download-to", StringComparison.OrdinalIgnoreCase));
        string? downloadTo = null;
        if (toIndex >= 0)
        {
            string? problem = toIndex + 1 < args.Length
                ? DDD.Core.Install.Downloader.CheckFolder(downloadTo = Path.GetFullPath(args[toIndex + 1]))
                : "give the folder after it.";
            if (problem != null)
            {
                await Console.Error.WriteLineAsync("--download-to: " + problem);
                return 2;
            }
        }
        var options = new ScanOptions
        {
            WindowsUpdate = !flags.Contains("--no-wu"),
            Catalog = !flags.Contains("--no-catalog"),
            Nvidia = !flags.Contains("--no-nvidia"),
            Bios = !flags.Contains("--no-bios"),
            OemDrivers = !flags.Contains("--no-oem"),
            PreferMaker = !flags.Contains("--no-prefer"),
            IncludeMicrosoftDrivers = flags.Contains("--ms-drivers"),
            NvidiaStudio = flags.Contains("--studio"),
        };
        if (flags.Contains("--fresh"))
            CatalogClient.ClearCache(CatalogClient.DefaultCacheFolder);
        bool json = flags.Contains("--json");
        int htmlIndex = Array.FindIndex(args, a => a.Equals("--html", StringComparison.OrdinalIgnoreCase));
        string? htmlPath = htmlIndex >= 0 && htmlIndex + 1 < args.Length ? args[htmlIndex + 1] : null;

        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            cts.Cancel();
        };
        var progress = new SyncProgress(p =>
        {
            if (!json)
                Console.Error.WriteLine($"  [{p.Source}] {p.Message}");
        });
        var result = await Scanner.ScanAsync(options, progress, cts.Token);

        if (htmlPath != null)
            await File.WriteAllTextAsync(htmlPath, Reports.ToHtml(result, flags.Contains("--all")), cts.Token);

        if (json)
        {
            Console.WriteLine(Reports.ToJson(result));
            return 0;
        }

        Console.WriteLine();
        PrintSystem(result.System);
        Console.WriteLine();
        var shown = result.Findings.Where(f => flags.Contains("--all") || f.Status != FindingStatus.UpToDate).ToList();
        int updates = shown.Count(f => f.Status == FindingStatus.UpdateAvailable);
        Console.WriteLine(updates == 0 ? "No newer drivers found." : $"{updates} update(s) found:");
        foreach (var f in shown)
        {
            Console.WriteLine();
            string status = f.Status switch
            {
                FindingStatus.UpdateAvailable => "UPDATE",
                FindingStatus.UpToDate => "ok",
                _ => "CHECK",
            };
            Console.WriteLine($"[{status}] {f.Device}  ({f.Category}, {f.Source})");
            Console.WriteLine($"   installed {f.InstalledVersion} {Date(f.InstalledDate)}" +
                (f.AvailableVersion.Length > 0 ? $"  ->  available {f.AvailableVersion} {Date(f.AvailableDate)}" : ""));
            if (f.Status != FindingStatus.UpToDate)
            {
                foreach (string line in TextTools.Cut(f.Notes, 700).Split('\n'))
                    Console.WriteLine("   | " + line);
            }
            if (f.DownloadUrl != null)
                Console.WriteLine("   download: " + f.DownloadUrl);
            if (f.InfoUrl != null)
                Console.WriteLine("   details:  " + f.InfoUrl);
            if (f.ReleaseNotesUrl != null)
                Console.WriteLine("   notes:    " + f.ReleaseNotesUrl);
        }
        if (downloadTo != null)
            await DownloadAllAsync(result, downloadTo, cts.Token);
        else if (flags.Contains("--download"))
            await DownloadAllAsync(result, DDD.Core.Install.Downloader.DefaultFolder, cts.Token);
        foreach (var m in result.Messages)
            await Console.Error.WriteLineAsync($"\n{(m.IsError ? "Error" : "Note")} from {m.Source}: {m.Message}");
        return result.Messages.Any(m => m.IsError) ? 3 : 0;
    }

    private static List<DDD.Core.Packages.PackageManager> Managers(HashSet<string> flags)
    {
        bool winget = flags.Contains("--winget"), choco = flags.Contains("--choco");
        return DDD.Core.Packages.PackageManager.All
            .Where(m => (!winget && !choco) || (winget && m is DDD.Core.Packages.WingetManager) || (choco && m is DDD.Core.Packages.ChocolateyManager))
            .ToList();
    }

    private static async Task<int> PackagesAsync(List<DDD.Core.Packages.PackageManager> managers, string? query, bool upgradesOnly)
    {
        foreach (var m in managers)
        {
            if (!m.IsInstalled)
            {
                Console.WriteLine($"{m.Name}: not installed\n");
                continue;
            }
            var list = query == null ? await m.ListInstalledAsync(CancellationToken.None) : await m.SearchAsync(query, CancellationToken.None);
            if (upgradesOnly)
                list = list.Where(p => p.Available.Length > 0).ToList();
            Console.WriteLine($"{m.Name}: {list.Count} package(s)" + (query == null ? $", {list.Count(p => p.HasUpgrade)} with an upgrade" : ""));
            foreach (var p in list.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
            {
                string more = p.Available.Length > 0 ? $"  ->  {p.Available}" : "";
                if (p.Pinned)
                    more += $"  [{p.PinText}]";
                Console.WriteLine($"  {p.Name,-40} {p.Id,-40} {p.Version}{more}  {p.Source}");
            }
            Console.WriteLine();
        }
        return 0;
    }

    /// <summary>The arguments after the command that aren't options or option values.</summary>
    private static List<string> Positional(string[] args)
    {
        var list = new List<string>();
        for (int i = 1; i < args.Length; i++)
        {
            if (args[i].Equals("--version", StringComparison.OrdinalIgnoreCase))
                i++;
            else if (!args[i].StartsWith('-'))
                list.Add(args[i]);
        }
        return list;
    }

    /// <summary>The installed packages of each manager, with the ones named in <paramref name="ids"/> picked out.</summary>
    private static async Task<List<(DDD.Core.Packages.PackageManager Manager, List<DDD.Core.Packages.PackageInfo> Installed)>> InstalledAsync(
        List<DDD.Core.Packages.PackageManager> managers)
    {
        var result = new List<(DDD.Core.Packages.PackageManager, List<DDD.Core.Packages.PackageInfo>)>();
        foreach (var m in managers.Where(m => m.IsInstalled))
            result.Add((m, await m.ListInstalledAsync(CancellationToken.None)));
        return result;
    }

    private static async Task<int> UpgradeAsync(List<DDD.Core.Packages.PackageManager> managers, List<string> ids, HashSet<string> flags)
    {
        bool all = flags.Contains("--all"), includePinned = flags.Contains("--include-pinned");
        if (all == (ids.Count > 0))
        {
            await Console.Error.WriteLineAsync("upgrade: give --all or the IDs of the packages to upgrade.");
            return 2;
        }
        int failed = 0;
        var named = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (m, installed) in await InstalledAsync(managers))
        {
            // a package named on its own passes over an ordinary pin, as winget does
            var todo = installed.Where(p => p.Manageable && (all ? p.CanUpgrade(includePinned) : named.Contains(p.Id))).ToList();
            found.UnionWith(todo.Select(p => p.Id));
            var held = all ? installed.Where(p => p.Available.Length > 0 && !p.CanUpgrade(includePinned) && p.Pinned).ToList() : [];
            if (todo.Count == 0)
            {
                Console.WriteLine($"{m.Name}: nothing to upgrade" + (held.Count > 0 ? $" ({held.Count} pinned held back)" : ""));
                continue;
            }
            Console.WriteLine($"{m.Name}: upgrading {todo.Count} package(s)" + (held.Count > 0 ? $"; {held.Count} pinned held back: " + string.Join(", ", held.Select(p => p.Id)) : ""));
            var current = new DDD.Core.Packages.PackageInfo[1];
            var results = await m.InstallOrUpgradeAsync(todo, all ? includePinned : true, (p, line) =>
            {
                if (!ReferenceEquals(current[0], p))
                {
                    current[0] = p;
                    Console.WriteLine($"\n== {p.Id} {p.Version} -> {p.Available}");
                }
                string shown = DDD.Core.Packages.WingetManager.CleanOutput(line);
                if (shown.Length > 0)
                    Console.WriteLine("   " + shown);
            }, CancellationToken.None);
            if (results == null)
            {
                await Console.Error.WriteLineAsync($"{m.Name}: the administrator prompt was declined; nothing upgraded.");
                failed += todo.Count;
                continue;
            }
            foreach (var p in todo)
            {
                if (!results.TryGetValue(p, out var r))
                {
                    Console.WriteLine($"  {p.Id}: not upgraded (no newer version it may take)");
                    continue;
                }
                bool ok = m.Succeeded(r.ExitCode);
                if (!ok)
                    failed++;
                Console.WriteLine($"  {p.Id}: " + (ok ? (m.RestartNeeded(r) ? "upgraded, restart Windows to finish" : "upgraded") : $"failed, exit code {r.ExitCode} (0x{r.ExitCode:X8})"));
                if (!ok && current[0] == null)
                    Console.WriteLine(r.Output); // elevated run: the output wasn't streamed
            }
        }
        foreach (string id in named.Where(id => !found.Contains(id)))
        {
            await Console.Error.WriteLineAsync($"{id}: not installed with {string.Join(" or ", managers.Select(m => m.Name))}.");
            failed++;
        }
        return failed > 0 ? 3 : 0;
    }

    private static async Task<int> PinAsync(List<DDD.Core.Packages.PackageManager> managers, List<string> ids, bool unpin, string[] args, HashSet<string> flags)
    {
        if (ids.Count == 0)
        {
            await Console.Error.WriteLineAsync($"{(unpin ? "unpin" : "pin")}: give the IDs of the packages.");
            return 2;
        }
        int vi = Array.FindIndex(args, a => a.Equals("--version", StringComparison.OrdinalIgnoreCase));
        string? version = vi >= 0 && vi + 1 < args.Length ? args[vi + 1] : null;
        if (vi >= 0 && (version == null || !DDD.Core.Packages.PackageInfo.IsGate(version)))
        {
            await Console.Error.WriteLineAsync("--version: give a version such as 1.2.3 or 1.2.* after it.");
            return 2;
        }
        var kind = unpin ? DDD.Core.Packages.PinKind.None
            : flags.Contains("--blocking") ? DDD.Core.Packages.PinKind.Blocking
            : version != null ? DDD.Core.Packages.PinKind.Gating : DDD.Core.Packages.PinKind.Pinning;
        int failed = 0;
        var named = ids.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (m, installed) in await InstalledAsync(managers))
        {
            var todo = installed.Where(p => p.Manageable && named.Contains(p.Id)).ToList();
            if (todo.Count == 0)
                continue;
            found.UnionWith(todo.Select(p => p.Id));
            if (!m.PinKinds.Contains(kind) && kind != DDD.Core.Packages.PinKind.None)
            {
                await Console.Error.WriteLineAsync($"{m.Name} has no {(kind == DDD.Core.Packages.PinKind.Blocking ? "blocking" : "version")} pins: " + string.Join(", ", todo.Select(p => p.Id)));
                failed += todo.Count;
                continue;
            }

            var results = await m.PinAsync(todo, kind, version, CancellationToken.None);
            if (results == null)
            {
                await Console.Error.WriteLineAsync($"{m.Name}: the administrator prompt was declined; nothing changed.");
                failed += todo.Count;
                continue;
            }
            foreach (var p in todo)
            {
                bool ok = results.TryGetValue(p, out var r) && m.PinSucceeded(r);
                if (!ok)
                    failed++;
                Console.WriteLine($"{m.Name}: {p.Id}: " + (ok ? (unpin ? "unpinned" : "pinned") : "failed\n" + r?.Output));
            }
        }
        foreach (string id in named.Where(id => !found.Contains(id)))
        {
            await Console.Error.WriteLineAsync($"{id}: not installed with {string.Join(" or ", managers.Select(m => m.Name))} (or not from a source).");
            failed++;
        }
        return failed > 0 ? 3 : 0;
    }

    private static async Task<int> ModelAsync(string maker, string id)
    {
        var system = new SystemInfo
        {
            Manufacturer = maker,
            Model = id,
            Sku = id.ToUpperInvariant(),
            BoardProduct = id.ToLowerInvariant(),
            OsBuild = Environment.OSVersion.Version.Build,
        };
        var catalogs = new DDD.Core.Oem.OemCatalogs(system);
        if (catalogs.Maker.Length == 0)
        {
            await Console.Error.WriteLineAsync("MAKER must be dell, hp or lenovo.");
            return 2;
        }
        var context = new ScanContext(system, [], new ScanOptions(), null);
        var bios = await new DDD.Core.Bios.BiosSource(catalogs).CheckAsync(context, CancellationToken.None);
        foreach (var f in bios)
            Console.WriteLine($"BIOS: {f.Title} {f.AvailableVersion} {Date(f.AvailableDate)}  {f.DownloadUrl ?? f.InfoUrl}");
        var packages = await new DDD.Core.Oem.OemDriverSource(catalogs).PackagesAsync(4, CancellationToken.None);
        Console.WriteLine($"\n{packages.Count} driver packages:");
        foreach (var p in packages.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            Console.WriteLine($"  {p.Name}  {p.Version}  {Date(p.Released)}  ({p.HardwareIds.Count} IDs, e.g. {p.HardwareIds[0]})");
            Console.WriteLine($"     {p.DownloadUrl}");
        }
        return 0;
    }

    private static async Task DownloadAllAsync(ScanResult result, string root, CancellationToken ct)
    {
        // several devices can share one package: download it once
        var items = result.Findings.Where(DDD.Core.Install.Downloader.CanDownload)
            .DistinctBy(f => f.DownloadUrl, StringComparer.OrdinalIgnoreCase)
            .Select(f => new DDD.Core.Install.DownloadItem(f)).ToList();
        Console.WriteLine($"\nDownloading {items.Count} package(s) to {root}");
        foreach (var item in items)
        {
            await DDD.Core.Install.Downloader.RunAsync(item, root, ct);
            Console.WriteLine($"  [{item.StatusText}] {item.Finding.Device}: {item.Message}");
            if (item.Sha256.Length > 0)
                Console.WriteLine($"     SHA-256 {item.Sha256}");
            if (item.DriverFolder != null)
                Console.WriteLine($"     {item.DriverFolder}");
        }
    }

    private static void PrintSystem(SystemInfo s)
    {
        Console.WriteLine($"PC:       {s.Manufacturer} {s.Model}");
        Console.WriteLine($"Board:    {s.BoardManufacturer} {s.BoardProduct}");
        Console.WriteLine($"BIOS:     {s.BiosVersion} {Date(s.BiosDate)} ({s.BiosVendor})");
        Console.WriteLine($"Windows:  {s.OsName} build {s.OsBuildText}");
    }

    private static void PrintDevices(IReadOnlyList<DeviceInfo> devices)
    {
        foreach (var d in devices)
        {
            Console.WriteLine($"{d.DeviceClass,-16} {d.Name}");
            Console.WriteLine($"{"",-16} {d.VersionText} {Date(d.DriverDate)}  {d.Provider}  {d.InfName}  {(d.HardwareIds.Count > 0 ? d.HardwareIds[0] : "")}");
        }
        Console.WriteLine($"\n{devices.Count} devices");
    }

    private static string Date(DateTime? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    /// <summary>Reports on the calling thread right away (Progress&lt;T&gt; would post to the thread pool and lose order).</summary>
    private sealed class SyncProgress(Action<ScanProgress> report) : IProgress<ScanProgress>
    {
        private readonly Lock _lock = new();

        public void Report(ScanProgress value)
        {
            lock (_lock)
                report(value);
        }
    }
}
