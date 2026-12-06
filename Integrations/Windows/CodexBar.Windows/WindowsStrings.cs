using System.Collections.Generic;

namespace CodexBar.Windows;

/// Copy that only exists on Windows. Everything else comes from the Mac app's Localizable.strings.
internal static class WindowsStrings
{
    private static readonly Dictionary<string, (string En, string ZhHans, string ZhHant)> Table = new()
    {
        ["windows_cli_missing"] = (
            "The codexbar CLI was not found. Reinstall CodexBar or set the CLI path in Settings → Advanced.",
            "找不到 codexbar CLI。请重新安装 CodexBar，或在 设置 → 高级 中指定 CLI 路径。",
            "找不到 codexbar CLI。請重新安裝 CodexBar，或在 設定 → 進階 中指定 CLI 路徑。"),
        ["windows_cli_timeout"] = (
            "The codexbar CLI did not respond in time.",
            "codexbar CLI 响应超时。",
            "codexbar CLI 回應逾時。"),
        ["windows_cli_path_title"] = ("CLI path", "CLI 路径", "CLI 路徑"),
        ["windows_cli_path_subtitle"] = (
            "Leave empty to use the bundled codexbar.exe.",
            "留空则使用随附的 codexbar.exe。",
            "留空則使用隨附的 codexbar.exe。"),
        ["windows_cli_detected"] = ("Using %@", "当前使用 %@", "目前使用 %@"),
        ["windows_browse"] = ("Browse…", "浏览…", "瀏覽…"),
        ["windows_api_key_title"] = ("API key", "API 密钥", "API 金鑰"),
        ["windows_api_key_saved"] = ("API key saved.", "API 密钥已保存。", "API 金鑰已儲存。"),
        ["windows_api_key_configured"] = ("Configured", "已配置", "已設定"),
        ["windows_api_key_save"] = ("Save", "保存", "儲存"),
        ["windows_open_config"] = ("Open config file", "打开配置文件", "開啟設定檔"),
        ["windows_tray_tooltip_stale"] = ("(stale)", "（数据已过期）", "（資料已過期）"),
        ["windows_open_login_terminal"] = ("Open sign-in terminal", "打开登录终端", "開啟登入終端機"),
        ["windows_provider_source"] = ("Source", "数据源", "資料來源"),
        ["windows_last_fetch"] = ("Last fetch", "上次获取", "上次取得"),
        ["Avg / active day"] = ("Avg / active day", "活跃日均", "活躍日均"),
        ["%d active days"] = ("%d active days", "%d 个活跃日", "%d 個活躍日"),
        ["Models"] = ("Models", "模型", "模型"),
        ["Cursor-metered"] = ("Cursor-metered", "Cursor 按量计费用量", "Cursor 按量計費用量"),
        ["Estimated from local logs · may differ from your bill"] = (
            "Estimated from local logs · may differ from your bill",
            "根据本地日志估算 · 可能与账单不同",
            "根據本機日誌估算 · 可能與帳單不同"),
        ["windows_no_cookie_note"] = (
            "This provider reads its usage from the website with browser cookies, which CodexBar can only import on macOS.",
            "该服务需要通过浏览器 Cookie 读取网页用量，而 CodexBar 只能在 macOS 上自动导入浏览器 Cookie。",
            "該服務需要透過瀏覽器 Cookie 讀取網頁用量，而 CodexBar 只能在 macOS 上自動匯入瀏覽器 Cookie。"),
        ["windows_error_timeout"] = (
            "The request timed out. Retrying shortly.",
            "请求超时，稍后会自动重试。",
            "請求逾時，稍後會自動重試。"),
        ["windows_error_offline"] = (
            "Can't reach the server. Check the network or proxy.",
            "无法连接服务器，请检查网络或代理。",
            "無法連線伺服器，請檢查網路或代理。"),
        ["windows_error_tls"] = (
            "The secure connection failed. Retrying shortly.",
            "安全连接（TLS）建立失败，稍后会自动重试。",
            "安全連線（TLS）建立失敗，稍後會自動重試。"),
        ["windows_cookie_header_title"] = ("Cookie header", "Cookie 请求头", "Cookie 請求標頭"),
        ["windows_cookie_header_hint"] = (
            "Windows can't import browser cookies automatically. Sign in on the provider's website, open DevTools → Network, copy the Cookie request header of a dashboard request and paste it here.",
            "Windows 上无法自动导入浏览器 Cookie。请在该服务网站登录后打开开发者工具 → 网络，复制仪表盘请求里的 Cookie 请求头并粘贴到这里。",
            "Windows 上無法自動匯入瀏覽器 Cookie。請在該服務網站登入後開啟開發人員工具 → 網路，複製儀表板請求中的 Cookie 請求標頭並貼到這裡。"),
        ["Copy"] = ("Copy", "复制", "複製"),
        ["windows_duration_days"] = ("%dd", "%d 天", "%d 天"),
        ["windows_duration_hours"] = ("%dh", "%d 小时", "%d 小時"),
        ["windows_duration_minutes"] = ("%dm", "%d 分钟", "%d 分鐘"),
        ["windows_usage_details"] = ("Usage details", "详细用量", "詳細用量"),
        ["windows_day_sessions"] = ("%@ sessions · %d", "%@ 会话用量 · %d 个", "%@ 工作階段用量 · %d 個"),
        ["windows_no_day_sessions"] = ("No session usage on this day", "当天没有会话用量", "當天沒有工作階段用量"),
        ["windows_no_day_usage"] = ("No usage recorded on this day", "当天未记录到用量", "當天未記錄到用量"),
        ["windows_loading_sessions"] = ("Reading local sessions…", "正在读取本地会话…", "正在讀取本機工作階段…"),
        ["windows_sessions_unavailable"] = (
            "Session details are unavailable.",
            "无法读取会话明细。",
            "無法讀取工作階段明細。"),
        ["windows_load_more_sessions"] = ("Load more · %d left", "加载更多会话 · 还剩 %d 个", "載入更多 · 還剩 %d 個"),
        ["windows_untitled_session"] = ("Untitled session", "未命名会话", "未命名工作階段"),
        ["windows_unattributed_tokens"] = (
            "Another %@ tokens could not be attributed to a session; they are included in the daily total above.",
            "另有 %@ token 无法可靠归属到会话，已计入上方每日总量。",
            "另有 %@ token 無法可靠歸屬到工作階段，已計入上方每日總量。"),
        ["windows_tokens"] = ("%@ tokens", "%@ token", "%@ token"),
        ["windows_session_cached"] = ("%@ cached", "%@ 缓存", "%@ 快取"),
        ["windows_cache_rate"] = ("%@ cache hit", "缓存率 %@", "快取率 %@"),
        ["windows_session_total"] = ("Whole session", "整个会话", "整個工作階段"),
        ["windows_day_by_model"] = ("%@ by model", "%@ 按模型", "%@ 按模型"),
        ["windows_includes_subagents"] = (
            "Includes %d subagent threads",
            "含 %d 个子代理的用量",
            "含 %d 個子代理的用量"),
        ["windows_no_model_details"] = ("No model breakdown", "暂无模型明细", "暫無模型明細"),
        ["windows_cost_not_counted"] = ("Cost not counted", "费用未统计", "費用未統計"),
    };

    public static bool TryGet(string languageCode, string key, out string value)
    {
        if (!Table.TryGetValue(key, out var entry))
        {
            value = "";
            return false;
        }
        value = languageCode switch
        {
            "zh-Hans" => entry.ZhHans,
            "zh-Hant" => entry.ZhHant,
            _ => entry.En,
        };
        return true;
    }
}
