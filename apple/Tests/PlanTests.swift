import XCTest
@testable import Autoclicker

final class PlanTests: XCTestCase {
    private func all(_ p: TapSource, most: Int = 1000) -> [Tap] {
        var out: [Tap] = []
        while out.count < most, let t = p.next(now: 0) { out.append(t) }
        return out
    }
    private func sequence(_ spots: [Spot], _ change: (inout Sequence) -> Void = { _ in }) -> Sequence {
        var s = Sequence()
        s.spots = spots
        change(&s)
        return s
    }
    private func spot(_ x: Double, wait: Int = 100, _ change: (inout Spot) -> Void = { _ in }) -> Spot {
        var s = Spot(x: x, y: 0)
        s.wait = wait
        change(&s)
        return s
    }
    private func xs(_ t: [Tap]) -> [Double] { t.map { $0.place!.x } }

    func testClickKeepsItsPace() {
        var c = ClickSettings()
        c.rate = 20; c.stop = .count; c.stopCount = 5
        XCTAssertEqual(all(ClickPlan(c)).map(\.at), [0, 50, 100, 150, 200])
    }

    func testClickIsNeverFasterThanTheCap() {
        var c = ClickSettings()
        c.rate = 5000; c.stop = .count; c.stopCount = 100
        let t = all(ClickPlan(c))
        XCTAssertGreaterThanOrEqual(t[99].at / 99, 1000 / Limits.perSecond)
        for (a, b) in zip(t, t.dropFirst()) { XCTAssertGreaterThanOrEqual(b.at, a.at + a.length) }
    }

    func testClickStopsAfterItsTime() {
        var c = ClickSettings()
        c.rate = 10; c.stop = .time; c.stopSeconds = 2
        XCTAssertEqual(all(ClickPlan(c)).count, 20)
    }

    func testClickRests() {
        var c = ClickSettings()
        c.rate = 10; c.breaks = true; c.breakAfter = 2; c.breakFor = 1000; c.stop = .count; c.stopCount = 4
        XCTAssertEqual(all(ClickPlan(c)).map(\.at), [0, 100, 1200, 1300])
    }

    func testClickAfterSleepingDoesNotCatchUp() {
        let p = ClickPlan(ClickSettings())
        _ = p.next(now: 0)
        XCTAssertEqual(p.next(now: 60_000)!.at, 60_000)
        XCTAssertEqual(p.next(now: 60_001)!.at, 60_100)
    }

    func testAreaStaysInside() {
        var c = ClickSettings()
        c.place = .area; c.area = Area(x: 100, y: 200, w: 90, h: 50); c.stop = .count; c.stopCount = 300; c.gap = 40
        for path in [ClickSettings.Path.random, .rows, .zigzag] {
            c.path = path
            for t in all(ClickPlan(c)) {
                XCTAssertTrue((100...190).contains(t.place!.x) && (200...250).contains(t.place!.y), "\(path): \(t.place!)")
            }
        }
        c.path = .zigzag
        XCTAssertEqual(xs(Array(all(ClickPlan(c)).prefix(7))), [105, 145, 185, 185, 145, 105, 105])
    }

    func testSequenceRounds() {
        let t = all(SequencePlan(sequence([spot(1), spot(2, wait: 300)]) { $0.stop = .rounds; $0.rounds = 2; $0.gap = 1000 }))
        XCTAssertEqual(xs(t), [1, 2, 1, 2])
        XCTAssertEqual(t.map(\.at), [0, 100, 1400, 1500])
        XCTAssertEqual(t[2].label, "Round 2 · spot 1")
    }

    func testSequenceSpeedAndTimes() {
        let t = all(SequencePlan(sequence([spot(1) { $0.times = 3 }]) { $0.stop = .rounds; $0.rounds = 1; $0.speed = 2 }))
        XCTAssertEqual(t.map(\.at), [0, 50, 100])
    }

    func testSequenceStartAndEnd() {
        let spots = [spot(9) { $0.when = .end }, spot(1), spot(5) { $0.when = .start }]
        XCTAssertEqual(xs(all(SequencePlan(sequence(spots) { $0.stop = .rounds; $0.rounds = 3 }))), [5, 1, 1, 1, 9])
        XCTAssertEqual(xs(all(SequencePlan(sequence(spots) { $0.stop = .time; $0.seconds = 1 }))).last, 9)
    }

    func testSequenceEveryAndOff() {
        let spots = [spot(1), spot(2) { $0.every = 3 }, spot(3) { $0.off = true }]
        XCTAssertEqual(xs(all(SequencePlan(sequence(spots) { $0.stop = .rounds; $0.rounds = 4 }))), [1, 2, 1, 1, 1, 2])
    }

    func testSequenceOrders() {
        let spots = [spot(1), spot(2), spot(3)]
        XCTAssertEqual(xs(all(SequencePlan(sequence(spots) { $0.stop = .rounds; $0.rounds = 2; $0.order = .thereAndBack }))), [1, 2, 3, 3, 2, 1])
        XCTAssertEqual(all(SequencePlan(sequence(spots) { $0.stop = .rounds; $0.rounds = 8; $0.order = .oneOfThem })).count, 8)
        let mixed = xs(all(SequencePlan(sequence(spots) { $0.stop = .rounds; $0.rounds = 1; $0.order = .shuffle })))
        XCTAssertEqual(mixed.sorted(), [1, 2, 3])
    }

    func testOwnClockComesInBetween() {
        let t = all(SequencePlan(sequence([spot(1, wait: 400), spot(7) { $0.when = .clock; $0.clock = 1 }]) { $0.stop = .time; $0.seconds = 5 }))
        let clock = t.filter { $0.place!.x == 7 }.map(\.at)
        XCTAssertEqual(clock.count, 5)
        for (a, b) in zip(clock, clock.dropFirst()) { XCTAssertEqual(b - a, 1000, accuracy: 60) }
        XCTAssertEqual(Double(t.filter { $0.place!.x == 1 }.count), 13, accuracy: 1)
        for (a, b) in zip(t, t.dropFirst()) { XCTAssertGreaterThanOrEqual(b.at, a.at + a.length) }
    }

    func testOwnClockAloneIsTheRun() {
        let t = all(SequencePlan(sequence([spot(7) { $0.when = .clock; $0.clock = 2 }])), most: 4)
        XCTAssertEqual(t.map(\.at), [0, 2000, 4000, 6000])
    }

    func testChance() {
        let t = all(SequencePlan(sequence([spot(1), spot(2) { $0.chance = 25 }]) { $0.stop = .rounds; $0.rounds = 2000 }, dice: Dice(seed: 7)), most: 10_000)
        XCTAssertEqual(Double(t.filter { $0.place!.x == 2 }.count), 500, accuracy: 80)
    }

    func testNothingToDoEnds() {
        XCTAssertNil(SequencePlan(sequence([])).next(now: 0))
        XCTAssertNil(SequencePlan(sequence([spot(1) { $0.off = true }])).next(now: 0))
        var c = ClickSettings()
        c.place = .spot
        XCTAssertNil(ClickPlan(c).next(now: 0))
    }
}

final class TidyTests: XCTestCase {
    private func e(_ at: Double, _ w: RawEvent.What, _ x: Double = 10, _ y: Double = 20) -> RawEvent { RawEvent(at: at, x: x, y: y, what: w) }
    private let cmd = CGEventFlags.maskCommand.rawValue

    func testClickWaitDrag() {
        let s = Tidy.steps([e(0, .down(.left)), e(80, .up(.left)), e(580, .down(.right)), e(900, .up(.right), 200, 20)])
        XCTAssertEqual(s.map(\.kind), [.click, .wait, .drag])
        XCTAssertEqual(s[0].ms, 80)
        XCTAssertEqual(s[1].ms, 500)
        XCTAssertEqual(s[2].x2, 200)
        XCTAssertEqual(s[2].button, .right)
    }

    func testKeysHeldTogetherStayApart() {
        let s = Tidy.steps([e(0, .keyDown(13, "W", mods: 0)), e(100, .keyDown(49, "Space", mods: 0)), e(150, .keyUp(49, "Space")), e(400, .keyUp(13, "W"))])
        XCTAssertEqual(s.map(\.kind), [.keyDown, .wait, .key, .wait, .keyUp])
        XCTAssertEqual(s[2].keyName, "Space")
        XCTAssertEqual(s[3].ms, 250)
    }

    func testShortcutBecomesOneKey() {
        let s = Tidy.steps([e(0, .modDown(55, "⌘", mask: cmd)), e(50, .keyDown(8, "C", mods: cmd)), e(90, .keyUp(8, "C")), e(120, .modUp(55, "⌘", mask: cmd))])
        XCTAssertEqual(s.map(\.kind), [.key])
        XCTAssertEqual(s[0].title, "Press ⌘C")
    }

    func testShiftHeldWhileClickingIsKept() {
        let shift = CGEventFlags.maskShift.rawValue
        let s = Tidy.steps([e(0, .modDown(56, "⇧", mask: shift)), e(1, .down(.left)), e(2, .up(.left)), e(3, .modUp(56, "⇧", mask: shift))])
        XCTAssertEqual(s.map(\.kind), [.keyDown, .click, .keyUp])
    }

    func testScrollsAreOne() {
        let s = Tidy.steps([e(0, .scroll(dx: 0, dy: -10)), e(16, .scroll(dx: 0, dy: -20)), e(32, .scroll(dx: 0, dy: -5)), e(2000, .scroll(dx: 0, dy: 8))])
        XCTAssertEqual(s.map(\.kind), [.scroll, .wait, .scroll])
        XCTAssertEqual(s[0].y2, -35)
        XCTAssertEqual(s[0].ms, 32)
    }
}

final class SavedTests: XCTestCase {
    func testSavedDataComesBack() throws {
        var s = MacSettings()
        s.click.rate = 33
        s.sequences[0].spots = [Spot(x: 1, y: 2)]
        s.macros[0].steps = [Step(.wait)]
        let data = try JSONEncoder().encode(s)
        XCTAssertEqual(Saved.decode(data, over: MacSettings()), s)
    }

    func testMissingSettingsKeepTheirDefault() {
        let old = #"{"theme": 4, "click": {"rate": 7}}"#.data(using: .utf8)!
        let s = Saved.decode(old, over: MacSettings())
        XCTAssertEqual(s?.theme, 4)
        XCTAssertEqual(s?.click.rate, 7)
        XCTAssertEqual(s?.click.delay, 100)
        XCTAssertEqual(s?.startKey, .f(6))
    }

    func testVersions() {
        XCTAssertTrue(isNewer("1.2.10", than: "1.2.9"))
        XCTAssertTrue(isNewer("2.0", than: "1.9.9"))
        XCTAssertFalse(isNewer("1.0.0", than: "1.0"))
    }
}

final class ClockTests: XCTestCase {
    func testWaitIsExactAndStopIsInstant() {
        let c = RunClock()
        for i in 1...20 { XCTAssertTrue(c.wait(until: Double(i) * 10)) }
        XCTAssertEqual(c.now, 200, accuracy: 25)
        DispatchQueue.global().asyncAfter(deadline: .now() + 0.05) { c.stop() }
        let t = Date()
        XCTAssertFalse(c.wait(until: 60_000))
        XCTAssertLessThan(Date().timeIntervalSince(t), 1)
    }

    func testTimeStandsStillWhilePaused() {
        let c = RunClock()
        c.pause(true)
        let a = c.now
        usleep(80_000)
        XCTAssertEqual(c.now, a)
        c.pause(false)
        XCTAssertLessThan(c.now, a + 40)
    }
}
