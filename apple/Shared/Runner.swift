import Foundation

/// Plays one run at a time on its own thread, and tells the screen how it goes (not more often than the screen can show).
final class Runner: ObservableObject {
    enum State: Equatable { case idle, soon(Int), running, paused }

    @Published private(set) var state = State.idle
    @Published private(set) var count = 0
    @Published private(set) var status = ""
    @Published private(set) var spot: UUID?      // the spot or step that plays now

    /// Called on the main thread, about 15 times a second during a run.
    var tick: () -> Void = {}
    var ended: () -> Void = {}

    /// What the run's thread works with.
    final class Run {
        let clock = RunClock()
        private let lock = NSLock()
        private var seen = (count: 0, status: "", spot: UUID?.none, why: "")

        func did(_ n: Int = 1) { lock.lock(); seen.count += n; lock.unlock() }
        func show(_ status: String, _ spot: UUID? = nil) { lock.lock(); seen.status = status; seen.spot = spot; lock.unlock() }
        /// Ends the run, with a reason for the person.
        func end(_ why: String) { lock.lock(); seen.why = why; lock.unlock(); clock.stop() }
        var now: (count: Int, status: String, spot: UUID?, why: String) { lock.lock(); defer { lock.unlock() }; return seen }
    }

    private var run: Run?
    private var timer: Timer?
    private var starting: DispatchWorkItem?

    var isIdle: Bool { state == .idle }

    /// "ready" is called when the countdown is over, right before the run begins. It gives the work to do.
    func start(in seconds: Int, _ ready: @escaping () -> (Run) -> Void) {
        guard state == .idle else { return }
        count = 0
        countDown(seconds, ready)
    }

    private func countDown(_ left: Int, _ ready: @escaping () -> (Run) -> Void) {
        guard left > 0 else { begin(ready()); return }
        state = .soon(left)
        status = "Starts in \(left)"
        let next = DispatchWorkItem { [weak self] in self?.countDown(left - 1, ready) }
        starting = next
        DispatchQueue.main.asyncAfter(deadline: .now() + 1, execute: next)
    }

    private func begin(_ work: @escaping (Run) -> Void) {
        starting = nil
        let run = Run()
        self.run = run
        status = ""
        state = .running
        let timer = Timer(timeInterval: 1.0 / 15, repeats: true) { [weak self] _ in self?.refresh(); self?.tick() }
        RunLoop.main.add(timer, forMode: .common)
        self.timer = timer
        let thread = Thread { [weak self] in
            work(run)
            DispatchQueue.main.async { self?.finish(run) }
        }
        thread.qualityOfService = .userInteractive
        thread.start()
    }

    private func refresh() {
        guard let now = run?.now else { return }
        if count != now.count { count = now.count }
        if status != now.status { status = now.status }
        if spot != now.spot { spot = now.spot }
    }

    private func finish(_ run: Run) {
        guard run === self.run else { return }
        refresh()
        status = run.now.why.isEmpty ? "Done" : run.now.why
        spot = nil
        timer?.invalidate()
        timer = nil
        self.run = nil
        state = .idle
        ended()
    }

    func stop(_ why: String = "Stopped") {
        if let starting {
            starting.cancel()
            self.starting = nil
            status = why
            state = .idle
            ended()
        }
        run?.end(why)
    }

    func togglePause() {
        guard let run else { return }
        let on = state == .running
        run.clock.pause(on)
        state = on ? .paused : .running
    }
}
