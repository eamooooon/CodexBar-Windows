#if os(Windows)
import Foundation

// Windows Foundation does not expose the CoreFoundation module. Callers only use these to tell JSON
// booleans apart from numbers, which NSNumber reports through its Objective-C type encoding.
typealias CFTypeID = UInt

private let windowsBooleanTypeID: CFTypeID = 1
private let windowsNumberTypeID: CFTypeID = 2

func CFBooleanGetTypeID() -> CFTypeID {
    windowsBooleanTypeID
}

func CFGetTypeID(_ number: NSNumber) -> CFTypeID {
    String(cString: number.objCType) == "c" ? windowsBooleanTypeID : windowsNumberTypeID
}
#endif
