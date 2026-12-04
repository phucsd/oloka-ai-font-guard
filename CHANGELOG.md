# Changelog

## [1.1.0] - 2026-12-04
### Added
- **English as Default Language + Instant `EN | VI` Switcher**: Full bilingual localization across dashboard, DataGrid status pills, context menus, dialogs, and System Tray.
- **Document Font Inspector (`.ai` / `.pdf`)**: Scan any Adobe Illustrator or PDF file to verify every referenced font against `HKLM` and `HKCU` Windows Font Registry keys.
- **Live Telemetry Sparkline & Font Health Ratio Bar**: Real-time `ntdll` `HKCU\Fonts` handle trend graph and visual registry health bar.
- **Auto-Recovery Interval Tuner**: Adjust Illustrator's Crash Recovery save interval (`30s / 1m / 2m / 5m / 10m`) while keeping Auto-Recovery 100% enabled.
- **CSV Audit Export & Explorer Integration**: Export full font registry audit reports to CSV and right-click any font row to reveal the file in Windows Explorer or copy keys.

### Fixed
- Normalized `" (TrueType Collection)"` suffix on `.ttc` CJK font collections so `CoolType.dll` matches 100% of vector font entries.

## [1.0.0] - 2026-12-04
- Initial release with `gdi32!GetFontResourceInfoW` (`GFRI_DESCRIPTION`) + SFNT `name` table (`NameID 4`) fallback normalization, automatic dual `.reg` + `.json` backups, 1-click restore, stale `AdobeFnt*.lst` cache cleanup, System Tray auto-heal watcher, and live Illustrator `HKCU\Fonts` handle leak telemetry.
