import AppKit

/// Moves the mouse and presses buttons and keys, for whatever app is under them. Used by one thread at a time.
final class Hands {
    /// Is this spot on one of our own windows? Clicks there would press our own buttons.
    var isOurs: (CGPoint) -> Bool = { _ in false }

    private let source = CGEventSource(stateID: .hidSystemState)
    private var buttons: [ClickSettings.Button: CGPoint] = [:]   // held down right now
    private var keys: [Int] = []

    init() {
        // Without this, macOS ignores the real mouse for a moment after each click we make.
        source?.localEventsSuppressionInterval = 0
    }

    static var mouse: CGPoint { CGEvent(source: nil)?.location ?? .zero }

    private func types(_ b: ClickSettings.Button) -> (down: CGEventType, up: CGEventType, drag: CGEventType, button: CGMouseButton) {
        switch b {
        case .left: return (.leftMouseDown, .leftMouseUp, .leftMouseDragged, .left)
        case .right: return (.rightMouseDown, .rightMouseUp, .rightMouseDragged, .right)
        case .middle: return (.otherMouseDown, .otherMouseUp, .otherMouseDragged, .center)
        }
    }

    private var flags: CGEventFlags { keys.reduce(into: CGEventFlags()) { if let f = Keys.flag(of: $1) { $0.insert(f) } } }

    private func mouse(_ type: CGEventType, _ p: CGPoint, _ b: CGMouseButton, click: Int = 1) {
        guard let e = CGEvent(mouseEventSource: source, mouseType: type, mouseCursorPosition: p, mouseButton: b) else { return }
        e.setIntegerValueField(.mouseEventClickState, value: Int64(click))
        e.flags = flags
        e.post(tap: .cghidEventTap)
    }

    func move(_ p: CGPoint) {
        if let held = buttons.keys.first {
            buttons[held] = p
            mouse(types(held).drag, p, types(held).button)
        } else { mouse(.mouseMoved, p, .left) }
    }

    func down(_ b: ClickSettings.Button, _ p: CGPoint, click: Int = 1) {
        buttons[b] = p
        mouse(types(b).down, p, types(b).button, click: click)
    }

    func up(_ b: ClickSettings.Button, _ p: CGPoint, click: Int = 1) {
        buttons[b] = nil
        mouse(types(b).up, p, types(b).button, click: click)
    }

    func scroll(dx: Double, dy: Double) {
        CGEvent(scrollWheelEvent2Source: source, units: .pixel, wheelCount: 2, wheel1: Int32(dy), wheel2: Int32(dx), wheel3: 0)?.post(tap: .cghidEventTap)
    }

    func key(_ code: Int, down: Bool, mods: UInt64 = 0) {
        if down { if !keys.contains(code) { keys.append(code) } } else { keys.removeAll { $0 == code } }
        guard let e = CGEvent(keyboardEventSource: source, virtualKey: CGKeyCode(code), keyDown: down) else { return }
        e.flags = flags.union(CGEventFlags(rawValue: mods)).union(Keys.extraFlags(code))
        e.post(tap: .cghidEventTap)
    }

    func type(_ c: Character) {
        let units = Array(String(c).utf16)
        for down in [true, false] {
            guard let e = CGEvent(keyboardEventSource: source, virtualKey: 0, keyDown: down) else { return }
            e.keyboardSetUnicodeString(stringLength: units.count, unicodeString: units)
            e.flags = []
            e.post(tap: .cghidEventTap)
        }
    }

    /// Lets go of everything. Nothing may stay pressed after a run.
    func releaseAll() {
        for (b, p) in buttons { up(b, p) }
        for k in keys.reversed() { key(k, down: false) }
    }
}
