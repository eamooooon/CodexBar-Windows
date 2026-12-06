using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace CodexBar.Windows;

/// Loads the Mac app's `Localizable.strings` tables so Windows shows the same copy in every language.
public static class Localization
{
    private static Dictionary<string, string> active = new();
    private static Dictionary<string, string> english = new();

    public static string LanguageCode { get; private set; } = "en";

    public static CultureInfo Culture { get; private set; } = CultureInfo.GetCultureInfo("en-US");

    public static string ResourcesDirectory => Path.Combine(AppContext.BaseDirectory, "Resources", "Localization");

    public static IReadOnlyList<string> AvailableLanguages()
    {
        if (!Directory.Exists(ResourcesDirectory))
        {
            return new[] { "en" };
        }
        return Directory.GetDirectories(ResourcesDirectory, "*.lproj")
            .Select(path => Path.GetFileNameWithoutExtension(path))
            .OrderBy(code => code == "en" ? "" : code, StringComparer.Ordinal)
            .ToList();
    }

    public static void Load(string? preferredLanguage)
    {
        english = ReadTable("en");
        var code = ResolveLanguage(preferredLanguage);
        LanguageCode = code;
        active = code == "en" ? english : ReadTable(code);
        Culture = CultureFor(code);
        CultureInfo.DefaultThreadCurrentCulture = Culture;
        CultureInfo.DefaultThreadCurrentUICulture = Culture;
    }

    private static string ResolveLanguage(string? preferred)
    {
        var available = AvailableLanguages();
        if (!string.IsNullOrWhiteSpace(preferred) && preferred != "system" && available.Contains(preferred))
        {
            return preferred;
        }
        var culture = CultureInfo.CurrentUICulture;
        var candidates = new List<string>();
        if (culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase))
        {
            var traditional = culture.Name.Contains("Hant", StringComparison.OrdinalIgnoreCase)
                || culture.Name.EndsWith("TW", StringComparison.OrdinalIgnoreCase)
                || culture.Name.EndsWith("HK", StringComparison.OrdinalIgnoreCase)
                || culture.Name.EndsWith("MO", StringComparison.OrdinalIgnoreCase);
            candidates.Add(traditional ? "zh-Hant" : "zh-Hans");
        }
        candidates.Add(culture.Name);
        candidates.Add(culture.TwoLetterISOLanguageName);
        foreach (var candidate in candidates)
        {
            var match = available.FirstOrDefault(code => string.Equals(code, candidate, StringComparison.OrdinalIgnoreCase));
            if (match != null)
            {
                return match;
            }
        }
        return "en";
    }

    private static CultureInfo CultureFor(string code)
    {
        var name = code switch
        {
            "zh-Hans" => "zh-CN",
            "zh-Hant" => "zh-TW",
            "en" => "en-US",
            _ => code,
        };
        try
        {
            return CultureInfo.GetCultureInfo(name);
        }
        catch (CultureNotFoundException)
        {
            return CultureInfo.GetCultureInfo("en-US");
        }
    }

    public static string DisplayName(string code)
    {
        if (code == "system")
        {
            return L("language_system");
        }
        var culture = CultureFor(code);
        return culture.NativeName;
    }

    public static string L(string key)
    {
        if (active.TryGetValue(key, out var value))
        {
            return value;
        }
        if (WindowsStrings.TryGet(LanguageCode, key, out var windowsValue))
        {
            return windowsValue;
        }
        if (english.TryGetValue(key, out var englishValue))
        {
            return englishValue;
        }
        return key;
    }

    public static string L(string key, params object?[] args) => Format(L(key), args);

    /// Formats Apple-style specifiers (`%@`, `%d`, `%.1f`, `%1$@`, `%%`) with .NET values.
    public static string Format(string format, params object?[] args)
    {
        var output = new StringBuilder(format.Length + 16);
        var sequential = 0;
        for (var i = 0; i < format.Length; i++)
        {
            var c = format[i];
            if (c != '%' || i == format.Length - 1)
            {
                output.Append(c);
                continue;
            }
            var j = i + 1;
            if (format[j] == '%')
            {
                output.Append('%');
                i = j;
                continue;
            }
            int? position = null;
            var digitsStart = j;
            while (j < format.Length && char.IsDigit(format[j]))
            {
                j++;
            }
            if (j < format.Length && format[j] == '$' && j > digitsStart)
            {
                position = int.Parse(format[digitsStart..j], CultureInfo.InvariantCulture) - 1;
                j++;
            }
            else
            {
                j = digitsStart;
            }
            int? precision = null;
            while (j < format.Length && "-+ #0".IndexOf(format[j]) >= 0)
            {
                j++;
            }
            while (j < format.Length && char.IsDigit(format[j]))
            {
                j++;
            }
            if (j < format.Length && format[j] == '.')
            {
                j++;
                var precisionStart = j;
                while (j < format.Length && char.IsDigit(format[j]))
                {
                    j++;
                }
                precision = j > precisionStart
                    ? int.Parse(format[precisionStart..j], CultureInfo.InvariantCulture)
                    : 0;
            }
            while (j < format.Length && "hlqLzjt".IndexOf(format[j]) >= 0)
            {
                j++;
            }
            if (j >= format.Length)
            {
                output.Append(format, i, format.Length - i);
                break;
            }
            var conversion = format[j];
            var index = position ?? sequential++;
            var arg = index >= 0 && index < args.Length ? args[index] : null;
            output.Append(conversion switch
            {
                '@' => Convert.ToString(arg, Culture) ?? "",
                'd' or 'i' or 'u' => Convert.ToInt64(arg ?? 0, CultureInfo.InvariantCulture)
                    .ToString(CultureInfo.InvariantCulture),
                'f' or 'F' => Convert.ToDouble(arg ?? 0, CultureInfo.InvariantCulture)
                    .ToString("F" + (precision ?? 6), CultureInfo.InvariantCulture),
                'g' => Convert.ToDouble(arg ?? 0, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture),
                's' => Convert.ToString(arg, Culture) ?? "",
                _ => format.Substring(i, j - i + 1),
            });
            i = j;
        }
        return output.ToString();
    }

    private static Dictionary<string, string> ReadTable(string code)
    {
        var path = Path.Combine(ResourcesDirectory, code + ".lproj", "Localizable.strings");
        if (!File.Exists(path))
        {
            return new Dictionary<string, string>();
        }
        return ParseStrings(File.ReadAllText(path, DetectEncoding(path)));
    }

    private static Encoding DetectEncoding(string path)
    {
        using var stream = File.OpenRead(path);
        var bom = new byte[2];
        var read = stream.Read(bom, 0, 2);
        if (read == 2 && ((bom[0] == 0xFF && bom[1] == 0xFE) || (bom[0] == 0xFE && bom[1] == 0xFF)))
        {
            return Encoding.Unicode;
        }
        return Encoding.UTF8;
    }

    public static Dictionary<string, string> ParseStrings(string text)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        var i = 0;
        while (i < text.Length)
        {
            SkipTrivia(text, ref i);
            if (i >= text.Length)
            {
                break;
            }
            if (text[i] != '"')
            {
                i++;
                continue;
            }
            var key = ReadQuoted(text, ref i);
            SkipTrivia(text, ref i);
            if (i >= text.Length || text[i] != '=')
            {
                continue;
            }
            i++;
            SkipTrivia(text, ref i);
            if (i >= text.Length || text[i] != '"')
            {
                continue;
            }
            var value = ReadQuoted(text, ref i);
            SkipTrivia(text, ref i);
            if (i < text.Length && text[i] == ';')
            {
                i++;
            }
            table[key] = value;
        }
        return table;
    }

    private static void SkipTrivia(string text, ref int i)
    {
        while (i < text.Length)
        {
            if (char.IsWhiteSpace(text[i]))
            {
                i++;
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                var end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? text.Length : end + 2;
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                var end = text.IndexOf('\n', i);
                i = end < 0 ? text.Length : end + 1;
            }
            else
            {
                break;
            }
        }
    }

    private static string ReadQuoted(string text, ref int i)
    {
        var builder = new StringBuilder();
        i++;
        while (i < text.Length && text[i] != '"')
        {
            var c = text[i];
            if (c == '\\' && i + 1 < text.Length)
            {
                i++;
                var escaped = text[i];
                switch (escaped)
                {
                    case 'n': builder.Append('\n'); break;
                    case 't': builder.Append('\t'); break;
                    case 'r': builder.Append('\r'); break;
                    case '0': builder.Append('\0'); break;
                    case 'U':
                    case 'u':
                        if (i + 4 < text.Length &&
                            int.TryParse(text.AsSpan(i + 1, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var code))
                        {
                            builder.Append((char)code);
                            i += 4;
                        }
                        break;
                    default: builder.Append(escaped); break;
                }
            }
            else
            {
                builder.Append(c);
            }
            i++;
        }
        i++;
        return builder.ToString();
    }
}
