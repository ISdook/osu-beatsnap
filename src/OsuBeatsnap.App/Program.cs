using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows.Forms;
using OsuBeatsnap.App.Forms;
using OsuBeatsnap.App.Portable;
using OsuBeatsnap.App.Updates;
using OsuBeatsnap.App.Presenter;
using OsuBeatsnap.App.Theme;
using OsuBeatsnap.Core.Audio;
using OsuBeatsnap.Core.Beatmaps;
using OsuBeatsnap.Core.Detection;
using OsuBeatsnap.Core.Editor;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Core.Import;
using OsuBeatsnap.Core.Lazer;
using OsuBeatsnap.Core.Logging;
using OsuBeatsnap.Core.Models;
using OsuBeatsnap.Core.Persistence;
using OsuBeatsnap.Core.StarRating;
using OsuBeatsnap.Platform.Windows.Detection;
using OsuBeatsnap.Platform.Windows.Lazer;
using OsuBeatsnap.Platform.Windows.Hotkeys;

namespace OsuBeatsnap.App
{
    internal static class Program
    {
        /// <summary>Command line switches (all optional; used for visual QA).</summary>
        private sealed class LaunchOptions
        {
            public bool Demo;
            public string DemoState = "ready";
            public bool Expanded;
            public string? ScreenshotPath;
            public string? TitleOverride;
            /// <summary>A .osz / .osu passed on the command line ("Open with" / file association).</summary>
            public string? MapFile;
            public string? SelfTestFolder;
            /// <summary>Set by the updater: the previous version's process id (wait for it, then delete its .old exe).</summary>
            public int? UpdatedFrom;

            public static LaunchOptions Parse(string[] args)
            {
                var o = new LaunchOptions();
                for (int i = 0; i < args.Length; i++)
                {
                    switch (args[i].ToLowerInvariant())
                    {
                        case "--demo": o.Demo = true; break;
                        case "--state": if (i + 1 < args.Length) o.DemoState = args[++i].ToLowerInvariant(); o.Demo = true; break;
                        case "--expanded": o.Expanded = true; break;
                        case "--screenshot": if (i + 1 < args.Length) o.ScreenshotPath = args[++i]; o.Demo = true; break;
                        case "--title": if (i + 1 < args.Length) o.TitleOverride = args[++i]; break;
                        case "--updated-from":
                            if (i + 1 < args.Length && int.TryParse(args[++i], out int pid)) o.UpdatedFrom = pid;
                            break;
                        case "--selftest": o.SelfTestFolder = i + 1 < args.Length ? args[++i] : "selftest"; break;
                        default:
                            if (!args[i].StartsWith("--", StringComparison.Ordinal) && MapFileImporter.IsSupported(args[i])) o.MapFile = args[i];
                            break;
                    }
                }
                return o;
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            // portable single-file build: unpack the embedded DLLs / tools before anything else touches them
            EmbeddedRuntime.Initialize();
            return Run(args);
        }

        [MethodImpl(MethodImplOptions.NoInlining)] // must not be compiled before EmbeddedRuntime can resolve the app's assemblies
        private static int Run(string[] args)
        {
            // Every number is formatted / parsed with the invariant culture, on every thread (comma-decimal locales!).
            CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
            CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentCulture = CultureInfo.InvariantCulture;
            Thread.CurrentThread.CurrentUICulture = CultureInfo.InvariantCulture;

            var options = LaunchOptions.Parse(args);
            if (options.SelfTestFolder != null) return SelfTest.Run(options.SelfTestFolder);
            if (!options.Demo)
            {
                AppLog.Initialize(Path.Combine(AppPaths.Default().DataDirectory, "logs"));
                AppLog.Info("version " + AppVersion() + ", exe " + Application.ExecutablePath + ", runtime " + EmbeddedRuntime.Directory +
                            ", os " + Environment.OSVersion + ", temp " + Path.GetTempPath());
                InstallCrashHandlers();
                AppUpdater.FinishPreviousUpdate(options.UpdatedFrom);
            }

            Mutex? singleInstance = null;
            if (!options.Demo)
            {
                singleInstance = new Mutex(true, @"Local\osu-beatsnap-single-instance", out bool createdNew);
                if (!createdNew)
                {
                    MessageBox.Show("osu!beatsnap is already running.", "osu!beatsnap", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return 1;
                }
            }

            try
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                ThemeFonts.Initialize();
                string versionFile = Path.Combine(EmbeddedRuntime.Directory, "version.txt");
                var versionStore = new VersionConfigStore(versionFile);

                using (var form = new MainForm())
                {
                    form.TitleText = options.TitleOverride ?? (options.Demo ? "osu!beatsnap" : versionStore.TitleText);
                    form.SetCheckForUpdates(versionStore.CheckForUpdates);

                    MainPresenter? presenter = null;
                    if (options.Demo)
                    {
                        ApplyDemo(form, options);
                    }
                    else
                    {
                        presenter = CreatePresenter(form, versionStore);
                        presenter.Start();
                        new AppUpdater(form, versionStore).Start();
                        if (options.TitleOverride != null) form.TitleText = options.TitleOverride;
                        if (options.MapFile != null)
                        {
                            string mapFile = options.MapFile;
                            form.Shown += (s, e) => form.BeginInvoke(new Action(() => form.RequestOpenMapFile(mapFile)));
                        }
                    }

                    if (options.ScreenshotPath != null)
                    {
                        ScheduleScreenshot(form, options.ScreenshotPath);
                    }

                    try { Application.Run(form); }
                    finally { presenter?.Dispose(); }
                }

                ThemeFonts.DisposeAll();
                ModeIconRenderer.DisposeAll();
                return 0;
            }
            finally
            {
                if (singleInstance != null)
                {
                    try { singleInstance.ReleaseMutex(); } catch (ApplicationException) { }
                    singleInstance.Dispose();
                }
            }
        }

        private static string AppVersion()
            => new VersionConfigStore(Path.Combine(EmbeddedRuntime.Directory, "version.txt")).CurrentVersion ?? "?";

        /// <summary>Unhandled errors are written to logs\crash-*.txt and reported instead of the app silently disappearing.</summary>
        private static void InstallCrashHandlers()
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => ReportCrash(e.Exception, "UI thread", canContinue: true);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                if (e.ExceptionObject is Exception ex) ReportCrash(ex, "background thread", canContinue: false);
            };
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                AppLog.Error("unobserved task exception", e.Exception);
                e.SetObserved();
            };
        }

        private static int _reportingCrash;

        private static void ReportCrash(Exception ex, string where, bool canContinue)
        {
            string? file = AppLog.WriteCrashReport(ex, where, AppVersion());
            if (Interlocked.Exchange(ref _reportingCrash, 1) == 1) return; // one dialog at a time
            try
            {
                string text = "osu!beatsnap ran into an error:\n" + ex.Message + "\n\n" +
                              (file != null ? "A crash report was saved:\n" + file + "\n\nOpen the logs folder?" : "The crash report could not be saved.");
                var answer = MessageBox.Show(text, "osu!beatsnap - error", file != null ? MessageBoxButtons.YesNo : MessageBoxButtons.OK, MessageBoxIcon.Error);
                if (answer == DialogResult.Yes) OpenLogsFolder();
            }
            catch (Exception) { /* never throw from the crash handler */ }
            finally { Interlocked.Exchange(ref _reportingCrash, 0); }
            if (!canContinue) Environment.Exit(1);
        }

        internal static void OpenLogsFolder()
        {
            string? dir = AppLog.Directory;
            if (dir == null || !Directory.Exists(dir)) return;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(dir) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        }

        /// <summary>The composition root: wires the real engines (oppai, SoundTouch, osu! memory reader, keyboard hook) to the form.</summary>
        private static MainPresenter CreatePresenter(MainForm form, VersionConfigStore versionStore)
        {
            string exeDir = AppDomain.CurrentDomain.BaseDirectory;
            string binaries = Path.Combine(EmbeddedRuntime.Directory, "binaries");

            var paths = AppPaths.Default();
            paths.Prepare(exeDir);
            var presetStore = new FilePresetStore(paths.PresetFile);
            var settingsStore = new FileSettingsStore(paths.SettingsFile);
            AppSettings settings = settingsStore.Load();

            var parser = new OsuBeatmapParser();
            var stars = new OppaiStarRatingCalculator(Path.Combine(binaries, "oppai.exe"), parser);
            var audio = new SoundStretchAudioProcessor(Path.Combine(binaries, "soundstretch.exe"));
            var exporter = new OszBeatmapExporter(parser, audio, new OsuClientOszLauncher(), () => settings.SongsFolder);

            // the form already exists, so the WinForms synchronization context is installed
            var dispatcher = new SynchronizationContextDispatcher(SynchronizationContext.Current!);
            var controller = new BeatmapEditorController(parser, stars, exporter, dispatcher);

            var dialogs = new MessageBoxDialogs(form);
            var workflow = new CreateMapWorkflow(controller, settings, settingsStore, dialogs);
            var watcher = new OsuWatcher(new OsuMemoryProbe(), () => settings.SongsFolder);
            var hotkeys = new LowLevelKeyboardHookManager(SynchronizationContext.Current);

            // maps opened from a file (.osz exported from osu!lazer, loose .osu) are extracted here; old extractions are swept
            var importer = new MapFileImporter(parser, Path.Combine(paths.DataDirectory, "imports"));
            try { importer.CleanUp(TimeSpan.FromDays(7)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }

            // osu!lazer: its selection is read through tosu (http://127.0.0.1:24050) and copied out of lazer's hashed file store
            var stager = new LazerMapStager(parser, Path.Combine(paths.DataDirectory, "lazer"));
            try { stager.CleanUp(TimeSpan.FromDays(14)); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            // tosu itself: if none answers while lazer runs, the app downloads / updates its own copy and runs it hidden
            var tosuHost = new TosuHost(new TosuInstaller(Path.Combine(paths.DataDirectory, "tosu")));
            form.FormClosed += (s, e) => tosuHost.Dispose();
            var lazer = new LazerWatcher(new TosuHttpClient(), stager, OsuClients.IsLazerRunning, dispatcher, tosuHost.EnsureRunning);

            tosuHost.Progress += text => AppLog.Info("tosu: " + text);
            form.OpenLogsClicked += OpenLogsFolder;

            return new MainPresenter(form, controller, workflow, settings, settingsStore, presetStore, versionStore, watcher, hotkeys,
                new HotkeySound(), dialogs, importer, lazer)
            {
                LazerAvailable = () => OsuClients.IsLazerRunning() || OsuClients.FindLazerExe() != null,
                LazerDirectWrite = OsuBeatsnap.App.Lazer.LazerDirectWriter.Available ? OsuBeatsnap.App.Lazer.LazerDirectWriter.Add : null,
                LazerBackupDirectory = Path.Combine(paths.DataDirectory, "lazer-backups"),
            };
        }

        private static void ApplyDemo(MainForm form, LaunchOptions options)
        {
            EditorSnapshot snapshot;
            switch (options.DemoState)
            {
                case "notready": snapshot = DemoData.NotReady(); break;
                case "error": snapshot = DemoData.Error(); break;
                case "empty": snapshot = DemoData.EmptyMap(); break;
                case "generating": snapshot = DemoData.Generating(); break;
                default: snapshot = DemoData.Ready(); break;
            }
            form.Render(snapshot);
            form.SettleAnimations();
            if (options.Expanded) form.SetExtrasExpanded(true);
        }

        /// <summary>Waits for the first paint + animations, saves the form as PNG and exits.</summary>
        private static void ScheduleScreenshot(MainForm form, string path)
        {
            var timer = new System.Windows.Forms.Timer { Interval = 1500 };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                try
                {
                    form.SettleAnimations();
                    using (var bmp = form.CaptureBitmap())
                        bmp.Save(path, ImageFormat.Png);
                }
                finally
                {
                    Application.Exit();
                }
            };
            form.Shown += (s, e) => timer.Start();
        }
    }
}
