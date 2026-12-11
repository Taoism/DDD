using DDD.Core.Packages;

namespace DDD.Tests;

public class PackageTests
{
    private const string WingetList =
        "\r   - \r   \\ \r" +
        "Name                     Id                         Version     Available    Source\r\n" +
        "-------------------------------------------------------------------------------------\r\n" +
        "7-Zip 26.00 (x64)        7zip.7zip                  26.00       26.01        winget\r\n" +
        "Example Game             ARP\\Machine\\X64\\Steam App 1 Unknown                  \r\n" +
        "画像ビューア             Example.Viewer             2.0                      winget\r\n" +
        "Long Name Cut Short Her… Example.LongName           1.0         1.1          winget\r\n";

    private const string WingetUpgrade =
        "Name           Id                   Version  Available Source\r\n" +
        "-------------------------------------------------------------\r\n" +
        "PowerShell 7   Microsoft.PowerShell 7.6.1    7.7.0     winget\r\n" +
        "2 upgrades available.\r\n" +
        "\r\n" +
        "The following packages have an upgrade available, but require explicit targeting for upgrade:\r\n" +
        "Name    Id            Version Available Source\r\n" +
        "----------------------------------------------\r\n" +
        "Git     Git.Git       2.53.0  2.54.0    winget\r\n";

    [Fact]
    public void Reads_winget_list()
    {
        var list = WingetManager.ParseList(WingetList);
        Assert.Equal(4, list.Count);

        var zip = list[0];
        Assert.Equal(("7-Zip 26.00 (x64)", "7zip.7zip", "26.00", "26.01", "winget"), (zip.Name, zip.Id, zip.Version, zip.Available, zip.Source));
        Assert.True(zip.HasUpgrade && zip.Manageable);

        Assert.Equal("Unknown", list[1].Version);
        Assert.False(list[1].Manageable); // installed outside winget: no source

        // wide characters take two screen cells; the columns after them still line up
        Assert.Equal(("画像ビューア", "Example.Viewer", "2.0", ""), (list[2].Name, list[2].Id, list[2].Version, list[2].Available));
        Assert.Equal("1.1", list[3].Available);
    }

    [Fact]
    public void Reads_every_table_and_skips_summaries()
    {
        var list = WingetManager.ParseList(WingetUpgrade);
        Assert.Equal(["Microsoft.PowerShell", "Git.Git"], list.Select(p => p.Id));
    }

    [Fact]
    public void Reads_winget_pins()
    {
        var pins = WingetManager.ParsePins(
            "Name        Id                   Version Source Pin type\r\n" +
            "--------------------------------------------------------\r\n" +
            "TreeSize    JAMSoftware.TreeSize 9.9     winget Blocking\r\n");
        Assert.Equal((PinKind.Blocking, ""), pins["jamsoftware.treesize"]);
        Assert.Single(pins);
    }

    [Fact]
    public void Reads_winget_pin_types_and_version_gates()
    {
        // the "Pinned version" column only appears once there is a gating pin
        var pins = WingetManager.ParsePins(
            "Name                  Id                   Version     Source Pin type Pinned version\r\n" +
            "-------------------------------------------------------------------------------------\r\n" +
            "TreeSize V9.9         JAMSoftware.TreeSize 9.9         winget Blocking \r\n" +
            "WireGuard             WireGuard.WireGuard  1.1.1       winget Gating   1.1.*\r\n" +
            "Git                   Git.Git              2.53.0      winget Pinning \r\n");
        Assert.Equal((PinKind.Blocking, ""), pins["JAMSoftware.TreeSize"]);
        Assert.Equal((PinKind.Gating, "1.1.*"), pins["WireGuard.WireGuard"]);
        Assert.Equal((PinKind.Pinning, ""), pins["Git.Git"]);
    }

    [Theory]
    [InlineData("1.2.*", "1.2.4", true)]
    [InlineData("1.2.*", "1.2.10", true)]
    [InlineData("1.2.*", "1.2", true)]
    [InlineData("1.2.*", "1.3.0", false)]
    [InlineData("1.2.*", "1.20.0", false)]
    [InlineData("1.2.3", "1.2.3", true)]
    [InlineData("1.2.3", "1.2.4", false)]
    [InlineData("", "1.0", false)]
    public void Version_gates(string gate, string version, bool allowed) => Assert.Equal(allowed, PackageInfo.GateAllows(gate, version));

    [Theory]
    [InlineData("1.2.*", true)]
    [InlineData("1.2.3", true)]
    [InlineData("26.00", true)]
    [InlineData("1.*.3", false)]
    [InlineData("1.2*", false)]
    [InlineData("*", false)]
    [InlineData("1.2 & calc", false)]
    [InlineData("", false)]
    public void Only_plain_gates_are_accepted(string gate, bool ok) => Assert.Equal(ok, PackageInfo.IsGate(gate));

    [Fact]
    public void Pins_decide_what_upgrade_all_takes()
    {
        PackageInfo P(PinKind pin, string gate = "") => new()
        {
            Manager = "winget", Name = "x", Id = "X.Y", Version = "1.2.3", Available = "1.2.9", Source = "winget", Pin = pin, PinnedVersion = gate,
        };
        Assert.True(P(PinKind.None).HasUpgrade);
        Assert.False(P(PinKind.Pinning).HasUpgrade);
        Assert.True(P(PinKind.Pinning).CanUpgrade(includePinned: true));
        Assert.False(P(PinKind.Blocking).CanUpgrade(includePinned: true));
        Assert.True(P(PinKind.Gating, "1.2.*").HasUpgrade);
        Assert.False(P(PinKind.Gating, "1.1.*").CanUpgrade(includePinned: true));
        Assert.False((P(PinKind.None) with { Available = "" }).CanUpgrade(includePinned: true));
    }

    [Fact]
    public void Winget_pin_commands()
    {
        var p = new PackageInfo { Manager = "winget", Name = "Git", Id = "Git.Git", Version = "2.53.0", Source = "winget" };
        Assert.Equal(["pin", "add", "--id", "Git.Git", "--exact", "--source", "winget", "--force"], WingetManager.PinArgs(p, PinKind.Pinning, null));
        Assert.Equal(["pin", "add", "--id", "Git.Git", "--exact", "--source", "winget", "--blocking", "--force"], WingetManager.PinArgs(p, PinKind.Blocking, null));
        Assert.Equal(["pin", "add", "--id", "Git.Git", "--exact", "--source", "winget", "--version", "2.53.*", "--force"], WingetManager.PinArgs(p, PinKind.Gating, "2.53.*"));
        Assert.Equal(["pin", "remove", "--id", "Git.Git", "--exact", "--source", "winget"], WingetManager.PinArgs(p, PinKind.None, null));
    }

    [Fact]
    public void Chocolatey_pins_and_ignore_pinned()
    {
        var pins = ChocolateyManager.ParsePins("Chocolatey v2.7.2\r\ngit|2.53.0\r\nnodejs-lts|24.11.0\r\n");
        Assert.Equal("24.11.0", pins["NodeJS-LTS"]);
        Assert.Equal(2, pins.Count);

        var p = new PackageInfo { Manager = "Chocolatey", Name = "git", Id = "git", Version = "2.53.0", Available = "2.54.0", Source = "chocolatey", Pin = PinKind.Pinning };
        Assert.Equal(["pin", "add", "--name=git", "-y"], ChocolateyManager.PinArgs(p, PinKind.Pinning, null));
        Assert.Equal(["pin", "add", "--name=git", "--version=2.53.0", "-y"], ChocolateyManager.PinArgs(p, PinKind.Pinning, "2.53.0"));
        Assert.Equal(["pin", "remove", "--name=git", "-y"], ChocolateyManager.PinArgs(p, PinKind.None, null));
        Assert.Equal(["upgrade", "git", "-y", "--no-progress", "--ignore-pinned"], ChocolateyManager.UpgradeArgs(p, includePinned: true));
        Assert.Equal(["upgrade", "git", "-y", "--no-progress"], ChocolateyManager.UpgradeArgs(p, includePinned: false));
        Assert.Equal(["upgrade", "git", "-y", "--no-progress"], ChocolateyManager.UpgradeArgs(p with { Pin = PinKind.None }, includePinned: true));
    }

    [Fact]
    public void Winget_output_loses_spinners_and_progress_bars()
    {
        string text = WingetManager.CleanOutput("Found Rclone [Rclone.Rclone]\r\n   - \r   \\ \r\n  ██████▒▒▒▒  5 MB / 10 MB\r\nSuccessfully installed\r\n");
        Assert.Equal("Found Rclone [Rclone.Rclone]\nSuccessfully installed", text);
    }

    [Fact]
    public void Reads_chocolatey_limit_output()
    {
        const string list = "Chocolatey v2.7.2\r\nbrave|1.100.62\r\nffmpeg|9.1.0\r\nWARNING: something|else\r\n2 packages installed.\r\n";
        const string outdated = "brave|1.100.62|1.101.63|false\r\nffmpeg|9.1.0|9.2.0|true\r\n";
        var installed = ChocolateyManager.ParseList(list);
        Assert.Equal(["brave", "ffmpeg"], installed.Select(p => p.Id));
        var newer = ChocolateyManager.ParseOutdated(outdated);
        Assert.Equal("1.101.63", newer["BRAVE"].Available);
        Assert.False(newer["brave"].Pinned);
        Assert.True(newer["ffmpeg"].Pinned);
        Assert.False(newer["ffmpeg"].HasUpgrade);
    }

    [Theory]
    [InlineData("Microsoft.PowerShell", true)]
    [InlineData("Notepad++.Notepad++", true)]
    [InlineData("9NBLGGH4NNS1", true)]
    [InlineData("dotnet-10.0-desktopruntime", true)]
    [InlineData(@"ARP\Machine\X64\Steam", false)]
    [InlineData("a&calc", false)]
    [InlineData("x\"y", false)]
    [InlineData("%PATH%", false)]
    [InlineData("", false)]
    public void Only_plain_ids_reach_a_command_line(string id, bool safe) => Assert.Equal(safe, PackageManager.IsSafeId(id));

    [Fact]
    public void Search_text_is_cleaned() => Assert.Equal("vlc media player", PackageManager.CleanQuery("  vlc \"media\" & player%  "));

    [Fact]
    public void Truncated_ids_are_not_acted_on()
    {
        var p = new PackageInfo { Manager = "winget", Name = "x", Id = "Example.VeryLongPackageId…", Source = "winget" };
        Assert.False(p.Manageable);
    }
}
