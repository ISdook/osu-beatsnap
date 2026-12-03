using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace OsuBeatsnap.Core.Logging;

/// <summary>
/// Small thread-safe file log: <c>%LOCALAPPDATA%\osu-beatsnap\logs\osu-beatsnap.log</c> (rolled over to <c>.old.log</c> at 2 MB).
/// Does nothing until <see cref="Initialize"/> is called, so tests and tools are unaffected. Logging never throws.
/// </summary>
public static class AppLog
{
    private const long MaxBytes = 2 * 1024 * 1024;
    private const int RecentLines = 300;
    private static readonly object Gate = new object();
    private static readonly Queue<string> Recent = new Queue<string>();
    private static string? _path;

    public static string? FilePath => _path;
    public static string? Directory => _path == null ? null : Path.GetDirectoryName(_path);

    public static void Initialize(string logDirectory)
    {
        try
        {
            System.IO.Directory.CreateDirectory(logDirectory);
            lock (Gate) _path = Path.Combine(logDirectory, "osu-beatsnap.log");
            Info("---- osu!beatsnap started ----");
        }
        catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is ArgumentException) { _path = null; }
    }

    public static void Info(string message) => Write("INFO ", message, null);
    public static void Warn(string message, Exception? ex = null) => Write("WARN ", message, ex);
    public static void Error(string message, Exception? ex = null) => Write("ERROR", message, ex);

    /// <summary>The last lines written (for crash reports).</summary>
    public static string RecentText()
    {
        lock (Gate) return string.Join(Environment.NewLine, Recent.ToArray());
    }

    private static void Write(string level, string message, Exception? ex)
    {
        string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + level + " [" +
                      Thread.CurrentThread.ManagedThreadId.ToString(CultureInfo.InvariantCulture) + "] " + message +
                      (ex != null ? Environment.NewLine + "    " + ex.ToString().Replace(Environment.NewLine, Environment.NewLine + "    ") : "");
        lock (Gate)
        {
            Recent.Enqueue(line);
            while (Recent.Count > RecentLines) Recent.Dequeue();
            if (_path == null) return;
            try
            {
                var info = new FileInfo(_path);
                if (info.Exists && info.Length > MaxBytes)
                {
                    string old = Path.Combine(info.DirectoryName!, "osu-beatsnap.old.log");
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(_path, old);
                }
                File.AppendAllText(_path, line + Environment.NewLine, Encoding.UTF8);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }
        }
    }

    /// <summary>Writes <c>crash-&lt;time&gt;.txt</c> next to the log and returns its path (null when that failed).</summary>
    public static string? WriteCrashReport(Exception ex, string context, string version)
    {
        Error("CRASH (" + context + ")", ex);
        string? dir = Directory;
        if (dir == null) return null;
        try
        {
            string file = Path.Combine(dir, "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".txt");
            var sb = new StringBuilder();
            sb.AppendLine("osu!beatsnap crash report");
            sb.AppendLine("version: " + version);
            sb.AppendLine("time: " + DateTime.Now.ToString("u", CultureInfo.InvariantCulture));
            sb.AppendLine("os: " + Environment.OSVersion + (Environment.Is64BitOperatingSystem ? " x64" : " x86"));
            sb.AppendLine(".NET: " + Environment.Version);
            sb.AppendLine("where: " + context);
            sb.AppendLine();
            sb.AppendLine(ex.ToString());
            sb.AppendLine();
            sb.AppendLine("---- recent log ----");
            sb.AppendLine(RecentText());
            File.WriteAllText(file, sb.ToString(), Encoding.UTF8);
            return file;
        }
        catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
    }
}
