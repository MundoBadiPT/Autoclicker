import AppKit
import Carbon.HIToolbox

/// A key with ⌘, ⌥, ⌃ or ⇧.
struct Hotkey: Codable, Equatable {
    var key: Int
    var mods: UInt64 = 0         // CGEventFlags
    var name: String

    static func f(_ n: Int) -> Hotkey { Hotkey(key: Keys.function[n - 1], name: "F\(n)") }
    var text: String { Keys.symbols(mods) + name }

    var carbonMods: UInt32 {
        let f = CGEventFlags(rawValue: mods)
        var m = 0
        if f.contains(.maskCommand) { m |= cmdKey }
        if f.contains(.maskAlternate) { m |= optionKey }
        if f.contains(.maskControl) { m |= controlKey }
        if f.contains(.maskShift) { m |= shiftKey }
        return UInt32(m)
    }
}

enum Keys {
    static let function = [kVK_F1, kVK_F2, kVK_F3, kVK_F4, kVK_F5, kVK_F6, kVK_F7, kVK_F8, kVK_F9, kVK_F10, kVK_F11, kVK_F12]
    static let known: CGEventFlags = [.maskCommand, .maskAlternate, .maskControl, .maskShift]

    private static let special: [Int: String] = {
        var d = [kVK_Return: "Return", kVK_Tab: "Tab", kVK_Space: "Space", kVK_Delete: "Delete", kVK_Escape: "Esc",
                 kVK_ForwardDelete: "Forward Delete", kVK_Home: "Home", kVK_End: "End", kVK_PageUp: "Page Up", kVK_PageDown: "Page Down",
                 kVK_LeftArrow: "←", kVK_RightArrow: "→", kVK_UpArrow: "↑", kVK_DownArrow: "↓", kVK_ANSI_KeypadEnter: "Enter",
                 kVK_Command: "⌘", kVK_RightCommand: "right ⌘", kVK_Option: "⌥", kVK_RightOption: "right ⌥",
                 kVK_Control: "⌃", kVK_RightControl: "right ⌃", kVK_Shift: "⇧", kVK_RightShift: "right ⇧"]
        for (i, k) in function.enumerated() { d[k] = "F\(i + 1)" }
        return d
    }()

    private static let modKeys: [Int: CGEventFlags] = [
        kVK_Command: .maskCommand, kVK_RightCommand: .maskCommand, kVK_Option: .maskAlternate, kVK_RightOption: .maskAlternate,
        kVK_Control: .maskControl, kVK_RightControl: .maskControl, kVK_Shift: .maskShift, kVK_RightShift: .maskShift]

    static func flag(of key: Int) -> CGEventFlags? { modKeys[key] }

    /// The arrow and function keys carry this flag when they're really pressed, and some games look at it.
    static func extraFlags(_ key: Int) -> CGEventFlags {
        let arrows = [kVK_LeftArrow, kVK_RightArrow, kVK_UpArrow, kVK_DownArrow]
        if arrows.contains(key) { return [.maskSecondaryFn, .maskNumericPad] }
        return function.contains(key) || [kVK_Home, kVK_End, kVK_PageUp, kVK_PageDown, kVK_ForwardDelete].contains(key) ? .maskSecondaryFn : []
    }

    static func symbols(_ mods: UInt64) -> String {
        let f = CGEventFlags(rawValue: mods)
        return (f.contains(.maskControl) ? "⌃" : "") + (f.contains(.maskAlternate) ? "⌥" : "") + (f.contains(.maskShift) ? "⇧" : "")
            + (f.contains(.maskCommand) ? "⌘" : "")
    }

    static func name(_ key: Int, _ typed: String?) -> String {
        if let s = special[key] { return s }
        if let t = typed?.trimmingCharacters(in: .whitespacesAndNewlines.union(.controlCharacters)), !t.isEmpty { return t.uppercased() }
        return "Key \(key)"
    }

    static func mods(_ e: NSEvent) -> UInt64 {
        var f = CGEventFlags()
        if e.modifierFlags.contains(.command) { f.insert(.maskCommand) }
        if e.modifierFlags.contains(.option) { f.insert(.maskAlternate) }
        if e.modifierFlags.contains(.control) { f.insert(.maskControl) }
        if e.modifierFlags.contains(.shift) { f.insert(.maskShift) }
        return f.rawValue
    }
}

/// Keys that work while another app is in front. macOS needs no permission for these.
final class Hotkeys {
    var pressed: (Int) -> Void = { _ in }
    private var refs: [EventHotKeyRef] = []
    private var handler: EventHandlerRef?

    init() {
        var spec = EventTypeSpec(eventClass: OSType(kEventClassKeyboard), eventKind: UInt32(kEventHotKeyPressed))
        InstallEventHandler(GetApplicationEventTarget(), { _, event, me in
            var id = EventHotKeyID()
            GetEventParameter(event, EventParamName(kEventParamDirectObject), EventParamType(typeEventHotKeyID), nil,
                              MemoryLayout<EventHotKeyID>.size, nil, &id)
            let keys = Unmanaged<Hotkeys>.fromOpaque(me!).takeUnretainedValue()
            DispatchQueue.main.async { keys.pressed(Int(id.id)) }
            return noErr
        }, 1, &spec, Unmanaged.passUnretained(self).toOpaque(), &handler)
    }

    /// Returns the places in the list of keys another app already has.
    @discardableResult
    func use(_ keys: [Hotkey]) -> [Int] {
        refs.forEach { UnregisterEventHotKey($0) }
        refs = []
        var taken: [Int] = []
        for (i, k) in keys.enumerated() {
            var ref: EventHotKeyRef?
            let id = EventHotKeyID(signature: 0x4155_544F, id: UInt32(i))   // "AUTO"
            if RegisterEventHotKey(UInt32(k.key), k.carbonMods, id, GetApplicationEventTarget(), 0, &ref) == noErr, let ref { refs.append(ref) }
            else { taken.append(i) }
        }
        return taken
    }
}
