using System;

namespace ProcessMemoryDataFinder
{
    namespace Structured
    {
        public interface IStructuredMemoryReader : IDisposable { }
    }
}

namespace OsuMemoryDataProvider
{
    public enum OsuMemoryStatus
    {
        Unknown = -2, NotRunning = -1, MainMenu = 0, EditingMap = 1, Playing = 2, GameShutdownAnimation = 3, SongSelectEdit = 4,
        SongSelect = 5, ResultsScreen = 7, GameStartAnimation = 10, MultiplayerRooms = 11, MultiplayerRoom = 12, MultiplayerSongSelect = 13,
        MultiplayerResultsscreen = 14, OsuDirect = 15, RankingTagCoop = 17, RankingTeam = 18, ProcessingBeatmaps = 19, Tourney = 22,
    }

    namespace OsuMemoryModels
    {
        namespace Direct
        {
            public class GeneralData { public OsuMemoryStatus OsuStatus { get; set; } }
            public class CurrentBeatmap { public string FolderName { get; set; } public string OsuFileName { get; set; } }
        }

        public class OsuBaseAddresses
        {
            public Direct.GeneralData GeneralData { get; } = new Direct.GeneralData();
            public Direct.CurrentBeatmap Beatmap { get; } = new Direct.CurrentBeatmap();
        }
    }

    public class StructuredOsuMemoryReader : ProcessMemoryDataFinder.Structured.IStructuredMemoryReader
    {
        public StructuredOsuMemoryReader(string mainWindowTitleHint = null) { }
        public OsuMemoryModels.OsuBaseAddresses OsuMemoryAddresses { get; } = new OsuMemoryModels.OsuBaseAddresses();
        public bool CanRead => false;
        public bool TryRead<T>(T readObj) where T : class { throw new NotSupportedException("sandbox stub"); }
        public void Dispose() { }
    }
}
