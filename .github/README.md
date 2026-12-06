# CodexBar for Windows

A Windows port of [CodexBar](https://github.com/steipete/CodexBar) by Peter Steinberger: AI coding assistant usage
(Codex, Claude, Cursor, Gemini, Copilot and every other provider CodexBar supports) in the notification area, with
the same menu card, usage details and settings as the macOS app.

## Download

Grab `CodexBar-Windows-<version>-x64.zip` from [Releases](../../releases), unzip it anywhere and run `CodexBar.exe`.
The folder is portable and self-contained; it bundles the `codexbar` CLI and the Swift runtime.

Requirements: Windows 10 2004 or later, x64. Windows 11 22H2+ is recommended.

## What's in the box

- Tray meter icon and the CodexBar menu: provider switcher, session/weekly bars with pace markers, limit reset
  credits, extra usage, and an inline 30-day cost chart.
- Usage details beside the menu: daily chart, per-model split and, for Codex, per-session usage.
- Settings in the Mac layout: providers, API keys, manual cookie headers, accent colors, notifications.

Providers that only expose usage on their website need a cookie header on Windows (Settings → provider →
Connection), because browser cookie import is macOS-only. See [Windows notes](../Integrations/Windows/README.md).

## Build from source

```powershell
.\Integrations\Windows\Scripts\package.ps1
```

Needs Visual Studio Build Tools (C++ workload, Windows SDK), the Swift 6.4.3 toolchain and the .NET 9 SDK. Details
and the development loop are in [Integrations/Windows/README.md](../Integrations/Windows/README.md).

## Releasing

1. Bump `Integrations/Windows/VERSION` and add a `## <version>` section to
   [`Integrations/Windows/CHANGELOG.md`](../Integrations/Windows/CHANGELOG.md).
2. Commit, then tag and push: `git tag win-v<version>; git push origin main win-v<version>`.
3. The [Windows Release](workflows/windows-release.yml) workflow builds the portable zip on a Windows runner and
   publishes the GitHub release. Run it manually (workflow dispatch) to get a build artifact without releasing.

## Upstream

This repository keeps the full upstream history. The macOS app, CLI and shared Swift core come from
[steipete/CodexBar](https://github.com/steipete/CodexBar); Windows-specific code lives in `Integrations/Windows` and
in `#if os(Windows)` branches of the Swift sources. To pull upstream changes:

```powershell
git fetch upstream
git merge upstream/main
```

## License

MIT, same as upstream. See [LICENSE](../LICENSE).
