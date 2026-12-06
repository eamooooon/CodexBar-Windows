#if os(Windows)
import Foundation
import WinSDK

/// Foundation on Windows cannot map the system time zone ("China Standard Time") to an IANA identifier and falls
/// back to GMT, which shifts every daily usage bucket. It does honor `TZ`, so resolve the identifier through the
/// system ICU (Windows 10 1903+) and export it before anything reads `TimeZone.current`.
public enum WindowsTimeZone {
    private typealias WindowsIDToIANA = @convention(c) (
        UnsafePointer<UInt16>?, Int32, UnsafePointer<CChar>?, UnsafeMutablePointer<UInt16>?, Int32,
        UnsafeMutablePointer<Int32>?) -> Int32

    public static func applyToProcessEnvironment(
        environment: [String: String] = ProcessInfo.processInfo.environment)
    {
        guard (environment["TZ"] ?? "").isEmpty, let identifier = self.systemIdentifier() else { return }
        setenv("TZ", identifier, 1)
    }

    static func systemIdentifier() -> String? {
        var info = DYNAMIC_TIME_ZONE_INFORMATION()
        let state = GetDynamicTimeZoneInformation(&info)
        guard state != TIME_ZONE_ID_INVALID else { return nil }
        let windowsID = withUnsafeBytes(of: info.TimeZoneKeyName) { raw in
            String(decodingCString: raw.bindMemory(to: UInt16.self).baseAddress!, as: UTF16.self)
        }
        if !windowsID.isEmpty, let iana = self.ianaIdentifier(windowsID: windowsID) {
            return iana
        }
        var bias = Int(info.Bias)
        if state == TIME_ZONE_ID_DAYLIGHT {
            bias += Int(info.DaylightBias)
        }
        let offset = -bias
        let sign = offset < 0 ? "-" : "+"
        return String(format: "GMT%@%02d%02d", sign, abs(offset) / 60, abs(offset) % 60)
    }

    private static func ianaIdentifier(windowsID: String) -> String? {
        guard let module = "icu.dll".withCString(encodedAs: UTF16.self, { LoadLibraryW($0) }),
              let symbol = GetProcAddress(module, "ucal_getTimeZoneIDForWindowsID")
        else { return nil }
        let convert = unsafeBitCast(symbol, to: WindowsIDToIANA.self)
        let source = Array(windowsID.utf16)
        var buffer = [UInt16](repeating: 0, count: 128)
        var status: Int32 = 0
        let length = source.withUnsafeBufferPointer { input in
            convert(input.baseAddress, Int32(input.count), nil, &buffer, Int32(buffer.count), &status)
        }
        guard status <= 0, length > 0 else { return nil }
        return String(decoding: buffer.prefix(Int(length)), as: UTF16.self)
    }
}
#endif
