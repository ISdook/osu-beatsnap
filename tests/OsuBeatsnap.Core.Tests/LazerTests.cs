using System;
using System.Collections.Generic;
using System.IO;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Lazer;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class LazerTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();
    private string Files => Path.Combine(_dir, "osulazer", "files");

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    // a trimmed /json/v2 answer of tosu with osu!lazer in song select (paths are relative to folders.songs)
    private static string TosuJson(string client = "lazer", int state = 5, string checksum = "c0ffee", string songs = "C:\\\\lazer\\\\files")
        => @"{
  ""client"": """ + client + @""",
  ""server"": ""ppy.sh"",
  ""state"": { ""number"": " + state + @", ""name"": ""selectPlay"" },
  ""beatmap"": { ""checksum"": """ + checksum + @""", ""artist"": ""Some Artist"", ""title"": ""Test Song"", ""version"": ""Insane"",
                 ""stats"": { ""stars"": { ""total"": 4.2 } }, ""time"": { ""live"": 0 } },
  ""leaderboard"": [ { ""name"": ""x"" } ],
  ""folders"": { ""game"": ""C:\\\\lazer"", ""skin"": """", ""songs"": """ + songs + @""", ""beatmap"": """" },
  ""files"": { ""beatmap"": ""a/ab/abcdef"", ""background"": ""b/bc/bcdef0"", ""audio"": ""c/cd/cdef01"" },
  ""directPath"": { ""beatmapFile"": ""a/ab/abcdef"" }
}";

    [Fact]
    public void Tosu_ParsesTheFieldsThisAppUses()
    {
        var s = TosuHttpClient.Parse(TosuJson())!;
        Assert.NotNull(s);
        Assert.True(s.IsLazer);
        Assert.True(s.OnMapSelectScreen);
        Assert.Equal(5, s.State);
        Assert.Equal("C:\\lazer\\files", s.SongsFolder);
        Assert.Equal("a/ab/abcdef", s.BeatmapFile);
        Assert.Equal("c/cd/cdef01", s.AudioFile);
        Assert.Equal("b/bc/bcdef0", s.BackgroundFile);
        Assert.Equal("c0ffee", s.Checksum);
        Assert.Equal("Insane", s.Version);
    }

    [Theory]
    [InlineData(5, true)]     // song select
    [InlineData(11, true)]    // multiplayer lobby
    [InlineData(13, true)]    // multiplayer song select
    [InlineData(2, false)]    // playing
    [InlineData(0, false)]    // main menu
    public void Tosu_MapSelectStates(int state, bool expected) => Assert.Equal(expected, TosuHttpClient.Parse(TosuJson(state: state))!.OnMapSelectScreen);

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("{\"foo\": 1}")]
    public void Tosu_RejectsAnythingElse(string json) => Assert.Null(TosuHttpClient.Parse(json));

    [Fact]
    public void Tosu_UnreachableServer_IsNull()
        => Assert.Null(new TosuHttpClient("http://127.0.0.1:1/json/v2", timeoutMs: 300).TryRead());

    private TosuSnapshot WriteLazerMap(string checksum = "c0ffee", string version = "Insane")
    {
        void Put(string rel, byte[] bytes)
        {
            string p = Path.Combine(Files, rel.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(p)!);
            File.WriteAllBytes(p, bytes);
        }
        Put("a/ab/abcdef" + checksum, System.Text.Encoding.UTF8.GetBytes(TestMaps.Standard(version: version)));
        Put("c/cd/cdef01", new byte[] { 1, 2, 3, 4 });
        Put("b/bc/bcdef0", new byte[] { 0xFF, 0xD8, 5 });
        return new TosuSnapshot("lazer", 5, Files, "a/ab/abcdef" + checksum, "c/cd/cdef01", "b/bc/bcdef0", checksum, "Some Artist", "Test Song", version);
    }

    [Fact]
    public void Stager_CopiesTheMapAudioAndBackgroundUnderTheirRealNames()
    {
        var stager = new LazerMapStager(new OsuBeatmapParser(), Path.Combine(_dir, "staged"));
        string osu = stager.Stage(WriteLazerMap());

        string folder = Path.Combine(_dir, "staged", "c0ffee");
        Assert.Equal(folder, Path.GetDirectoryName(osu));
        Assert.Equal("Some Artist - Test Song Remix (Mapper) [Insane].osu", Path.GetFileName(osu));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(Path.Combine(folder, "audio.mp3")));
        Assert.Equal(new byte[] { 0xFF, 0xD8, 5 }, File.ReadAllBytes(Path.Combine(folder, "bg, name.jpg")));
        Assert.Equal("Insane", new OsuBeatmapParser().ParseFile(osu).Version);
    }

    [Fact]
    public void Stager_MissingLazerFile_Throws()
    {
        var snapshot = new TosuSnapshot("lazer", 5, Files, "x/xy/missing", "", "", "dead", "", "", "");
        Assert.Throws<FileNotFoundException>(() => new LazerMapStager(new OsuBeatmapParser(), Path.Combine(_dir, "staged")).Stage(snapshot));
    }

    private sealed class FakeTosu : ITosuClient
    {
        public TosuSnapshot? Next;
        public int Reads;
        public TosuSnapshot? TryRead() { Reads++; return Next; }
    }

    private sealed class Recorder
    {
        public readonly List<LazerStatus> Statuses = new List<LazerStatus>();
        public readonly List<bool> Select = new List<bool>();
        public readonly List<string> Maps = new List<string>();
    }

    private (LazerWatcher Watcher, FakeTosu Tosu, Recorder Rec, Func<bool> Running) Create(bool lazerRunning)
    {
        var tosu = new FakeTosu();
        var rec = new Recorder();
        bool running = lazerRunning;
        var watcher = new LazerWatcher(tosu, new LazerMapStager(new OsuBeatmapParser(), Path.Combine(_dir, "staged")), () => running, new InlineDispatcher());
        watcher.StatusChanged += rec.Statuses.Add;
        watcher.MapSelectScreenChanged += rec.Select.Add;
        watcher.BeatmapSelected += rec.Maps.Add;
        return (watcher, tosu, rec, () => running);
    }

    [Fact]
    public void Watcher_LazerNotRunning_NeverAsksTosu()
    {
        var (watcher, tosu, rec, _) = Create(lazerRunning: false);
        watcher.PollOnce(DateTime.UtcNow);
        Assert.Equal(0, tosu.Reads);
        Assert.Empty(rec.Maps);
        Assert.Equal(LazerStatus.NotRunning, watcher.Status);
    }

    [Fact]
    public void Watcher_LazerWithoutTosu_ReportsNoTosu()
    {
        var (watcher, tosu, rec, _) = Create(lazerRunning: true);
        watcher.PollOnce(DateTime.UtcNow);
        Assert.Equal(new[] { LazerStatus.NoTosu }, rec.Statuses.ToArray());
        Assert.Empty(rec.Maps);
    }

    [Fact]
    public void Watcher_FollowsTheSelection_OncePerMap_AndNotWhilePaused()
    {
        var (watcher, tosu, rec, _) = Create(lazerRunning: true);
        DateTime t = DateTime.UtcNow;
        tosu.Next = WriteLazerMap("aaa", "Insane");
        watcher.PollOnce(t);
        watcher.PollOnce(t = t.AddSeconds(1)); // same map: no second event
        Assert.Single(rec.Maps);
        Assert.Equal(LazerStatus.Following, watcher.Status);
        Assert.Equal(new[] { true }, rec.Select.ToArray());

        watcher.Paused = true;
        tosu.Next = WriteLazerMap("bbb", "Hard");
        watcher.PollOnce(t = t.AddSeconds(1));
        Assert.Single(rec.Maps);

        watcher.Paused = false;
        watcher.PollOnce(t = t.AddSeconds(1));
        Assert.Equal(2, rec.Maps.Count);
        Assert.Equal("Hard", new OsuBeatmapParser().ParseFile(rec.Maps[1]).Version);

        tosu.Next = tosu.Next with { State = 2 }; // playing
        watcher.PollOnce(t.AddSeconds(1));
        Assert.Equal(new[] { true, false }, rec.Select.ToArray());
        Assert.Equal(2, rec.Maps.Count);
    }

    [Fact]
    public void Watcher_IgnoresTosuWhenItReportsOsuStable()
    {
        var (watcher, tosu, rec, _) = Create(lazerRunning: true);
        tosu.Next = WriteLazerMap() with { Client = "stable" };
        watcher.PollOnce(DateTime.UtcNow);
        Assert.Empty(rec.Maps);
        Assert.Equal(LazerStatus.NoTosu, watcher.Status);
    }

    [Fact]
    public void DetachOnlineIds_WritesAStandaloneMap()
    {
        var doc = TestMaps.Parse(TestMaps.Standard());
        Assert.Equal(123, doc.BeatmapID);
        doc.DetachOnlineIds();
        string path = Path.Combine(_dir, "detached.osu");
        new OsuBeatmapParser().WriteFile(doc, path);
        var back = new OsuBeatmapParser().ParseFile(path);
        Assert.Equal(0, back.BeatmapID);
        Assert.Equal(-1, back.BeatmapSetID);
        Assert.Equal("Some Artist", back.Artist);
    }
}

public class LazerEditFolderTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private string Mount(string name, params (string File, string Text)[] files)
    {
        string dir = Path.Combine(_dir, "temp", name);
        Directory.CreateDirectory(dir);
        foreach (var (file, text) in files) File.WriteAllText(Path.Combine(dir, file), text);
        return dir;
    }

    [Fact]
    public void Find_MatchesTheMountedSetByTheMapsMd5()
    {
        string map = TestMaps.Standard(version: "Hard");
        string mounted = Mount(new string('a', 64), ("a.osu", TestMaps.Standard(version: "Easy")), ("b.osu", map));
        Mount(new string('b', 64), ("x.osu", TestMaps.Standard(version: "Other")));
        Mount("not-a-set-hash", ("b.osu", map));

        string md5 = LazerEditMounts.Md5(Path.Combine(mounted, "b.osu"));
        Assert.Equal(mounted, LazerEditMounts.Find(md5, Path.Combine(_dir, "temp")));
        Assert.Null(LazerEditMounts.Find("0123456789abcdef0123456789abcdef", Path.Combine(_dir, "temp")));
        Assert.Null(LazerEditMounts.Find("", Path.Combine(_dir, "temp")));
    }

    [Fact]
    public void Find_FallsBackToArtistTitleAndMapper_WhenNoFileHasTheMd5()
    {
        string mounted = Mount(new string('e', 64), ("x.osu", TestMaps.Standard(version: "Hard")));
        Mount(new string('f', 64), ("y.osu", TestMaps.Standard(version: "Hard").Replace("Creator:Mapper", "Creator:Someone else")));
        var hint = new LazerMapHint("Some Artist", "Test Song: Remix?", "Mapper");
        Assert.Equal(mounted, LazerEditMounts.Find("0123456789abcdef0123456789abcdef", Path.Combine(_dir, "temp"), hint));
        Assert.Null(LazerEditMounts.Find("0123456789abcdef0123456789abcdef", Path.Combine(_dir, "temp"), new LazerMapHint("Nobody", "Nothing", "Mapper")));
    }

    [Fact]
    public void Find_WithLogging_DoesNotThrowWithoutALog()
        => Assert.Null(LazerEditMounts.Find("0123456789abcdef0123456789abcdef", Path.Combine(_dir, "nope"), log: true));

    [Fact]
    public void Find_IgnoresOldFolders()
    {
        string map = TestMaps.Standard();
        string mounted = Mount(new string('c', 64), ("m.osu", map));
        Directory.SetLastWriteTimeUtc(mounted, DateTime.UtcNow.AddDays(-2));
        Assert.Null(LazerEditMounts.Find(LazerEditMounts.Md5(Path.Combine(mounted, "m.osu")), Path.Combine(_dir, "temp")));
    }

    [Fact]
    public void Stager_ChecksumOf_OnlyForItsOwnMaps()
    {
        var stager = new LazerMapStager(new OsuBeatmapParser(), Path.Combine(_dir, "staged"));
        Assert.Equal("c0ffee", stager.ChecksumOf(Path.Combine(_dir, "staged", "c0ffee", "map.osu")));
        Assert.Null(stager.ChecksumOf(Path.Combine(_dir, "Songs", "set", "map.osu")));
        Assert.Null(stager.ChecksumOf(null));
    }
}

public class AppLogTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void WritesLinesAndCrashReports()
    {
        OsuBeatsnap.Core.Logging.AppLog.Initialize(_dir);
        OsuBeatsnap.Core.Logging.AppLog.Info("hello log");
        string? crash = OsuBeatsnap.Core.Logging.AppLog.WriteCrashReport(new InvalidOperationException("boom"), "test", "9.9.9");
        Assert.Contains("hello log", File.ReadAllText(Path.Combine(_dir, "osu-beatsnap.log")));
        Assert.NotNull(crash);
        string text = File.ReadAllText(crash!);
        Assert.Contains("boom", text);
        Assert.Contains("version: 9.9.9", text);
        Assert.Contains("hello log", text);
    }
}
