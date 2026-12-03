using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Lazer;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class TosuInstallerTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void ParseLatest_PicksTheWindowsZip()
    {
        const string json = @"{ ""tag_name"": ""v4.12.0"", ""assets"": [
            { ""name"": ""tosu-linux-v4.12.0.zip"", ""browser_download_url"": ""https://x/linux.zip"" },
            { ""name"": ""tosu-windows-v4.12.0.zip"", ""browser_download_url"": ""https://x/windows.zip"" } ] }";
        var latest = TosuInstaller.ParseLatest(json)!.Value;
        Assert.Equal("v4.12.0", latest.Tag);
        Assert.Equal("https://x/windows.zip", latest.ZipUrl);
    }

    [Theory]
    [InlineData(@"{ ""tag_name"": ""v4"", ""assets"": [ { ""name"": ""tosu-linux.zip"", ""browser_download_url"": ""u"" } ] }")]
    [InlineData(@"{ ""message"": ""API rate limit exceeded"" }")]
    [InlineData("junk")]
    public void ParseLatest_WithoutAWindowsZip_IsNull(string json) => Assert.Null(TosuInstaller.ParseLatest(json));

    [Fact]
    public void Install_UnpacksTosuExe_EvenFromASubFolder_AndRecordsTheVersion()
    {
        string zip = Path.Combine(_dir, "tosu-windows.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        {
            using (var w = new StreamWriter(archive.CreateEntry("tosu-v4/tosu.exe").Open())) w.Write("MZ fake exe");
            using (var w = new StreamWriter(archive.CreateEntry("../evil.txt").Open())) w.Write("nope");
        }
        var installer = new TosuInstaller(Path.Combine(_dir, "tosu"));
        installer.Install("v4.12.0", new Uri(zip).AbsoluteUri);

        Assert.True(installer.IsInstalled);
        Assert.Equal("MZ fake exe", File.ReadAllText(installer.ExePath));
        Assert.Equal("v4.12.0", installer.InstalledTag);
        Assert.False(File.Exists(Path.Combine(_dir, "evil.txt")));
        Assert.False(File.Exists(Path.Combine(_dir, "tosu", "download.zip")));
    }

    [Fact]
    public void Install_RejectsAZipWithoutTosu()
    {
        string zip = Path.Combine(_dir, "other.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var w = new StreamWriter(archive.CreateEntry("readme.txt").Open())) w.Write("x");
        var installer = new TosuInstaller(Path.Combine(_dir, "tosu"));
        Assert.Throws<InvalidDataException>(() => installer.Install("v1", new Uri(zip).AbsoluteUri));
        Assert.False(installer.IsInstalled);
    }

    [Fact]
    public void WriteConfig_SetsTheQuietOptions_AndKeepsTheRest()
    {
        var installer = new TosuInstaller(_dir);
        File.WriteAllLines(installer.ConfigPath, new[] { "OPEN_DASHBOARD_ON_STARTUP=true", "SERVER_PORT=24050", "POLL_RATE=150" });
        installer.WriteConfig();
        var lines = File.ReadAllLines(installer.ConfigPath);
        Assert.Contains("OPEN_DASHBOARD_ON_STARTUP=false", lines);
        Assert.Contains("ENABLE_AUTOUPDATE=false", lines);
        Assert.Contains("ENABLE_INGAME_OVERLAY=false", lines);
        Assert.Contains("SERVER_PORT=24050", lines);
        Assert.Contains("POLL_RATE=150", lines);
        Assert.Single(lines.Where(l => l.StartsWith("OPEN_DASHBOARD_ON_STARTUP=")));
    }

    private sealed class NoTosu : ITosuClient
    {
        public TosuSnapshot? TryRead() => null;
    }

    [Fact]
    public void Watcher_StartsTheOwnTosu_WhenLazerRunsWithoutOne_AtMostEvery20Seconds()
    {
        int starts = 0;
        var watcher = new LazerWatcher(new NoTosu(), new LazerMapStager(new OsuBeatmapParser(), Path.Combine(_dir, "staged")),
            () => true, new InlineDispatcher(), () => { starts++; return true; });
        DateTime t = DateTime.UtcNow;
        watcher.PollOnce(t);
        Assert.Equal(1, starts);
        Assert.Equal(LazerStatus.StartingTosu, watcher.Status);
        watcher.PollOnce(t.AddSeconds(5));
        Assert.Equal(1, starts);
        Assert.Equal(LazerStatus.StartingTosu, watcher.Status);
        watcher.PollOnce(t.AddSeconds(21));
        Assert.Equal(2, starts);
    }

    [Fact]
    public void Watcher_ReportsNoTosu_WhenItCannotBeStarted()
    {
        var watcher = new LazerWatcher(new NoTosu(), new LazerMapStager(new OsuBeatmapParser(), Path.Combine(_dir, "staged")),
            () => true, new InlineDispatcher(), () => false);
        watcher.PollOnce(DateTime.UtcNow);
        Assert.Equal(LazerStatus.NoTosu, watcher.Status);
    }
}
