using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Media;
using Microsoft.Win32;

namespace OlokaFontGuard.Core
{
    public enum FontEntryStatus
    {
        Valid,
        Mismatched,
        DuplicateKept,
        SystemRasterIgnored,
        MissingFile
    }

    public sealed class FontAuditItem
    {
        public string CurrentRegName { get; set; }
        public string TargetRegName { get; set; }
        public string RawValueData { get; set; }
        public string ResolvedFilePath { get; set; }
        public string FileName { get; set; }
        public string OfficialDescription { get; set; }
        public FontEntryStatus Status { get; set; }

        public FontAuditItem()
        {
            CurrentRegName = "";
            TargetRegName = "";
            RawValueData = "";
            ResolvedFilePath = "";
            FileName = "";
            OfficialDescription = "";
        }

        public string StatusLabel
        {
            get
            {
                switch (Status)
                {
                    case FontEntryStatus.Mismatched: return I18n.T("StatusMismatched");
                    case FontEntryStatus.Valid: return I18n.T("StatusValid");
                    case FontEntryStatus.DuplicateKept: return I18n.T("StatusDup");
                    case FontEntryStatus.SystemRasterIgnored: return I18n.T("StatusRaster");
                    case FontEntryStatus.MissingFile: return I18n.T("StatusMissing");
                    default: return "Other";
                }
            }
        }

        public SolidColorBrush BadgeBackground
        {
            get
            {
                switch (Status)
                {
                    case FontEntryStatus.Mismatched: return new SolidColorBrush(Color.FromRgb(68, 40, 14));
                    case FontEntryStatus.Valid: return new SolidColorBrush(Color.FromRgb(18, 52, 40));
                    case FontEntryStatus.DuplicateKept: return new SolidColorBrush(Color.FromRgb(28, 42, 68));
                    case FontEntryStatus.MissingFile: return new SolidColorBrush(Color.FromRgb(68, 22, 26));
                    default: return new SolidColorBrush(Color.FromRgb(38, 45, 58));
                }
            }
        }

        public SolidColorBrush BadgeForeground
        {
            get
            {
                switch (Status)
                {
                    case FontEntryStatus.Mismatched: return new SolidColorBrush(Color.FromRgb(255, 180, 58));
                    case FontEntryStatus.Valid: return new SolidColorBrush(Color.FromRgb(52, 211, 153));
                    case FontEntryStatus.DuplicateKept: return new SolidColorBrush(Color.FromRgb(125, 178, 255));
                    case FontEntryStatus.MissingFile: return new SolidColorBrush(Color.FromRgb(248, 113, 113));
                    default: return new SolidColorBrush(Color.FromRgb(165, 178, 198));
                }
            }
        }

        public bool NeedsRename
        {
            get { return !string.Equals(CurrentRegName, TargetRegName, StringComparison.Ordinal); }
        }
    }

    public sealed class FontAuditReport
    {
        public DateTime ScannedAt { get; set; }
        public int TotalHkcuEntries { get; set; }
        public int TotalHklmEntries { get; set; }
        public int ValidCount { get; set; }
        public int MismatchedCount { get; set; }
        public int DuplicateKeptCount { get; set; }
        public int RasterIgnoredCount { get; set; }
        public int MissingFileCount { get; set; }
        public List<FontAuditItem> Items { get; set; }

        public FontAuditReport()
        {
            ScannedAt = DateTime.Now;
            Items = new List<FontAuditItem>();
        }
    }

    public sealed class DocumentFontCheckItem
    {
        public string FontIdentifier { get; set; }
        public string Status { get; set; }
        public string MatchedFile { get; set; }
    }

    public sealed class BackupEntryDto
    {
        public string Key { get; set; }
        public string Value { get; set; }
    }

    public sealed class BackupMetadata
    {
        public string Id { get; set; }
        public DateTime CreatedAt { get; set; }
        public int EntryCount { get; set; }
        public string JsonPath { get; set; }
        public string RegPath { get; set; }
        public string Note { get; set; }

        public string DisplayTitle
        {
            get { return string.Format("{0:yyyy-MM-dd HH:mm:ss} — {1:N0} fonts", CreatedAt, EntryCount); }
        }
    }

    public sealed class BackupPayload
    {
        public long CreatedAtTicks { get; set; }
        public string Note { get; set; }
        public List<BackupEntryDto> Entries { get; set; }
    }

    public sealed class NormalizationResult
    {
        public int RenamedCount { get; set; }
        public int TotalAfter { get; set; }
        public BackupMetadata Backup { get; set; }
    }

    public sealed class ProgressStep
    {
        public int Current { get; set; }
        public int Total { get; set; }
        public string Message { get; set; }
    }

    internal sealed class RawFontRecord
    {
        public string RegName;
        public string RawVal;
        public string ResolvedPath;
        public string Ext;
        public string Desc;
        public string Suffix;
    }

    public static class FontRegistryEngine
    {
        public const string FontsSubKey = @"Software\Microsoft\Windows NT\CurrentVersion\Fonts";

        [DllImport("gdi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetFontResourceInfoW(
            string lpszFilename,
            ref uint cbBuffer,
            IntPtr lpBuffer,
            uint dwQueryType);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegOpenKeyExW(
            UIntPtr hKey,
            string lpSubKey,
            uint ulOptions,
            int samDesired,
            out IntPtr phkResult);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegQueryInfoKeyW(
            IntPtr hKey,
            IntPtr lpClass,
            IntPtr lpcchClass,
            IntPtr lpReserved,
            out uint lpcSubKeys,
            out uint lpcbMaxSubKeyLen,
            out uint lpcbMaxClassLen,
            out uint lpcValues,
            out uint lpcbMaxValueNameLen,
            out uint lpcbMaxValueLen,
            out uint lpcbSecurityDescriptor,
            out long lpftLastWriteTime);

        [DllImport("advapi32.dll")]
        private static extern int RegCloseKey(IntPtr hKey);

        [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern IntPtr SendMessageTimeoutW(
            IntPtr hWnd,
            uint Msg,
            IntPtr wParam,
            IntPtr lParam,
            uint fuFlags,
            uint uTimeout,
            out IntPtr lpdwResult);

        private const uint WM_FONTCHANGE = 0x001D;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        private static JavaScriptSerializer CreateJson()
        {
            var s = new JavaScriptSerializer();
            s.MaxJsonLength = int.MaxValue;
            return s;
        }

        public static string AppDataRoot
        {
            get
            {
                string p = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OlokaFontGuard");
                Directory.CreateDirectory(p);
                return p;
            }
        }

        public static string BackupDir
        {
            get
            {
                string p = Path.Combine(AppDataRoot, "Backups");
                Directory.CreateDirectory(p);
                return p;
            }
        }

        public static DateTime GetHkcuFontsLastWriteTimeUtc()
        {
            IntPtr hk;
            if (RegOpenKeyExW(new UIntPtr(0x80000001u), FontsSubKey, 0, 0x20019, out hk) != 0)
                return DateTime.MinValue;
            try
            {
                uint sk, msk, mc, v, mvn, mv, sd;
                long ft;
                if (RegQueryInfoKeyW(hk, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero,
                    out sk, out msk, out mc, out v, out mvn, out mv, out sd, out ft) == 0 && ft > 0)
                {
                    return DateTime.FromFileTimeUtc(ft);
                }
            }
            finally
            {
                RegCloseKey(hk);
            }
            return DateTime.MinValue;
        }

        public static string ResolveFontFilePath(string rawVal)
        {
            if (string.IsNullOrWhiteSpace(rawVal)) return "";
            if (Path.IsPathRooted(rawVal)) return rawVal;
            string userFonts = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                @"Microsoft\Windows\Fonts",
                rawVal);
            if (File.Exists(userFonts)) return userFonts;
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), rawVal);
        }

        public static string QueryOfficialFontDescription(string filePath)
        {
            if (string.IsNullOrEmpty(filePath) || !File.Exists(filePath)) return null;

            uint cb = 0;
            GetFontResourceInfoW(filePath, ref cb, IntPtr.Zero, 1);
            if (cb > 2 && cb < 16384)
            {
                IntPtr buf = Marshal.AllocHGlobal((int)cb + 4);
                try
                {
                    if (GetFontResourceInfoW(filePath, ref cb, buf, 1))
                    {
                        string s = Marshal.PtrToStringUni(buf);
                        if (s != null)
                        {
                            s = s.Trim('\0', ' ', '\t', '\r', '\n');
                            if (!string.IsNullOrWhiteSpace(s))
                                return s;
                        }
                    }
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }

            return ReadSfntFullFontName(filePath);
        }

        public static string ReadSfntFullFontName(string filePath)
        {
            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 16) return null;
                    using (var br = new BinaryReader(fs))
                    {
                        byte[] tag0 = br.ReadBytes(4);
                        string magic = Encoding.ASCII.GetString(tag0);
                        if (magic == "ttcf")
                        {
                            br.ReadUInt32();
                            uint numFonts = ReadBE32(br);
                            if (numFonts == 0 || numFonts > 64) return null;
                            var offsets = new uint[numFonts];
                            for (int i = 0; i < numFonts; i++) offsets[i] = ReadBE32(br);
                            var names = new List<string>();
                            foreach (uint off in offsets)
                            {
                                string n = ReadSingleSfntName(fs, br, off, 4);
                                if (!string.IsNullOrWhiteSpace(n) && !names.Contains(n, StringComparer.OrdinalIgnoreCase))
                                    names.Add(n);
                            }
                            return names.Count > 0 ? string.Join(" & ", names) : null;
                        }
                        return ReadSingleSfntName(fs, br, 0, 4);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        public static string ReadSfntPostScriptName(string filePath)
        {
            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 16) return null;
                    using (var br = new BinaryReader(fs))
                    {
                        byte[] tag0 = br.ReadBytes(4);
                        if (Encoding.ASCII.GetString(tag0) == "ttcf") return null;
                        return ReadSingleSfntName(fs, br, 0, 6);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private static string ReadSingleSfntName(FileStream fs, BinaryReader br, uint tableDirOffset, ushort wantedNameId)
        {
            fs.Seek(tableDirOffset + 4, SeekOrigin.Begin);
            ushort numTables = ReadBE16(br);
            fs.Seek(tableDirOffset + 12, SeekOrigin.Begin);

            uint nameOffset = 0, nameLen = 0;
            for (int i = 0; i < numTables; i++)
            {
                string tag = Encoding.ASCII.GetString(br.ReadBytes(4));
                br.ReadUInt32();
                uint off = ReadBE32(br);
                uint len = ReadBE32(br);
                if (tag == "name")
                {
                    nameOffset = off;
                    nameLen = len;
                    break;
                }
            }
            if (nameOffset == 0 || nameLen < 6 || nameOffset + 6 > fs.Length) return null;

            fs.Seek(nameOffset, SeekOrigin.Begin);
            ReadBE16(br);
            ushort count = ReadBE16(br);
            ushort strOffset = ReadBE16(br);

            string winEn = null;
            string anyWin = null;
            string mac = null;

            long recBase = nameOffset + 6;
            for (int i = 0; i < count; i++)
            {
                if (recBase + (i + 1) * 12 > fs.Length) break;
                fs.Seek(recBase + i * 12, SeekOrigin.Begin);
                ushort pid = ReadBE16(br);
                ushort eid = ReadBE16(br);
                ushort lid = ReadBE16(br);
                ushort nid = ReadBE16(br);
                ushort slen = ReadBE16(br);
                ushort soff = ReadBE16(br);

                if (nid != wantedNameId || slen == 0) continue;
                long absStr = nameOffset + strOffset + soff;
                if (absStr + slen > fs.Length) continue;

                fs.Seek(absStr, SeekOrigin.Begin);
                byte[] raw = br.ReadBytes(slen);
                if (pid == 3 && (eid == 1 || eid == 10))
                {
                    string val = Encoding.BigEndianUnicode.GetString(raw).Trim('\0', ' ');
                    if (!string.IsNullOrWhiteSpace(val))
                    {
                        if (lid == 0x0409) { winEn = val; break; }
                        if (anyWin == null) anyWin = val;
                    }
                }
                else if (pid == 1 && eid == 0 && mac == null)
                {
                    string val = Encoding.ASCII.GetString(raw).Trim('\0', ' ');
                    if (!string.IsNullOrWhiteSpace(val)) mac = val;
                }
            }
            return winEn ?? anyWin ?? mac;
        }

        private static ushort ReadBE16(BinaryReader br)
        {
            byte b1 = br.ReadByte(), b2 = br.ReadByte();
            return (ushort)((b1 << 8) | b2);
        }

        private static uint ReadBE32(BinaryReader br)
        {
            byte b1 = br.ReadByte(), b2 = br.ReadByte(), b3 = br.ReadByte(), b4 = br.ReadByte();
            return ((uint)b1 << 24) | ((uint)b2 << 16) | ((uint)b3 << 8) | b4;
        }

        private static bool IsCffOpenType(string filePath)
        {
            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length < 4) return false;
                    byte[] hdr = new byte[4];
                    if (fs.Read(hdr, 0, 4) < 4) return false;
                    return hdr[0] == (byte)'O' && hdr[1] == (byte)'T' && hdr[2] == (byte)'T' && hdr[3] == (byte)'O';
                }
            }
            catch
            {
                return filePath.EndsWith(".otf", StringComparison.OrdinalIgnoreCase);
            }
        }

        private static string StripTypeSuffix(string regName, out string detectedSuffix, out bool wasTtcCollectionSuffix)
        {
            wasTtcCollectionSuffix = false;
            if (regName.EndsWith(" (TrueType)", StringComparison.OrdinalIgnoreCase))
            {
                detectedSuffix = " (TrueType)";
                return regName.Substring(0, regName.Length - 11);
            }
            if (regName.EndsWith(" (OpenType)", StringComparison.OrdinalIgnoreCase))
            {
                detectedSuffix = " (OpenType)";
                return regName.Substring(0, regName.Length - 11);
            }
            if (regName.EndsWith(" (TrueType Collection)", StringComparison.OrdinalIgnoreCase))
            {
                // CoolType.dll ONLY strips " (TrueType)" and " (OpenType)" — never " (TrueType Collection)"!
                wasTtcCollectionSuffix = true;
                detectedSuffix = " (TrueType)";
                return regName.Substring(0, regName.Length - 22);
            }
            detectedSuffix = "";
            return regName;
        }

        private static bool IsRasterFontEntry(string ext, string regName)
        {
            return ext == ".fon" || ext == ".fnt"
                || regName.EndsWith(" (Font)", StringComparison.OrdinalIgnoreCase)
                || regName.EndsWith(" (All res)", StringComparison.OrdinalIgnoreCase);
        }

        private static bool LooksLikeDuplicateCopyFile(string fileName)
        {
            string stem = Path.GetFileNameWithoutExtension(fileName) ?? "";
            return stem.EndsWith("_0", StringComparison.Ordinal)
                || stem.EndsWith("_1", StringComparison.Ordinal)
                || stem.EndsWith(" (1)", StringComparison.Ordinal)
                || stem.EndsWith(" - Copy", StringComparison.OrdinalIgnoreCase);
        }

        public static FontAuditReport AuditHkcuFonts()
        {
            var report = new FontAuditReport();

            try
            {
                using (var hklm = Registry.LocalMachine.OpenSubKey(FontsSubKey, false))
                {
                    if (hklm != null) report.TotalHklmEntries = hklm.ValueCount;
                }
            }
            catch { }

            using (var hkcu = Registry.CurrentUser.OpenSubKey(FontsSubKey, false))
            {
                if (hkcu == null) return report;
                var pairs = new List<BackupEntryDto>();
                foreach (string rn in hkcu.GetValueNames())
                {
                    pairs.Add(new BackupEntryDto { Key = rn, Value = Convert.ToString(hkcu.GetValue(rn)) ?? "" });
                }
                return AuditFromEntries(pairs, report.TotalHklmEntries);
            }
        }

        public static FontAuditReport AuditFromEntries(List<BackupEntryDto> entries, int hklmCount)
        {
            var report = new FontAuditReport
            {
                TotalHkcuEntries = entries.Count,
                TotalHklmEntries = hklmCount
            };

            var rawItems = new List<RawFontRecord>(entries.Count);
            var hadBadTtcSuffix = new bool[entries.Count];

            for (int k = 0; k < entries.Count; k++)
            {
                string rn = entries[k].Key;
                string rv = entries[k].Value ?? "";
                string path = ResolveFontFilePath(rv);
                string ext = (Path.GetExtension(path) ?? "").ToLowerInvariant();
                string origSuffix;
                bool badTtc;
                StripTypeSuffix(rn, out origSuffix, out badTtc);
                hadBadTtcSuffix[k] = badTtc;

                if (IsRasterFontEntry(ext, rn) || string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    rawItems.Add(new RawFontRecord { RegName = rn, RawVal = rv, ResolvedPath = path, Ext = ext, Desc = null, Suffix = origSuffix });
                    continue;
                }

                string desc = QueryOfficialFontDescription(path);
                string targetSuffix = !string.IsNullOrEmpty(origSuffix)
                    ? origSuffix
                    : (IsCffOpenType(path) ? " (OpenType)" : " (TrueType)");

                rawItems.Add(new RawFontRecord { RegName = rn, RawVal = rv, ResolvedPath = path, Ext = ext, Desc = desc, Suffix = targetSuffix });
            }

            var usedFinalNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var pendingByDesc = new Dictionary<string, List<int>>(StringComparer.OrdinalIgnoreCase);
            var auditArr = new FontAuditItem[rawItems.Count];

            for (int i = 0; i < rawItems.Count; i++)
            {
                var it = rawItems[i];
                var item = new FontAuditItem
                {
                    CurrentRegName = it.RegName,
                    RawValueData = it.RawVal,
                    ResolvedFilePath = it.ResolvedPath,
                    FileName = Path.GetFileName(it.ResolvedPath) ?? ""
                };

                if (IsRasterFontEntry(it.Ext, it.RegName))
                {
                    item.Status = FontEntryStatus.SystemRasterIgnored;
                    item.TargetRegName = it.RegName;
                    item.OfficialDescription = "(Bitmap system font)";
                    usedFinalNames.Add(item.TargetRegName);
                    report.RasterIgnoredCount++;
                }
                else if (string.IsNullOrEmpty(it.ResolvedPath) || !File.Exists(it.ResolvedPath))
                {
                    item.Status = FontEntryStatus.MissingFile;
                    item.TargetRegName = it.RegName;
                    item.OfficialDescription = "(Missing file)";
                    usedFinalNames.Add(item.TargetRegName);
                    report.MissingFileCount++;
                }
                else if (string.IsNullOrWhiteSpace(it.Desc))
                {
                    string dummy; bool dt;
                    item.Status = FontEntryStatus.Valid;
                    item.TargetRegName = it.RegName;
                    item.OfficialDescription = StripTypeSuffix(it.RegName, out dummy, out dt);
                    usedFinalNames.Add(item.TargetRegName);
                    report.ValidCount++;
                }
                else
                {
                    item.OfficialDescription = it.Desc;
                    List<int> list;
                    if (!pendingByDesc.TryGetValue(it.Desc, out list))
                    {
                        list = new List<int>();
                        pendingByDesc[it.Desc] = list;
                    }
                    list.Add(i);
                }

                auditArr[i] = item;
            }

            foreach (var kv in pendingByDesc)
            {
                List<int> indices = kv.Value;
                indices.Sort((a, b) =>
                {
                    string d1, d2; bool t1, t2;
                    string sa = StripTypeSuffix(rawItems[a].RegName, out d1, out t1);
                    string sb = StripTypeSuffix(rawItems[b].RegName, out d2, out t2);
                    bool matchA = !t1 && string.Equals(sa, rawItems[a].Desc, StringComparison.OrdinalIgnoreCase);
                    bool matchB = !t2 && string.Equals(sb, rawItems[b].Desc, StringComparison.OrdinalIgnoreCase);
                    if (matchA != matchB) return matchA ? -1 : 1;

                    bool dupA = LooksLikeDuplicateCopyFile(auditArr[a].FileName);
                    bool dupB = LooksLikeDuplicateCopyFile(auditArr[b].FileName);
                    if (dupA != dupB) return dupA ? 1 : -1;

                    return string.Compare(auditArr[a].FileName, auditArr[b].FileName, StringComparison.OrdinalIgnoreCase);
                });

                for (int pos = 0; pos < indices.Count; pos++)
                {
                    int idx = indices[pos];
                    var raw = rawItems[idx];
                    var item = auditArr[idx];
                    string canonicalDesc = raw.Desc;
                    string dm; bool badTtc;
                    string strippedCurrent = StripTypeSuffix(raw.RegName, out dm, out badTtc);

                    if (pos == 0)
                    {
                        string candidate = canonicalDesc + raw.Suffix;
                        if (!usedFinalNames.Contains(candidate))
                        {
                            if (!badTtc && !string.IsNullOrEmpty(dm) && string.Equals(strippedCurrent, canonicalDesc, StringComparison.OrdinalIgnoreCase))
                            {
                                item.TargetRegName = raw.RegName;
                                usedFinalNames.Add(raw.RegName);
                                item.Status = FontEntryStatus.Valid;
                                report.ValidCount++;
                            }
                            else
                            {
                                item.TargetRegName = candidate;
                                usedFinalNames.Add(candidate);
                                item.Status = FontEntryStatus.Mismatched;
                                report.MismatchedCount++;
                            }
                            continue;
                        }
                    }

                    if (!usedFinalNames.Contains(raw.RegName))
                    {
                        item.TargetRegName = raw.RegName;
                        usedFinalNames.Add(raw.RegName);
                    }
                    else
                    {
                        int n = 2;
                        string dupCandidate;
                        do
                        {
                            dupCandidate = string.Format("{0} #{1}{2}", canonicalDesc, n, raw.Suffix);
                            n++;
                        } while (usedFinalNames.Contains(dupCandidate));
                        item.TargetRegName = dupCandidate;
                        usedFinalNames.Add(dupCandidate);
                    }
                    item.Status = FontEntryStatus.DuplicateKept;
                    report.DuplicateKeptCount++;
                }
            }

            report.Items = auditArr
                .OrderByDescending(x => x.Status == FontEntryStatus.Mismatched)
                .ThenBy(x => x.FileName, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return report;
        }

        public static List<DocumentFontCheckItem> InspectDocumentFonts(string docPath)
        {
            var foundNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var fs = new FileStream(docPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                int maxRead = (int)Math.Min(fs.Length, 12L * 1024 * 1024);
                byte[] buf = new byte[maxRead];
                int n = fs.Read(buf, 0, maxRead);
                string text = Encoding.UTF8.GetString(buf, 0, n);

                foreach (Match m in Regex.Matches(text, @"<stFnt:fontName>([^<]+)</stFnt:fontName>"))
                    foundNames.Add(m.Groups[1].Value.Trim());

                if (foundNames.Count == 0)
                {
                    foreach (Match m in Regex.Matches(text, @"/BaseFont\s*/([A-Za-z0-9+\-_,.]+)"))
                    {
                        string bf = m.Groups[1].Value.Trim();
                        if (bf.Length > 7 && bf[6] == '+') bf = bf.Substring(7);
                        if (!string.IsNullOrWhiteSpace(bf)) foundNames.Add(bf);
                    }
                }
            }

            // Build lookup from installed HKLM + HKCU fonts
            var byKey = new Dictionary<string, Tuple<string, string, bool>>(StringComparer.OrdinalIgnoreCase);

            try
            {
                using (var hklm = Registry.LocalMachine.OpenSubKey(FontsSubKey, false))
                {
                    if (hklm != null)
                    {
                        foreach (string rn in hklm.GetValueNames())
                        {
                            string rv = Convert.ToString(hklm.GetValue(rn)) ?? "";
                            string p = ResolveFontFilePath(rv);
                            string fn = Path.GetFileName(p);
                            string sfx; bool bt;
                            string clean = StripTypeSuffix(rn, out sfx, out bt);
                            var entry = Tuple.Create("HKLM", fn, false);
                            byKey[clean] = entry;
                            byKey[clean.Replace(" ", "")] = entry;
                            byKey[clean.Replace(" ", "-")] = entry;
                            string ps = ReadSfntPostScriptName(p);
                            if (!string.IsNullOrEmpty(ps)) byKey[ps] = entry;
                        }
                    }
                }
            }
            catch { }

            var hkcuAudit = AuditHkcuFonts();
            foreach (var it in hkcuAudit.Items)
            {
                bool mis = it.Status == FontEntryStatus.Mismatched;
                var entry = Tuple.Create("HKCU", it.FileName, mis);
                if (!string.IsNullOrEmpty(it.OfficialDescription))
                {
                    if (!byKey.ContainsKey(it.OfficialDescription))
                        byKey[it.OfficialDescription] = entry;
                    string compact = it.OfficialDescription.Replace(" ", "");
                    if (!byKey.ContainsKey(compact))
                        byKey[compact] = entry;
                }
                string ps = ReadSfntPostScriptName(it.ResolvedFilePath);
                if (!string.IsNullOrEmpty(ps) && !byKey.ContainsKey(ps))
                    byKey[ps] = entry;
                string stem = Path.GetFileNameWithoutExtension(it.FileName) ?? "";
                if (!string.IsNullOrEmpty(stem) && !byKey.ContainsKey(stem))
                    byKey[stem] = entry;
            }

            var results = new List<DocumentFontCheckItem>();
            foreach (string fn in foundNames.OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                Tuple<string, string, bool> hit;
                if (byKey.TryGetValue(fn, out hit) || byKey.TryGetValue(fn.Replace("-", " "), out hit) || byKey.TryGetValue(fn.Replace("-", ""), out hit))
                {
                    string st = hit.Item3
                        ? (I18n.IsVi ? "⚠ Có cài (HKCU lệch khóa!)" : "⚠ Installed (HKCU Key Mismatch!)")
                        : (I18n.IsVi ? ("✔ Sẵn sàng (" + hit.Item1 + ")") : ("✔ Healthy (" + hit.Item1 + ")"));
                    results.Add(new DocumentFontCheckItem { FontIdentifier = fn, Status = st, MatchedFile = hit.Item2 });
                }
                else
                {
                    results.Add(new DocumentFontCheckItem
                    {
                        FontIdentifier = fn,
                        Status = I18n.IsVi ? "❌ Chưa cài trên máy" : "❌ Missing on System",
                        MatchedFile = "—"
                    });
                }
            }
            return results;
        }

        public static void ExportCsv(FontAuditReport report, string csvPath)
        {
            var sb = new StringBuilder();
            sb.AppendLine("Status,CurrentRegistryKey,CanonicalWindowsKey,FileName,FullFilePath");
            foreach (var it in report.Items)
            {
                sb.AppendLine(string.Format("\"{0}\",\"{1}\",\"{2}\",\"{3}\",\"{4}\"",
                    it.StatusLabel.Replace("\"", "\"\""),
                    it.CurrentRegName.Replace("\"", "\"\""),
                    it.TargetRegName.Replace("\"", "\"\""),
                    it.FileName.Replace("\"", "\"\""),
                    it.ResolvedFilePath.Replace("\"", "\"\"")));
            }
            File.WriteAllText(csvPath, sb.ToString(), Encoding.UTF8);
        }

        public static BackupMetadata CreateBackup(string note)
        {
            using (var hkcu = Registry.CurrentUser.OpenSubKey(FontsSubKey, false))
            {
                if (hkcu == null)
                    throw new InvalidOperationException("Cannot open HKCU\\...\\Fonts registry key.");

                string[] names = hkcu.GetValueNames();
                Array.Sort(names, StringComparer.OrdinalIgnoreCase);

                var entries = new List<BackupEntryDto>(names.Length);
                foreach (string n in names)
                {
                    string v = Convert.ToString(hkcu.GetValue(n)) ?? "";
                    entries.Add(new BackupEntryDto { Key = n, Value = v });
                }

                DateTime now = DateTime.Now;
                string stamp = now.ToString("yyyyMMdd_HHmmss");
                string regPath = Path.Combine(BackupDir, "HKCU_Fonts_" + stamp + ".reg");
                string jsonPath = Path.Combine(BackupDir, "HKCU_Fonts_" + stamp + ".json");

                var sb = new StringBuilder();
                sb.AppendLine("Windows Registry Editor Version 5.00");
                sb.AppendLine();
                sb.AppendLine(@"[HKEY_CURRENT_USER\Software\Microsoft\Windows NT\CurrentVersion\Fonts]");
                foreach (var kv in entries)
                {
                    string ek = kv.Key.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    string ev = kv.Value.Replace("\\", "\\\\").Replace("\"", "\\\"");
                    sb.AppendLine(string.Format("\"{0}\"=\"{1}\"", ek, ev));
                }
                File.WriteAllText(regPath, sb.ToString(), Encoding.Unicode);

                var payload = new BackupPayload
                {
                    CreatedAtTicks = now.Ticks,
                    Note = note ?? "Auto-Backup",
                    Entries = entries
                };
                File.WriteAllText(jsonPath, CreateJson().Serialize(payload), Encoding.UTF8);

                return new BackupMetadata
                {
                    Id = stamp,
                    CreatedAt = now,
                    EntryCount = entries.Count,
                    JsonPath = jsonPath,
                    RegPath = regPath,
                    Note = payload.Note
                };
            }
        }

        public static List<BackupMetadata> ListBackups()
        {
            var list = new List<BackupMetadata>();
            if (!Directory.Exists(BackupDir)) return list;
            var json = CreateJson();

            foreach (string jf in Directory.GetFiles(BackupDir, "HKCU_Fonts_*.json").OrderByDescending(x => x))
            {
                try
                {
                    var payload = json.Deserialize<BackupPayload>(File.ReadAllText(jf, Encoding.UTF8));
                    if (payload == null || payload.Entries == null) continue;
                    string rf = Path.ChangeExtension(jf, ".reg");
                    DateTime dt = payload.CreatedAtTicks > 0
                        ? new DateTime(payload.CreatedAtTicks, DateTimeKind.Local)
                        : File.GetLastWriteTime(jf);
                    list.Add(new BackupMetadata
                    {
                        Id = Path.GetFileNameWithoutExtension(jf),
                        CreatedAt = dt,
                        EntryCount = payload.Entries.Count,
                        JsonPath = jf,
                        RegPath = rf,
                        Note = string.IsNullOrWhiteSpace(payload.Note) ? "Backup" : payload.Note
                    });
                }
                catch { }
            }
            return list;
        }

        public static FontAuditReport LoadAuditFromBackupFile(string backupJsonPath, int hklmCount)
        {
            var payload = CreateJson().Deserialize<BackupPayload>(File.ReadAllText(backupJsonPath, Encoding.UTF8));
            if (payload == null || payload.Entries == null) return AuditHkcuFonts();
            return AuditFromEntries(payload.Entries, hklmCount);
        }

        public static NormalizationResult ApplyNormalization(FontAuditReport report, IProgress<ProgressStep> progress)
        {
            var backup = CreateBackup(I18n.IsVi ? "Sao lưu tự động trước khi chuẩn hóa" : "Auto-backup before normalization");
            var toChange = report.Items.Where(x => x.NeedsRename).ToList();
            if (toChange.Count == 0)
            {
                return new NormalizationResult { RenamedCount = 0, TotalAfter = report.TotalHkcuEntries, Backup = backup };
            }

            using (var hkcu = Registry.CurrentUser.OpenSubKey(FontsSubKey, true))
            {
                if (hkcu == null)
                    throw new InvalidOperationException("Cannot write to HKCU\\...\\Fonts.");

                int totalSteps = toChange.Count * 2;
                int step = 0;

                foreach (var item in toChange)
                {
                    hkcu.DeleteValue(item.CurrentRegName, false);
                    step++;
                    if (progress != null && (step % 250 == 0 || step == toChange.Count))
                    {
                        progress.Report(new ProgressStep
                        {
                            Current = step,
                            Total = totalSteps,
                            Message = I18n.IsVi
                                ? string.Format("Đang dọn khóa cũ ({0:N0}/{1:N0})...", step, toChange.Count)
                                : string.Format("Removing legacy key names ({0:N0}/{1:N0})...", step, toChange.Count)
                        });
                    }
                }

                int written = 0;
                foreach (var item in toChange)
                {
                    hkcu.SetValue(item.TargetRegName, item.RawValueData, RegistryValueKind.String);
                    written++;
                    step++;
                    if (progress != null && (written % 250 == 0 || written == toChange.Count))
                    {
                        progress.Report(new ProgressStep
                        {
                            Current = step,
                            Total = totalSteps,
                            Message = I18n.IsVi
                                ? string.Format("Đang ghi tên chuẩn Windows ({0:N0}/{1:N0})...", written, toChange.Count)
                                : string.Format("Writing canonical Windows keys ({0:N0}/{1:N0})...", written, toChange.Count)
                        });
                    }
                }

                hkcu.Flush();
                int finalCount = hkcu.ValueCount;

                IntPtr res;
                SendMessageTimeoutW(HWND_BROADCAST, WM_FONTCHANGE, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 800, out res);

                return new NormalizationResult
                {
                    RenamedCount = written,
                    TotalAfter = finalCount,
                    Backup = backup
                };
            }
        }

        public static int RestoreBackup(BackupMetadata meta)
        {
            if (!File.Exists(meta.JsonPath))
                throw new FileNotFoundException("Backup JSON file not found.", meta.JsonPath);

            var payload = CreateJson().Deserialize<BackupPayload>(File.ReadAllText(meta.JsonPath, Encoding.UTF8));
            if (payload == null || payload.Entries == null)
                throw new InvalidDataException("Invalid backup JSON payload.");

            CreateBackup(string.Format("Pre-restore safety snapshot ({0:HH:mm:ss})", meta.CreatedAt));

            using (var hkcu = Registry.CurrentUser.OpenSubKey(FontsSubKey, true))
            {
                if (hkcu == null)
                    throw new InvalidOperationException("Cannot open HKCU\\...\\Fonts for restore.");

                foreach (string existing in hkcu.GetValueNames())
                {
                    hkcu.DeleteValue(existing, false);
                }

                foreach (var kv in payload.Entries)
                {
                    hkcu.SetValue(kv.Key, kv.Value, RegistryValueKind.String);
                }

                hkcu.Flush();
                IntPtr res;
                SendMessageTimeoutW(HWND_BROADCAST, WM_FONTCHANGE, IntPtr.Zero, IntPtr.Zero, SMTO_ABORTIFHUNG, 800, out res);
                return hkcu.ValueCount;
            }
        }
    }
}
