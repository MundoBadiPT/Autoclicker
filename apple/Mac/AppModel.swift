import AppKit
import SwiftUI

struct MacSettings: Codable, Equatable {
    enum Tab: Int, Codable, CaseIterable { case click, sequence, macro, settings }

    var tab = Tab.click
    var click = ClickSettings()
    var sequences = [Sequence()]
    var sequence = 0
    var macros = [Macro()]
    var macro = 0
    var theme = 0
    var startDelay = 3           // seconds, when a run starts from the button (a hotkey starts at once)
    var startKey = Hotkey.f(6), spotKey = Hotkey.f(7), addKey = Hotkey.f(8), pauseKey = Hotkey.f(9)
    var corner = true            // the mouse in the top left corner stops everything
    var onTop = false
    var total = 0
    var checkUpdates = true
    var lastCheck = 0.0
}

/// Everything the window shows, and what its buttons do. Main thread only.
final class AppModel: ObservableObject {
    @Published var set: MacSettings { didSet { if set != oldValue { changed(oldValue) } } }
    @Published private(set) var allowed = Permission.isOn
    @Published private(set) var recording = false
    @Published private(set) var recorded = 0
    @Published var message = ""                       // what just happened, or why nothing did
    @Published private(set) var takenKeys: [Int] = []  // hotkeys another app has
    @Published var newVersion: Updates.Release?
    @Published var editing: UUID?                     // the open spot or step
    @Published private(set) var showsMarkers = false

    let runner = Runner()
    private let hands = Hands()
    private let hotkeys = Hotkeys()
    private let recorder = Recorder()
    private let picker = PlacePicker()
    private let markers = Markers()
    private var saving: DispatchWorkItem?
    private var watch: Timer?
    private let frames = Frames()

    weak var window: NSWindow?

    init() {
        var s = Saved.read(MacSettings())
        if s.sequences.isEmpty { s.sequences = [Sequence()] }
        if s.macros.isEmpty { s.macros = [Macro()] }
        s.sequence = min(max(s.sequence, 0), s.sequences.count - 1)
        s.macro = min(max(s.macro, 0), s.macros.count - 1)
        set = s

        hands.isOurs = { [frames] in frames.contains($0) }
        recorder.isOurs = hands.isOurs
        hotkeys.pressed = { [weak self] in self?.hotkey($0) }
        useHotkeys()
        runner.tick = { [weak self] in self?.duringRun() }
        runner.ended = { [weak self] in self?.runEnded() }
        // The permission is given in System Settings: there's no message when it changes, so it's looked up now and then.
        watch = Timer.scheduledTimer(withTimeInterval: 1.5, repeats: true) { [weak self] _ in self?.look() }
    }

    var pal: Pal { Pal.get(set.theme) }
    var sequence: Sequence {
        get { set.sequences[min(set.sequence, set.sequences.count - 1)] }
        set { set.sequences[min(set.sequence, set.sequences.count - 1)] = newValue }
    }
    var macro: Macro {
        get { set.macros[min(set.macro, set.macros.count - 1)] }
        set { set.macros[min(set.macro, set.macros.count - 1)] = newValue }
    }

    private func changed(_ old: MacSettings) {
        if set.startKey != old.startKey || set.pauseKey != old.pauseKey || set.spotKey != old.spotKey || set.addKey != old.addKey { useHotkeys() }
        if set.onTop != old.onTop { window?.level = set.onTop ? .floating : .normal }
        if showsMarkers { drawMarkers() }
        saving?.cancel()
        let later = DispatchWorkItem { [weak self] in self?.save() }
        saving = later
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5, execute: later)
    }

    func save() {
        saving?.cancel()
        Saved.write(set)
    }

    private func look() {
        let on = Permission.isOn
        if on != allowed { allowed = on; if on { message = "All set. Autoclicker can click for you now." } }
        if recording { recorded = recorder.count; frames.update() }
    }

    // MARK: Hotkeys

    private func useHotkeys() {
        takenKeys = hotkeys.use([set.startKey, set.pauseKey, set.spotKey, set.addKey])
        recorder.skip = [set.startKey, set.pauseKey, set.spotKey, set.addKey]
    }

    /// While a new hotkey is typed in, the old ones must not start anything.
    func hotkeysOff(_ off: Bool) { if off { hotkeys.use([]) } else { useHotkeys() } }

    private func hotkey(_ i: Int) {
        let p = Hands.mouse
        switch i {
        case 0: startOrStop(atOnce: true)
        case 1: runner.togglePause()
        case 2:
            guard runner.isIdle else { return }
            set.click.spot = Point(x: p.x.rounded(), y: p.y.rounded())
            set.click.place = .spot
            message = "Spot set to \(Int(p.x)), \(Int(p.y))"
        case 3:
            guard runner.isIdle else { return }
            if set.tab == .macro && !recording {
                var s = Step(.click)
                s.x = p.x.rounded(); s.y = p.y.rounded()
                macro.steps.append(s)
                message = "Added a click at \(Int(p.x)), \(Int(p.y)) to \(macro.name)"
            } else {
                sequence.spots.append(Spot(x: p.x.rounded(), y: p.y.rounded()))
                message = "Added spot \(sequence.spots.count) to \(sequence.name)"
            }
        default: break
        }
    }

    // MARK: Runs

    /// Why it can't start, or nil.
    var problem: String? {
        if !allowed { return "macOS has to allow clicks first: see the yellow box." }
        switch set.tab {
        case .click, .settings:
            if set.click.place == .spot && set.click.spot == nil { return "Pick a spot first." }
            if set.click.place == .area && set.click.area == nil { return "Pick an area first." }
        case .sequence: if !sequence.spots.contains(where: { !$0.off }) { return "Add a spot first: point at it and press \(set.addKey.text)." }
        case .macro: if !macro.steps.contains(where: { !$0.off }) { return "Record something first, or add a step." }
        }
        return nil
    }

    func startOrStop(atOnce: Bool = false) {
        if recording { record(); return }
        if !runner.isIdle { runner.stop(); return }
        if picker.isOpen { return }
        if let problem { message = problem; NSSound.beep(); return }
        message = ""
        setMarkers(false)
        save()
        runner.start(in: atOnce ? 0 : set.startDelay) { [self] in
            frames.update()
            let hands = hands
            switch set.tab {
            case .click, .settings:
                let plan = ClickPlan(set.click)
                return { Player.play(plan, $0, hands) }
            case .sequence:
                let plan = SequencePlan(sequence)
                return { Player.play(plan, $0, hands) }
            case .macro:
                let m = macro
                return { Player.play(m, $0, hands) }
            }
        }
    }

    private func duringRun() {
        frames.update()
        if set.corner, let screen = NSScreen.screens.first {
            let m = NSEvent.mouseLocation
            if m.x <= screen.frame.minX + 2 && m.y >= screen.frame.maxY - 2 { runner.stop("Emergency stop: the mouse was in the top left corner") }
        }
    }

    private func runEnded() {
        set.total += runner.count
        message = ""
    }

    // MARK: Recording

    func record() {
        if recording {
            let steps = recorder.stop()
            recording = false
            if steps.isEmpty { message = "Nothing was recorded." }
            else {
                macro.steps += steps
                message = "Recorded \(steps.count) steps"
            }
            NSApp.activate(ignoringOtherApps: true)
            window?.makeKeyAndOrderFront(nil)
            return
        }
        guard allowed else { message = "macOS has to allow Autoclicker first: see the yellow box."; NSSound.beep(); return }
        guard runner.isIdle else { return }
        setMarkers(false)
        frames.update()
        recorder.start()
        recorded = 0
        recording = true
        message = ""
    }

    // MARK: Picking places

    private func pick(_ what: PlacePicker.What, _ then: @escaping (Area) -> Void) {
        guard runner.isIdle, !recording else { return }
        setMarkers(false)
        window?.orderOut(nil)
        picker.open(what, pal: pal) { [weak self] picked in
            if let picked { then(picked) }
            NSApp.activate(ignoringOtherApps: true)
            self?.window?.makeKeyAndOrderFront(nil)
        }
    }

    func pickSpot(_ then: @escaping (Point) -> Void) { pick(.spot) { then(Point(x: $0.x, y: $0.y)) } }
    func pickArea(_ then: @escaping (Area) -> Void) { pick(.area) { then($0) } }
    /// Where a drag begins and ends.
    func pickLine(_ then: @escaping (Point, Point) -> Void) {
        pick(.line) { then(Point(x: $0.x, y: $0.y), Point(x: $0.x + $0.w, y: $0.y + $0.h)) }
    }

    func setMarkers(_ on: Bool) {
        showsMarkers = on
        if on { drawMarkers() } else { markers.hide() }
    }

    private func drawMarkers() {
        var list: [Markers.Mark] = []
        switch set.tab {
        case .click, .settings:
            if set.click.place == .area, let a = set.click.area { list = [.init(text: "", x: a.x, y: a.y, w: a.w, h: a.h)] }
            else if let s = set.click.spot { list = [.init(text: "1", x: s.x, y: s.y)] }
        case .sequence:
            for (i, s) in sequence.spots.enumerated() where !s.off { list.append(.init(text: "\(i + 1)", x: s.x, y: s.y)) }
        case .macro:
            for (i, s) in macro.steps.enumerated() where !s.off && s.hasSpot { list.append(.init(text: "\(i + 1)", x: s.x, y: s.y)) }
        }
        markers.show(list, pal: pal)
    }

    // MARK: Updates

    func checkForUpdate(byHand: Bool = false) {
        let now = Date().timeIntervalSince1970
        if !byHand && (!set.checkUpdates || now - set.lastCheck < 20 * 3600) { return }
        if byHand { message = "Checking…" }
        Updates.newest { [weak self] result in
            guard let self else { return }
            switch result {
            case .success(let release):
                set.lastCheck = now
                if isNewer(release.version, than: Updates.current) { newVersion = release; if byHand { message = "" } }
                else if byHand { message = "You have the newest version (\(Updates.current))." }
            case .failure: if byHand { message = "Couldn't reach GitHub. Try again later." }
            }
        }
    }
}

/// Where our own windows are, for the run's thread.
final class Frames {
    private let lock = NSLock()
    private var frames: [CGRect] = []

    func update() {
        let top = NSScreen.screens.first?.frame.maxY ?? 0
        let now = NSApp.windows.filter { $0.isVisible && !$0.ignoresMouseEvents && !($0 is PracticeWindow) }.map {
            CGRect(x: $0.frame.minX, y: top - $0.frame.maxY, width: $0.frame.width, height: $0.frame.height)
        }
        lock.lock(); frames = now; lock.unlock()
    }

    func contains(_ p: CGPoint) -> Bool {
        lock.lock()
        let maybe = frames.contains { $0.contains(p) }
        lock.unlock()
        // It's in the frame of one of our windows. Another app's window may still be on top of it there.
        return maybe && Frames.topIsOurs(p)
    }

    private static func topIsOurs(_ p: CGPoint) -> Bool {
        guard let list = CGWindowListCopyWindowInfo([.optionOnScreenOnly, .excludeDesktopElements], kCGNullWindowID) as? [[String: Any]] else { return true }
        let me = ProcessInfo.processInfo.processIdentifier
        for w in list {   // front to back
            guard let box = w[kCGWindowBounds as String] as? NSDictionary, let r = CGRect(dictionaryRepresentation: box as CFDictionary), r.contains(p),
                  (w[kCGWindowAlpha as String] as? Double ?? 1) > 0.01, let owner = w[kCGWindowOwnerPID as String] as? Int32 else { continue }
            if owner == me { return w[kCGWindowName as String] as? String != PracticeWindow.name }
            if (w[kCGWindowLayer as String] as? Int ?? 0) > 20 { continue }   // see-through layers of the system
            return false
        }
        return false
    }
}
