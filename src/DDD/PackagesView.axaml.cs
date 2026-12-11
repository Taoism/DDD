using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using DDD.Core.Packages;
using DDD.Dialogs;

namespace DDD;

/// <summary>
/// One package manager's tab: what it installed (with newer versions), a search of its repository,
/// and install/upgrade. winget runs as the user; Chocolatey asks once for administrator rights.
/// </summary>
public sealed partial class PackagesView : UserControl
{
    private readonly PackageManager? _manager;
    private readonly bool _demo;
    private readonly Settings? _settings;
    private List<PackageRow> _installed = [];
    private List<PackageRow>? _search;
    private string _searchQuery = "";
    private CancellationTokenSource? _loadCts;
    private CancellationTokenSource? _showCts;
    private bool _working;
    private bool _loaded;

    public PackagesView() => InitializeComponent(); // designer

    public PackagesView(PackageManager manager, bool demo, Settings settings)
    {
        _manager = manager;
        _demo = demo;
        _settings = settings;
        InitializeComponent();
        IncludePinnedCheck.IsChecked = settings.IncludePinned.Contains(manager.Name, StringComparer.OrdinalIgnoreCase);
        ToolTip.SetTip(IncludePinnedCheck, manager is ChocolateyManager
            ? "Upgrade pinned packages too (choco upgrade --ignore-pinned, Chocolatey 2.3 or later); the pins stay"
            : "Upgrade packages with an ordinary pin too; blocked packages and versions outside a version pin stay as they are");
        BlockOneItem.IsVisible = manager.PinKinds.Contains(PinKind.Blocking);
        GateOneItem.IsVisible = manager.PinKinds.Contains(PinKind.Gating);
        QueryBox.PlaceholderText = "Filter, or search…";
        ToolTip.SetTip(QueryBox, $"Typing filters the installed packages; Enter or Search looks the text up in {manager.Name}'s repository");
        UpgradesOnlyCheck.IsChecked = false;
        if (manager is ChocolateyManager)
            PackagesGrid.Columns[2].IsVisible = false; // Chocolatey's listing has no titles: the name is the ID
        ShowEmpty("Reading packages…", $"Asking {manager.Name} what is installed and what's newer.");
    }

    public PackageManager Manager => _manager!;

    private bool IncludePinned => IncludePinnedCheck.IsChecked == true;

    /// <summary>The package (ID) selected once the list is read: --select, for screenshots.</summary>
    public string? SelectOnLoad { get; set; }

    /// <summary>Packages with an upgrade, once listed (for the tab header).</summary>
    public int UpgradeCount => _installed.Count(r => r.CanAct);

    /// <summary>Raised when the list or the upgrade count changes.</summary>
    public event EventHandler? Changed;

    private Window? Owner => TopLevel.GetTopLevel(this) as Window;

    /// <summary>Lists the installed packages the first time the tab is shown.</summary>
    public async Task EnsureLoadedAsync()
    {
        if (!_loaded)
            await LoadAsync();
    }

    // ---------- listing ----------

    private async Task LoadAsync()
    {
        _loaded = true;
        if (_loadCts != null)
            await _loadCts.CancelAsync();
        using var cts = _loadCts = new CancellationTokenSource();
        RefreshButton.IsEnabled = false;
        StatusText.Text = $"Reading {Manager.Name} packages…";
        try
        {
            var list = _demo ? Demo.Packages(Manager.Name) : await Task.Run(() => Manager.ListInstalledAsync(cts.Token), cts.Token);
            _installed = list.Select(p => new PackageRow(p, installed: true) { IncludePinned = IncludePinned }).ToList();
            _search = null;
            ShowCounts();
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            StatusText.Text = $"{Manager.Name} could not list packages: {ex.Message}";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
            if (ReferenceEquals(_loadCts, cts))
                _loadCts = null;
        }
        RefreshGrid();
        Changed?.Invoke(this, EventArgs.Empty);
        if (SelectOnLoad is { } id)
        {
            SelectOnLoad = null;
            PackagesGrid.SelectedItem = (PackagesGrid.ItemsSource as IEnumerable<PackageRow>)?
                .FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        }
    }

    private void ShowCounts()
    {
        int upgrades = UpgradeCount;
        int pinned = _installed.Count(r => r.Package.Pinned);
        int held = _installed.Count(r => r.Package.Available.Length > 0 && !r.CanAct && r.Package.Pinned);
        int outside = _installed.Count(r => !r.Package.Manageable);
        StatusText.Text = $"{_installed.Count} installed · {upgrades} upgrade{(upgrades == 1 ? "" : "s")}"
            + (pinned > 0 ? $" · {pinned} pinned" + (held > 0 ? $" ({held} held back)" : "") : "")
            + (outside > 0 ? $" · {outside} outside {Manager.Name}" : "");
    }

    private void RefreshGrid()
    {
        string filter = _search == null ? (QueryBox.Text ?? "").Trim() : "";
        bool upgradesOnly = UpgradesOnlyCheck.IsChecked == true && _search == null;
        var rows = (_search ?? _installed)
            .Where(r => r.Matches(filter) && (!upgradesOnly || r.Package.Available.Length > 0))
            .OrderBy(r => _search == null ? r.StatusOrder : 0)
            .ThenBy(r => _search == null ? r.Name : "", StringComparer.OrdinalIgnoreCase)
            .ToList();
        PackagesGrid.ItemsSource = rows;
        RefreshText.Text = _search == null ? "Refresh" : "Back to installed";
        UpgradesOnlyCheck.IsEnabled = _search == null;
        if (rows.Count == 0)
        {
            if (_search != null)
                ShowEmpty("Nothing found", $"{Manager.Name} has no package matching “{_searchQuery}”.");
            else if (filter.Length > 0)
                ShowEmpty("No match", $"No installed package matches “{filter}”. Press Enter to search {Manager.Name} instead.");
            else if (upgradesOnly)
                ShowEmpty("All up to date", $"{Manager.Name} has no newer version of anything installed.");
            else
                ShowEmpty("No packages", $"{Manager.Name} lists nothing installed.");
        }
        else
        {
            EmptyState.IsVisible = false;
        }
        UpdateButtons();
    }

    private void ShowEmpty(string title, string text)
    {
        EmptyTitle.Text = title;
        EmptyText.Text = text;
        EmptyState.IsVisible = true;
    }

    private List<PackageRow> Selection => PackagesGrid.SelectedItems?.OfType<PackageRow>().ToList() ?? [];

    private void UpdateButtons()
    {
        int all = _installed.Count(r => r.CanAct);
        var selected = Selection.Where(r => r.CanAct).ToList();
        UpgradeAllButton.IsEnabled = !_working && all > 0;
        UpgradeAllText.Text = _working ? "Working…" : all > 0 ? $"Upgrade all ({all})" : "Upgrade all";
        UpgradeAllButton.IsVisible = _search == null;
        string verb = _search != null ? "Install" : "Upgrade";
        ActSelectedButton.IsEnabled = !_working && selected.Count > 0;
        ActSelectedText.Text = selected.Count > 1 ? $"{verb} selected ({selected.Count})" : $"{verb} selected";
        ActMenuItem.Header = verb;
        ActMenuItem.IsEnabled = ActSelectedButton.IsEnabled;
        var pinnable = Selection.Where(r => r.CanPin).ToList();
        bool pinOk = !_working;
        PinSeparator.IsVisible = PinMenuItem.IsVisible = UnpinMenuItem.IsVisible = _search == null;
        BlockMenuItem.IsVisible = GateMenuItem.IsVisible = false;
        if (_search == null)
        {
            BlockMenuItem.IsVisible = Manager.PinKinds.Contains(PinKind.Blocking);
            GateMenuItem.IsVisible = Manager.PinKinds.Contains(PinKind.Gating);
        }
        PinMenuItem.IsEnabled = BlockMenuItem.IsEnabled = GateMenuItem.IsEnabled = pinOk && pinnable.Count > 0;
        UnpinMenuItem.IsEnabled = pinOk && pinnable.Any(r => r.Package.Pinned);
        SearchButton.IsEnabled = !_working;
        RefreshButton.IsEnabled = !_working && _loadCts == null;
    }

    // ---------- toolbar ----------

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (_search != null)
        {
            _search = null;
            QueryBox.Text = "";
            RefreshGrid();
            return;
        }
        await LoadAsync();
    }

    private void OnIncludePinnedChanged(object? sender, RoutedEventArgs e)
    {
        if (_manager == null || _settings == null)
            return;
        _settings.IncludePinned.RemoveAll(n => n.Equals(Manager.Name, StringComparison.OrdinalIgnoreCase));
        if (IncludePinned)
            _settings.IncludePinned.Add(Manager.Name);
        _settings.Save();
        foreach (var r in _installed)
            r.IncludePinned = IncludePinned;
        if (_loadCts == null && _loaded)
            ShowCounts();
        RefreshGrid();
        if (Current is { } row)
            ShowWork(row);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void OnFilterChanged(object? sender, RoutedEventArgs e)
    {
        if (_manager != null)
            RefreshGrid();
    }

    private void OnQueryChanged(object? sender, TextChangedEventArgs e)
    {
        if (_manager != null && _search == null)
            RefreshGrid();
    }

    private async void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            await SearchAsync();
        }
        else if (e.Key == Key.Escape && _search != null)
        {
            e.Handled = true;
            OnRefreshClick(sender, e);
        }
    }

    private async void OnSearchClick(object? sender, RoutedEventArgs e) => await SearchAsync();

    private async Task SearchAsync()
    {
        string query = PackageManager.CleanQuery(QueryBox.Text ?? "");
        if (query.Length == 0 || _working)
            return;
        if (_loadCts != null)
            await _loadCts.CancelAsync();
        using var cts = _loadCts = new CancellationTokenSource();
        SearchButton.IsEnabled = false;
        StatusText.Text = $"Searching {Manager.Name} for “{query}”…";
        try
        {
            var found = _demo ? Demo.Search(Manager.Name, query) : await Task.Run(() => Manager.SearchAsync(query, cts.Token), cts.Token);
            var installedIds = _installed.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _search = found.Select(p => new PackageRow(p, installedIds.Contains(p.Id))).ToList();
            _searchQuery = query;
            StatusText.Text = $"{_search.Count} found for “{query}”" + (_search.Count >= 100 ? " (first 100)" : "") + " · Escape goes back";
        }
        catch (OperationCanceledException)
        {
            return;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            StatusText.Text = "Search failed: " + ex.Message;
        }
        finally
        {
            SearchButton.IsEnabled = true;
            if (ReferenceEquals(_loadCts, cts))
                _loadCts = null;
        }
        RefreshGrid();
    }

    // ---------- details ----------

    private PackageRow? Current => PackagesGrid.SelectedItem as PackageRow;

    private async void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        UpdateButtons();
        await ShowDetailsAsync(Current);
    }

    private async Task ShowDetailsAsync(PackageRow? row)
    {
        DetailPane.IsVisible = row != null;
        DetailEmpty.IsVisible = row == null;
        if (row == null)
            return;
        DetailTitle.Text = row.Name;
        FactId.Text = row.Id;
        FactVersion.Text = row.Version;
        FactAvailable.Text = row.Available.Length > 0 ? row.Available : "–";
        FactSource.Text = row.Source.Length > 0 ? row.Source : "installed outside " + Manager.Name;
        FactPin.Text = row.Package.FromSearch ? "–" : row.Package.Pin switch
        {
            PinKind.Pinning => "pinned: left out of Upgrade all" + (row.Package.PinnedVersion.Length > 0 ? $" (at {row.Package.PinnedVersion})" : ""),
            PinKind.Blocking => "blocked: no upgrades until unpinned",
            PinKind.Gating => $"only versions {row.Package.PinnedVersion}",
            _ => "none",
        };
        ShowWork(row);

        if (_showCts != null)
        {
            await _showCts.CancelAsync();
            _showCts.Dispose();
        }
        var cts = _showCts = new CancellationTokenSource();
        if (row.Output.Length > 0)
        {
            InfoHeader.Text = Manager.Name.ToUpperInvariant() + " OUTPUT";
            DetailInfo.Text = row.Output;
            return;
        }
        InfoHeader.Text = "ABOUT THIS PACKAGE";
        DetailInfo.Text = "Asking " + Manager.Name + "…";
        try
        {
            string info = _demo ? Demo.Show(row.Package) : await Task.Run(() => Manager.ShowAsync(row.Package, cts.Token), cts.Token);
            if (ReferenceEquals(Current, row))
                DetailInfo.Text = info.Length > 0 ? Core.TextTools.Cut(info, 6000) : "No details.";
        }
        catch (OperationCanceledException)
        {
            // another package was selected
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            DetailInfo.Text = ex.Message;
        }
    }

    private void ShowWork(PackageRow row)
    {
        ActOneButton.IsVisible = (row.CanAct || row.CanUpgradePastPin) && !_working;
        ActOneText.Text = row.ActionText + (row.Package.Pinned && !row.Package.FromSearch ? " (pinned)" : "");
        PinOneButton.IsVisible = row.CanPin && !_working;
        UnpinOneButton.IsVisible = row.CanPin && row.Package.Pinned && !_working;
        string message = row.Work == PackageWork.None ? "" : row.StatusText + (row.Message.Length > 0 ? " – " + row.Message : "");
        WorkMessage.Text = message;
        WorkMessage.IsVisible = message.Length > 0;
        WorkMessage.Foreground = row.StatusBrush;
    }

    private async void OnCopyIdClick(object? sender, RoutedEventArgs e)
    {
        if (Current is { } row && TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
            await Avalonia.Input.Platform.ClipboardExtensions.SetTextAsync(clipboard, row.Id);
    }

    // ---------- install / upgrade ----------

    private async void OnUpgradeAllClick(object? sender, RoutedEventArgs e) => await RunAsync(_installed.Where(r => r.CanAct).ToList());

    private async void OnActSelectedClick(object? sender, RoutedEventArgs e) => await RunAsync(Selection.Where(r => r.CanAct).ToList());

    private async void OnActOneClick(object? sender, RoutedEventArgs e)
    {
        // one package picked on purpose: an ordinary pin doesn't stop it
        if (Current is { } row && (row.CanAct || row.CanUpgradePastPin))
            await RunAsync([row], includePinned: true);
    }

    private async Task RunAsync(List<PackageRow> rows) => await RunAsync(rows, IncludePinned);

    private async Task RunAsync(List<PackageRow> rows, bool includePinned)
    {
        if (rows.Count == 0 || _working || Owner is not { } owner)
            return;
        if (_demo)
        {
            await MessageBox.ShowAsync(owner, "This is the demo: nothing is installed. Run DDD without --demo.", MessageKind.Info, "DDD");
            return;
        }
        bool install = rows[0].Package.FromSearch;
        string verb = install ? "Install" : "Upgrade";
        var text = new System.Text.StringBuilder($"{verb} {rows.Count} package(s) with {Manager.Name}?\n\n");
        text.Append(Manager is ChocolateyManager
            ? "Chocolatey needs administrator rights: Windows asks once, then the packages are done one after another.\n\n"
            : "winget runs the installers quietly one after another; an installer that needs administrator rights asks for them.\n\n");
        foreach (var r in rows)
        {
            text.Append("• ").Append(r.Name).Append("  ").Append(install ? r.Version : $"{r.Version} → {r.Package.Available}");
            if (r.Package.Pinned && !install)
                text.Append("  (").Append(r.Package.PinText).Append(')');
            text.Append('\n');
        }
        if (!await MessageBox.ConfirmAsync(owner, text.ToString().TrimEnd(), verb, $"{verb} packages"))
            return;

        _working = true;
        UpdateButtons();
        foreach (var r in rows)
            r.Set(PackageWork.Queued);
        var byPackage = rows.ToDictionary(r => r.Package);
        PackageInfo? last = null;
        StatusText.Text = $"{(install ? "Installing" : "Upgrading")} {rows.Count} package(s)…";
        try
        {
            var results = await Task.Run(() => Manager.InstallOrUpgradeAsync(rows.Select(r => r.Package).ToList(), includePinned, (p, line) =>
            {
                string shown = WingetManager.CleanOutput(line);
                if (shown.Length == 0)
                    return;
                Dispatcher.UIThread.Post(() =>
                {
                    var row = byPackage[p];
                    if (!ReferenceEquals(last, p))
                    {
                        if (last != null && byPackage[last].Work == PackageWork.Working)
                            byPackage[last].Set(PackageWork.Queued); // finished; the result comes at the end
                        last = p;
                        row.Set(PackageWork.Working);
                        StatusText.Text = $"{(install ? "Installing" : "Upgrading")} {row.Name}…";
                    }
                    row.SetMessage(Core.TextTools.Cut(shown, 160));
                    if (ReferenceEquals(Current, row))
                        ShowWork(row);
                });
            }, CancellationToken.None), CancellationToken.None);

            if (results == null)
            {
                foreach (var r in rows)
                    r.Set(PackageWork.None, "Not done: the administrator prompt was declined.");
            }
            else
            {
                foreach (var r in rows)
                {
                    if (!results.TryGetValue(r.Package, out var result))
                    {
                        r.Set(PackageWork.Failed, $"{Manager.Name} can't manage this package.");
                        continue;
                    }
                    r.Output = result.Output;
                    if (Manager.Succeeded(result.ExitCode))
                        r.Set(Manager.RestartNeeded(result) ? PackageWork.RestartNeeded : PackageWork.Done, Manager.RestartNeeded(result) ? "Restart Windows to finish." : "");
                    else
                        r.Set(PackageWork.Failed, $"exit code {result.ExitCode} (0x{result.ExitCode:X8}); the output is below.");
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            foreach (var r in rows.Where(r => r.Work is PackageWork.Queued or PackageWork.Working))
                r.Set(PackageWork.Failed, ex.Message);
        }
        finally
        {
            _working = false;
        }

        int done = rows.Count(r => r.Work is PackageWork.Done or PackageWork.RestartNeeded);
        StatusText.Text = $"{done} of {rows.Count} {(install ? "installed" : "upgraded")}"
            + (rows.Any(r => r.Work == PackageWork.RestartNeeded) ? " · restart Windows to finish" : "")
            + (done < rows.Count ? " · select a line to see why" : "");
        UpdateButtons();
        if (Current is { } current)
            await ShowDetailsAsync(current);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---------- pins ----------

    private async void OnPinSelectedClick(object? sender, RoutedEventArgs e)
    {
        if (sender is MenuItem { Tag: string tag })
            await PinAsync(Selection.Where(r => r.CanPin).ToList(), Enum.Parse<PinKind>(tag));
    }

    private async void OnPinOneClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string tag } && Current is { CanPin: true } row)
            await PinAsync([row], Enum.Parse<PinKind>(tag));
    }

    private async Task PinAsync(List<PackageRow> rows, PinKind kind)
    {
        if (kind == PinKind.None)
            rows = rows.Where(r => r.Package.Pinned).ToList();
        if (rows.Count == 0 || _working || Owner is not { } owner)
            return;
        string? version = null;
        if (kind == PinKind.Gating)
        {
            version = await PinVersionDialog.AskAsync(owner, rows.Count == 1 ? rows[0].Name : $"these {rows.Count} packages", rows[0].Version);
            if (version == null)
                return;
        }
        if (_demo)
        {
            await MessageBox.ShowAsync(owner, "This is the demo: nothing is pinned. Run DDD without --demo.", MessageKind.Info, "DDD");
            return;
        }

        _working = true;
        UpdateButtons();
        if (Current is { } current)
            ShowWork(current);
        string doing = kind == PinKind.None ? "Unpinning" : "Pinning";
        StatusText.Text = $"{doing} {(rows.Count == 1 ? rows[0].Name : rows.Count + " packages")}…"
            + (Manager is ChocolateyManager && !Environment.IsPrivilegedProcess ? " (Chocolatey asks for administrator rights)" : "");
        string? problem = null;
        try
        {
            var results = await Task.Run(() => Manager.PinAsync(rows.Select(r => r.Package).ToList(), kind, version, CancellationToken.None), CancellationToken.None);
            if (results == null)
            {
                problem = "Nothing was changed: the administrator prompt was declined.";
            }
            else
            {
                var failed = rows.Where(r => !results.TryGetValue(r.Package, out var res) || !Manager.PinSucceeded(res)).ToList();
                if (failed.Count > 0)
                {
                    problem = string.Join("\n\n", failed.Select(r => r.Name + ":\n"
                        + (results.TryGetValue(r.Package, out var res) ? Core.TextTools.Cut(res.Output, 600) : $"{Manager.Name} can't manage this package.")));
                }
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception or IOException)
        {
            problem = ex.Message;
        }
        finally
        {
            _working = false;
        }
        if (problem != null)
            await MessageBox.ShowAsync(owner, problem, MessageKind.Warning, kind == PinKind.None ? "Unpin" : "Pin");
        var keep = rows.Select(r => r.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        await LoadAsync();
        // select the same packages again so the details pane shows the new pin
        var again = (PackagesGrid.ItemsSource as IEnumerable<PackageRow>)?.Where(r => keep.Contains(r.Id)).ToList() ?? [];
        if (again.Count > 0)
            PackagesGrid.SelectedItem = again[0];
    }
}
