using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using OlokaFontGuard.Core;

namespace OlokaFontGuard
{
    public partial class App : System.Windows.Application
    {
        private static Mutex _singleInstanceMutex;
        private static EventWaitHandle _showWindowEvent;

        [DllImport("kernel32.dll")]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll")]
        private static extern bool FreeConsole();

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            try
            {
                Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
            }
            catch { }

            string auditOutPath = null;
            string screenshotPath = null;
            string screenshotLang = "en";
            string fromBackupJson = null;
            bool demoLeak = false;

            for (int i = 0; i < e.Args.Length; i++)
            {
                if (string.Equals(e.Args[i], "--cli-audit", StringComparison.OrdinalIgnoreCase))
                {
                    auditOutPath = (i + 1 < e.Args.Length && !e.Args[i + 1].StartsWith("--")) ? e.Args[i + 1] : "-";
                }
                else if (string.Equals(e.Args[i], "--screenshot", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                {
                    screenshotPath = e.Args[++i];
                }
                else if (string.Equals(e.Args[i], "--lang", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                {
                    screenshotLang = e.Args[++i];
                }
                else if (string.Equals(e.Args[i], "--from-backup", StringComparison.OrdinalIgnoreCase) && i + 1 < e.Args.Length)
                {
                    fromBackupJson = e.Args[++i];
                }
                else if (string.Equals(e.Args[i], "--demo-leak", StringComparison.OrdinalIgnoreCase))
                {
                    demoLeak = true;
                }
            }

            if (auditOutPath != null)
            {
                var audit = FontRegistryEngine.AuditHkcuFonts();
                var mon = new IllustratorHealthMonitor();
                var procs = mon.SampleRunningProcesses();
                var prefs = IllustratorHealthMonitor.InspectIllustratorSettings();
                var summary = new
                {
                    ok = true,
                    version = "1.1.0",
                    defaultLanguage = "en",
                    totalHkcuFonts = audit.TotalHkcuEntries,
                    totalHklmFonts = audit.TotalHklmEntries,
                    validCount = audit.ValidCount,
                    mismatchedCount = audit.MismatchedCount,
                    duplicateKeptCount = audit.DuplicateKeptCount,
                    rasterIgnoredCount = audit.RasterIgnoredCount,
                    missingFileCount = audit.MissingFileCount,
                    backupsAvailable = FontRegistryEngine.ListBackups().Count,
                    illustratorProcesses = procs,
                    illustratorSettings = prefs
                };
                var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
                string json = ser.Serialize(summary);
                if (auditOutPath == "-")
                {
                    AttachConsole(-1);
                    Console.WriteLine(json);
                    FreeConsole();
                }
                else
                {
                    File.WriteAllText(auditOutPath, json, Encoding.UTF8);
                }
                Shutdown(0);
                return;
            }

            if (screenshotPath != null)
            {
                I18n.CurrentLanguage = screenshotLang;
                var shotWin = new MainWindow(false, null, isScreenshotMode: true);
                shotWin.Show();
                shotWin.RenderDocumentationScreenshotAsync(screenshotPath, fromBackupJson, demoLeak);
                return;
            }

            bool createdNew;
            _singleInstanceMutex = new Mutex(true, @"Local\OlokaFontGuard_SingleInstance_Mutex", out createdNew);
            _showWindowEvent = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\OlokaFontGuard_ShowWindow_Event");

            if (!createdNew)
            {
                _showWindowEvent.Set();
                Shutdown(0);
                return;
            }

            bool startInTray = e.Args.Any(a => string.Equals(a, "--tray", StringComparison.OrdinalIgnoreCase));
            var win = new MainWindow(startInTray, _showWindowEvent, isScreenshotMode: false);
            MainWindow = win;
            if (!startInTray)
            {
                win.Show();
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try { if (_singleInstanceMutex != null) _singleInstanceMutex.ReleaseMutex(); } catch { }
            if (_singleInstanceMutex != null) _singleInstanceMutex.Dispose();
            if (_showWindowEvent != null) _showWindowEvent.Dispose();
            base.OnExit(e);
        }
    }
}
