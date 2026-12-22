import AppKit

/// Plays Click and Sequence mode, and macros. Runs on the runner's thread.
enum Player {
    static func play(_ plan: TapSource, _ run: Runner.Run, _ hands: Hands) {
        defer { hands.releaseAll() }
        while let tap = plan.next(now: run.clock.now) {
            guard run.clock.wait(until: tap.at) else { return }
            let p = tap.place.map { CGPoint(x: $0.x, y: $0.y) } ?? Hands.mouse
            if hands.isOurs(p) {
                run.show(tap.place == nil ? "The mouse is over Autoclicker, so it waits" : "Autoclicker is on top of this spot, so it's left out", tap.spot)
                continue
            }
            run.show(tap.label, tap.spot)
            for i in 1...max(1, tap.clicks) {
                hands.down(tap.button, p, click: i)
                run.did()   // here, so a click that Stop cuts short counts too: it did arrive
                var end = p
                if let to = tap.slide {
                    end = CGPoint(x: to.x, y: to.y)
                    if !glide(from: p, to: end, ms: max(tap.press, 50), run, hands) { return }
                } else if !run.clock.wait(until: run.clock.now + tap.press, evenPaused: true) { return }
                // The mouse may have moved on while the button was down: it isn't pulled back.
                if tap.place == nil { end = Hands.mouse }
                hands.up(tap.button, end, click: i)
                if i < tap.clicks, !run.clock.wait(until: run.clock.now + Tap.doubleGap(tap.press), evenPaused: true) { return }
            }
        }
    }

    /// Moves in small steps, so the app under it sees a drag and not a jump.
    private static func glide(from a: CGPoint, to b: CGPoint, ms: Double, _ run: Runner.Run, _ hands: Hands) -> Bool {
        let start = run.clock.now, steps = max(2, Int(ms / 8))
        for i in 1...steps {
            guard run.clock.wait(until: start + ms * Double(i) / Double(steps), evenPaused: true) else { return false }
            let f = CGFloat(i) / CGFloat(steps)
            hands.move(CGPoint(x: a.x + (b.x - a.x) * f, y: a.y + (b.y - a.y) * f))
        }
        return true
    }

    static func play(_ m: Macro, _ run: Runner.Run, _ hands: Hands) {
        defer { hands.releaseAll() }
        let steps = m.steps.filter { !$0.off }
        let speed = max(m.speed, 0.01)
        guard !steps.isEmpty else { return }
        // Counts on from when a step should have ended, so small delays don't add up over a long macro.
        var at = 0.0
        var round = 0
        while m.repeats == 0 || round < m.repeats {
            round += 1
            let roundBegan = at
            for s in steps {
                let label = m.repeats == 1 ? s.title : "Round \(round) · \(s.title)"
                run.show(label, s.id)
                for _ in 0..<(s.hasTimes ? max(1, s.times) : 1) {
                    guard step(s, at: &at, speed, run, hands) else { return }
                }
            }
            at += Double(m.gap)
            if at - roundBegan < 5 { at = roundBegan + 5 }   // a macro without waits must not run away
            guard run.clock.wait(until: at) else { return }
            if run.clock.now > at + 60 { at = run.clock.now }
        }
    }

    private static func step(_ s: Step, at: inout Double, _ speed: Double, _ run: Runner.Run, _ hands: Hands) -> Bool {
        guard run.clock.wait(until: at) else { return false }
        if run.clock.now > at + 60 { at = run.clock.now }
        let p = CGPoint(x: s.x, y: s.y)
        let length = Double(max(s.ms, 0)) / speed
        if s.hasSpot && s.kind != .mouseUp && hands.isOurs(p) {
            run.show("Autoclicker is on top of this spot, so it's left out", s.id)
            at += length
            return true
        }
        switch s.kind {
        case .click:
            let press = max(length, 1)
            hands.down(s.button, p)
            run.did()
            guard run.clock.wait(until: run.clock.now + press, evenPaused: true) else { return false }
            hands.up(s.button, p)
            at += press + (s.times > 1 ? 30 / speed : Tap.lift)
        case .mouseDown: hands.down(s.button, p); run.did()
        case .mouseUp: hands.up(s.button, p)
        case .move: hands.move(p)
        case .drag:
            let end = CGPoint(x: s.x2, y: s.y2), ms = max(length, 50)
            hands.down(s.button, p)
            run.did()
            guard glide(from: p, to: end, ms: ms, run, hands) else { return false }
            hands.up(s.button, end)
            at += ms
        case .scroll:
            hands.move(p)
            let parts = max(1, Int(length / 16)), start = run.clock.now
            var sent = CGPoint.zero
            for i in 1...parts {
                let f = Double(i) / Double(parts)
                let to = CGPoint(x: (s.x2 * f).rounded(), y: (s.y2 * f).rounded())
                hands.scroll(dx: to.x - sent.x, dy: to.y - sent.y)
                sent = to
                guard run.clock.wait(until: start + length * f, evenPaused: true) else { return false }
            }
            at += max(length, 5)
        case .key:
            let press = max(length, 5)
            hands.key(s.key, down: true, mods: s.mods)
            run.did()
            guard run.clock.wait(until: run.clock.now + press, evenPaused: true) else { return false }
            hands.key(s.key, down: false, mods: s.mods)
            at += press + (s.times > 1 ? 30 / speed : Tap.lift)
        case .keyDown: hands.key(s.key, down: true, mods: s.mods); run.did()
        case .keyUp: hands.key(s.key, down: false, mods: s.mods)
        case .text:
            for c in s.text {
                guard run.clock.wait(until: at) else { return false }
                hands.type(c)
                at += 12 / speed
            }
            run.did()
        case .wait: at += length
        }
        return true
    }
}
