import Foundation

/// PATH handling that differs on Windows: `;`-separated lists, a case-insensitive `Path` variable, and
/// PATHEXT-driven executable names (npm installs CLIs as `codex.cmd`, `claude.cmd`, ...).
public enum PlatformPath {
    #if os(Windows)
    public static let listSeparator: Character = ";"
    #else
    public static let listSeparator: Character = ":"
    #endif

    public static func split(_ value: String) -> [String] {
        value.split(separator: self.listSeparator).map(String.init)
    }

    public static func join(_ parts: [String]) -> String {
        parts.joined(separator: String(self.listSeparator))
    }

    /// Reads PATH regardless of the key's case; Windows stores it as `Path`.
    public static func pathValue(in environment: [String: String]) -> String? {
        if let value = environment["PATH"] {
            return value
        }
        #if os(Windows)
        return environment.first { $0.key.caseInsensitiveCompare("PATH") == .orderedSame }?.value
        #else
        return nil
        #endif
    }

    /// Sets PATH, dropping differently-cased duplicates that Windows would otherwise resolve ambiguously.
    public static func setPathValue(_ value: String, in environment: inout [String: String]) {
        #if os(Windows)
        for key in environment.keys where key != "PATH" && key.caseInsensitiveCompare("PATH") == .orderedSame {
            environment.removeValue(forKey: key)
        }
        #endif
        environment["PATH"] = value
    }

    #if os(Windows)
    static func executableExtensions(environment: [String: String] = ProcessInfo.processInfo.environment) -> [String] {
        let raw = environment.first { $0.key.caseInsensitiveCompare("PATHEXT") == .orderedSame }?.value
            ?? ".COM;.EXE;.BAT;.CMD"
        let extensions = raw.split(separator: ";")
            .map { $0.trimmingCharacters(in: .whitespaces).lowercased() }
            .filter { $0.hasPrefix(".") }
        return extensions.isEmpty ? [".com", ".exe", ".bat", ".cmd"] : extensions
    }
    #endif

    /// Candidate file names for `binary` in one directory, in launch-preference order.
    public static func executableCandidates(for binary: String, in directory: String) -> [String] {
        let trimmed = directory.hasSuffix("/") || directory.hasSuffix("\\") ? String(directory.dropLast()) : directory
        #if os(Windows)
        let base = "\(trimmed)\\\(binary)"
        let lowered = binary.lowercased()
        let extensions = self.executableExtensions()
        if extensions.contains(where: { lowered.hasSuffix($0) }) {
            return [base]
        }
        return extensions.map { base + $0 }
        #else
        return ["\(trimmed)/\(binary)"]
        #endif
    }

    public static func isLaunchableFile(atPath path: String, fileManager: FileManager = .default) -> Bool {
        #if os(Windows)
        var isDirectory: ObjCBool = false
        guard fileManager.fileExists(atPath: path, isDirectory: &isDirectory), !isDirectory.boolValue else {
            return false
        }
        let lowered = path.lowercased()
        return self.executableExtensions().contains { lowered.hasSuffix($0) }
        #else
        return fileManager.isExecutableFile(atPath: path)
        #endif
    }

    public static func findExecutable(
        _ binary: String,
        inPATH path: String,
        fileManager: FileManager = .default) -> String?
    {
        for directory in self.split(path) where !directory.isEmpty {
            for candidate in self.executableCandidates(for: binary, in: directory)
                where self.isLaunchableFile(atPath: candidate, fileManager: fileManager)
            {
                return candidate
            }
        }
        return nil
    }
}
