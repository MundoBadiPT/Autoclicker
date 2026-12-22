import AppKit

/// Listens to the mouse and the keys while you play something, for a macro. It hears other apps only, not Autoclicker's own windows.
final class Recorder {
    private var monitor: Any?
    private var events: [RawEvent] = []
    private var heldMods: Set<Int> = []
    /// Keys to leave out (the ones that start and stop things).
    var skip: [Hotkey] = []

    var isOn: Bool { monitor != nil }
    var count: Int { events.count }

    func start() {
        events = []
        heldMods = []
        let what: NSEvent.EventTypeMask = [.leftMouseDown, .leftMouseUp, .rightMouseDown, .rightMouseUp, .otherMouseDown, .otherMouseUp,
                                           .scrollWheel, .keyDown, .keyUp, .flagsChanged]
        monitor = NSEvent.addGlobalMonitorForEvents(matching: what) { [weak self] in self?.heard($0) }
    }

    func stop() -> [Step] {
        if let monitor { NSEvent.removeMonitor(monitor) }
        monitor = nil
        return Tidy.steps(events)
    }

    private func heard(_ e: NSEvent) {
        let p = e.cgEvent?.location ?? Hands.mouse
        func add(_ w: RawEvent.What) { events.append(RawEvent(at: e.timestamp * 1000, x: p.x.rounded(), y: p.y.rounded(), what: w)) }
        let code = [.keyDown, .keyUp, .flagsChanged].contains(e.type) ? Int(e.keyCode) : 0
        if skip.contains(where: { $0.key == code && $0.mods == Keys.mods(e) }), e.type == .keyDown || e.type == .keyUp { return }
        switch e.type {
        case .leftMouseDown: add(.down(.left))
        case .leftMouseUp: add(.up(.left))
        case .rightMouseDown: add(.down(.right))
        case .rightMouseUp: add(.up(.right))
        case .otherMouseDown: add(.down(.middle))
        case .otherMouseUp: add(.up(.middle))
        case .scrollWheel:
            let k = e.hasPreciseScrollingDeltas ? 1.0 : 10.0
            if e.scrollingDeltaX != 0 || e.scrollingDeltaY != 0 { add(.scroll(dx: e.scrollingDeltaX * k, dy: e.scrollingDeltaY * k)) }
        case .keyDown:
            if !e.isARepeat { add(.keyDown(code, Keys.name(code, e.charactersIgnoringModifiers), mods: Keys.mods(e))) }
        case .keyUp: add(.keyUp(code, Keys.name(code, e.charactersIgnoringModifiers)))
        case .flagsChanged:
            guard let flag = Keys.flag(of: code) else { return }
            if heldMods.remove(code) != nil { add(.modUp(code, Keys.name(code, nil), mask: flag.rawValue)) }
            else { heldMods.insert(code); add(.modDown(code, Keys.name(code, nil), mask: flag.rawValue)) }
        default: break
        }
    }
}
