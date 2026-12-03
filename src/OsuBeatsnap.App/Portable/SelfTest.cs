using System;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using OsuBeatsnap.Core.Audio;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Import;
using OsuBeatsnap.Core.StarRating;
using OsuBeatsnap.Platform.Windows.Detection;

namespace OsuBeatsnap.App.Portable
{
    /// <summary>
    /// <c>osu-beatsnap.exe --selftest &lt;folder&gt;</c>: runs every external piece once (LAME, NAudio decode, soundstretch.exe,
    /// oppai.exe, the osu! memory reader assembly, .osz import) and writes <c>selftest.log</c>. Used by CI on the portable exe,
    /// alone in an empty folder, to prove that everything it needs really is inside it. Exit code 0 = all passed.
    /// </summary>
    internal static class SelfTest
    {
        private const string Map = @"osu file format v14

[General]
AudioFilename: audio.mp3
Mode: 0

[Metadata]
Title:Self Test
Artist:osu!beatsnap
Creator:ci
Version:Normal
BeatmapID:0
BeatmapSetID:-1

[Difficulty]
HPDrainRate:5
CircleSize:4
OverallDifficulty:8
ApproachRate:9
SliderMultiplier:1.4
SliderTickRate:1

[Events]

[TimingPoints]
0,500,4,2,0,60,1,0

[HitObjects]
64,64,500,1,0,0:0:0:0:
448,64,1000,1,0,0:0:0:0:
448,320,1500,1,0,0:0:0:0:
64,320,2000,1,0,0:0:0:0:
256,192,2500,1,0,0:0:0:0:
";

        public static int Run(string folder)
        {
            Directory.CreateDirectory(folder);
            var log = new StringBuilder();
            int failures = 0;
            void Step(string name, Action action)
            {
                try { action(); log.AppendLine("PASS " + name); }
                catch (Exception ex) { failures++; log.AppendLine("FAIL " + name + ": " + ex); }
            }

            string binaries = Path.Combine(EmbeddedRuntime.Directory, "binaries");
            log.AppendLine("portable=" + EmbeddedRuntime.IsPortable + " runtime=" + EmbeddedRuntime.Directory);

            string wav = Path.Combine(folder, "tone.wav");
            string mp3 = Path.Combine(folder, "tone.mp3");
            string fast = Path.Combine(folder, "tone 1.25x.mp3");
            string fastWav = Path.Combine(folder, "tone 1.25x.wav");

            Step("write tone.wav", () => WriteTone(wav, seconds: 4));
            Step("LAME mp3 encode (libmp3lame)", () =>
            {
                new NAudioCodec().EncodeToMp3(wav, mp3, highQuality: false);
                if (new FileInfo(mp3).Length < 1000) throw new InvalidDataException("mp3 too small");
            });
            Step("soundstretch 1.25x", () =>
            {
                var audio = new SoundStretchAudioProcessor(Path.Combine(binaries, "soundstretch.exe"));
                audio.GenerateAsync(new AudioGenerationRequest(mp3, fast, 1.25m, false, false, false), CancellationToken.None).GetAwaiter().GetResult();
                new NAudioCodec().DecodeToWav(fast, fastWav);
                double seconds = (new FileInfo(fastWav).Length - 44) / (44100.0 * 2 * 2);
                log.AppendLine("     1.25x duration: " + seconds.ToString("0.000", System.Globalization.CultureInfo.InvariantCulture) + " s");
                if (seconds < 2.9 || seconds > 3.5) throw new InvalidDataException("unexpected duration " + seconds);
            });
            Step("oppai star rating", () =>
            {
                var parser = new OsuBeatmapParser();
                var stars = new OppaiStarRatingCalculator(Path.Combine(binaries, "oppai.exe"), parser)
                    .CalculateAsync(parser.ParseText(Map, Path.Combine(folder, "map.osu")), CancellationToken.None).GetAwaiter().GetResult();
                log.AppendLine("     stars: " + stars.Stars);
                if (!stars.Success || stars.Stars <= 0m) throw new InvalidDataException("no star rating");
            });
            Step("osu! memory reader", () =>
            {
                using (var probe = new OsuMemoryProbe())
                    log.AppendLine("     osu! stable running: " + (probe.FindProcess() != null));
            });
            Step("osu!lazer detection + tosu client", () =>
            {
                log.AppendLine("     osu!lazer running: " + OsuClients.IsLazerRunning());
                log.AppendLine("     tosu reachable: " + (new OsuBeatsnap.Core.Lazer.TosuHttpClient().TryRead() != null));
            });
            Step("osu!lazer database support (Realm)", () => log.AppendLine("     " + OsuBeatsnap.App.Lazer.LazerDirectWriter.SelfTest()));
            Step("taskbar icon", () =>
            {
                using (var form = new System.Windows.Forms.Form { ShowInTaskbar = false, FormBorderStyle = System.Windows.Forms.FormBorderStyle.None })
                {
                    IntPtr handle = form.Handle; // creates the window
                    if (!OsuBeatsnap.App.Theme.WindowIcons.Apply(handle)) throw new InvalidOperationException("the exe icon could not be applied");
                    IntPtr current = OsuBeatsnap.App.Theme.WindowIcons.CurrentBigIcon(handle);
                    if (current == IntPtr.Zero || current != OsuBeatsnap.App.Theme.WindowIcons.LoadedBigIcon)
                        throw new InvalidOperationException("the window does not report the exe icon");
                }
            });
            Step(".osz import", () =>
            {
                string osz = Path.Combine(folder, "set.osz");
                if (File.Exists(osz)) File.Delete(osz);
                using (var zip = ZipFile.Open(osz, ZipArchiveMode.Create))
                using (var w = new StreamWriter(zip.CreateEntry("map.osu").Open()))
                    w.Write(Map);
                var found = new MapFileImporter(new OsuBeatmapParser(), Path.Combine(folder, "imports")).Import(osz);
                if (found.Count != 1) throw new InvalidDataException(found.Count + " difficulties");
            });

            log.AppendLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
            File.WriteAllText(Path.Combine(folder, "selftest.log"), log.ToString());
            return failures == 0 ? 0 : 1;
        }

        /// <summary>16-bit stereo 44.1 kHz sine tone.</summary>
        private static void WriteTone(string path, int seconds)
        {
            const int rate = 44100;
            int samples = rate * seconds;
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + samples * 4);
                w.Write(Encoding.ASCII.GetBytes("WAVE"));
                w.Write(Encoding.ASCII.GetBytes("fmt ")); w.Write(16); w.Write((short)1); w.Write((short)2);
                w.Write(rate); w.Write(rate * 4); w.Write((short)4); w.Write((short)16);
                w.Write(Encoding.ASCII.GetBytes("data")); w.Write(samples * 4);
                for (int i = 0; i < samples; i++)
                {
                    short v = (short)(Math.Sin(2 * Math.PI * 440 * i / rate) * 8000);
                    w.Write(v); w.Write(v);
                }
            }
        }
    }
}
