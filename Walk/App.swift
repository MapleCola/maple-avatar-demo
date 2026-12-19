import AppKit

private let credit = "Data based on NEXON Open API"

@MainActor
final class Loading {
    private let panel: NSPanel
    private let status = NSTextField(labelWithString: "기본 정보 확인 중…")
    private let indicator = NSProgressIndicator()
    init() {
        panel = NSPanel(contentRect: NSRect(x: 0, y: 0, width: 324, height: 116),
                        styleMask: [.nonactivatingPanel, .borderless], backing: .buffered, defer: false)
        panel.isRestorable = false
        panel.isOpaque = false
        panel.hidesOnDeactivate = false
        panel.backgroundColor = .clear
        panel.ignoresMouseEvents = true
        panel.level = .floating
        let visual = NSVisualEffectView(frame: panel.frame)
        visual.material = .popover
        visual.state = .active
        visual.wantsLayer = true
        visual.layer?.cornerRadius = 18
        visual.layer?.masksToBounds = true
        let title = NSTextField(labelWithString: "산책 준비 중")
        title.font = .systemFont(ofSize: 16, weight: .semibold)
        title.frame = NSRect(x: 60, y: 76, width: 240, height: 22)
        status.frame = NSRect(x: 60, y: 51, width: 255, height: 21)
        status.font = .monospacedDigitSystemFont(ofSize: 14, weight: .regular)
        status.textColor = .labelColor
        let foot = NSTextField(labelWithString: credit)
        foot.font = .systemFont(ofSize: 12)
        foot.textColor = .secondaryLabelColor
        foot.frame = NSRect(x: 60, y: 17, width: 244, height: 18)
        indicator.style = .spinning
        indicator.controlSize = .regular
        indicator.frame = NSRect(x: 22, y: 72, width: 24, height: 24)
        for item in [title,status,foot,indicator] as [NSView] { visual.addSubview(item) }
        panel.contentView = visual
        let safe = NSScreen.screens.first?.visibleFrame ?? .zero
        panel.setFrameOrigin(NSPoint(x: safe.maxX - 356, y: safe.minY + 24))
        panel.orderFrontRegardless()
        indicator.startAnimation(nil)
    }
    func update(_ count: Int) {
        status.stringValue = count == 7 ? "일곱 장의 동작을 확인하고 있어요" : "서기와 걷기 불러오는 중   \(count) / 7"
    }
    func hide() { indicator.stopAnimation(nil); panel.orderOut(nil) }
}

@MainActor
final class AppDelegate: NSObject, NSApplicationDelegate {
    private var stage: Stage?
    private var loading: Loading?
    private var task: Task<Void, Never>?

    func applicationDidFinishLaunching(_ notification: Notification) {
        let main = NSMenu()
        let appMenu = NSMenu()
        let appItem = main.addItem(withTitle: "아바타 산책", action: nil, keyEquivalent: "")
        appItem.submenu = appMenu
        appMenu.addItem(withTitle: credit, action: nil, keyEquivalent: "")
        appMenu.addItem(.separator())
        appMenu.addItem(withTitle: "아바타 산책 종료", action: #selector(NSApplication.terminate(_:)), keyEquivalent: "q")
        let edit = NSMenu(title: "편집")
        edit.addItem(withTitle: "붙여넣기", action: #selector(NSText.paste(_:)), keyEquivalent: "v")
        edit.addItem(withTitle: "모두 선택", action: #selector(NSText.selectAll(_:)), keyEquivalent: "a")
        main.addItem(withTitle: "편집", action: nil, keyEquivalent: "").submenu = edit
        NSApp.mainMenu = main
        start()
    }

    private func start(_ selection: Selection? = nil) {
        let hint = Loading()
        loading = hint
        task = Task {
            do {
                let choice = try selection ?? Selection.registered()
                let clock = ContinuousClock()
                let startTime = clock.now
                let set = try await Nexon.load(choice) { n in hint.update(n) }
                try await clock.sleep(until: startTime.advanced(by: .milliseconds(1450)))
                try Task.checkCancellation()
                guard let screen = NSScreen.screens.first else { throw WalkFailure.display }
                hint.hide()
                loading = nil
                stage = Stage(set, screen: screen)
            } catch is CancellationError {
                hint.hide()
            } catch {
                hint.hide()
                loading = nil
                if !Task.isCancelled { failed(error as? WalkFailure ?? .connection, manualChoice: selection) }
            }
        }
    }

    private func failed(_ error: WalkFailure, manualChoice: Selection?) {
        NSApp.activate(ignoringOtherApps: true)
        let alert = NSAlert()
        alert.messageText = "산책을 시작할 수 없습니다"
        alert.informativeText = error.reason + "\n\n" + credit
        alert.addButton(withTitle: "다시 시도")
        alert.addButton(withTitle: "종료").keyEquivalent = "\u{1b}"
        alert.addButton(withTitle: "직접 입력…")
        switch alert.runModal() {
        case .alertFirstButtonReturn: start(manualChoice)
        case .alertThirdButtonReturn: manual()
        default: NSApp.terminate(nil)
        }
    }
    private func manual() {
        let alert = NSAlert()
        alert.messageText = "이번 산책에만 사용할 정보"
        alert.informativeText = "본인 캐릭터 이름과 넥슨 API 키를 입력하세요. 넥슨 공식 API 조회에만 사용하며 저장하지 않습니다."
        let box = NSView(frame: NSRect(x: 0, y: 0, width: 300, height: 80))
        let name = NSTextField(frame: NSRect(x: 0, y: 46, width: 300, height: 30))
        let key = NSSecureTextField(frame: NSRect(x: 0, y: 6, width: 300, height: 30))
        name.placeholderString = "본인 캐릭터 이름"
        key.placeholderString = "NEXON Open API 키"
        name.setAccessibilityLabel("본인 캐릭터 이름")
        key.setAccessibilityLabel("NEXON Open API 키")
        name.nextKeyView = key
        box.addSubview(name); box.addSubview(key)
        alert.accessoryView = box
        alert.addButton(withTitle: "불러오기")
        alert.addButton(withTitle: "종료").keyEquivalent = "\u{1b}"
        alert.window.isRestorable = false
        alert.window.initialFirstResponder = name
        guard alert.runModal() == .alertFirstButtonReturn else { NSApp.terminate(nil); return }
        let choice = Selection(key: key.stringValue.trimmingCharacters(in: .whitespacesAndNewlines),
                               name: name.stringValue.trimmingCharacters(in: .whitespacesAndNewlines),
                               world: nil, ocid: nil)
        key.stringValue = ""; name.stringValue = ""
        start(choice)
    }
    func applicationDidChangeScreenParameters(_ notification: Notification) {
        if let screen = NSScreen.screens.first { stage?.layout(on: screen) }
    }
    func applicationWillTerminate(_ notification: Notification) {
        task?.cancel()
        loading?.hide()
        stage?.stop()
    }
    func applicationSupportsSecureRestorableState(_ app: NSApplication) -> Bool { true }
    func applicationShouldSaveApplicationState(_ sender: NSApplication) -> Bool { false }
    func applicationShouldRestoreApplicationState(_ sender: NSApplication) -> Bool { false }
}

@main struct AvatarWalk {
    @MainActor static func main() {
        let app = NSApplication.shared
        let delegate = AppDelegate()
        app.setActivationPolicy(.regular)
        app.delegate = delegate
        withExtendedLifetime(delegate) { app.run() }
    }
}
