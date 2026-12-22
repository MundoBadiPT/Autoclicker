import SwiftUI

/// Soft color glows behind everything, like the Windows app.
struct Backdrop: View {
    @Environment(\.pal) private var pal
    var body: some View {
        GeometryReader { g in
            ZStack {
                pal.bg
                glow(pal.glow1, at: UnitPoint(x: 0.08, y: 0.05), g.size)
                glow(pal.glow2, at: UnitPoint(x: 1, y: 0.75), g.size)
                glow(pal.glow3, at: UnitPoint(x: 0.3, y: 1.08), g.size)
            }
        }
        .ignoresSafeArea()
        .accessibilityHidden(true)
    }
    private func glow(_ c: Color, at p: UnitPoint, _ size: CGSize) -> some View {
        RadialGradient(colors: [c.opacity(0.75), c.opacity(0)], center: p, startRadius: 0, endRadius: max(size.width, size.height) * 0.45)
    }
}

struct Card<Content: View, Side: View>: View {
    @Environment(\.pal) private var pal
    let title: String
    let side: Side
    let content: Content

    init(_ title: String, @ViewBuilder side: () -> Side, @ViewBuilder content: () -> Content) {
        self.title = title; self.side = side(); self.content = content()
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 12) {
            HStack(spacing: 8) {
                RoundedRectangle(cornerRadius: 2).fill(pal.gradient).frame(width: 4, height: 13)
                Text(title).font(.system(size: 12, weight: .semibold)).foregroundColor(pal.muted)
                    .accessibilityAddTraits(.isHeader)
                Spacer(minLength: 4)
                side
            }
            content
        }
        .padding(14)
        .frame(maxWidth: .infinity, alignment: .leading)
        .background(RoundedRectangle(cornerRadius: 14).fill(pal.glass))
        .overlay(RoundedRectangle(cornerRadius: 14).strokeBorder(pal.line))
    }
}

extension Card where Side == EmptyView {
    init(_ title: String, @ViewBuilder content: () -> Content) { self.init(title, side: { EmptyView() }, content: content) }
}

/// The app's button.
struct ChipStyle: ButtonStyle {
    enum Look { case plain, filled, danger }
    var look = Look.plain
    var tall = false

    func makeBody(configuration c: Configuration) -> some View { Face(c: c, look: look, tall: tall) }

    private struct Face: View {
        @Environment(\.pal) private var pal
        @Environment(\.isEnabled) private var enabled
        @State private var hot = false
        let c: ButtonStyleConfiguration
        let look: Look
        let tall: Bool

        var body: some View {
            c.label
                .font(.system(size: tall ? 15 : 13, weight: .medium))
                .foregroundColor(look == .plain ? pal.text : .white)
                .lineLimit(1)
                .padding(.horizontal, 12)
                .frame(minHeight: tall ? 44 : 30)
                .background(back)
                .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(look == .plain ? pal.line : .clear))
                .contentShape(RoundedRectangle(cornerRadius: 8))
                .opacity(!enabled ? 0.4 : c.isPressed ? 0.7 : 1)
                .onHover { hot = $0 }
        }
        @ViewBuilder private var back: some View {
            let r = RoundedRectangle(cornerRadius: 8)
            switch look {
            case .plain: r.fill(hot ? pal.chipHover : pal.chip)
            case .filled: r.fill(pal.gradient)
            case .danger: r.fill(Pal.dangerGradient)
            }
        }
    }
}

/// A row of choices, one of them on.
struct Choice<T: Hashable>: View {
    @Environment(\.pal) private var pal
    @Binding var value: T
    let options: [(T, String)]
    init(_ value: Binding<T>, _ options: [(T, String)]) { _value = value; self.options = options }

    var body: some View {
        HStack(spacing: 3) {
            ForEach(options, id: \.0) { o in
                let on = o.0 == value
                Button { value = o.0 } label: {
                    Text(o.1).font(.system(size: 13, weight: on ? .semibold : .regular))
                        .foregroundColor(on ? .white : pal.muted)
                        .lineLimit(1).minimumScaleFactor(0.75)
                        .frame(maxWidth: .infinity, minHeight: 28)
                        .padding(.horizontal, 6)
                        .background(RoundedRectangle(cornerRadius: 7).fill(on ? AnyShapeStyle(pal.gradient) : AnyShapeStyle(Color.clear)))
                        .contentShape(Rectangle())
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(on ? .isSelected : [])
            }
        }
        .padding(3)
        .background(RoundedRectangle(cornerRadius: 9).fill(pal.chip))
        .overlay(RoundedRectangle(cornerRadius: 9).strokeBorder(pal.line))
    }
}

/// A number you can type, with − and +.
struct Number: View {
    @Environment(\.pal) private var pal
    let label: String
    @Binding var value: Double
    let range: ClosedRange<Double>
    var step = 1.0
    var unit = ""
    @State private var typed = ""
    @FocusState private var typing: Bool

    init(_ label: String, _ value: Binding<Double>, _ range: ClosedRange<Double>, step: Double = 1, unit: String = "") {
        self.label = label; _value = value; self.range = range; self.step = step; self.unit = unit
    }
    init(_ label: String, _ value: Binding<Int>, _ range: ClosedRange<Int>, step: Int = 1, unit: String = "") {
        self.init(label, Binding(get: { Double(value.wrappedValue) }, set: { value.wrappedValue = Int($0.rounded()) }),
                  Double(range.lowerBound)...Double(range.upperBound), step: Double(step), unit: unit)
    }

    var body: some View {
        HStack(spacing: 0) {
            nudge("minus", -step, "Less")
            TextField("", text: $typed)
                .textFieldStyle(.plain)
                .multilineTextAlignment(.center)
                .font(.system(size: 14).monospacedDigit())
                .foregroundColor(pal.text)
                .focused($typing)
                #if os(iOS)
                .keyboardType(.decimalPad)
                #endif
                .frame(minWidth: 44)
                .accessibilityLabel(label)
                .onSubmit(take)
                .onChange(of: typing) { if !$0 { take() } }
                .onChange(of: typed) { t in
                    // counts at once while it's typed, so Start never uses an old number
                    if typing, let v = parse(t), range.contains(v), v != value { value = v }
                }
                .onChange(of: value) { _ in if !typing { typed = text } }
                .onAppear { typed = text }
            if !unit.isEmpty { Text(unit).font(.system(size: 12)).foregroundColor(pal.faint).padding(.trailing, 4) }
            nudge("plus", step, "More")
        }
        .frame(height: 30)
        .background(RoundedRectangle(cornerRadius: 8).fill(pal.chip))
        .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(typing ? pal.accent : pal.line))
    }

    private var text: String { value == value.rounded() ? String(Int(value)) : String(format: "%g", value) }
    private func parse(_ s: String) -> Double? { Double(s.replacingOccurrences(of: ",", with: ".").trimmingCharacters(in: .whitespaces)) }
    private func take() {
        if let v = parse(typed) { value = min(max(v, range.lowerBound), range.upperBound) }
        typed = text
    }
    private func nudge(_ icon: String, _ by: Double, _ what: String) -> some View {
        Button {
            typing = false
            value = min(max(value + by, range.lowerBound), range.upperBound)
            typed = text
        } label: {
            Image(systemName: icon).font(.system(size: 11, weight: .bold)).foregroundColor(pal.muted)
                .frame(width: 28, height: 30).contentShape(Rectangle())
        }
        .buttonStyle(.plain)
        .accessibilityLabel("\(what): \(label)")
    }
}

/// A label on the left and something to set on the right.
struct Row<Content: View>: View {
    @Environment(\.pal) private var pal
    let label: String, note: String
    let content: Content
    init(_ label: String, note: String = "", @ViewBuilder content: () -> Content) { self.label = label; self.note = note; self.content = content() }
    var body: some View {
        HStack(spacing: 10) {
            VStack(alignment: .leading, spacing: 2) {
                Text(label).font(.system(size: 13)).foregroundColor(pal.text)
                if !note.isEmpty { Text(note).font(.system(size: 11)).foregroundColor(pal.faint).fixedSize(horizontal: false, vertical: true) }
            }
            Spacer(minLength: 8)
            content
        }
    }
}

struct Switch: View {
    @Environment(\.pal) private var pal
    let label: String, note: String
    @Binding var on: Bool
    init(_ label: String, note: String = "", _ on: Binding<Bool>) { self.label = label; self.note = note; _on = on }
    var body: some View {
        Row(label, note: note) { Toggle(label, isOn: $on).labelsHidden().toggleStyle(.switch).tint(pal.accent) }
    }
}

struct Note: View {
    @Environment(\.pal) private var pal
    let text: String
    init(_ text: String) { self.text = text }
    var body: some View { Text(text).font(.system(size: 12)).foregroundColor(pal.muted).fixedSize(horizontal: false, vertical: true) }
}

/// Which theme.
struct ThemeGrid: View {
    @Environment(\.pal) private var pal
    @Binding var theme: Int
    var body: some View {
        LazyVGrid(columns: [GridItem(.adaptive(minimum: 84), spacing: 8)], spacing: 8) {
            ForEach(Pal.themes) { t in
                Button { theme = t.id } label: {
                    HStack(spacing: 6) {
                        Circle().fill(t.gradient).frame(width: 12, height: 12)
                        Text(t.name).font(.system(size: 12)).foregroundColor(t.text).lineLimit(1).minimumScaleFactor(0.8)
                    }
                    .frame(maxWidth: .infinity, minHeight: 30)
                    .background(RoundedRectangle(cornerRadius: 8).fill(t.bg))
                    .overlay(RoundedRectangle(cornerRadius: 8).strokeBorder(theme == t.id ? pal.accent : pal.line, lineWidth: theme == t.id ? 2 : 1))
                }
                .buttonStyle(.plain)
                .accessibilityAddTraits(theme == t.id ? .isSelected : [])
            }
        }
    }
}

/// "Click", "Sequence" and the like say in one sentence what Start will do.
enum Summary {
    static func click(_ c: ClickSettings, touch: Bool) -> String {
        let verb: String
        switch c.kind {
        case .single: verb = touch ? "tap" : c.button == .left ? "left-click" : c.button == .right ? "right-click" : "middle-click"
        case .double: verb = touch ? "double tap" : "double-click"
        case .hold: verb = "press for \(timeText(Double(c.hold)))"
        }
        let place: String
        switch c.place {
        case .follow: place = "wherever your mouse is"
        case .spot: place = c.spot.map { touch ? "on your spot" : "at \(Int($0.x)), \(Int($0.y))" } ?? "on a spot you pick"
        case .area: place = "all over your area"
        }
        let often = c.interval < 1000 ? String(format: "%g per second", (10_000 / c.interval).rounded() / 10) : "every \(timeText(c.interval))"
        let end: String
        switch c.stop {
        case .never: end = "until you stop it"
        case .count: end = "\(c.stopCount) times"
        case .time: end = "for \(timeText(Double(c.stopSeconds) * 1000))"
        }
        return "Start will \(verb) \(place), \(often), \(end)."
    }

    static func sequence(_ s: Sequence) -> String {
        let n = s.spots.filter { !$0.off }.count
        if n == 0 { return "This sequence has no spots yet." }
        let end: String
        switch s.stop {
        case .never: end = "until you stop it"
        case .rounds: end = s.rounds == 1 ? "once" : "\(s.rounds) times"
        case .time: end = "for \(timeText(Double(s.seconds) * 1000))"
        }
        return "Start will play \(n) spot\(n == 1 ? "" : "s"), \(end)."
    }
}
