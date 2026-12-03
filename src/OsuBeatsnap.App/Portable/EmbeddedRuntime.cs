using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace OsuBeatsnap.App.Portable
{
    /// <summary>
    /// Makes the portable single-file build work. The release exe (built with <c>-p:Portable=true</c>) carries every file the normal
    /// build places next to the exe (managed DLLs, libmp3lame, binaries\oppai.exe, binaries\soundstretch.exe, version.txt) as
    /// embedded resources named <c>Embedded/&lt;relative path&gt;</c>. On start they are unpacked once into
    /// <c>%LOCALAPPDATA%\osu-beatsnap\runtime\&lt;build id&gt;</c> and managed assemblies are loaded from there.
    /// A normal (non-portable) build has no such resources: then <see cref="Directory"/> is simply the exe's folder.
    /// Uses only the base class library: it runs before any other assembly can be loaded.
    /// </summary>
    internal static class EmbeddedRuntime
    {
        private const string Prefix = "Embedded/";

        /// <summary>Folder holding the app's DLLs, <c>binaries\</c> and <c>version.txt</c>.</summary>
        public static string Directory { get; private set; } = AppDomain.CurrentDomain.BaseDirectory;

        public static bool IsPortable { get; private set; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        public static void Initialize()
        {
            Assembly self = typeof(EmbeddedRuntime).Assembly;
            var resources = new List<string>();
            foreach (string name in self.GetManifestResourceNames())
                if (name.StartsWith(Prefix, StringComparison.Ordinal)) resources.Add(name);
            if (resources.Count == 0) return;

            string buildId = self.ManifestModule.ModuleVersionId.ToString("N").Substring(0, 12);
            string root = RuntimeRoot();
            string target = Path.Combine(root, buildId);
            Extract(self, resources, target);

            Directory = target;
            IsPortable = true;
            AppDomain.CurrentDomain.AssemblyResolve += ResolveFromRuntime;
            try { SetDllDirectory(target); } catch (EntryPointNotFoundException) { } catch (DllNotFoundException) { } // libmp3lame.*.dll

            RemoveOldRuntimes(root, buildId);
        }

        private static string RuntimeRoot()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local)) local = Path.GetTempPath();
            return Path.Combine(local, "osu-beatsnap", "runtime");
        }

        private static void Extract(Assembly self, List<string> resources, string target)
        {
            foreach (string name in resources)
            {
                string relative = name.Substring(Prefix.Length).Replace('\\', '/').TrimStart('/');
                string path = Path.Combine(target, relative.Replace('/', Path.DirectorySeparatorChar));
                using (Stream? source = self.GetManifestResourceStream(name))
                {
                    if (source == null) continue;
                    if (File.Exists(path) && new FileInfo(path).Length == source.Length) continue; // already unpacked
                    System.IO.Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
                    using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write))
                        source.CopyTo(output);
                    try
                    {
                        if (File.Exists(path)) File.Delete(path);
                        File.Move(temp, path);
                    }
                    catch (IOException)
                    {
                        // a second copy of the app unpacked the same file at the same moment (or it is in use): keep that one
                        try { File.Delete(temp); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                    }
                }
            }
        }

        private static Assembly? ResolveFromRuntime(object? sender, ResolveEventArgs args)
        {
            string simpleName;
            try { simpleName = new AssemblyName(args.Name).Name; }
            catch (Exception ex) when (ex is ArgumentException || ex is FileLoadException) { return null; }
            if (simpleName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)) return null;

            foreach (Assembly loaded in AppDomain.CurrentDomain.GetAssemblies())
                if (string.Equals(loaded.GetName().Name, simpleName, StringComparison.OrdinalIgnoreCase)) return loaded;

            foreach (string ext in new[] { ".dll", ".exe" })
            {
                string path = Path.Combine(Directory, simpleName + ext);
                if (File.Exists(path)) return Assembly.LoadFrom(path);
            }
            return null;
        }

        private static void RemoveOldRuntimes(string root, string current)
        {
            try
            {
                foreach (string dir in System.IO.Directory.GetDirectories(root))
                {
                    if (string.Equals(Path.GetFileName(dir), current, StringComparison.OrdinalIgnoreCase)) continue;
                    try { System.IO.Directory.Delete(dir, true); }
                    catch (IOException) { }               // another running version still uses it
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
