using System;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace OlokaFontGuard.Core
{
    public sealed class AppSettings
    {
        public string Language { get; set; }
        public bool AutoHealNewFonts { get; set; }
        public bool MinimizeToTrayOnClose { get; set; }
        public bool StartWithWindows { get; set; }

        public AppSettings()
        {
            Language = "en"; // English default for global users
            AutoHealNewFonts = true;
            MinimizeToTrayOnClose = true;
            StartWithWindows = false;
        }

        private static string SettingsPath
        {
            get { return Path.Combine(FontRegistryEngine.AppDataRoot, "settings.json"); }
        }

        private const string RunRegKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "OlokaFontGuard";

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    var ser = new JavaScriptSerializer();
                    var s = ser.Deserialize<AppSettings>(File.ReadAllText(SettingsPath, Encoding.UTF8));
                    if (s != null)
                    {
                        if (string.IsNullOrWhiteSpace(s.Language)) s.Language = "en";
                        s.StartWithWindows = IsStartWithWindowsEnabled();
                        return s;
                    }
                }
            }
            catch { }
            var def = new AppSettings();
            def.StartWithWindows = IsStartWithWindowsEnabled();
            return def;
        }

        public void Save()
        {
            try
            {
                var ser = new JavaScriptSerializer();
                File.WriteAllText(SettingsPath, ser.Serialize(this), Encoding.UTF8);
            }
            catch { }
        }

        public static bool IsStartWithWindowsEnabled()
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunRegKey, false))
                {
                    if (k == null) return false;
                    string s = k.GetValue(RunValueName) as string;
                    return !string.IsNullOrWhiteSpace(s);
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetStartWithWindows(bool enable, string exePath)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(RunRegKey, true))
                {
                    if (k == null) return;
                    if (enable)
                        k.SetValue(RunValueName, "\"" + exePath + "\" --tray", RegistryValueKind.String);
                    else
                        k.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }
    }
}
