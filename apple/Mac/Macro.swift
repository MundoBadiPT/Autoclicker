import Foundation

/// One step of a macro.
struct Step: Codable, Equatable, Identifiable {
    enum Kind: Int, Codable, CaseIterable {
        case click, mouseDown, mouseUp, move, drag, scroll, key, keyDown, keyUp, text, wait
    }

    var id = UUID()
    var kind = Kind.click
    var x = 0.0, y = 0.0
    var x2 = 0.0, y2 = 0.0       // drag: to here. scroll: how far
    var ms = 20                  // how long the button or key is down, how long a drag or scroll takes, or the wait
    var times = 1
    var button = ClickSettings.Button.left
    var key = 0                  // the Mac's code of the key
    var keyName = ""
    var mods: UInt64 = 0         // CGEventFlags
    var text = ""
    var off = false

    init(_ kind: Kind) {
        self.kind = kind
        switch kind {
        case .drag, .scroll: ms = 300
        case .wait: ms = 500
        case .key: ms = 40
        default: break
        }
    }

    var hasSpot: Bool { [.click, .mouseDown, .mouseUp, .move, .drag, .scroll].contains(kind) }
    var hasKey: Bool { [.key, .keyDown, .keyUp].contains(kind) }
    var hasTimes: Bool { [.click, .key, .scroll, .text].contains(kind) }

    var title: String {
        let which = button == .left ? "" : button == .right ? "Right " : "Middle "
        func cap(_ s: String) -> String { which.isEmpty ? s : which + s.lowercased() }
        switch kind {
        case .click: return cap("Click") + many
        case .mouseDown: return cap("Mouse down")
        case .mouseUp: return cap("Mouse up")
        case .move: return "Move the mouse"
        case .drag: return cap("Drag")
        case .scroll: return "Scroll" + many
        case .key: return "Press \(Keys.symbols(mods))\(keyName)" + many
        case .keyDown: return "Hold down \(keyName)"
        case .keyUp: return "Let go of \(keyName)"
        case .text: return "Type “\(text)”" + many
        case .wait: return "Wait \(timeText(Double(ms)))"
        }
    }

    var detail: String {
        let at = "at \(Int(x)), \(Int(y))"
        switch kind {
        case .click: return ms > 100 ? "\(at), held \(timeText(Double(ms)))" : at
        case .mouseDown, .mouseUp: return at
        case .move: return "to \(Int(x)), \(Int(y))"
        case .drag: return "\(Int(x)), \(Int(y)) to \(Int(x2)), \(Int(y2)) in \(timeText(Double(ms)))"
        case .scroll: return "\(y2 < 0 ? "down" : y2 > 0 ? "up" : "sideways"), \(at)"
        case .key: return ms > 100 ? "held \(timeText(Double(ms)))" : ""
        default: return ""
        }
    }

    private var many: String { times > 1 ? " ×\(times)" : "" }
}

struct Macro: Codable, Equatable, Identifiable {
    var id = UUID()
    var name = "Macro 1"
    var steps: [Step] = []
    var repeats = 1              // 0: until you stop it
    var gap = 0                  // ms between repeats
    var speed = 1.0
}

/// What the recorder saw, before it's made into steps.
struct RawEvent: Equatable {
    enum What: Equatable {
        case down(ClickSettings.Button), up(ClickSettings.Button)
        case scroll(dx: Double, dy: Double)
        case keyDown(Int, String, mods: UInt64), keyUp(Int, String)
        case modDown(Int, String, mask: UInt64), modUp(Int, String, mask: UInt64)
    }
    var at: Double               // ms
    var x = 0.0, y = 0.0
    var what: What
}

/// Makes readable steps out of raw events: a press and its release become one click or key, close scrolls become one.
/// Things that happened while something else was held down stay apart, so playing it back does the same.
enum Tidy {
    static let sameSpot = 4.0    // moved less than this: a click, not a drag
    static let scrollGap = 250.0

    static func steps(_ all: [RawEvent]) -> [Step] {
        var out: [Step] = []
        var clock = all.first?.at ?? 0
        func add(_ s: Step, from: Double, to: Double) {
            let wait = Int((from - clock).rounded())
            if wait >= 5, !out.isEmpty { var w = Step(.wait); w.ms = wait; out.append(w) }
            out.append(s)
            clock = max(clock, to)
        }

        let events = shortcuts(all)
        var i = 0
        while i < events.count {
            let e = events[i], after = i + 1 < events.count ? events[i + 1] : nil
            var used = 1
            switch e.what {
            case .down(let b):
                var s = Step(.mouseDown)
                var end = e.at
                if let after, after.what == .up(b) {
                    let far = hypot(after.x - e.x, after.y - e.y) > sameSpot
                    s = Step(far ? .drag : .click)
                    s.x2 = after.x; s.y2 = after.y
                    s.ms = max(1, Int(after.at - e.at))
                    end = after.at
                    used = 2
                }
                s.button = b; s.x = e.x; s.y = e.y
                if s.kind != .drag { s.x2 = 0; s.y2 = 0 }
                add(s, from: e.at, to: end)
            case .up(let b):
                var s = Step(.mouseUp)
                s.button = b; s.x = e.x; s.y = e.y
                add(s, from: e.at, to: e.at)
            case .scroll(var dx, var dy):
                var last = e.at
                while i + used < events.count, case .scroll(let mx, let my) = events[i + used].what, events[i + used].at - last < scrollGap {
                    dx += mx; dy += my
                    last = events[i + used].at
                    used += 1
                }
                var s = Step(.scroll)
                s.x = e.x; s.y = e.y; s.x2 = dx.rounded(); s.y2 = dy.rounded()
                s.ms = max(1, Int(last - e.at))
                if s.x2 != 0 || s.y2 != 0 { add(s, from: e.at, to: last) }
            case .keyDown(let k, let name, let mods):
                var s = Step(.keyDown)
                var end = e.at
                if let after, case .keyUp(k, _) = after.what {
                    s = Step(.key)
                    s.ms = max(1, Int(after.at - e.at))
                    end = after.at
                    used = 2
                }
                s.key = k; s.keyName = name; s.mods = mods
                add(s, from: e.at, to: end)
            case .keyUp(let k, let name), .modUp(let k, let name, _):
                var s = Step(.keyUp)
                s.key = k; s.keyName = name
                add(s, from: e.at, to: e.at)
            case .modDown(let k, let name, _):
                var s = Step(.keyDown)
                s.key = k; s.keyName = name
                add(s, from: e.at, to: e.at)
            }
            i += used
        }
        return out
    }

    /// ⌘ down, C, ⌘ up is just ⌘C: takes ⌘ out, because C knows it. Only when nothing but keys that know it came in between.
    private static func shortcuts(_ all: [RawEvent]) -> [RawEvent] {
        var drop = Set<Int>()
        for (i, e) in all.enumerated() {
            guard case .modDown(let k, _, let mask) = e.what,
                  let j = all[(i + 1)...].firstIndex(where: { if case .modUp(k, _, _) = $0.what { return true } else { return false } }) else { continue }
            var open = 0, keys = 0, plain = true
            for f in all[(i + 1)..<j] {
                switch f.what {
                case .keyDown(_, _, let mods): keys += 1; open += 1; if mods & mask == 0 { plain = false }
                case .keyUp: open -= 1; if open < 0 { plain = false }
                case .modDown, .modUp: break
                default: plain = false
                }
            }
            if plain && open == 0 && keys == 1 { drop.formUnion([i, j]) }
        }
        return all.enumerated().filter { !drop.contains($0.offset) }.map(\.element)
    }
}
