import Foundation

/// What comes next in Click and Sequence mode, and when. No screen, no mouse: easy to test, and the same on Mac and iPhone.
/// It follows the Android app's Taps.java.
struct Tap: Equatable {
    var at = 0.0                 // ms since the run began
    var place: Point?            // nil: wherever the mouse is
    var press = 20.0             // ms the button is down
    var clicks = 1
    var button = ClickSettings.Button.left
    var slide: Point?
    var label = ""
    var spot: UUID?

    /// The button must be up at least this long between two clicks.
    static let lift = 2.0

    var length: Double { press * Double(clicks) + Tap.doubleGap(press) * Double(clicks - 1) }
    /// ms between the two presses of a double click.
    static func doubleGap(_ press: Double) -> Double { min(40, press * 2) }
}

protocol TapSource: AnyObject {
    /// The next tap, or nil when the run is over. "now" is the run's real time in ms: when it's far behind
    /// (the computer was asleep, say), it goes on from there instead of catching up.
    func next(now: Double) -> Tap?
}

/// Random numbers that can be repeated in tests.
struct Dice: RandomNumberGenerator {
    private var state: UInt64
    init(seed: UInt64 = UInt64.random(in: 0...UInt64.max)) { state = seed }
    mutating func next() -> UInt64 {
        state &+= 0x9E37_79B9_7F4A_7C15
        var z = state
        z = (z ^ (z >> 30)) &* 0xBF58_476D_1CE4_E5B9
        z = (z ^ (z >> 27)) &* 0x94D0_49BB_1331_11EB
        return z ^ (z >> 31)
    }
    mutating func upTo(_ n: Int) -> Double { n > 0 ? Double(Int.random(in: 0...n, using: &self)) : 0 }
    mutating func around(_ v: Double, _ n: Int) -> Double { n > 0 ? v + Double(Int.random(in: -n...n, using: &self)) : v }
}

private func catchUp(_ at: Double, _ now: Double) -> Double { now > at + 60 ? now : at }

final class ClickPlan: TapSource {
    private let set: ClickSettings
    private var dice: Dice
    private var at = 0.0
    private var count = 0
    private var place = 0        // in the rows of the area

    init(_ set: ClickSettings, dice: Dice = Dice()) { self.set = set; self.dice = dice }

    func next(now: Double) -> Tap? {
        if set.stop == .count && count >= set.stopCount { return nil }
        at = catchUp(at, now)
        if set.stop == .time && at >= Double(set.stopSeconds) * 1000 { return nil }
        var tap = Tap(at: at, press: set.press, clicks: set.kind == .double ? 2 : 1, button: set.button)
        switch set.place {
        case .follow: break
        case .spot:
            guard let s = set.spot else { return nil }
            tap.place = Point(x: dice.around(s.x, set.spread), y: dice.around(s.y, set.spread))
        case .area:
            guard let a = set.area, a.w >= 1, a.h >= 1 else { return nil }
            tap.place = inside(a)
        }
        count += 1
        at += max(set.interval + dice.upTo(set.random), tap.length + Tap.lift)
        if set.breaks && set.breakAfter > 0 && count % set.breakAfter == 0 { at += Double(set.breakFor) }
        return tap
    }

    private func inside(_ a: Area) -> Point {
        if set.path == .random {
            return Point(x: Double.random(in: a.x..<a.x + a.w, using: &dice), y: Double.random(in: a.y..<a.y + a.h, using: &dice))
        }
        let gap = Double(max(set.gap, 1))
        let cols = Int((a.w - 1) / gap) + 1, rows = Int((a.h - 1) / gap) + 1
        let row = place / cols
        var col = place % cols
        if set.path == .zigzag && row % 2 == 1 { col = cols - 1 - col }
        place = (place + 1) % (cols * rows)
        // centered, so both sides get the same margin
        return Point(x: a.x + (a.w - Double(cols - 1) * gap) / 2 + Double(col) * gap,
                     y: a.y + (a.h - Double(rows - 1) * gap) / 2 + Double(row) * gap)
    }
}

/// Every track (the rounds, and each spot on its own clock) knows when it wants to go on. The one that's due first is next.
final class SequencePlan: TapSource {
    private enum Part { case start, rounds, end, over }
    private struct Clock { let spot: Spot; var due = 0.0, began = 0.0, rep = 0 }

    private let seq: Sequence
    private var dice: Dice
    private let starts, turns, ends: [Spot]
    private var clocks: [Clock]
    private var part = Part.start
    private var now: [Spot]
    private var idx = 0, rep = 0
    private(set) var round = -1  // the round going on (from 0)
    private var at = 0.0         // when the next tap can start
    private var due = 0.0        // when the rounds go on

    init(_ seq: Sequence, dice: Dice = Dice()) {
        self.seq = seq
        self.dice = dice
        let on = seq.spots.filter { !$0.off }
        starts = on.filter { $0.when == .start }
        turns = on.filter { $0.when == .inTurn }
        ends = on.filter { $0.when == .end }
        clocks = on.filter { $0.when == .clock }.map { Clock(spot: $0) }
        now = starts
    }

    private var limit: Double? { seq.stop == .time ? Double(seq.seconds) * 1000 : nil }
    private var speed: Double { max(seq.speed, 0.01) }

    private var earliest: Double {
        guard part == .rounds else { return due }
        return min(clocks.map(\.due).reduce(due, min), limit ?? .infinity)
    }

    func next(now real: Double) -> Tap? {
        at = catchUp(at, real)
        while part != .over {
            at = max(at, earliest)
            if part == .rounds, let limit, at >= limit { finish(); continue }
            if part == .rounds, let c = clocks.indices.filter({ clocks[$0].due <= at }).min(by: { clocks[$0].due < clocks[$1].due }) {
                return clockTap(c)
            }
            if idx >= now.count { nextRound(); continue }
            let spot = now[idx]
            var (tap, wait) = make(spot)
            rep += 1
            if rep >= max(1, spot.times) { rep = 0; idx += 1 }
            if part == .rounds, idx >= now.count, seq.stop != .rounds || round + 1 < seq.rounds { wait += Double(seq.gap) / speed }
            due = at + wait
            place(&tap)
            return tap
        }
        return nil
    }

    private func clockTap(_ i: Int) -> Tap {
        if clocks[i].rep == 0 { clocks[i].began = at }
        var (tap, wait) = make(clocks[i].spot)
        clocks[i].rep += 1
        if clocks[i].rep >= max(1, clocks[i].spot.times) {
            clocks[i].rep = 0
            wait = max(tap.length + Tap.lift, clocks[i].began + untilTurn(clocks[i].spot) - at)
        }
        clocks[i].due = at + wait
        place(&tap)
        return tap
    }

    private func place(_ tap: inout Tap) {
        tap.at = at
        at += tap.length + Tap.lift
    }

    private func make(_ s: Spot) -> (Tap, Double) {
        var tap = Tap(press: Double(max(s.press, 1)), button: s.button, spot: s.id)
        let dx = dice.around(0, seq.spread), dy = dice.around(0, seq.spread)
        tap.place = Point(x: s.x + dx, y: s.y + dy)
        if let to = s.slide { tap.slide = Point(x: to.x + dx, y: to.y + dy) }
        let nr = (seq.spots.firstIndex { $0.id == s.id } ?? 0) + 1
        let name = s.name.isEmpty ? "spot \(nr)" : s.name
        switch part {
        case .start: tap.label = "Start · \(name)"
        case .end: tap.label = "End · \(name)"
        default: tap.label = "Round \(round + 1) · \(name)"
        }
        let wait = Double(max(s.wait, 0)) + dice.upTo(max(0, s.waitMax - s.wait))
        return (tap, max(wait / speed, tap.length + Tap.lift))
    }

    /// ms from one time of a spot on its own clock to the next. The times its chance leaves out are in it.
    private func untilTurn(_ s: Spot) -> Double {
        var ms = 0.0
        repeat { ms += Double(max(s.clock, 1)) * 1000 } while !lucky(s) && ms < 100_000_000
        return ms
    }

    private func lucky(_ s: Spot) -> Bool { s.chance >= 100 || Int.random(in: 0..<100, using: &dice) < s.chance }

    private func finish() {
        part = .end
        now = ends
        idx = 0; rep = 0
        due = at
    }

    /// Gets the next round ready, or the next part.
    private func nextRound() {
        idx = 0; rep = 0
        now = []
        if part == .end { part = .over; return }
        if part == .start {
            part = .rounds
            for i in clocks.indices { clocks[i].due = max(at, due) + (lucky(clocks[i].spot) ? 0 : untilTurn(clocks[i].spot)) }
            if turns.isEmpty && !clocks.isEmpty { round = 0; due = .infinity }   // they are the run
            if !clocks.isEmpty { return }
        }
        if turns.isEmpty { finish(); return }
        // Rounds in which no spot has its turn are skipped.
        var tries = 0
        while now.isEmpty && tries < 100_000 {
            tries += 1
            round += 1
            if seq.stop == .rounds && round >= seq.rounds { round = max(0, seq.rounds - 1); finish(); return }
            now = turns.filter { round % max(1, $0.every) == 0 && lucky($0) }
        }
        if now.isEmpty { finish(); return }
        switch seq.order {
        case .inOrder: break
        case .shuffle: now.shuffle(using: &dice)
        case .thereAndBack: if round % 2 == 1 { now.reverse() }
        case .oneOfThem: now = [now.randomElement(using: &dice)!]
        }
    }
}
