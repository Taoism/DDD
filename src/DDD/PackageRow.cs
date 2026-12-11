using System.ComponentModel;
using Avalonia.Media;
using DDD.Core.Packages;

namespace DDD;

public enum PackageWork
{
    None,
    Queued,
    Working,
    Done,
    RestartNeeded,
    Failed,
}

/// <summary>A winget or Chocolatey package as the package grids show it.</summary>
public sealed class PackageRow(PackageInfo package, bool installed) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public PackageInfo Package { get; } = package;

    /// <summary>For search results: the package is already on this PC.</summary>
    public bool IsInstalled { get; } = installed;

    public PackageWork Work { get; private set; }

    /// <summary>Last line of output while working; the result afterwards.</summary>
    public string Message { get; private set; } = "";

    /// <summary>Everything the package manager printed for the last install/upgrade.</summary>
    public string Output { get; set; } = "";

    public string Name => Package.Name;
    public string Id => Package.Id;
    public string Version => Package.Version;
    public string Available => Package.Available;
    public string Source => Package.Source;

    /// <summary>The pin, for the Pin column: pinned, blocked, 1.2.*.</summary>
    public string PinText => Package.Pin switch
    {
        DDD.Core.Packages.PinKind.Gating => Package.PinnedVersion,
        DDD.Core.Packages.PinKind.None => "",
        DDD.Core.Packages.PinKind.Blocking => "blocked",
        _ => "pinned", // a Chocolatey pin's version is in the details pane
    };

    /// <summary>Upgrade packages with an ordinary pin too (the tab's "Include pinned").</summary>
    public bool IncludePinned
    {
        get;
        set
        {
            if (field == value)
                return;
            field = value;
            foreach (string p in (string[])[nameof(StatusText), nameof(StatusBrush), nameof(CanAct), nameof(StatusOrder)])
                PropertyChanged?.Invoke(this, new(p));
        }
    }

    private bool Upgradable => Package.CanUpgrade(IncludePinned);

    /// <summary>Install (search result not on this PC) or upgrade (newer version, not held back by a pin).</summary>
    public bool CanAct => Package.Manageable && Work is not (PackageWork.Queued or PackageWork.Working)
        && (Package.FromSearch ? !IsInstalled : Upgradable) && Work is not (PackageWork.Done or PackageWork.RestartNeeded);

    /// <summary>Held back only by an ordinary pin: upgrading it on its own passes over the pin.</summary>
    public bool CanUpgradePastPin => !Package.FromSearch && Package.Manageable && Package.CanUpgrade(includePinned: true)
        && Work is not (PackageWork.Queued or PackageWork.Working or PackageWork.Done or PackageWork.RestartNeeded);

    /// <summary>Installed and from a source: it can be pinned or unpinned.</summary>
    public bool CanPin => !Package.FromSearch && Package.Manageable && Work is not (PackageWork.Queued or PackageWork.Working);

    public string ActionText => Package.FromSearch ? "Install" : "Upgrade";

    public string StatusText => Work switch
    {
        PackageWork.Queued => "Queued",
        PackageWork.Working => Package.FromSearch ? "Installing…" : "Upgrading…",
        PackageWork.Done => Package.FromSearch ? "Installed" : "Upgraded",
        PackageWork.RestartNeeded => "Done – restart",
        PackageWork.Failed => "Failed",
        _ when Package.FromSearch => IsInstalled ? "Installed" : "Not installed",
        _ when Upgradable => Package.Pinned ? "Upgrade (pinned)" : "Upgrade available",
        _ when Package.Pin == DDD.Core.Packages.PinKind.Blocking && Package.Available.Length > 0 => "Blocked",
        _ when Package.Pinned && Package.Available.Length > 0 => "Pinned",
        _ when !Package.Manageable => "Not from a source",
        _ when Package.Pinned => "Up to date · pinned",
        _ => "Up to date",
    };

    public IBrush StatusBrush => Work switch
    {
        PackageWork.Failed => FailBrush,
        PackageWork.Done or PackageWork.RestartNeeded => OkBrush,
        PackageWork.Queued or PackageWork.Working => BusyBrush,
        _ when Package.FromSearch => IsInstalled ? OkBrush : MutedBrush,
        _ when Upgradable => UpdateBrush,
        _ when !Package.Manageable || Package.Pinned => MutedBrush,
        _ => OkBrush,
    };

    /// <summary>Sort key: upgrades first, then up to date, then what the manager can't touch.</summary>
    public int StatusOrder => Upgradable ? 0 : Package.Pinned && Package.Available.Length > 0 ? 1 : Package.Manageable ? 2 : 3;

    private static readonly IBrush UpdateBrush = new SolidColorBrush(Color.Parse("#FFE0A040"));
    private static readonly IBrush OkBrush = new SolidColorBrush(Color.Parse("#FF5DB85D"));
    private static readonly IBrush FailBrush = new SolidColorBrush(Color.Parse("#FFE06060"));
    private static readonly IBrush BusyBrush = new SolidColorBrush(Color.Parse("#FF4FA8F5"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#FF8A8F98"));

    public void Set(PackageWork work, string message = "")
    {
        Work = work;
        Message = message;
        foreach (string p in (string[])[nameof(StatusText), nameof(StatusBrush), nameof(Message), nameof(CanAct), nameof(CanPin)])
            PropertyChanged?.Invoke(this, new(p));
    }

    public void SetMessage(string message)
    {
        Message = message;
        PropertyChanged?.Invoke(this, new(nameof(Message)));
    }

    public bool Matches(string filter) =>
        filter.Length == 0
        || Name.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Id.Contains(filter, StringComparison.OrdinalIgnoreCase)
        || Source.Contains(filter, StringComparison.OrdinalIgnoreCase);
}
