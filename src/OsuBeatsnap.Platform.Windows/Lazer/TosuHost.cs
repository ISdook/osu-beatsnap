using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using OsuBeatsnap.Core.Lazer;
using OsuBeatsnap.Core.Logging;

namespace OsuBeatsnap.Platform.Windows.Lazer
{
    /// <summary>
    /// Runs the app's private tosu copy hidden (no console window) while osu!beatsnap runs. The process is put in a Windows job object
    /// that kills it when osu!beatsnap exits, even after a crash, so tosu is never left running in the background.
    /// </summary>
    public sealed class TosuHost : IDisposable
    {
        private readonly TosuInstaller _installer;
        private readonly object _gate = new object();
        private Process? _process;
        private IntPtr _job;
        private bool _installChecked;
        private volatile bool _disposed;

        public TosuHost(TosuInstaller installer) => _installer = installer ?? throw new ArgumentNullException(nameof(installer));

        /// <summary>Progress text while installing ("downloading tosu v4.x...").</summary>
        public event Action<string>? Progress;

        /// <summary>
        /// Makes sure the private tosu runs (installing / updating it once per session first). Returns true when it is running or
        /// was just started. Blocking (download): call it off the UI thread.
        /// </summary>
        public bool EnsureRunning()
        {
            lock (_gate)
            {
                if (_disposed) return false;
                if (_process != null && !HasExited(_process)) return true;

                if (!_installChecked || !_installer.IsInstalled)
                {
                    _installChecked = true;
                    if (!_installer.EnsureInstalled(text => Progress?.Invoke(text)))
                    {
                        AppLog.Warn("tosu: not installed and could not be downloaded");
                        return false;
                    }
                    AppLog.Info("tosu: ready (" + _installer.InstalledTag + ") at " + _installer.ExePath);
                }
                else
                {
                    try { _installer.WriteConfig(); } catch (IOException) { } catch (UnauthorizedAccessException) { }
                }

                try
                {
                    var start = new ProcessStartInfo(_installer.ExePath)
                    {
                        WorkingDirectory = _installer.Root,
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WindowStyle = ProcessWindowStyle.Hidden,
                        RedirectStandardOutput = false,
                        RedirectStandardError = false,
                    };
                    if (_disposed) return false; // the app closed while tosu was being downloaded
                    _process = Process.Start(start);
                    if (_process == null) return false;
                    AttachToJob(_process);
                    if (_disposed) { Kill(_process); return false; }
                    AppLog.Info("tosu: started, pid " + _process.Id);
                    return true;
                }
                catch (Win32Exception ex) { AppLog.Error("tosu: could not start " + _installer.ExePath, ex); return false; }
                catch (InvalidOperationException ex) { AppLog.Error("tosu: could not start", ex); return false; }
            }
        }

        /// <summary>Stops tosu. Never waits for a download in progress (that thread notices <c>_disposed</c> itself).</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Process? process = _process;
            if (process != null) Kill(process);
            IntPtr job = _job;
            _job = IntPtr.Zero;
            if (job != IntPtr.Zero) CloseHandle(job); // closing the job kills anything left in it
        }

        private static void Kill(Process process)
        {
            try { if (!process.HasExited) process.Kill(); }
            catch (Win32Exception) { }
            catch (InvalidOperationException) { }
        }

        private static bool HasExited(Process p)
        {
            try { return p.HasExited; }
            catch (InvalidOperationException) { return true; }
            catch (Win32Exception) { return true; }
        }

        // ---- job object: tosu dies with this process ---------------------------------------------------------------------

        private void AttachToJob(Process process)
        {
            try
            {
                if (_job == IntPtr.Zero)
                {
                    _job = CreateJobObject(IntPtr.Zero, null);
                    if (_job == IntPtr.Zero) return;
                    var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
                    info.BasicLimitInformation.LimitFlags = JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE;
                    int length = Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION));
                    IntPtr ptr = Marshal.AllocHGlobal(length);
                    try
                    {
                        Marshal.StructureToPtr(info, ptr, false);
                        SetInformationJobObject(_job, JobObjectExtendedLimitInformation, ptr, (uint)length);
                    }
                    finally { Marshal.FreeHGlobal(ptr); }
                }
                AssignProcessToJobObject(_job, process.Handle);
            }
            catch (Exception ex) when (ex is EntryPointNotFoundException || ex is DllNotFoundException || ex is Win32Exception || ex is InvalidOperationException)
            {
                // without the job tosu is still stopped by Dispose on a normal exit
            }
        }

        private const int JobObjectExtendedLimitInformation = 9;
        private const uint JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE = 0x2000;

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit;
            public long PerJobUserTimeLimit;
            public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize;
            public UIntPtr MaximumWorkingSetSize;
            public uint ActiveProcessLimit;
            public UIntPtr Affinity;
            public uint PriorityClass;
            public uint SchedulingClass;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct IO_COUNTERS
        {
            public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
            public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit;
            public UIntPtr JobMemoryLimit;
            public UIntPtr PeakProcessMemoryUsed;
            public UIntPtr PeakJobMemoryUsed;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr CreateJobObject(IntPtr lpJobAttributes, string? lpName);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool SetInformationJobObject(IntPtr hJob, int infoClass, IntPtr lpInfo, uint cbInfoLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AssignProcessToJobObject(IntPtr hJob, IntPtr hProcess);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);
    }
}
