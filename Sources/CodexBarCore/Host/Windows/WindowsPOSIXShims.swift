#if os(Windows)
import Foundation
import ucrt
import WinSDK

// POSIX surface used by CodexBarCore that the Windows C runtime lacks. Process-control calls map to Win32;
// PTY and posix_spawn primitives report ENOSYS so the terminal-scraping fallbacks fail like a missing CLI
// while API, OAuth and RPC sources keep working.

public typealias pid_t = Int32
public typealias mode_t = UInt16
public typealias useconds_t = UInt32

// SIGINT and SIGTERM come from the CRT's signal.h.
public let SIGHUP: Int32 = 1
public let SIGKILL: Int32 = 9

public let PATH_MAX: Int32 = 4096

public let O_CLOEXEC: Int32 = 0
public let O_NONBLOCK: Int32 = 0
public let O_NOFOLLOW: Int32 = 0

public let S_IRUSR: mode_t = 0o400
public let S_IWUSR: mode_t = 0o200
public let S_IXUSR: mode_t = 0o100
public let S_IRWXU: mode_t = 0o700

public let F_GETFL: Int32 = 3
public let F_SETFL: Int32 = 4
public let F_GETFD: Int32 = 1
public let F_SETFD: Int32 = 2
public let FD_CLOEXEC: Int32 = 1

public let LOCK_SH: Int32 = 1
public let LOCK_EX: Int32 = 2
public let LOCK_NB: Int32 = 4
public let LOCK_UN: Int32 = 8

public let AT_FDCWD: Int32 = -100
public let AT_SYMLINK_NOFOLLOW: Int32 = 0x100

public let WNOHANG: Int32 = 1

public let POSIX_SPAWN_SETPGROUP: Int32 = 0x02
public let POSIX_SPAWN_SETSIGDEF: Int32 = 0x04
public let POSIX_SPAWN_SETSIGMASK: Int32 = 0x08

private let windowsStillActive: DWORD = 259

@discardableResult
public func usleep(_ microseconds: useconds_t) -> Int32 {
    Sleep(DWORD(max(1, (UInt64(microseconds) + 999) / 1000)))
    return 0
}

public let F_DUPFD_CLOEXEC: Int32 = 1030
public let _SC_CLK_TCK: Int32 = 2
public typealias id_t = UInt32
public let P_PID: Int32 = 1
public let WEXITED: Int32 = 4
public let WNOWAIT: Int32 = 0x0100_0000

public struct siginfo_t {
    public var si_pid: pid_t = 0
    public var si_status: Int32 = 0
    public var si_code: Int32 = 0

    public init() {}
}

/// Children launched through these shims never exist, so there is nothing to wait for.
public func waitid(_ type: Int32, _ id: id_t, _ info: UnsafeMutablePointer<siginfo_t>, _ options: Int32) -> Int32 {
    _set_errno(ECHILD)
    return -1
}

public func sysconf(_ name: Int32) -> Int {
    name == _SC_CLK_TCK ? 100 : -1
}

/// Opens files in binary mode; the CRT's default text mode would rewrite line endings.
private func windowsOpenFile(_ path: UnsafePointer<CChar>, _ flags: Int32, _ mode: mode_t) -> Int32 {
    var descriptor: Int32 = -1
    let permission = (mode & S_IWUSR) != 0 ? (_S_IREAD | _S_IWRITE) : _S_IREAD
    let result = _sopen_s(&descriptor, path, flags | _O_BINARY | _O_NOINHERIT, _SH_DENYNO, permission)
    return result == 0 ? descriptor : -1
}

// The CRT's variadic `open` is unavailable in Swift; these exact-typed overloads win overload resolution.
public func open(_ path: UnsafePointer<CChar>, _ flags: Int32, _ mode: mode_t) -> Int32 {
    windowsOpenFile(path, flags, mode)
}

public func open(_ path: String, _ flags: Int32, _ mode: mode_t) -> Int32 {
    path.withCString { windowsOpenFile($0, flags, mode) }
}

public func open(_ path: UnsafePointer<CChar>, _ flags: Int32) -> Int32 {
    windowsOpenFile(path, flags, 0o600)
}

public func open(_ path: String, _ flags: Int32) -> Int32 {
    path.withCString { windowsOpenFile($0, flags, 0o600) }
}

public func read(_ descriptor: Int32, _ buffer: UnsafeMutableRawPointer?, _ count: Int) -> Int {
    Int(_read(descriptor, buffer, UInt32(clamping: count)))
}

public func write(_ descriptor: Int32, _ buffer: UnsafeRawPointer?, _ count: Int) -> Int {
    Int(_write(descriptor, buffer, UInt32(clamping: count)))
}

public func pipe(_ descriptors: UnsafeMutablePointer<Int32>) -> Int32 {
    _pipe(descriptors, 65536, _O_BINARY | _O_NOINHERIT)
}

public func mkdir(_ path: UnsafePointer<CChar>, _ mode: mode_t) -> Int32 {
    _mkdir(path)
}

public func chmod(_ path: UnsafePointer<CChar>, _ mode: mode_t) -> Int32 {
    _chmod(path, (mode & S_IWUSR) != 0 ? (_S_IREAD | _S_IWRITE) : _S_IREAD)
}

/// NTFS ACLs, not POSIX modes, protect files on Windows; the user profile is already owner-only.
public func fchmod(_ descriptor: Int32, _ mode: mode_t) -> Int32 {
    0
}

@discardableResult
public func setenv(_ name: UnsafePointer<CChar>, _ value: UnsafePointer<CChar>, _ overwrite: Int32) -> Int32 {
    if overwrite == 0, getenv(name) != nil {
        return 0
    }
    return _putenv_s(name, value) == 0 ? 0 : -1
}

@discardableResult
public func unsetenv(_ name: UnsafePointer<CChar>) -> Int32 {
    _putenv_s(name, "") == 0 ? 0 : -1
}

/// `kill(pid, 0)` probes liveness; any other signal terminates the process. Negative ids (process groups)
/// address the group leader because Windows has no POSIX process groups.
@discardableResult
public func kill(_ pid: pid_t, _ signal: Int32) -> Int32 {
    let target = pid < 0 ? -pid : pid
    guard target > 0 else { return -1 }
    let access = DWORD(PROCESS_QUERY_LIMITED_INFORMATION) | DWORD(PROCESS_TERMINATE)
    guard let handle = OpenProcess(access, false, DWORD(target)) else { return -1 }
    defer { CloseHandle(handle) }
    var exitCode: DWORD = 0
    guard GetExitCodeProcess(handle, &exitCode), exitCode == windowsStillActive else { return -1 }
    if signal == 0 {
        return 0
    }
    return TerminateProcess(handle, 128 + UINT(signal)) ? 0 : -1
}

public func setpgid(_ pid: pid_t, _ processGroup: pid_t) -> Int32 {
    -1
}

public func getpgid(_ pid: pid_t) -> pid_t {
    -1
}

public func getpgrp() -> pid_t {
    pid_t(GetCurrentProcessId())
}

public func getuid() -> UInt32 {
    0
}

public func waitpid(_ pid: pid_t, _ status: UnsafeMutablePointer<Int32>?, _ options: Int32) -> pid_t {
    -1
}

public func fcntl(_ descriptor: Int32, _ command: Int32) -> Int32 {
    0
}

public func fcntl(_ descriptor: Int32, _ command: Int32, _ value: Int32) -> Int32 {
    command == F_DUPFD_CLOEXEC ? _dup(descriptor) : 0
}

public func flock(_ descriptor: Int32, _ operation: Int32) -> Int32 {
    let rawHandle = _get_osfhandle(descriptor)
    guard rawHandle != -1, let handle = HANDLE(bitPattern: rawHandle) else { return -1 }
    var overlapped = OVERLAPPED()
    if operation & LOCK_UN != 0 {
        return UnlockFileEx(handle, 0, DWORD.max, DWORD.max, &overlapped) ? 0 : -1
    }
    var flags: DWORD = 0
    if operation & LOCK_EX != 0 {
        flags |= DWORD(LOCKFILE_EXCLUSIVE_LOCK)
    }
    if operation & LOCK_NB != 0 {
        flags |= DWORD(LOCKFILE_FAIL_IMMEDIATELY)
    }
    return LockFileEx(handle, flags, 0, DWORD.max, DWORD.max, &overlapped) ? 0 : -1
}

public func realpath(
    _ path: UnsafePointer<CChar>,
    _ resolved: UnsafeMutablePointer<CChar>?) -> UnsafeMutablePointer<CChar>?
{
    guard let resolved else { return nil }
    return _fullpath(resolved, path, Int(PATH_MAX))
}

public func fstatat(
    _ directory: Int32,
    _ path: UnsafePointer<CChar>,
    _ info: UnsafeMutablePointer<stat>,
    _ flags: Int32) -> Int32
{
    info.withMemoryRebound(to: _stat64i32.self, capacity: 1) { _stat64i32(path, $0) }
}

extension stat {
    public var st_mtimespec: timespec {
        timespec(tv_sec: time_t(self.st_mtime), tv_nsec: 0)
    }

    public var st_ctimespec: timespec {
        timespec(tv_sec: time_t(self.st_ctime), tv_nsec: 0)
    }

    public var st_mtim: timespec {
        self.st_mtimespec
    }

    public var st_ctim: timespec {
        self.st_ctimespec
    }
}

// MARK: - Unsupported terminal and spawn primitives

public struct winsize {
    public var ws_row: UInt16
    public var ws_col: UInt16
    public var ws_xpixel: UInt16
    public var ws_ypixel: UInt16

    public init(ws_row: UInt16 = 0, ws_col: UInt16 = 0, ws_xpixel: UInt16 = 0, ws_ypixel: UInt16 = 0) {
        self.ws_row = ws_row
        self.ws_col = ws_col
        self.ws_xpixel = ws_xpixel
        self.ws_ypixel = ws_ypixel
    }
}

public struct termios {
    public init() {}
}

public func openpty(
    _ primary: UnsafeMutablePointer<Int32>,
    _ secondary: UnsafeMutablePointer<Int32>,
    _ name: UnsafeMutablePointer<CChar>?,
    _ terminal: UnsafePointer<termios>?,
    _ window: UnsafePointer<winsize>?) -> Int32
{
    _set_errno(ENOSYS)
    return -1
}

public struct sigset_t {
    public init() {}
}

public func sigemptyset(_ set: UnsafeMutablePointer<sigset_t>) -> Int32 { 0 }

public func sigaddset(_ set: UnsafeMutablePointer<sigset_t>, _ signal: Int32) -> Int32 { 0 }

public func sigfillset(_ set: UnsafeMutablePointer<sigset_t>) -> Int32 { 0 }

public struct posix_spawn_file_actions_t {
    public init() {}
}

public struct posix_spawnattr_t {
    public init() {}
}

public func posix_spawn_file_actions_init(_ actions: UnsafeMutablePointer<posix_spawn_file_actions_t>) -> Int32 { 0 }

public func posix_spawn_file_actions_destroy(_ actions: UnsafeMutablePointer<posix_spawn_file_actions_t>) -> Int32 {
    0
}

public func posix_spawn_file_actions_adddup2(
    _ actions: UnsafeMutablePointer<posix_spawn_file_actions_t>,
    _ descriptor: Int32,
    _ target: Int32) -> Int32
{
    0
}

public func posix_spawn_file_actions_addclose(
    _ actions: UnsafeMutablePointer<posix_spawn_file_actions_t>,
    _ descriptor: Int32) -> Int32
{
    0
}

public func posix_spawn_file_actions_addopen(
    _ actions: UnsafeMutablePointer<posix_spawn_file_actions_t>,
    _ descriptor: Int32,
    _ path: UnsafePointer<CChar>,
    _ flags: Int32,
    _ mode: mode_t) -> Int32
{
    0
}

public func posix_spawn_file_actions_addchdir_np(
    _ actions: UnsafeMutablePointer<posix_spawn_file_actions_t>,
    _ path: UnsafePointer<CChar>) -> Int32
{
    0
}

public func posix_spawnattr_init(_ attributes: UnsafeMutablePointer<posix_spawnattr_t>) -> Int32 { 0 }

public func posix_spawnattr_destroy(_ attributes: UnsafeMutablePointer<posix_spawnattr_t>) -> Int32 { 0 }

public func posix_spawnattr_setflags(_ attributes: UnsafeMutablePointer<posix_spawnattr_t>, _ flags: Int16) -> Int32 {
    0
}

public func posix_spawnattr_setpgroup(_ attributes: UnsafeMutablePointer<posix_spawnattr_t>, _ group: pid_t) -> Int32 {
    0
}

public func posix_spawnattr_setsigmask(
    _ attributes: UnsafeMutablePointer<posix_spawnattr_t>,
    _ mask: UnsafePointer<sigset_t>) -> Int32
{
    0
}

public func posix_spawnattr_setsigdefault(
    _ attributes: UnsafeMutablePointer<posix_spawnattr_t>,
    _ signals: UnsafePointer<sigset_t>) -> Int32
{
    0
}

public func posix_spawn(
    _ pid: UnsafeMutablePointer<pid_t>,
    _ path: UnsafePointer<CChar>,
    _ actions: UnsafePointer<posix_spawn_file_actions_t>?,
    _ attributes: UnsafePointer<posix_spawnattr_t>?,
    _ arguments: UnsafePointer<UnsafeMutablePointer<CChar>?>,
    _ environment: UnsafePointer<UnsafeMutablePointer<CChar>?>?) -> Int32
{
    ENOSYS
}

public func posix_spawnp(
    _ pid: UnsafeMutablePointer<pid_t>,
    _ path: UnsafePointer<CChar>,
    _ actions: UnsafePointer<posix_spawn_file_actions_t>?,
    _ attributes: UnsafePointer<posix_spawnattr_t>?,
    _ arguments: UnsafePointer<UnsafeMutablePointer<CChar>?>,
    _ environment: UnsafePointer<UnsafeMutablePointer<CChar>?>?) -> Int32
{
    ENOSYS
}

// MARK: - Directory enumeration

public final class DIR {
    fileprivate let entries: [String]
    fileprivate var index = 0
    fileprivate let current: UnsafeMutablePointer<dirent>

    fileprivate init(entries: [String]) {
        self.entries = entries
        self.current = UnsafeMutablePointer<dirent>.allocate(capacity: 1)
        self.current.initialize(to: dirent())
    }

    deinit {
        self.current.deinitialize(count: 1)
        self.current.deallocate()
    }
}

public struct dirent {
    public var d_name: (
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar,
        CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar, CChar)

    public init() {
        self.d_name = (
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0,
            0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)
    }
}

public func opendir(_ path: UnsafePointer<CChar>) -> UnsafeMutablePointer<DIR>? {
    let directory = String(cString: path)
    guard let names = try? FileManager.default.contentsOfDirectory(atPath: directory) else { return nil }
    let pointer = UnsafeMutablePointer<DIR>.allocate(capacity: 1)
    pointer.initialize(to: DIR(entries: [".", ".."] + names))
    return pointer
}

public func readdir(_ directory: UnsafeMutablePointer<DIR>) -> UnsafeMutablePointer<dirent>? {
    let state = directory.pointee
    guard state.index < state.entries.count else { return nil }
    let name = Array(state.entries[state.index].utf8CString.prefix(255))
    state.index += 1
    state.current.pointee = dirent()
    withUnsafeMutableBytes(of: &state.current.pointee.d_name) { buffer in
        for (offset, byte) in name.enumerated() where offset < buffer.count - 1 && byte != 0 {
            buffer[offset] = UInt8(bitPattern: byte)
        }
    }
    return state.current
}

@discardableResult
public func closedir(_ directory: UnsafeMutablePointer<DIR>) -> Int32 {
    directory.deinitialize(count: 1)
    directory.deallocate()
    return 0
}
#endif
