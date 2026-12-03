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
    /// osu!lazer's process is also called "osu!" but cannot be read this way: it is skipped (see <see cref="OsuClients"/>), and the
    /// memory reader is only created once osu! stable has actually been found, so it never scans lazer's (large) process.
    /// </summary>
    public sealed class OsuMemoryProbe : IOsuProbe, IDisposable
    {
        private StructuredOsuMemoryReader? _reader;

        public OsuProcessInfo? FindProcess()
        {
            OsuProcessInfo? stable = OsuClients.FindStable();
            if (stable != null && _reader == null) _reader = new StructuredOsuMemoryReader();
            return stable;
        }

        public OsuMemorySample? ReadMemory()
        {
            StructuredOsuMemoryReader? reader = _reader;
            if (reader == null || !reader.CanRead) return null;
            OsuBaseAddresses addresses = reader.OsuMemoryAddresses;
            if (!reader.TryRead(addresses.GeneralData)) return null;

            OsuMemoryStatus status = addresses.GeneralData.OsuStatus;
            bool select = status == OsuMemoryStatus.SongSelect
                          || status == OsuMemoryStatus.MultiplayerRoom
                          || status == OsuMemoryStatus.MultiplayerSongSelect;
            if (!select)
                return new OsuMemorySample(false, null, null);

            if (!reader.TryRead(addresses.Beatmap))
                return new OsuMemorySample(true, null, null);

            return new OsuMemorySample(true, addresses.Beatmap.FolderName, addresses.Beatmap.OsuFileName);
        }

        public void Dispose()
        {
            try
            {
                _reader?.Dispose();
            }
            catch (InvalidOperationException)
            {
                // ProcessMemoryDataFinder 0.8.5 calls Task.Dispose() on its internal watcher delay task without awaiting cancellation.
            }
        }
    }
}
