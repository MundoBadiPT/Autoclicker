import AppKit

private func flipped(_ p: NSPoint) -> CGPoint { CGPoint(x: p.x, y: (NSScreen.screens.first?.frame.maxY ?? 0) - p.y) }

/// A window over a whole screen.
private final class Cover: NSPanel {
    init(_ screen: NSScreen, view: NSView, clickThrough: Bool) {
        super.init(contentRect: screen.frame, styleMask: [.borderless, .nonactivatingPanel], backing: .buffered, defer: false)
        level = .screenSaver
        backgroundColor = .clear
        isOpaque = false
        hasShadow = false
        ignoresMouseEvents = clickThrough
        hidesOnDeactivate = false
        isReleasedWhenClosed = false
        collectionBehavior = [.canJoinAllSpaces, .fullScreenAuxiliary, .stationary]
        contentView = view
        setFrame(screen.frame, display: true)
    }
    override var canBecomeKey: Bool { true }
}

/// Lets you show a spot, an area or a line on the screen. Esc closes it.
final class PlacePicker {
    enum What { case spot, area, line }

    private var covers: [Cover] = []
    private var done: ((Area?) -> Void)?
    var isOpen: Bool { !covers.isEmpty }

    func open(_ what: What, pal: Pal, _ done: @escaping (Area?) -> Void) {
        close(nil)
        self.done = done
        for screen in NSScreen.screens {
            let view = PickView(what, NSColor(pal.accent), NSColor(pal.accent2)) { [weak self] in self?.close($0) }
            covers.append(Cover(screen, view: view, clickThrough: false))
        }
        NSApp.activate(ignoringOtherApps: true)
        covers.forEach { $0.orderFrontRegardless() }
        covers.first { $0.frame.contains(NSEvent.mouseLocation) }?.makeKey()
    }

    private func close(_ picked: Area?) {
        covers.forEach { $0.close() }
        covers = []
        let d = done
        done = nil
        d?(picked)
    }
}

private final class PickView: NSView {
    private let what: PlacePicker.What
    private let color, color2: NSColor
    private let picked: (Area?) -> Void
    private var mouse: NSPoint?, from: NSPoint?

    init(_ what: PlacePicker.What, _ color: NSColor, _ color2: NSColor, _ picked: @escaping (Area?) -> Void) {
        self.what = what; self.color = color; self.color2 = color2; self.picked = picked
        super.init(frame: .zero)
        setAccessibilityIdentifier("picker")
    }
    required init?(coder: NSCoder) { fatalError("not used") }

    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func updateTrackingAreas() {
        super.updateTrackingAreas()
        trackingAreas.forEach(removeTrackingArea)
        addTrackingArea(NSTrackingArea(rect: bounds, options: [.mouseMoved, .mouseEnteredAndExited, .activeAlways], owner: self))
    }
    override func resetCursorRects() { addCursorRect(bounds, cursor: .crosshair) }
    override func keyDown(with e: NSEvent) { if e.keyCode == 53 { picked(nil) } }
    override func cancelOperation(_ sender: Any?) { picked(nil) }
    override func rightMouseDown(with e: NSEvent) { picked(nil) }
    override func mouseMoved(with e: NSEvent) { mouse = convert(e.locationInWindow, from: nil); needsDisplay = true }
    override func mouseExited(with e: NSEvent) { mouse = nil; needsDisplay = true }
    override func mouseDragged(with e: NSEvent) { mouseMoved(with: e) }
    override func mouseDown(with e: NSEvent) { from = convert(e.locationInWindow, from: nil); mouse = from; needsDisplay = true }

    override func mouseUp(with e: NSEvent) {
        guard let from, let window else { return }
        let to = convert(e.locationInWindow, from: nil)
        let a = flipped(window.convertPoint(toScreen: from)), b = flipped(window.convertPoint(toScreen: to))
        self.from = nil
        switch what {
        case .spot: picked(Area(x: b.x.rounded(), y: b.y.rounded()))
        case .area:
            guard abs(a.x - b.x) > 5, abs(a.y - b.y) > 5 else { needsDisplay = true; return }
            picked(Area(x: min(a.x, b.x).rounded(), y: min(a.y, b.y).rounded(), w: abs(a.x - b.x).rounded(), h: abs(a.y - b.y).rounded()))
        case .line:
            guard hypot(a.x - b.x, a.y - b.y) > 5 else { needsDisplay = true; return }
            picked(Area(x: a.x.rounded(), y: a.y.rounded(), w: (b.x - a.x).rounded(), h: (b.y - a.y).rounded()))
        }
    }

    override func draw(_ dirty: NSRect) {
        NSColor.black.withAlphaComponent(0.28).setFill()
        bounds.fill()
        let help: String
        switch what {
        case .spot: help = "Click the spot. Esc: cancel"
        case .area: help = "Drag a box around the area. Esc: cancel"
        case .line: help = "Drag from where it begins to where it ends. Esc: cancel"
        }
        label(help, at: NSPoint(x: bounds.midX, y: bounds.maxY - 90), size: 17)
        guard let m = mouse else { return }
        color2.setStroke()
        if let from, what == .area {
            let r = NSRect(x: min(from.x, m.x), y: min(from.y, m.y), width: abs(from.x - m.x), height: abs(from.y - m.y))
            color.withAlphaComponent(0.25).setFill()
            r.fill()
            let p = NSBezierPath(rect: r)
            p.lineWidth = 2
            p.stroke()
        } else if let from, what == .line {
            let p = NSBezierPath()
            p.move(to: from); p.line(to: m)
            p.lineWidth = 3
            p.stroke()
        } else {
            let p = NSBezierPath()
            p.move(to: NSPoint(x: 0, y: m.y)); p.line(to: NSPoint(x: bounds.maxX, y: m.y))
            p.move(to: NSPoint(x: m.x, y: 0)); p.line(to: NSPoint(x: m.x, y: bounds.maxY))
            p.lineWidth = 1
            p.stroke()
        }
        if let window {
            let s = flipped(window.convertPoint(toScreen: m))
            label("\(Int(s.x)), \(Int(s.y))", at: NSPoint(x: min(m.x + 60, bounds.maxX - 60), y: max(m.y - 26, 20)), size: 13)
        }
    }

    private func label(_ s: String, at p: NSPoint, size: CGFloat) {
        let t = NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: size, weight: .semibold), .foregroundColor: NSColor.white])
        let z = t.size(), r = NSRect(x: p.x - z.width / 2 - 14, y: p.y - z.height / 2 - 7, width: z.width + 28, height: z.height + 14)
        NSColor.black.withAlphaComponent(0.75).setFill()
        NSBezierPath(roundedRect: r, xRadius: r.height / 2, yRadius: r.height / 2).fill()
        t.draw(at: NSPoint(x: r.minX + 14, y: r.minY + 7))
    }
}

/// Numbered dots where the clicks will land. Clicks go through them.
final class Markers {
    struct Mark { var text: String, x, y: Double, w = 0.0, h = 0.0 }

    private var covers: [Cover] = []

    func show(_ marks: [Mark], pal: Pal) {
        if covers.count != NSScreen.screens.count {
            hide()
            covers = NSScreen.screens.map { Cover($0, view: MarkView(), clickThrough: true) }
            covers.forEach { $0.orderFrontRegardless() }
        }
        for c in covers {
            guard let v = c.contentView as? MarkView else { continue }
            v.marks = marks
            v.color = NSColor(pal.accent)
            v.needsDisplay = true
        }
    }

    func hide() {
        covers.forEach { $0.close() }
        covers = []
    }
}

private final class MarkView: NSView {
    var marks: [Markers.Mark] = []
    var color = NSColor.systemPurple

    override func draw(_ dirty: NSRect) {
        guard let window else { return }
        let top = NSScreen.screens.first?.frame.maxY ?? 0
        for m in marks {
            let p = window.convertPoint(fromScreen: NSPoint(x: m.x, y: top - m.y))
            if m.w > 0 {
                let r = NSRect(x: p.x, y: p.y - m.h, width: m.w, height: m.h)
                color.withAlphaComponent(0.2).setFill()
                r.fill()
                color.setStroke()
                let b = NSBezierPath(rect: r)
                b.lineWidth = 2
                b.stroke()
                continue
            }
            let r = NSRect(x: p.x - 13, y: p.y - 13, width: 26, height: 26)
            color.withAlphaComponent(0.85).setFill()
            let dot = NSBezierPath(ovalIn: r)
            dot.fill()
            NSColor.white.setStroke()
            dot.lineWidth = 2
            dot.stroke()
            let t = NSAttributedString(string: m.text, attributes: [.font: NSFont.systemFont(ofSize: 12, weight: .bold), .foregroundColor: NSColor.white])
            t.draw(at: NSPoint(x: p.x - t.size().width / 2, y: p.y - t.size().height / 2))
        }
    }
}

/// A place to try your clicks. It's ours, but clicks on it count.
final class PracticeWindow: NSWindow {
    static let name = "Practice pad"

    init(_ pal: Pal) {
        super.init(contentRect: NSRect(x: 0, y: 0, width: 360, height: 300), styleMask: [.titled, .closable], backing: .buffered, defer: false)
        title = PracticeWindow.name
        isReleasedWhenClosed = false
        contentView = PracticeView(pal)
        if let s = NSScreen.main?.visibleFrame { setFrameOrigin(NSPoint(x: s.maxX - 390, y: s.minY + 40)) }
    }
}

private final class PracticeView: NSView {
    private var times: [TimeInterval] = []
    private var count = 0
    private var last: NSPoint?
    private let pal: Pal

    init(_ pal: Pal) {
        self.pal = pal
        super.init(frame: .zero)
        setAccessibilityElement(true)
        setAccessibilityRole(.staticText)
        setAccessibilityIdentifier("practice")
        setAccessibilityValue("0")
    }
    required init?(coder: NSCoder) { fatalError("not used") }

    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    override func mouseDown(with e: NSEvent) { hit(e) }
    override func rightMouseDown(with e: NSEvent) { hit(e) }
    override func otherMouseDown(with e: NSEvent) { hit(e) }

    private func hit(_ e: NSEvent) {
        count += 1
        times.append(e.timestamp)
        times.removeAll { $0 < e.timestamp - 2 }
        last = convert(e.locationInWindow, from: nil)
        setAccessibilityValue("\(count)")
        needsDisplay = true
    }

    override func draw(_ dirty: NSRect) {
        NSColor(pal.bg).setFill()
        bounds.fill()
        if let last {
            NSColor(pal.accent).withAlphaComponent(0.5).setFill()
            NSBezierPath(ovalIn: NSRect(x: last.x - 22, y: last.y - 22, width: 44, height: 44)).fill()
        }
        func line(_ s: String, _ size: CGFloat, _ color: NSColor, _ y: CGFloat) {
            let t = NSAttributedString(string: s, attributes: [.font: NSFont.systemFont(ofSize: size, weight: .semibold), .foregroundColor: color])
            t.draw(at: NSPoint(x: bounds.midX - t.size().width / 2, y: y))
        }
        line("\(count)", 64, NSColor(pal.text), 120)
        var rate = "Click here to try it"
        if times.count > 1, let a = times.first, let b = times.last, b > a { rate = String(format: "%.1f clicks per second", Double(times.count - 1) / (b - a)) }
        line(rate, 14, NSColor(pal.muted), 92)
    }
}
