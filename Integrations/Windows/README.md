# CodexBar for Windows

A notification-area app that mirrors the Mac menu bar app. Like the Linux desktop, the Swift `codexbar` CLI
(CodexBarCore) owns provider fetching and authentication; the WPF app owns the tray icons, the menu, settings and
polling. Every provider in the CLI catalog is available, with the Mac app's provider icons and translations.

## Layout

- `CodexBar.Windows/` — WPF app (.NET 9). `Menu/` renders the Mac menu card, switcher and actions; `Tray/` draws
  the two-bar meter icon; `Settings/` is the sidebar settings window; `Data/` talks to the CLI.
- `Scripts/build-cli.ps1` — builds `CodexBarCLI` with the Swift toolchain for Windows.
- `Scripts/package.ps1` — portable folder + zip in `.build\windows-dist` (app, `cli\codexbar.exe`, SwiftPM
  resource bundles, Swift runtime DLLs).
- `VERSION` — the Windows version (independent of upstream); read by the app project, `package.ps1` and the
  release workflow. `CHANGELOG.md` holds the release notes; `Scripts/release-notes.ps1` extracts one version.

## Requirements

- Windows 10 2004+ (the Settings window's Mica backdrop needs Windows 11 22H2+).
- To build: Visual Studio Build Tools with the C++ workload and a Windows 10/11 SDK, the Swift toolchain
  (`winget install --id Swift.Toolchain -e`), and the .NET 9 SDK.

## Build and run

```powershell
.\Integrations\Windows\Scripts\build-cli.ps1
dotnet run --project .\Integrations\Windows\CodexBar.Windows
.\Integrations\Windows\Scripts\package.ps1
```

`CodexBar.exe --settings` opens Settings, `--menu` opens the menu once the first refresh finishes. Launching a
second copy opens Settings in the running one.

## Windows behavior

- Provider enablement, order and API keys live in the CLI config (`~\.config\codexbar\config.json`); desktop
  preferences live in `%APPDATA%\CodexBar\windows-settings.json`.
- The CLI applies the per-user WinINet proxy (Settings → Network & internet → Proxy) when no `HTTPS_PROXY` is set.
- Foundation on Windows can't resolve the system time zone and falls back to GMT, so the CLI exports `TZ` (mapped
  through the system `icu.dll`) before anything buckets usage by day.
- Clicking the card's usage chart expands the details beside the menu: the daily chart, the chosen day's models
  and, for Codex, each session's usage that day (`codexbar local-usage --days 365 --format json`; renamed
  titles come from `~\.codex\session_index.jsonl`, subagent threads are folded into their parent).
- Cursor reads the desktop app's login from `%APPDATA%\Cursor\User\globalStorage\state.vscdb`, decrypting
  Cursor's safeStorage envelope with DPAPI for the current user.
- Not available on Windows: browser cookie import, Keychain, terminal (PTY) `/status` scraping, `codexbar serve`.
  Providers that need those fall back to API keys, OAuth files or their CLIs, or report the missing source.
- Packaging uses the debug CLI build: Swift 6.4.3 for Windows crashes in the optimizer
  (`BoundsCheckOpts`) when building CodexBarCore with `-c release`.

## Releasing

Bump `VERSION`, add the matching `## <version>` section to `CHANGELOG.md`, commit, then push a `win-v<version>`
tag. `.github/workflows/windows-release.yml` installs Swift 6.4.3 and .NET 9 on a Windows runner, runs
`package.ps1` and publishes the zip as a GitHub release (manual dispatch only uploads a build artifact).
