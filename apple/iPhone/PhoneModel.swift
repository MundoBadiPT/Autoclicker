import SwiftUI
import WebKit

struct PhoneSettings: Codable, Equatable {
    enum Mode: Int, Codable { case click, sequence }

    var mode = Mode.click
    var click: ClickSettings = { var c = ClickSettings(); c.place = .spot; return c }()
    var sequences = [Sequence()]
    var sequence = 0
    var theme = 0
    var address = ""             // the page that was open (empty: the practice page)
    var showSpots = true
    var total = 0
    var seenGuide = false
}

/// The page, the spots on it, and the runs. Main thread only.
final class PhoneModel: NSObject, ObservableObject, WKNavigationDelegate, WKUIDelegate {
    @Published var set: PhoneSettings { didSet { if set != oldValue { saveSoon() } } }
    @Published var placing = false
    @Published var message = ""
    @Published private(set) var loading = false
    @Published private(set) var canGoBack = false
    @Published private(set) var canGoForward = false
    @Published var address = ""

    let runner = Runner()
    let web: WKWebView
    private var saving: DispatchWorkItem?
    private var watching: [NSKeyValueObservation] = []

    override init() {
        let config = WKWebViewConfiguration()
        config.allowsInlineMediaPlayback = true
        config.userContentController.addUserScript(WKUserScript(source: Tapper.script, injectionTime: .atDocumentStart, forMainFrameOnly: false, in: .defaultClient))
        web = WKWebView(frame: .zero, configuration: config)
        var s = Saved.read(PhoneSettings())
        if s.sequences.isEmpty { s.sequences = [Sequence()] }
        s.sequence = min(max(s.sequence, 0), s.sequences.count - 1)
        set = s
        super.init()
        web.navigationDelegate = self
        web.uiDelegate = self
        web.allowsBackForwardNavigationGestures = false   // a slide from the edge belongs to the game
        web.scrollView.contentInsetAdjustmentBehavior = .never
        web.isOpaque = false
        runner.ended = { [weak self] in
            guard let self else { return }
            set.total += runner.count
            UIApplication.shared.isIdleTimerDisabled = false
        }
        watching = [
            web.observe(\.isLoading) { [weak self] w, _ in self?.loading = w.isLoading },
            web.observe(\.canGoBack) { [weak self] w, _ in self?.canGoBack = w.canGoBack },
            web.observe(\.canGoForward) { [weak self] w, _ in self?.canGoForward = w.canGoForward },
            web.observe(\.url) { [weak self] w, _ in self?.moved(to: w.url) }]
        if s.address.isEmpty { openPractice() } else { open(s.address) }
    }

    var pal: Pal { Pal.get(set.theme) }
    var sequence: Sequence {
        get { set.sequences[min(set.sequence, set.sequences.count - 1)] }
        set { set.sequences[min(set.sequence, set.sequences.count - 1)] = newValue }
    }

    private func saveSoon() {
        saving?.cancel()
        let later = DispatchWorkItem { [weak self] in self?.save() }
        saving = later
        DispatchQueue.main.asyncAfter(deadline: .now() + 0.5, execute: later)
    }
    func save() { saving?.cancel(); Saved.write(set) }

    // MARK: The page

    func openPractice() {
        runner.stop()
        set.address = ""
        address = ""
        web.loadHTMLString(Tapper.practice, baseURL: nil)
    }

    /// An address, or words to search for.
    func open(_ typed: String) {
        let t = typed.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !t.isEmpty else { return }
        runner.stop()
        guard let url = PhoneModel.url(for: t) else { message = "That isn't an address."; return }
        web.load(URLRequest(url: url))
    }

    static func url(for t: String) -> URL? {
        if t.lowercased().hasPrefix("http://") || t.lowercased().hasPrefix("https://") { return URL(string: t) }
        if t.contains("."), !t.contains(" "), let u = URL(string: "https://" + t), u.host != nil { return u }
        var c = URLComponents(string: "https://duckduckgo.com/")!
        c.queryItems = [URLQueryItem(name: "q", value: t)]
        return c.url
    }

    private func moved(to url: URL?) {
        guard let url, url.scheme?.hasPrefix("http") == true else { return }
        set.address = url.absoluteString
        address = url.absoluteString
    }

    func webView(_ w: WKWebView, didFailProvisionalNavigation n: WKNavigation!, withError e: Error) {
        if (e as NSError).code != NSURLErrorCancelled { message = "Couldn't open the page: \(e.localizedDescription)" }
    }
    func webViewWebContentProcessDidTerminate(_ w: WKWebView) { runner.stop("The page closed itself"); w.reload() }

    /// Links that want a new window open here.
    func webView(_ w: WKWebView, createWebViewWith c: WKWebViewConfiguration, for a: WKNavigationAction, windowFeatures f: WKWindowFeatures) -> WKWebView? {
        if a.targetFrame == nil { w.load(a.request) }
        return nil
    }

    // MARK: Spots

    func place(at p: CGPoint) {
        let x = Double(p.x.rounded()), y = Double(p.y.rounded())
        if set.mode == .click { set.click.spot = Point(x: x, y: y); placing = false; message = "" }
        else { sequence.spots.append(Spot(x: x, y: y)); message = "Spot \(sequence.spots.count) added. Tap the next one, or press Done." }
    }

    func startPlacing() {
        runner.stop()
        placing = true
        message = set.mode == .click ? "Tap where it should tap" : "Tap each spot, in order"
    }

    // MARK: Runs

    func startOrStop() {
        if !runner.isIdle { runner.stop(); return }
        placing = false
        message = ""
        let plan: TapSource
        if set.mode == .click {
            guard set.click.spot != nil else { startPlacing(); return }
            var c = set.click
            c.place = .spot
            plan = ClickPlan(c)
        } else {
            guard sequence.spots.contains(where: { !$0.off }) else { startPlacing(); return }
            plan = SequencePlan(sequence)
        }
        UIApplication.shared.sendAction(#selector(UIResponder.resignFirstResponder), to: nil, from: nil, for: nil)
        UIApplication.shared.isIdleTimerDisabled = true
        save()
        runner.start(in: 0) { [weak self] in
            { run in
                while let tap = plan.next(now: run.clock.now) {
                    guard run.clock.wait(until: tap.at) else { return }
                    run.show(tap.label, tap.spot)
                    DispatchQueue.main.async { self?.send(tap) }
                    run.did(tap.clicks)
                    if tap.length > 100, !run.clock.wait(until: tap.at + tap.length) { return }
                }
            }
        }
    }

    private func send(_ tap: Tap) {
        guard let p = tap.place, web.bounds.width > 1 else { return }
        let x = min(max(p.x, 1), web.bounds.width - 1), y = min(max(p.y, 1), web.bounds.height - 1)
        web.evaluateJavaScript(Tapper.call(tap, x: x, y: y), in: nil, in: .defaultClient, completionHandler: nil)
    }
}
