namespace DDD.Core.Packages;

/// <summary>
/// Windows Package Manager. It runs as the user: installers that need administrator rights ask for
/// them themselves. Its tables are read with <see cref="ConsoleTable"/>.
/// </summary>
public sealed class WingetManager : PackageManager
{
    public const string ManagerName = "winget";

    private static readonly string[] Common = ["--accept-source-agreements", "--disable-interactivity"];

    public override string Name => ManagerName;

    public override string? ExePath { get; } = FindOnPath("winget.exe",
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", "winget.exe"));

    public override async Task<List<PackageInfo>> ListInstalledAsync(CancellationToken ct)
    {
        var list = RunAsync(["list", .. Common], ct);
        var pins = RunAsync(["pin", "list", .. Common], ct);
        await Task.WhenAll(list, pins).ConfigureAwait(false);
        var pinned = ParsePins((await pins.ConfigureAwait(false)).Output);
        return ParseList((await list.ConfigureAwait(false)).Output)
            .Select(p => pinned.TryGetValue(p.Id, out var pin) ? p with { Pin = pin.Kind, PinnedVersion = pin.Version } : p)
            .ToList();
    }

    /// <summary>The packages in winget pin list, with the pin type and (gating) the versions allowed.</summary>
    internal static Dictionary<string, (PinKind Kind, string Version)> ParsePins(string output)
    {
        var pins = new Dictionary<string, (PinKind, string)>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in ConsoleTable.Parse(output).Where(t => t.Headers.Count >= 2))
        {
            // Name, Id, Version, Source, Pin type[, Pinned version]; by position when the headers are in another language
            int type = Index(t.Headers, "Pin type") is >= 0 and var i ? i : t.Headers.Count >= 5 ? 4 : -1;
            int gate = Index(t.Headers, "Pinned version") is >= 0 and var g ? g : t.Headers.Count >= 6 ? 5 : -1;
            foreach (var r in t.Rows.Where(r => r[1].Length > 0))
            {
                string version = gate >= 0 ? r[gate] : "";
                pins[r[1]] = (ParsePinKind(type >= 0 ? r[type] : "", version), version);
            }
        }
        return pins;
    }

    private static PinKind ParsePinKind(string text, string version) => text.ToUpperInvariant() switch
    {
        "BLOCKING" => PinKind.Blocking,
        "GATING" => PinKind.Gating,
        "PINNING" => PinKind.Pinning,
        _ => version.Length > 0 ? PinKind.Gating : PinKind.Pinning,
    };

    public override IReadOnlyList<PinKind> PinKinds { get; } = [PinKind.Pinning, PinKind.Blocking, PinKind.Gating];

    public override async Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> PinAsync(
        IReadOnlyList<PackageInfo> packages, PinKind kind, string? version, CancellationToken ct)
    {
        if (kind == PinKind.Gating && (version == null || !PackageInfo.IsGate(version)))
            throw new ArgumentException("A gating pin needs a version such as 1.2.*.", nameof(version));
        var results = new Dictionary<PackageInfo, ProcessRunner.Result>();
        foreach (var p in packages.Where(p => p.Manageable))
        {
            var r = await RunAsync([.. PinArgs(p, kind, version), .. Common], ct).ConfigureAwait(false);
            results[p] = r with { Output = CleanOutput(r.Output) };
        }
        return results;
    }

    /// <summary>winget pin add / remove for one package; --force replaces a pin it already has.</summary>
    internal static string[] PinArgs(PackageInfo p, PinKind kind, string? version) => kind switch
    {
        PinKind.None => ["pin", "remove", "--id", p.Id, "--exact", .. SourceArgs(p)],
        PinKind.Blocking => ["pin", "add", "--id", p.Id, "--exact", .. SourceArgs(p), "--blocking", "--force"],
        PinKind.Gating => ["pin", "add", "--id", p.Id, "--exact", .. SourceArgs(p), "--version", version!, "--force"],
        _ => ["pin", "add", "--id", p.Id, "--exact", .. SourceArgs(p), "--force"],
    };

    /// <summary>Removing a pin that isn't there is fine too.</summary>
    public override bool PinSucceeded(ProcessRunner.Result result) =>
        result.ExitCode == 0 || result.Output.Contains("There is no pin", StringComparison.OrdinalIgnoreCase);

    public override async Task<List<PackageInfo>> SearchAsync(string query, CancellationToken ct)
    {
        query = CleanQuery(query);
        if (query.Length == 0)
            return [];
        var r = await RunAsync(["search", query, "--count", "100", .. Common], ct).ConfigureAwait(false);
        return ParseList(r.Output, fromSearch: true);
    }

    public override async Task<string> ShowAsync(PackageInfo package, CancellationToken ct)
    {
        if (!package.Manageable)
            return "winget lists this app because it is installed, but no winget source has it, so winget can't upgrade it.";
        var r = await RunAsync(["show", "--id", package.Id, "--exact", .. SourceArgs(package), .. Common], ct).ConfigureAwait(false);
        return CleanOutput(r.Output);
    }

    public override async Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> InstallOrUpgradeAsync(
        IReadOnlyList<PackageInfo> packages, bool includePinned, Action<PackageInfo, string>? onLine, CancellationToken ct)
    {
        var results = new Dictionary<PackageInfo, ProcessRunner.Result>();
        // naming a package explicitly upgrades it past an ordinary pin, so pinned ones are only here when wanted
        foreach (var p in packages.Where(p => p.Manageable && (p.FromSearch || p.CanUpgrade(includePinned))))
        {
            string verb = p.FromSearch ? "install" : "upgrade";
            var r = await RunAsync([verb, "--id", p.Id, "--exact", .. SourceArgs(p), "--silent", "--accept-package-agreements", .. Common],
                ct, line => onLine?.Invoke(p, line)).ConfigureAwait(false);
            results[p] = r with { Output = CleanOutput(r.Output) };
        }
        return results;
    }

    /// <summary>0, or "installed; restart to finish" (APPINSTALLER_CLI_ERROR_INSTALL_REBOOT_REQUIRED_TO_FINISH / _FOR_INSTALL).</summary>
    public override bool Succeeded(int exitCode) => exitCode is 0 or 3010 or 1641 or unchecked((int)0x8A150109) or unchecked((int)0x8A15010A);

    public override bool RestartNeeded(ProcessRunner.Result result) =>
        result.ExitCode is 3010 or 1641 or unchecked((int)0x8A150109) or unchecked((int)0x8A15010A)
        || result.Output.Contains("restart", StringComparison.OrdinalIgnoreCase);

    private static string[] SourceArgs(PackageInfo p) => p.Source.Length > 0 ? ["--source", p.Source] : [];

    private async Task<ProcessRunner.Result> RunAsync(string[] args, CancellationToken ct, Action<string>? onLine = null) =>
        await ProcessRunner.RunAsync(ExePath ?? throw new InvalidOperationException("winget is not installed."), args, onLine, ct).ConfigureAwait(false);

    /// <summary>The rows of every table in winget list / upgrade / search output.</summary>
    internal static List<PackageInfo> ParseList(string output, bool fromSearch = false)
    {
        var packages = new List<PackageInfo>();
        foreach (var table in ConsoleTable.Parse(output))
        {
            var h = table.Headers;
            int name = 0, id = 1, version = 2;
            int available = Index(h, "Available");
            int source = Index(h, "Source");
            if (available < 0 && source < 0 && !fromSearch && h.Count == 5)
            {
                // headers in another language: winget's column order
                available = 3;
                source = 4;
            }
            if (h.Count < 3)
                continue;
            foreach (var row in table.Rows)
            {
                if (row[id].Length == 0)
                    continue;
                packages.Add(new PackageInfo
                {
                    Manager = ManagerName,
                    Name = row[name],
                    Id = row[id],
                    Version = row[version],
                    Available = available >= 0 ? row[available] : "",
                    Source = source >= 0 ? row[source] : "",
                    FromSearch = fromSearch,
                });
            }
        }
        // winget upgrade prints a second table for pinned packages; winget list doesn't repeat rows
        return packages.DistinctBy(p => (p.Id, p.Version)).ToList();
    }

    private static int Index(IReadOnlyList<string> headers, string name)
    {
        for (int i = 0; i < headers.Count; i++)
        {
            if (headers[i].Equals(name, StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    /// <summary>Output without spinner frames and progress bars.</summary>
    public static string CleanOutput(string output)
    {
        var lines = output.Replace("\r\n", "\n").Split('\n')
            .Select(l => l[(l.LastIndexOf('\r') + 1)..].TrimEnd())
            .Where(l => l.Trim() is not ("" or "-" or "\\" or "|" or "/") && !l.Contains('█') && !l.Contains('▒'));
        return string.Join('\n', lines).Trim();
    }
}
