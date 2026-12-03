using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using OsuBeatsnap.App.Forms;
using OsuBeatsnap.App.Portable;
using OsuBeatsnap.Core.Persistence;
using OsuBeatsnap.Core.Updates;

namespace OsuBeatsnap.App.Updates
{
    /// <summary>
    /// Drives the title bar's "Update" button. A click checks GitHub; when a newer release exists it downloads the new
    /// osu-beatsnap.exe next to the running one, swaps them (Windows lets a running exe be renamed) and restarts.
    /// With "Check for updates" on, the check also runs quietly at start and only highlights the button.
    /// </summary>
    internal sealed class AppUpdater
    {
        private const string ButtonText = "Update";
        private readonly MainForm _form;
        private readonly VersionConfigStore _versionStore;
        private readonly UpdateChecker _checker;
        private ReleaseInfo? _available;
        private bool _busy;

        public AppUpdater(MainForm form, VersionConfigStore versionStore)
        {
            _form = form;
            _versionStore = versionStore;
            _checker = new UpdateChecker(versionStore.Repository);
        }

        private Version Current => UpdateChecker.ParseVersion(_versionStore.CurrentVersion) ?? new Version(0, 0, 0);

        public void Start()
        {
            _form.UpdateClicked += () => _ = OnClickedAsync();
            _form.SetUpdateButton(ButtonText, highlight: false);
            if (_versionStore.CheckForUpdates)
                _form.Shown += (s, e) => _ = CheckQuietlyAsync();
        }

        private async Task CheckQuietlyAsync()
        {
            try
            {
                ReleaseInfo? latest = await Task.Run(() => _checker.GetLatest());
                if (latest != null && UpdateChecker.IsNewer(latest.Version, Current)) ShowAvailable(latest);
            }
            catch (Exception ex) when (ex is WebException || ex is IOException || ex is InvalidOperationException) { /* offline: stay quiet */ }
        }

        private void ShowAvailable(ReleaseInfo release)
        {
            _available = release;
            _form.SetUpdateButton("Update " + release.Version.ToString(3), highlight: true);
        }

        private async Task OnClickedAsync()
        {
            if (_busy) return;
            _busy = true;
            try
            {
                ReleaseInfo? release = _available;
                if (release == null)
                {
                    _form.SetUpdateButton("Checking...", highlight: false, enabled: false);
                    try { release = await Task.Run(() => _checker.GetLatest()); }
                    catch (Exception ex) when (ex is WebException || ex is IOException || ex is InvalidOperationException)
                    {
                        MessageBox.Show(_form, "Could not reach GitHub to check for updates:\n" + ex.Message, "osu!beatsnap",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        return;
                    }
                    if (release == null || !UpdateChecker.IsNewer(release.Version, Current))
                    {
                        MessageBox.Show(_form, "You are on the latest version (" + Current.ToString(3) + ").", "osu!beatsnap",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    ShowAvailable(release);
                }

                var answer = MessageBox.Show(_form,
                    "osu!beatsnap " + release.Version.ToString(3) + " is available (you have " + Current.ToString(3) + ").\n\n" +
                    "Download it and restart now?", "Update osu!beatsnap", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes) return;

                await InstallAsync(release);
            }
            finally
            {
                _busy = false;
                if (!_form.IsDisposed)
                {
                    if (_available != null) _form.SetUpdateButton("Update " + _available.Version.ToString(3), highlight: true);
                    else _form.SetUpdateButton(ButtonText, highlight: false);
                }
            }
        }

        private async Task InstallAsync(ReleaseInfo release)
        {
            string exe = CurrentExePath();
            // a normal (non-portable) build is a folder of DLLs: replacing only the exe would break it, so send the user to the page
            if (!EmbeddedRuntime.IsPortable || release.ExeUrl == null || exe.Length == 0)
            {
                OpenPage(release.PageUrl.Length > 0 ? release.PageUrl : _checker.ReleasesPage);
                return;
            }

            string download = exe + ".download";
            try
            {
                _form.SetUpdateButton("Downloading...", highlight: true, enabled: false);
                await Task.Run(() => UpdateChecker.Download(release.ExeUrl, download, percent =>
                    _form.BeginInvoke(new Action(() => _form.SetUpdateButton("Downloading " + percent + "%", highlight: true, enabled: false)))));

                string old = exe + ".old";
                if (File.Exists(old)) File.Delete(old);
                File.Move(exe, old);          // a running exe can be renamed, just not overwritten
                try { File.Move(download, exe); }
                catch { File.Move(old, exe); throw; } // put the working version back
            }
            catch (Exception ex) when (ex is WebException || ex is IOException || ex is UnauthorizedAccessException || ex is InvalidDataException)
            {
                try { if (File.Exists(download)) File.Delete(download); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                var open = MessageBox.Show(_form, "The update could not be installed automatically:\n" + ex.Message +
                    "\n\nOpen the download page instead?", "Update osu!beatsnap", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (open == DialogResult.Yes) OpenPage(release.PageUrl.Length > 0 ? release.PageUrl : _checker.ReleasesPage);
                return;
            }

            // the new instance waits for this one to exit (single-instance mutex) and then deletes the .old file
            Process.Start(new ProcessStartInfo(exe, "--updated-from " + Process.GetCurrentProcess().Id) { UseShellExecute = false });
            _form.Close();
        }

        /// <summary>Called first thing at start: waits for the previous version to exit and removes its renamed exe.</summary>
        public static void FinishPreviousUpdate(int? previousProcessId)
        {
            if (previousProcessId.HasValue)
            {
                try
                {
                    using (var previous = Process.GetProcessById(previousProcessId.Value))
                        previous.WaitForExit(15000);
                }
                catch (ArgumentException) { }          // already gone
                catch (InvalidOperationException) { }
            }
            string exe = CurrentExePath();
            if (exe.Length == 0) return;
            for (int attempt = 0; attempt < 10; attempt++)
            {
                try { if (File.Exists(exe + ".old")) File.Delete(exe + ".old"); return; }
                catch (IOException) { System.Threading.Thread.Sleep(300); }
                catch (UnauthorizedAccessException) { System.Threading.Thread.Sleep(300); }
            }
        }

        private static string CurrentExePath()
        {
            try { return Assembly.GetEntryAssembly()?.Location ?? Application.ExecutablePath; }
            catch (NotSupportedException) { return ""; }
        }

        private static void OpenPage(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (System.ComponentModel.Win32Exception) { }
        }
    }
}
