import AppKit
import QuartzCore

enum DayMode:Int {
    case free=0,game,video,work,boss,hunt,rest
    fileprivate var usesMaple:Bool {self == .boss || self == .hunt}
    fileprivate var needsWindow:Bool {usesMaple || self == .game || self == .video}
}

// A pinned window is identified by both its number and its owner. No title
// or application name is stored or sent across the bridge.
struct DayWindow:Equatable {
    let token:GameClip.Token
    let frame,work:CGRect
    init?(_ desktop:Desktop,mode:DayMode,token:GameClip.Token?) {
        guard desktop.hasInventory,mode.needsWindow,
              let window=desktop.clipScene.windows.first(where:{
                  desktop.external($0) && (!mode.usesMaple || $0.game) &&
                  ($0.token==token || (mode.usesMaple && token==nil))
              }) else{return nil}
        var best:CGFloat=0,screen=CGRect.zero
        for work in desktop.work {
            let hit=window.frame.intersection(work)
            if !hit.isEmpty && hit.width*hit.height>best {
                best=hit.width*hit.height;screen=work
            }
        }
        guard best>0 else{return nil}
        self.token=window.token
        frame=window.frame
        work=screen
    }
}

final class DayController:ObservableObject {
    @Published private(set) var mode=DayMode.free
    @Published private(set) var homeSide=1
    @Published private(set) var homeVisible=true
    @Published private(set) var homeMoved=false
    private(set) var homeAnchor:HomeAnchor?
    @Published private(set) var message=""
    private let engine:Runtime
    // These closures belong to the app, which owns the desktop scan.
    var refresh:((Double)->Desktop?)?
    var protect:((GameClip.Token?)->Void)?
    private var menuFront:GameClip.Token?
    private(set) var pinned:GameClip.Token?
    private(set) var target:DayWindow?
    private var lastScan:Int?
    private var inventoryReady=false
    private let waiting="지정한 창이 다시 보이면 이어갈게요."
    #if QA
    private(set) var sends=0
    #endif
    init(_ engine:Runtime) {self.engine=engine}
    func cottagePixels(phase:Int?=nil)->Data? {engine.cottagePixels(phase:phase)}
    func homePhase()->Int? {
        let phase=Int(engine.send(54))-1
        return (0...3).contains(phase) ? phase:nil
    }

    // Capture this before the popover opens. Clicking the menu can change
    // the active app, and a different window may be in front by selection.
    func beginMenu(_ desktop:Desktop) {
        menuFront=desktop.hasInventory ? desktop.externalFront:nil
        message=pinned != nil && target==nil ? waiting:""
    }

    @discardableResult func choose(_ requested:DayMode)->Bool {
        let now=CACurrentMediaTime()
        var selected:DayWindow?
        if requested.needsWindow {
            if let desktop=refresh?(now) {
                selected=DayWindow(desktop,mode:requested,token:requested.usesMaple ? nil:menuFront)
            }
            guard selected != nil else{
                message=requested.usesMaple ? "메이플스토리 창을 먼저 열어 주세요." :
                    "사용할 창을 클릭한 뒤 펫을 다시 우클릭해 주세요."
                return false
            }
        }
        if requested != mode || selected != target {
            guard send(requested,homeSide,homeVisible,selected,now) else{return false}
            pinned=selected?.token
            target=selected
            lastScan=nil
            protect?(pinned)
            mode=requested
        }
        message=""
        return true
    }
    func setHome(side:Int,visible:Bool) {
        guard side == -1 || side==1 else{return}
        if side != homeSide || visible != homeVisible {
            guard send(mode,side,visible,target,CACurrentMediaTime()) else{return}
            homeSide=side;homeVisible=visible
        }
        // Choosing either corner explicitly also exits free placement when
        // the last selected corner hasn't changed.
        if visible && homeMoved {_=placeHome(nil)}
    }
    func setHomeVisible(_ visible:Bool) {
        guard visible != homeVisible,send(mode,homeSide,visible,target,CACurrentMediaTime()) else{return}
        homeVisible=visible
    }
    @discardableResult func placeHome(_ anchor:HomeAnchor?)->Bool {
        if homeAnchor==anchor {return true}
        if anchor?.position != homeAnchor?.position {
            let values:[Double]=anchor.map{[$0.position.x,$0.position.y]} ?? []
            guard engine.send(53,values)==1 else{return false}
        }
        homeAnchor=anchor
        if homeMoved != (anchor != nil) {homeMoved=anchor != nil}
        return true
    }
    func observe(_ desktop:Desktop,now:Double) {
        guard let pinned,lastScan != desktop.clipScene.revision || inventoryReady != desktop.hasInventory else{return}
        lastScan=desktop.clipScene.revision
        inventoryReady=desktop.hasInventory
        // A missing, minimized or fully obscured target is a pause. Never
        // substitute another window of the same app or a reused window ID.
        let found=DayWindow(desktop,mode:mode,token:pinned)
        guard found != target,send(mode,homeSide,homeVisible,found,now) else{return}
        target=found
        message=found==nil ? waiting:""
    }
    private func send(_ mode:DayMode,_ side:Int,_ visible:Bool,_ window:DayWindow?,_ now:Double)->Bool {
        let r=window?.frame ?? .zero,w=window?.work ?? .zero
        // AppKit points match the Mac core's logical desktop (DPI factor 1).
        let packet:[Double]=[Double(mode.rawValue),Double(side),visible ? 1:0,now,Double(window?.token.id ?? 0),
                             r.minX,r.minY,r.width,r.height,w.minX,w.minY,w.width,w.height,1]
        guard engine.send(44,packet)==1 else{
            message="산책 상태가 바뀌었어요. 다시 선택해 주세요."
            return false
        }
        #if QA
        sends+=1
        #endif
        return true
    }
}

// Count walkers by their contact point. Keep a settled room on ties,
// otherwise use roster order. Ignore a brief crossing of a display seam.
struct HomeDisplay {
    private var current:CGRect?,pending:CGRect?
    private var since=0.0
    mutating func choose(_ work:[CGRect],feet:[CGPoint],now:Double)->CGRect? {
        var votes=[Int](repeating:0,count:work.count)
        var order=[Int]()
        for foot in feet {
            guard let i=work.firstIndex(where:{$0.contains(foot)}) else{continue}
            if votes[i]==0 {order.append(i)}
            votes[i]+=1
        }
        guard let i=order.max(by:{votes[$0]<votes[$1]}) else{
            current=nil;pending=nil;return nil
        }
        let winner:CGRect
        if let current,let settled=work.firstIndex(of:current),votes[settled]==votes[i] {
            winner=current
        } else {winner=work[i]}
        guard let old=current,old != winner,work.contains(old) else{
            current=winner;pending=nil;return current
        }
        if pending != winner {pending=winner;since=now}
        if now-since>=0.25 {current=winner;pending=nil}
        return current
    }
}
