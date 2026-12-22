import AppKit

/// Hears mouse and key events of the whole Mac, on the main thread, without changing them. macOS allows it with the same switch as clicking.
final class Listener {
    private var port: CFMachPort?
    private var loop: CFRunLoopSource?
    private var heard: (CGEventType, CGEvent) -> Void = { _, _ in }

    /// False: macOS refused.
    func start(_ what: NSEvent.EventTypeMask, _ heard: @escaping (CGEventType, CGEvent) -> Void) -> Bool {
        stop()
        self.heard = heard
        port = CGEvent.tapCreate(tap: .cgSessionEventTap, place: .headInsertEventTap, options: .listenOnly, eventsOfInterest: CGEventMask(what.rawValue), callback: { _, type, event, me in
            let l = Unmanaged<Listener>.fromOpaque(me!).takeUnretainedValue()
            if type == .tapDisabledByTimeout || type == .tapDisabledByUserInput { if let p = l.port { CGEvent.tapEnable(tap: p, enable: true) } }
            else { l.heard(type, event) }
            return Unmanaged.passUnretained(event)
        }, userInfo: Unmanaged.passUnretained(self).toOpaque())
        guard let port else { return false }
        loop = CFMachPortCreateRunLoopSource(nil, port, 0)
        CFRunLoopAddSource(CFRunLoopGetMain(), loop, .commonModes)
        CGEvent.tapEnable(tap: port, enable: true)
        return true
    }

    func stop() {
        if let port { CGEvent.tapEnable(tap: port, enable: false); CFMachPortInvalidate(port) }
        if let loop { CFRunLoopRemoveSource(CFRunLoopGetMain(), loop, .commonModes) }
        port = nil
        loop = nil
    }
}

/// The emergency stop: did the person push the mouse into the top left corner of the main screen?
///
/// Clicks on a fixed spot pull the mouse back many times a second, so where it is says little. This follows how the person's hand
/// moves, and leaves our own events out.
final class CornerWatch {
    private let listener = Listener()
    private var hand = CGPoint.zero
    private var pushed = false

    func start() {
        hand = Hands.mouse
        pushed = false
        let me = Int64(ProcessInfo.processInfo.processIdentifier)
        _ = listener.start([.mouseMoved, .leftMouseDragged, .rightMouseDragged, .otherMouseDragged]) { [weak self] _, e in
            guard let self, e.getIntegerValueField(.eventSourceUnixProcessID) != me else { return }
            let screen = CGDisplayBounds(CGMainDisplayID())
            hand.x = min(max(hand.x + CGFloat(e.getDoubleValueField(.mouseEventDeltaX)), 0), screen.maxX)
            hand.y = min(max(hand.y + CGFloat(e.getDoubleValueField(.mouseEventDeltaY)), 0), screen.maxY)
            if hand.x <= 1 && hand.y <= 1 { pushed = true }
        }
    }

    func stop() { listener.stop() }

    var isHit: Bool {
        let m = Hands.mouse
        return pushed || (abs(m.x) <= 2 && abs(m.y) <= 2)
    }
}
