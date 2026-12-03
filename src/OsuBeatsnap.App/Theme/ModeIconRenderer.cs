using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using OsuBeatsnap.Core.Models;

namespace OsuBeatsnap.App.Theme
{
    /// <summary>
    /// Tints the white 48x48 mode PNGs via an RGB <see cref="ColorMatrix"/> into a (w+2)x(h+2) bitmap
    /// (original: Icons.cs:GenerateIcon). Results are cached per (mode, colour) so no bitmap is allocated per frame
    /// (fixes the original's per-tick leak, §7.8).
    /// </summary>
    internal static class ModeIconRenderer
    {
        private static readonly Dictionary<GameMode, Bitmap> Sources = new Dictionary<GameMode, Bitmap>();
        private static readonly Dictionary<long, Bitmap> Tinted = new Dictionary<long, Bitmap>();
        private static readonly object Gate = new object();

        private static string FileFor(GameMode mode)
        {
            switch (mode)
            {
                case GameMode.Taiko: return "taiko.png";
                case GameMode.CatchTheBeat: return "catch.png";
                case GameMode.Mania: return "mania.png";
                default: return "standard.png";
            }
        }

        public static Bitmap Get(GameMode mode, Color tint)
        {
            long key = ((long)(int)mode << 32) | (uint)tint.ToArgb();
            lock (Gate)
            {
                if (Tinted.TryGetValue(key, out var cached)) return cached;
                if (!Sources.TryGetValue(mode, out var src))
                {
                    src = Assets.LoadBitmap(FileFor(mode));
                    Sources[mode] = src;
                }

                var result = new Bitmap(src.Width + 2, src.Height + 2, PixelFormat.Format32bppArgb);
                var cm = new ColorMatrix(new[]
                {
                    new[] { tint.R / 255f, 0f, 0f, 0f, 0f },
                    new[] { 0f, tint.G / 255f, 0f, 0f, 0f },
                    new[] { 0f, 0f, tint.B / 255f, 0f, 0f },
                    new[] { 0f, 0f, 0f, 1f, 0f },
                    new[] { 0f, 0f, 0f, 0f, 1f },
                });
                using (var ia = new ImageAttributes())
                using (var g = Graphics.FromImage(result))
                {
                    ia.SetColorMatrix(cm);
                    g.CompositingMode = CompositingMode.SourceOver;
                    g.DrawImage(src, new Rectangle(0, 0, src.Width, src.Height), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
                }
                Tinted[key] = result;
                return result;
            }
        }

        public static void DisposeAll()
        {
            lock (Gate)
            {
                foreach (var b in Tinted.Values) b.Dispose();
                foreach (var b in Sources.Values) b.Dispose();
                Tinted.Clear();
                Sources.Clear();
            }
        }
    }
}
