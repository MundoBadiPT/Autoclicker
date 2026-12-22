import XCTest

final class iPhoneUITests: XCTestCase {
    private var app: XCUIApplication!

    override func setUp() {
        continueAfterFailure = false
        app = XCUIApplication()
        app.launchEnvironment["AUTOCLICKER_DATA"] = NSTemporaryDirectory() + "autoclicker-test-\(UUID().uuidString)"
        app.launch()
        XCTAssertTrue(app.buttons["start"].waitForExistence(timeout: 20))
    }

    private func photo(_ name: String) {
        let a = XCTAttachment(screenshot: XCUIScreen.main.screenshot())
        a.name = name
        a.lifetime = .keepAlways
        add(a)
    }

    private func tap(on e: XCUIElement) {
        let f = e.frame
        app.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: f.midX, dy: f.midY)).tap()
    }

    /// The number after a word on the page, like "Taps: 12".
    private func number(_ word: String) -> Int {
        let t = app.webViews.staticTexts.matching(NSPredicate(format: "label BEGINSWITH %@", word + ": ")).firstMatch
        guard t.waitForExistence(timeout: 5) else { return -1 }
        return Int(t.label.dropFirst(word.count + 2)) ?? -1
    }

    func testClickOnThePracticePage() {
        let cookie = app.webViews.buttons["Cookie"]
        XCTAssertTrue(cookie.waitForExistence(timeout: 20))
        app.buttons["place"].tap()
        tap(on: cookie)
        photo("phone-spot")
        app.buttons["start"].tap()
        sleep(3)
        photo("phone-running")
        app.buttons["start"].tap()
        sleep(1)
        let n = number("Taps")
        // How long it ran depends on how fast the simulator finds the buttons, so the page measures the pace.
        XCTAssertGreaterThan(n, 15)
        XCTAssertEqual(app.staticTexts["count"].label, "\(n) taps", "Every tap has to arrive")
        let pace = app.webViews.staticTexts.matching(NSPredicate(format: "label ENDSWITH 'per second'")).firstMatch.label
        XCTAssertEqual(Double(pace.split(separator: " ")[0]) ?? 0, 10, accuracy: 1.5, pace)
        sleep(1)
        XCTAssertEqual(number("Taps"), n, "It went on after Stop")
    }

    /// Web games mostly sit in a frame from another site, and listen to touches or pointers instead of clicks.
    func testSequenceInAFrameFromAnotherSite() throws {
        let address = app.textFields["address"]
        address.tap()
        address.typeText("http://localhost:8765/outer.html\n")
        let touch = app.webViews.buttons["TouchTarget"], pointer = app.webViews.buttons["PointerTarget"]
        XCTAssertTrue(touch.waitForExistence(timeout: 30), "The test pages aren't there: see .github/workflows/apple.yml")
        app.buttons["Sequence"].firstMatch.tap()
        app.buttons["place"].tap()
        tap(on: touch)
        tap(on: pointer)
        app.buttons["Done"].tap()
        app.buttons["start"].tap()
        sleep(4)
        photo("phone-frame")
        app.buttons["start"].tap()
        XCTAssertGreaterThanOrEqual(number("Touches"), 2)
        XCTAssertGreaterThanOrEqual(number("Pointers"), 2)
        XCTAssertEqual(number("Clicks"), 0, "This page stops the touch, so no click may follow")
        app.buttons["options"].tap()
        sleep(1)
        photo("phone-spots")
    }

    func testOptionsAndGuide() {
        app.buttons["options"].tap()
        sleep(1)
        photo("phone-options")
        app.buttons["Done"].firstMatch.tap()
        app.buttons["More"].tap()
        app.buttons["Tap in other apps"].tap()
        XCTAssertTrue(app.staticTexts["WHY ONLY WEB PAGES?"].waitForExistence(timeout: 5))
        photo("phone-guide")
    }
}
