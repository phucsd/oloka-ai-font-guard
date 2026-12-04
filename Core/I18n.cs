using System;
using System.Collections.Generic;

namespace OlokaFontGuard.Core
{
    public static class I18n
    {
        private static string _lang = "en";

        public static string CurrentLanguage
        {
            get { return _lang; }
            set
            {
                string v = (value ?? "en").Trim().ToLowerInvariant();
                _lang = (v == "vi") ? "vi" : "en";
            }
        }

        public static bool IsVi { get { return _lang == "vi"; } }

        private static readonly Dictionary<string, string> En = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "WindowTitle", "Oloka AI Font & Registry Guard v1.1.0 — Fix Adobe Illustrator Font Freeze & Handle Leak" },
            { "Subtitle", "Keep 100% of your fonts & 100% Auto-Recovery · Eliminates CoolType.dll HKCU\\Fonts handle leaks on Windows" },
            { "ChkAutoHeal", "Auto-heal newly installed fonts" },
            { "ChkStartup", "Run at Windows startup" },
            { "BtnInspectAi", "🔍 Inspect .ai/.pdf" },
            { "BtnExportCsv", "📄 Export CSV" },
            { "BtnHowItWorks", "❓ How It Works" },
            { "BtnRescan", "🔄 Rescan" },
            { "BtnBackups", "📂 Backups" },

            { "Card1Title", "USER FONT REGISTRY (HKCU)" },
            { "Card1Scanning", "Scanning..." },
            { "Card1Unit", " user fonts (100% preserved)" },
            { "Card1SubScanning", "Auditing HKCU\\Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts..." },
            { "Card1HealthyBadge", "100% Healthy" },
            { "Card1MismatchBadgeFmt", "{0:N0} Mismatched" },
            { "Card1BreakdownFmt", "✔ Valid: {0:N0}   ·   ⚠ Mismatched: {1:N0}   ·   📎 Duplicates kept: {2:N0}   (+{3:N0} HKLM)" },

            { "Card2Title", "ADOBE ILLUSTRATOR LIVE TELEMETRY" },
            { "Card2IdleBadge", "AI Closed" },
            { "Card2HealthyBadge", "Healthy · 0 Leak" },
            { "Card2LeakingBadgeFmt", "Leaking (+{0:0.0}/s)" },
            { "Card2ClosedMain", "Illustrator is closed (Ready to clean cache)" },
            { "Card2ClosedSub", "Ideal time to normalize Registry keys & clear stale AdobeFnt*.lst caches." },
            { "Card2OpenMainFmt", "HKCU\\Fonts Handles: {0:N0}  ·  UI CPU: {1:0}%" },
            { "Card2ProcItemFmt", "{0} (PID {1}): {2:N0} handles | {3:N0} MB RAM | {4}" },
            { "RespondingOk", "Responding" },
            { "RespondingHung", "UI Frozen!" },

            { "Card3Title", "AUTO-RECOVERY & AI FONT CACHE" },
            { "Card3AutoOn", "Auto-Recovery: ON (100%)" },
            { "Card3AutoCustom", "Auto-Recovery: Custom" },
            { "Card3IntervalLabel", "Save Interval:" },
            { "BtnApplyInterval", "Apply" },
            { "BtnCleanCache", "🧹 Clear Stale AI Font Cache" },
            { "Card3NoSettings", "No Adobe Illustrator 30/31 settings directory detected yet." },
            { "Card3SummaryFmt", "{0} · Font caches: {1} files ({2:0.1} MB)" },

            { "BtnFixAll", "⚡ Normalize All Font Registry Keys (100% Auto-Backup)" },
            { "BtnRestore", "⏪ Restore Backup" },
            { "StatusReadyHealthyFmt", "All {0:N0} HKCU font keys match official Windows GFRI_DESCRIPTION names — zero CoolType.dll handle leaks." },
            { "StatusReadyMismatchFmt", "Detected {0:N0} / {1:N0} fonts registered by filename instead of canonical Windows name — click Normalize to fix in seconds." },
            { "SearchPlaceholder", "Search by font name, current key, canonical key, or filename..." },
            { "FilterMismatch", "Mismatched Only" },
            { "FilterAll", "All Fonts" },
            { "FilterValid", "Valid Only" },
            { "FilterDup", "Duplicates Kept" },
            { "FilterCountFmt", "Showing {0:N0} / {1:N0} fonts" },

            { "ColStatus", "Status" },
            { "ColCurrent", "Current Registry Key (HKCU)" },
            { "ColTarget", "Canonical Windows Name (CoolType.dll Match)" },
            { "ColFile", "Font File (100% Preserved)" },

            { "StatusMismatched", "Mismatched Key" },
            { "StatusValid", "Valid (Canonical)" },
            { "StatusDup", "Duplicate (Kept)" },
            { "StatusRaster", "Bitmap (.fon)" },
            { "StatusMissing", "Missing File" },

            { "CtxOpenExplorer", "📂 Reveal Font File in Explorer" },
            { "CtxCopyCurrent", "📋 Copy Current Registry Key" },
            { "CtxCopyTarget", "📋 Copy Canonical Windows Name" },
            { "CtxCopyPath", "📋 Copy Full File Path" },

            { "FooterHint", "Closing this window minimizes to the System Tray to keep protecting Adobe Illustrator in the background." },
            { "BtnExit", "Quit Completely" },

            { "TrayOpen", "Open Oloka AI Font & Registry Guard" },
            { "TrayQuickFix", "Quick Scan & Normalize" },
            { "TrayBackups", "Open Backups Folder (.reg)" },
            { "TraySwitchLang", "Chuyển sang Tiếng Việt (VI)" },
            { "TrayQuit", "Quit Completely" },
            { "TrayBalloonTitle", "Oloka AI Font Guard is running in Tray" },
            { "TrayBalloonBody", "Monitoring HKCU\\Fonts Registry & Adobe Illustrator handle health in the background." }
        };

        private static readonly Dictionary<string, string> Vi = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "WindowTitle", "Oloka AI Font & Registry Guard v1.1.0 — Chống đơ Font & Rò Handle cho Adobe Illustrator" },
            { "Subtitle", "Giữ nguyên 100% kho Font & 100% Auto-Recovery · Triệt tiêu lỗi rò rỉ HKCU\\Fonts của CoolType.dll" },
            { "ChkAutoHeal", "Tự sửa khi cài thêm font mới" },
            { "ChkStartup", "Chạy ngầm cùng Windows" },
            { "BtnInspectAi", "🔍 Soi Font file .ai/.pdf" },
            { "BtnExportCsv", "📄 Xuất CSV" },
            { "BtnHowItWorks", "❓ Cơ chế" },
            { "BtnRescan", "🔄 Quét lại" },
            { "BtnBackups", "📂 Thư mục Backup" },

            { "Card1Title", "KHO FONT WINDOWS (HKCU)" },
            { "Card1Scanning", "Đang quét..." },
            { "Card1Unit", " font user (giữ nguyên 100%)" },
            { "Card1SubScanning", "Đang kiểm tra khóa HKCU\\Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts..." },
            { "Card1HealthyBadge", "100% Đạt chuẩn" },
            { "Card1MismatchBadgeFmt", "{0:N0} khóa lệch tên" },
            { "Card1BreakdownFmt", "✔ Chuẩn: {0:N0}   ·   ⚠ Sai tên khóa: {1:N0}   ·   📎 Bản trùng giữ an toàn: {2:N0}   (+{3:N0} HKLM)" },

            { "Card2Title", "GIÁM SÁT ADOBE ILLUSTRATOR (LIVE)" },
            { "Card2IdleBadge", "Chưa mở AI" },
            { "Card2HealthyBadge", "Ổn định · 0 rò handle" },
            { "Card2LeakingBadgeFmt", "Đang rò (+{0:0.0}/s)" },
            { "Card2ClosedMain", "Illustrator đang đóng (Sẵn sàng dọn Cache)" },
            { "Card2ClosedSub", "Thời điểm lý tưởng để chuẩn hóa Registry & xóa cache font cũ AdobeFnt*.lst." },
            { "Card2OpenMainFmt", "HKCU\\Fonts Handles: {0:N0}  ·  CPU UI: {1:0}%" },
            { "Card2ProcItemFmt", "{0} (PID {1}): {2:N0} handles | {3:N0} MB RAM | {4}" },
            { "RespondingOk", "Phản hồi tốt" },
            { "RespondingHung", "Đang treo UI!" },

            { "Card3Title", "AUTO-RECOVERY & CACHE FONT AI" },
            { "Card3AutoOn", "Auto-Recovery: BẬT (100%)" },
            { "Card3AutoCustom", "Auto-Recovery: Tùy chỉnh" },
            { "Card3IntervalLabel", "Chu kỳ lưu:" },
            { "BtnApplyInterval", "Lưu" },
            { "BtnCleanCache", "🧹 Xóa Cache Font AI Cũ" },
            { "Card3NoSettings", "Chưa tìm thấy thư mục cấu hình Adobe Illustrator 30/31." },
            { "Card3SummaryFmt", "{0} · Cache hiện tại: {1} file ({2:0.1} MB)" },

            { "BtnFixAll", "⚡ Chuẩn Hóa Toàn Bộ Tên Khóa Registry (Tự Động Backup 100%)" },
            { "BtnRestore", "⏪ Khôi phục Backup" },
            { "StatusReadyHealthyFmt", "Tuyệt vời! Toàn bộ {0:N0} font trong HKCU đều đã khớp chuẩn Windows — không còn rò handle CoolType.dll." },
            { "StatusReadyMismatchFmt", "Phát hiện {0:N0} / {1:N0} font bị đăng ký theo tên file thay vì tên chuẩn Windows — bấm Chuẩn Hóa để sửa trong vài giây." },
            { "SearchPlaceholder", "Tìm theo tên font, khóa hiện tại, tên chuẩn hoặc tên file..." },
            { "FilterMismatch", "Chỉ font sai tên khóa" },
            { "FilterAll", "Tất cả font" },
            { "FilterValid", "Đã chuẩn Windows" },
            { "FilterDup", "Bản trùng (giữ an toàn)" },
            { "FilterCountFmt", "Hiển thị {0:N0} / {1:N0} font" },

            { "ColStatus", "Trạng thái" },
            { "ColCurrent", "Tên khóa Registry hiện tại (HKCU)" },
            { "ColTarget", "Tên chuẩn Windows (CoolType.dll khớp 100%)" },
            { "ColFile", "File Font (Giữ nguyên 100%)" },

            { "StatusMismatched", "Sai tên khóa" },
            { "StatusValid", "Chuẩn Windows" },
            { "StatusDup", "Bản trùng (giữ)" },
            { "StatusRaster", "Bitmap (.fon)" },
            { "StatusMissing", "Thiếu file" },

            { "CtxOpenExplorer", "📂 Mở vị trí file Font trong Explorer" },
            { "CtxCopyCurrent", "📋 Sao chép tên khóa hiện tại" },
            { "CtxCopyTarget", "📋 Sao chép tên chuẩn Windows" },
            { "CtxCopyPath", "📋 Sao chép đường dẫn file" },

            { "FooterHint", "Đóng cửa sổ sẽ thu nhỏ xuống khay hệ thống (System Tray) để tiếp tục canh bảo vệ Illustrator." },
            { "BtnExit", "Thoát hoàn toàn" },

            { "TrayOpen", "Mở Oloka AI Font & Registry Guard" },
            { "TrayQuickFix", "Quét & Chuẩn hóa nhanh" },
            { "TrayBackups", "Mở thư mục Backup (.reg)" },
            { "TraySwitchLang", "Switch to English (EN)" },
            { "TrayQuit", "Thoát hoàn toàn" },
            { "TrayBalloonTitle", "Oloka AI Font Guard đang chạy ngầm" },
            { "TrayBalloonBody", "Đang canh bảo vệ khóa Registry Font & theo dõi sức khỏe Adobe Illustrator dưới khay hệ thống." }
        };

        public static string T(string key)
        {
            var dict = IsVi ? Vi : En;
            string val;
            if (dict.TryGetValue(key, out val)) return val;
            if (En.TryGetValue(key, out val)) return val;
            return key;
        }
    }
}
