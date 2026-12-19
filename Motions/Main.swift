import AppKit

@main struct MotionViewer {
    @MainActor static func main() {
        let app = NSApplication.shared
        let delegate = Gallery()
        app.setActivationPolicy(.regular)
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}
