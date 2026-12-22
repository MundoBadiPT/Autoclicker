import AppKit
import ApplicationServices

/// macOS only lets an app click for you after you allow it. Apple moved and renamed that list twice in macOS 27.
enum Permission {
    static var isOn: Bool { AXIsProcessTrusted() }

    private static var os: OperatingSystemVersion { ProcessInfo.processInfo.operatingSystemVersion }
    private static func from(_ major: Int, _ minor: Int) -> Bool { (os.majorVersion, os.minorVersion) >= (major, minor) }

    /// What the list is called on this Mac.
    static var listName: String {
        if from(27, 3) { return "System & App Protection Override" }
        if from(27, 0) { return "Device Control and Data Access" }
        return "Accessibility"
    }

    static var steps: [String] {
        if from(27, 3) {
            return ["Press Open Settings, then open Privacy & Security > \(listName).",
                    "Press +, and choose Autoclicker under Recently Requested (or in Applications).",
                    "Choose Override System Protections and confirm. macOS asks a few times, and warns a lot: it does that for every app that clicks for you."]
        }
        return ["Press Open Settings. If it doesn't open by itself, go to Privacy & Security > \(listName).",
                "Turn on Autoclicker in the list."]
    }

    static func ask() {
        // Puts Autoclicker in the list, and shows macOS's own question where it has one.
        AXIsProcessTrustedWithOptions([kAXTrustedCheckOptionPrompt.takeUnretainedValue() as String: true] as CFDictionary)
        let page = from(27, 3) ? "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension"
            : "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility"
        if let url = URL(string: page) { NSWorkspace.shared.open(url) }
    }
}
