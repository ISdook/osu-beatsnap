using System.ComponentModel;
using System.Diagnostics;
using OsuBeatsnap.Core.Export;
using OsuBeatsnap.Platform.Windows.Detection;

namespace OsuBeatsnap.Platform.Windows.Lazer
{
    /// <summary>
    /// Hands a finished .osz to the right osu!. Windows' .osz association usually points at osu! stable, so maps meant for osu!lazer
    /// are passed to lazer's own exe instead (a second lazer process forwards the file to the running game, which imports it).
    /// osu!lazer is used when it is running (and stable is not), or when the map did not come from the stable Songs folder.
    /// </summary>
    public sealed class OsuClientOszLauncher : IOszTargetAwareLauncher
    {
        public void Open(string oszPath) => Open(oszPath, fromOutsideSongsFolder: false);

        public void Open(string oszPath, bool fromOutsideSongsFolder)
        {
            bool lazerRunning = OsuClients.IsLazerRunning();
            bool stableRunning = OsuClients.IsStableRunning();
            bool preferLazer = (lazerRunning && !stableRunning) || (fromOutsideSongsFolder && !stableRunning);
            if (preferLazer)
            {
                string? lazer = OsuClients.FindLazerExe();
                if (lazer != null)
                {
                    try
                    {
                        Process.Start(new ProcessStartInfo(lazer, "\"" + oszPath + "\"") { UseShellExecute = false })?.Dispose();
                        return;
                    }
                    catch (Win32Exception) { /* fall back to the file association */ }
                }
            }
            new ShellOszLauncher().Open(oszPath);
        }
    }
}
