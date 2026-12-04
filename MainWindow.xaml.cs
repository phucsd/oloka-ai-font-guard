using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using OlokaFontGuard.Core;
using Forms = System.Windows.Forms;
using MediaColor = System.Windows.Media.Color;
using Path = System.IO.Path;

namespace OlokaFontGuard
{
    public partial class MainWindow : Window
    {
        private readonly IllustratorHealthMonitor _aiMonitor = new IllustratorHealthMonitor();
        private readonly DispatcherTimer _liveTimer;
        private readonly Forms.NotifyIcon _trayIcon;
        private readonly EventWaitHandle _showWindowEvent;
        private readonly bool _isScreenshotMode;
        private AppSettings _settings;
        private FontAuditReport _currentReport;
        private List<IllustratorPrefsStatus> _currentPrefs = new List<IllustratorPrefsStatus>();
        private DateTime _lastKnownRegWriteUtc = DateTime.MinValue;
        private bool _isBusy;
        private bool _allowRealExit;
        private bool _suppressSettingEvents;
        private bool _lastLeakState;

        private Forms.ToolStripMenuItem _trayMnuOpen;
        private Forms.ToolStripMenuItem _trayMnuQuickFix;
        private Forms.ToolStripMenuItem _trayMnuBackups;
        private Forms.ToolStripMenuItem _trayMnuLang;
        private Forms.ToolStripMenuItem _trayMnuQuit;

        public MainWindow(bool startInTray, EventWaitHandle showWindowEvent, bool isScreenshotMode)
        {
            InitializeComponent();
            _showWindowEvent = showWindowEvent;
            _isScreenshotMode = isScreenshotMode;
            _settings = AppSettings.Load();

            if (!isScreenshotMode)
            {
                I18n.CurrentLanguage = _settings.Language;
            }

            _suppressSettingEvents = true;
            ChkAutoHeal.IsChecked = _settings.AutoHealNewFonts;
            ChkStartup.IsChecked = _settings.StartWithWindows;
            _suppressSettingEvents = false;

            string selfExe = Assembly.GetExecutingAssembly().Location;

            _trayIcon = new Forms.NotifyIcon
            {
                Text = "Oloka AI Font & Registry Guard v1.1.0",
                Visible = !isScreenshotMode
            };
            try
            {
                Icon assoc = !string.IsNullOrEmpty(selfExe) && File.Exists(selfExe)
                    ? System.Drawing.Icon.ExtractAssociatedIcon(selfExe)
                    : null;
                _trayIcon.Icon = assoc ?? SystemIcons.Shield;
            }
            catch
            {
                _trayIcon.Icon = SystemIcons.Shield;
            }

            var menu = new Forms.ContextMenuStrip();
            _trayMnuOpen = new Forms.ToolStripMenuItem("", null, (s, ev) => Dispatcher.Invoke((Action)BringToFront));
            _trayMnuQuickFix = new Forms.ToolStripMenuItem("", null, (s, ev) => Dispatcher.BeginInvoke((Action)(async () => await RunQuickAutoHealAsync(true))));
            _trayMnuBackups = new Forms.ToolStripMenuItem("", null, (s, ev) => Dispatcher.Invoke((Action)(() => BtnOpenBackupDir_Click(this, new RoutedEventArgs()))));
            _trayMnuLang = new Forms.ToolStripMenuItem("", null, (s, ev) => Dispatcher.Invoke((Action)ToggleLanguage));
            _trayMnuQuit = new Forms.ToolStripMenuItem("", null, (s, ev) => Dispatcher.Invoke((Action)ExitApplication));

            menu.Items.Add(_trayMnuOpen);
            menu.Items.Add(_trayMnuQuickFix);
            menu.Items.Add(_trayMnuBackups);
            menu.Items.Add(_trayMnuLang);
            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add(_trayMnuQuit);
            _trayIcon.ContextMenuStrip = menu;
            _trayIcon.DoubleClick += (s, ev) => Dispatcher.Invoke((Action)BringToFront);

            ApplyLocalizedLabels();

            if (!isScreenshotMode && _showWindowEvent != null)
            {
                Task.Run(() =>
                {
                    while (!_allowRealExit)
                    {
                        if (_showWindowEvent.WaitOne(1000))
                        {
                            Dispatcher.BeginInvoke((Action)BringToFront);
                        }
                    }
                });

                _liveTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                _liveTimer.Tick += LiveTimer_Tick;
                _liveTimer.Start();

                Loaded += async (s, ev) =>
                {
                    await RefreshFullAuditAsync();
                    UpdateIllustratorTelemetryUI();
                };
            }

            if (startInTray)
            {
                WindowState = WindowState.Minimized;
                Hide();
            }
        }

        public async void RenderDocumentationScreenshotAsync(string outputPath, string fromBackupJson, bool demoLeak)
        {
            try
            {
                Width = 1200;
                Height = 800;
                Left = -32000;
                Top = -32000;
                ApplyLocalizedLabels();

                FontAuditReport report;
                if (!string.IsNullOrEmpty(fromBackupJson) && File.Exists(fromBackupJson))
                {
                    var cur = await Task.Run((Func<FontAuditReport>)FontRegistryEngine.AuditHkcuFonts);
                    report = await Task.Run(() => FontRegistryEngine.LoadAuditFromBackupFile(fromBackupJson, cur.TotalHklmEntries));
                }
                else
                {
                    report = await Task.Run((Func<FontAuditReport>)FontRegistryEngine.AuditHkcuFonts);
                }

                _currentPrefs = await Task.Run((Func<List<IllustratorPrefsStatus>>)IllustratorHealthMonitor.InspectIllustratorSettings);
                var backups = await Task.Run((Func<List<BackupMetadata>>)FontRegistryEngine.ListBackups);
                _currentReport = report;

                if (string.IsNullOrEmpty(fromBackupJson))
                {
                    // Ensure clean 100% post-fix state for documentation when capturing healthy screenshot
                    foreach (var it in report.Items.Where(x => x.Status == FontEntryStatus.Mismatched).ToList())
                    {
                        it.CurrentRegName = it.TargetRegName;
                        it.Status = FontEntryStatus.Valid;
                        report.MismatchedCount--;
                        report.ValidCount++;
                    }
                }

                BindReportToUI(report, _currentPrefs, backups);

                if (demoLeak)
                {
                    BadgeAiHealth.Background = new SolidColorBrush(MediaColor.FromRgb(68, 24, 28));
                    TxtAiHealthBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(248, 113, 113));
                    TxtAiHealthBadge.Text = string.Format(I18n.T("Card2LeakingBadgeFmt"), 22.4);
                    TxtAiMainStat.Foreground = new SolidColorBrush(MediaColor.FromRgb(252, 165, 165));
                    TxtAiMainStat.Text = string.Format(I18n.T("Card2OpenMainFmt"), 46336, 99);
                    TxtAiSubStat.Text = string.Format(I18n.T("Card2ProcItemFmt"), "Illustrator (Beta)", 38312, 49475, 2055, I18n.T("RespondingHung"));
                    DrawSparkline(new[] { 4200, 7800, 12400, 16900, 21500, 26800, 31900, 37400, 41800, 46336 }, true);
                }
                else
                {
                    BadgeAiHealth.Background = new SolidColorBrush(MediaColor.FromRgb(20, 52, 41));
                    TxtAiHealthBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(52, 211, 153));
                    TxtAiHealthBadge.Text = I18n.T("Card2HealthyBadge");
                    TxtAiMainStat.Foreground = new SolidColorBrush(MediaColor.FromRgb(244, 247, 252));
                    TxtAiMainStat.Text = string.Format(I18n.T("Card2OpenMainFmt"), 36, 1);
                    TxtAiSubStat.Text = string.Format(I18n.T("Card2ProcItemFmt"), "Illustrator (Beta)", 38312, 3640, 1980, I18n.T("RespondingOk"));
                    DrawSparkline(new[] { 36, 36, 36, 36, 36, 36, 36, 36, 36, 36 }, false);
                }

                // Force full layout + DataGrid row realization
                RootGrid.Measure(new System.Windows.Size(1156, 768));
                RootGrid.Arrange(new Rect(0, 0, 1156, 768));
                UpdateLayout();
                await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                await Task.Delay(250);
                UpdateLayout();
                if (demoLeak)
                    DrawSparkline(new[] { 4200, 7800, 12400, 16900, 21500, 26800, 31900, 37400, 41800, 46336 }, true);
                else
                    DrawSparkline(new[] { 36, 36, 37, 36, 36, 36, 35, 36, 36, 36 }, false);
                UpdateLayout();

                // Render crisp 2x HiDPI (192 DPI) bitmap of RootGrid with dark background
                var target = new Border
                {
                    Background = new SolidColorBrush(MediaColor.FromRgb(13, 16, 23)),
                    Width = ActualWidth > 0 ? ActualWidth : 1200,
                    Height = ActualHeight > 0 ? ActualHeight : 800
                };
                int pxW = (int)Math.Round(RootGrid.ActualWidth * 2.0) + 88;
                int pxH = (int)Math.Round(RootGrid.ActualHeight * 2.0) + 64;

                var rtb = new RenderTargetBitmap(pxW, pxH, 192, 192, PixelFormats.Pbgra32);
                var dv = new DrawingVisual();
                using (var dc = dv.RenderOpen())
                {
                    dc.DrawRectangle(new SolidColorBrush(MediaColor.FromRgb(13, 16, 23)), null, new Rect(0, 0, pxW / 2.0, pxH / 2.0));
                    var vb = new VisualBrush(RootGrid) { Stretch = Stretch.None };
                    dc.DrawRectangle(vb, null, new Rect(22, 16, RootGrid.ActualWidth, RootGrid.ActualHeight));
                }
                rtb.Render(dv);

                string dir = Path.GetDirectoryName(outputPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
                {
                    var enc = new PngBitmapEncoder();
                    enc.Frames.Add(BitmapFrame.Create(rtb));
                    enc.Save(fs);
                }
            }
            finally
            {
                _allowRealExit = true;
                System.Windows.Application.Current.Shutdown(0);
            }
        }

        private void ApplyLocalizedLabels()
        {
            bool isVi = I18n.IsVi;
            Title = I18n.T("WindowTitle");
            TxtSubtitle.Text = I18n.T("Subtitle");
            ChkAutoHeal.Content = I18n.T("ChkAutoHeal");
            ChkStartup.Content = I18n.T("ChkStartup");

            BtnLangEn.Background = !isVi ? new SolidColorBrush(MediaColor.FromRgb(255, 154, 0)) : System.Windows.Media.Brushes.Transparent;
            BtnLangEn.Foreground = !isVi ? new SolidColorBrush(MediaColor.FromRgb(20, 14, 4)) : new SolidColorBrush(MediaColor.FromRgb(150, 163, 184));
            BtnLangVi.Background = isVi ? new SolidColorBrush(MediaColor.FromRgb(255, 154, 0)) : System.Windows.Media.Brushes.Transparent;
            BtnLangVi.Foreground = isVi ? new SolidColorBrush(MediaColor.FromRgb(20, 14, 4)) : new SolidColorBrush(MediaColor.FromRgb(150, 163, 184));

            BtnInspectAi.Content = I18n.T("BtnInspectAi");
            BtnExportCsv.Content = I18n.T("BtnExportCsv");
            BtnHowItWorks.Content = I18n.T("BtnHowItWorks");
            BtnRescan.Content = I18n.T("BtnRescan");
            BtnOpenBackupDir.Content = I18n.T("BtnBackups");

            LblCard1Title.Text = I18n.T("Card1Title");
            LblCard1Unit.Text = I18n.T("Card1Unit");
            LblCard2Title.Text = I18n.T("Card2Title");
            LblCard3Title.Text = I18n.T("Card3Title");
            LblInterval.Text = I18n.T("Card3IntervalLabel");
            BtnApplyInterval.Content = I18n.T("BtnApplyInterval");
            BtnCleanAiCache.Content = I18n.T("BtnCleanCache");

            int[] secs = { 0, 1, 2, 3, 4 };
            for (int i = 0; i < CmbInterval.Items.Count && i < secs.Length; i++)
            {
                var cbi = CmbInterval.Items[i] as ComboBoxItem;
                if (cbi != null) cbi.Content = IllustratorPrefsStatus.FormatInterval(secs[i]);
            }

            BtnFixAll.Content = I18n.T("BtnFixAll");
            BtnRestoreBackup.Content = I18n.T("BtnRestore");
            TxtSearchPlaceholder.Text = I18n.T("SearchPlaceholder");
            RbFilterMismatch.Content = I18n.T("FilterMismatch");
            RbFilterAll.Content = I18n.T("FilterAll");
            RbFilterValid.Content = I18n.T("FilterValid");
            RbFilterDup.Content = I18n.T("FilterDup");

            ColStatus.Header = I18n.T("ColStatus");
            ColCurrent.Header = I18n.T("ColCurrent");
            ColTarget.Header = I18n.T("ColTarget");
            ColFile.Header = I18n.T("ColFile");

            MnuOpenExplorer.Header = I18n.T("CtxOpenExplorer");
            MnuCopyCurrent.Header = I18n.T("CtxCopyCurrent");
            MnuCopyTarget.Header = I18n.T("CtxCopyTarget");
            MnuCopyPath.Header = I18n.T("CtxCopyPath");

            TxtFooterHint.Text = I18n.T("FooterHint");
            BtnExitApp.Content = I18n.T("BtnExit");

            _trayMnuOpen.Text = I18n.T("TrayOpen");
            _trayMnuQuickFix.Text = I18n.T("TrayQuickFix");
            _trayMnuBackups.Text = I18n.T("TrayBackups");
            _trayMnuLang.Text = I18n.T("TraySwitchLang");
            _trayMnuQuit.Text = I18n.T("TrayQuit");

            if (_currentReport != null)
            {
                BindReportToUI(_currentReport, _currentPrefs, CmbBackups.ItemsSource as List<BackupMetadata> ?? new List<BackupMetadata>());
                GridFonts.Items.Refresh();
            }
            if (!_isScreenshotMode)
            {
                UpdateIllustratorTelemetryUI();
            }
        }

        private void SetLanguage(string lang)
        {
            I18n.CurrentLanguage = lang;
            _settings.Language = I18n.CurrentLanguage;
            _settings.Save();
            ApplyLocalizedLabels();
        }

        private void ToggleLanguage()
        {
            SetLanguage(I18n.IsVi ? "en" : "vi");
        }

        private void BtnLangEn_Click(object sender, RoutedEventArgs e) { SetLanguage("en"); }
        private void BtnLangVi_Click(object sender, RoutedEventArgs e) { SetLanguage("vi"); }

        private void BringToFront()
        {
            Show();
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (!_allowRealExit && !_isScreenshotMode && _settings.MinimizeToTrayOnClose)
            {
                e.Cancel = true;
                Hide();
                _trayIcon.ShowBalloonTip(2000, I18n.T("TrayBalloonTitle"), I18n.T("TrayBalloonBody"), Forms.ToolTipIcon.Info);
                return;
            }
            if (_liveTimer != null) _liveTimer.Stop();
            _trayIcon.Visible = false;
            _trayIcon.Dispose();
            base.OnClosing(e);
        }

        private void ExitApplication()
        {
            _allowRealExit = true;
            Close();
            System.Windows.Application.Current.Shutdown();
        }

        private async void LiveTimer_Tick(object sender, EventArgs e)
        {
            if (_isBusy) return;

            UpdateIllustratorTelemetryUI();

            DateTime curWrite = FontRegistryEngine.GetHkcuFontsLastWriteTimeUtc();
            if (_lastKnownRegWriteUtc != DateTime.MinValue && curWrite > _lastKnownRegWriteUtc)
            {
                _lastKnownRegWriteUtc = curWrite;
                await RefreshFullAuditAsync();
                if (_settings.AutoHealNewFonts && _currentReport != null && _currentReport.MismatchedCount > 0)
                {
                    await RunQuickAutoHealAsync(false);
                }
            }
        }

        private void UpdateIllustratorTelemetryUI()
        {
            var snaps = _aiMonitor.SampleRunningProcesses();
            if (snaps.Count == 0)
            {
                BadgeAiHealth.Background = new SolidColorBrush(MediaColor.FromRgb(36, 45, 62));
                TxtAiHealthBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(165, 180, 204));
                TxtAiHealthBadge.Text = I18n.T("Card2IdleBadge");
                TxtAiMainStat.Foreground = new SolidColorBrush(MediaColor.FromRgb(244, 247, 252));
                TxtAiMainStat.Text = I18n.T("Card2ClosedMain");
                TxtAiSubStat.Text = I18n.T("Card2ClosedSub");
                SparkCanvas.Children.Clear();
                return;
            }

            var primary = snaps.FirstOrDefault(x => x.IsBeta) ?? snaps[0];
            bool anyLeak = snaps.Any(x => x.IsLeaking);
            _lastLeakState = anyLeak;

            if (anyLeak)
            {
                BadgeAiHealth.Background = new SolidColorBrush(MediaColor.FromRgb(68, 24, 28));
                TxtAiHealthBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(248, 113, 113));
                TxtAiHealthBadge.Text = string.Format(I18n.T("Card2LeakingBadgeFmt"), primary.LeakRatePerSec);
                TxtAiMainStat.Foreground = new SolidColorBrush(MediaColor.FromRgb(252, 165, 165));
            }
            else
            {
                BadgeAiHealth.Background = new SolidColorBrush(MediaColor.FromRgb(20, 52, 41));
                TxtAiHealthBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(52, 211, 153));
                TxtAiHealthBadge.Text = I18n.T("Card2HealthyBadge");
                TxtAiMainStat.Foreground = new SolidColorBrush(MediaColor.FromRgb(244, 247, 252));
            }

            TxtAiMainStat.Text = string.Format(I18n.T("Card2OpenMainFmt"), primary.HkcuFontHandles, primary.MainThreadCpuPercent);

            var lines = snaps.Select(s => string.Format(
                I18n.T("Card2ProcItemFmt"),
                s.ChannelLabel,
                s.Pid,
                s.TotalHandles,
                s.WorkingSetMb,
                s.Responding ? I18n.T("RespondingOk") : I18n.T("RespondingHung")));
            TxtAiSubStat.Text = string.Join("   •   ", lines);

            DrawSparkline(_aiMonitor.HandleHistory, anyLeak);
        }

        private void SparkCanvas_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (!_isScreenshotMode && _aiMonitor.HandleHistory.Count > 0)
                DrawSparkline(_aiMonitor.HandleHistory, _lastLeakState);
        }

        private void DrawSparkline(IReadOnlyList<int> values, bool isLeaking)
        {
            SparkCanvas.Children.Clear();
            double w = SparkCanvas.ActualWidth > 20 ? SparkCanvas.ActualWidth : 360;
            double h = SparkCanvas.ActualHeight > 10 ? SparkCanvas.ActualHeight : 24;
            if (values == null || values.Count == 0) return;

            int minV = values.Min();
            int maxV = values.Max();
            double span = Math.Max(20.0, maxV - minV);

            var pts = new PointCollection();
            int count = values.Count;
            for (int i = 0; i < count; i++)
            {
                double x = count == 1 ? w : (i * w / (count - 1.0));
                double norm = (values[i] - minV) / span;
                if (maxV <= 150) norm = 0.25; // Flat healthy baseline
                double y = h - 3 - norm * (h - 7);
                pts.Add(new System.Windows.Point(x, y));
            }
            if (count == 1) pts.Add(new System.Windows.Point(w, pts[0].Y));

            var strokeColor = isLeaking ? MediaColor.FromRgb(248, 113, 113) : MediaColor.FromRgb(16, 185, 129);
            var fillColor = isLeaking ? MediaColor.FromArgb(48, 248, 113, 113) : MediaColor.FromArgb(42, 16, 185, 129);

            var polyFill = new Polygon { Fill = new SolidColorBrush(fillColor) };
            var fillPts = new PointCollection(pts);
            fillPts.Add(new System.Windows.Point(w, h));
            fillPts.Add(new System.Windows.Point(0, h));
            polyFill.Points = fillPts;
            SparkCanvas.Children.Add(polyFill);

            var line = new Polyline
            {
                Points = pts,
                Stroke = new SolidColorBrush(strokeColor),
                StrokeThickness = 1.8
            };
            SparkCanvas.Children.Add(line);
        }

        private async Task RefreshFullAuditAsync()
        {
            if (_isBusy) return;
            _isBusy = true;
            BtnRescan.IsEnabled = false;
            BtnFixAll.IsEnabled = false;
            TxtActionStatus.Text = I18n.T("Card1SubScanning");

            try
            {
                var report = await Task.Run((Func<FontAuditReport>)FontRegistryEngine.AuditHkcuFonts);
                var prefs = await Task.Run((Func<List<IllustratorPrefsStatus>>)IllustratorHealthMonitor.InspectIllustratorSettings);
                var backups = await Task.Run((Func<List<BackupMetadata>>)FontRegistryEngine.ListBackups);

                _currentReport = report;
                _currentPrefs = prefs;
                _lastKnownRegWriteUtc = FontRegistryEngine.GetHkcuFontsLastWriteTimeUtc();

                BindReportToUI(report, prefs, backups);
            }
            catch (Exception ex)
            {
                TxtActionStatus.Text = "Error: " + ex.Message;
            }
            finally
            {
                _isBusy = false;
                BtnRescan.IsEnabled = true;
                BtnFixAll.IsEnabled = _currentReport != null;
            }
        }

        private void BindReportToUI(FontAuditReport report, List<IllustratorPrefsStatus> prefs, List<BackupMetadata> backups)
        {
            TxtTotalFonts.Text = report.TotalHkcuEntries.ToString("N0");
            TxtAuditBreakdown.Text = string.Format(
                I18n.T("Card1BreakdownFmt"),
                report.ValidCount, report.MismatchedCount, report.DuplicateKeptCount, report.TotalHklmEntries);

            int healthyTotal = Math.Max(1, report.TotalHkcuEntries - report.MismatchedCount);
            BarValidCol.Width = new GridLength(healthyTotal, GridUnitType.Star);
            BarMismatchCol.Width = new GridLength(report.MismatchedCount, GridUnitType.Star);

            if (report.MismatchedCount == 0)
            {
                BadgeRegistryState.Background = new SolidColorBrush(MediaColor.FromRgb(20, 52, 41));
                TxtRegistryBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(52, 211, 153));
                TxtRegistryBadge.Text = I18n.T("Card1HealthyBadge");
                TxtActionStatus.Text = string.Format(I18n.T("StatusReadyHealthyFmt"), report.TotalHkcuEntries);
                if (RbFilterMismatch.IsChecked == true)
                    RbFilterAll.IsChecked = true;
            }
            else
            {
                BadgeRegistryState.Background = new SolidColorBrush(MediaColor.FromRgb(64, 38, 16));
                TxtRegistryBadge.Foreground = new SolidColorBrush(MediaColor.FromRgb(255, 176, 56));
                TxtRegistryBadge.Text = string.Format(I18n.T("Card1MismatchBadgeFmt"), report.MismatchedCount);
                TxtActionStatus.Text = string.Format(I18n.T("StatusReadyMismatchFmt"), report.MismatchedCount, report.TotalHkcuEntries);
            }

            if (prefs != null && prefs.Count > 0)
            {
                var p0 = prefs[0];
                bool allAutoOn = prefs.All(p => p.AutoRecoveryEnabled);
                TxtRecoveryBadge.Text = allAutoOn ? I18n.T("Card3AutoOn") : I18n.T("Card3AutoCustom");
                int totalCaches = prefs.Sum(p => p.FontCacheFileCount);
                double cacheMb = prefs.Sum(p => p.FontCacheTotalBytes) / (1024.0 * 1024.0);
                TxtPrefsSummary.Text = string.Format(I18n.T("Card3SummaryFmt"), p0.Label, totalCaches, cacheMb);
                if (p0.IntervalIndex >= 0 && p0.IntervalIndex < CmbInterval.Items.Count)
                    CmbInterval.SelectedIndex = p0.IntervalIndex;
                else
                    CmbInterval.SelectedIndex = 2;
            }
            else
            {
                TxtPrefsSummary.Text = I18n.T("Card3NoSettings");
                CmbInterval.SelectedIndex = 2;
            }

            CmbBackups.ItemsSource = backups;
            if (backups != null && backups.Count > 0) CmbBackups.SelectedIndex = 0;
            BtnRestoreBackup.IsEnabled = backups != null && backups.Count > 0;

            ApplyGridFilter();
        }

        private void ApplyGridFilter()
        {
            if (TxtSearchPlaceholder != null && TxtSearch != null)
            {
                TxtSearchPlaceholder.Visibility = string.IsNullOrEmpty(TxtSearch.Text) ? Visibility.Visible : Visibility.Collapsed;
            }
            if (_currentReport == null || GridFonts == null) return;

            string q = (TxtSearch.Text ?? "").Trim();
            IEnumerable<FontAuditItem> seq = _currentReport.Items;

            if (RbFilterMismatch.IsChecked == true)
                seq = seq.Where(x => x.Status == FontEntryStatus.Mismatched);
            else if (RbFilterValid.IsChecked == true)
                seq = seq.Where(x => x.Status == FontEntryStatus.Valid);
            else if (RbFilterDup.IsChecked == true)
                seq = seq.Where(x => x.Status == FontEntryStatus.DuplicateKept);

            if (!string.IsNullOrEmpty(q))
            {
                seq = seq.Where(x =>
                    x.CurrentRegName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    x.TargetRegName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    x.FileName.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0);
            }

            var list = seq.ToList();
            GridFonts.ItemsSource = list;
            TxtFilterCount.Text = string.Format(I18n.T("FilterCountFmt"), list.Count, _currentReport.TotalHkcuEntries);
        }

        private void OnFilterChanged(object sender, RoutedEventArgs e)
        {
            ApplyGridFilter();
        }

        private void OnSettingToggleChanged(object sender, RoutedEventArgs e)
        {
            if (_suppressSettingEvents) return;
            _settings.AutoHealNewFonts = ChkAutoHeal.IsChecked == true;
            bool wantStartup = ChkStartup.IsChecked == true;
            if (wantStartup != _settings.StartWithWindows)
            {
                string exe = Assembly.GetExecutingAssembly().Location;
                AppSettings.SetStartWithWindows(wantStartup, exe);
                _settings.StartWithWindows = wantStartup;
            }
            _settings.Save();
        }

        private async void BtnRescan_Click(object sender, RoutedEventArgs e)
        {
            await RefreshFullAuditAsync();
        }

        private void BtnOpenBackupDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = FontRegistryEngine.BackupDir,
                    UseShellExecute = true
                });
            }
            catch { }
        }

        private void BtnExportCsv_Click(object sender, RoutedEventArgs e)
        {
            if (_currentReport == null) return;
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV Report (*.csv)|*.csv",
                FileName = string.Format("Oloka_Font_Registry_Audit_{0:yyyyMMdd_HHmm}.csv", DateTime.Now)
            };
            if (dlg.ShowDialog(this) == true)
            {
                FontRegistryEngine.ExportCsv(_currentReport, dlg.FileName);
                System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi ? ("Đã xuất báo cáo CSV tại:\n" + dlg.FileName) : ("Exported CSV report to:\n" + dlg.FileName),
                    "CSV Export",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
        }

        private async void BtnInspectAi_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "Adobe Illustrator / PDF (*.ai;*.pdf)|*.ai;*.pdf|All Files (*.*)|*.*",
                Title = I18n.IsVi ? "Chọn file .ai hoặc .pdf để kiểm tra Font" : "Select an .ai or .pdf document to inspect fonts"
            };
            if (dlg.ShowDialog(this) != true) return;

            string file = dlg.FileName;
            var items = await Task.Run(() => FontRegistryEngine.InspectDocumentFonts(file));

            var win = new Window
            {
                Title = (I18n.IsVi ? "Kiểm tra Font trong tài liệu: " : "Document Font Audit: ") + Path.GetFileName(file),
                Width = 740,
                Height = 460,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Owner = this,
                Background = new SolidColorBrush(MediaColor.FromRgb(15, 18, 24)),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(244, 247, 252))
            };

            var root = new Grid { Margin = new Thickness(18) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            var header = new TextBlock
            {
                Text = items.Count == 0
                    ? (I18n.IsVi ? "Không tìm thấy thẻ metadata font XMP/PDF (có thể chữ đã Create Outlines)." : "No XMP/PDF font tags found in this file (text may already be outlined).")
                    : (I18n.IsVi
                        ? string.Format("Tìm thấy {0} font trong '{1}':", items.Count, Path.GetFileName(file))
                        : string.Format("Detected {0} font(s) referenced in '{1}':", items.Count, Path.GetFileName(file))),
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(0, 0, 0, 12)
            };
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var dg = new DataGrid
            {
                AutoGenerateColumns = false,
                IsReadOnly = true,
                ItemsSource = items,
                Background = new SolidColorBrush(MediaColor.FromRgb(20, 25, 35)),
                RowBackground = new SolidColorBrush(MediaColor.FromRgb(22, 28, 39)),
                AlternatingRowBackground = new SolidColorBrush(MediaColor.FromRgb(26, 33, 46)),
                Foreground = new SolidColorBrush(MediaColor.FromRgb(236, 242, 250)),
                BorderBrush = new SolidColorBrush(MediaColor.FromRgb(42, 52, 72)),
                RowHeight = 31,
                HeadersVisibility = DataGridHeadersVisibility.Column
            };
            dg.Columns.Add(new DataGridTextColumn { Header = I18n.IsVi ? "Tên Font trong File" : "Document Font Name", Binding = new System.Windows.Data.Binding("FontIdentifier"), Width = new DataGridLength(1.2, DataGridLengthUnitType.Star) });
            dg.Columns.Add(new DataGridTextColumn { Header = I18n.IsVi ? "Trạng thái trên Máy" : "System Registry Status", Binding = new System.Windows.Data.Binding("Status"), Width = new DataGridLength(1.1, DataGridLengthUnitType.Star) });
            dg.Columns.Add(new DataGridTextColumn { Header = I18n.IsVi ? "File Khớp" : "Matched Font File", Binding = new System.Windows.Data.Binding("MatchedFile"), Width = new DataGridLength(1.0, DataGridLengthUnitType.Star) });
            Grid.SetRow(dg, 1);
            root.Children.Add(dg);

            win.Content = root;
            win.ShowDialog();
        }

        private void BtnHowItWorks_Click(object sender, RoutedEventArgs e)
        {
            string body = I18n.IsVi
                ? "NGUYÊN NHÂN GỐC RỄ (Bắt từ mã máy CoolType.dll 11.0.7.1):\n\n" +
                  "1. Khi Adobe Illustrator (30.8 → 31.0 / 2027 / 31.1 Beta) chạy lưu ngầm Auto-Recovery (WriteChangeListIncrementally), CoolType.dll dò tìm đường dẫn file font trong Registry theo tên định danh chuẩn Windows (gdi32!GetFontResourceInfoW / GFRI_DESCRIPTION).\n\n" +
                  "2. Nếu bạn từng cài hàng nghìn font bằng script hoặc trình quản lý font bên thứ 3 ghi 'tên file' (ví dụ: 'Montserrat-BoldItalic (TrueType)') thay vì 'tên chuẩn Windows' ('Montserrat Bold Italic (TrueType)') vào HKCU\\...\\Fonts:\n" +
                  "   • CoolType.dll dò trượt qua hàng nghìn dòng Registry tốn 20+ ms ở Kernel Mode.\n" +
                  "   • Dính lỗi off-by-one tại CoolType.dll+0x3b667 mở lại HKCU\\Fonts lần 2 mà quên gọi RegCloseKey → rò rỉ 20–25 handle/giây và khóa cứng Main UI Thread!\n\n" +
                  "3. GIẢI PHÁP CỦA OLOKA AI FONT GUARD:\n" +
                  "   • Tự động sao lưu kép (.reg + .json).\n" +
                  "   • Chuẩn hóa toàn bộ tên khóa HKCU\\Fonts về đúng GFRI_DESCRIPTION chuẩn Windows.\n" +
                  "   • Giữ nguyên 100% kho font & giữ nguyên 100% Auto-Recovery — CoolType.dll khớp ngay lần đầu, đóng handle sạch (0 leak) và cache luôn đường dẫn file!"
                : "ROOT CAUSE ANALYSIS (Reverse-engineered from Adobe CoolType.dll 11.0.7.1):\n\n" +
                  "1. Whenever Adobe Illustrator (v30.8 → v31.0 / 2027 / v31.1 Beta) runs background Auto-Recovery (WriteChangeListIncrementally), CoolType.dll resolves font file paths in the Windows Registry using canonical Windows GDI font descriptions (gdi32!GetFontResourceInfoW / GFRI_DESCRIPTION).\n\n" +
                  "2. When bulk font installers or font scripts register per-user fonts in HKCU\\Software\\Microsoft\\Windows NT\\CurrentVersion\\Fonts using their filename stem (e.g., 'Montserrat-BoldItalic (TrueType)') instead of their canonical description ('Montserrat Bold Italic (TrueType)'):\n" +
                  "   • CoolType.dll fails _wcsicmp across thousands of entries (~20 ms kernel spin per lookup).\n" +
                  "   • Hits an off-by-one bug at CoolType.dll+0x3b667 that re-opens HKCU\\Fonts a second time and returns without calling RegCloseKey — leaking 20–25 Registry handles/sec and freezing the Main UI Thread!\n\n" +
                  "3. HOW OLOKA AI FONT GUARD SOLVES IT PERMANENTLY:\n" +
                  "   • Creates automatic dual backups (.reg + .json) before touching anything.\n" +
                  "   • Normalizes every HKCU\\Fonts value name to its exact Windows GFRI_DESCRIPTION.\n" +
                  "   • Keeps 100% of your installed fonts AND keeps Auto-Recovery 100% ON — CoolType.dll matches on the first pass, calls RegCloseKey cleanly (0 handle leaks), and caches the font path!";

            System.Windows.MessageBox.Show(
                this,
                body,
                I18n.IsVi ? "Cơ chế hoạt động — Oloka AI Font Guard" : "How It Works — Oloka AI Font & Registry Guard",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }

        private async void BtnApplyInterval_Click(object sender, RoutedEventArgs e)
        {
            int idx = CmbInterval.SelectedIndex;
            if (idx < 0) return;
            try
            {
                int n = await Task.Run(() => IllustratorHealthMonitor.UpdateAutoRecoveryInterval(idx));
                await RefreshFullAuditAsync();
                System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi
                        ? string.Format("Đã cập nhật chu kỳ lưu Auto-Recovery ({0}) cho {1} cấu hình Illustrator (vẫn giữ Auto-Recovery BẬT 100%).", IllustratorPrefsStatus.FormatInterval(idx), n)
                        : string.Format("Updated Auto-Recovery save interval ({0}) across {1} Illustrator profile(s) while keeping Auto-Recovery ON.", IllustratorPrefsStatus.FormatInterval(idx), n),
                    "Auto-Recovery",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, ex.Message, "Auto-Recovery", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private async void BtnFixAll_Click(object sender, RoutedEventArgs e)
        {
            if (_isBusy || _currentReport == null) return;

            bool aiRunning = Process.GetProcessesByName("Illustrator").Length > 0;
            if (_currentReport.MismatchedCount == 0 && !aiRunning)
            {
                var rClean = System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi
                        ? "Toàn bộ 100% tên khóa Registry đã đạt chuẩn Windows!\nBạn có muốn tạo thêm 1 bản Backup mới và làm sạch lại cache font Illustrator không?"
                        : "100% of your HKCU Font Registry keys already match canonical Windows names!\nWould you like to create a fresh backup snapshot and clean Illustrator's font caches anyway?",
                    "100% Healthy",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Information);
                if (rClean != MessageBoxResult.Yes) return;
            }

            if (aiRunning)
            {
                var ans = System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi
                        ? "Adobe Illustrator hiện đang mở.\n\n• Bấm [Yes] để chuẩn hóa ngay khóa Registry (có tạo Backup 100%), sau đó bạn chỉ cần lưu bài (Ctrl+S) rồi khởi động lại Illustrator.\n• Hoặc bấm [No], đóng Illustrator trước để app tự động dọn luôn cả file cache font (AdobeFnt*.lst).\n\nChuẩn hóa ngay bây giờ?"
                        : "Adobe Illustrator is currently open.\n\n• Click [Yes] to normalize Registry keys right now (with automatic 100% .reg/.json backup), then save your work (Ctrl+S) and restart Illustrator.\n• Or click [No], close Illustrator first, and let the app also clean stale AdobeFnt*.lst caches automatically.\n\nNormalize Registry keys now?",
                    I18n.IsVi ? "Adobe Illustrator đang mở" : "Adobe Illustrator is Running",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (ans != MessageBoxResult.Yes) return;
            }

            await ExecuteNormalizationAsync(true);
        }

        private async Task RunQuickAutoHealAsync(bool manualTrigger)
        {
            if (_isBusy) return;
            await RefreshFullAuditAsync();
            if (_currentReport == null || _currentReport.MismatchedCount == 0)
            {
                if (manualTrigger)
                {
                    _trayIcon.ShowBalloonTip(
                        2000,
                        "Oloka AI Font Guard",
                        I18n.IsVi ? "100% khóa Registry Font đều đã đạt chuẩn Windows!" : "100% of HKCU Font Registry keys are healthy!",
                        Forms.ToolTipIcon.Info);
                }
                return;
            }
            await ExecuteNormalizationAsync(manualTrigger);
        }

        private async Task ExecuteNormalizationAsync(bool showCompletionPopup)
        {
            if (_currentReport == null) return;
            _isBusy = true;
            BtnFixAll.IsEnabled = false;
            BtnRescan.IsEnabled = false;
            BtnRestoreBackup.IsEnabled = false;
            ProgBar.Visibility = Visibility.Visible;
            ProgBar.Value = 0;

            try
            {
                var reportSnapshot = _currentReport;
                var progress = new Progress<ProgressStep>(p =>
                {
                    ProgBar.Maximum = Math.Max(1, p.Total);
                    ProgBar.Value = p.Current;
                    TxtActionStatus.Text = p.Message;
                });

                var norm = await Task.Run(() => FontRegistryEngine.ApplyNormalization(reportSnapshot, progress));
                _lastKnownRegWriteUtc = FontRegistryEngine.GetHkcuFontsLastWriteTimeUtc();

                int cachesCleared = 0;
                bool aiRunning = Process.GetProcessesByName("Illustrator").Length > 0;
                if (!aiRunning)
                {
                    var c = await Task.Run((Func<CacheCleanResult>)IllustratorHealthMonitor.CleanIllustratorFontCachesAndResetFlag);
                    cachesCleared = c.FilesCleared;
                }

                _isBusy = false;
                ProgBar.Visibility = Visibility.Collapsed;
                await RefreshFullAuditAsync();

                string msg = I18n.IsVi
                    ? string.Format(
                        "Đã chuẩn hóa thành công {0:N0} tên khóa Registry!\n\n" +
                        "• Tổng số font trước & sau: {1:N0} font (giữ nguyên 100%).\n" +
                        "• Auto-Recovery: Giữ nguyên BẬT 100%.\n" +
                        "• File Backup: {2}\n{3}",
                        norm.RenamedCount,
                        norm.TotalAfter,
                        Path.GetFileName(norm.Backup.RegPath),
                        aiRunning
                            ? "\n👉 Bước cuối: Lưu bài (Ctrl+S), đóng và mở lại Illustrator — HKCU\\Fonts Handles sẽ đứng yên (~30–40 handles, 0 rò rỉ)!"
                            : string.Format("• Đã dọn sạch {0} file cache font cũ. Bạn có thể mở Illustrator làm việc ngay!", cachesCleared))
                    : string.Format(
                        "Successfully normalized {0:N0} Font Registry key(s)!\n\n" +
                        "• Total fonts before & after: {1:N0} (100% preserved, 0 removed).\n" +
                        "• Illustrator Auto-Recovery: Kept ON (100%).\n" +
                        "• Automatic Backup: {2}\n{3}",
                        norm.RenamedCount,
                        norm.TotalAfter,
                        Path.GetFileName(norm.Backup.RegPath),
                        aiRunning
                            ? "\n👉 Final step: Save your work (Ctrl+S) and restart Adobe Illustrator — HKCU\\Fonts Handles will remain steady (~30–40 handles, 0 leaks)!"
                            : string.Format("• Cleared {0} stale Illustrator font cache file(s). You can launch Illustrator now!", cachesCleared));

                if (showCompletionPopup && IsVisible)
                {
                    System.Windows.MessageBox.Show(this, msg, "Normalization Complete", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                else
                {
                    _trayIcon.ShowBalloonTip(3500, "Oloka AI Font Guard", string.Format("Normalized {0:N0} font registry key(s).", norm.RenamedCount), Forms.ToolTipIcon.Info);
                }
            }
            catch (Exception ex)
            {
                ProgBar.Visibility = Visibility.Collapsed;
                TxtActionStatus.Text = "Error: " + ex.Message;
                if (showCompletionPopup)
                    System.Windows.MessageBox.Show(this, ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _isBusy = false;
                BtnFixAll.IsEnabled = true;
                BtnRescan.IsEnabled = true;
                BtnRestoreBackup.IsEnabled = CmbBackups.Items.Count > 0;
            }
        }

        private async void BtnCleanAiCache_Click(object sender, RoutedEventArgs e)
        {
            if (Process.GetProcessesByName("Illustrator").Length > 0)
            {
                System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi
                        ? "Vui lòng lưu file (Ctrl+S) và đóng Adobe Illustrator trước khi xóa cache font (AdobeFnt*.lst)."
                        : "Please save your work (Ctrl+S) and close Adobe Illustrator before clearing AdobeFnt*.lst font caches.",
                    "Illustrator is Running",
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            try
            {
                var c = await Task.Run((Func<CacheCleanResult>)IllustratorHealthMonitor.CleanIllustratorFontCachesAndResetFlag);
                await RefreshFullAuditAsync();
                System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi
                        ? string.Format("Đã xóa {0} file cache font cũ và reset {1} cờ /fontProblem!", c.FilesCleared, c.PrefsCleaned)
                        : string.Format("Cleared {0} stale font cache file(s) and reset {1} /fontProblem flag(s)!", c.FilesCleared, c.PrefsCleaned),
                    "Cache Cleaned",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private async void BtnRestoreBackup_Click(object sender, RoutedEventArgs e)
        {
            var meta = CmbBackups.SelectedItem as BackupMetadata;
            if (_isBusy || meta == null) return;

            var ans = System.Windows.MessageBox.Show(
                this,
                I18n.IsVi
                    ? string.Format("Khôi phục khóa HKCU\\...\\Fonts về bản sao lưu lúc {0:yyyy-MM-dd HH:mm:ss} ({1:N0} fonts)?", meta.CreatedAt, meta.EntryCount)
                    : string.Format("Restore HKCU\\...\\Fonts to backup from {0:yyyy-MM-dd HH:mm:ss} ({1:N0} fonts)?", meta.CreatedAt, meta.EntryCount),
                "Confirm Restore",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (ans != MessageBoxResult.Yes) return;

            _isBusy = true;
            BtnRestoreBackup.IsEnabled = false;
            BtnFixAll.IsEnabled = false;
            try
            {
                int restored = await Task.Run(() => FontRegistryEngine.RestoreBackup(meta));
                _lastKnownRegWriteUtc = FontRegistryEngine.GetHkcuFontsLastWriteTimeUtc();
                _isBusy = false;
                await RefreshFullAuditAsync();
                System.Windows.MessageBox.Show(
                    this,
                    I18n.IsVi
                        ? string.Format("Đã khôi phục nguyên trạng {0:N0} khóa font!", restored)
                        : string.Format("Successfully restored all {0:N0} font registry entries!", restored),
                    "Restore Complete",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            catch (Exception ex)
            {
                System.Windows.MessageBox.Show(this, ex.Message, "Error", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _isBusy = false;
                BtnFixAll.IsEnabled = true;
                BtnRestoreBackup.IsEnabled = CmbBackups.Items.Count > 0;
            }
        }

        private FontAuditItem SelectedFontItem
        {
            get { return GridFonts.SelectedItem as FontAuditItem; }
        }

        private void MnuOpenExplorer_Click(object sender, RoutedEventArgs e)
        {
            var it = SelectedFontItem;
            if (it == null || string.IsNullOrEmpty(it.ResolvedFilePath)) return;
            try
            {
                Process.Start("explorer.exe", "/select,\"" + it.ResolvedFilePath + "\"");
            }
            catch { }
        }

        private void MnuCopyCurrent_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedFontItem != null) System.Windows.Clipboard.SetText(SelectedFontItem.CurrentRegName);
        }

        private void MnuCopyTarget_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedFontItem != null) System.Windows.Clipboard.SetText(SelectedFontItem.TargetRegName);
        }

        private void MnuCopyPath_Click(object sender, RoutedEventArgs e)
        {
            if (SelectedFontItem != null) System.Windows.Clipboard.SetText(SelectedFontItem.ResolvedFilePath);
        }

        private void BtnExitApp_Click(object sender, RoutedEventArgs e)
        {
            ExitApplication();
        }
    }
}
