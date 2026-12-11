using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace DDD.Core.Packages;

/// <summary>winget or Chocolatey: list what is installed and what's newer, search, show details, install and upgrade.</summary>
public abstract partial class PackageManager
{
    /// <summary>"winget" or "Chocolatey".</summary>
    public abstract string Name { get; }

    /// <summary>Full path of the program, or null when it isn't installed.</summary>
    public abstract string? ExePath { get; }

    public bool IsInstalled => ExePath != null;

    /// <summary>Installed packages, with the newer version where there is one.</summary>
    public abstract Task<List<PackageInfo>> ListInstalledAsync(CancellationToken ct);

    /// <summary>Packages in the manager's repositories matching <paramref name="query"/>.</summary>
    public abstract Task<List<PackageInfo>> SearchAsync(string query, CancellationToken ct);

    /// <summary>The manager's description of one package (publisher, homepage, release notes…).</summary>
    public abstract Task<string> ShowAsync(PackageInfo package, CancellationToken ct);

    /// <summary>
    /// Installs (search results) or upgrades (installed) the packages one after another. Results per package;
    /// null when the user declined the administrator prompt. <paramref name="includePinned"/> upgrades packages
    /// with an ordinary pin too (never blocking pins).
    /// </summary>
    public abstract Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> InstallOrUpgradeAsync(
        IReadOnlyList<PackageInfo> packages, bool includePinned, Action<PackageInfo, string>? onLine, CancellationToken ct);

    /// <summary>The kinds of pin the manager knows (winget: pinning, blocking, gating; Chocolatey: pinning).</summary>
    public abstract IReadOnlyList<PinKind> PinKinds { get; }

    /// <summary>
    /// Pins the packages (<paramref name="kind"/> None removes their pins). <paramref name="version"/> is the gate
    /// for a gating pin (1.2.*). Results per package; null when the administrator prompt was declined.
    /// </summary>
    public abstract Task<IReadOnlyDictionary<PackageInfo, ProcessRunner.Result>?> PinAsync(
        IReadOnlyList<PackageInfo> packages, PinKind kind, string? version, CancellationToken ct);

    /// <summary>True when the pin command worked.</summary>
    public virtual bool PinSucceeded(ProcessRunner.Result result) => result.ExitCode == 0;

    /// <summary>True when the exit code means it worked (perhaps with a restart pending).</summary>
    public abstract bool Succeeded(int exitCode);

    public abstract bool RestartNeeded(ProcessRunner.Result result);

    public static IReadOnlyList<PackageManager> All { get; } = [new WingetManager(), new ChocolateyManager()];

    /// <summary>Package IDs are passed to programs and, for Chocolatey, written into a cmd script: plain characters only.</summary>
    public static bool IsSafeId(string id) => id.Length is > 0 and <= 200 && SafeIdRegex().IsMatch(id);

    /// <summary>A version or gate (1.2.*) that can go onto a command line and into a cmd script.</summary>
    public static bool IsSafeVersion(string version) => version.Length is > 0 and <= 64 && SafeVersionRegex().IsMatch(version);

    /// <summary>Search text goes onto a command line: no quotes or cmd specials.</summary>
    public static string CleanQuery(string query) =>
        string.Join(' ', new string(query.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '.' or '-' or '_' or '+').ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries));

    protected static string? FindOnPath(string exe, params string[] knownPlaces)
    {
        foreach (string place in knownPlaces)
        {
            if (File.Exists(place))
                return place;
        }
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                string path = Path.Combine(dir.Trim().Trim('"'), exe);
                if (File.Exists(path))
                    return path;
            }
            catch (ArgumentException)
            {
                // odd PATH entry
            }
        }
        return null;
    }

    /// <summary>
    /// Runs the commands in one elevated cmd script (one administrator prompt), each logging its output
    /// and exit code. Returns null when the prompt was declined.
    /// </summary>
    protected static async Task<IReadOnlyList<ProcessRunner.Result>?> RunElevatedAsync(IReadOnlyList<string> commandLines, string name, CancellationToken ct)
    {
        string work = Path.Combine(Path.GetTempPath(), "DDD", name + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(work);
        var logs = commandLines.Select((_, i) => Path.Combine(work, $"step{i + 1}.log")).ToList();
        var sb = new StringBuilder("@echo off\r\n");
        for (int i = 0; i < commandLines.Count; i++)
        {
            sb.Append(commandLines[i]).Append(" > \"").Append(logs[i]).Append("\" 2>&1\r\n");
            sb.Append("echo DDD-EXIT %errorlevel% >> \"").Append(logs[i]).Append("\"\r\n");
        }
        string script = Path.Combine(work, "run.cmd");
        await File.WriteAllTextAsync(script, sb.ToString(), Encoding.ASCII, ct).ConfigureAwait(false);

        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
        {
            UseShellExecute = true,
            Verb = "runas",
            WindowStyle = ProcessWindowStyle.Hidden,
            Arguments = $"/d /c \"\"{script}\"\"",
            WorkingDirectory = work,
        };
        Process? process;
        try
        {
            process = Process.Start(psi);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return null;
        }
        if (process == null)
            throw new InvalidOperationException("The script did not start.");
        using (process)
            await process.WaitForExitAsync(ct).ConfigureAwait(false);

        var results = new List<ProcessRunner.Result>();
        foreach (string log in logs)
        {
            string text = File.Exists(log) ? await File.ReadAllTextAsync(log, ct).ConfigureAwait(false) : "";
            var m = ExitRegex().Match(text);
            int code = m.Success ? int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture) : -1;
            results.Add(new ProcessRunner.Result(code, ExitRegex().Replace(text, "").Trim()));
        }
        return results;
    }

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeIdRegex();

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._+\-]*\*?$|^\*$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex SafeVersionRegex();

    [GeneratedRegex(@"DDD-EXIT\s+(-?\d+)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ExitRegex();
}
