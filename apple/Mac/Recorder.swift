import AppKit

/// Listens to the mouse and the keys while you play something, for a macro. It leaves Autoclicker's own windows out.
///
/// It hears events before the app in front gets them. A monitor of NSEvent comes later, and there macOS keeps some keys back
/// (those with accents, like A and S, while it waits to show the accent menu). It's only used when macOS refuses the first way.
final class Recorder {
    private var tap: CFMachPort?
    private var loop: CFRunLoopSource?
    private var monitor: Any?
    /// Is this spot on one of our own windows?
    var isOurs: (CGPoint) -> Bool = { _ in false }
    private var events: [RawEvent] = []
    private var heldMods: Set<Int> = []
    /// Keys to leave out (the ones that start and stop things).
    var skip: [Hotkey] = []

    var isOn: Bool { tap != nil || monitor != nil }
    var count: Int { events.count }

    func start() {
        events = []
        heldMods = []
        let what: NSEvent.EventTypeMask = [.leftMouseDown, .leftMouseUp, .rightMouseDown, .rightMouseUp, .otherMouseDown, .otherMouseUp,
                                           .scrollWheel, .keyDown, .keyUp, .flagsChanged]
        tap = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly, eventsOfInterest: CGEventMask(what.rawValue), callback: { _, type, event, me in
            let r = Unmanaged<Recorder>.fromOpaque(me!).takeUnretainedValue()
            if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput { if let t = r.tap { CGEvent.tapEnable(tap: t, enable: true) } }
            else if let e = NSEvent(cgEvent: event) { r.heardAnywhere(e, event.location) }
            return Unmanaged.passUnretained(event)
        }, userInfo: Unmanaged.passUnretained(self).toOpaque())
        if let tap {
            loop = CFMachPortCreateRunLoopSource(nil, tap, 0)
            CFRunLoopAddSource(CFRunLoopGetMain(), loop, .commonModes)
            CGEvent.tapEnable(tap: tap, enable: true)
        } else {
            monitor = NSEvent.addGlobalMonitorForEvents(matching: what) { [weak self] in self?.heard($0) }
        }
    }

    private func heardAnywhere(_ e: NSEvent, _ p: CGPoint) {
        let isKey = [.keyDown, .keyUp, .flagsChanged].contains(e.type)
        // A release belongs to its press, wherever it happens.
        let isUp = [.leftMouseUp, .rightMouseUp, .otherMouseUp, .keyUp].contains(e.type)
        if isUp ? !pressed : (isKey ? NSApp.isActive : isOurs(p)) { return }
        heard(e)
    }

    /// Something that was heard going down isn't up again yet.
    private var pressed: Bool {
        events.reduce(0) { n, e in
            switch e.what {
            case .down, .keyDown: return n + 1
            case .up, .keyUp: return n - 1
            default: return n
            }
        } > 0
    }

    func stop() -> [Step] {
        if let tap { CGEvent.tapEnable(tap: tap, enable: false); CFMachPortInvalidate(tap) }
        if let loop { CFRunLoopRemoveSource(CFRunLoopGetMain(), loop, .commonModes) }
        tap = nil
        loop = nil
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
