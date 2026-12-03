using System;
using System.ComponentModel;
using System.Diagnostics;
using OsuMemoryDataProvider;
using OsuMemoryDataProvider.OsuMemoryModels;
using OsuBeatsnap.Core.Detection;

namespace OsuBeatsnap.Platform.Windows.Detection
{
    /// <summary>
    /// Real <see cref="IOsuProbe"/> for osu! (stable): process lookup through System.Diagnostics, screen and selected beatmap through
    /// OsuMemoryDataProvider's <c>StructuredOsuMemoryReader</c> (GeneralData.OsuStatus, Beatmap.FolderName / OsuFileName).
    /// osu!lazer is a different program with a different process name and cannot be read this way.
    /// </summary>
    public sealed class OsuMemoryProbe : IOsuProbe, IDisposable
    {
        private readonly StructuredOsuMemoryReader _reader = new StructuredOsuMemoryReader();

        public OsuProcessInfo? FindProcess()
        {
            Process[] processes = Process.GetProcessesByName("osu!");
            try
            {
                if (processes.Length == 0) return null;
                Process p = processes[0];
                string? path = null;
                try { path = p.MainModule?.FileName; }
                catch (Win32Exception) { }               // 32/64-bit mismatch or access denied: keep running, no path
                catch (InvalidOperationException) { }     // exited while we looked
                return new OsuProcessInfo(p.Id, path);
            }
            finally
            {
                foreach (Process p in processes) p.Dispose();
            }
        }

        public OsuMemorySample? ReadMemory()
        {
            if (!_reader.CanRead) return null;
            OsuBaseAddresses addresses = _reader.OsuMemoryAddresses;
            if (!_reader.TryRead(addresses.GeneralData)) return null;

            OsuMemoryStatus status = addresses.GeneralData.OsuStatus;
            bool select = status == OsuMemoryStatus.SongSelect
                          || status == OsuMemoryStatus.MultiplayerRoom
                          || status == OsuMemoryStatus.MultiplayerSongSelect;
            if (!select)
                return new OsuMemorySample(false, null, null);

            if (!_reader.TryRead(addresses.Beatmap))
                return new OsuMemorySample(true, null, null);

            return new OsuMemorySample(true, addresses.Beatmap.FolderName, addresses.Beatmap.OsuFileName);
        }

        public void Dispose()
        {
            try
            {
                _reader.Dispose();
            }
            catch (InvalidOperationException)
            {
                // ProcessMemoryDataFinder 0.8.5 calls Task.Dispose() on its internal watcher delay task without awaiting cancellation.
            }
        }
    }
}
