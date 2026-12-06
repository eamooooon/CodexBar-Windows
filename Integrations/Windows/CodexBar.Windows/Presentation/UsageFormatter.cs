using System;
using System.Globalization;
using System.Text.RegularExpressions;
using CodexBar.Windows.Data;
using static CodexBar.Windows.Localization;

namespace CodexBar.Windows.Presentation;

public enum ResetTimeDisplayStyle
{
    Countdown,
    Absolute,
}

/// Port of CodexBarCore `UsageFormatter` (Sources/CodexBarCore/UsageFormatter.swift).
public static class UsageFormatter
{
    private static readonly CultureInfo EnUs = CultureInfo.GetCultureInfo("en-US");

    public static string PercentText(double percent, string suffix)
    {
        var clamped = Math.Min(100, Math.Max(0, percent));
        if (clamped > 0 && clamped < 1)
        {
            return L("<1%% %@", suffix);
        }
        return L("%.0f%% %@", Math.Round(clamped, MidpointRounding.ToEven), suffix);
    }

    public static string UsageLine(double remaining, double used, bool showUsed)
    {
        var percent = showUsed ? used : remaining;
        var suffix = showUsed ? L("usage_percent_suffix_used") : L("usage_percent_suffix_left");
        return PercentText(percent, suffix);
    }

    public static string PercentString(double percent)
    {
        var clamped = Math.Min(100, Math.Max(0, percent));
        if (clamped > 0 && clamped < 1)
        {
            return "<1%";
        }
        return clamped.ToString("F0", CultureInfo.InvariantCulture) + "%";
    }

    private static int? ResetCountdownMinutes(DateTimeOffset date, DateTimeOffset now)
    {
        var seconds = (date - now).TotalSeconds;
        if (double.IsNaN(seconds) || double.IsInfinity(seconds))
        {
            return null;
        }
        var minutes = (int)Math.Ceiling(seconds / 60);
        return seconds < 1 ? 0 : Math.Max(1, minutes);
    }

    public static string ResetCountdownDescription(DateTimeOffset date, DateTimeOffset now)
    {
        var total = ResetCountdownMinutes(date, now);
        if (total == null)
        {
            return L("Unknown");
        }
        var totalMinutes = total.Value;
        if (totalMinutes == 0)
        {
            return "now";
        }
        var days = totalMinutes / (24 * 60);
        var hours = (totalMinutes / 60) % 24;
        var minutes = totalMinutes % 60;
        if (days > 0)
        {
            if (hours > 0) return $"in {days}d {hours}h";
            if (minutes > 0) return $"in {days}d {minutes}m";
            return $"in {days}d";
        }
        if (hours > 0)
        {
            return minutes > 0 ? $"in {hours}h {minutes}m" : $"in {hours}h";
        }
        return $"in {totalMinutes}m";
    }

    public static string ResetDescription(DateTimeOffset date, DateTimeOffset now)
    {
        var local = date.ToLocalTime();
        var today = now.ToLocalTime().Date;
        var time = local.ToString("t", Culture);
        if (local.Date == today)
        {
            return time;
        }
        if (local.Date == today.AddDays(1))
        {
            return L("reset_tomorrow_format", time);
        }
        var monthDay = local.ToString(Culture.DateTimeFormat.MonthDayPattern, Culture);
        return $"{monthDay} {time}";
    }

    public static string? ResetLine(RateWindow window, ResetTimeDisplayStyle style, DateTimeOffset now)
    {
        if (window.ResetsAt is { } date && ResetCountdownMinutes(date, now) != null)
        {
            if (style == ResetTimeDisplayStyle.Countdown)
            {
                var countdown = ResetCountdownDescription(date, now);
                if (countdown == "now")
                {
                    return L("Resets now");
                }
                if (countdown.StartsWith("in ", StringComparison.Ordinal))
                {
                    return L("Resets in %@", LocalizeDuration(countdown[3..]));
                }
                return L("Resets %@", countdown);
            }
            return L("Resets %@", ResetDescription(date, now));
        }

        var desc = window.ResetDescription?.Trim();
        if (string.IsNullOrEmpty(desc))
        {
            return null;
        }
        var lower = desc.ToLowerInvariant();
        foreach (var prefix in new[] { "resets in ", "reset in " })
        {
            if (lower.StartsWith(prefix, StringComparison.Ordinal))
            {
                return L("Resets in %@", desc[prefix.Length..]);
            }
        }
        foreach (var prefix in new[] { "resets ", "reset " })
        {
            if (lower.StartsWith(prefix, StringComparison.Ordinal))
            {
                return L("Resets %@", desc[prefix.Length..]);
            }
        }
        return L("Resets %@", desc);
    }

    /// Spells out the compact `9d 20h` countdown units in the UI language ("9 天 20 小时"), as the current Mac app does.
    public static string LocalizeDuration(string compact)
    {
        var parts = compact.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var localized = new System.Collections.Generic.List<string>();
        foreach (var part in parts)
        {
            var key = part[^1] switch
            {
                'd' => "windows_duration_days",
                'h' => "windows_duration_hours",
                'm' => "windows_duration_minutes",
                _ => null,
            };
            if (key == null || !int.TryParse(part[..^1], out var value))
            {
                return compact;
            }
            localized.Add(L(key, value));
        }
        return string.Join(" ", localized);
    }

    /// Countdown without the "in" prefix (`compactExpiryText`), e.g. "9 天 20 小时".
    public static string CompactCountdown(DateTimeOffset date, DateTimeOffset now)
    {
        var countdown = ResetCountdownDescription(date, now);
        if (countdown == "now")
        {
            return L("now");
        }
        return countdown.StartsWith("in ", StringComparison.Ordinal) ? LocalizeDuration(countdown[3..]) : countdown;
    }

    public static string UpdatedString(DateTimeOffset date, DateTimeOffset now)
    {
        var elapsed = (long)Math.Truncate((now - date).TotalSeconds);
        if (elapsed > -60 && elapsed < 60)
        {
            return L("Updated just now");
        }
        if ((now - date).TotalHours < 24)
        {
            var seconds = Math.Max(0, elapsed);
            if (seconds < 3600)
            {
                return L("Updated %@m ago", Math.Max(1, seconds / 60).ToString(CultureInfo.InvariantCulture));
            }
            return L("Updated %@h ago", Math.Max(1, seconds / 3600).ToString(CultureInfo.InvariantCulture));
        }
        return L("Updated absolute %@", date.ToLocalTime().ToString("t", Culture));
    }

    public static string CreditsNumberString(double value) =>
        value.ToString("#,##0.##", CultureInfo.InvariantCulture);

    public static string CreditsString(double value) => L("%@ left", CreditsNumberString(value));

    public static string CurrencyString(double value, string currencyCode)
    {
        var code = string.IsNullOrWhiteSpace(currencyCode) ? "USD" : currencyCode.ToUpperInvariant();
        var symbol = code switch
        {
            "USD" => "$",
            "EUR" => "€",
            "GBP" => "£",
            "JPY" => "¥",
            "CNY" => "CN¥",
            "KRW" => "₩",
            "INR" => "₹",
            "BRL" => "R$",
            "CAD" => "CA$",
            "AUD" => "A$",
            _ => code + " ",
        };
        var digits = code is "JPY" or "KRW" ? 0 : 2;
        var magnitude = Math.Abs(value).ToString("N" + digits, EnUs);
        return (value < 0 ? "-" : "") + symbol + magnitude;
    }

    public static string TokenCountString(long value)
    {
        var abs = Math.Abs(value);
        var sign = value < 0 ? "-" : "";
        (long Threshold, double Divisor, string Suffix)[] units =
        {
            (999_500_000, 1_000_000_000, "B"),
            (999_500, 1_000_000, "M"),
            (1000, 1000, "K"),
        };
        foreach (var unit in units)
        {
            if (abs < unit.Threshold)
            {
                continue;
            }
            var scaled = abs / unit.Divisor;
            string formatted;
            if (scaled >= 10)
            {
                formatted = scaled.ToString("F0", CultureInfo.InvariantCulture);
            }
            else
            {
                formatted = scaled.ToString("F1", CultureInfo.InvariantCulture);
                if (formatted.EndsWith(".0", StringComparison.Ordinal))
                {
                    formatted = formatted[..^2];
                }
            }
            return sign + formatted + unit.Suffix;
        }
        return value.ToString(CultureInfo.InvariantCulture);
    }

    public static string CleanPlanName(string text)
    {
        var stripped = Regex.Replace(text, @"\x1B\[[0-9;]*[A-Za-z]", "");
        var withoutCodes = Regex.Replace(stripped, @"^\s*(?:\[\d{1,3}m\s*)+", "");
        var withoutBoilerplate = Regex.Replace(withoutCodes, @"(?i)\b(claude|codex|account|plan)\b", "");
        var cleaned = Regex.Replace(withoutBoilerplate, @"\s+", " ").Trim();
        if (cleaned.Length == 0)
        {
            cleaned = stripped.Trim();
        }
        if (cleaned.Equals("oauth", StringComparison.OrdinalIgnoreCase))
        {
            return "Ollama";
        }
        if (cleaned.Length > 0 && char.IsLower(cleaned[0]))
        {
            return char.ToUpperInvariant(cleaned[0]) + cleaned[1..];
        }
        return cleaned;
    }

    public static string IncompleteUsageSuffix(int? count) => count is > 0 ? " · " + L("Incomplete") : "";

    public static string? IncompleteUsageNote(int? count) =>
        count is > 0 ? L("Excluded requests with missing final usage: %d", count.Value) : null;
}
