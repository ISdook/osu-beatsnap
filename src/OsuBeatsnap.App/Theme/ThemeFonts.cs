using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace OsuBeatsnap.App.Theme
{
    /// <summary>
    /// Cached font instances. <c>Comfortaa Bold</c> is loaded from the embedded TTF into a
    /// <see cref="PrivateFontCollection"/>; <c>Segoe UI</c> is used for title bar / banner / buttons (§3.2).
    /// Everything is disposed together by <see cref="DisposeAll"/> (fixes the original's per-update Font leaks).
    /// </summary>
    internal static class ThemeFonts
    {
        private static PrivateFontCollection? _collection;
        private static IntPtr _fontMemory = IntPtr.Zero;
        private static FontFamily? _comfortaa;
        private static readonly Dictionary<string, Font> Cache = new Dictionary<string, Font>();
        private static readonly object Gate = new object();

        public static void Initialize()
        {
            lock (Gate)
            {
                if (_collection != null) return;
                var pfc = new PrivateFontCollection();
                try
                {
                    byte[] data = Assets.ReadAllBytes("Comfortaa-Bold.ttf");
                    _fontMemory = Marshal.AllocCoTaskMem(data.Length);
                    Marshal.Copy(data, 0, _fontMemory, data.Length);
                    pfc.AddMemoryFont(_fontMemory, data.Length);
                    if (pfc.Families.Length > 0) _comfortaa = pfc.Families[0];
                }
                catch
                {
                    _comfortaa = null; // falls back to a system font in Comfortaa()
                }
                _collection = pfc;
            }
        }

        public static FontFamily ComfortaaFamily
        {
            get
            {
                Initialize();
                return _comfortaa ?? FontFamily.GenericSansSerif;
            }
        }

        /// <summary>Comfortaa Bold at the given point size (points, as used by the original designer).</summary>
        public static Font Comfortaa(float points)
        {
            string key = "C|" + points.ToString(System.Globalization.CultureInfo.InvariantCulture);
            lock (Gate)
            {
                if (!Cache.TryGetValue(key, out var f))
                {
                    f = CreateComfortaa(points);
                    Cache[key] = f;
                }
                return f;
            }
        }

        /// <summary>
        /// Creates Comfortaa Bold from the private collection. Some GDI+ implementations (libgdiplus/Mono) can build a
        /// Font from a private family but fail to measure it, so the result is validated and, if needed, replaced by the
        /// installed family of the same name and finally by the generic sans-serif family.
        /// </summary>
        private static Font CreateComfortaa(float points)
        {
            try
            {
                var f = new Font(ComfortaaFamily, points, FontStyle.Bold, GraphicsUnit.Point);
                _ = f.Height; // throws on implementations that cannot use private families
                return f;
            }
            catch (ArgumentException) { }

            try
            {
                var f = new Font("Comfortaa", points, FontStyle.Bold, GraphicsUnit.Point);
                _ = f.Height;
                return f;
            }
            catch (ArgumentException) { }

            return new Font(FontFamily.GenericSansSerif, points, FontStyle.Bold, GraphicsUnit.Point);
        }

        /// <summary>Segoe UI font (points by default; pass <see cref="GraphicsUnit.Pixel"/> for the banner sizes).</summary>
        public static Font Segoe(float size, FontStyle style = FontStyle.Regular, GraphicsUnit unit = GraphicsUnit.Point, string family = "Segoe UI")
        {
            string key = "S|" + family + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + (int)style + "|" + (int)unit;
            lock (Gate)
            {
                if (!Cache.TryGetValue(key, out var f))
                {
                    f = new Font(family, size, style, unit);
                    Cache[key] = f;
                }
                return f;
            }
        }

        public static void DisposeAll()
        {
            lock (Gate)
            {
                foreach (var f in Cache.Values) f.Dispose();
                Cache.Clear();
                _comfortaa = null;
                _collection?.Dispose();
                _collection = null;
                if (_fontMemory != IntPtr.Zero)
                {
                    Marshal.FreeCoTaskMem(_fontMemory);
                    _fontMemory = IntPtr.Zero;
                }
            }
        }
    }
}
