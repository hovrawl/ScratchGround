import XCTest

/// Real touches, sent by Apple's UI testing to the check app that is already installed in the simulator. The app says
/// what reached ScratchGround in its accessibility value.
final class Fingers: XCTestCase {
    func testTapsDragsAndTwoFingersReachTheApp() {
        let app = XCUIApplication(bundleIdentifier: "com.hovrawl.scratchground.ioscheck")
        app.launch()
        let check = app.otherElements["check"]
        XCTAssertTrue(check.waitForExistence(timeout: 90))

        // The button's middle, from the view's corner.
        let button = check.coordinate(withNormalizedOffset: .zero).withOffset(CGVector(dx: 76, dy: 454))
        button.tap()
        button.tap()
        XCTAssertTrue(says(check, "taps 2, fingers 1"), "after two taps: \(check.value ?? "")")

        // A press that slides off the button isn't a tap.
        let away = check.coordinate(withNormalizedOffset: CGVector(dx: 0.8, dy: 0.95))
        button.press(forDuration: 0.1, thenDragTo: away)
        XCTAssertTrue(says(check, "taps 2, fingers 1, moved yes"), "after a drag: \(check.value ?? "")")

        check.pinch(withScale: 2, velocity: 2)
        XCTAssertTrue(says(check, "taps 2, fingers 2, moved yes"), "after a pinch: \(check.value ?? "")")
    }

    private func says(_ element: XCUIElement, _ value: String) -> Bool {
        let matches = expectation(for: NSPredicate(format: "value BEGINSWITH %@", value), evaluatedWith: element)
        return XCTWaiter().wait(for: [matches], timeout: 20) == .completed
    }
}
