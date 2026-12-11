namespace DDD.Core.Packages;

/// <summary>
/// Chocolatey. Its limit-output mode (-r) prints "id|version[|available|pinned]", one per line.
/// Installing and upgrading need administrator rights: one prompt for the whole run.
/// </summary>
public sealed class ChocolateyManager : PackageManager
{
    public const string ManagerName = "Chocolatey";

    public override string Name => ManagerName;

    public override string? ExePath { get; } = FindOnPath("choco.exe",
        Path.Combine(Environment.GetEnvironmentVariable("ChocolateyInstall") ?? @"C:\ProgramData\chocolatey", "bin", "choco.exe"));

    public override async Task<List<PackageInfo>> ListInstalledAsync(CancellationToken ct)
    {
        var installed = RunAsync(["list", "-r"], ct);
        var outdated = RunAsync(["outdated", "-r", "--ignore-unfound"], ct);
        var pins = RunAsync(["pin", "list", "-r"], ct);
        await Task.WhenAll(installed, outdated, pins).ConfigureAwait(false);
        var newer = ParseOutdated((await outdated.ConfigureAwait(false)).Output);
        var pinned = ParsePins((await pins.ConfigureAwait(false)).Output);
        return ParseList((await installed.ConfigureAwait(false)).Output)
            .Select(p => newer.TryGetValue(p.Id, out var n) ? p with { Available = n.Available, Pin = n.Pin } : p)
            .Select(p => pinned.TryGetValue(p.Id, out string? v) ? p with { Pin = PinKind.Pinning, PinnedVersion = v } : p)
            .ToList();
    }

    /// <summary>choco pin list -r: "id|version" per pinned package.</summary>
    internal static Dictionary<string, string> ParsePins(string output)
    {
        var pins = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in Lines(output))
            pins[f[0]] = f[1];
        return pins;
    }

    public override async Task<List<PackageInfo>> SearchAsync(string query, CancellationToken ct)
    {
        query = CleanQuery(query);
        if (query.Length == 0)
            return [];
        var r = await RunAsync(["search", query, "-r", "--page-size", "100"], ct).ConfigureAwait(false);
        return ParseList(r.Output, fromSearch: true);
    }

    public override async Task<string> ShowAsync(PackageInfo package, CancellationToken ct)
    {
        if (!IsSafeId(package.Id))
            return "";
        var r = await RunAsync(["info", package.Id], ct).ConfigureAwait(false);
        return r.Output.Trim();
    }

    public override async Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> InstallOrUpgradeAsync(
        IReadOnlyList<PackageInfo> packages, bool includePinned, Action<PackageInfo, string>? onLine, CancellationToken ct) =>
        await RunEachAsync(packages.Where(p => p.FromSearch || p.CanUpgrade(includePinned)).ToList(),
            p => UpgradeArgs(p, includePinned), onLine, ct).ConfigureAwait(false);

    public override IReadOnlyList<PinKind> PinKinds { get; } = [PinKind.Pinning];

    public override async Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> PinAsync(
        IReadOnlyList<PackageInfo> packages, PinKind kind, string? version, CancellationToken ct)
    {
        if (version != null && !IsSafeVersion(version))
            throw new ArgumentException("Not a version: " + version, nameof(version));
        return await RunEachAsync(packages, p => PinArgs(p, kind, version), null, ct).ConfigureAwait(false);
    }

    /// <summary>choco pin add (the installed version, or <paramref name="version"/>) or, for None, choco pin remove.</summary>
    internal static string[] PinArgs(PackageInfo p, PinKind kind, string? version) => kind == PinKind.None
        ? ["pin", "remove", "--name=" + p.Id, "-y"]
        : version is { Length: > 0 } ? ["pin", "add", "--name=" + p.Id, "--version=" + version, "-y"] : ["pin", "add", "--name=" + p.Id, "-y"];

    /// <summary>--ignore-pinned (Chocolatey 2.3+) only for a pinned package the user chose to upgrade anyway.</summary>
    internal static string[] UpgradeArgs(PackageInfo p, bool includePinned) => p.FromSearch
        ? ["install", p.Id, "-y", "--no-progress"]
        : includePinned && p.Pinned ? ["upgrade", p.Id, "-y", "--no-progress", "--ignore-pinned"] : ["upgrade", p.Id, "-y", "--no-progress"];

    /// <summary>One choco command per package: directly when DDD runs as administrator, else in one elevated script.</summary>
    private async Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> RunEachAsync(
        IReadOnlyList<PackageInfo> packages, Func<PackageInfo, string[]> args, Action<PackageInfo, string>? onLine, CancellationToken ct)
    {
        string exe = ExePath ?? throw new InvalidOperationException("Chocolatey is not installed.");
        var list = packages.Where(p => IsSafeId(p.Id)).ToList();
        var results = new Dictionary<PackageInfo, ProcessRunner.Result>();
        if (list.Count == 0)
            return results;
        if (Environment.IsPrivilegedProcess)
        {
            foreach (var p in list)
                results[p] = await ProcessRunner.RunAsync(exe, args(p), line => onLine?.Invoke(p, line), ct).ConfigureAwait(false);
            return results;
        }
        var lines = list.Select(p => $"\"{exe}\" {string.Join(' ', args(p))}").ToList();
        var runs = await RunElevatedAsync(lines, "choco", ct).ConfigureAwait(false);
        if (runs == null)
            return null;
        for (int i = 0; i < list.Count; i++)
            results[list[i]] = runs[i];
        return results;
    }

    public override bool Succeeded(int exitCode) => exitCode is 0 or 1641 or 3010;

    public override bool RestartNeeded(ProcessRunner.Result result) =>
        result.ExitCode is 1641 or 3010 || result.Output.Contains("reboot", StringComparison.OrdinalIgnoreCase);

    private async Task<ProcessRunner.Result> RunAsync(string[] args, CancellationToken ct) =>
        await ProcessRunner.RunAsync(ExePath ?? throw new InvalidOperationException("Chocolatey is not installed."), args, null, ct).ConfigureAwait(false);

    internal static List<PackageInfo> ParseList(string output, bool fromSearch = false) =>
        Lines(output).Where(f => f.Length >= 2).Select(f => new PackageInfo
        {
            Manager = ManagerName,
            Name = f[0],
            Id = f[0],
            Version = f[1],
            Source = "chocolatey",
            FromSearch = fromSearch,
        }).ToList();

    internal static Dictionary<string, PackageInfo> ParseOutdated(string output) =>
        Lines(output).Where(f => f.Length >= 3).Select(f => new PackageInfo
        {
            Manager = ManagerName,
            Name = f[0],
            Id = f[0],
            Version = f[1],
            Available = f[2],
            Pin = f.Length > 3 && f[3].Equals("true", StringComparison.OrdinalIgnoreCase) ? PinKind.Pinning : PinKind.None,
            Source = "chocolatey",
        }).DistinctBy(p => p.Id, StringComparer.OrdinalIgnoreCase).ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);

    /// <summary>"a|b|c" lines whose first field is a package ID (skips warnings and notes).</summary>
    private static IEnumerable<string[]> Lines(string output) =>
        output.Replace("\r\n", "\n").Split('\n')
            .Select(l => l.Trim().Split('|'))
            .Where(f => f.Length >= 2 && IsSafeId(f[0]) && f[1].Length > 0 && char.IsDigit(f[1][0]));
}
