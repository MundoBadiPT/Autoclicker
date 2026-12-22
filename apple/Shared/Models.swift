import Foundation

struct Point: Codable, Equatable {
    var x = 0.0, y = 0.0
}

struct Area: Codable, Equatable {
    var x = 0.0, y = 0.0, w = 0.0, h = 0.0
}

/// Click mode's settings.
///
/// Saved as JSON. A setting added in a later version must be optional, or be read in `Saved.decode`'s way: what an older
/// version saved doesn't have it.
struct ClickSettings: Codable, Equatable {
    enum Place: Int, Codable { case follow, spot, area }
    enum Button: Int, Codable { case left, right, middle }
    enum Kind: Int, Codable { case single, double, hold }
    enum Path: Int, Codable { case random, rows, zigzag }
    enum Stop: Int, Codable { case never, count, time }

    var place = Place.follow
    var button = Button.left
    var kind = Kind.single
    var perSecond = true
    var rate = 10.0              // clicks per second
    var delay = 100              // ms, when perSecond is off
    var random = 0               // extra random wait, 0...random ms
    var hold = 500               // ms the button is down for Kind.hold
    var spread = 0               // random offset around the spot
    var spot: Point?
    var area: Area?
    var path = Path.random
    var gap = 40                 // between two places in an area (rows and zigzag)
    var breaks = false
    var breakAfter = 50, breakFor = 1000
    var stop = Stop.never
    var stopCount = 100, stopSeconds = 60

    /// ms from one click to the next.
    var interval: Double {
        perSecond ? 1000 / min(max(rate, 0.01), Limits.perSecond) : min(max(Double(delay), 1000 / Limits.perSecond), 86_400_000)
    }

    /// ms the button is down in one press.
    var press: Double {
        switch kind {
        case .hold: return Double(max(hold, 1))
        case .single: return min(20, interval / 2)
        case .double: return min(20, interval / 5)
        }
    }
}

enum Limits {
    #if os(iOS)
    static let perSecond = 50.0  // a web page doesn't keep up with more
    #else
    static let perSecond = 200.0 // like the Windows app
    #endif
    /// Above this the app warns: no human clicks faster, and games look for it.
    static let human = 20.0
}

/// One spot of a sequence.
struct Spot: Codable, Equatable, Identifiable {
    enum When: Int, Codable { case inTurn, start, end, clock }

    var id = UUID()
    var name = ""
    var x = 0.0, y = 0.0
    var wait = 500               // ms until the next spot
    var waitMax = 0              // a random wait between wait and this (0: always wait)
    var times = 1                // clicks each time it has its turn
    var every = 1                // has its turn every this many rounds
    var chance = 100             // percent of its turns
    var press = 20               // ms the button is down
    var when = When.inTurn
    var clock = 10               // When.clock: seconds from one time to the next
    var button = ClickSettings.Button.left
    var off = false
    var slide: Point?            // moves on to here while it's down

    init() {}
    init(x: Double, y: Double) { self.x = x; self.y = y }
}

struct Sequence: Codable, Equatable, Identifiable {
    enum Order: Int, Codable { case inOrder, shuffle, thereAndBack, oneOfThem }
    enum Stop: Int, Codable { case never, rounds, time }

    var id = UUID()
    var name = "Sequence 1"
    var spots: [Spot] = []
    var order = Order.inOrder
    var stop = Stop.never
    var rounds = 10, seconds = 600
    var gap = 0                  // ms between rounds
    var speed = 1.0              // waits get this much shorter
    var spread = 0
}

/// Reads and writes what the app remembers.
enum Saved {
    static var folder: URL = {
        if let test = ProcessInfo.processInfo.environment["AUTOCLICKER_DATA"], !test.isEmpty { return URL(fileURLWithPath: test, isDirectory: true) }
        return FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0].appendingPathComponent("Autoclicker", isDirectory: true)
    }()
    static var file: URL { folder.appendingPathComponent("data.json") }

    static func read<T: Codable>(_ defaults: T) -> T {
        guard let data = try? Data(contentsOf: file) else { return defaults }
        if let value = decode(data, over: defaults) { return value }
        // Not readable: starts fresh, but keeps the old file next to it.
        let old = folder.appendingPathComponent("data-unreadable.json")
        try? FileManager.default.removeItem(at: old)
        try? FileManager.default.copyItem(at: file, to: old)
        return defaults
    }

    static func write<T: Codable>(_ value: T) {
        try? FileManager.default.createDirectory(at: folder, withIntermediateDirectories: true)
        guard let data = try? JSONEncoder().encode(value) else { return }
        try? data.write(to: file, options: .atomic)
    }

    /// Settings that aren't in the saved data keep their default, also inside settings.
    static func decode<T: Codable>(_ data: Data, over defaults: T) -> T? {
        guard let saved = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let base = try? JSONSerialization.jsonObject(with: JSONEncoder().encode(defaults)) as? [String: Any],
              let merged = try? JSONSerialization.data(withJSONObject: merge(base, saved)) else { return nil }
        return try? JSONDecoder().decode(T.self, from: merged)
    }

    private static func merge(_ base: [String: Any], _ over: [String: Any]) -> [String: Any] {
        base.merging(over) { old, new in
            if let old = old as? [String: Any], let new = new as? [String: Any] { return merge(old, new) }
            return new
        }
    }
}

/// "1.2.10" is newer than "1.2.9".
func isNewer(_ a: String, than b: String) -> Bool {
    func parts(_ s: String) -> [Int] { s.split(separator: ".").map { Int($0) ?? 0 } }
    let x = parts(a), y = parts(b)
    for i in 0..<max(x.count, y.count) {
        let p = i < x.count ? x[i] : 0, q = i < y.count ? y[i] : 0
        if p != q { return p > q }
    }
    return false
}

/// 1500 → "1.5 s"
func timeText(_ ms: Double) -> String {
    func short(_ v: Double, _ unit: String) -> String { String(format: v == v.rounded() ? "%.0f" : "%.1f", v) + " " + unit }
    if ms < 1000 { return short(ms, "ms") }
    if ms < 60_000 { return short(ms / 1000, "s") }
    if ms < 3_600_000 { return short(ms / 60_000, "min") }
    return short(ms / 3_600_000, "h")
}
