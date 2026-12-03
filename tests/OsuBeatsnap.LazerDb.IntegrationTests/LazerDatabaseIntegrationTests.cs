using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using osu.Framework.Platform;
using osu.Game.Beatmaps;
using osu.Game.Beatmaps.Formats;
using osu.Game.Database;
using osu.Game.Extensions;
using osu.Game.IO;
using osu.Game.Rulesets;
using osu.Game.Rulesets.Osu;
using OsuBeatsnap.LazerDb;
using Xunit;
using Xunit.Abstractions;

namespace OsuBeatsnap.LazerDb.IntegrationTests;

/// <summary>
/// osu!lazer's real database code end to end: lazer's RealmAccess creates client.realm and lazer's BeatmapImporter imports a
/// two-difficulty set; osu!beatsnap's writer then adds a third difficulty while lazer's database is open; lazer's code must see
/// it in the same set, be able to read its .osu from the file store, and reopen the database afterwards as if restarting.
/// </summary>
public class LazerDatabaseIntegrationTests : IDisposable
{
    private readonly ITestOutputHelper _output;
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "beatsnap-lazerdb-" + Guid.NewGuid().ToString("N"));

    public LazerDatabaseIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_dir);
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Runs the writer in its own process (tools/lazerdb-cli), the way osu!beatsnap runs next to osu!lazer.</summary>
    private (int ExitCode, string StdOut, string StdErr) RunWriter(LazerDifficultyRequest request)
    {
        string json = Path.Combine(_dir, "request-" + Guid.NewGuid().ToString("N") + ".json");
        File.WriteAllText(json, System.Text.Json.JsonSerializer.Serialize(request));
        string cli = FindCli();
        var start = new System.Diagnostics.ProcessStartInfo("dotnet", "\"" + cli + "\" \"" + json + "\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = System.Diagnostics.Process.Start(start)!;
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        _output.WriteLine("writer exit " + process.ExitCode + "\n" + stdout + stderr);
        return (process.ExitCode, stdout, stderr);
    }

    private static string FindCli()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "OsuBeatsnap.sln"))) dir = dir.Parent;
        if (dir == null) throw new InvalidOperationException("repository root not found");
        string[] found = Directory.GetFiles(Path.Combine(dir.FullName, "tools", "lazerdb-cli", "bin"), "lazerdb-cli.dll", SearchOption.AllDirectories);
        if (found.Length == 0) throw new InvalidOperationException("build tools/lazerdb-cli first");
        return found.OrderByDescending(File.GetLastWriteTimeUtc).First();
    }

    private static string Map(string version, int beatmapId, string audio = "audio.mp3") => $@"osu file format v14

[General]
AudioFilename: {audio}
AudioLeadIn: 0
PreviewTime: 1000
Countdown: 0
SampleSet: Soft
StackLeniency: 0.7
Mode: 0
LetterboxInBreaks: 0
WidescreenStoryboard: 1

[Editor]
DistanceSpacing: 1
BeatDivisor: 4
GridSize: 4
TimelineZoom: 1

[Metadata]
Title:Kaibutsu (TV Size)
TitleUnicode:Kaibutsu (TV Size)
Artist:YOASOBI
ArtistUnicode:YOASOBI
Creator:-Evil-
Version:{version}
Source:
Tags:test
BeatmapID:{beatmapId}
BeatmapSetID:1500000

[Difficulty]
HPDrainRate:5
CircleSize:4
OverallDifficulty:8
ApproachRate:9
SliderMultiplier:1.4
SliderTickRate:1

[Events]
0,0,""bg.jpg"",0,0

[TimingPoints]
0,352.941176470588,4,2,0,60,1,0

[HitObjects]
256,192,1000,1,0,0:0:0:0:
300,200,1352,1,0,0:0:0:0:
100,100,1705,2,0,B|200:100,1,100
256,192,3000,12,0,4000,0:0:0:0:
";

    [Fact]
    public async Task AddsADifficultyIntoTheExistingSet_AndLazerStillOpensItsDatabase()
    {
        _output.WriteLine("Realm assembly: " + typeof(Realms.Realm).Assembly.GetName().Version);
        _output.WriteLine("osu.Game assembly: " + typeof(BeatmapInfo).Assembly.GetName().Version);

        string data = Path.Combine(_dir, "osu");
        Directory.CreateDirectory(data);
        var storage = new NativeStorage(data);

        // ---- lazer: database + ruleset + import of a 2-difficulty set ----------------------------------------------------
        string osz = Path.Combine(_dir, "set.osz");
        using (var zip = ZipFile.Open(osz, ZipArchiveMode.Create))
        {
            void Add(string name, byte[] bytes) { using (var s = zip.CreateEntry(name).Open()) s.Write(bytes, 0, bytes.Length); }
            Add("YOASOBI - Kaibutsu (TV Size) (-Evil-) [Insane].osu", Encoding.UTF8.GetBytes(Map("Insane", 4000001)));
            Add("YOASOBI - Kaibutsu (TV Size) (-Evil-) [Hard].osu", Encoding.UTF8.GetBytes(Map("Hard", 4000002)));
            Add("audio.mp3", new byte[] { 1, 2, 3, 4, 5, 6 });
            Add("bg.jpg", new byte[] { 0xFF, 0xD8, 0xFF, 9 });
        }

        string originalMd5;
        Guid setId;
        string backupPath;
        using (var lazer = new RealmAccess(storage, LazerDatabase.RealmFileName))
        {
            lazer.Write(r => r.Add(new RulesetInfo("osu", "osu!", typeof(OsuRuleset).AssemblyQualifiedName!, 0) { Available = true }));
            var importer = new BeatmapImporter(storage, lazer);
            var imported = await importer.Import(new ImportTask(osz));
            Assert.NotNull(imported);

            (originalMd5, setId) = lazer.Run(r =>
            {
                var set = r.All<BeatmapSetInfo>().Single();
                Assert.Equal(2, set.Beatmaps.Count);
                return (set.Beatmaps.Single(b => b.DifficultyName == "Insane").MD5Hash, set.ID);
            });
            _output.WriteLine("imported set " + setId + ", Insane md5 " + originalMd5);

            // ---- osu!beatsnap: add a 1.2x difficulty while lazer's database is open ------------------------------------
            string newOsu = Path.Combine(_dir, "new.osu");
            File.WriteAllText(newOsu, Map("Insane 1.2x (204bpm)", 0, "audio 1.200x.mp3"), new UTF8Encoding(false));
            string newAudio = Path.Combine(_dir, "new.mp3");
            File.WriteAllBytes(newAudio, new byte[] { 9, 8, 7, 6, 5 });

            Assert.Equal(LazerDatabase.OwnFileFormatVersion(), LazerDatabase.ReadFileFormatVersion(Path.Combine(data, LazerDatabase.RealmFileName)));

            var request = new LazerDifficultyRequest
            {
                LazerDataDirectory = data,
                OriginalMd5 = originalMd5,
                NewOsuPath = newOsu,
                NewOsuFileName = "YOASOBI - Kaibutsu (TV Size) (-Evil-) [Insane 1.2x (204bpm)].osu",
                NewAudioPath = newAudio,
                AudioFileName = "audio 1.200x.mp3",
                DifficultyName = "Insane 1.2x (204bpm)",
                DrainRate = 5, CircleSize = 4, OverallDifficulty = 8.5f, ApproachRate = 9.6f,
                Rate = 1.2, StarRating = 5.5, TotalObjectCount = 4, EndTimeObjectCount = 2, PreviewTime = 833,
                BackupDirectory = Path.Combine(_dir, "backups"),
            };
            var (exit, stdout, _) = RunWriter(request);
            Assert.Equal(0, exit);
            var result = System.Text.Json.JsonSerializer.Deserialize<LazerDifficultyResult>(stdout.Trim())!;
            _output.WriteLine("added " + result.BeatmapId + " to '" + result.SetTitle + "', schema " + result.SchemaVersion + ", backup " + result.BackupPath);
            Assert.True(File.Exists(result.BackupPath));
            backupPath = result.BackupPath!;

            // the same difficulty twice is refused
            Assert.Equal(2, RunWriter(request).ExitCode);

            // ---- lazer (still running) sees it in the same set ----------------------------------------------------------
            lazer.Run(r =>
            {
                r.Refresh();
                Assert.Single(r.All<BeatmapSetInfo>());
                var set = r.All<BeatmapSetInfo>().Single();
                Assert.Equal(3, set.Beatmaps.Count);
                var added = set.Beatmaps.Single(b => b.DifficultyName == "Insane 1.2x (204bpm)");
                var insane = set.Beatmaps.Single(b => b.DifficultyName == "Insane");
                Assert.Equal(result.BeatmapId, added.ID);
                Assert.Equal(set.ID, added.BeatmapSet!.ID);
                Assert.Equal("osu", added.Ruleset.ShortName);
                Assert.Equal(-1, added.OnlineID);
                Assert.Equal(BeatmapOnlineStatus.None, added.Status);
                Assert.Equal(9.6f, added.Difficulty.ApproachRate, 3);
                Assert.Equal(8.5f, added.Difficulty.OverallDifficulty, 3);
                Assert.Equal(insane.Difficulty.SliderMultiplier, added.Difficulty.SliderMultiplier);
                Assert.Equal(5.5, added.StarRating, 3);
                Assert.Equal(insane.BPM * 1.2, added.BPM, 3);
                Assert.Equal(insane.Length / 1.2, added.Length, 3);
                Assert.Equal("audio 1.200x.mp3", added.Metadata.AudioFile);
                Assert.Equal("audio.mp3", insane.Metadata.AudioFile);                 // the original keeps its own metadata
                Assert.Equal("YOASOBI", added.Metadata.Artist);
                Assert.Equal("-Evil-", added.Metadata.Author.Username);
                Assert.Equal("bg.jpg", added.Metadata.BackgroundFile);
                Assert.NotNull(added.File);                                            // lazer resolves the .osu through the set's files
                Assert.Equal("YOASOBI - Kaibutsu (TV Size) (-Evil-) [Insane 1.2x (204bpm)].osu", added.Path);
                Assert.Contains(set.Files, f => f.Filename == "audio 1.200x.mp3");
                Assert.False(set.DeletePending);

                // lazer can read the new difficulty's .osu out of its file store and decode it
                using (var stream = storage.GetStream(Path.Combine("files", added.File!.File.GetStoragePath())))
                using (var reader = new LineBufferedReader(stream))
                {
                    var beatmap = osu.Game.Beatmaps.Formats.Decoder.GetDecoder<osu.Game.Beatmaps.Beatmap>(reader).Decode(reader);
                    Assert.Equal("Insane 1.2x (204bpm)", beatmap.BeatmapInfo.DifficultyName);
                    Assert.Equal(4, beatmap.HitObjects.Count);
                }
                using (var audio = storage.GetStream(Path.Combine("files", set.Files.Single(f => f.Filename == "audio 1.200x.mp3").File.GetStoragePath())))
                    Assert.Equal(5, audio.Length);
            });
        }

        // ---- lazer restarts: the database opens with lazer's own schema, nothing was renamed / recovered ---------------------
        using (var restarted = new RealmAccess(storage, LazerDatabase.RealmFileName))
        {
            restarted.Run(r =>
            {
                var set = r.All<BeatmapSetInfo>().Single();
                Assert.Equal(setId, set.ID);
                Assert.Equal(3, set.Beatmaps.Count);
                _output.WriteLine("lazer reopened its database at schema version " + r.Config.SchemaVersion);
            });
        }
        string[] leftovers = Directory.GetFiles(data, "client*.realm").Select(Path.GetFileName).ToArray()!;
        _output.WriteLine("realm files after restart: " + string.Join(", ", leftovers));
        Assert.Equal(new[] { "client.realm" }, leftovers);

        // ---- restoring the backup: lazer opens it as its database and finds the set as it was before the write ------------
        string restoreDir = Path.Combine(_dir, "restored");
        Directory.CreateDirectory(restoreDir);
        File.Copy(backupPath, Path.Combine(restoreDir, LazerDatabase.RealmFileName));
        await Task.Run(() =>
        {
            using (var restored = new RealmAccess(new NativeStorage(restoreDir), LazerDatabase.RealmFileName))
            {
                restored.Run(r =>
                {
                    var set = r.All<BeatmapSetInfo>().Single();
                    Assert.Equal(setId, set.ID);
                    Assert.Equal(2, set.Beatmaps.Count);
                    _output.WriteLine("backup restored and opened by lazer at schema version " + r.Config.SchemaVersion);
                });
            }
        });
        Assert.Equal(new[] { "client.realm" }, Directory.GetFiles(restoreDir, "client*.realm").Select(Path.GetFileName).ToArray());
    }

    [Fact]
    public void RefusesAnUnknownOriginal_WithoutChangingTheDatabase()
    {
        string data = Path.Combine(_dir, "osu");
        Directory.CreateDirectory(data);
        var storage = new NativeStorage(data);
        Task.Run(() =>
        {
            using (var lazer = new RealmAccess(storage, LazerDatabase.RealmFileName))
                lazer.Write(r => r.Add(new RulesetInfo("osu", "osu!", typeof(OsuRuleset).AssemblyQualifiedName!, 0) { Available = true }));
        }).Wait();

        string newOsu = Path.Combine(_dir, "new.osu");
        File.WriteAllText(newOsu, Map("X", 0));
        var (exit, _, stderr) = RunWriter(new LazerDifficultyRequest
        {
            LazerDataDirectory = data,
            OriginalMd5 = "0123456789abcdef0123456789abcdef",
            NewOsuPath = newOsu,
            NewOsuFileName = "x.osu",
            AudioFileName = "audio.mp3",
            DifficultyName = "X",
            BackupDirectory = Path.Combine(_dir, "backups"),
        });
        Assert.Equal(2, exit);
        Assert.Contains("not in osu!lazer's database", stderr);

        int count = Task.Run(() =>
        {
            using (var lazer = new RealmAccess(storage, LazerDatabase.RealmFileName))
                return lazer.Run(r => r.All<BeatmapInfo>().Count());
        }).Result;
        Assert.Equal(0, count);
        Assert.False(Directory.Exists(Path.Combine(_dir, "backups")) && Directory.GetFiles(Path.Combine(_dir, "backups")).Length > 0); // refused before any backup
    }
}
