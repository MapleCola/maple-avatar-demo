import AppKit
import QuartzCore

@MainActor
final class Gallery: NSObject, NSApplicationDelegate, NSWindowDelegate {
    let window = GalleryWindow(contentRect:CGRect(x:0,y:0,width:706,height:570),
        styleMask:[.titled,.closable,.miniaturizable],backing:.buffered,defer:false)
    let canvas = Canvas(frame:CGRect(x:242,y:68,width:444,height:314))
    let scroll = NSScrollView(frame:CGRect(x:0,y:52,width:220,height:466))
    var rows = [MotionRow]()
    var thumbs = [Thumb]()
    var titleLabel: NSTextField!, codeLabel:NSTextField!, counter:NSTextField!, progress:NSTextField!
    var info:NSTextField!, frameLabel:NSTextField!, play:NSButton!, previous:NSButton!, next:NSButton!
    var player = Player()
    var library = Library()
    var source = Source()
    var job: Task<Void,Never>?
    var timer:Timer?
    var now = 0.0
    var failure: String?
    private var lastSelection = -1
    private var reported = false
    private var seen = Set<Int>()
    private var automatic = Set<Int>()

    func applicationDidFinishLaunching(_ note:Notification) {
        setup()
        start()
    }
    func setup() {
        let main = NSMenu()
        let app = NSMenu()
        main.addItem(withTitle:"아바타 동작 보기",action:nil,keyEquivalent:"").submenu = app
        app.addItem(withTitle:"Data based on NEXON Open API",action:nil,keyEquivalent:"")
        app.addItem(.separator())
        app.addItem(withTitle:"창 닫기",action:#selector(NSWindow.performClose(_:)),keyEquivalent:"w")
        app.addItem(withTitle:"아바타 동작 보기 종료",action:#selector(NSApplication.terminate(_:)),keyEquivalent:"q")
        NSApp.mainMenu = main
        window.title = "아바타 동작 보기"
        window.delegate = self
        window.appearance = NSAppearance(named:.aqua)
        window.isRestorable = false
        window.isReleasedWhenClosed = false
        window.backgroundColor = .white
        window.handleKey = { [weak self] key in self?.key(key) ?? false }
        let root = TopView(CGRect(x:0,y:0,width:706,height:570),.white)
        window.contentView = root
        let rail = TopView(CGRect(x:0,y:0,width:222,height:570),Style.rail)
        root.addSubview(rail)
        root.addSubview(TopView(CGRect(x:221,y:0,width:1,height:570),Style.line))
        label(rail,"전체 동작",CGRect(x:16,y:17,width:108,height:22),16,.bold)
        counter = label(rail,"",CGRect(x:122,y:18,width:80,height:20),14,.semibold,Style.accent,.right)
        scroll.drawsBackground = false
        scroll.hasVerticalScroller = true
        scroll.scrollerStyle = .overlay
        scroll.automaticallyAdjustsContentInsets = false
        scroll.autohidesScrollers = true
        let list = TopView(CGRect(x:0,y:0,width:220,height:42*34),Style.rail)
        for m in Motion.all {
            let row = MotionRow(frame:CGRect(x:8,y:34*m.id,width:200,height:34))
            row.configure(m); row.tag = m.id; row.title = m.name; row.isBordered = false
            row.toolTip = "\(m.code)  \(m.official)  ·  \(m.count)장"
            row.setAccessibilityLabel("\(m.code) \(m.name)")
            row.target = self; row.action = #selector(choose(_:))
            list.addSubview(row); rows.append(row)
        }
        scroll.documentView = list; rail.addSubview(scroll)
        rail.addSubview(TopView(CGRect(x:16,y:520,width:188,height:1),Style.line))
        progress = label(rail,"",CGRect(x:15,y:536,width:193,height:20),13,.medium,Style.subtle)
        titleLabel = label(root,"",CGRect(x:242,y:12,width:335,height:32),22,.bold)
        codeLabel = label(root,"",CGRect(x:243,y:41,width:265,height:19),13,.medium,Style.subtle)
        frameLabel = label(root,"",CGRect(x:515,y:26,width:170,height:22),14,.semibold,Style.accent,.right)
        root.addSubview(canvas)
        if CommandLine.arguments.contains("--summary") {
            canvas.didRender = { [weak self] key in
                guard let self, self.seen.insert(key).inserted else { return }
                if self.seen.count == 1 || self.seen.count%20 == 0 || self.seen.count == 113 {
                    print("rendered=\(self.seen.count) visible=\(self.window.isVisible)"); fflush(stdout)
                }
            }
        }
        for i in 0..<5 {
            let thumb = Thumb(frame:CGRect(x:0,y:394,width:76,height:62))
            thumb.tag = i; thumb.isBordered = false; thumb.title = ""
            thumb.target = self; thumb.action = #selector(freeze(_:))
            thumb.setAccessibilityLabel("\(i+1)번째 프레임에서 멈추기")
            root.addSubview(thumb); thumbs.append(thumb)
        }
        info = label(root,"",CGRect(x:235,y:462,width:458,height:19),12,.medium,Style.subtle,.center)
        func button(_ name:String, _ symbol:String, _ x:Int, _ width:Int, _ action:Selector) -> NSButton {
            let b = NSButton(title:name,target:self,action:action)
            b.image = NSImage(systemSymbolName:symbol, accessibilityDescription:nil)
            b.imagePosition = .imageLeading
            b.controlSize = .large; b.bezelStyle = .rounded
            b.frame = CGRect(x:x,y:487,width:width,height:38)
            root.addSubview(b)
            return b
        }
        previous = button("이전","chevron.left",296,96,#selector(back))
        play = button("일시정지","pause.fill",400,128,#selector(toggle))
        play.bezelColor = Style.accent
        next = button("다음","chevron.right",536,96,#selector(forward))
        next.imagePosition = .imageTrailing
        previous.toolTip = "이전 동작 (←)"; next.toolTip = "다음 동작 (→)"
        play.toolTip = "재생 또는 일시정지 (스페이스)"
        label(root,"Data based on NEXON Open API",CGRect(x:240,y:537,width:448,height:19),12,.regular,Style.subtle,.center)
        window.center()
        if let safe = NSScreen.screens.first?.visibleFrame {
            let origin = CGPoint(x: max(safe.minX, safe.midX-395), y:max(safe.minY,safe.midY-window.frame.height/2+12))
            window.setFrameOrigin(origin)
        }
        refresh()
        window.makeKeyAndOrderFront(nil)
        NSApp.activate(ignoringOtherApps:true)
        now = CACurrentMediaTime()
        let timer = Timer(timeInterval:1/30.0,target:self,selector:#selector(tick),userInfo:nil,repeats:true)
        self.timer = timer
        RunLoop.main.add(timer,forMode:.common)
    }
    func start() {
        failure = nil
        refresh()
        job = Task {
            do {
                try await source.connect()
                var consecutive = 0
                while let (id,i) = library.next(player.current) {
                    let motion = Motion.all[id]
                    let slot:Slot
                    do {
                        let frame = try await source.load(motion.action(i))
                        slot = .ready(frame)
                        consecutive = 0
                    } catch let e as FetchFailure {
                        if case .limit = e { throw e }
                        if case .connection = e { consecutive += 1 } else { consecutive = 0 }
                        if consecutive >= 3 { throw e }
                        slot = .failed(e)
                    }
                    try Task.checkCancellation()
                    let before = library.extent
                    library.store(slot,at:id,i)
                    if slot.issue != nil { rows[id].issue = true; rows[id].needsDisplay = true }
                    if player.current == id || before != library.extent { refresh() }
                    if CommandLine.arguments.contains("--summary") && library.processed%30 == 0 {
                        print("loaded=\(library.available) processed=\(library.processed)"); fflush(stdout)
                    }
                    updateProgress()
                    try await Task.sleep(nanoseconds:225_000_000)
                }
                source.close()
                refresh()
                if CommandLine.arguments.contains("--summary") {
                    print(library.summary); fflush(stdout)
                }
            } catch is CancellationError { return }
            catch {
                let cause = error as? FetchFailure
                switch cause {
                case .account: failure = "기존 등록 목록과 API 키를 확인해 주세요"
                case .limit: failure = "조회 한도에 도달했어요. 잠시 후 다시 시도하세요"
                case .basic: failure = "등록한 캐릭터의 기본 정보를 확인하지 못했어요"
                default: failure = "넥슨 연결이 끊겼어요. 인터넷 연결을 확인해 주세요"
                }
                source.close()
                refresh()
                if CommandLine.arguments.contains("--summary") { print("interrupted",library.summary); fflush(stdout) }
            }
        }
    }

    func key(_ code:UInt16) -> Bool {
        switch code {
        case 123,126: back()
        case 124,125: forward()
        case 49: toggle()
        default: return false
        }
        return true
    }
    @objc func choose(_ sender:NSButton) { select(sender.tag) }
    @objc func freeze(_ sender:NSButton) { player.jump(sender.tag); refresh() }
    @objc func back() { select(player.current-1) }
    @objc func forward() { select(player.current+1) }
    @objc func toggle() {
        if failure != nil && !library.complete(player.current) {
            source = Source()
            library = Library()
            for row in rows { row.issue = false; row.needsDisplay = true }
            player.select(player.current)
            player.playing = true
            start()
            return
        }
        player.playing.toggle()
        now = CACurrentMediaTime()
        refresh()
    }
    func select(_ id:Int) {
        player.select(id)
        now = CACurrentMediaTime()
        refresh()
    }
    @objc func tick() {
        let t = CACurrentMediaTime()
        let interval = min(0.09,max(0,t-now))
        now = t
        guard player.playing, library.complete(player.current), !window.isMiniaturized else { return }
        let old = player.current, index = player.showing
        player.tick(interval)
        if old != player.current {
            automatic.insert(old)
            if !reported && automatic.count == 42 && CommandLine.arguments.contains("--summary") {
                print("cycle=42 drawnSlots=\(seen.count)"); fflush(stdout); reported = true
            }
            refresh()
        } else if index != player.showing { refreshFrame() }
    }

    func updateProgress() {
        let received = library.available
        let failed = library.processed - received
        if failed > 0 {
            progress.stringValue = "\(received) / 113장  ·  미수신 \(failed)"
            progress.textColor = Style.warning
        } else if library.processed == 113 {
            progress.stringValue = "113장 완료  ·  중복 \(library.copies.count)장"
            progress.textColor = Style.accent
        } else {
            progress.textColor = Style.subtle
            progress.stringValue = failure == nil ? "불러오는 중   \(received) / 113장" : "조회 중단   \(received) / 113장"
        }
    }
    func refresh() {
        updateProgress()
        let motion = player.motion
        for row in rows where row.chosen != (row.tag == motion.id) {
            row.chosen = row.tag == motion.id
            row.setAccessibilitySelected(row.chosen)
            row.needsDisplay = true
        }
        let row = rows[motion.id]
        if lastSelection != motion.id {
            if !scroll.documentVisibleRect.contains(row.frame) {
                let region = row.frame.insetBy(dx:0,dy:-102)
                scroll.documentView?.scrollToVisible(region.intersection(scroll.documentView?.bounds ?? row.frame))
            }
            lastSelection = motion.id
        }
        titleLabel.stringValue = motion.name
        counter.stringValue = "\(motion.id+1) / 42"
        codeLabel.stringValue = "\(motion.code)    \(motion.official)"
        let retry = failure != nil && !library.complete(player.current)
        let paused = !player.playing
        play.title = retry ? "다시 시도" : (paused ? "재생" : "일시정지")
        let icon = retry ? "arrow.clockwise" : (paused ? "play.fill" : "pause.fill")
        play.image = NSImage(systemSymbolName:icon,accessibilityDescription:nil)
        let items = library.slots[motion.id]
        let extent = items.compactMap { $0.image }.reduce(CGRect.null) { $0.union($1.visible) }
        for (i,thumb) in thumbs.enumerated() {
            thumb.isHidden = i >= motion.count
            guard i < motion.count else { continue }
            thumb.setFrameOrigin(CGPoint(x:464 - CGFloat(motion.count*84-8)/2 + CGFloat(i*84),y:394))
            thumb.extent = extent
            thumb.slot = items[i]
            thumb.toolTip = motion.action(i) + "  ·  " + (items[i].issue ?? "이 장면에서 멈추기")
            thumb.needsDisplay = true
        }
        refreshFrame()
    }
    func refreshFrame() {
        let m = player.motion, i = player.showing
        let item = library.slots[m.id][i]
        canvas.shown = item.image?.image
        canvas.extent = library.extent
        if item.pending {
            canvas.message = failure ?? "동작을 불러오는 중…"
        } else if let issue = item.issue { canvas.message = "\(m.action(i))  ·  \(issue)" }
        canvas.needsDisplay = true
        frameLabel.stringValue = "프레임   \(i+1) / \(m.count)"
        for thumb in thumbs where thumb.chosen != (thumb.tag == i) {
            thumb.chosen = thumb.tag == i; thumb.needsDisplay = true
        }
        canvas.slotID = m.id*10+i
        let copy = library.copies[m.action(i)]
        info.textColor = item.issue == nil && failure == nil ? Style.subtle : Style.warning
        if let failure { info.stringValue = failure }
        else if let issue = item.issue { info.stringValue = "\(m.action(i))  ·  \(issue)" }
        else if let copy { info.stringValue = "\(m.action(i))  ·  \(copy)와 같은 이미지" }
        else if !library.complete(m.id) { info.stringValue = "동작을 준비하고 있어요" }
        else if !player.playing { info.stringValue = "\(m.action(i))  ·  일시정지" }
        else if m.count == 1 { info.stringValue = "한 장으로 된 동작이에요" }
        else { info.stringValue = "보고 싶은 장면을 누르면 멈춰요" }
    }
    func applicationShouldTerminateAfterLastWindowClosed(_ sender:NSApplication) -> Bool { true }
    func applicationWillTerminate(_ note:Notification) {
        timer?.invalidate()
        job?.cancel()
        source.close()
    }
    func applicationShouldSaveApplicationState(_ sender:NSApplication) -> Bool { false }
    func applicationShouldRestoreApplicationState(_ sender:NSApplication) -> Bool { false }
}
