using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using OsuBeatsnap.Core.Audio;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Detection;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.Persistence;
using OsuBeatsnap.Core.StarRating;
using Xunit;
#if !SANDBOX_STUBS
using NAudio.Wave;
#endif

namespace OsuBeatsnap.Core.Tests;

/// <summary>
/// Targeted QA reproduction and Windows binary/codec integration tests covering all parity, state, math, and edge-case bugs.
/// </summary>
public sealed class QaReproductionTests : IDisposable
{
    private readonly string _dir = TestMaps.TempDir();
    private readonly List<BeatmapEditorController> _controllers = new List<BeatmapEditorController>();

    public void Dispose()
    {
        foreach (var c in _controllers) c.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private sealed class InstantStars : IStarRatingCalculator
    {
        public Task<StarRatingResult> CalculateAsync(BeatmapDocument beatmap, CancellationToken ct)
            => Task.FromResult(new StarRatingResult(4.5m, 2m, 2m, true));
    }

    private sealed class NoOpAudio : IAudioProcessor
    {
        public int Calls;
        public AudioGenerationRequest? Last;
        public Task GenerateAsync(AudioGenerationRequest request, CancellationToken ct)
        {
            Calls++;
            Last = request;
            File.WriteAllBytes(request.OutputMp3Path, new byte[] { 1, 2, 3 });
            return Task.FromResult(true);
        }
    }

    private sealed class NoOpLauncher : IOszLauncher
    {
        public string? Opened;
        public void Open(string oszPath) => Opened = oszPath;
    }

    private BeatmapEditorController CreateController(IBeatmapExporter? exporter = null)
    {
        var c = new BeatmapEditorController(new OsuBeatmapParser(), new InstantStars(), exporter);
        _controllers.Add(c);
        return c;
    }

    // ---- 1. Unlocked BpmRate restoration from AppSettings & persistence across maps ----------------------------

    [Fact]
    public void ApplySettings_RestoresUnlockedBpmRate_AndAppliesItOnFirstMapLoad()
    {
        var c = CreateController();
        var s = new AppSettings { BpmLockedState = false, BpmRate = 1.25m };
        c.ApplySettings(s);
        Assert.Equal(1.25m, c.BpmRate);

        c.LoadBeatmap(TestMaps.WriteMap(_dir, "m1.osu", TestMaps.Standard()));
        Assert.Equal(1.25m, c.BpmRate);
        Assert.Equal(187.5m, c.NewBeatmap!.Bpm);
    }

    // ---- 2. LockedBpm repeating-decimal truncation drift bug ---------------------------------------------------

    [Fact]
    public void LockedBpm_DoesNotDriftDownwardOnRepeatingDecimalRatesAcrossMapSwitches()
    {
        // 180 BPM map (beatLength = 333.3333333333333) with LockedBpm = 240 -> rate = 240/180 = 1.3333333...
        // Truncating (int)_new.Bpm previously turned LockedBpm 240 -> 239 -> 238 across map switches!
        string map180 = TestMaps.Standard(version: "Bpm180")
            .Replace("1000,500,4,2,0,60,1,0", "1000,333.333333333333,4,2,0,60,1,0")
            .Replace("10000,400,4,2,0,60,1,1", "10000,333.333333333333,4,2,0,60,1,1");
        string map150 = TestMaps.Standard(version: "Bpm150"); // 150 BPM -> 170 / 150 = 1.1333333...

        var c = CreateController();
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "m180.osu", map180));
        c.SetBpm(240);
        c.ToggleBpmLock(true);
        Assert.Equal(240, c.LockedBpm);

        for (int i = 0; i < 5; i++)
        {
            c.LoadBeatmap(TestMaps.WriteMap(_dir, $"m180_{i}.osu", map180));
            Assert.Equal(240, c.LockedBpm);
            c.LoadBeatmap(TestMaps.WriteMap(_dir, $"m150_{i}.osu", map150));
            Assert.Equal(240, c.LockedBpm);
        }

        // Also check 170 BPM on 150 BPM map:
        c.SetBpm(170);
        Assert.Equal(170, c.LockedBpm);
        c.LoadBeatmap(TestMaps.WriteMap(_dir, "m150_again.osu", map150));
        Assert.Equal(170, c.LockedBpm);
    }

    // ---- 3. Taiko & Mania AR / CS (key count) safety & preDT false-positive prevention ------------------------

    [Theory]
    [InlineData(1)] // Taiko
    [InlineData(3)] // Mania
    public async Task TaikoAndMania_NeverMutateArOrKeyCountCs_AndNeverFalselyTriggerPreDtFromAr(int mode)
    {
        // High-AR (AR 9.5, OD 7.0, CS 4 = 4K in Mania) map in Taiko / Mania:
        // At 1.3x, AR 9.5 would become 10.6 > 10 if scaled, while OD 7.0 -> 8.6 <= 10.
        // Neither AR nor CS may change, and exporting MUST NOT trigger preDT!
        string mapText = TestMaps.Standard(mode: mode, version: mode == 3 ? "4K HD" : "Oni")
            .Replace("ApproachRate:9", "ApproachRate:9.5")
            .Replace("OverallDifficulty:8", "OverallDifficulty:7")
            .Replace("CircleSize:4", "CircleSize:4");
        string songDir = Path.Combine(_dir, "song_" + mode);
        Directory.CreateDirectory(songDir);
        string mapPath = TestMaps.WriteMap(songDir, $"mode_{mode}.osu", mapText);
        File.WriteAllBytes(Path.Combine(songDir, "audio.mp3"), new byte[] { 1, 2, 3 });

        var audio = new NoOpAudio();
        var launcher = new NoOpLauncher();
        var exporter = new OszBeatmapExporter(new OsuBeatmapParser(), audio, launcher, () => _dir, Path.Combine(_dir, "tmp_" + mode));
        var c = CreateController(exporter);

        // Even if user had CS locked = 6.5, AR locked = 10.5, or HR CS active from a previous osu!standard map:
        c.ApplySettings(new AppSettings
        {
            CSLockedState = true, LockedCSSetting = 6.5m,
            ARLockedState = false,
            BpmRate = 1.3m,
        });
        c.LoadBeatmap(mapPath);
        Assert.Equal(4m, c.NewBeatmap!.CircleSize);
        Assert.Equal(9.5m, c.NewBeatmap.ApproachRate);

        c.SetHardRockCircleSize(true);
        c.ApplyBpmMultiplier(1.3m);
        Assert.Equal(4m, c.NewBeatmap.CircleSize);
        Assert.Equal(9.5m, c.NewBeatmap.ApproachRate);

        // LoadProfile with ScaleAR=true and 1.3x also must not mutate AR or Mania key count CS:
        c.SaveProfile(0);
        c.LoadProfile(0);
        Assert.Equal(4m, c.NewBeatmap.CircleSize);
        Assert.Equal(9.5m, c.NewBeatmap.ApproachRate);

        int highArNotices = 0;
        var errors = new List<string>();
        var notifier = new CallbackNotifier(() => highArNotices++, (_, msg) => errors.Add(msg));
        var wf = new CreateMapWorkflow(c, new AppSettings(), null, notifier);
        var res = await wf.RunAsync();
        Assert.Empty(errors);
        Assert.NotNull(res);
        Assert.False(res!.PreDoubleTime);
        Assert.Equal(0, highArNotices);
        Assert.DoesNotContain("withDT", res.AudioFilename);
    }

    private sealed class CallbackNotifier : IUserNotifier
    {
        private readonly Action _onDt;
        private readonly Action<string, string> _onErr;
        public CallbackNotifier(Action onDt, Action<string, string> onErr) { _onDt = onDt; _onErr = onErr; }
        public void ShowHighArOdNotice() => _onDt();
        public void ShowError(string title, string message) => _onErr(title, message);
    }

    // ---- 4. OsuWatcher trims trailing spaces on FolderName from osu! memory ------------------------------------

    [Fact]
    public void OsuWatcher_TrimsTrailingSpacesOnFolderNameFromMemory()
    {
        string songs = Path.Combine(_dir, "Songs");
        string cleanFolder = Path.Combine(songs, "12345 Artist - Song");
        Directory.CreateDirectory(cleanFolder);
        string osuPath = Path.Combine(cleanFolder, "diff.osu");
        File.WriteAllText(osuPath, "osu file format v14");

        DateTime now = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var probe = new StubProbe
        {
            Proc = new OsuProcessInfo(42, @"C:\osu!\osu!.exe"),
            Mem = new OsuMemorySample(true, "12345 Artist - Song   ", "diff.osu"),
        };
        var watcher = new OsuWatcher(probe, () => songs, () => now);
        string? selected = null;
        watcher.BeatmapSelected += p => selected = p;

        watcher.Poll();
        now = now.AddSeconds(6);
        watcher.Poll();

        Assert.Equal(osuPath, selected);
    }

    private sealed class StubProbe : IOsuProbe
    {
        public OsuProcessInfo? Proc;
        public OsuMemorySample? Mem;
        public OsuProcessInfo? FindProcess() => Proc;
        public OsuMemorySample? ReadMemory() => Mem;
    }

    // ---- 5. VersionConfigStore accepts both "false" and "no" ---------------------------------------------------

    [Theory]
    [InlineData("false", false)]
    [InlineData("no", false)]
    [InlineData("NO", false)]
    [InlineData("true", true)]
    [InlineData("yes", true)]
    public void VersionConfigStore_CheckForUpdates_HandlesNoAndFalse(string raw, bool expected)
    {
        string path = Path.Combine(_dir, "version_" + raw + ".txt");
        File.WriteAllText(path, "current version: 1.8.0\r\ncheck for updates: " + raw + "\r\n");
        var store = new VersionConfigStore(path);
        Assert.Equal(expected, store.CheckForUpdates);
    }

#if !SANDBOX_STUBS
    // ---- 6. Real Windows Integration: oppai.exe + soundstretch.exe + NAudio LAME MP3 ---------------------------

    [Fact]
    public async Task RealOppaiBinary_ComputesIncreasingStarsWithRate_AndZeroForMania()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string oppaiPath = Path.Combine(baseDir, "binaries", "oppai.exe");
        Assert.True(File.Exists(oppaiPath), "binaries/oppai.exe must exist in test output");

        var parser = new OsuBeatmapParser();
        var calc = new OppaiStarRatingCalculator(oppaiPath, parser);

        BeatmapDocument std1x = parser.ParseText(TestMaps.Standard(), "std.osu");
        BeatmapDocument std15x = std1x.Clone();
        std15x.SetRate(1.5m);
        BeatmapDocument mania = parser.ParseText(TestMaps.Mania, "mania.osu");

        StarRatingResult r1 = await calc.CalculateAsync(std1x, CancellationToken.None);
        StarRatingResult r15 = await calc.CalculateAsync(std15x, CancellationToken.None);
        StarRatingResult rMania = await calc.CalculateAsync(mania, CancellationToken.None);

        Assert.True(r1.Success && r1.Stars > 0m);
        Assert.True(r15.Success && r15.Stars > r1.Stars);
        Assert.False(rMania.Success);
        Assert.Equal(0m, rMania.Stars);
    }

    [Fact]
    public async Task RealSoundStretchAndLamePipeline_ScalesMp3DurationWithinTolerance()
    {
        string baseDir = AppDomain.CurrentDomain.BaseDirectory;
        string ssPath = Path.Combine(baseDir, "binaries", "soundstretch.exe");
        Assert.True(File.Exists(ssPath), "binaries/soundstretch.exe must exist in test output");

        string wavPath = Path.Combine(_dir, "sine.wav");
        string mp3In = Path.Combine(_dir, "sine.mp3");
        string mp3Fast = Path.Combine(_dir, "sine_125.mp3");
        string mp3PitchHq = Path.Combine(_dir, "sine_125_pitch_hq.mp3");
        string mp3PreDt = Path.Combine(_dir, "sine_125_predt.mp3");

        // Write 2.0s 44.1 kHz stereo 16-bit sine wave
        var format = new WaveFormat(44100, 16, 2);
        int frames = 44100 * 2;
        byte[] pcm = new byte[frames * 4];
        for (int i = 0; i < frames; i++)
        {
            short s = (short)(Math.Sin(2.0 * Math.PI * 440.0 * i / 44100.0) * 14000);
            pcm[i * 4] = (byte)(s & 0xFF);
            pcm[i * 4 + 1] = (byte)((s >> 8) & 0xFF);
            pcm[i * 4 + 2] = pcm[i * 4];
            pcm[i * 4 + 3] = pcm[i * 4 + 1];
        }
        using (var w = new WaveFileWriter(wavPath, format))
            w.Write(pcm, 0, pcm.Length);

        var codec = new NAudioCodec();
        codec.EncodeToMp3(wavPath, mp3In, highQuality: false);

        double origSeconds;
        using (var r = new Mp3FileReader(mp3In)) origSeconds = r.TotalTime.TotalSeconds;

        var processor = new SoundStretchAudioProcessor(ssPath, codec);
        await processor.GenerateAsync(new AudioGenerationRequest(mp3In, mp3Fast, 1.25m, false, false, false), CancellationToken.None);
        await processor.GenerateAsync(new AudioGenerationRequest(mp3In, mp3PitchHq, 1.25m, false, true, true), CancellationToken.None);
        await processor.GenerateAsync(new AudioGenerationRequest(mp3In, mp3PreDt, 1.25m, true, false, false), CancellationToken.None);

        using (var rFast = new Mp3FileReader(mp3Fast))
        using (var rPitch = new Mp3FileReader(mp3PitchHq))
        using (var rDt = new Mp3FileReader(mp3PreDt))
        {
            Assert.InRange(Math.Abs(rFast.TotalTime.TotalSeconds - (origSeconds / 1.25)), 0.0, 0.08);
            Assert.InRange(Math.Abs(rPitch.TotalTime.TotalSeconds - (origSeconds / 1.25)), 0.0, 0.08);
            Assert.InRange(Math.Abs(rDt.TotalTime.TotalSeconds - (origSeconds / (1.25 / 1.5))), 0.0, 0.08);
        }
    }
#endif
}
