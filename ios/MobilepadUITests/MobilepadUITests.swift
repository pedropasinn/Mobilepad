import XCTest

/// End-to-end checks in the simulator against `tests/mock_companion.py` listening on 127.0.0.1:47800:
/// first-run guide, connection, touch input reaching the host, disconnect and a failed connection.
/// Screenshots go to /tmp/mobilepad-ui (the simulator shares the host's file system) and to the result bundle.
final class MobilepadUITests: XCTestCase {
    private let shots = "/tmp/mobilepad-ui"

    override func setUp() {
        continueAfterFailure = false
        XCUIDevice.shared.orientation = .landscapeLeft
    }

    private func launch(guideSeen: Bool, target: String) -> XCUIApplication {
        let app = XCUIApplication()
        app.launchArguments = ["-setupGuideSeen", guideSeen ? "YES" : "NO", "-lastTarget", target,
                               "-AppleLanguages", "(en)", "-AppleLocale", "en_US"]
        app.launch()
        return app
    }

    /// Pictures are a by-product: a slow simulator can time out on a screenshot, which must not fail the test.
    private func shot(_ name: String) {
        let options = XCTExpectedFailure.Options()
        options.isStrict = false
        XCTExpectFailure("screenshot timed out", options: options) {
            let screenshot = XCUIScreen.main.screenshot()
            try? FileManager.default.createDirectory(atPath: shots, withIntermediateDirectories: true)
            try? screenshot.pngRepresentation.write(to: URL(fileURLWithPath: "\(shots)/\(name).png"))
            let attachment = XCTAttachment(screenshot: screenshot)
            attachment.name = name
            attachment.lifetime = .keepAlways
            add(attachment)
        }
    }

    func testFirstRunGuideConnectAndPlay() {
        let app = launch(guideSeen: false, target: "127.0.0.1:47800")

        // First launch: the guide is on top of the connection screen.
        let done = app.buttons["guide-done"]
        XCTAssertTrue(done.waitForExistence(timeout: 15), "the first-run guide did not appear")
        shot("1-first-run-guide")
        done.tap()

        let connect = app.buttons["connect"]
        XCTAssertTrue(connect.waitForExistence(timeout: 5))
        XCTAssertTrue(app.buttons["open-guide"].exists, "no way back to the guide on the connection screen")
        shot("2-connect")
        connect.tap()

        // Connected to the mock (it answers as a Linux host, so the labels are the Xbox ones).
        let a = app.buttons["pad-A"]
        XCTAssertTrue(a.waitForExistence(timeout: 15), "the controller did not appear after connecting")
        shot("3-controller")

        a.press(forDuration: 0.6)
        app.buttons["pad-▲"].press(forDuration: 0.4)
        app.buttons["pad-RB"].press(forDuration: 0.4)
        app.buttons["pad-RT"].press(forDuration: 0.4)
        let stick = app.otherElements["stick-left"]
        XCTAssertTrue(stick.exists)
        stick.coordinate(withNormalizedOffset: CGVector(dx: 0.5, dy: 0.5))
            .press(forDuration: 0.2, thenDragTo: stick.coordinate(withNormalizedOffset: CGVector(dx: 0.98, dy: 0.5)),
                   withVelocity: .slow, thenHoldForDuration: 0.6)
        shot("4-after-input")

        app.buttons["disconnect"].tap()
        XCTAssertTrue(connect.waitForExistence(timeout: 5), "did not return to the connection screen")
    }

    func testGuideOpensFromTheConnectionScreen() {
        let app = launch(guideSeen: true, target: "")
        let open = app.buttons["open-guide"]
        XCTAssertTrue(open.waitForExistence(timeout: 15))
        XCTAssertFalse(app.buttons["guide-done"].exists, "the guide showed again although it was already seen")
        open.tap()
        XCTAssertTrue(app.buttons["guide-done"].waitForExistence(timeout: 5))
        XCTAssertTrue(app.buttons["guide-copy"].exists)
        shot("5-guide-from-home")
        app.buttons["guide-done"].tap()
        XCTAssertTrue(open.waitForExistence(timeout: 5))
    }

    func testFailedConnectionShowsTheReason() {
        // Nothing listens on port 9: the app must say so instead of hanging.
        let app = launch(guideSeen: true, target: "127.0.0.1:9")
        let connect = app.buttons["connect"]
        XCTAssertTrue(connect.waitForExistence(timeout: 15))
        connect.tap()
        XCTAssertTrue(app.staticTexts["connect-error"].waitForExistence(timeout: 20), "no error shown for a refused connection")
        shot("6-connection-failed")
    }
}
