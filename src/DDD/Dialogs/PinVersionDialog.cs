using Avalonia.Controls;
using DDD.Core.Packages;

namespace DDD.Dialogs;

/// <summary>Asks for the versions a gating pin allows, such as 1.2.* (winget pin add --version).</summary>
public sealed class PinVersionDialog : DialogWindow
{
    private readonly TextBox _box;

    private PinVersionDialog(string what, string suggested) : base("Pin to versions", 440)
    {
        _box = new TextBox { Text = suggested, Classes = { "mono" } };
        SetBody(Column(10,
            Label($"Which versions may {what} be upgraded to?"),
            _box,
            Label("A version such as 1.2.3, or a wildcard as the last part: 1.2.* takes 1.2.4 and 1.2.10 but not 1.3. "
                + "Upgrade all keeps to it; nothing outside it is installed until you unpin.", muted: true)), "Pin");
        Opened += (_, _) =>
        {
            _box.Focus();
            _box.SelectAll();
        };
    }

    protected override async Task<bool> ValidateAsync()
    {
        string text = (_box.Text ?? "").Trim();
        if (PackageInfo.IsGate(text))
            return true;
        await MessageBox.ShowAsync(this, "Enter a version such as 1.2.3 or 1.2.*: letters, digits and dots, with * only as the last part.", MessageKind.Warning, "Pin to versions");
        return false;
    }

    /// <summary>The gate, or null when cancelled. <paramref name="installed"/> suggests "major.minor.*".</summary>
    public static async Task<string?> AskAsync(Window owner, string what, string installed)
    {
        var parts = installed.Split('.');
        string suggested = parts.Length >= 2 && parts.Take(2).All(p => p.Length > 0 && p.All(char.IsDigit)) ? $"{parts[0]}.{parts[1]}.*" : installed;
        var dialog = new PinVersionDialog(what, suggested);
        return await dialog.ShowDialog<bool>(owner) ? (dialog._box.Text ?? "").Trim() : null;
    }
}
