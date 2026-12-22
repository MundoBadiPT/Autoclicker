import SwiftUI

struct MainView: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var runner: Runner
    let openPractice: () -> Void

    var body: some View {
        HStack(spacing: 0) {
            SideView(openPractice: openPractice).frame(width: 236)
            VStack(spacing: 12) {
                Choice($model.set.tab, [(.click, "Click"), (.sequence, "Sequence"), (.macro, "Macro"), (.settings, "Settings")])
                ScrollView {
                    VStack(spacing: 14) {
                        if !model.allowed { PermissionCard() }
                        if let v = model.newVersion { UpdateCard(release: v) }
                        switch model.set.tab {
                        case .click: ClickView()
                        case .sequence: SequenceView()
                        case .macro: MacroView()
                        case .settings: SettingsView(openPractice: openPractice)
                        }
                    }
                    .padding(.bottom, 16)
                }
            }
            .padding(.top, 14).padding(.trailing, 16)
            .disabled(!runner.isIdle)
        }
        .frame(minWidth: 760, minHeight: 520)
        .background(Backdrop())
        .environment(\.pal, model.pal)
        .tint(model.pal.accent)
        .preferredColorScheme(model.pal.light ? .light : .dark)
        .ignoresSafeArea()
    }
}

/// The big Start button, and the keys.
private struct SideView: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var runner: Runner
    @Environment(\.pal) private var pal
    let openPractice: () -> Void

    private var on: Bool { !runner.isIdle || model.recording }

    var body: some View {
        VStack(spacing: 12) {
            Spacer().frame(height: 34)
            Button { model.startOrStop() } label: {
                ZStack {
                    Circle().fill(on ? AnyShapeStyle(Pal.dangerGradient) : AnyShapeStyle(pal.gradient))
                    VStack(spacing: 4) {
                        Text(title).font(.system(size: 25, weight: .medium)).lineLimit(1).minimumScaleFactor(0.5)
                        Text(model.set.startKey.text).font(.system(size: 12, weight: .medium)).opacity(0.85)
                    }
                    .foregroundColor(.white).padding(10)
                }
                .frame(width: 136, height: 136)
                .padding(9)
                .background(Circle().fill(pal.chip))
                .overlay(Circle().strokeBorder(pal.line))
                .contentShape(Circle())
            }
            .buttonStyle(.plain)
            .accessibilityIdentifier("start")
            .accessibilityLabel(on ? "Stop" : "Start")

            Text("\(runner.count)").font(.system(size: 32, weight: .light).monospacedDigit()).foregroundStyle(pal.gradient)
                .accessibilityIdentifier("count")
            Text(model.set.tab == .macro ? "clicks and keys" : "clicks").font(.system(size: 12)).foregroundColor(pal.muted).padding(.top, -10)
            Text(line).font(.system(size: 13)).foregroundColor(pal.muted).multilineTextAlignment(.center)
                .fixedSize(horizontal: false, vertical: true).frame(minHeight: 48, alignment: .top)
                .accessibilityIdentifier("status")
            if runner.state == .running || runner.state == .paused {
                Button(runner.state == .paused ? "Resume" : "Pause") { runner.togglePause() }.buttonStyle(ChipStyle())
            }
            Spacer()
            VStack(alignment: .leading, spacing: 7) {
                key(model.set.startKey, "Start / Stop")
                key(model.set.pauseKey, "Pause / Resume")
                key(model.set.spotKey, "Set fixed spot")
                key(model.set.addKey, "Add spot or step")
            }
            Text("On a MacBook, hold fn with the F keys.").font(.system(size: 11)).foregroundColor(pal.faint).multilineTextAlignment(.center)
            Button("Practice pad", action: openPractice).buttonStyle(ChipStyle()).padding(.bottom, 16)
        }
        .padding(.horizontal, 18)
    }

    private var title: String {
        if model.recording { return "STOP" }
        switch runner.state {
        case .idle: return "START"
        case .soon(let n): return "\(n)"
        default: return "STOP"
        }
    }

    private var line: String {
        if model.recording { return "Recording: \(model.recorded) things heard. Press \(model.set.startKey.text) to stop." }
        if !runner.isIdle { return runner.state == .paused ? "Paused" : runner.status.isEmpty ? "Clicking" : runner.status }
        if !model.message.isEmpty { return model.message }
        return runner.status.isEmpty ? "Ready. Press Start or \(model.set.startKey.text)." : runner.status
    }

    private func key(_ k: Hotkey, _ what: String) -> some View {
        HStack(spacing: 10) {
            Text(k.text).font(.system(size: 11, weight: .medium)).foregroundColor(pal.text)
                .frame(minWidth: 34, minHeight: 22).padding(.horizontal, 4)
                .background(RoundedRectangle(cornerRadius: 6).fill(pal.chip)).overlay(RoundedRectangle(cornerRadius: 6).strokeBorder(pal.line))
            Text(what).font(.system(size: 12)).foregroundColor(pal.muted)
        }
        .accessibilityElement(children: .combine)
    }
}

private struct PermissionCard: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.pal) private var pal
    var body: some View {
        VStack(alignment: .leading, spacing: 9) {
            Label("One switch first", systemImage: "hand.raised.fill").font(.system(size: 14, weight: .semibold)).foregroundColor(pal.text)
            Note("macOS only lets an app click for you after you allow it. Autoclicker uses it for clicks, keys and recording, and nothing leaves your Mac.")
            ForEach(Array(Permission.steps.enumerated()), id: \.offset) { i, s in Note("\(i + 1). \(s)") }
            Button("Open Settings") { Permission.ask() }.buttonStyle(ChipStyle(look: .filled))
        }
        .padding(14)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 14).fill(Color.yellow.opacity(pal.light ? 0.25 : 0.12)))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(Color.yellow.opacity(0.6)))
        .accessibilityIdentifier("permission")
    }
}

private struct UpdateCard: View {
    @EnvironmentObject var model: AppModel
    let release: Updates.Release
    var body: some View {
        Card("VERSION \(release.version) IS OUT") {
            HStack {
                Note("You have \(Updates.current). Your settings are kept.")
                Spacer()
                Button("Later") { model.newVersion = nil }.buttonStyle(ChipStyle())
                Button("Get it") { NSWorkspace.shared.open(release.page) }.buttonStyle(ChipStyle(look: .filled))
            }
        }
    }
}

private struct SummaryCard: View {
    @Environment(\.pal) private var pal
    let text: String
    var body: some View {
        HStack(spacing: 12) {
            Image(systemName: "play.circle.fill").font(.system(size: 26)).foregroundStyle(pal.gradient).accessibilityHidden(true)
            Text(text).font(.system(size: 13)).foregroundColor(pal.text).fixedSize(horizontal: false, vertical: true)
            Spacer(minLength: 0)
        }
        .padding(14)
        .background(RoundedRectangle(cornerRadius: 14).fill(pal.glass))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(pal.gradient, lineWidth: 1.5))
        .accessibilityIdentifier("summary")
    }
}

private struct ShowSpots: View {
    @EnvironmentObject var model: AppModel
    var body: some View {
        Button { model.setMarkers(!model.showsMarkers) } label: { Label(model.showsMarkers ? "Hide spots" : "Show spots", systemImage: "eye") }
            .buttonStyle(ChipStyle())
    }
}

// MARK: Click

private struct ClickView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.pal) private var pal
    private let rates: [Double] = [1, 5, 10, 20, 50, 100]

    var body: some View {
        let c = model.set.click
        SummaryCard(text: Summary.click(c, touch: false))
        Card("WHAT TO CLICK", side: { if c.place != .follow { ShowSpots() } }) {
            Choice($model.set.click.place, [(.follow, "Follow mouse"), (.spot, "Fixed spot"), (.area, "Area")])
            switch c.place {
            case .follow: Note("Clicks wherever your cursor is.")
            case .spot:
                Row(c.spot.map { "Clicks at \(Int($0.x)), \(Int($0.y))" } ?? "No spot yet", note: "Or point at it and press \(model.set.spotKey.text)") {
                    Button("Pick spot") { model.pickSpot { model.set.click.spot = $0 } }.buttonStyle(ChipStyle())
                }
            case .area:
                Row(c.area.map { "\(Int($0.w)) × \(Int($0.h)) at \(Int($0.x)), \(Int($0.y))" } ?? "No area yet") {
                    Button("Pick area") { model.pickArea { model.set.click.area = $0 } }.buttonStyle(ChipStyle())
                }
                Row("Way through it") { Choice($model.set.click.path, [(.random, "Random"), (.rows, "Rows"), (.zigzag, "Zigzag")]).frame(width: 260) }
                if c.path != .random { Row("Space between two clicks") { Number("Space between two clicks", $model.set.click.gap, 1...1000, step: 5, unit: "px").frame(width: 150) } }
            }
            Row("Button") { Choice($model.set.click.button, [(.left, "Left"), (.right, "Right"), (.middle, "Middle")]).frame(width: 260) }
            Row("Kind") { Choice($model.set.click.kind, [(.single, "Single"), (.double, "Double"), (.hold, "Hold")]).frame(width: 260) }
            if c.kind == .hold { Row("Hold it for") { Number("Hold it for", $model.set.click.hold, 1...600_000, step: 100, unit: "ms").frame(width: 170) } }
        }
        Card("SPEED") {
            HStack(spacing: 10) {
                if c.perSecond { Number("Clicks per second", $model.set.click.rate, 0.1...Limits.perSecond) }
                else { Number("Delay", $model.set.click.delay, 5...86_400_000, step: 10) }
                Choice($model.set.click.perSecond, [(true, "per second"), (false, "ms delay")]).frame(width: 220)
            }
            HStack(spacing: 6) {
                ForEach(rates, id: \.self) { r in
                    Button("\(Int(r))/s") { model.set.click.perSecond = true; model.set.click.rate = r }
                        .buttonStyle(ChipStyle(look: c.perSecond && c.rate == r ? .filled : .plain))
                }
            }
            if 1000 / c.interval > Limits.human {
                Label("Faster than a human can click. Games may flag that: 20 per second or less is safer.", systemImage: "exclamationmark.triangle.fill")
                    .font(.system(size: 12)).foregroundColor(pal.kinds[2]).fixedSize(horizontal: false, vertical: true)
            } else { Note("One click every \(timeText(c.interval))") }
        }
        Card("LIKE A HUMAN") {
            Row("Random extra wait", note: "0 to this long, after each click") { Number("Random extra wait", $model.set.click.random, 0...60_000, step: 10, unit: "ms").frame(width: 160) }
            if c.place == .spot { Row("Spread", note: "Lands up to this far from the spot") { Number("Spread", $model.set.click.spread, 0...500, unit: "px").frame(width: 160) } }
            Switch("Short breaks", $model.set.click.breaks)
            if c.breaks {
                Row("After this many clicks") { Number("Break after", $model.set.click.breakAfter, 1...100_000, step: 10).frame(width: 160) }
                Row("Rest for") { Number("Rest for", $model.set.click.breakFor, 0...3_600_000, step: 500, unit: "ms").frame(width: 160) }
            }
        }
        Card("WHEN TO STOP") {
            Choice($model.set.click.stop, [(.never, "Until I stop it"), (.count, "After clicks"), (.time, "After a time")])
            if c.stop == .count { Row("Clicks") { Number("Clicks", $model.set.click.stopCount, 1...10_000_000, step: 10).frame(width: 170) } }
            if c.stop == .time { Row("Seconds") { Number("Seconds", $model.set.click.stopSeconds, 1...86_400, step: 10, unit: "s").frame(width: 170) } }
        }
    }
}

// MARK: Lists of sequences and macros

private struct Names: View {
    let names: [String]
    @Binding var index: Int
    @Binding var name: String
    let add: () -> Void, copy: () -> Void, remove: () -> Void
    @Environment(\.pal) private var pal

    var body: some View {
        HStack(spacing: 8) {
            Picker("Which one", selection: $index) { ForEach(Array(names.enumerated()), id: \.offset) { Text($1).tag($0) } }
                .labelsHidden().frame(maxWidth: 170)
            TextField("Name", text: $name).textFieldStyle(.plain).foregroundColor(pal.text).padding(.horizontal, 8).frame(height: 30)
                .background(RoundedRectangle(cornerRadius: 8).fill(pal.chip)).overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(pal.line))
            Button("New", action: add).buttonStyle(ChipStyle())
            Button("Copy", action: copy).buttonStyle(ChipStyle())
            Button("Delete", action: remove).buttonStyle(ChipStyle())
        }
    }
}

private func freeName(_ want: String, _ all: [String]) -> String {
    (1...).lazy.map { "\(want) \($0)" }.first { !all.contains($0) }!
}

/// Buttons at the end of a row in a list.
private struct RowTools: View {
    @Environment(\.pal) private var pal
    let what: String
    let up: (() -> Void)?, down: (() -> Void)?
    let copy: () -> Void, remove: () -> Void
    var body: some View {
        HStack(spacing: 2) {
            tool("chevron.up", "Move \(what) up", up)
            tool("chevron.down", "Move \(what) down", down)
            tool("plus.square.on.square", "Copy \(what)", copy)
            tool("trash", "Delete \(what)", remove)
        }
    }
    private func tool(_ icon: String, _ label: String, _ act: (() -> Void)?) -> some View {
        Button { act?() } label: { Image(systemName: icon).font(.system(size: 12)).foregroundColor(pal.muted).frame(width: 26, height: 26).contentShape(Rectangle()) }
            .buttonStyle(.plain).disabled(act == nil).opacity(act == nil ? 0.3 : 1).help(label).accessibilityLabel(label)
    }
}

private struct ListRow<Editor: View>: View {
    @EnvironmentObject var model: AppModel
    @EnvironmentObject var runner: Runner
    @Environment(\.pal) private var pal
    let id: UUID, nr: Int, title: String, detail: String, color: Color
    @Binding var off: Bool
    let tools: RowTools
    @ViewBuilder let editor: () -> Editor

    var body: some View {
        let open = model.editing == id
        VStack(alignment: .leading, spacing: 10) {
            HStack(spacing: 10) {
                Button { model.editing = open ? nil : id } label: {
                    HStack(spacing: 10) {
                        Text("\(nr)").font(.system(size: 12, weight: .bold)).foregroundColor(color).frame(width: 24)
                        VStack(alignment: .leading, spacing: 1) {
                            Text(title).font(.system(size: 13, weight: .medium)).foregroundColor(pal.text).lineLimit(1)
                            if !detail.isEmpty { Text(detail).font(.system(size: 11)).foregroundColor(pal.faint).lineLimit(1) }
                        }
                        Spacer(minLength: 0)
                    }
                    .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityHint(open ? "Closes its settings" : "Opens its settings")
                Toggle("On", isOn: Binding(get: { !off }, set: { off = !$0 })).labelsHidden().toggleStyle(.checkbox)
                    .help("Turn it off to leave it out").accessibilityLabel("Use \(title)")
                tools
            }
            .opacity(off ? 0.5 : 1)
            if open { editor() }
        }
        .padding(.horizontal, 10).padding(.vertical, 7)
        .background(RoundedRectangle(cornerRadius: 9).fill(pal.chip))
        .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(runner.spot == id || open ? pal.accent : pal.line))
    }
}

private struct ListTools {
    static func make<T: Identifiable>(_ what: String, _ list: Binding<[T]>, _ i: Int, copyOf: @escaping (T) -> T) -> RowTools {
        RowTools(what: "\(what) \(i + 1)",
                 up: i > 0 ? { list.wrappedValue.swapAt(i, i - 1) } : nil,
                 down: i + 1 < list.wrappedValue.count ? { list.wrappedValue.swapAt(i, i + 1) } : nil,
                 copy: { list.wrappedValue.insert(copyOf(list.wrappedValue[i]), at: i + 1) },
                 remove: { list.wrappedValue.remove(at: i) })
    }
}

// MARK: Sequence

private struct SequenceView: View {
    @EnvironmentObject var model: AppModel

    var body: some View {
        let q = model.sequence
        SummaryCard(text: Summary.sequence(q))
        Card("SPOTS", side: {
            HStack(spacing: 8) {
                ShowSpots()
                Button { model.pickSpot { model.sequence.spots.append(Spot(x: $0.x, y: $0.y)) } } label: { Label("Add spot", systemImage: "plus") }
                    .buttonStyle(ChipStyle(look: .filled))
            }
        }) {
            Names(names: model.set.sequences.map(\.name), index: $model.set.sequence, name: $model.sequence.name, add: {
                var n = Sequence()
                n.name = freeName("Sequence", model.set.sequences.map(\.name))
                model.set.sequences.append(n)
                model.set.sequence = model.set.sequences.count - 1
            }, copy: {
                var n = model.sequence
                n.id = UUID()
                n.name = freeName(n.name + " copy", model.set.sequences.map(\.name))
                n.spots = n.spots.map { var s = $0; s.id = UUID(); return s }
                model.set.sequences.append(n)
                model.set.sequence = model.set.sequences.count - 1
            }, remove: {
                var all = model.set.sequences
                all.remove(at: model.set.sequence)
                model.set.sequences = all.isEmpty ? [Sequence()] : all
                model.set.sequence = max(0, model.set.sequence - 1)
            })
            if q.spots.isEmpty { Note("Press Add spot, or point at a place in your game and press \(model.set.addKey.text). Do that for each spot, in the order you want them clicked.") }
            ForEach(Array(q.spots.enumerated()), id: \.element.id) { i, s in
                ListRow(id: s.id, nr: i + 1, title: title(s), detail: detail(s), color: color(s), off: spot(s.id).off,
                        tools: ListTools.make("spot", $model.sequence.spots, i) { var c = $0; c.id = UUID(); return c }) { SpotEditor(spot: spot(s.id)) }
            }
        }
        Card("THE WHOLE SEQUENCE") {
            Row("Order") { Choice($model.sequence.order, [(.inOrder, "In order"), (.shuffle, "Shuffle"), (.thereAndBack, "There and back"), (.oneOfThem, "Any one")]).frame(maxWidth: 380) }
            Row("Speed") { Choice($model.sequence.speed, [(0.5, "0.5x"), (1, "1x"), (2, "2x"), (4, "4x")]).frame(width: 260) }
            Row("Wait between rounds") { Number("Wait between rounds", $model.sequence.gap, 0...86_400_000, step: 100, unit: "ms").frame(width: 170) }
            Row("Spread", note: "Lands up to this far from each spot") { Number("Spread", $model.sequence.spread, 0...500, unit: "px").frame(width: 170) }
            Choice($model.sequence.stop, [(.never, "Until I stop it"), (.rounds, "After rounds"), (.time, "After a time")])
            if q.stop == .rounds { Row("Rounds") { Number("Rounds", $model.sequence.rounds, 1...1_000_000).frame(width: 170) } }
            if q.stop == .time { Row("Seconds") { Number("Seconds", $model.sequence.seconds, 1...86_400, step: 10, unit: "s").frame(width: 170) } }
        }
    }

    /// By its id, not its place: a row that was just deleted may still ask once.
    private func spot(_ id: UUID) -> Binding<Spot> {
        Binding(get: { model.sequence.spots.first { $0.id == id } ?? Spot() },
                set: { new in if let i = model.sequence.spots.firstIndex(where: { $0.id == id }) { model.sequence.spots[i] = new } })
    }
    @Environment(\.pal) private var pal
    private func color(_ s: Spot) -> Color {
        switch s.when {
        case .inTurn: return pal.kinds[0]
        case .clock: return pal.kinds[2]
        case .start, .end: return pal.kinds[3]
        }
    }
    private func title(_ s: Spot) -> String {
        let name = s.name.isEmpty ? (s.slide == nil ? "Click" : "Slide") : s.name
        return name + (s.times > 1 ? " ×\(s.times)" : "")
    }
    private func detail(_ s: Spot) -> String {
        var d = ["at \(Int(s.x)), \(Int(s.y))"]
        switch s.when {
        case .inTurn: d.append("then wait \(timeText(Double(s.wait)))" + (s.waitMax > s.wait ? " to \(timeText(Double(s.waitMax)))" : ""))
        case .start: d.append("once at the start")
        case .end: d.append("once at the end")
        case .clock: d.append("every \(timeText(Double(s.clock) * 1000))")
        }
        if s.every > 1 && s.when == .inTurn { d.append("every \(s.every) rounds") }
        if s.chance < 100 { d.append("\(s.chance)% of the time") }
        return d.joined(separator: " · ")
    }
}

private struct SpotEditor: View {
    @EnvironmentObject var model: AppModel
    @Binding var spot: Spot
    var body: some View {
        VStack(spacing: 9) {
            Row("Name") { TextField("Click", text: $spot.name).textFieldStyle(.roundedBorder).frame(width: 220) }
            Row("Place") {
                HStack(spacing: 6) {
                    Number("Across", $spot.x, -20_000...20_000).frame(width: 125)
                    Number("Down", $spot.y, -20_000...20_000).frame(width: 125)
                    Button("Pick") { model.pickSpot { spot.x = $0.x; spot.y = $0.y } }.buttonStyle(ChipStyle())
                }
            }
            Row("When") { Choice($spot.when, [(.inTurn, "In its turn"), (.clock, "Own clock"), (.start, "Start"), (.end, "End")]).frame(width: 340) }
            if spot.when == .clock { Row("Every") { Number("Every", $spot.clock, 1...86_400, unit: "s").frame(width: 170) } }
            Row("Then wait") {
                HStack(spacing: 6) {
                    Number("Then wait", $spot.wait, 0...86_400_000, step: 100, unit: "ms").frame(width: 165)
                    Note("up to")
                    Number("Longest wait", $spot.waitMax, 0...86_400_000, step: 100, unit: "ms").frame(width: 165)
                }
            }
            Row("Clicks each time") { Number("Clicks each time", $spot.times, 1...100_000).frame(width: 170) }
            if spot.when == .inTurn { Row("Every this many rounds") { Number("Every this many rounds", $spot.every, 1...100_000).frame(width: 170) } }
            if spot.when == .inTurn || spot.when == .clock { Row("Chance") { Number("Chance", $spot.chance, 1...100, step: 5, unit: "%").frame(width: 170) } }
            Row("Button") { Choice($spot.button, [(.left, "Left"), (.right, "Right"), (.middle, "Middle")]).frame(width: 260) }
            Row(spot.slide == nil ? "Hold the button for" : "The slide takes") { Number("Press", $spot.press, 1...600_000, step: 10, unit: "ms").frame(width: 170) }
            Row("Slide", note: spot.slide.map { "to \(Int($0.x)), \(Int($0.y))" } ?? "Press, move, and let go somewhere else") {
                HStack {
                    if spot.slide != nil { Button("No slide") { spot.slide = nil }.buttonStyle(ChipStyle()) }
                    Button("Draw it") { model.pickLine { a, b in spot.x = a.x; spot.y = a.y; spot.slide = b; spot.press = max(spot.press, 300) } }.buttonStyle(ChipStyle())
                }
            }
        }
    }
}

// MARK: Macro

private struct MacroView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.pal) private var pal

    var body: some View {
        let m = model.macro
        Card("MACRO", side: {
            HStack(spacing: 8) {
                ShowSpots()
                Menu {
                    Button("Click") { model.pickSpot { add(.click, $0) } }
                    Button("Drag") { model.pickLine { a, b in var s = Step(.drag); s.x = a.x; s.y = a.y; s.x2 = b.x; s.y2 = b.y; add(s) } }
                    Button("Move the mouse") { model.pickSpot { add(.move, $0) } }
                    Button("Scroll") { model.pickSpot { var s = Step(.scroll); s.x = $0.x; s.y = $0.y; s.y2 = -300; add(s) } }
                    Divider()
                    Button("Press a key") { var s = Step(.key); s.key = 49; s.keyName = "Space"; add(s) }
                    Button("Hold a key down") { var s = Step(.keyDown); s.key = 13; s.keyName = "W"; add(s) }
                    Button("Let go of a key") { var s = Step(.keyUp); s.key = 13; s.keyName = "W"; add(s) }
                    Button("Type text") { var s = Step(.text); s.text = "hello"; add(s) }
                    Divider()
                    Button("Wait") { add(Step(.wait)) }
                } label: { Text("Add step") }
                    .frame(width: 105)
                Button { model.record() } label: { Label("Record", systemImage: "record.circle") }.buttonStyle(ChipStyle(look: .danger))
                    .accessibilityIdentifier("record")
            }
        }) {
            Names(names: model.set.macros.map(\.name), index: $model.set.macro, name: $model.macro.name, add: {
                var n = Macro()
                n.name = freeName("Macro", model.set.macros.map(\.name))
                model.set.macros.append(n)
                model.set.macro = model.set.macros.count - 1
            }, copy: {
                var n = model.macro
                n.id = UUID()
                n.name = freeName(n.name + " copy", model.set.macros.map(\.name))
                n.steps = n.steps.map { var s = $0; s.id = UUID(); return s }
                model.set.macros.append(n)
                model.set.macro = model.set.macros.count - 1
            }, remove: {
                var all = model.set.macros
                all.remove(at: model.set.macro)
                model.set.macros = all.isEmpty ? [Macro()] : all
                model.set.macro = max(0, model.set.macro - 1)
            })
            if m.steps.isEmpty { Note("Press Record, then play in your game. Your clicks, drags, scrolls and keys are kept with their real timing. Press \(model.set.startKey.text) to finish.") }
            else {
                HStack {
                    Note("\(m.steps.count) steps")
                    Spacer()
                    Button("Clear all") { model.macro.steps = [] }.buttonStyle(ChipStyle())
                }
            }
            LazyVStack(spacing: 6) {
                ForEach(Array(m.steps.enumerated()), id: \.element.id) { i, s in
                    ListRow(id: s.id, nr: i + 1, title: s.title, detail: s.detail, color: color(s), off: step(s.id).off,
                            tools: ListTools.make("step", $model.macro.steps, i) { var c = $0; c.id = UUID(); return c }) { StepEditor(step: step(s.id)) }
                }
            }
        }
        Card("HOW TO PLAY IT") {
            Row("Play it", note: m.repeats == 0 ? "Until you stop it" : "") {
                HStack {
                    Button("Forever") { model.macro.repeats = m.repeats == 0 ? 1 : 0 }.buttonStyle(ChipStyle(look: m.repeats == 0 ? .filled : .plain))
                    if m.repeats > 0 { Number("Times", $model.macro.repeats, 1...1_000_000, unit: "times").frame(width: 170) }
                }
            }
            Row("Wait between repeats") { Number("Wait between repeats", $model.macro.gap, 0...86_400_000, step: 100, unit: "ms").frame(width: 170) }
            Row("Speed") { Choice($model.macro.speed, [(0.5, "0.5x"), (1, "1x"), (2, "2x"), (4, "4x")]).frame(width: 260) }
        }
    }

    private func add(_ s: Step) { model.macro.steps.append(s); model.editing = s.id }
    private func add(_ k: Step.Kind, _ p: Point) { var s = Step(k); s.x = p.x; s.y = p.y; add(s) }
    private func step(_ id: UUID) -> Binding<Step> {
        Binding(get: { model.macro.steps.first { $0.id == id } ?? Step(.wait) },
                set: { new in if let i = model.macro.steps.firstIndex(where: { $0.id == id }) { model.macro.steps[i] = new } })
    }
    private func color(_ s: Step) -> Color { s.kind == .wait ? pal.kinds[2] : s.hasKey || s.kind == .text ? pal.kinds[1] : pal.kinds[0] }
}

private struct StepEditor: View {
    @EnvironmentObject var model: AppModel
    @Binding var step: Step

    var body: some View {
        VStack(spacing: 9) {
            if step.hasSpot {
                Row("Place") {
                    HStack(spacing: 6) {
                        Number("Across", $step.x, -20_000...20_000).frame(width: 125)
                        Number("Down", $step.y, -20_000...20_000).frame(width: 125)
                        Button("Pick") {
                            if step.kind == .drag { model.pickLine { a, b in step.x = a.x; step.y = a.y; step.x2 = b.x; step.y2 = b.y } }
                            else { model.pickSpot { step.x = $0.x; step.y = $0.y } }
                        }.buttonStyle(ChipStyle())
                    }
                }
            }
            if step.kind == .drag {
                Row("Ends at") {
                    HStack(spacing: 6) {
                        Number("Ends across", $step.x2, -20_000...20_000).frame(width: 125)
                        Number("Ends down", $step.y2, -20_000...20_000).frame(width: 125)
                    }
                }
            }
            if step.kind == .scroll {
                Row("How far", note: "Below 0 is down") { Number("How far", $step.y2, -100_000...100_000, step: 50, unit: "px").frame(width: 170) }
            }
            if [.click, .mouseDown, .mouseUp, .drag].contains(step.kind) {
                Row("Button") { Choice($step.button, [(.left, "Left"), (.right, "Right"), (.middle, "Middle")]).frame(width: 260) }
            }
            if step.hasKey {
                Row("Key") {
                    KeyBox(text: Keys.symbols(step.mods) + step.keyName) { k in
                        step.key = k.key; step.keyName = k.name; step.mods = step.kind == .key ? k.mods : 0
                    }
                }
            }
            if step.kind == .text { Row("Text") { TextField("Text", text: $step.text).textFieldStyle(.roundedBorder).frame(width: 300) } }
            if [.click, .drag, .scroll, .key, .wait].contains(step.kind) {
                Row(step.kind == .wait ? "How long" : step.kind == .drag || step.kind == .scroll ? "Takes" : "Held for") {
                    Number("Time", $step.ms, 1...86_400_000, step: 10, unit: "ms").frame(width: 170)
                }
            }
            if step.hasTimes { Row("Times") { Number("Times", $step.times, 1...100_000).frame(width: 170) } }
        }
    }
}

/// Click it, then press a key.
struct KeyBox: View {
    @EnvironmentObject var model: AppModel
    let text: String
    let take: (Hotkey) -> Void
    @State private var monitor: Any?

    var body: some View {
        Button(monitor == nil ? text : "Press a key…") { monitor == nil ? listen() : stop() }
            .buttonStyle(ChipStyle(look: monitor == nil ? .plain : .filled))
            .onDisappear(perform: stop)
    }

    private func listen() {
        model.hotkeysOff(true)
        monitor = NSEvent.addLocalMonitorForEvents(matching: .keyDown) { e in
            let key = Int(e.keyCode)
            take(Hotkey(key: key, mods: Keys.mods(e), name: Keys.name(key, e.charactersIgnoringModifiers)))
            stop()
            return nil
        }
    }
    private func stop() {
        guard let monitor else { return }
        NSEvent.removeMonitor(monitor)
        self.monitor = nil
        model.hotkeysOff(false)
    }
}

// MARK: Settings

private struct SettingsView: View {
    @EnvironmentObject var model: AppModel
    @Environment(\.pal) private var pal
    let openPractice: () -> Void

    var body: some View {
        Card("THEME") { ThemeGrid(theme: $model.set.theme) }
        Card("KEYS") {
            key(0, "Start / Stop", $model.set.startKey)
            key(1, "Pause / Resume", $model.set.pauseKey)
            key(2, "Set fixed spot", $model.set.spotKey)
            key(3, "Add spot or step", $model.set.addKey)
            Note("They work while your game is in front. On a MacBook, hold fn with the F keys, or pick something like ⌃⌥S.")
        }
        Card("RUNS") {
            Row("Start delay", note: "When you press the Start button. \(model.set.startKey.text) starts at once.") { Number("Start delay", $model.set.startDelay, 0...60, unit: "s").frame(width: 140) }
            Switch("Emergency stop", note: "Push the mouse into the top left corner of the main screen and everything stops", $model.set.corner)
            Switch("Keep this window on top", $model.set.onTop)
            Row("Practice pad", note: "A place to try your clicks") { Button("Open", action: openPractice).buttonStyle(ChipStyle()) }
        }
        Card("ABOUT") {
            Row("Autoclicker \(Updates.current) for Mac", note: "\(model.set.total) clicks so far") { Button("Check for updates") { model.checkForUpdate(byHand: true) }.buttonStyle(ChipStyle()) }
            Switch("Look for a new version once a day", note: "It asks GitHub. That's the only time it goes online.", $model.set.checkUpdates)
            HStack {
                link("Website", "https://mundobadipt.github.io/Autoclicker/")
                link("Guide", "https://github.com/\(Updates.repo)/wiki")
                link("Report a bug", "https://github.com/\(Updates.repo)/issues/new")
            }
            Note("Play fair. Many online games don't allow autoclickers or macros, and some ban for it. Check each game's rules first.")
        }
    }

    private func key(_ i: Int, _ label: String, _ value: Binding<Hotkey>) -> some View {
        Row(label, note: model.takenKeys.contains(i) ? "Another app already uses this key. Pick another one." : "") {
            KeyBox(text: value.wrappedValue.text) { value.wrappedValue = $0 }
        }
    }
    private func link(_ t: String, _ url: String) -> some View { Button(t) { NSWorkspace.shared.open(URL(string: url)!) }.buttonStyle(ChipStyle()) }
}
