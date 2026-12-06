#if os(Windows)
import Crypto
import Foundation
import WinSDK

/// Cursor for Windows stores `cursorAuth/accessToken` in an Electron safeStorage envelope: AES-256-GCM with a
/// profile key from `Local State` that DPAPI binds to the current Windows user. Decoding stays in memory.
enum CursorWindowsSafeStorage {
    private static let envelopeFamily = "cursor-safe-storage:"
    private static let envelopePrefix = "cursor-safe-storage:v1:"
    private static let versionTag = Data("v10".utf8)
    private static let dpapiTag = Data("DPAPI".utf8)
    private static let nonceLength = 12
    private static let tagLength = 16
    private static let keyLength = 32
    private static let maxLocalStateBytes = 4 * 1024 * 1024
    private static let decodeFailure = CursorStatusProbeError.parseFailed(
        "Cursor's encrypted login could not be read. Open Cursor and sign in again.")

    /// Returns `stored` unchanged when it is already a plain JWT (older Cursor builds).
    static func decodeIfNeeded(_ stored: String, databasePath: String) throws -> String {
        guard stored.hasPrefix(self.envelopeFamily) else { return stored }
        guard stored.hasPrefix(self.envelopePrefix) else {
            throw CursorStatusProbeError.parseFailed("Cursor's login uses an unsupported encryption version.")
        }
        let encoded = String(stored.dropFirst(self.envelopePrefix.count))
        guard let encrypted = Data(base64Encoded: encoded),
              encrypted.count > self.versionTag.count + self.nonceLength + self.tagLength,
              encrypted.prefix(self.versionTag.count) == self.versionTag
        else { throw self.decodeFailure }

        let key = try self.profileKey(localStatePath: self.localStatePath(databasePath: databasePath))
        let nonceStart = self.versionTag.count
        let cipherStart = nonceStart + self.nonceLength
        let tagStart = encrypted.count - self.tagLength
        do {
            let box = try AES.GCM.SealedBox(
                nonce: AES.GCM.Nonce(data: encrypted[nonceStart..<cipherStart]),
                ciphertext: encrypted[cipherStart..<tagStart],
                tag: encrypted[tagStart...])
            let plaintext = try AES.GCM.open(box, using: SymmetricKey(data: key))
            guard let token = String(data: plaintext, encoding: .utf8),
                  !token.isEmpty,
                  !token.contains(where: \.isWhitespace)
            else { throw self.decodeFailure }
            return token
        } catch let error as CursorStatusProbeError {
            throw error
        } catch {
            throw self.decodeFailure
        }
    }

    /// `<profile>\User\globalStorage\state.vscdb` → `<profile>\Local State`.
    static func localStatePath(databasePath: String) -> String {
        URL(fileURLWithPath: databasePath)
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .deletingLastPathComponent()
            .appendingPathComponent("Local State")
            .path
    }

    private static func profileKey(localStatePath: String) throws -> Data {
        guard let attributes = try? FileManager.default.attributesOfItem(atPath: localStatePath),
              let size = (attributes[.size] as? NSNumber)?.intValue,
              size > 0, size <= self.maxLocalStateBytes,
              let data = FileManager.default.contents(atPath: localStatePath),
              let root = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let osCrypt = root["os_crypt"] as? [String: Any],
              let encodedKey = osCrypt["encrypted_key"] as? String,
              let wrapped = Data(base64Encoded: encodedKey),
              wrapped.count > self.dpapiTag.count,
              wrapped.prefix(self.dpapiTag.count) == self.dpapiTag
        else { throw self.decodeFailure }
        let key = try self.unprotect(wrapped.dropFirst(self.dpapiTag.count))
        guard key.count == self.keyLength else { throw self.decodeFailure }
        return key
    }

    private static func unprotect(_ protected: Data) throws -> Data {
        var bytes = [UInt8](protected)
        return try bytes.withUnsafeMutableBufferPointer { buffer in
            var input = DATA_BLOB(cbData: DWORD(buffer.count), pbData: buffer.baseAddress)
            var output = DATA_BLOB()
            // CRYPTPROTECT_UI_FORBIDDEN: never show a credential prompt.
            guard CryptUnprotectData(&input, nil, nil, nil, nil, DWORD(0x1), &output),
                  let pointer = output.pbData
            else { throw self.decodeFailure }
            defer {
                memset(pointer, 0, Int(output.cbData))
                LocalFree(pointer)
            }
            return Data(bytes: pointer, count: Int(output.cbData))
        }
    }
}
#endif
