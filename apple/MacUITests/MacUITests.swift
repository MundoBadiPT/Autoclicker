import XCTest

/// Drives the real app on a real Mac desktop. The clicks it makes are real too, so Autoclicker must be allowed first
/// (.github/scripts/mac_allow.sh does that on GitHub's Macs).
final class MacUITests: XCTestCase {
    private var app: XCUIApplication!

    override func setUp() {
        continueAfterFailure = false
        app = XCUIApplication()
        app.launchEnvironment["AUTOCLICKER_DATA"] = "/tmp/autoclicker-test-\(UUID().uuidString)"
        app.launch()
        XCTAssertTrue(app.buttons["start"].waitForExistence(timeout: 20))
        XCTAssertFalse(app.buttons["Open Settings"].exists, "Autoclicker isn't allowed to click on this Mac")
    }
    override func tearDown() { app.terminate() }

    private func photo(_ name: String) {
        let a = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        a.name = name
        a.lifetime = .keepAlways
        add(a)
    }
    private var pad: XCUIElement { app.descendants(matching: .any)["practice"] }
    private var hits: Int { Int(pad.value as? String ?? "") ?? -1 }
    private func key(_ k: XCUIKeyboardKey) { app.typeKey(k, modifierFlags: []) }

    func testClickModeOnTheFixedSpot() {
        photo("mac-click")
        app.buttons["Practice pad"].firstMatch.click()
        XCTAssertTrue(pad.waitForExistence(timeout: 5))
        pad.hover()
        key(.F7)
        key(.F6)
        sleep(3)
        photo("mac-running")
        key(.F6)
        sleep(1)
        let n = hits
        XCTAssertTrue((20...50).contains(n), "10 per second for about 3 seconds gave \(n) clicks")
        sleep(1)
        XCTAssertEqual(hits, n, "It went on after Stop")
    }

    func testFastClicksAllArrive() {
        app.buttons["100/s"].click()
        app.buttons["After clicks"].click()   // 100 clicks
        app.buttons["Practice pad"].firstMatch.click()
        XCTAssertTrue(pad.waitForExistence(timeout: 5))
        pad.hover()
        key(.F6)                              // follows the mouse
        sleep(4)
        XCTAssertEqual(hits, 100)
        photo("mac-fast")
    }

    func testSequence() {
        app.buttons["Sequence"].firstMatch.click()
        app.buttons["Practice pad"].firstMatch.click()
        XCTAssertTrue(pad.waitForExistence(timeout: 5))
        for x in [0.3, 0.5, 0.7] {
            pad.coordinate(withNormalizedOffset: CGVector(dx: x, dy: 0.3)).hover()
            key(.F8)
        }
        photo("mac-sequence")
        key(.F6)
        sleep(4)
        key(.F6)
        XCTAssertTrue((5...12).contains(hits), "A spot every 500 ms for about 4 seconds gave \(hits) clicks")
    }

    /// Records in TextEdit, then plays it back there.
    func testMacroRecordsAndPlays() {
        app.buttons["Macro"].firstMatch.click()
        let edit = XCUIApplication(bundleIdentifier: "com.apple.TextEdit")
        edit.launch()
        edit.typeKey("n", modifierFlags: .command)
        let text = edit.textViews.firstMatch
        XCTAssertTrue(text.waitForExistence(timeout: 10))
        app.activate()
        app.buttons["record"].click()
        edit.activate()
        text.click()
        edit.typeText("abc")
        edit.typeKey(.F6, modifierFlags: [])
        sleep(1)
        photo("mac-macro")
        XCTAssertEqual(text.value as? String, "abc")
        edit.activate()
        text.click()
        edit.typeKey(.F6, modifierFlags: [])
        sleep(6)
        photo("mac-macro-played")
        let typed = text.value as? String ?? ""
        XCTAssertEqual(typed.count, 6, "Played: \(typed)")
        XCTAssertEqual(typed.sorted(), Array("aabbcc"))
        edit.terminate()
    }

    func testThemesAndSettings() {
        app.buttons["Settings"].firstMatch.click()
        photo("mac-settings")
        app.buttons["Frost"].click()
        app.buttons["Click"].firstMatch.click()
        photo("mac-light")
    }
}
