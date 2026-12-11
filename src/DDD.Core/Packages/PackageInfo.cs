namespace DDD.Core.Packages;

/// <summary>How a package is held back from upgrades.</summary>
public enum PinKind
{
    None,

    /// <summary>Left out of "upgrade all"; can still be upgraded on purpose ("include pinned").</summary>
    Pinning,

    /// <summary>Never upgraded until the pin is removed (winget --blocking).</summary>
    Blocking,

    /// <summary>Upgraded only to versions matching <see cref="PackageInfo.PinnedVersion"/>, e.g. 1.2.* (winget --version).</summary>
    Gating,
}

/// <summary>One package as winget or Chocolatey lists it.</summary>
public sealed record PackageInfo
{
    /// <summary>"winget" or "Chocolatey".</summary>
    public required string Manager { get; init; }

    public required string Name { get; init; }

    public required string Id { get; init; }

    /// <summary>Installed version (or, in search results, the repository's version).</summary>
    public string Version { get; init; } = "";

    /// <summary>Newer version the package manager offers; empty when none.</summary>
    public string Available { get; init; } = "";

    /// <summary>Where it comes from (winget, msstore, chocolatey…); empty for apps the manager only sees installed.</summary>
    public string Source { get; init; } = "";

    /// <summary>The package manager's pin on it, if any.</summary>
    public PinKind Pin { get; init; }

    /// <summary>For a gating pin: the versions it may go to (1.2.*); for a Chocolatey pin: the pinned version.</summary>
    public string PinnedVersion { get; init; } = "";

    /// <summary>Pinned: the package manager won't upgrade it with the rest.</summary>
    public bool Pinned => Pin != PinKind.None;

    /// <summary>True for search results (not installed).</summary>
    public bool FromSearch { get; init; }

    /// <summary>A newer version that "upgrade all" takes: not pinned, or gated to a range the new version is in.</summary>
    public bool HasUpgrade => CanUpgrade(includePinned: false);

    /// <summary>
    /// Upgradable. With <paramref name="includePinned"/> an ordinary pin is passed over too (winget names the package
    /// explicitly, Chocolatey gets --ignore-pinned); a blocking pin never is, and a gating pin only within its range.
    /// </summary>
    public bool CanUpgrade(bool includePinned) => Available.Length > 0 && Pin switch
    {
        PinKind.None => true,
        PinKind.Pinning => includePinned,
        PinKind.Gating => GateAllows(PinnedVersion, Available),
        _ => false,
    };

    /// <summary>A gate a gating pin can take: 1.2.3 or 1.2.*, the wildcard only as a whole last part.</summary>
    public static bool IsGate(string text) =>
        PackageManager.IsSafeVersion(text) && (!text.Contains('*') || (text.EndsWith(".*", StringComparison.Ordinal) && text.IndexOf('*') == text.Length - 1));

    /// <summary>True when <paramref name="version"/> is in a gate such as "1.2.*" or "1.2.3".</summary>
    public static bool GateAllows(string gate, string version)
    {
        gate = gate.Trim();
        if (gate.Length == 0)
            return false;
        if (gate.EndsWith('*'))
        {
            string prefix = gate[..^1];
            return prefix.Length == 0 || version.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                || (prefix.EndsWith('.') && version.Equals(prefix[..^1], StringComparison.OrdinalIgnoreCase));
        }
        return version.Equals(gate, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The manager can act on it: it comes from a source and its ID wasn't cut short in the listing.
    /// winget lists apps it didn't install (ARP\…, MSIX\…) without a source; those can't be upgraded with it.
    /// </summary>
    public bool Manageable => Source.Length > 0 && !Id.EndsWith('…') && PackageManager.IsSafeId(Id);

    /// <summary>"pinned", "blocked", "pinned to 1.2.*".</summary>
    public string PinText => Pin switch
    {
        PinKind.Pinning => PinnedVersion.Length > 0 ? $"pinned at {PinnedVersion}" : "pinned",
        PinKind.Blocking => "blocked",
        PinKind.Gating => $"pinned to {PinnedVersion}",
        _ => "",
    };
}
