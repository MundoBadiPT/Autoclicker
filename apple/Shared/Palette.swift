import SwiftUI

/// Color themes. They match the Windows and Android apps' themes, in the same order (the place in the list is saved).
/// Generated from android/.../Pal.java, which comes from src/Common/Theme.cs.
struct Pal: Identifiable {
    let id: Int
    let name: String
    let light: Bool
    let accent, accent2: Color
    let kinds: [Color]
    let bg, card, text, muted, faint, switchOff, glow1, glow2, glow3, glass, chip, chipHover, line: Color

    private init(_ id: Int, _ name: String, light: Bool, accent a: Int, kinds: [UInt32], _ v: [UInt32]) {
        self.id = id; self.name = name; self.light = light
        accent = Color(argb: Pal.accents[a].0); accent2 = Color(argb: Pal.accents[a].1)
        self.kinds = kinds.map(Color.init(argb:))
        let c = v.map(Color.init(argb:))
        bg = c[0]; card = c[1]; text = c[2]; muted = c[3]; faint = c[4]; switchOff = c[5]
        glow1 = c[6]; glow2 = c[7]; glow3 = c[8]; glass = c[9]; chip = c[10]; chipHover = c[11]; line = c[12]
    }

    static let danger = Color(argb: 0xFFFF4D6D), danger2 = Color(argb: 0xFFFF8A5B)

    var gradient: LinearGradient { LinearGradient(colors: [accent, accent2], startPoint: .topLeading, endPoint: .bottomTrailing) }
    static let dangerGradient = LinearGradient(colors: [danger, danger2], startPoint: .topLeading, endPoint: .bottomTrailing)

    static func get(_ i: Int) -> Pal { themes.indices.contains(i) ? themes[i] : themes[0] }

    private static let accents: [(UInt32, UInt32)] = [
        (0xFF8B6BFF, 0xFF2FD3F0), // Purple
        (0xFF2563EB, 0xFF22D3EE), // Blue
        (0xFF10A36B, 0xFF84DC3C), // Green
        (0xFFC81E3C, 0xFFFF698C), // Red
        (0xFFEA580C, 0xFFFACC15), // Orange
        (0xFFFF4D8D, 0xFFFFB03B), // Pink
        (0xFF5B5BF0, 0xFF0EA5E9), // Indigo
        (0xFF00C8FF, 0xFFFF40D6), // Neon
        (0xFFF02848, 0xFFFFAA1E), // Ember
        (0xFF5E81AC, 0xFF88C0D0), // Arctic
        (0xFF65B40A, 0xFF14D296), // Lime
        (0xFFEC4899, 0xFFA855F7), // Rose
        (0xFF7C3AED, 0xFFEC4899), // Cosmic
        (0xFFCA8A04, 0xFFFAD66E), // Gold
        (0xFFFF5EC4, 0xFF00D6BE), // Vapor
    ]

    static let themes: [Pal] = [
        Pal(0, "Aurora", light: false, accent: 0, kinds: [0xFFA78BFA, 0xFF67E8F9, 0xFFFCD34D, 0xFF6EE7B7, 0xFFF9A8D4],
            [0xFF0B0D1A, 0xFF181A28, 0xFFF3F4FB, 0xFFA9AECB, 0xFF7C82A3, 0xFF3A3D54, 0xB67C5CFF, 0x8214B8D6, 0x75C026D3, 0x0FFFFFFF, 0x12FFFFFF, 0x22FFFFFF, 0x1FFFFFFF]),
        Pal(1, "AMOLED", light: false, accent: 1, kinds: [0xFFA78BFA, 0xFF67E8F9, 0xFFFCD34D, 0xFF6EE7B7, 0xFFF9A8D4],
            [0xFF000000, 0xFF0C0C0F, 0xFFF6F6FA, 0xFF9696A4, 0xFF6E6E7C, 0xFF30303A, 0x4E2563EB, 0x3422D3EE, 0x2E7C5CFF, 0x0AFFFFFF, 0x0EFFFFFF, 0x1CFFFFFF, 0x1AFFFFFF]),
        Pal(2, "Ocean", light: false, accent: 1, kinds: [0xFF7DD3FC, 0xFF5EEAD4, 0xFFFDE047, 0xFF86EFAC, 0xFFC4B5FD],
            [0xFF07131E, 0xFF0C1F2E, 0xFFE4F4FC, 0xFF80A8BE, 0xFF60849A, 0xFF26465C, 0x8F0EA5E9, 0x6822D3EE, 0x752563EB, 0x0EFFFFFF, 0x12FFFFFF, 0x20FFFFFF, 0x1EB4E6FF]),
        Pal(3, "Forest", light: false, accent: 2, kinds: [0xFF86EFAC, 0xFF67E8F9, 0xFFFDE047, 0xFFBEF264, 0xFFF9A8D4],
            [0xFF0A130F, 0xFF121F19, 0xFFE8F6ED, 0xFF8AAA96, 0xFF688473, 0xFF2E4639, 0x8210A36B, 0x4E84DC3C, 0x6814B8A6, 0x0EFFFFFF, 0x12FFFFFF, 0x20FFFFFF, 0x1EC8FFDC]),
        Pal(4, "Sunset", light: false, accent: 5, kinds: [0xFFFF8AB3, 0xFFFFC46B, 0xFFFDE68A, 0xFF86EFAC, 0xFFC4B5FD],
            [0xFF1A0B16, 0xFF281624, 0xFFFFF1F5, 0xFFE0B3C6, 0xFFB0849A, 0xFF56364C, 0xB6FF4D8D, 0x95FF9A3C, 0xA67C3AED, 0x12FFFFFF, 0x14FFFFFF, 0x24FFFFFF, 0x24FFFFFF]),
        Pal(5, "Frost", light: true, accent: 6, kinds: [0xFF4F46E5, 0xFF0369A1, 0xFFA16207, 0xFF047857, 0xFFBE185D],
            [0xFFEEF2FB, 0xFFF6F8FD, 0xFF141A2E, 0xFF4F5672, 0xFF6B7290, 0xFFC9CFDF, 0xFFA5B4FC, 0xF77DD3FC, 0xEAF9A8D4, 0x8CFFFFFF, 0xAAFFFFFF, 0xEBFFFFFF, 0x3C505A8C]),
        Pal(6, "Cyber", light: false, accent: 7, kinds: [0xFF00F0FF, 0xFFFF5ADC, 0xFFFFE14D, 0xFF39FF9F, 0xFF9D7BFF],
            [0xFF060810, 0xFF101420, 0xFFE6FBFF, 0xFF8FB6C4, 0xFF688C9C, 0xFF2C344C, 0x9600F0FF, 0x82FF2BD6, 0x6E5A3CFF, 0x0EFFFFFF, 0x12FFFFFF, 0x22FFFFFF, 0x2E00F0FF]),
        Pal(7, "Crimson", light: false, accent: 8, kinds: [0xFFFF6E82, 0xFFFFC45A, 0xFFFFE08A, 0xFF86EFAC, 0xFFFF8AC4],
            [0xFF100608, 0xFF200E11, 0xFFFFF0F1, 0xFFD6A0A7, 0xFFA4727A, 0xFF522830, 0x96FF2E4D, 0x6EFFB020, 0x7896143C, 0x10FFFFFF, 0x14FFFFFF, 0x24FFFFFF, 0x26FFB4B4]),
        Pal(8, "Nord", light: false, accent: 9, kinds: [0xFF96B9DE, 0xFF88C0D0, 0xFFEBCB8B, 0xFFA3BE8C, 0xFFB48EAD],
            [0xFF2E3440, 0xFF373E4C, 0xFFECEFF4, 0xFFC4CCDA, 0xFF9AA4B8, 0xFF4C566A, 0x5F88C0D0, 0x5581A1C1, 0x4BB48EAD, 0x0EFFFFFF, 0x12FFFFFF, 0x20FFFFFF, 0x22FFFFFF]),
        Pal(9, "Toxic", light: false, accent: 10, kinds: [0xFFB6FF2E, 0xFF19FFA3, 0xFFFFD23A, 0xFF4FD8FF, 0xFFFF7AD9],
            [0xFF060C06, 0xFF101A0E, 0xFFF2FFE2, 0xFFA3BF93, 0xFF7A966C, 0xFF304628, 0x82B6FF2E, 0x6919FFA3, 0x5A00A078, 0x0EFFFFFF, 0x12FFFFFF, 0x20FFFFFF, 0x28C8FF78]),
        Pal(10, "Candy", light: true, accent: 11, kinds: [0xFFBE185D, 0xFF7E22CE, 0xFFB45309, 0xFF047857, 0xFF0369A1],
            [0xFFFFF3F8, 0xFFFFF9FC, 0xFF3A1830, 0xFF80506C, 0xFF8C607A, 0xFFECCCDC, 0xC8FFAAD2, 0xAABEAAFF, 0xAAFFD68C, 0x8CFFFFFF, 0xAAFFFFFF, 0xEBFFFFFF, 0x3CA03C6E]),
        Pal(11, "Mint", light: true, accent: 2, kinds: [0xFF047857, 0xFF0369A1, 0xFFA16207, 0xFF6D28D9, 0xFFBE185D],
            [0xFFECF8F3, 0xFFF5FCF9, 0xFF102A20, 0xFF426858, 0xFF587A6A, 0xFFC4DCD0, 0xBE86EFAC, 0xAA7DD3FC, 0x96FDE047, 0x8CFFFFFF, 0xAAFFFFFF, 0xEBFFFFFF, 0x3C286E5A]),
        Pal(12, "Galaxy", light: false, accent: 12, kinds: [0xFFC4B5FD, 0xFF7DD3FC, 0xFFFDE047, 0xFF86EFAC, 0xFFF9A8D4],
            [0xFF0A0618, 0xFF16102C, 0xFFF4F0FF, 0xFFB6AADC, 0xFF887CB2, 0xFF3C3064, 0xA07C3AED, 0x78EC4899, 0x822563EB, 0x0FFFFFFF, 0x12FFFFFF, 0x22FFFFFF, 0x26C8B4FF]),
        Pal(13, "Royal", light: false, accent: 13, kinds: [0xFFFAD66E, 0xFFC4B5FD, 0xFFFDBA74, 0xFF86EFAC, 0xFFF9A8D4],
            [0xFF100A1A, 0xFF1E142C, 0xFFFFF8E8, 0xFFD4C0A0, 0xFFA08E76, 0xFF4C3A60, 0x8CA855F7, 0x78EAB308, 0x647C2D8C, 0x0FFFFFFF, 0x12FFFFFF, 0x22FFFFFF, 0x2CFAD66E]),
        Pal(14, "Lava", light: false, accent: 4, kinds: [0xFFFDBA74, 0xFFFCA5A5, 0xFFFDE047, 0xFF86EFAC, 0xFFF9A8D4],
            [0xFF140C0A, 0xFF241612, 0xFFFFF3EC, 0xFFDEB29C, 0xFFAA806C, 0xFF56362A, 0xA0F97316, 0x82EF4444, 0x78FACC15, 0x10FFFFFF, 0x14FFFFFF, 0x24FFFFFF, 0x28FFBE96]),
        Pal(15, "Vapor", light: false, accent: 14, kinds: [0xFFFF8ADC, 0xFF5EEAD4, 0xFFFDE68A, 0xFF86EFAC, 0xFFC4B5FD],
            [0xFF140A22, 0xFF221436, 0xFFFFF0FC, 0xFFD6B0DE, 0xFFA480B0, 0xFF523874, 0x96FF5EC4, 0x8200E5C8, 0x787C3AED, 0x10FFFFFF, 0x14FFFFFF, 0x24FFFFFF, 0x2CFF96E6]),
        Pal(16, "Ice", light: true, accent: 1, kinds: [0xFF0369A1, 0xFF0E7490, 0xFFA16207, 0xFF047857, 0xFF6D28D9],
            [0xFFECF6FC, 0xFFF6FBFE, 0xFF0C2234, 0xFF3C5E78, 0xFF54748C, 0xFFC2D8E8, 0xC87DD3FC, 0xB4A5F3FC, 0xA0BAE6FD, 0x8CFFFFFF, 0xAAFFFFFF, 0xEBFFFFFF, 0x3C286496]),
        Pal(17, "Peach", light: true, accent: 4, kinds: [0xFFC2410C, 0xFFBE185D, 0xFFA16207, 0xFF047857, 0xFF6D28D9],
            [0xFFFFF5EE, 0xFFFFFAF6, 0xFF3C1E12, 0xFF82543E, 0xFF8C624C, 0xFFECD2C2, 0xC8FDBA74, 0xB4FCA5A5, 0xAAFDE047, 0x8CFFFFFF, 0xAAFFFFFF, 0xEBFFFFFF, 0x3CA05A32]),
    ]
}

extension Color {
    init(argb v: UInt32) {
        self.init(.sRGB, red: Double(v >> 16 & 255) / 255, green: Double(v >> 8 & 255) / 255, blue: Double(v & 255) / 255,
                  opacity: Double(v >> 24 & 255) / 255)
    }
}

private struct PalKey: EnvironmentKey { static let defaultValue = Pal.get(0) }
extension EnvironmentValues {
    var pal: Pal {
        get { self[PalKey.self] }
        set { self[PalKey.self] = newValue }
    }
}
