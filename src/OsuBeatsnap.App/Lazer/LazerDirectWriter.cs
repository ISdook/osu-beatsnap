using System;
using System.IO;

namespace OsuBeatsnap.App.Lazer
{
    /// <summary>What the presenter hands to the osu!lazer database writer (no Realm types leak into the presenter).</summary>
    internal sealed class LazerDirectInput
    {
        public string? LazerFilesFolder;      // what tosu reported (lazer's files\ folder), used to find the data folder
        public string OriginalMd5 = "";
        public string NewOsuPath = "";
        public string NewOsuFileName = "";
        public string? NewAudioPath;
        public string AudioFileName = "";
        public string DifficultyName = "";
        public float DrainRate, CircleSize, OverallDifficulty, ApproachRate;
        public double Rate = 1.0;
        public double? StarRating;
        public int TotalObjectCount = -1, EndTimeObjectCount = -1, PreviewTime = -1;
        public string BackupDirectory = "";
    }

    internal sealed class LazerDirectOutcome
    {
        public bool Success;
        public string Message = "";
        public string? SetTitle;
        public string? BackupPath;
    }

    /// <summary>Adds a difficulty straight into osu!lazer's database (backup first). See OsuBeatsnap.LazerDb.LazerDatabase.</summary>
    internal static class LazerDirectWriter
    {
#if SANDBOX_STUBS
        public static bool Available => false;
        public static LazerDirectOutcome Add(LazerDirectInput input) => new LazerDirectOutcome { Message = "not available in the sandbox build" };
        public static string SelfTest() => "not available in the sandbox build";
#else
        public static bool Available => true;

        public static LazerDirectOutcome Add(LazerDirectInput input)
        {
            string? data = OsuBeatsnap.LazerDb.LazerDatabase.FindDataDirectory(input.LazerFilesFolder);
            if (data == null) return new LazerDirectOutcome { Message = "osu!lazer's data folder (client.realm) was not found" };
            try
            {
                var result = OsuBeatsnap.LazerDb.LazerDatabase.AddDifficulty(new OsuBeatsnap.LazerDb.LazerDifficultyRequest
                {
                    LazerDataDirectory = data,
                    OriginalMd5 = input.OriginalMd5,
                    NewOsuPath = input.NewOsuPath,
                    NewOsuFileName = input.NewOsuFileName,
                    NewAudioPath = input.NewAudioPath,
                    AudioFileName = input.AudioFileName,
                    DifficultyName = input.DifficultyName,
                    DrainRate = input.DrainRate,
                    CircleSize = input.CircleSize,
                    OverallDifficulty = input.OverallDifficulty,
                    ApproachRate = input.ApproachRate,
                    Rate = input.Rate,
                    StarRating = input.StarRating,
                    TotalObjectCount = input.TotalObjectCount,
                    EndTimeObjectCount = input.EndTimeObjectCount,
                    PreviewTime = input.PreviewTime,
                    BackupDirectory = input.BackupDirectory,
                });
                return new LazerDirectOutcome { Success = true, SetTitle = result.SetTitle, BackupPath = result.BackupPath, Message = "added to " + data };
            }
            catch (OsuBeatsnap.LazerDb.LazerDatabaseException ex)
            {
                return new LazerDirectOutcome { Message = ex.Message };
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is DllNotFoundException
                                       || ex is BadImageFormatException || ex is TypeInitializationException || ex is InvalidOperationException)
            {
                Core.Logging.AppLog.Error("lazer database write failed", ex);
                return new LazerDirectOutcome { Message = ex.Message };
            }
        }

        /// <summary>For --selftest: proves Realm's native library loads (creates and measures a scratch database).</summary>
        public static string SelfTest() => "realm file format " + OsuBeatsnap.LazerDb.LazerDatabase.OwnFileFormatVersion();
#endif
    }
}
