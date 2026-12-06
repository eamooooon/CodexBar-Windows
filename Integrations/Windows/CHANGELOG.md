# CodexBar for Windows — Changelog

Versions here are independent of the upstream macOS app. Release tags are `win-v<version>`.

## 0.1.0

First release of the Windows port of [CodexBar](https://github.com/steipete/CodexBar).

- Notification-area app (WPF, .NET 9) with the Mac menu card: provider switcher with quota strips, usage bars
  with pace and warning markers, limit reset credits, extra usage and an inline cost dashboard.
- Every provider in the CLI catalog, fetched by the bundled Swift `codexbar` CLI (CodexBarCore built for Windows).
- Usage details flyout: daily cost/token chart, per-model split, and per-session usage for Codex with renamed
  thread titles, subagents folded into their parent session and whole-session totals.
- Settings window in the Mac layout: provider detail with inline usage, connection fields (API keys, manual
  cookie headers), accounts and per-provider accent colors.
- Windows integration: Cursor login via the desktop app's DPAPI-protected safe storage, system proxy support,
  correct local time zone for daily buckets, white tray meter icon, start at login.
