using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using OsuBeatsnap.Core.Detection;

namespace OsuBeatsnap.Platform.Windows.Detection
{
    /// <summary>
    /// Tells osu! stable and osu!lazer apart. Both run as a process called "osu!"; lazer is recognised by <c>osu.Game.dll</c> next to
    /// its exe (or an "osulazer" install path). The answer is cached per process id, so the 500 ms checks stay cheap.
    /// </summary>
    public static class OsuClients
    {
        private static readonly Dictionary<int, (bool IsLazer, string? Path)> Cache = new Dictionary<int, (bool, string?)>();
        private static readonly object Gate = new object();

        /// <summary>The running osu! stable process, or null (lazer instances are ignored).</summary>
        public static OsuProcessInfo? FindStable()
        {
            foreach (var (id, isLazer, path) in Scan())
                if (!isLazer) return new OsuProcessInfo(id, path);
            return null;
        }

        /// <summary>osu!lazer's exe: the running one, else the default install (<c>%LOCALAPPDATA%\osulazer</c>); null when not found.</summary>
        public static string? FindLazerExe()
        {
            foreach (var (_, isLazer, path) in Scan())
                if (isLazer && !string.IsNullOrEmpty(path) && File.Exists(path)) return path;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            foreach (string candidate in new[]
            {
                Path.Combine(local, "osulazer", "current", "osu!.exe"),   // Velopack install (current releases)
                Path.Combine(local, "osulazer", "osu!.exe"),              // Squirrel stub (older installs)
            })
            {
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        public static bool IsStableRunning() => FindStable() != null;

        public static bool IsLazerRunning()
        {
            foreach (var (_, isLazer, _) in Scan())
                if (isLazer) return true;
            return false;
        }

        public static bool LooksLikeLazer(string? exePath)
        {
            if (string.IsNullOrEmpty(exePath)) return false;
            if (exePath!.IndexOf("osulazer", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            try
            {
                string? dir = Path.GetDirectoryName(exePath);
                return dir != null && File.Exists(Path.Combine(dir, "osu.Game.dll"));
            }
            catch (Exception ex) when (ex is ArgumentException || ex is IOException || ex is UnauthorizedAccessException) { return false; }
        }

        private static List<(int Id, bool IsLazer, string? Path)> Scan()
        {
            var result = new List<(int, bool, string?)>();
            Process[] processes = Process.GetProcessesByName("osu!");
            try
            {
                lock (Gate)
                {
                    var alive = new HashSet<int>();
                    foreach (Process p in processes)
                    {
                        int id;
                        try { id = p.Id; } catch (InvalidOperationException) { continue; }
                        alive.Add(id);
                        if (!Cache.TryGetValue(id, out var info))
                        {
                            string? path = null;
                            try { path = p.MainModule?.FileName; }
                            catch (Win32Exception) { }            // 32/64-bit mismatch or access denied: treat as stable, no path
                            catch (InvalidOperationException) { continue; } // exited while we looked
                            info = (LooksLikeLazer(path), path);
                            Cache[id] = info;
                        }
                        result.Add((id, info.IsLazer, info.Path));
                    }
                    foreach (int stale in new List<int>(Cache.Keys))
                        if (!alive.Contains(stale)) Cache.Remove(stale);
                }
            }
            finally
            {
                foreach (Process p in processes) p.Dispose();
            }
            return result;
        }
    }
}
