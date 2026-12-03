using System;
using System.IO;
using OsuBeatsnap.Core.Persistence;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class VersionConfigStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "osubeatsnap-tests-" + Guid.NewGuid().ToString("N"));

    public VersionConfigStoreTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Write(string content)
    {
        string path = Path.Combine(_dir, "version.txt");
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void MissingFile_FallsBackToDefaults()
    {
        var store = new VersionConfigStore(Path.Combine(_dir, "nope.txt"));
        Assert.Null(store.CurrentVersion);
        Assert.Equal("osu!beatsnap", store.TitleText);
        Assert.True(store.CheckForUpdates);
    }

    [Fact]
    public void ReadsVersionAndFlag()
    {
        var store = new VersionConfigStore(Write("current version: 1.8.0\ncheck for updates: false\n"));
        Assert.Equal("1.8.0", store.CurrentVersion);
        Assert.Equal("osu!beatsnap 1.8.0", store.TitleText);
        Assert.False(store.CheckForUpdates);
    }

    [Fact]
    public void SetCheckForUpdates_PreservesOtherLines()
    {
        string path = Write("current version: 1.8.0\ncheck for updates: true\nextra: keep me\n");
        var store = new VersionConfigStore(path);
        store.SetCheckForUpdates(false);
        string text = File.ReadAllText(path);
        Assert.Contains("current version: 1.8.0", text);
        Assert.Contains("check for updates: false", text);
        Assert.Contains("extra: keep me", text);
        Assert.False(new VersionConfigStore(path).CheckForUpdates);
    }

    [Fact]
    public void SetCheckForUpdates_AddsLineWhenAbsent()
    {
        string path = Write("current version: 1.8.0\n");
        new VersionConfigStore(path).SetCheckForUpdates(true);
        Assert.Contains("check for updates: true", File.ReadAllText(path));
    }
}
