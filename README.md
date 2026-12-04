# Oloka AI Font & Registry Guard

[![Release](https://img.shields.io/github/v/release/phucsd/oloka-ai-font-guard?color=ff9a00&label=Download%20Setup)](https://github.com/phucsd/oloka-ai-font-guard/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011%20(x64)-0078D4)](https://github.com/phucsd/oloka-ai-font-guard/releases/latest)
[![License: MIT](https://img.shields.io/badge/License-MIT-10b981.svg)](LICENSE)
[![Guide on Oloka.net](https://img.shields.io/badge/Visual%20Guide-oloka.net-f59e0b)](https://oloka.net/news/khac-phuc-loi-adobe-illustrator-bi-do-treo-font-windows-11-oloka-font-guard)

> **Fix Adobe Illustrator (`2026` / `2027` / `v30.8+` / `v31.x` / `Beta`) UI Freezes, 100% Single-Core CPU Spikes, and `CoolType.dll` `HKCU\Fonts` Registry Handle Leaks on Windows — WITHOUT deleting a single font and WITHOUT turning off Auto-Recovery!**

![Oloka AI Font & Registry Guard Cover](docs/images/hero-cover-16x9.png)

---

## ⚡ Quick Download

- **[Download Installer (`OlokaFontGuard_Setup_v1.1.0.exe`)](https://github.com/phucsd/oloka-ai-font-guard/releases/latest/download/OlokaFontGuard_Setup_v1.1.0.exe)** — *Recommended · Per-user Windows installer (`~2 MB`), zero UAC admin prompt required, includes Desktop & Start Menu shortcuts.*
- **[Download Portable (`OlokaFontGuard_Portable_v1.1.0.zip`)](https://github.com/phucsd/oloka-ai-font-guard/releases/latest/download/OlokaFontGuard_Portable_v1.1.0.zip)** — *Standalone `145 KB` native x64 executable (runs out of the box on Windows 10 & Windows 11).*

---

## 🔍 The Problem: Why Does Adobe Illustrator Freeze Every Few Minutes on Windows 11?

If you run **Adobe Illustrator `30.8.x`, `31.0` (2027), or `31.1 Beta`** on Windows 10/11 with a large library of per-user fonts (`2,000–10,000+` fonts installed under `%LOCALAPPDATA%\Microsoft\Windows\Fonts` or activated via third-party tools/scripts), you may experience crippling multi-minute UI hangs where:

1. One CPU core stays pinned at **100%** (`70–85%` in Windows Kernel Mode).
2. Illustrator's **Handle Count** in Task Manager climbs endlessly (`+15` to `+25` handles/sec → `50,000+` handles) until the UI stops responding (`AppHangB1`).
3. Diagnostic logs (`AIGeneral.log` / `AIPerformance.log`) show `WriteChangeListIncrementally` (*Automatically Save Recovery Data*) stalling at ~1 object every `350 ms`, while crash dumps trap the main UI thread inside:
   ```text
   ntdll!NtEnumerateValueKey
   KERNELBASE!RegEnumValueW
   CoolType.dll+0x3b45f
   Illustrator.exe
   ```

### Binary Root-Cause Discovery (Inside `CoolType.dll 11.0.7.1`)

Until now, community workarounds forced designers into an awful tradeoff: **delete thousands of fonts** OR **turn off Crash Recovery (`Automatically Save Recovery Data`)**.

Reverse-engineering `CoolType.dll` (`0x3b384 → 0x3b671`) reveals the true culprit:

![Root Cause Diagram](docs/images/cooltype-root-cause-diagram.png)

1. **How `CoolType.dll` Resolves Font Files:** During background Auto-Recovery (`WriteChangeListIncrementally`), `CoolType.dll` queries the Windows Registry (`HKLM` first, then `HKCU\Software\Microsoft\Windows NT\CurrentVersion\Fonts`) matching the font's **canonical Windows GDI description** (`gdi32.dll!GetFontResourceInfoW(..., GFRI_DESCRIPTION)`, e.g. `Montserrat Bold Italic (TrueType)`).
2. **When Registry Value Names Match `GFRI_DESCRIPTION`:** `CoolType.dll` finds the font immediately, calls **`RegCloseKey` (`0x3b51e` — zero handle leaks!)**, and caches `<stFnt:fontFileName>` in memory for the rest of the session.
3. **Why Bulk-Installed `HKCU` Fonts Trigger the Bug:** Many batch font installers, scripts, and font utilities register per-user fonts using their **filename stem** (e.g. `Montserrat-BoldItalic (TrueType)` or `Inter-Bold-slnt=0 (TrueType)`) instead of their canonical `GFRI_DESCRIPTION` (`Montserrat Bold Italic (TrueType)` / `Inter Bold (TrueType)`).
   - Windows GDI still loads the font file path, so the font appears normally in Illustrator's Font Menu.
   - However, `CoolType.dll`'s `_wcsicmp` comparison **misses** across all `HKLM + HKCU` entries (`~20 ms` kernel scan), hits an **off-by-one bug at `CoolType.dll+0x3b667`** (`inc r15d; cmp r15d, 2`) that re-opens `HKCU\...\Fonts` a second time and returns **without calling `RegCloseKey`**, leaves the file path uncached, and repeats this failed scan **4 times per object** across tens of thousands of Auto-Recovery objects!

---

## ✨ Key Features (`v1.1.0`)

- **100% Zero-Compromise Fix:** Keep **100% of your installed fonts** AND keep **Illustrator Auto-Recovery 100% ON**.
- **Canonical Windows `GFRI_DESCRIPTION` Normalization:** Queries native `gdi32.dll!GetFontResourceInfoW` (with direct binary OpenType/TrueType `name` table `NameID 4` + `.ttc` collection fallback) to rename mismatched `HKCU\...\Fonts` keys to exact Windows-canonical names while preserving every single font file and disambiguating duplicates safely.
- **Automatic Dual Backups (`.reg` + `.json`) & 1-Click Restore:** Exports standard Windows Registry `.reg` files plus instant in-app `.json` restore snapshots before making any change.
- **Live Adobe Illustrator Telemetry (`ntdll`):** Real-time counter & sparkline graph tracking `HKCU\Fonts` Registry handles, handle leak rate (`/s`), Main UI Thread CPU %, and RAM across Illustrator Release & Beta.
- **`.ai` / `.pdf` Document Font Inspector:** Pick any `.ai` or `.pdf` file to audit every referenced font against `HKLM` and `HKCU`.
- **Stale Font Cache Cleaner & Auto-Recovery Interval Tuner:** Safely clears `AdobeFnt_OSFonts.lst` / `IllustratorFnt.lst` and tunes Crash Recovery intervals (`30s`–`10m`) when Illustrator is closed.
- **System Tray Background Auto-Heal:** Lightweight (`<35 MB` RAM, `0%` idle CPU, `BelowNormal` priority) background watcher that automatically normalizes newly installed fonts.
- **Bilingual UI (`EN | VI`):** English by default with instant 1-click English / Vietnamese switching.

---

## 📸 Screenshots & Step-by-Step Guide

### Before Fix — Mismatched Registry Keys & Runaway `HKCU\Fonts` Handle Leak
![Before Fix](docs/images/step1-before-en.png)

### After 1-Click Normalization — 100% Healthy & `0` Handle Leaks (with Auto-Recovery ON!)
![After Fix](docs/images/step2-after-en.png)

### Quick 3-Step Usage
1. **Save & Close Illustrator:** Press `Ctrl + S` in Adobe Illustrator and close it temporarily.
2. **Click Normalize:** Open **Oloka AI Font & Registry Guard** and click **`⚡ Normalize All Font Registry Keys (100% Auto-Backup)`**. The app backs up `HKCU\...\Fonts`, normalizes all mismatched keys in ~2 seconds, and clears stale `AdobeFnt*.lst` caches.
3. **Reopen Illustrator & Work Leak-Free:** Launch Illustrator with all your fonts and Auto-Recovery enabled — `HKCU\Fonts Handles` stays flat around `30–40` handles (`0.0/s` leak).

---

## 🛠️ Building from Source

Requires Windows 10/11 (`x64`) with built-in `.NET Framework 4.8` (`MSBuild.exe` ships pre-installed with Windows) and optionally [Inno Setup 6](https://jrsoftware.org/isinfo.php) to build the installer:

```powershell
# Compile Release x64 executable (~145 KB standalone binary)
& "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe" .\OlokaFontGuard.csproj /t:Rebuild /p:Configuration=Release /p:Platform=x64

# Headless JSON audit check
Start-Process -FilePath .\bin\Release\OlokaFontGuard.exe -ArgumentList "--cli-audit", "audit.json" -Wait

# Build Windows Setup installer (Inno Setup 6)
& "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" .\installer.iss
```

---

## 📄 License

Released under the [MIT License](LICENSE) by **Phuc Nguyen** ([Oloka.net](https://oloka.net)).
