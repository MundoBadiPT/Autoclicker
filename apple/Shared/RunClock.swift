import Foundation

/// Time of a run, in ms. Stands still while the run is paused, and wakes up at once when it's stopped.
final class RunClock {
    private let lock = NSCondition()
    private let started = DispatchTime.now().uptimeNanoseconds
    private var pausedAt: UInt64?
    private var pausedFor: UInt64 = 0
    private var stopped = false

    private var ms: Double {
        let now = pausedAt ?? DispatchTime.now().uptimeNanoseconds
        return Double(now - started - pausedFor) / 1_000_000
    }

    var now: Double { lock.lock(); defer { lock.unlock() }; return ms }
    var isStopped: Bool { lock.lock(); defer { lock.unlock() }; return stopped }
    var isPaused: Bool { lock.lock(); defer { lock.unlock() }; return pausedAt != nil }

    func stop() { lock.lock(); stopped = true; lock.broadcast(); lock.unlock() }

    func pause(_ on: Bool) {
        lock.lock()
        let t = DispatchTime.now().uptimeNanoseconds
        if on { if pausedAt == nil { pausedAt = t } }
        else if let p = pausedAt { pausedFor += t - p; pausedAt = nil }
        lock.broadcast()
        lock.unlock()
    }

    /// Waits until the run's time is this. False: stopped. "evenPaused": doesn't care about a pause (a button is down for a moment).
    func wait(until at: Double, evenPaused: Bool = false) -> Bool {
        lock.lock()
        defer { lock.unlock() }
        let short = DispatchTime.now().uptimeNanoseconds + UInt64(max(0, at - ms) * 1_000_000)
        while !stopped {
            let left: Double
            if evenPaused {
                let t = DispatchTime.now().uptimeNanoseconds
                left = t >= short ? 0 : Double(short - t) / 1_000_000
            } else {
                if pausedAt != nil { lock.wait(); continue }
                left = at - ms
            }
            if left <= 0 { return true }
            if left > 2 { lock.wait(until: Date(timeIntervalSinceNow: (left - 1.5) / 1000)) }
            else {
                // The last bit is waited out exactly: waking up from a long wait can be late.
                lock.unlock()
                usleep(UInt32(max(20, left * 1000)))
                lock.lock()
            }
        }
        return false
    }
}
