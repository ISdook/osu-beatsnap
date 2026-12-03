using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Audio;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.StarRating;
using Xunit;

namespace OsuBeatsnap.Core.Tests;

public class OszBeatmapExporterTests : IDisposable
{
    private const string ExpectedOsuName = "Some Artist - Test Song Remix (Mapper) [Insane 1.1x (165bpm)].osu";

    private readonly string _root = TestMaps.TempDir();
    private readonly string _songs;
    private readonly string _temp;
    private readonly string _songDir;
    private readonly string _originalPath;

    public OszBeatmapExporterTests()
    {
        _songs = Path.Combine(_root, "Songs");
        _temp = Path.Combine(_root, "tmp");
        _songDir = Path.Combine(_songs, "456 Some Artist - Test Song feat. X");
        Directory.CreateDirectory(_songDir);
        Directory.CreateDirectory(Path.Combine(_songDir, "sb"));
        _originalPath = TestMaps.WriteMap(_songDir, "Some Artist - Test Song Remix (Mapper) [Insane].osu", TestMaps.Standard());
        File.WriteAllBytes(Path.Combine(_songDir, "audio.mp3"), new byte[] { 1, 2, 3, 4, 5 });
        File.WriteAllBytes(Path.Combine(_songDir, "bg, name.jpg"), new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 9, 9 });
        File.WriteAllBytes(Path.Combine(_songDir, "sb", "sb.png"), new byte[] { 8, 8, 8 });
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, true); } catch (IOException) { }
    }

    // ---- fakes ------------------------------------------------------------------------------------------------------

    private sealed class FakeAudio : IAudioProcessor
    {
        public readonly List<AudioGenerationRequest> Requests = new List<AudioGenerationRequest>();
        public Func<AudioGenerationRequest, Task>? Behaviour;
        public Task GenerateAsync(AudioGenerationRequest request, CancellationToken ct)
        {
            Requests.Add(request);
            if (Behaviour != null) return Behaviour(request);
            File.WriteAllBytes(request.OutputMp3Path, new byte[] { 42, 42, 42 });
            return Task.FromResult(true);
        }
    }

    private sealed class FakeLauncher : IOszLauncher
    {
        public readonly List<string> Opened = new List<string>();
        public Dictionary<string, byte[]>? EntriesAtLaunch;
        public List<string> EntryNamesAtLaunch = new List<string>();
        public Exception? Throw;
        public void Open(string oszPath)
        {
            if (Throw != null) throw Throw;
            Opened.Add(oszPath);
            EntryNamesAtLaunch = new List<string>();
            EntriesAtLaunch = new Dictionary<string, byte[]>();
            using (var zip = ZipFile.OpenRead(oszPath))
                foreach (var e in zip.Entries)
                {
                    EntryNamesAtLaunch.Add(e.FullName);
                    using (var s = e.Open()) using (var ms = new MemoryStream()) { s.CopyTo(ms); EntriesAtLaunch[e.FullName] = ms.ToArray(); }
                }
        }
    }

    private sealed class FixedStars : IStarRatingCalculator
    {
        public Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct) => Task.FromResult(StarRatingResult.Failed);
    }

    private sealed class Rig
    {
        public BeatmapEditorController Controller = null!;
        public FakeAudio Audio = null!;
        public FakeLauncher Launcher = null!;
        public OszBeatmapExporter Exporter = null!;
    }

    private Rig CreateRig(FakeAudio? audio = null, FakeLauncher? launcher = null)
    {
        var rig = new Rig { Audio = audio ?? new FakeAudio(), Launcher = launcher ?? new FakeLauncher() };
        var parser = new OsuBeatmapParser();
        rig.Exporter = new OszBeatmapExporter(parser, rig.Audio, rig.Launcher, () => _songs, _temp);
        rig.Controller = new BeatmapEditorController(parser, new FixedStars(), rig.Exporter);
        rig.Controller.LoadBeatmap(_originalPath);
        Assert.Equal(EditorState.Ready, rig.Controller.State);
        return rig;
    }

    private static BeatmapDocument ParseEntry(FakeLauncher launcher, string name)
        => new OsuBeatmapParser().ParseText(new UTF8EncodingNoBom().GetString(launcher.EntriesAtLaunch![name]).TrimStart('\uFEFF'), "");

    private sealed class UTF8EncodingNoBom : System.Text.UTF8Encoding { public UTF8EncodingNoBom() : base(false) { } }

    private string[] LeftoverWorkDirs() => Directory.Exists(_temp) ? Directory.GetDirectories(_temp).Where(d => Path.GetFileName(d).StartsWith("run-")).ToArray() : new string[0];

    // ---- happy path -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task GeneratesNewOsuAndAudioAndBundlesTheWholeFolder()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        var result = await rig.Controller.GenerateBeatmapAsync();

        Assert.Equal(ExpectedOsuName, result.OsuFileName);
        Assert.Equal("audio 1.100x.mp3", result.AudioFilename);
        Assert.True(result.AudioGenerated);
        Assert.False(result.PreDoubleTime);
        Assert.Single(rig.Launcher.Opened);
        Assert.Equal(result.OszPath, rig.Launcher.Opened[0]);
        Assert.Equal("456 Some Artist - Test Song feat. X.osz", Path.GetFileName(result.OszPath)); // dots in the folder name survive
        Assert.True(File.Exists(result.OszPath));

        var names = rig.Launcher.EntryNamesAtLaunch;
        Assert.Contains("Some Artist - Test Song Remix (Mapper) [Insane].osu", names);   // untouched sibling diff
        Assert.Contains("audio.mp3", names);
        Assert.Contains("bg, name.jpg", names);
        Assert.Contains("sb/sb.png", names);                                               // sub folders keep forward slashes
        Assert.Contains(ExpectedOsuName, names);
        Assert.Contains("audio 1.100x.mp3", names);
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(new byte[] { 42, 42, 42 }, rig.Launcher.EntriesAtLaunch!["audio 1.100x.mp3"]);
        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 9, 9 }, rig.Launcher.EntriesAtLaunch["bg, name.jpg"]);

        // the new difficulty is a valid, rescaled, tagged map pointing at the new audio
        var generated = ParseEntry(rig.Launcher, ExpectedOsuName);
        Assert.Equal("Insane 1.1x (165bpm)", generated.Version);
        Assert.True(generated.HasOsuBeatsnapTag);
        Assert.Equal("audio 1.100x.mp3", generated.AudioFilename);
        Assert.Equal(123, generated.BeatmapID);
        Assert.Equal(165m, generated.Bpm);

        // the song folder itself is never modified by the export
        Assert.False(File.Exists(Path.Combine(_songDir, ExpectedOsuName)));
        Assert.False(File.Exists(Path.Combine(_songDir, "audio 1.100x.mp3")));
        Assert.Empty(LeftoverWorkDirs());
        Assert.Equal(EditorState.Ready, rig.Controller.State);
    }

    [Fact]
    public async Task AudioIsRequestedWithTheUserRateAndOptions()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        rig.Controller.SetChangePitch(true);
        rig.Controller.SetHighQualityMp3s(true);
        var result = await rig.Controller.GenerateBeatmapAsync();

        var request = rig.Audio.Requests.Single();
        Assert.Equal(Path.Combine(_songDir, "audio.mp3"), request.InputPath);
        Assert.Equal(1.1m, request.Multiplier);
        Assert.False(request.PreDoubleTime);
        Assert.True(request.ChangePitch);
        Assert.True(request.HighQuality);
        Assert.Equal("audio 1.100x (pitch raised).mp3", result.AudioFilename);
        Assert.False(request.OutputMp3Path.StartsWith(_songDir)); // generated outside the song folder
    }

    [Fact]
    public async Task RateOfOnePointZeroWithOtherChangesReusesTheOriginalAudio()
    {
        var rig = CreateRig();
        rig.Controller.SetHP(7m);
        var result = await rig.Controller.GenerateBeatmapAsync();

        Assert.Empty(rig.Audio.Requests);
        Assert.False(result.AudioGenerated);
        Assert.Equal("audio.mp3", result.AudioFilename);
        Assert.Contains("Some Artist - Test Song Remix (Mapper) [Insane HP7].osu", rig.Launcher.EntryNamesAtLaunch);
        Assert.Equal(1, rig.Launcher.EntryNamesAtLaunch.Count(n => n == "audio.mp3"));
    }

    [Fact]
    public async Task NoSpinnersRemovesThemFromTheExportedMap()
    {
        var rig = CreateRig();
        rig.Controller.SetNoSpinners(true);
        await rig.Controller.GenerateBeatmapAsync();
        const string name = "Some Artist - Test Song Remix (Mapper) [Insane nospin].osu";
        Assert.Contains(name, rig.Launcher.EntryNamesAtLaunch);
        Assert.Contains("Some Artist - Test Song Remix (Mapper) [Insane].osu", rig.Launcher.EntryNamesAtLaunch);   // the original diff is kept
        var generated = ParseEntry(rig.Launcher, name);
        Assert.Equal("Insane nospin", generated.Version);
        Assert.DoesNotContain(generated.Working.HitObjects, h => h.IsSpinner);
        Assert.Equal(4, generated.Working.HitObjects.Count);
        // and the original file's bytes inside the .osz are the untouched original
        Assert.Contains("Version:Insane\r\n", new UTF8EncodingNoBom().GetString(rig.Launcher.EntriesAtLaunch!["Some Artist - Test Song Remix (Mapper) [Insane].osu"]).Replace("\n", "\r\n").Replace("\r\r\n", "\r\n"));
    }

    // ---- regeneration -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task RegeneratingWithTheAudioAlreadyInTheFolderSkipsTheAudioPipeline()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await rig.Controller.GenerateBeatmapAsync();
        Assert.Single(rig.Audio.Requests);

        // osu! imported the .osz: the generated files now live in the song folder
        File.WriteAllBytes(Path.Combine(_songDir, "audio 1.100x.mp3"), new byte[] { 42, 42, 42 });
        File.WriteAllText(Path.Combine(_songDir, ExpectedOsuName), "old generated content");

        var result = await rig.Controller.GenerateBeatmapAsync();

        Assert.Single(rig.Audio.Requests);       // no second soundstretch/LAME run
        Assert.False(result.AudioGenerated);
        var names = rig.Launcher.EntryNamesAtLaunch;
        Assert.Equal(1, names.Count(n => n == ExpectedOsuName));        // replaced, not duplicated
        Assert.Equal(1, names.Count(n => n == "audio 1.100x.mp3"));
        Assert.NotEqual("old generated content", new UTF8EncodingNoBom().GetString(rig.Launcher.EntriesAtLaunch![ExpectedOsuName]));
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task ExistingGeneratedOsuIsReplacedEvenWhenTheAudioMustBeRegenerated()
    {
        File.WriteAllText(Path.Combine(_songDir, ExpectedOsuName), "stale");
        File.WriteAllBytes(Path.Combine(_songDir, "AUDIO 1.100X.MP3"), new byte[] { 1 }); // different case: still counts as the same entry on Windows
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await rig.Controller.GenerateBeatmapAsync();
        var names = rig.Launcher.EntryNamesAtLaunch;
        Assert.Equal(names.Count, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public async Task OszFilesAreNotNestedAndSameFolderRegenerationOverwritesTheOldOsz()
    {
        File.WriteAllBytes(Path.Combine(_songDir, "left over.osz"), new byte[] { 1 });
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        var first = await rig.Controller.GenerateBeatmapAsync();
        Assert.DoesNotContain("left over.osz", rig.Launcher.EntryNamesAtLaunch);
        var second = await rig.Controller.GenerateBeatmapAsync();
        Assert.Equal(first.OszPath, second.OszPath);
        Assert.True(File.Exists(second.OszPath));
    }

    [Fact]
    public async Task StaleOszFilesAreSweptOnTheNextExport()
    {
        var rig = CreateRig();
        Directory.CreateDirectory(rig.Exporter.OszDirectory);
        string old = Path.Combine(rig.Exporter.OszDirectory, "ancient.osz");
        string fresh = Path.Combine(rig.Exporter.OszDirectory, "fresh.osz");
        File.WriteAllBytes(old, new byte[] { 1 }); File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3));
        File.WriteAllBytes(fresh, new byte[] { 1 });
        rig.Controller.SetHP(6m);
        await rig.Controller.GenerateBeatmapAsync();
        Assert.False(File.Exists(old));
        Assert.True(File.Exists(fresh));
    }

    // ---- DoubleTime pre-compensation --------------------------------------------------------------------------------

    [Fact]
    public async Task ArAboveTenTriggersPreDoubleTimeAndSlowsMapAndAudio()
    {
        var rig = CreateRig();
        rig.Controller.SetAR(10.5m);
        var result = await rig.Controller.GenerateBeatmapAsync();

        Assert.True(result.PreDoubleTime);
        Assert.Equal("audio 1.000x withDT.mp3", result.AudioFilename);
        var request = rig.Audio.Requests.Single();
        Assert.Equal(1m, request.Multiplier);
        Assert.True(request.PreDoubleTime);

        string osuName = rig.Launcher.EntryNamesAtLaunch.Single(n => n.Contains("1x (150bpm)"));
        var generated = ParseEntry(rig.Launcher, osuName);
        Assert.Equal("Insane 1x (150bpm) AR10.5", generated.Version);
        Assert.Equal(9.3m, generated.ApproachRate);                         // 10.5 slowed by 1/1.5
        var expectedTimes = TestMaps.Parse(TestMaps.Standard());
        expectedTimes.SetRate(1m / 1.5m);
        Assert.Equal(expectedTimes.Working.HitObjects[0].Time, generated.Working.HitObjects[0].Time);
        Assert.True(generated.Working.HitObjects[0].Time > 1000);           // slower map: later timestamps
        Assert.Equal(100m, Math.Round(generated.Bpm));                       // 150 bpm / 1.5
    }

    [Fact]
    public async Task OdAboveTenAlsoTriggersPreDoubleTime()
    {
        var rig = CreateRig();
        rig.Controller.SetOD(10.4m);
        var result = await rig.Controller.GenerateBeatmapAsync();
        Assert.True(result.PreDoubleTime);
        Assert.Contains("withDT", result.AudioFilename);
        Assert.Single(rig.Audio.Requests);
    }

    [Fact]
    public async Task PreDoubleTimeAtHigherRateUsesTheUserRateForTheAudioRequest()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.5m);   // AR 9 -> 10.3 => preDT
        var result = await rig.Controller.GenerateBeatmapAsync();
        Assert.True(result.PreDoubleTime);
        var request = rig.Audio.Requests.Single();
        Assert.Equal(1.5m, request.Multiplier);
        Assert.True(request.PreDoubleTime);
        Assert.Equal("audio 1.500x withDT.mp3", result.AudioFilename);
    }

    // ---- manifest ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task GeneratedMp3IsRecordedInTheManifestOnce()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await rig.Controller.GenerateBeatmapAsync();
        string manifest = Path.Combine(_songs, Mp3ManifestStore.FileName);
        string expected = Path.Combine("456 Some Artist - Test Song feat. X", "audio 1.100x.mp3") + " | " + Path.Combine(_songDir, ExpectedOsuName);
        Assert.Equal(new[] { expected }, File.ReadAllLines(manifest));

        File.WriteAllBytes(Path.Combine(_songDir, "audio 1.100x.mp3"), new byte[] { 42 }); // imported
        await rig.Controller.GenerateBeatmapAsync();                                        // reuse
        Assert.Equal(new[] { expected }, File.ReadAllLines(manifest));                      // same pair: not duplicated
    }

    [Fact]
    public async Task ReusingAnMp3ForADifferentDifficultyRecordsThatDifficultyToo()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await rig.Controller.GenerateBeatmapAsync();
        File.WriteAllBytes(Path.Combine(_songDir, "audio 1.100x.mp3"), new byte[] { 42 });
        rig.Controller.SetHP(7m);                                                           // different version name, same audio
        await rig.Controller.GenerateBeatmapAsync();
        var lines = File.ReadAllLines(Path.Combine(_songs, Mp3ManifestStore.FileName));
        Assert.Equal(2, lines.Length);
        Assert.Contains("HP7", lines[1]);
    }

    [Fact]
    public async Task NoManifestWhenTheAudioIsNotChanged()
    {
        var rig = CreateRig();
        rig.Controller.SetHP(7m);
        await rig.Controller.GenerateBeatmapAsync();
        Assert.False(File.Exists(Path.Combine(_songs, Mp3ManifestStore.FileName)));
    }

    // ---- failures ---------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AudioFailureLeavesNoOszNoTempFilesNoManifestAndReturnsToReady()
    {
        var audio = new FakeAudio { Behaviour = r => throw new InvalidOperationException("soundstretch failed (exit code 1)") };
        var rig = CreateRig(audio);
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Controller.GenerateBeatmapAsync());

        Assert.Equal(EditorState.Ready, rig.Controller.State);
        Assert.Empty(rig.Launcher.Opened);
        Assert.Empty(LeftoverWorkDirs());
        Assert.False(Directory.Exists(Path.Combine(_temp, "osz")) && Directory.GetFiles(Path.Combine(_temp, "osz")).Any());
        Assert.False(File.Exists(Path.Combine(_songs, Mp3ManifestStore.FileName)));
        Assert.Equal(1.1m, rig.Controller.BpmRate);   // editing state survives the failure
    }

    [Fact]
    public async Task MissingOriginalAudioFileBubblesUpAsFileNotFound()
    {
        File.Delete(Path.Combine(_songDir, "audio.mp3"));
        var audio = new FakeAudio { Behaviour = r => throw new FileNotFoundException("audio file not found", r.InputPath) };
        var rig = CreateRig(audio);
        rig.Controller.ApplyBpmMultiplier(1.2m);
        await Assert.ThrowsAsync<FileNotFoundException>(() => rig.Controller.GenerateBeatmapAsync());
        Assert.Equal(EditorState.Ready, rig.Controller.State);
    }

    [Fact]
    public async Task LauncherFailureDeletesTheOszAndStillRecoversTheUi()
    {
        var launcher = new FakeLauncher { Throw = new System.ComponentModel.Win32Exception("no association for .osz") };
        var rig = CreateRig(launcher: launcher);
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await Assert.ThrowsAsync<System.ComponentModel.Win32Exception>(() => rig.Controller.GenerateBeatmapAsync());
        Assert.Equal(EditorState.Ready, rig.Controller.State);
        string oszDir = Path.Combine(_temp, "osz");
        Assert.False(Directory.Exists(oszDir) && Directory.GetFiles(oszDir, "*.osz").Any());
        Assert.Empty(LeftoverWorkDirs());
        Assert.False(File.Exists(Path.Combine(_songs, Mp3ManifestStore.FileName)));
    }

    [Fact]
    public async Task CancellationBeforeStartThrowsAndLeavesNothing()
    {
        var parser = new OsuBeatmapParser();
        var audio = new FakeAudio();
        var exporter = new OszBeatmapExporter(parser, audio, new FakeLauncher(), () => _songs, _temp);
        var original = parser.ParseFile(_originalPath);
        var request = new BeatmapExportRequest(original.Clone(), original, false, false, false);
        using (var cts = new CancellationTokenSource())
        {
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => exporter.ExportAsync(request, cts.Token));
        }
        Assert.Empty(LeftoverWorkDirs());
        Assert.Empty(audio.Requests);
    }

    // ---- locale -----------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public async Task OutputIsIdenticalUnderAnyProcessCulture(string culture)
    {
        async Task<string> Run(string name)
        {
            var saved = CultureInfo.DefaultThreadCurrentCulture;
            try
            {
                CultureInfo.DefaultThreadCurrentCulture = new CultureInfo(name);
                CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo(name);
                var rig = CreateRig();
                rig.Controller.ApplyBpmMultiplier(1.1m);
                rig.Controller.SetAR(9.7m);
                await rig.Controller.GenerateBeatmapAsync();
                string osu = rig.Launcher.EntryNamesAtLaunch.Single(n => n.Contains("1.1x"));
                return new UTF8EncodingNoBom().GetString(rig.Launcher.EntriesAtLaunch![osu]);
            }
            finally
            {
                CultureInfo.DefaultThreadCurrentCulture = saved;
                CultureInfo.DefaultThreadCurrentUICulture = saved;
            }
        }
        string reference = await Run("en-US");
        Assert.Equal(reference, await Run(culture));
        Assert.Contains("ApproachRate:9.7", reference);
    }

    [Fact]
    public async Task AnExportThatWouldReplaceTheOriginalDifficultyIsRefused()
    {
        var parser = new OsuBeatmapParser();
        var exporter = new OszBeatmapExporter(parser, new FakeAudio(), new FakeLauncher(), () => _songs, _temp);
        var original = parser.ParseFile(_originalPath);
        original.Tags = "tag1";                                  // original is untagged and nothing about the new map differs
        var request = new BeatmapExportRequest(original.Clone(), original, false, false, false);
        // identical settings => identical file name as the original (the UI disables Create Map in this state; this is the safety net)
        await Assert.ThrowsAsync<InvalidOperationException>(() => exporter.ExportAsync(request, CancellationToken.None));
        Assert.Empty(LeftoverWorkDirs());
    }

    // ---- maps outside the Songs folder (osu!lazer, opened .osz/.osu files) ---------------------------------------------

    [Fact]
    public async Task OutsideTheSongsFolder_OnlyTheNewDifficultyIsExported_WithoutOnlineIds()
    {
        string lazerDir = Path.Combine(_root, "lazer", "0123abcd");
        Directory.CreateDirectory(lazerDir);
        string original = TestMaps.WriteMap(lazerDir, "Some Artist - Test Song Remix (Mapper) [Insane].osu", TestMaps.Standard());
        TestMaps.WriteMap(lazerDir, "other diff.osu", TestMaps.Standard(version: "Hard"));
        File.WriteAllBytes(Path.Combine(lazerDir, "audio.mp3"), new byte[] { 1, 2, 3 });
        File.WriteAllBytes(Path.Combine(lazerDir, "bg, name.jpg"), new byte[] { 0xFF, 0xD8, 7 });

        var launcher = new FakeLauncher();
        var parser = new OsuBeatmapParser();
        var exporter = new OszBeatmapExporter(parser, new FakeAudio(), launcher, () => _songs, _temp);
        var controller = new BeatmapEditorController(parser, new FixedStars(), exporter);
        controller.LoadBeatmap(original);
        controller.ApplyBpmMultiplier(1.1m);
        var result = await controller.GenerateBeatmapAsync();

        var names = launcher.EntryNamesAtLaunch;
        Assert.Equal(new[] { "audio 1.100x.mp3", "audio.mp3", "bg, name.jpg", ExpectedOsuName }.OrderBy(n => n, StringComparer.Ordinal).ToArray(), names.OrderBy(n => n, StringComparer.Ordinal).ToArray());
        var exported = ParseEntry(launcher, ExpectedOsuName);
        Assert.Equal(0, exported.BeatmapID);
        Assert.Equal(-1, exported.BeatmapSetID);              // osu!lazer would otherwise replace (delete) the original set
        Assert.Equal("Some Artist", exported.Artist);
        Assert.False(File.Exists(Path.Combine(_songs, Mp3ManifestStore.FileName)));
        Assert.Equal(1, controller.OriginalBeatmap!.BeatmapID == 123 ? 1 : 0); // the loaded original keeps its ids
        Assert.NotNull(result);
    }

    [Fact]
    public async Task InsideTheSongsFolder_TheOnlineIdsAreKept()
    {
        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        await rig.Controller.GenerateBeatmapAsync();
        var exported = ParseEntry(rig.Launcher, ExpectedOsuName);
        Assert.Equal(123, exported.BeatmapID);
        Assert.Equal(456, exported.BeatmapSetID);
    }

    [Fact]
    public async Task TargetFolder_WritesTheDifficultyIntoLazersEditFolder_KeepingTheSetId()
    {
        string mount = Path.Combine(_root, "lazer-edit", new string('d', 64));
        Directory.CreateDirectory(mount);
        File.Copy(_originalPath, Path.Combine(mount, Path.GetFileName(_originalPath)));
        File.WriteAllBytes(Path.Combine(mount, "audio.mp3"), new byte[] { 1, 2, 3 });

        var rig = CreateRig();
        rig.Controller.ApplyBpmMultiplier(1.1m);
        rig.Controller.ExportTargetFolder = mount;
        var result = await rig.Controller.GenerateBeatmapAsync();

        Assert.Empty(rig.Launcher.Opened);                                 // nothing is opened: lazer imports the folder itself
        Assert.Equal(mount, result.TargetFolder);
        Assert.Equal(Path.Combine(mount, "audio.mp3"), rig.Audio.Requests.Single().InputPath);
        Assert.Equal(new byte[] { 42, 42, 42 }, File.ReadAllBytes(Path.Combine(mount, "audio 1.100x.mp3")));
        var written = new OsuBeatmapParser().ParseFile(Path.Combine(mount, ExpectedOsuName));
        Assert.Equal(0, written.BeatmapID);                                // a new difficulty has no online id
        Assert.Equal(456, written.BeatmapSetID);                           // but stays in the set
        Assert.Null(rig.Controller.ExportTargetFolder);                    // used for one export only
        Assert.Empty(LeftoverWorkDirs());
    }
}
