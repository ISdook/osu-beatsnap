using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace OsuBeatsnap.App.Theme
{
    /// <summary>Loads embedded resources (logical names "Assets.&lt;file&gt;") without keeping streams or files locked.</summary>
    internal static class Assets
    {
        private static readonly Assembly Asm = typeof(Assets).Assembly;

        public static Stream Open(string fileName)
        {
            var s = Asm.GetManifestResourceStream("Assets." + fileName);
            if (s == null) throw new FileNotFoundException("Embedded asset not found: " + fileName);
            return s;
        }

        public static byte[] ReadAllBytes(string fileName)
        {
            using (var s = Open(fileName))
            using (var ms = new MemoryStream())
            {
                s.CopyTo(ms);
                return ms.ToArray();
            }
        }

        /// <summary>Decodes an embedded PNG into a stream-independent bitmap (caller owns/disposes it).</summary>
        public static Bitmap LoadBitmap(string fileName)
        {
            using (var s = Open(fileName))
            using (var tmp = new Bitmap(s))
                return new Bitmap(tmp); // detach from stream
        }

        /// <summary>Loads the title-bar icon at the requested size (falls back to null if the ICO frame cannot be decoded).</summary>
        public static Icon? TryLoadIcon(int size)
        {
            try
            {
                using (var s = Open("app.ico"))
                    return new Icon(s, new Size(size, size));
            }
            catch (Exception ex)
            {
                Core.Logging.AppLog.Warn("could not load the embedded icon at " + size + "px", ex);
                return null;
            }
        }

        /// <summary>
        /// Loads an image from disk into memory and releases the file immediately
        /// (fixes the original's <c>Image.FromFile</c> file-handle leak, 01_REPO_ANALYSIS.md §7.8).
        /// </summary>
        public static Bitmap? TryLoadImageFromDisk(string? path)
        {
            if (string.IsNullOrWhiteSpace(path)) return null;
            try
            {
                if (!File.Exists(path)) return null;
                byte[] bytes = File.ReadAllBytes(path);
                using (var ms = new MemoryStream(bytes))
                using (var tmp = new Bitmap(ms))
                    return new Bitmap(tmp);
            }
            catch
            {
                return null;
            }
        }
    }
}
