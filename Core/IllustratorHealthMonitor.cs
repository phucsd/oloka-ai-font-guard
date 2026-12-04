using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace OlokaFontGuard.Core
{
    public sealed class IllustratorProcessSnapshot
    {
        public int Pid { get; set; }
        public bool IsBeta { get; set; }
        public string ChannelLabel { get { return IsBeta ? "Illustrator (Beta)" : "Illustrator 2027"; } }
        public string ExecutablePath { get; set; }
        public bool Responding { get; set; }
        public double WorkingSetMb { get; set; }
        public int TotalHandles { get; set; }
        public int HkcuFontHandles { get; set; }
        public double LeakRatePerSec { get; set; }
        public double MainThreadCpuPercent { get; set; }
        public bool IsLeaking { get { return HkcuFontHandles > 200 || LeakRatePerSec >= 2.0; } }
    }

    public sealed class IllustratorPrefsStatus
    {
        public string Label { get; set; }
        public string SettingsDir { get; set; }
        public string PrefsFilePath { get; set; }
        public bool Exists { get; set; }
        public bool AutoRecoveryEnabled { get; set; }
        public int IntervalIndex { get; set; }
        public bool FontProblemFlag { get; set; }
        public int FontCacheFileCount { get; set; }
        public long FontCacheTotalBytes { get; set; }

        public IllustratorPrefsStatus()
        {
            AutoRecoveryEnabled = true;
            IntervalIndex = 2;
        }

        public static string FormatInterval(int index)
        {
            if (I18n.IsVi)
            {
                switch (index)
                {
                    case 0: return "30 giây";
                    case 1: return "1 phút";
                    case 2: return "2 phút";
                    case 3: return "5 phút";
                    case 4: return "10 phút";
                    case 5: return "15 phút";
                    case 6: return "30 phút";
                    default: return "2 phút";
                }
            }
            switch (index)
            {
                case 0: return "30 sec";
                case 1: return "1 min";
                case 2: return "2 min";
                case 3: return "5 min";
                case 4: return "10 min";
                case 5: return "15 min";
                case 6: return "30 min";
                default: return "2 min";
            }
        }
    }

    public sealed class CacheCleanResult
    {
        public int FilesCleared { get; set; }
        public int PrefsCleaned { get; set; }
    }

    public sealed class IllustratorHealthMonitor
    {
        [DllImport("ntdll.dll")]
        private static extern int NtQuerySystemInformation(
            int SystemInformationClass,
            IntPtr SystemInformation,
            int SystemInformationLength,
            out int ReturnLength);

        [DllImport("ntdll.dll")]
        private static extern int NtQueryObject(
            IntPtr Handle,
            int ObjectInformationClass,
            IntPtr ObjectInformation,
            int ObjectInformationLength,
            out int ReturnLength);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint dwDesiredAccess, bool bInheritHandle, int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DuplicateHandle(
            IntPtr hSourceProcessHandle,
            IntPtr hSourceHandle,
            IntPtr hTargetProcessHandle,
            out IntPtr lpTargetHandle,
            uint dwDesiredAccess,
            bool bInheritHandle,
            uint dwOptions);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetCurrentProcess();

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr hObject);

        [StructLayout(LayoutKind.Sequential)]
        private struct UNICODE_STRING
        {
            public ushort Length;
            public ushort MaximumLength;
            public IntPtr Buffer;
        }

        private sealed class PrevTelemetry
        {
            public DateTime Timestamp;
            public int HkcuFontHandles;
            public TimeSpan MainThreadCpu;
        }

        private readonly Dictionary<int, PrevTelemetry> _prev = new Dictionary<int, PrevTelemetry>();
        private readonly List<int> _handleHistory = new List<int>();
        private ushort? _cachedKeyTypeIndex;

        public IReadOnlyList<int> HandleHistory { get { return _handleHistory; } }

        public List<IllustratorProcessSnapshot> SampleRunningProcesses()
        {
            var list = new List<IllustratorProcessSnapshot>();
            Process[] procs;
            try
            {
                procs = Process.GetProcessesByName("Illustrator");
            }
            catch
            {
                return list;
            }

            if (procs.Length == 0)
            {
                _prev.Clear();
                _handleHistory.Clear();
                return list;
            }

            var targetPids = new HashSet<int>(procs.Select(p => p.Id));
            var fontHandleCounts = CountHkcuFontHandlesForProcesses(targetPids);
            DateTime now = DateTime.UtcNow;

            foreach (var p in procs)
            {
                using (p)
                {
                    try
                    {
                        string exePath = "";
                        try { if (p.MainModule != null) exePath = p.MainModule.FileName ?? ""; } catch { }
                        bool isBeta = exePath.IndexOf("Beta", StringComparison.OrdinalIgnoreCase) >= 0;

                        TimeSpan mainCpu = TimeSpan.Zero;
                        try
                        {
                            ProcessThread mainThread = null;
                            DateTime earliest = DateTime.MaxValue;
                            foreach (ProcessThread t in p.Threads)
                            {
                                try
                                {
                                    if (t.StartTime < earliest)
                                    {
                                        earliest = t.StartTime;
                                        mainThread = t;
                                    }
                                }
                                catch { }
                            }
                            if (mainThread != null) mainCpu = mainThread.TotalProcessorTime;
                        }
                        catch { }

                        int hkcuCount;
                        if (!fontHandleCounts.TryGetValue(p.Id, out hkcuCount)) hkcuCount = 0;

                        double leakRate = 0;
                        double mainCpuPct = 0;

                        PrevTelemetry prev;
                        if (_prev.TryGetValue(p.Id, out prev))
                        {
                            double dt = (now - prev.Timestamp).TotalSeconds;
                            if (dt >= 0.4)
                            {
                                leakRate = Math.Max(0, (hkcuCount - prev.HkcuFontHandles) / dt);
                                double dCpu = (mainCpu - prev.MainThreadCpu).TotalSeconds;
                                mainCpuPct = Math.Min(100.0, Math.Max(0.0, (dCpu / dt) * 100.0));
                            }
                        }

                        _prev[p.Id] = new PrevTelemetry
                        {
                            Timestamp = now,
                            HkcuFontHandles = hkcuCount,
                            MainThreadCpu = mainCpu
                        };

                        list.Add(new IllustratorProcessSnapshot
                        {
                            Pid = p.Id,
                            IsBeta = isBeta,
                            ExecutablePath = exePath,
                            Responding = p.Responding,
                            WorkingSetMb = Math.Round(p.WorkingSet64 / (1024.0 * 1024.0), 1),
                            TotalHandles = p.HandleCount,
                            HkcuFontHandles = hkcuCount,
                            LeakRatePerSec = Math.Round(leakRate, 1),
                            MainThreadCpuPercent = Math.Round(mainCpuPct, 0)
                        });
                    }
                    catch { }
                }
            }

            foreach (int oldPid in _prev.Keys.Where(k => !targetPids.Contains(k)).ToList())
                _prev.Remove(oldPid);

            var sorted = list.OrderByDescending(x => x.IsBeta).ThenBy(x => x.Pid).ToList();
            if (sorted.Count > 0)
            {
                _handleHistory.Add(sorted[0].HkcuFontHandles);
                if (_handleHistory.Count > 28) _handleHistory.RemoveAt(0);
            }
            return sorted;
        }

        private Dictionary<int, int> CountHkcuFontHandlesForProcesses(HashSet<int> pids)
        {
            var result = pids.ToDictionary(id => id, _ => 0);
            if (pids.Count == 0) return result;

            int len = 8 * 1024 * 1024;
            IntPtr buf = Marshal.AllocHGlobal(len);
            var procHandles = new Dictionary<int, IntPtr>();

            try
            {
                foreach (int pid in pids)
                {
                    IntPtr hp = OpenProcess(0x0040, false, pid);
                    if (hp != IntPtr.Zero) procHandles[pid] = hp;
                }
                if (procHandles.Count == 0) return result;

                int ret;
                int status;
                while ((status = NtQuerySystemInformation(64, buf, len, out ret)) == unchecked((int)0xC0000004))
                {
                    Marshal.FreeHGlobal(buf);
                    len = ret + 2 * 1024 * 1024;
                    buf = Marshal.AllocHGlobal(len);
                }
                if (status != 0) return result;

                long numHandles = Marshal.ReadInt64(buf, 0);
                long basePtr = buf.ToInt64() + 16;
                IntPtr queryBuf = Marshal.AllocHGlobal(2048);

                try
                {
                    for (long i = 0; i < numHandles; i++)
                    {
                        long entry = basePtr + i * 40;
                        long upid = Marshal.ReadInt64(new IntPtr(entry + 8));
                        IntPtr hProc;
                        if (upid > int.MaxValue || !procHandles.TryGetValue((int)upid, out hProc))
                            continue;

                        ushort typeIdx = (ushort)Marshal.ReadInt16(new IntPtr(entry + 0x1E));
                        if (_cachedKeyTypeIndex.HasValue && typeIdx != _cachedKeyTypeIndex.Value)
                            continue;

                        IntPtr hVal = new IntPtr(Marshal.ReadInt64(new IntPtr(entry + 0x10)));
                        IntPtr dup;
                        if (!DuplicateHandle(hProc, hVal, GetCurrentProcess(), out dup, 0, false, 2))
                            continue;

                        try
                        {
                            if (!_cachedKeyTypeIndex.HasValue)
                            {
                                string tname = QueryObjUnicode(dup, 2, queryBuf, 2048);
                                if (tname == "Key")
                                    _cachedKeyTypeIndex = typeIdx;
                                else
                                    continue;
                            }

                            string objName = QueryObjUnicode(dup, 1, queryBuf, 2048);
                            if (!string.IsNullOrEmpty(objName)
                                && objName.IndexOf(@"\REGISTRY\USER\", StringComparison.OrdinalIgnoreCase) >= 0
                                && objName.EndsWith(@"CurrentVersion\Fonts", StringComparison.OrdinalIgnoreCase))
                            {
                                result[(int)upid]++;
                            }
                        }
                        finally
                        {
                            CloseHandle(dup);
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(queryBuf);
                }
            }
            catch { }
            finally
            {
                foreach (var hp in procHandles.Values) CloseHandle(hp);
                Marshal.FreeHGlobal(buf);
            }

            return result;
        }

        private static string QueryObjUnicode(IntPtr hObj, int infoClass, IntPtr buf, int bufLen)
        {
            int ret;
            if (NtQueryObject(hObj, infoClass, buf, bufLen, out ret) != 0) return null;
            var us = (UNICODE_STRING)Marshal.PtrToStructure(buf, typeof(UNICODE_STRING));
            if (us.Buffer == IntPtr.Zero || us.Length == 0) return null;
            return Marshal.PtrToStringUni(us.Buffer, us.Length / 2);
        }

        public static List<IllustratorPrefsStatus> InspectIllustratorSettings()
        {
            var results = new List<IllustratorPrefsStatus>();
            string adobeRoaming = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Adobe");
            if (!Directory.Exists(adobeRoaming)) return results;

            var dirs = Directory.GetDirectories(adobeRoaming, "Adobe Illustrator *Settings*")
                .OrderByDescending(d => d.IndexOf("Beta", StringComparison.OrdinalIgnoreCase) >= 0)
                .ThenByDescending(d => d)
                .ToList();

            var iso8859 = Encoding.GetEncoding("ISO-8859-1");

            foreach (string dir in dirs)
            {
                string x64Dir = Path.Combine(dir, "en_US", "x64");
                if (!Directory.Exists(x64Dir))
                {
                    var found = Directory.GetDirectories(dir, "x64", SearchOption.AllDirectories).FirstOrDefault();
                    if (found == null) continue;
                    x64Dir = found;
                }

                string prefsFile = Path.Combine(x64Dir, "Adobe Illustrator Prefs");
                string folderName = Path.GetFileName(dir) ?? "";
                bool isBeta = folderName.IndexOf("Beta", StringComparison.OrdinalIgnoreCase) >= 0;
                string shortVer = folderName.Replace("Adobe Illustrator ", "").Replace(" Settings", "");
                var st = new IllustratorPrefsStatus
                {
                    Label = isBeta ? ("AI Beta " + shortVer.Replace(" Beta", "")) : ("AI " + shortVer),
                    SettingsDir = x64Dir,
                    PrefsFilePath = prefsFile,
                    Exists = File.Exists(prefsFile)
                };

                if (st.Exists)
                {
                    try
                    {
                        string raw = File.ReadAllText(prefsFile, iso8859);
                        var mCr = Regex.Match(raw, @"/CrashRecovery\s*\{([^}]*)\}", RegexOptions.Singleline);
                        if (mCr.Success)
                        {
                            string body = mCr.Groups[1].Value;
                            var mAuto = Regex.Match(body, @"/AutomaticallySave\s+(\d+)");
                            if (mAuto.Success) st.AutoRecoveryEnabled = mAuto.Groups[1].Value != "0";

                            var mInt = Regex.Match(body, @"/IdleLoopTimeInterval\s+(\d+)");
                            int idx;
                            if (mInt.Success && int.TryParse(mInt.Groups[1].Value, out idx))
                                st.IntervalIndex = idx;
                        }
                        var mFp = Regex.Match(raw, @"/fontProblem\s+(\d+)");
                        if (mFp.Success) st.FontProblemFlag = mFp.Groups[1].Value != "0";
                    }
                    catch { }
                }

                foreach (string fn in new[] { "AdobeFnt_OSFonts.lst", "IllustratorFnt.lst", "fontTemp.lst" })
                {
                    string fp = Path.Combine(x64Dir, fn);
                    if (File.Exists(fp))
                    {
                        st.FontCacheFileCount++;
                        st.FontCacheTotalBytes += new FileInfo(fp).Length;
                    }
                }

                results.Add(st);
            }

            return results;
        }

        public static int UpdateAutoRecoveryInterval(int intervalIndex)
        {
            if (Process.GetProcessesByName("Illustrator").Length > 0)
                throw new InvalidOperationException(I18n.IsVi
                    ? "Vui lòng đóng Adobe Illustrator trước khi đổi chu kỳ lưu Auto-Recovery."
                    : "Please close Adobe Illustrator before changing the Auto-Recovery interval.");

            int updatedCount = 0;
            var iso8859 = Encoding.GetEncoding("ISO-8859-1");

            foreach (var st in InspectIllustratorSettings().Where(s => s.Exists))
            {
                string raw = File.ReadAllText(st.PrefsFilePath, iso8859);
                string updated = Regex.Replace(
                    raw,
                    @"(/CrashRecovery\s*\{[^}]*?/IdleLoopTimeInterval\s+)\d+",
                    "${1}" + intervalIndex,
                    RegexOptions.Singleline);

                // Ensure AutomaticallySave remains 1 (ON)
                updated = Regex.Replace(
                    updated,
                    @"(/CrashRecovery\s*\{[^}]*?/AutomaticallySave\s+)\d+",
                    "${1}1",
                    RegexOptions.Singleline);

                if (raw != updated)
                {
                    File.Copy(st.PrefsFilePath, st.PrefsFilePath + ".bak", true);
                    File.WriteAllText(st.PrefsFilePath, updated, iso8859);
                    updatedCount++;
                }
            }
            return updatedCount;
        }

        public static CacheCleanResult CleanIllustratorFontCachesAndResetFlag()
        {
            if (Process.GetProcessesByName("Illustrator").Length > 0)
                throw new InvalidOperationException(I18n.IsVi
                    ? "Vui lòng lưu file (Ctrl+S) và đóng Adobe Illustrator trước khi xóa cache font."
                    : "Please save your work (Ctrl+S) and close Adobe Illustrator before clearing font caches.");

            int filesCleared = 0;
            int prefsCleaned = 0;
            var iso8859 = Encoding.GetEncoding("ISO-8859-1");

            foreach (var st in InspectIllustratorSettings())
            {
                foreach (string fn in new[] { "AdobeFnt_OSFonts.lst", "IllustratorFnt.lst", "fontTemp.lst" })
                {
                    string fp = Path.Combine(st.SettingsDir, fn);
                    if (File.Exists(fp))
                    {
                        try
                        {
                            File.Delete(fp);
                            filesCleared++;
                        }
                        catch { }
                    }
                }

                if (st.Exists && st.FontProblemFlag)
                {
                    try
                    {
                        string raw = File.ReadAllText(st.PrefsFilePath, iso8859);
                        string updated = Regex.Replace(raw, @"/fontProblem\s+1\b", "/fontProblem 0");
                        if (raw != updated)
                        {
                            File.Copy(st.PrefsFilePath, st.PrefsFilePath + ".bak", true);
                            File.WriteAllText(st.PrefsFilePath, updated, iso8859);
                            prefsCleaned++;
                        }
                    }
                    catch { }
                }
            }

            return new CacheCleanResult { FilesCleared = filesCleared, PrefsCleaned = prefsCleaned };
        }
    }
}
