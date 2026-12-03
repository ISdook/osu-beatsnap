using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.App
{
    /// <summary>
    /// Mock data used by <c>--demo</c> to reproduce the reference screenshot (handoff/reference-gui.png):
    /// CANDYYYLAND / tofubeats / "Boxart Wongline: FOREVER", 7.63 stars, HP 5, CS 3.4, AR 10 (locked), OD 10,
    /// rate 1.10, BPM 160 (40-160) -> 176 (44-176, locked), presets "230 bpm".."260 bpm".
    /// </summary>
    internal static class DemoData
    {
        public static EditorSnapshot Ready() => new EditorSnapshot
        {
            State = EditorState.Ready,
            BadReason = BadBeatmapReason.NoBeatmapLoaded,
            Artist = "tofubeats",
            Title = "CANDYYYLAND feat. LIZ (Pa's Lam Special Remix)",
            Difficulty = "Boxart Wongline: FOREVER",
            BackgroundFile = CreateDemoBackground(),
            Mode = GameMode.Osu,
            Stars = 7.63m,
            OriginalHP = 5m, OriginalCS = 3.4m, OriginalAR = 10m, OriginalOD = 10m,
            HP = 5m, CS = 3.4m, AR = 10m, OD = 10m,
            ScaledAR = 10.3m, ScaledOD = 10.3m,
            HpLocked = false, CsLocked = false, ArLocked = true, OdLocked = false, BpmLocked = true,
            ScaleAR = false, ScaleOD = false, HardRockCircleSize = false,
            BpmRate = 1.10m,
            OldBpm = 160m, OldMinBpm = 40m, OldMaxBpm = 160m,
            NewBpm = 176m, NewMinBpm = 44m, NewMaxBpm = 176m,
            ProfileNames = new[] { "230 bpm", "240 bpm", "250 bpm", "260 bpm" },
            CreateMapHotkeyText = "X",
            NewMapIsDifferent = true,
        };

        public static EditorSnapshot NotReady() => new EditorSnapshot { State = EditorState.NotReady, BadReason = BadBeatmapReason.NoBeatmapLoaded };

        public static EditorSnapshot Error() => new EditorSnapshot { State = EditorState.NotReady, BadReason = BadBeatmapReason.ErrorLoadingBeatmap };

        public static EditorSnapshot EmptyMap() => Ready() with
        {
            State = EditorState.NotReady,
            BadReason = BadBeatmapReason.EmptyMap,
            Stars = 0m,
        };

        public static EditorSnapshot Generating() => Ready() with { State = EditorState.GeneratingBeatmap };

        /// <summary>Synthetic banner artwork (the reference artwork is not redistributed).</summary>
        private static string CreateDemoBackground()
        {
            string path = Path.Combine(Path.GetTempPath(), "osubeatsnap-demo-bg.png");
            using (var bmp = new Bitmap(420, 160))
            using (var g = Graphics.FromImage(bmp))
            using (var brush = new LinearGradientBrush(new Rectangle(0, 0, 420, 160), Color.FromArgb(214, 224, 160), Color.FromArgb(120, 190, 180), 35f))
            {
                g.FillRectangle(brush, 0, 0, 420, 160);
                using (var accent = new SolidBrush(Color.FromArgb(120, 255, 255, 255)))
                    g.FillEllipse(accent, 60, 20, 190, 130);
                bmp.Save(path, ImageFormat.Png);
            }
            return path;
        }
    }
}
