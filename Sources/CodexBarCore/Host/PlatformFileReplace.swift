import Foundation
#if canImport(Darwin)
import Darwin
#elseif canImport(Glibc)
import Glibc
#elseif canImport(Musl)
import Musl
#elseif os(Windows)
import WinSDK
#endif

/// Atomically publishes `source` over `destination`. POSIX `rename(2)` replaces an existing file; the Windows CRT
/// `rename` refuses to, so Windows uses `MoveFileExW(MOVEFILE_REPLACE_EXISTING)`. Returns 0 on success like rename.
public func replaceFileAtomically(_ source: String, _ destination: String) -> Int32 {
    #if os(Windows)
    let flags = DWORD(MOVEFILE_REPLACE_EXISTING) | DWORD(MOVEFILE_WRITE_THROUGH)
    let moved = source.withCString(encodedAs: UTF16.self) { src in
        destination.withCString(encodedAs: UTF16.self) { dst in
            MoveFileExW(src, dst, flags)
        }
    }
    if moved {
        return 0
    }
    _set_errno(EACCES)
    return -1
    #else
    return rename(source, destination)
    #endif
}
