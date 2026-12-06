#if os(Windows)
import Foundation

/// Process and socket facts that Unix probes read from `ps`, `lsof` and `/proc`, gathered on Windows through
/// PowerShell CIM/NetTCPIP cmdlets (locale-independent output).
enum WindowsProcessQuery {
    struct Entry: Equatable {
        let pid: Int
        let command: String
    }

    private static var powershell: String {
        let root = ProcessInfo.processInfo.environment["SystemRoot"] ?? "C:\\Windows"
        return "\(root)\\System32\\WindowsPowerShell\\v1.0\\powershell.exe"
    }

    static func run(script: String, timeout: TimeInterval) async throws -> String {
        let prologue = "$ErrorActionPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8;"
        let encoded = Data((prologue + script).utf16.flatMap { [UInt8($0 & 0xFF), UInt8($0 >> 8)] }).base64EncodedString()
        let result = try await SubprocessRunner.run(
            binary: self.powershell,
            arguments: ["-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-EncodedCommand", encoded],
            environment: ProcessInfo.processInfo.environment,
            timeout: timeout,
            acceptsNonZeroExit: true,
            label: "windows-process-query")
        return result.stdout
    }

    /// Processes whose image name matches any WQL `LIKE` pattern, with their full command lines.
    static func entries(imageNamePatterns: [String], timeout: TimeInterval) async throws -> [Entry] {
        let filter = imageNamePatterns
            .map { "Name LIKE '\($0.replacingOccurrences(of: "'", with: "''"))'" }
            .joined(separator: " OR ")
        let script = """
        Get-CimInstance Win32_Process -Filter "\(filter)" | ForEach-Object { \
        if ($_.CommandLine) { "$($_.ProcessId) $($_.CommandLine -replace '\\s+', ' ')" } }
        """
        return self.parseEntries(try await self.run(script: script, timeout: timeout))
    }

    static func parseEntries(_ output: String) -> [Entry] {
        output.split(whereSeparator: \.isNewline).compactMap { line in
            let parts = line.trimmingCharacters(in: .whitespaces).split(separator: " ", maxSplits: 1)
            guard parts.count == 2, let pid = Int(parts[0]) else { return nil }
            return Entry(pid: pid, command: String(parts[1]))
        }
    }

    static func listeningPorts(pid: Int, timeout: TimeInterval) async throws -> [Int] {
        let script = "Get-NetTCPConnection -State Listen -OwningProcess \(pid) | ForEach-Object { $_.LocalPort }"
        let output = try await self.run(script: script, timeout: timeout)
        return Array(Set(output.split(whereSeparator: \.isNewline).compactMap {
            Int($0.trimmingCharacters(in: .whitespaces))
        })).sorted()
    }
}
#endif
