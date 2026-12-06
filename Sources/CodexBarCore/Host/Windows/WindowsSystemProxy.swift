#if os(Windows)
import Foundation
import WinSDK

/// macOS URLSession follows the system proxy automatically; FoundationNetworking on Windows (libcurl) only reads
/// proxy environment variables. Mirror the per-user WinINet proxy into them unless the user already set one.
public enum WindowsSystemProxy {
    private static let settingsKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Internet Settings"
    private static let proxyVariables = ["HTTPS_PROXY", "https_proxy", "HTTP_PROXY", "http_proxy", "ALL_PROXY", "all_proxy"]

    public static func applyToProcessEnvironment(
        environment: [String: String] = ProcessInfo.processInfo.environment)
    {
        guard !self.proxyVariables.contains(where: { !(environment[$0] ?? "").isEmpty }),
              let settings = self.currentSettings()
        else { return }
        if let https = settings.https {
            setenv("HTTPS_PROXY", https, 1)
        }
        if let http = settings.http {
            setenv("HTTP_PROXY", http, 1)
        }
        if environment["NO_PROXY"] == nil, environment["no_proxy"] == nil {
            setenv("NO_PROXY", settings.bypass, 1)
        }
    }

    struct Settings: Equatable {
        let http: String?
        let https: String?
        let bypass: String
    }

    static func currentSettings() -> Settings? {
        guard self.readDWORD("ProxyEnable") == 1, let server = self.readString("ProxyServer") else { return nil }
        return self.parse(server: server, override: self.readString("ProxyOverride"))
    }

    /// `ProxyServer` is either `host:port` for every scheme or `http=host:port;https=host:port;...`.
    static func parse(server: String, override: String?) -> Settings? {
        let trimmed = server.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !trimmed.isEmpty else { return nil }
        var http: String?
        var https: String?
        if trimmed.contains("=") {
            for entry in trimmed.split(separator: ";") {
                let pair = entry.split(separator: "=", maxSplits: 1).map {
                    $0.trimmingCharacters(in: .whitespaces)
                }
                guard pair.count == 2, !pair[1].isEmpty else { continue }
                switch pair[0].lowercased() {
                case "http": http = self.proxyURL(pair[1])
                case "https": https = self.proxyURL(pair[1])
                default: continue
                }
            }
        } else {
            http = self.proxyURL(trimmed)
            https = http
        }
        guard http != nil || https != nil else { return nil }
        var bypass = ["localhost", "127.0.0.1", "::1"]
        for item in (override ?? "").split(separator: ";") {
            let value = item.trimmingCharacters(in: .whitespaces)
            guard !value.isEmpty, value != "<local>" else { continue }
            bypass.append(value.hasPrefix("*.") ? String(value.dropFirst()) : value)
        }
        return Settings(http: http, https: https ?? http, bypass: bypass.joined(separator: ","))
    }

    private static func proxyURL(_ value: String) -> String {
        value.contains("://") ? value : "http://\(value)"
    }

    private static func readDWORD(_ name: String) -> DWORD? {
        var value: DWORD = 0
        var size = DWORD(MemoryLayout<DWORD>.size)
        let status = self.settingsKey.withCString(encodedAs: UTF16.self) { key in
            name.withCString(encodedAs: UTF16.self) { valueName in
                RegGetValueW(HKEY_CURRENT_USER, key, valueName, DWORD(RRF_RT_REG_DWORD), nil, &value, &size)
            }
        }
        return status == ERROR_SUCCESS ? value : nil
    }

    private static func readString(_ name: String) -> String? {
        self.settingsKey.withCString(encodedAs: UTF16.self) { key in
            name.withCString(encodedAs: UTF16.self) { valueName -> String? in
                var size: DWORD = 0
                guard RegGetValueW(HKEY_CURRENT_USER, key, valueName, DWORD(RRF_RT_REG_SZ), nil, nil, &size)
                    == ERROR_SUCCESS, size > 0
                else { return nil }
                var buffer = [WCHAR](repeating: 0, count: Int(size) / MemoryLayout<WCHAR>.size + 1)
                guard RegGetValueW(HKEY_CURRENT_USER, key, valueName, DWORD(RRF_RT_REG_SZ), nil, &buffer, &size)
                    == ERROR_SUCCESS
                else { return nil }
                return String(decodingCString: buffer, as: UTF16.self)
            }
        }
    }
}
#endif
