import SwiftUI
import WebKit

@main
struct PhoneApp: App {
    @StateObject private var model = PhoneModel()
    @Environment(\.scenePhase) private var phase

    var body: some Scene {
        WindowGroup {
            PhoneView().environmentObject(model).environmentObject(model.runner)
        }
        .onChange(of: phase) { p in
            // In the background iOS stops the page, so nothing would happen anyway.
            if p == .background { model.runner.stop("Stopped: the app was closed"); model.save() }
        }
    }
}

private struct WebPage: UIViewRepresentable {
    let web: WKWebView
    func makeUIView(context: Context) -> WKWebView { web }
    func updateUIView(_ v: WKWebView, context: Context) {}
}

struct PhoneView: View {
    enum Sheet: String, Identifiable { case options, spots, guide; var id: String { rawValue } }

    @EnvironmentObject var model: PhoneModel
    @EnvironmentObject var runner: Runner
    @State private var sheet: Sheet?

    var body: some View {
        let pal = model.pal
        VStack(spacing: 0) {
            AddressBar(sheet: $sheet)
            ZStack(alignment: .top) {
                WebPage(web: model.web)
                SpotsOverlay()
            }
            .clipped()
            Panel(sheet: $sheet)
        }
        .background(Backdrop())
        .environment(\.pal, pal)
        .tint(pal.accent)
        .preferredColorScheme(pal.light ? .light : .dark)
        .sheet(item: $sheet) { s in
            NavigationStack {
                ScrollView {
                    VStack(spacing: 14) {
                        switch s {
                        case .options: OptionsView()
                        case .spots: SpotsView()
                        case .guide: GuideView()
                        }
                    }
                    .padding(16)
                }
                .scrollDismissesKeyboard(.interactively)
                .background(Backdrop())
                .navigationTitle(s == .options ? "Options" : s == .spots ? "Spots" : "Other apps")
                .navigationBarTitleDisplayMode(.inline)
                .toolbar {
                    ToolbarItem(placement: .confirmationAction) { Button("Done") { sheet = nil } }
                }
            }
            .environmentObject(model).environmentObject(runner)
            .environment(\.pal, pal).tint(pal.accent).preferredColorScheme(pal.light ? .light : .dark)
        }
    }
}

private struct AddressBar: View {
    @EnvironmentObject var model: PhoneModel
    @Environment(\.pal) private var pal
    @Binding var sheet: PhoneView.Sheet?

    var body: some View {
        HStack(spacing: 4) {
            icon("chevron.left", "Back") { model.web.goBack() }.disabled(!model.canGoBack).opacity(model.canGoBack ? 1 : 0.35)
            icon("chevron.right", "Forward") { model.web.goForward() }.disabled(!model.canGoForward).opacity(model.canGoForward ? 1 : 0.35)
            TextField("Address of a web game", text: $model.address)
                .keyboardType(.webSearch).textInputAutocapitalization(.never).autocorrectionDisabled()
                .submitLabel(.go).onSubmit { model.open(model.address) }
                .font(.system(size: 15)).foregroundColor(pal.text).padding(.horizontal, 12).frame(height: 38)
                .background(RoundedRectangle(cornerRadius: 10).fill(pal.chip)).overlay(RoundedRectangle(cornerRadius: 10).strokeBorder(pal.line))
                .accessibilityIdentifier("address")
            icon(model.loading ? "xmark" : "arrow.clockwise", model.loading ? "Stop loading" : "Load again") {
                if model.loading { model.web.stopLoading() } else if model.set.address.isEmpty { model.openPractice() } else { model.web.reload() }
            }
            Menu {
                Button { model.openPractice() } label: { Label("Practice page", systemImage: "target") }
                Button { sheet = .guide } label: { Label("Tap in other apps", systemImage: "questionmark.circle") }
                Button { sheet = .options } label: { Label("Options", systemImage: "slider.horizontal.3") }
            } label: { Image(systemName: "ellipsis.circle").font(.system(size: 18)).frame(width: 36, height: 44) }
                .accessibilityLabel("More")
        }
        .padding(.horizontal, 8).padding(.vertical, 4)
    }

    private func icon(_ n: String, _ label: String, _ act: @escaping () -> Void) -> some View {
        Button(action: act) { Image(systemName: n).font(.system(size: 16, weight: .medium)).foregroundColor(pal.text).frame(width: 34, height: 44).contentShape(Rectangle()) }
            .accessibilityLabel(label)
    }
}

/// The numbered dots on the page. Drag them while nothing runs.
private struct SpotsOverlay: View {
    @EnvironmentObject var model: PhoneModel
    @EnvironmentObject var runner: Runner
    @Environment(\.pal) private var pal

    private struct Dot: Identifiable { let id: String, text: String, at: CGPoint, spot: UUID? }

    private var dots: [Dot] {
        if model.set.mode == .click { return model.set.click.spot.map { [Dot(id: "click", text: "1", at: CGPoint(x: $0.x, y: $0.y), spot: nil)] } ?? [] }
        return model.sequence.spots.enumerated().filter { !$1.off }.map { Dot(id: $1.id.uuidString, text: "\($0 + 1)", at: CGPoint(x: $1.x, y: $1.y), spot: $1.id) }
    }

    var body: some View {
        GeometryReader { g in
            ZStack(alignment: .topLeading) {
                if model.placing {
                    Color.black.opacity(0.25).contentShape(Rectangle())
                        .gesture(SpatialTapGesture().onEnded { model.place(at: $0.location) })
                        .accessibilityIdentifier("placing")
                }
                if model.set.showSpots || model.placing {
                    ForEach(dots) { d in
                        Text(d.text).font(.system(size: 14, weight: .bold)).foregroundColor(.white)
                            .frame(width: 34, height: 34)
                            .background(Circle().fill(pal.accent.opacity(0.85))).overlay(Circle().strokeBorder(.white, lineWidth: 2))
                            .scaleEffect(runner.spot != nil && runner.spot == d.spot ? 1.25 : 1)
                            .contentShape(Circle().inset(by: -5))
                            .position(x: min(max(d.at.x, 1), g.size.width - 1), y: min(max(d.at.y, 1), g.size.height - 1))
                            .gesture(DragGesture(coordinateSpace: .named("page")).onChanged { move(d, to: $0.location, in: g.size) })
                            .accessibilityLabel("Spot \(d.text)")
                    }
                    .opacity(runner.isIdle ? 1 : 0.45)
                    .allowsHitTesting(runner.isIdle && !model.placing)
                }
            }
            .coordinateSpace(name: "page")
        }
    }

    private func move(_ d: Dot, to p: CGPoint, in size: CGSize) {
        let x = Double(min(max(p.x, 1), size.width - 1).rounded()), y = Double(min(max(p.y, 1), size.height - 1).rounded())
        if let id = d.spot {
            if let i = model.sequence.spots.firstIndex(where: { $0.id == id }) { model.sequence.spots[i].x = x; model.sequence.spots[i].y = y }
        } else { model.set.click.spot = Point(x: x, y: y) }
    }
}

/// Start, and what it does. Always under the page, so it can be reached while it taps.
private struct Panel: View {
    @EnvironmentObject var model: PhoneModel
    @EnvironmentObject var runner: Runner
    @Environment(\.pal) private var pal
    @Binding var sheet: PhoneView.Sheet?

    var body: some View {
        VStack(spacing: 10) {
            HStack(spacing: 10) {
                Choice($model.set.mode, [(.click, "Click"), (.sequence, "Sequence")]).disabled(!runner.isIdle)
                Text("\(runner.count)").font(.system(size: 17, weight: .semibold).monospacedDigit()).foregroundStyle(pal.gradient)
                    .frame(minWidth: 44).accessibilityLabel("\(runner.count) taps").accessibilityIdentifier("count")
            }
            Text(line).font(.system(size: 13)).foregroundColor(pal.muted).multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true).frame(maxWidth: .infinity, minHeight: 18).accessibilityIdentifier("status")
            HStack(spacing: 8) {
                if model.placing { Button("Done") { model.placing = false; model.message = "" }.buttonStyle(ChipStyle(look: .filled, tall: true)) }
                else {
                    Button { model.startPlacing() } label: {
                        Label(model.set.mode == .click ? "Spot" : "Add", systemImage: model.set.mode == .click ? "scope" : "plus")
                    }
                    .buttonStyle(ChipStyle(tall: true)).disabled(!runner.isIdle).accessibilityIdentifier("place")
                }
                Button { model.startOrStop() } label: { Text(runner.isIdle ? "Start" : "Stop").frame(maxWidth: .infinity) }
                    .buttonStyle(ChipStyle(look: runner.isIdle ? .filled : .danger, tall: true)).accessibilityIdentifier("start")
                Button { sheet = model.set.mode == .click ? .options : .spots } label: { Image(systemName: "slider.horizontal.3") }
                    .buttonStyle(ChipStyle(tall: true)).disabled(!runner.isIdle)
                    .accessibilityLabel(model.set.mode == .click ? "Options" : "Spots").accessibilityIdentifier("options")
            }
        }
        .padding(12)
        .frame(maxWidth: 640)
        .frame(maxWidth: .infinity)
        .background(pal.card.opacity(0.75).ignoresSafeArea(edges: .bottom))
    }

    private var line: String {
        if !runner.isIdle { return runner.status.isEmpty ? "Tapping" : runner.status }
        if !model.message.isEmpty { return model.message }
        return model.set.mode == .click ? Summary.click({ var c = model.set.click; c.place = .spot; return c }(), touch: true) : Summary.sequence(model.sequence)
    }
}

// MARK: Sheets

private struct OptionsView: View {
    @EnvironmentObject var model: PhoneModel
    @Environment(\.pal) private var pal

    var body: some View {
        let c = model.set.click
        Card("SPEED") {
            Choice($model.set.click.perSecond, [(true, "Per second"), (false, "ms delay")])
            if c.perSecond { Number("Taps per second", $model.set.click.rate, 0.1...Limits.perSecond) }
            else { Number("Delay", $model.set.click.delay, 20...86_400_000, step: 10, unit: "ms") }
            if 1000 / c.interval > Limits.human { Note("Faster than a human can tap. Games may flag that: 20 per second or less is safer.") }
            else { Note("One tap every \(timeText(c.interval))") }
        }
        Card("TAP") {
            Choice($model.set.click.kind, [(.single, "Single"), (.double, "Double"), (.hold, "Hold")])
            if c.kind == .hold { Row("Hold it for") { Number("Hold it for", $model.set.click.hold, 1...600_000, step: 100, unit: "ms").frame(width: 170) } }
            Row("Random extra wait", note: "0 to this long, after each tap") { Number("Random extra wait", $model.set.click.random, 0...60_000, step: 10, unit: "ms").frame(width: 160) }
            Row("Spread", note: "Lands up to this far from the spot") { Number("Spread", $model.set.click.spread, 0...500, unit: "pt").frame(width: 160) }
        }
        Card("WHEN TO STOP") {
            Choice($model.set.click.stop, [(.never, "I stop it"), (.count, "After taps"), (.time, "After time")])
            if c.stop == .count { Number("Taps", $model.set.click.stopCount, 1...10_000_000, step: 10, unit: "taps") }
            if c.stop == .time { Number("Seconds", $model.set.click.stopSeconds, 1...86_400, step: 10, unit: "s") }
        }
        Card("LOOK") {
            Switch("Show the spots on the page", $model.set.showSpots)
            ThemeGrid(theme: $model.set.theme)
        }
        Card("ABOUT") {
            Note("Autoclicker \(Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "") for iPhone and iPad · \(model.set.total) taps so far. No ads, and it sends nothing anywhere.")
            Link("Guide and new versions", destination: URL(string: "https://github.com/MundoBadiPT/Autoclicker/wiki/iPhone-Guide")!).font(.system(size: 13))
            Note("Play fair. Many online games don't allow autoclickers, and some ban for it. Check each game's rules first.")
        }
    }
}

private struct SpotsView: View {
    @EnvironmentObject var model: PhoneModel
    @Environment(\.pal) private var pal
    @State private var open: UUID?

    var body: some View {
        let q = model.sequence
        Card("SPOTS") {
            if q.spots.isEmpty { Note("No spots yet. Close this, press Add, and tap each spot on the page in order.") }
            ForEach(Array(q.spots.enumerated()), id: \.element.id) { i, s in
                VStack(spacing: 10) {
                    HStack {
                        Button { open = open == s.id ? nil : s.id } label: {
                            HStack {
                                Text("\(i + 1)").font(.system(size: 14, weight: .bold)).foregroundColor(pal.kinds[0]).frame(width: 24)
                                VStack(alignment: .leading) {
                                    Text(s.times > 1 ? "Tap ×\(s.times)" : "Tap").font(.system(size: 14, weight: .medium)).foregroundColor(pal.text)
                                    Text(detail(s)).font(.system(size: 12)).foregroundColor(pal.faint)
                                }
                                Spacer()
                                Image(systemName: open == s.id ? "chevron.up" : "chevron.down").font(.system(size: 12)).foregroundColor(pal.faint)
                            }
                            .frame(minHeight: 44).contentShape(Rectangle())
                        }
                        .buttonStyle(.plain)
                    }
                    if open == s.id { editor(spot(s.id), i) }
                }
                .padding(.horizontal, 10).background(RoundedRectangle(cornerRadius: 10).fill(pal.chip))
            }
            if !q.spots.isEmpty { Button("Delete all spots") { model.sequence.spots = [] }.buttonStyle(ChipStyle()) }
        }
        Card("THE WHOLE SEQUENCE") {
            Choice($model.sequence.order, [(.inOrder, "In order"), (.shuffle, "Shuffle"), (.thereAndBack, "Back and forth"), (.oneOfThem, "Any one")])
            Row("Speed") { Choice($model.sequence.speed, [(0.5, "0.5x"), (1, "1x"), (2, "2x"), (4, "4x")]).frame(width: 220) }
            Row("Wait between rounds") { Number("Wait between rounds", $model.sequence.gap, 0...86_400_000, step: 100, unit: "ms").frame(width: 165) }
            Choice($model.sequence.stop, [(.never, "I stop it"), (.rounds, "After rounds"), (.time, "After time")])
            if q.stop == .rounds { Number("Rounds", $model.sequence.rounds, 1...1_000_000, unit: "rounds") }
            if q.stop == .time { Number("Seconds", $model.sequence.seconds, 1...86_400, step: 10, unit: "s") }
        }
    }

    @ViewBuilder private func editor(_ s: Binding<Spot>, _ i: Int) -> some View {
        Row("When") { Choice(s.when, [(.inTurn, "In turn"), (.clock, "Clock"), (.start, "Start"), (.end, "End")]).frame(width: 240) }
        if s.wrappedValue.when == .clock { Row("Every") { Number("Every", s.clock, 1...86_400, unit: "s").frame(width: 165) } }
        Row("Then wait") { Number("Then wait", s.wait, 0...86_400_000, step: 100, unit: "ms").frame(width: 165) }
        Row("Taps each time") { Number("Taps each time", s.times, 1...100_000).frame(width: 165) }
        Row("Hold for") { Number("Hold for", s.press, 1...600_000, step: 10, unit: "ms").frame(width: 165) }
        Row("Chance") { Number("Chance", s.chance, 1...100, step: 5, unit: "%").frame(width: 165) }
        HStack {
            Button("Up") { model.sequence.spots.swapAt(i, i - 1) }.buttonStyle(ChipStyle()).disabled(i == 0)
            Button("Down") { model.sequence.spots.swapAt(i, i + 1) }.buttonStyle(ChipStyle()).disabled(i + 1 >= model.sequence.spots.count)
            Spacer()
            Button("Delete") { model.sequence.spots.removeAll { $0.id == s.wrappedValue.id } }.buttonStyle(ChipStyle(look: .danger))
        }
        .padding(.bottom, 10)
    }

    private func spot(_ id: UUID) -> Binding<Spot> {
        Binding(get: { model.sequence.spots.first { $0.id == id } ?? Spot() },
                set: { new in if let i = model.sequence.spots.firstIndex(where: { $0.id == id }) { model.sequence.spots[i] = new } })
    }
    private func detail(_ s: Spot) -> String {
        switch s.when {
        case .inTurn: return "then wait \(timeText(Double(s.wait)))"
        case .start: return "once at the start"
        case .end: return "once at the end"
        case .clock: return "every \(timeText(Double(s.clock) * 1000))"
        }
    }
}

/// iOS keeps apps apart. What it does have for taps in other apps is its own Switch Control.
private struct GuideView: View {
    @Environment(\.pal) private var pal

    var body: some View {
        Card("WHY ONLY WEB PAGES?") {
            Note("Apple doesn't let any iPhone app tap inside other apps. So this app has its own browser, and taps on the page in it.")
            Note("For other apps, your iPhone has a tapper of its own: Switch Control. It's slower to set up, but it works in every app.")
        }
        Card("SET UP SWITCH CONTROL") {
            step(1, "Open the Settings app, then Accessibility > Switch Control. Leave Switch Control off for now.")
            step(2, "Tap Switches > Add New Switch > Screen > Full Screen, and choose Select Item.")
            step(3, "Go back and tap Recipes > Create New Recipe. Give it a name.")
            step(4, "Tap Assign a Switch, choose Full Screen, then Custom Gesture.")
            step(5, "Tap on the screen where and as often as you want, for up to about 10 seconds. Tap Stop, then Save.")
            step(6, "Go back to Recipes, tap Launch Recipe, and choose yours.")
        }
        Card("USE IT") {
            step(1, "Settings > Accessibility > Accessibility Shortcut: choose Switch Control.")
            step(2, "Open your game and press the side button three times (the home button on older phones).")
            step(3, "Tap anywhere: the taps you recorded play once. Tap again to play them again.")
            step(4, "Press the button three times again to turn it off.")
        }
        Note("Names in Settings can differ a little between iOS versions.")
    }

    private func step(_ n: Int, _ t: String) -> some View {
        HStack(alignment: .top, spacing: 10) {
            Text("\(n)").font(.system(size: 13, weight: .bold)).foregroundColor(pal.accent).frame(width: 18)
            Text(t).font(.system(size: 14)).foregroundColor(pal.text).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
        }
    }
}
