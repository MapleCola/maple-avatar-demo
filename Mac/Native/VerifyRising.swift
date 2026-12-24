#if QA
import AppKit
import QuartzCore

// Only this process's panel is ever sampled. It is transparent and receives
// neither focus nor input. Keep its bottom below the virtual walking floor.
private final class PopupFixture:NSPanel {
    override var canBecomeKey:Bool {false}
    override var canBecomeMain:Bool {false}
    override func constrainFrameRect(_ frameRect:NSRect,to screen:NSScreen?)->NSRect {frameRect}
    init() {
        super.init(contentRect:CGRect(x:0,y:0,width:480,height:180),
                   styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        level=NSWindow.Level(rawValue:Int(CGWindowLevelForKey(.popUpMenuWindow)))
        isReleasedWhenClosed=false
        isOpaque=false
        backgroundColor = .clear
        hasShadow=false
        hidesOnDeactivate=false
        ignoresMouseEvents=true
        animationBehavior = .none
    }
}

// Run before the normal app timer, global pointer lookup and recorder start.
// The QA clock controls only the passage of time. The sensor reads actual
// AppKit window bounds, and PetCore chooses the motion and both foot positions.
final class RisingCheck {
    private struct Failure:Error {let reason:String}
    private let app:WalkApp
    private let panel=PopupFixture()
    private var now=CACurrentMediaTime()
    private var floor:CGFloat=0, left:CGFloat=0
    private let width:CGFloat=480
    private var d:[Double] {app.data}
    private var cover:CGRect? {app.desktop.rising.cover}
    private var reads:Int {app.desktop.rising.qaFastReads}
    private var phase="prepare",tick=0
    private var firstSlow:String?

    init(_ app:WalkApp) {self.app=app}

    func run()->Never {
        var success=false
        do {
            try prepare()
            try trial(.fixed)
            try trial(.still)
            try trial(.skipped)
            try trial(.rise250)
            try trial(.close)
            try trial(.rise400)
            success=true
        } catch let f as Failure {print("rising FAIL",f.reason)}
        catch {print("rising FAIL",error)}
        for layer in app.layers {layer.hide()}
        panel.orderOut(nil)
        panel.close()
        app.engine.send(15)
        print("rising verdict",success)
        exit(success ? 0:1)
    }

    private func require(_ condition:Bool,_ message:String) throws {
        if !condition {throw Failure(reason:message)}
    }

    private func advance(_ ticks:Int=1) throws {
        for _ in 0..<ticks {
            // Publish the new panel frame before the single-window lookup.
            CATransaction.flush()
            RunLoop.current.run(until:Date(timeIntervalSinceNow:0.003))
            now+=0.025
            tick+=1
            app.desktop.rising.feet(app.data)
            app.desktop.update(app.engine,now,false)
            if app.desktop.rising.qaSlow && firstSlow==nil {
                let event="\(phase) tick \(tick) read \(reads) rises \(app.desktop.rising.qaRises)"
                firstSlow=event
                print("rising lookup budget exceeded first at",event)
            }
            app.data[0]=now
            let ok=app.engine.frame(&app.data)
            try require(ok && d[57]==0,"PetCore frame")
            for layer in app.layers {
                layer.update(d,app.engine,app.desktop.ceiling,CGPoint(x:-100000,y:-100000),
                             scene:app.desktop.clipScene,popup:cover)
                app.data[86+layer.lane]=layer.passingBehind ? 1:0
                try require(layer.host.ignoresMouseEvents,"sample intercepted input")
            }
        }
    }

    private func prepare() throws {
        try require(app.testing && app.isolated && app.desktop.synthetic && app.model.info.people.count==2 &&
                    app.model.info.people.allSatisfy(\.sample),"offline samples only")
        for layer in app.layers {layer.host.alphaValue=0}
        // Keep the ID filter installed while the panel is absent, too.
        panel.orderBack(nil)
        try require(panel.windowNumber>0,"fixture identity")
        app.desktop.rising.qaWindow=panel.windowNumber
        app.desktop.qaIdle=0
        panel.orderOut(nil)
        for lane in [1,0] {
            app.model.select(lane)
            app.model.edit { p in
                p.walk=5;p.speed=75;p.size=50;p.trait=0;p.life=0;p.jump=0;p.climb=0
            }
        }
        app.engine.send(14,[1])
        try advance(84)
        guard let work=app.desktop.work.first,work.width>=800,work.height>=360 else {
            throw Failure(reason:"sample display too small")
        }
        floor=work.maxY
        left=work.maxX-width-16
        try require(d[0]>0 && d[24]>0 && cover==nil && !panel.isKeyWindow,"no popup at baseline")
    }

    // Place the two samples with the engine's own pointer verbs. No event
    // is posted and no live pointer or foreground window is consulted.
    private func place(_ lane:Int,_ target:CGFloat) throws {
        let k=lane*24
        let y=floor-32*d[k+3],x=d[k+1]
        let destination=abs(x-target)<12 ? target+20:target
        try require(d[k]>0 && abs(d[k+2]-floor)<1.1 && d[k+18]==0,"placement floor")
        try require(app.engine.send(7,[Double(lane),x,y,now])>0,"sample press")
        try require(app.engine.send(8,[Double(lane),destination,y,now])>0,"sample drag")
        app.engine.send(9,[Double(lane),destination,y,now])
        // Drop ends in a landing pose. Wait for an actual floor step so the
        // walker, like a real rider, qualifies before the first popup sample.
        for _ in 0..<48 {
            let previous=d[k+1],walking=d[k+18]==0
            try advance()
            if walking && d[k+18]==0 && d[k]>0 && d[k+1] != previous &&
                abs(d[k+1]-destination)<20 && abs(d[k+2]-floor)<1.1 {return}
        }
        throw Failure(reason:"sample placement or first step on lane \(lane)")
    }

    private func move(_ height:CGFloat) {
        let rect=CGRect(x:left,y:floor-height,width:width,height:180)
        panel.setFrame(flip(rect,app.desktop.ceiling),display:false)
    }

    private func checkPeer() throws {
        try require(d[24]>0 && d[25]<left && abs(d[26]-floor)<1.1 && d[42]==0 && d[45]==0,
                    "outside walker lifted")
    }

    private func behind() -> Bool {
        let box=app.layers[0].last
        let body=CGPoint(x:d[1]-box.minX,y:d[2]-32*d[3]-box.minY)
        return app.layers[0].sprite.gameMask.contains { $0.contains(body) }
    }

    private enum Trial:String {
        case fixed, still="still-at-floor", skipped="skipped-rise"
        case rise250="rise-250", close="close-during-rise", rise400="rise-400"
        var steps:Int {
            switch self {
            case .rise250: return 10
            case .close: return 8
            case .rise400: return 16
            default: return 0
            }
        }
    }

    private func trial(_ test:Trial) throws {
        let name=test.rawValue,steps=test.steps
        phase=name
        tick=0
        print("rising start",name,"reads",reads,"rises",app.desktop.rising.qaRises,"slow",app.desktop.rising.qaSlow)
        defer {
            print("rising end",name,"ticks",tick,"reads",reads,"rises",app.desktop.rising.qaRises,
                  "slow",app.desktop.rising.qaSlow)
        }
        let moving=steps>0
        try place(1,app.desktop.work[0].minX+64)
        try place(0,left+width/2)
        let before=reads,rises=app.desktop.rising.qaRises
        let start:CGFloat=test == .fixed ? 180:4
        move(start)
        panel.orderBack(nil)
        try require(panel.windowNumber>0,"popup identity")
        app.desktop.rising.qaWindow=panel.windowNumber
        for _ in 0..<44 {
            try advance()
            if cover != nil {break}
        }
        try require(app.desktop.rising.id==panel.windowNumber && !panel.isKeyWindow &&
                    abs((cover?.minY ?? .infinity)-(floor-start))<=1.1,"first real bounds")
        try require(d[0]>0 && d[18]==0 && abs(d[2]-floor)<1.1,"lift before first movement")
        try checkPeer()
        let startX=d[1]
        var heights=Set<Int>()
        if moving {
            for tick in 1...steps {
                let rise=start+CGFloat(tick*6)
                move(rise)
                try advance()
                try checkPeer()
                if app.desktop.rising.qaRises-rises>=2 {
                    try require(d[0]>0 && app.layers[0].sprite.texture != nil && !behind() &&
                                d[18]==1 && d[21]==Double(panel.windowNumber) &&
                                abs(d[2]-(cover?.minY ?? .infinity))<=1.1,"rider lost the measured edge")
                    if abs(d[2]-(floor-rise))<=1.1 {heights.insert(Int(rise))}
                } else {
                    try require(d[18]==0 && abs(d[2]-floor)<1.1,"lift before two measured rises")
                }
            }
            let stats="\(name), \(heights.count) contacts, \(reads-before) probes, \(app.desktop.rising.qaRises-rises) rises"
            try require(!app.desktop.rising.qaSlow,"lookup budget exceeded at \(firstSlow ?? name), checked at \(stats)")
            try require(reads>before,"no fast lookup: \(stats)")
            try require(app.desktop.rising.qaRises-rises>=2,"not enough measured rises: \(stats)")
            try require(heights.count>=2,"missing distinct edge contacts: \(stats)")
        }
        if test != .close {
            if test == .skipped {move(180)}
            var stoppedAt=reads
            for tick in 1...24 {
                try advance()
                try checkPeer()
                if tick==16 {stoppedAt=reads}
                if !moving {
                    try require(d[0]>0 && d[18]==0 && d[21]==0 && abs(d[2]-floor)<1.1,
                                "unexpected lift on a stationary or discontinuous edge")
                }
            }
            try require(cover != nil && !app.desktop.rising.qaTracking && reads==stoppedAt,
                        "fast polling did not finish")
            if moving {
                try require(d[21]==Double(panel.windowNumber) && abs(d[2]-(floor-start-CGFloat(steps*6)))<1.1,
                            "lost contact at rest")
            } else if test == .still {
                try require((1...2).contains(reads-before) && app.desktop.rising.qaRises==rises,
                            "stationary edge polling")
            } else {
                if test == .fixed {
                    try require(reads==before && app.desktop.rising.qaRises==rises,"polled an open popup")
                } else {
                    try require(reads>before && app.desktop.rising.qaRises==rises+1,"missing discontinuity")
                }
                try require(behind() && abs(d[1]-startX)>3,"finished popup did not mask a moving walker")
            }
        } else {
            try require(d[18]==1 && d[21]==Double(panel.windowNumber) && app.desktop.rising.qaTracking,
                        "expected an active ride before closing")
        }
        let releaseY=d[2]
        var fell=false,landed=false
        panel.orderOut(nil)
        for _ in 0..<80 {
            try advance()
            if cover==nil && d[18]==4 && d[2]>releaseY && d[2]<floor {fell=true}
            if fell && d[18]==5 && abs(d[2]-floor)<1.1 {landed=true}
            if cover==nil && d[18]==0 && abs(d[2]-floor)<1.1 {break}
        }
        if moving {try require(landed,"expected a fall and landing before walking again")}
        let stoppedAt=reads
        try advance(8)
        try require(cover==nil && app.desktop.rising.id==0 && reads==stoppedAt &&
                    !app.desktop.rising.qaTracking && d[0]>0 && d[18]==0 &&
                    d[21]==0 && abs(d[2]-floor)<1.1 && app.layers[0].sprite.gameMask.isEmpty,
                    "popup removal and return")
        print("rising PASS",name,"distinct contacts",heights.count,"fast reads",reads-before)
    }
}
#endif
