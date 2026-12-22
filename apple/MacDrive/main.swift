import AppKit

// Drives the real Autoclicker on a real Mac desktop, like a person: it presses the hotkeys, moves the mouse, and has a window
// of its own that writes down every click and key that arrives. Used by .github/workflows/apple.yml.
//   drive <path of Autoclicker.app> <folder for pictures>

struct Hit { let at: TimeInterval, x: Double, y: Double, button: Int, clicks: Int }

final class Target: NSView {
    private let lock = NSLock()
    private var all: [Hit] = [], ups = 0, dragged = 0.0, lastX = 0.0, text = "", wheel = 0.0

    override var acceptsFirstResponder: Bool { true }
    override func acceptsFirstMouse(for event: NSEvent?) -> Bool { true }
    private func add(_ e: NSEvent) {
        let p = CGEvent(source: nil)!.location
        lock.lock(); all.append(Hit(at: e.timestamp, x: p.x, y: p.y, button: e.buttonNumber, clicks: e.clickCount)); lastX = p.x; lock.unlock()
    }
    override func mouseDown(with e: NSEvent) { add(e) }
    override func rightMouseDown(with e: NSEvent) { add(e) }
    override func mouseUp(with e: NSEvent) { lock.lock(); ups += 1; lock.unlock() }
    override func mouseDragged(with e: NSEvent) { let x = CGEvent(source: nil)!.location.x; lock.lock(); dragged += abs(x - lastX); lastX = x; lock.unlock() }
    override func scrollWheel(with e: NSEvent) { lock.lock(); wheel += e.scrollingDeltaY; lock.unlock() }
    override func keyDown(with e: NSEvent) { if !e.isARepeat { lock.lock(); text += e.characters ?? ""; lock.unlock() } }
    override func draw(_ r: NSRect) { NSColor.darkGray.setFill(); bounds.fill() }

    var hits: [Hit] { lock.lock(); defer { lock.unlock() }; return all }
    var state: (ups: Int, dragged: Double, text: String, wheel: Double) { lock.lock(); defer { lock.unlock() }; return (ups, dragged, text, wheel) }
    func clear() { lock.lock(); all = []; ups = 0; dragged = 0; text = ""; wheel = 0; lock.unlock() }
}

let appPath = CommandLine.arguments[1], pictures = CommandLine.arguments[2]
let F6 = 97, F7 = 98, F8 = 100, F9 = 101
let source = CGEventSource(stateID: .hidSystemState)
var failures: [String] = []

func pause(_ s: Double) { Thread.sleep(forTimeInterval: s) }
func key(_ k: Int, hold: Double = 0.05) {
    for down in [true, false] {
        CGEvent(keyboardEventSource: source, virtualKey: CGKeyCode(k), keyDown: down)?.post(tap: .cghidEventTap)
        pause(down ? hold : 0.05)
    }
}
func mouse(_ t: CGEventType, _ x: Double, _ y: Double) {
    CGEvent(mouseEventSource: source, mouseType: t, mouseCursorPosition: CGPoint(x: x, y: y), mouseButton: .left)?.post(tap: .cghidEventTap)
    pause(0.02)
}
func move(_ x: Double, _ y: Double) { mouse(.mouseMoved, x, y); pause(0.1) }
func photo(_ name: String) { run("/usr/sbin/screencapture", ["-x", "\(pictures)/\(name).png"]) }
@discardableResult func run(_ tool: String, _ args: [String]) -> String {
    let p = Process(), out = Pipe()
    p.executableURL = URL(fileURLWithPath: tool); p.arguments = args; p.standardOutput = out
    try? p.run()
    let d = out.fileHandleForReading.readDataToEndOfFile()
    p.waitUntilExit()
    return String(data: d, encoding: .utf8) ?? ""
}
func check(_ ok: Bool, _ what: String) {
    print((ok ? "ok      " : "FAILED  ") + what)
    if !ok { failures.append(what) }
}

var folder = ""
func open(_ settings: String) {
    run("/usr/bin/pkill", ["-x", "Autoclicker"])
    pause(1)
    folder = NSTemporaryDirectory() + "autoclicker-" + UUID().uuidString
    try! FileManager.default.createDirectory(atPath: folder, withIntermediateDirectories: true)
    try! settings.write(toFile: folder + "/data.json", atomically: true, encoding: .utf8)
    run("/usr/bin/open", ["-n", "--env", "AUTOCLICKER_DATA=" + folder, appPath])
    pause(4)
}
func saved() -> [String: Any] {
    pause(1)
    return (try? JSONSerialization.jsonObject(with: Data(contentsOf: URL(fileURLWithPath: folder + "/data.json")))) as? [String: Any] ?? [:]
}

/// Presses a button of Autoclicker by its name for tests.
func press(_ id: String) -> Bool {
    guard let app = NSRunningApplication.runningApplications(withBundleIdentifier: "com.mundobadipt.autoclicker.mac").first else { return false }
    func find(_ e: AXUIElement, _ deep: Int) -> AXUIElement? {
        var v: CFTypeRef?
        if AXUIElementCopyAttributeValue(e, "AXIdentifier" as CFString, &v) == .success, v as? String == id { return e }
        guard deep < 40, AXUIElementCopyAttributeValue(e, kAXChildrenAttribute as CFString, &v) == .success, let kids = v as? [AXUIElement] else { return nil }
        for k in kids { if let f = find(k, deep + 1) { return f } }
        return nil
    }
    guard let b = find(AXUIElementCreateApplication(app.processIdentifier), 0) else { return false }
    return AXUIElementPerformAction(b, kAXPressAction as CFString) == .success
}

func spot(_ x: Double, _ y: Double, _ more: String = "\"name\":\"\"", wait: Int = 300, when: Int = 0) -> String {
    "{\"id\":\"\(UUID().uuidString)\",\"x\":\(x),\"y\":\(y),\"wait\":\(wait),\"waitMax\":0,\"times\":1,\"every\":1,\"chance\":100,\"press\":20,\"when\":\(when),\"clock\":10,\"button\":0,\"off\":false,\(more)}"
}

func drive(_ t: Target, _ cx: Double, _ cy: Double) {
    func near(_ h: Hit, _ x: Double, _ y: Double) -> Bool { abs(h.x - x) <= 1.5 && abs(h.y - y) <= 1.5 }

    print("== Click: a fixed spot")
    open("{}")
    photo("mac-click")
    print("processor use while it does nothing: " + run("/bin/ps", ["-xo", "%cpu,rss,comm"]).split(separator: "\n").filter { $0.hasSuffix("MacOS/Autoclicker") }.joined())
    move(cx, cy); key(F7); pause(0.3)
    move(cx - 100, cy - 90)
    t.clear(); key(F6); pause(3); photo("mac-running"); key(F6); pause(0.5)
    var h = t.hits
    check((25...50).contains(h.count), "10 per second for about 3 to 4 seconds: \(h.count) clicks")
    check(h.allSatisfy { near($0, cx, cy) }, "all of them on the spot")
    check(t.state.ups == h.count, "each press was let go")
    pause(1)
    check(t.hits.count == h.count, "nothing after Stop")
    check((saved()["total"] as? Int) == h.count, "the count of the app (\(saved()["total"] ?? "none")) is what arrived")

    print("== Click: fast, following the mouse, 200 clicks")
    open("{\"click\":{\"rate\":100,\"stop\":1,\"stopCount\":200}}")
    move(cx, cy); t.clear(); key(F6); pause(3.5)
    h = t.hits
    check(h.count == 200, "\(h.count) of 200 arrived")
    if h.count > 1 {
        let rate = Double(h.count - 1) / (h.last!.at - h.first!.at)
        check((90...110).contains(rate), String(format: "%.1f per second (100 wanted)", rate))
    }

    print("== Click: double and right")
    open("{\"click\":{\"rate\":4,\"stop\":1,\"stopCount\":3,\"kind\":1}}")
    move(cx, cy); t.clear(); key(F6); pause(1.5)
    check(t.hits.map(\.clicks) == [1, 2, 1, 2, 1, 2], "double clicks: \(t.hits.map(\.clicks))")

    print("== Pause, own window, emergency stop")
    open("{\"click\":{\"rate\":10}}")
    move(cx, cy); t.clear(); key(F6); pause(1); key(F9); pause(0.3)
    let before = t.hits.count
    pause(1)
    check(t.hits.count == before && before > 5, "F9 pauses (\(before) clicks before it)")
    key(F9); pause(1)
    check(t.hits.count > before + 5, "F9 goes on (\(t.hits.count))")
    let screen = CGDisplayBounds(CGMainDisplayID())
    move(screen.midX - 295, screen.midY - 150); pause(1)   // over the Stop button
    let over = t.hits.count
    move(cx, cy); pause(1)
    check(t.hits.count > over + 5, "it doesn't click its own window")
    move(0, 0); pause(0.5)
    let stopped = t.hits.count
    move(cx, cy); pause(1)
    check(t.hits.count == stopped, "the top left corner stops it")

    print("== Emergency stop while a fixed spot holds the mouse")
    open("{\"click\":{\"rate\":50,\"place\":1,\"spot\":{\"x\":\(cx),\"y\":\(cy)}}}")
    t.clear(); key(F6); pause(1)
    // like a hand that pushes up and to the left
    for _ in 0..<60 {
        let p = CGEvent(source: nil)!.location
        let e = CGEvent(mouseEventSource: source, mouseType: .mouseMoved, mouseCursorPosition: CGPoint(x: max(p.x - 40, 0), y: max(p.y - 40, 0)), mouseButton: .left)
        e?.setIntegerValueField(.mouseEventDeltaX, value: -40); e?.setIntegerValueField(.mouseEventDeltaY, value: -40)
        e?.post(tap: .cghidEventTap); pause(0.01)
    }
    pause(0.5)
    let held = t.hits.count
    pause(1)
    check(held > 30 && t.hits.count == held, "pushing the mouse to the corner stops it (\(held) clicks)")

    print("== Sequence")
    open("{\"tab\":1}")
    let spots = [(cx - 80, cy - 40), (cx, cy), (cx + 80, cy + 40)]
    for s in spots { move(s.0, s.1); key(F8); pause(0.3) }
    photo("mac-sequence")
    t.clear(); key(F6); pause(3.8); key(F6); pause(0.5)
    h = t.hits
    check((7...10).contains(h.count), "a spot every 500 ms for about 4 seconds: \(h.count) clicks")
    check(h.enumerated().allSatisfy { near($1, spots[$0 % 3].0, spots[$0 % 3].1) }, "in the right order")
    let gaps = zip(h, h.dropFirst()).map { $1.at - $0.at }
    check(gaps.allSatisfy { abs($0 - 0.5) < 0.05 }, "on time: " + gaps.map { String(format: "%.3f", $0) }.joined(separator: " "))

    print("== Macro: record and play")
    open("{\"tab\":2}")
    check(press("record"), "Record can be pressed")
    pause(1)
    func act() {
        move(cx, cy)
        mouse(.leftMouseDown, cx, cy); mouse(.leftMouseUp, cx, cy); pause(0.4)
        key(0); key(11); key(8); pause(0.3)                                   // a b c
        mouse(.leftMouseDown, cx - 60, cy)
        for i in 1...12 { mouse(.leftMouseDragged, cx - 60 + Double(i) * 10, cy) }
        mouse(.leftMouseUp, cx + 60, cy); pause(0.3)
        for _ in 0..<5 { CGEvent(scrollWheelEvent2Source: source, units: .pixel, wheelCount: 1, wheel1: -20, wheel2: 0, wheel3: 0)?.post(tap: .cghidEventTap); pause(0.02) }
        pause(0.3)
    }
    t.clear(); act()
    let did = t.state, didHits = t.hits
    key(F6); pause(1)
    photo("mac-macro")
    let steps = ((saved()["macros"] as? [[String: Any]])?.first?["steps"] as? [[String: Any]]) ?? []
    print("steps:", steps.map { "\($0["kind"] ?? "?"):\($0["ms"] ?? "?")" }.joined(separator: " "))
    check(steps.count >= 8, "\(steps.count) steps recorded")
    move(cx, cy); t.clear(); key(F6); pause(5)
    let played = t.state, playedHits = t.hits
    // (this window doesn't always get the keys it sends itself, so what counts is what comes back)
    check(played.text == "abc", "typed abc, played \(played.text)")
    check(playedHits.count == didHits.count, "clicked \(didHits.count) times, played \(playedHits.count)")
    check(abs(played.dragged - did.dragged) < 15 && did.dragged > 50, "dragged \(did.dragged), played \(played.dragged)")
    check(abs(played.wheel - did.wheel) < 3 && did.wheel != 0, "scrolled \(did.wheel), played \(played.wheel)")
    if didHits.count == 2, playedHits.count == 2 {
        let a = didHits[1].at - didHits[0].at, b = playedHits[1].at - playedHits[0].at
        check(abs(a - b) < 0.1, String(format: "timing: %.2f s, played %.2f s", a, b))
    }

    print("== Pictures")
    let named = [spot(560, 420, "\"name\":\"Farm\"", wait: 400), spot(700, 420, "\"name\":\"Upgrade\"", wait: 400, when: 3), spot(760, 520, "\"name\":\"Collect\""), spot(620, 560, "\"name\":\"Sell what's left\"", when: 2)]
    open("{\"tab\":1,\"sequences\":[{\"id\":\"\(UUID().uuidString)\",\"name\":\"Farm run\",\"spots\":[\(named.joined(separator: ","))],\"order\":0,\"stop\":1,\"rounds\":50,\"seconds\":600,\"gap\":0,\"speed\":1,\"spread\":0}]}")
    photo("mac-sequence-named")
    open("{\"tab\":3}"); photo("mac-settings")
    open("{\"theme\":5}"); photo("mac-light")
    run("/usr/bin/pkill", ["-x", "Autoclicker"])
}

let app = NSApplication.shared
app.setActivationPolicy(.regular)
let screen = NSScreen.screens[0].frame
let window = NSWindow(contentRect: NSRect(x: screen.maxX - 420, y: 130, width: 400, height: 260), styleMask: [.titled], backing: .buffered, defer: false)
let target = Target()
window.title = "Target"
window.contentView = target
window.level = .floating
window.makeKeyAndOrderFront(nil)
window.makeFirstResponder(target)
app.activate(ignoringOtherApps: true)
let middle = CGPoint(x: window.frame.midX, y: screen.maxY - (window.frame.minY + 130))
Thread.detachNewThread {
    setbuf(stdout, nil)
    pause(1)
    print("screen \(screen.size), target at \(middle)")
    drive(target, middle.x.rounded(), middle.y.rounded())
    print(failures.isEmpty ? "ALL OK" : "\(failures.count) FAILED: " + failures.joined(separator: "; "))
    exit(failures.isEmpty ? 0 : 1)
}
app.run()
