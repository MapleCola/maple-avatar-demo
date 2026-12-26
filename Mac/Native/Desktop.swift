import AppKit

// NSScreen uses bottom-left coordinates. Core Graphics and the engine use top-left
// points referred to the primary screen, even if another display is active.
func topY()->CGFloat { NSScreen.screens.first?.frame.maxY ?? 0 }
func flip(_ r:CGRect,_ top:CGFloat)->CGRect {
    CGRect(x:r.minX,y:top-r.maxY,width:r.width,height:r.height)
}
func globalPointer(_ top:CGFloat)->CGPoint {
    let m=NSEvent.mouseLocation
    return CGPoint(x:m.x,y:top-m.y)
}
// Numeric values match WorkKind. Keep app identifiers local to this scan.
private enum FrontWork:Int {
    case unknown=0,writing,development,drawing,editing,game,maple

    static func classify(_ bundle:String?)->FrontWork {
        switch bundle?.lowercased() {
        case "com.microsoft.word","com.apple.iwork.pages","com.apple.textedit":return .writing
        case "com.apple.dt.xcode","com.microsoft.vscode":return .development
        case "com.adobe.photoshop","org.krita":return .drawing
        case "com.apple.finalcut","com.apple.imovieapp":return .editing
        case "com.apple.chess":return .game
        case "com.nexon.maplestory.kr.v1":return .maple
        default:return .unknown
        }
    }
}
struct Desktop {
    var scans=0
    var frontCount=0
    var ceiling:CGFloat=0
    private(set) var origin:PressOrigin?
    var nextRead:Double=0
    var work=[CGRect]()
    var wall=0
    #if QA
    var qaIdle:Double?
    var qaBottomInset:CGFloat=0
    var hitChecks=0
    var traceWindow:((Int,Int,CGRect,String)->Void)?
    var qaGameWindows=Set<Int>() {didSet {nextRead=0}}
    var qaCoverClick:CGPoint?
    var qaFrontOwner:pid_t? {didSet {nextRead=0}}
    var qaWorkCode:Int? {didSet {nextRead=0}}
    var qaKeepFront=false {didSet {nextRead=0}}
    #else
    private let qaIdle:Double?=nil
    #endif
    var inspector=0
    var rising=RisingWindow()
    var synthetic=false
    var syntheticPointer=CGPoint(x:-100000,y:-100000)
    var ownIDs=Set<Int>()
    private var previous=[Double]()
    private var surfaceRevision=0
    private var maskRevision=0
    private var empty=0
    private(set) var clipScene=GameClip.Scene()
    var gameCover:[CGRect] {clipScene.gameCover}
    private(set) var externalFront:GameClip.Token?
    private(set) var hasInventory=false
    private(set) var completeInventory=false
    var menuCover:[CGRect] {clipScene.baseCover.map {flip($0,ceiling)}}
    mutating func protectActivity(_ token:GameClip.Token?) {
        guard token != clipScene.activity else{return}
        replacedActivity=false
        clipScene.protect(token)
        nextRead=0
    }
    // Retain positive evidence even if a later scan omits this number before
    // DayController observes the change. A miss alone is never a replacement.
    private(set) var replacedActivity=false
    mutating func observeActivityOwner(_ id:Int,_ owner:pid_t?) {
        if let pin=clipScene.activity,id==pin.id,let owner,owner>0,owner != pin.owner {
            replacedActivity=true
        }
    }
    // In an isolated check, only the app's own mock windows are enumerated.
    // The inspector, overlay panels, home and menu can never be targets.
    func external(_ window:GameClip.Window)->Bool {
        window.normal && window.displayLevel && window.id>0 && window.owner>0 &&
        window.id != inspector && window.id != wall && !ownIDs.contains(window.id) &&
        (synthetic || window.owner != getpid())
    }
    var mousePosition:CGPoint?
    var ignoreCoverClick=false
    private var pointerSent=false
    private var maskOnlyRevision:Int?
    // Use Main.tick's one existing sample. Never pass a pressed, obscured or
    // out-of-display point to the walkers. QA uses only its own fixture point.
    private mutating func sharePointer(_ engine:Runtime,_ now:Double,paused:Bool) {
        let point=synthetic ? syntheticPointer : mousePosition.map {CGPoint(x:$0.x,y:ceiling-$0.y)}
        guard hasInventory,!awaitingRear,!rising.isolated,let masks=clipScene.pointerCover else {
            if pointerSent {engine.send(56);pointerSent=false}
            maskOnlyRevision=nil
            return
        }
        var sample:[Double]
        if !paused,!ignoreCoverClick,let p=point,p.x.isFinite,p.y.isFinite,
           work.contains(where:{$0.contains(p)}),
           !masks.contains(where:{!$0.intersection(CGRect(x:p.x,y:p.y,width:1,height:1)).isEmpty}) {
            maskOnlyRevision=nil
            sample=[now,Double(p.x),Double(p.y)]
        } else if work.count>1 {
            // No pointer sample. Keep protected geometry available to the
            // seam planner even while the pointer itself is inside a mask.
            if maskOnlyRevision==clipScene.revision {return}
            maskOnlyRevision=clipScene.revision
            sample=[-0x4D41534B] // MASK
        } else {
            if pointerSent {engine.send(56);pointerSent=false}
            maskOnlyRevision=nil
            return
        }
        sample.reserveCapacity(3+4*masks.count)
        for mask in masks {
            sample.append(mask.minX);sample.append(mask.minY)
            sample.append(mask.width);sample.append(mask.height)
        }
        pointerSent=engine.send(56,sample)==1
        if !pointerSent {maskOnlyRevision=nil}
    }
    private var leftDown=true
    private var click:Int?
    private var activation:pid_t?
    private(set) var activeWindow=0
    // One-based index in the native geometry packet, not the filtered list
    // of drawable windows. Even an excluded window with ID 0 has geometry.
    private var frontSlot=0
    private var frontWork:FrontWork?
    private var pressed:GameClip.Token?
    private var priorPoint:CGPoint?
    private var moving=[GameClip.Token:Double]()
    private var nextTrack=0.0
    private var awaitingRear=false

    mutating func activated(_ pid:pid_t) {
        activation=pid
        nextRead=0
    }

    private func frontRequest()->(owner:pid_t?,keep:GameClip.Token?,app:NSRunningApplication?) {
        #if QA
        if synthetic {return qaKeepFront ? (nil,clipScene.foreground,nil):(qaFrontOwner,nil,nil)}
        #endif
        guard !synthetic,!rising.isolated else{return (nil,nil,nil)}
        // A tray or nonactivating panel can briefly own keyboard focus.
        // Keep the previous document only while that exact window survives.
        guard let app=NSWorkspace.shared.frontmostApplication,app.processIdentifier>0 else {
            return (nil,clipScene.foreground,nil)
        }
        let pid=app.processIdentifier
        if pid==getpid() && NSApp.keyWindow?.windowNumber != inspector &&
            NSApp.keyWindow?.sheetParent?.windowNumber != inspector {return (nil,clipScene.foreground,nil)}
        return (pid,nil,pid==getpid() ? nil:app)
    }

    private func visibleWindows()->[[String:Any]]? {
        #if QA
        if let id=rising.qaWindow {
            guard let number=CGWindowID(exactly:id) else{return []}
            return WindowExclusions.windowInfo(number)?.filter {
                $0[kCGWindowNumber as String] as? Int==id &&
                $0[kCGWindowOwnerPID as String] as? pid_t==getpid() &&
                $0[kCGWindowIsOnscreen as String] as? Bool==true
            }
        }
        #endif
        if synthetic {
            // Only this process's synthetic windows, in their real z-order.
            return NSWindow.windowNumbers(options:[])?.compactMap { number in
                guard let w=NSApp.window(withWindowNumber:number.intValue),
                      w.isVisible,!w.isMiniaturized else{return nil}
                return [kCGWindowLayer as String:w.level.rawValue,kCGWindowNumber as String:w.windowNumber,
                        kCGWindowBounds as String:flip(w.frame,ceiling).dictionaryRepresentation,
                        kCGWindowOwnerPID as String:getpid(),kCGWindowAlpha as String:Double(w.alphaValue)]
            }
        }
        return CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements],kCGNullWindowID) as? [[String:Any]]
    }

    private func interactive(_ id:Int,at point:CGPoint,below above:Int)->Bool {
        if synthetic {return NSApp.window(withWindowNumber:id)?.ignoresMouseEvents==false}
        return NSWindow.windowNumber(at:point,belowWindowWithWindowNumber:above)==id
    }

    private func fixed(_ w:GameClip.Window)->Bool {
        clipScene.protected(w) || w.excluded || (w.displayLevel && work.contains(where:{!$0.isEmpty && w.frame.contains($0)}))
    }

    private mutating func trackMasks(_ stack:[GameClip.Window],_ now:Double) {
        guard !synthetic,!rising.isolated else{return}
        if let id=click,let target=stack.first(where:{!$0.coverOnly && $0.id==id}),let point=mousePosition {
            // Ordinary window controls can maximize a window on release.
            // A click in the document body alone should not start polling.
            if fixed(target) || (target.displayLevel && ceiling-point.y<=target.frame.minY+56) {
                pressed=target.token;priorPoint=point
            }
        }
        if let key=pressed,!stack.contains(where:{!$0.coverOnly && $0.token==key}) {pressed=nil;priorPoint=nil}
        guard stack != clipScene.coverWindows else{return}
        if !moving.isEmpty {moving=moving.filter {key,t in now<t && stack.contains(where:{!$0.coverOnly && $0.token==key})}}
        for w in stack where !w.coverOnly && fixed(w) {
            let prior=clipScene.coverWindows.first(where:{$0.token==w.token})
            if prior.map({$0.frame != w.frame}) ?? clipScene.protected(w) {moving[w.token]=now+0.2}
        }
    }

    // Follow only the pressed or recently moving masks. Batch their IDs
    // once per tick, preserving the regular cadence of full inventory scans.
    private mutating func followMasks(_ now:Double) {
        guard hasInventory,!synthetic,!awaitingRear,now+0.001>=nextTrack,pressed != nil || !moving.isEmpty else{return}
        moving=moving.filter {$0.value>now}
        var targets=Set(moving.keys)
        if let key=pressed,mousePosition != priorPoint {targets.insert(key)}
        guard !targets.isEmpty else{return}
        nextTrack=now+1.0/40
        let ids=targets.compactMap{CGWindowID(exactly:$0.id)}
        guard let info=WindowExclusions.windowInfo(ids) else{return}
        priorPoint=pressed==nil ? nil:mousePosition
        var byID=[Int:[String:Any]]()
        for item in info {
            if let id=item[kCGWindowNumber as String] as? Int {byID[id]=item}
        }
        var windows=clipScene.coverWindows
        var changed=false
        for i in windows.indices.reversed() where targets.contains(windows[i].token) {
            let old=windows[i],key=old.token
            let item=byID[old.id]
            let owner=item?[kCGWindowOwnerPID as String] as? pid_t
            observeActivityOwner(old.id,owner)
            // Missing metadata is inconclusive. A minimized window drops
            // only its mask. A closed or reused number also loses its rule.
            if item != nil && (owner ?? 0)<=0 {continue}
            if item==nil || owner != old.owner || item?[kCGWindowIsOnscreen as String] as? Bool==false {
                if owner != old.owner {WindowExclusions.retire(old.id,owner:old.owner)}
                windows.remove(at:i);moving[key]=nil
                if pressed==key {pressed=nil;priorPoint=nil}
                if work.allSatisfy({old.frame.contains($0)}) {awaitingRear=true;nextRead=0;return}
                changed=true;scanAt=0;continue
            }
            guard let item,item[kCGWindowIsOnscreen as String] as? Bool==true,
                  let dict=item[kCGWindowBounds as String] as? NSDictionary,let r=CGRect(dictionaryRepresentation:dict),
                  !r.isEmpty,old.frame != r else{continue}
            // The front-to-back scan stops at an all-display cover. Never
            // reveal a gap before reading the windows that were skipped.
            if work.allSatisfy({old.frame.contains($0)}) && !work.allSatisfy({r.contains($0)}) {
                awaitingRear=true;nextRead=0;return
            }
            var updated=old;updated.frame=r
            guard fixed(old) || fixed(updated) else{continue}
            if fixed(old) != fixed(updated) {scanAt=0}
            windows[i]=updated;changed=true;moving[key]=now+0.2
        }
        if changed {clipScene.update(windows,foreground:clipScene.foreground)}
    }

    mutating func update(_ engine:Runtime,_ now:Double,_ resting:Bool,_ force:Bool=false,forPress:Bool=false) {
        if surfaceRevision != WindowExclusions.revision {
            surfaceRevision=WindowExclusions.revision
            nextRead=0
        }
        let buttons = synthetic || rising.isolated ? 0:NSEvent.pressedMouseButtons
        let down = buttons & 1 != 0
        // Event-time protection is independent of the shared pointer sample.
        // Do not turn the last render's cursor into an external click or visit.
        let schedule=(scanAt,nextRead)
        defer {
            if forPress {
                if hasInventory {scanAt=schedule.0;nextRead=schedule.1}
            } else {sharePointer(engine,now,paused:resting || buttons != 0)}
        }
        if !forPress && down && !leftDown && !ignoreCoverClick,let point=mousePosition {
            // Only on a press. The existing pointer sample identifies the
            // actual clicked window even when application focus did not move.
            click=NSWindow.windowNumber(at:point,belowWindowWithWindowNumber:0)
            nextRead=0
        }
        if !down,let key=pressed {
            moving[key]=now+0.2
            pressed=nil;priorPoint=nil
        }
        leftDown=down
        if !force && nextRead>0 && (now<nextRead || now<scanAt) && !rising.isolated {followMasks(now)}
        guard force || now>=nextRead else{
            if rising.poll(now) {engine.send(42,rising.packet)}
            return
        }
        let screens=NSScreen.screens
        guard let primary=screens.first else{
            hasInventory=false;completeInventory=false;externalFront=nil
            engine.send(2)
            scanAt=0;nextRead=now+(resting ? 0.25:0.15)
            return
        }
        let oldCeiling=ceiling,oldWork=work
        ceiling=primary.frame.maxY
        work=screens.map{flip($0.visibleFrame,ceiling)}
        #if QA
        // The test recording includes the work area only. Reserve space
        // under its synthetic floor so feet do not spill out of frame.
        if synthetic && qaBottomInset>0 && work[0].height>700 {
            work[0].size.height-=qaBottomInset
        }
        #endif
        // Idle age only, never read the contents of keystrokes.
        let idle:Double = synthetic || rising.isolated ? (qaIdle ?? 0) :
            (CGEventType(rawValue:UInt32.max).map {
                CGEventSource.secondsSinceLastEventType(.combinedSessionState,eventType:$0)
            } ?? -1)
        let idleMs=idle.isFinite && idle>=0 ? min(idle,600)*1000 : -1
        var d=[idleMs,Double(inspector),Double(work.count),0.0,0.0,0.0,0.0,0.0]
        for (i,s) in screens.enumerated() {
            let w=work[i],r=flip(s.frame,ceiling)
            d += [w.minX,w.minY,w.width,w.height,r.minX,r.minY,r.width,r.height]
        }
        // Removing the last screen leaves an identical prefix. Never pair a
        // cached extra screen and its windows with a shorter list of live IDs.
        let refresh = force || nextRead==0 || now>=scanAt || previous.count<d.count ||
            previous[2] != d[2] || !previous[8..<d.count].elementsEqual(d.dropFirst(8))
        if refresh {
            scans+=1
            hasInventory=false;completeInventory=false;externalFront=nil
            guard let list=visibleWindows() else{
                // A failed scan cannot reproject old masks onto a new desktop.
                ceiling=oldCeiling;work=oldWork
                if rising.id != 0 {rising.scan(nil,now,resting);engine.send(42)}
                engine.send(2)
                scanAt=0
                // A failed lookup must not turn a scheduled scan into a
                // per-frame retry. Keep the usual desktop sample interval.
                nextRead=now+(resting ? 0.25:0.15)
                return
            }
            awaitingRear=false
            var panel:RisingWindow.Panel?
            var primaryPopup=0
            let front=frontRequest()
            var focus:GameClip.Token?
            activeWindow=0;frontSlot=0;frontWork=nil
            var sawNormal=false
            var stack=[GameClip.Window]()
            var count=0,above=0
            let popup=Int(CGWindowLevelForKey(.popUpMenuWindow))
            let displays=screens.map{flip($0.frame,ceiling)}
            var fallbackFocus:GameClip.Token?
            completeInventory=true
            for (row,item) in list.enumerated() {
                guard let level=item[kCGWindowLayer as String] as? Int, let id=item[kCGWindowNumber as String] as? Int else {continue}
                if id==clipScene.activity?.id {observeActivityOwner(id,item[kCGWindowOwnerPID as String] as? pid_t)}
                if wall>0 && id==wall { break }
                // Exclude all nearer windows from this window's mouse hit test,
                // including our own overlays. Never send a mouse event.
                defer {above=id}
                let tail=count>=64 || row>=256
                if tail {completeInventory=false}
                if ownIDs.contains(id) || level<0 || level>popup || (item[kCGWindowAlpha as String] as? Double ?? 1)<0.04 {continue}
                guard let dict=item[kCGWindowBounds as String] as? NSDictionary,
                      let r=CGRect(dictionaryRepresentation:dict),r.width>0,r.height>0,
                      r.minX.isFinite,r.minY.isFinite,r.maxX.isFinite,r.maxY.isFinite else{continue}
                var idx=0,best:CGFloat=0
                for (i,w) in work.enumerated(){let a=r.intersection(w);if !a.isNull && a.width*a.height>best {idx=i;best=a.width*a.height}}
                if tail || r.width<=12 || r.height<=12 || best<=0 {
                    // Same CG snapshot, no extra hit tests. Keep the 64
                    // ordinary slots and all selection evidence untouched.
                    guard let pid=item[kCGWindowOwnerPID as String] as? pid_t,pid>0,
                          best>0 || displays.contains(where:{!$0.intersection(r).isEmpty}) else{continue}
                    let key=GameClip.Token(id:id,owner:pid)
                    let candidate=focus==nil && fallbackFocus==nil && level==0 &&
                        (synthetic || pid != getpid() || id==inspector) && (front.owner==pid || front.keep==key)
                    var policy=WindowExclusions.knownProtection(id,owner:pid,now:now)
                    // A per-process cache expiry alone cannot drop a known
                    // exclusion while this exact ID and owner remain visible.
                    if maskRevision==surfaceRevision,
                       let previous=clipScene.coverWindows.first(where:{$0.token==key}) {
                        policy.manual = policy.manual || previous.excluded
                        policy.game = policy.game || previous.game
                    }
                    #if QA
                    if qaGameWindows.contains(id) {policy.game=true}
                    #endif
                    guard candidate || key==clipScene.activity || policy.game || policy.manual else{continue}
                    stack.append(GameClip.Window(id:id,owner:pid,frame:r,game:policy.game,normal:false,
                                                 excluded:policy.manual,displayLevel:level==0,coverOnly:true))
                    if candidate {fallbackFocus=key}
                    continue
                }
                if level==popup {
                    if d[6]==0 {primaryPopup=id;d[4]=r.minX;d[5]=r.minY;d[6]=r.width;d[7]=r.height}
                }
                // A clear borderless helper can report a global alpha of 1.
                // Only offer a normal, interactive edge. A zero handle is a
                // rectangle that can obscure other edges but cannot be climbed.
                let full=r.contains(work[idx])
                var hit=false
                if level != popup {
                    let visible=r.intersection(work[idx])
                    let point=NSPoint(x:visible.midX,y:ceiling-visible.minY-min(12,visible.height/2))
                    #if QA
                    hitChecks+=1
                    #endif
                    hit=interactive(id,at:point,below:above)
                    // Ignore non-interactive HUDs above the ordinary window layer.
                    if level>0 && !hit {
                        // A direct exclusion can refer to a click-through
                        // window. It remains a mask, never a support.
                        let policy=WindowExclusions.policy(item,id:id,now:now)
                        guard policy.manual,let pid=item[kCGWindowOwnerPID as String] as? pid_t else{continue}
                        stack.append(GameClip.Window(id:id,owner:pid,frame:r,game:policy.game,normal:false,
                                                     excluded:true,displayLevel:false,coverOnly:true))
                        continue
                    }
                }
                var supports=level==0 && hit && !full
                // A blocked window still covers the same part of every rear window.
                var policy=WindowExclusions.policy(item,id:id,now:now)
                if panel==nil && !policy.excluded && level>0 && (primaryPopup==0 || primaryPopup==id) {
                    panel=rising.candidate(item,id,level,r,work[idx])
                }
                #if QA
                if qaGameWindows.contains(id) {policy=(policy.excluded || WindowExclusions.blockGame,true,policy.manual)}
                #endif
                // A clear helper can also be smaller than the display. Keep
                // it out of both the visible stack and the engine's seat
                // probes so a visible room accepts the same drop at any size.
                if level==0 && !hit && !policy.manual && !policy.game {
                    #if QA
                    traceWindow?(id,level,r,"pass-through")
                    #endif
                    continue
                }
                var activity=false
                // A foreground change mid-scan can leave a matching app
                // behind a different interactive window. Never classify it.
                let firstNormal=level==0 && hit && !sawNormal
                if firstNormal {sawNormal=true}
                if (policy.game || policy.manual || supports || full || level>0), let pid=item[kCGWindowOwnerPID as String] as? pid_t {
                    let window=GameClip.Window(id:id,owner:pid,frame:r,game:policy.game,normal:level==0 && id != inspector,
                                               excluded:policy.manual,displayLevel:level==0)
                    stack.append(window)
                    if focus==nil && hit && level==0 && (synthetic || pid != getpid() || id==inspector) &&
                        (front.owner==pid || front.keep==window.token) {
                        focus=window.token
                        frontSlot=count+1
                        if external(window) {
                            // A retained mask through a focus gap is not a
                            // fresh document selection for the next menu.
                            if front.owner==pid {externalFront=window.token}
                            if firstNormal,let app=front.app,app.processIdentifier==pid {
                                frontWork=FrontWork.classify(app.bundleIdentifier)
                            }
                            #if QA
                            if synthetic,firstNormal,qaFrontOwner==pid,pid==getpid(),let qaWorkCode {
                                frontWork=FrontWork(rawValue:qaWorkCode)
                            }
                            #endif
                        }
                    }
                    activity=window.token==clipScene.activity
                }
                let excluded=supports && (policy.excluded || activity)
                if excluded {supports=false}
                // No Accessibility permission. Use only the frontmost app's
                // first interactive normal window in the existing z-order.
                // A full-size or excluded front window consumes this slot too.
                if frontSlot==count+1 && supports {activeWindow=id}
                #if QA
                traceWindow?(id,level,r,excluded ? "excluded" : id==activeWindow ? "active" : supports ? "support" : full ? "full" : level>0 ? "raised" : "pass-through")
                #endif
                d += [supports ? Double(id) : 0,Double(idx),r.minX,r.minY,r.width,r.height]
                count+=1
                // A selected game or video can still be present behind a
                // maximized window. Distinguish full cover from disappearance.
                if full && work.allSatisfy({r.contains($0)}) &&
                    (clipScene.activity==nil || stack.contains(where:{$0.token==clipScene.activity})) {
                    if row+1<list.count {completeInventory=false}
                    break
                }
            }
            #if QA
            if synthetic {
                click=qaCoverClick.flatMap {point in stack.first(where:{$0.frame.contains(point)})?.id}
                qaCoverClick=nil
            }
            #endif
            rising.scan(panel,now,resting)
            trackMasks(stack,now)
            clipScene.work=work
            clipScene.displays=displays
            clipScene.update(stack,clickedID:click,activeOwner:activation,foreground:focus ?? fallbackFocus)
            maskRevision=surfaceRevision
            origin=PressOrigin(primary)
            hasInventory=true
            click=nil;activation=nil
            d[3]=Double(count);frontCount=count;previous=d
            empty=count==0 ? min(4,empty+1) : 0
            let quiet=gameCover.isEmpty && clipScene.foreground==nil &&
                (clipScene.fixedCover.isEmpty || idle>0.35 && !down)
            scanAt=now+(resting && quiet ? 0.8 : count>0 ? 0.149 : 0.18*Double(max(1,empty)))
        }else{
            d=previous
            d[0]=idleMs
        }
        d.append(down ? 1 : 0)
        // Optional trailer after the button state keeps the original geometry
        // packet readable by old engines. IDs are local to the display session.
        for screen in screens {
            d.append((screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.doubleValue ?? 0)
        }
        d.append(Double(surfaceRevision))
        if rising.id != 0 {d.append(contentsOf:rising.packet)}
        if frontSlot>0 {
            // "FRON": active boarding exclusion plus an explicit geometry
            // slot. The popup trailer and older active-ID form stay distinct.
            d += [Double(activeWindow),-0x46524F4E,Double(frontSlot)]
            if !awaitingRear,let frontWork {d += [-0x574F524B,Double(frontWork.rawValue)]}
        }
        // TIME uses the frame clock. Reusing a snapshot between polls must
        // not make the last input appear to have happened again.
        d += [-0x54494D45,now]
        engine.send(2,d)
        nextRead=now+(resting ? 0.25:0.15)
    }
    private var scanAt=0.0
}
final class FloatPanel:NSPanel {
    override var canBecomeKey:Bool{false}
    override var canBecomeMain:Bool{false}
    init() {
        super.init(contentRect:NSRect(x:0,y:0,width:4,height:4),styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        hasShadow=false;isOpaque=false;backgroundColor = .clear;level = .floating
        hidesOnDeactivate=false;becomesKeyOnlyIfNeeded=true;isReleasedWhenClosed=false
        ignoresMouseEvents=true;isMovable=false;animationBehavior = .none
        collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle,.stationary]
    }
    override func constrainFrameRect(_ frameRect:NSRect,to screen:NSScreen?)->NSRect{frameRect}
    func show(at rect:CGRect){
        if frame.size != rect.size {setFrame(rect,display:false)}
        else if frame.origin != rect.origin {setFrameOrigin(rect.origin)}
        if !isVisible {orderFrontRegardless()}
    }
}
struct Rungs:Equatable{
    var kind=0,x=0.0,start=0.0,bottom=0.0,rung=0.0,step=0.0
}
final class SpriteView:NSView {
    var synthetic=false
    var texture:Texture?
    var right=false
    var z=1.0
    var origin=CGPoint.zero
    var rail=Rungs()
    var gameMask=[CGRect]()
    var hitBody:CGRect?
    var onMouse:((Int32,CGPoint)->Bool)?
    private func at(_ e:NSEvent)->CGPoint {
        let p=window?.convertPoint(toScreen:e.locationInWindow) ?? (synthetic ? e.locationInWindow:NSEvent.mouseLocation)
        return CGPoint(x:p.x,y:topY()-p.y)
    }
    private var releasedAt:Double?
    // AppKit may queue mouseUp behind the render tick that first observes the button up.
    func checkCapture(_ now:Double) {
        guard held && NSEvent.pressedMouseButtons & 1 == 0 else {releasedAt=nil;return}
        if let t=releasedAt {if now-t>0.12 {releaseMouse()}}
        else {releasedAt=now}
    }
    var held=false {didSet {releasedAt=nil}}
    var key=0.0
    override var isFlipped:Bool {true}
    override func acceptsFirstMouse(for event:NSEvent?)->Bool{true}
    private func covered(_ event:NSEvent)->Bool {
        let point=convert(event.locationInWindow,from:nil)
        return hitBody?.contains(point)==false || gameMask.contains(where:{$0.contains(point)})
    }
    override func mouseDown(with event:NSEvent){
        if event.modifierFlags.contains(.control) {rightMouseDown(with:event);return}
        guard !held,!covered(event) else{return}
        held=onMouse?(7,at(event)) ?? false
    }
    override func mouseDragged(with event:NSEvent){if held {held=onMouse?(8,at(event)) ?? false}}
    override func mouseUp(with event:NSEvent){
        if held { _=onMouse?(9,at(event)); held=false }
    }
    override func rightMouseDown(with event:NSEvent){
        if held {releaseMouse();return}
        guard !covered(event) else{return}
        _=onMouse?(31,at(event))
    }
    func releaseMouse(){if held {_=onMouse?(30,synthetic ? .zero:globalPointer(topY()));held=false}}
    func paint(_ c:CGContext) {
        guard let texture else{return}
        c.saveGState()
        defer {c.restoreGState()}
        if !gameMask.isEmpty {
            var visible=[bounds]
            for region in gameMask {
                visible=GameClip.remove(region,from:visible)
                if visible.isEmpty {return}
            }
            c.clip(to:visible)
        }
        if rail.kind>0 {
            let g=rail
            // The first rung has a centered stroke. Confine even the half
            // stroke and the last twist to the gap below the window.
            c.saveGState()
            c.clip(to:CGRect(x:0,y:g.start,width:bounds.width,height:max(0,g.bottom-g.start)))
            func line(_ a:CGFloat,_ b:CGFloat,_ x:CGFloat,_ y:CGFloat,_ width:CGFloat,_ color:NSColor) {
                c.setStrokeColor(color.cgColor);c.setLineWidth(width*z);c.move(to:CGPoint(x:a,y:b));c.addLine(to:CGPoint(x:x,y:y));c.strokePath()
            }
            let dark=NSColor(srgbRed:0.22,green:0.15,blue:0.18,alpha:1)
            let wood=NSColor(srgbRed:1,green:0.74,blue:0.36,alpha:1)
            for x in (g.kind==1 ? [g.x]:[g.x-12*z,g.x+12*z]){
                line(x,g.start,x,g.bottom,4,dark);line(x,g.start,x,g.bottom,2,wood)
            }
            if g.step>0 {
                var y=g.rung
                while y<g.bottom {
                    if g.kind==1 {line(g.x-z,y,g.x+z,y+2*z,1.25,dark)}
                    else {line(g.x-z*12,y,g.x+z*12,y,3.5,dark);line(g.x-z*12,y,g.x+z*12,y,1.8,wood)}
                    y+=g.step
                }
            }
            c.restoreGState()
        }
        c.interpolationQuality = .none
        c.translateBy(x:origin.x,y:origin.y+100*z)
        c.scaleBy(x:right ? -z:z,y:-z)
        c.draw(texture.image,in:CGRect(x:-150,y:0,width:300,height:300))
    }
    override func draw(_ rect:NSRect){
        guard let c=NSGraphicsContext.current?.cgContext else{return}
        c.clear(rect);paint(c)
    }
}
final class Overlay {
    let lane:Int
    let host=FloatPanel(), sprite=SpriteView()
    var accepting=false
    private enum DreamNotice { case pending, masked, sent }
    private var dreamNotice=DreamNotice.pending
    private var nextDreamProbe=0.0
    private var approvedReply=false
    private var passage=GameClip.Passage()
    private(set) var ticket:Int?
    private var popupRide=GameClip.PopupRide()
    private(set) var passingBehind=false
    private var partialCover=0
    // Keep the legacy clear / covered values. A negative value identifies
    // the only window partially covering a visible walker.
    var coverSignal:Double {passingBehind ? (partialCover>0 ? -Double(partialCover):1):0}
    var last=CGRect.zero
    private var lastCeiling:CGFloat?
    init(_ lane:Int) {
        self.lane=lane
        host.contentView=sprite
        host.title="메이플 파트너 \(lane+1)"
    }
    func hide(){
        sprite.releaseMouse()
        ticket=nil
        approvedReply=false
        dreamNotice = .pending
        nextDreamProbe=0
        if host.isVisible {host.orderOut(nil)}
        sprite.texture=nil;sprite.key=0
        sprite.gameMask=[];sprite.hitBody=nil
        passingBehind=false;passage=GameClip.Passage();popupRide=GameClip.PopupRide()
        host.ignoresMouseEvents=true;accepting=false
    }
    func update(_ d:[Double],_ engine:Runtime,_ top:CGFloat,_ pointer:CGPoint,
                gameCover:[CGRect]=[],scene:GameClip.Scene?=nil,popup:CGRect?=nil,popupID:Int=0,
                behindWithoutExit:Bool=true,ticket:Int?=nil) {
        let k=WalkPacket.body(lane)
        guard d.count>=k+24 else{hide();return}
        var key=d[k]
        if key==0{if sprite.key != 0 || sprite.held || host.isVisible {hide()};return}
        let x=d[k+1], y=d[k+2], z=d[k+3],right=d[k+4] != 0
        let box=CGRect(x:d[k+5],y:d[k+6],width:d[k+7],height:d[k+8])
        guard z>0 && z.isFinite && box.width>0 && box.height>0 && box.width<8000 && box.height<8000 else{hide();return}
        let origin=CGPoint(x:x-box.minX,y:y-box.minY)
        let rail = d[k+10]==0 ? Rungs():Rungs(kind:Int(d[k+10]),x:d[k+11]-box.minX,start:d[k+12]-box.minY,bottom:d[k+13]-box.minY,rung:d[k+14]-box.minY,step:d[k+15])
        let ink=WalkPacket.ink(lane)
        let body=d.count>=ink+4 && d[ink+2]>0 && d[ink+3]>0 ?
            CGRect(x:d[ink],y:d[ink+1],width:d[ink+2],height:d[ink+3]):box
        let current=ticket ?? (d.count>=WalkPacket.ticketCount ? Int(exactly:d[WalkPacket.ticket(lane)]):nil)
        if current != self.ticket {
            // Never transfer AppKit's pending drag or click to a new walker
            // that reused the same panel between display ticks.
            sprite.releaseMouse()
            passage=GameClip.Passage()
            popupRide=GameClip.PopupRide()
            dreamNotice = .pending
            nextDreamProbe=0
            approvedReply=false
            self.ticket=current
        }
        // On a narrow ledge the two reachable extremes can be much closer
        // than the edges of the screen. During a transfer they may be unknown.
        let edge=WalkPacket.bounds(lane),ground=WalkPacket.support(lane)
        let extended=d.count>=94 && d.count>ground
        let room=extended && d[edge].isFinite && d[edge+1].isFinite ?
            GameClip.Room(left:d[edge],right:d[edge+1]):nil
        let support=Int(extended ? d[ground]:d[k+21])
        let dragging=d[k+18]==6 // TravelMode.Held
        let held=sprite.held || dragging
        let onLedge=GameClip.onLedge(support,ground:d[k+21],mode:d[k+18],guide:d[k+10])
        var cover=scene.map {passage.regions($0,body:body,support:support,held:held,onLedge:onLedge,
                                             room:room,behindWithoutExit:behindWithoutExit)} ?? gameCover
        // Use the room's depth while on its steps. Even a window that has
        // never moved must cover seated bodies, thoughts and hit testing.
        // A press captures the release before a drag actually begins.
        // Keep a hanging rope in the room layer until the drag takes over.
        let indoors = !dragging && d.count>WalkPacket.indoor(lane) && d[WalkPacket.indoor(lane)]==1
        if indoors,let scene {
            for region in scene.homeCover where region.intersects(box) && !cover.contains(region) {
                cover.append(region)
            }
        }
        let riding=d[k+18]==1 && (support==popupID || d[k+21]==Double(popupID)) ? popupID:0
        if popupRide.masks(popupID,riding:riding,held:held),let popup {cover.append(popup)}
        passingBehind = !held && cover.contains(where:{!body.intersection($0).isEmpty})
        partialCover=passingBehind && !indoors && popup==nil ? (scene.map {passage.partialCover($0,body:body)} ?? 0):0
        let decoration=d.count>WalkPacket.thought(lane) ? d[WalkPacket.thought(lane)]:0
        let hideThought=decoration>0 && GameClip.fullyCovered(body,by:cover)
        let mask=hideThought ? [CGRect(origin:.zero,size:box.size)]:GameClip.localMask(cover,in:box)
        sprite.hitBody=body.offsetBy(dx:-box.minX,dy:-box.minY)
        let placementChanged=sprite.gameMask != mask || sprite.origin != origin || sprite.z != z || sprite.right != right || box.size != last.size
        // One request only for changed geometry or a new frame under a
        // nonempty mask. The initial receipt still travels solely via 71.
        if decoration != 1 || d[WalkPacket.inspect(lane)+2]>=0 {approvedReply=false}
        if approvedReply,!mask.isEmpty,placementChanged || sprite.key != key,let current {
            var fields=[Double(lane),Double(current),key]
            if mask.count>64 {
                // No proof of an unobstructed answer. Keep the real body
                // mask intact and conservatively retire its decoration.
                fields.append(contentsOf:[0,0,box.width,box.height])
            } else {
                fields.reserveCapacity(3+mask.count*4)
                for cut in mask {
                    fields.append(cut.minX);fields.append(cut.minY)
                    fields.append(cut.width);fields.append(cut.height)
                }
            }
            let replacement=engine.send(72,fields)
            if replacement>0 {key=Double(replacement);approvedReply=false}
        }
        let redraw=placementChanged || sprite.key != key || sprite.rail != rail
        if sprite.key != key {
            guard let t=engine.texture(key,WalkPacket.image(lane)) else{hide();return}
            sprite.texture=t;sprite.key=key
        }
        if redraw {sprite.gameMask=mask;sprite.origin=origin;sprite.z=z;sprite.right=right;sprite.rail=rail;sprite.needsDisplay=true}
        let hitX=Int(floor(150+(pointer.x-x)/z))
        let hitY=Int(floor(200+(pointer.y-y)/z))
        // A drag already owned by the pet must reach mouseUp, even fully hidden.
        let handle=sprite.held || (d[k+9]>0 && body.contains(pointer) && !cover.contains(where:{$0.contains(pointer)}) &&
                                   sprite.texture?.opaque(x:right ? 299-hitX:hitX,y:hitY)==true)
        if accepting != handle {host.ignoresMouseEvents = !handle;accepting=handle}
        if box != last || top != lastCeiling || !host.isVisible {
            host.show(at:flip(box,top));last=box;lastCeiling=top
        }
        if decoration==2,let current,!held,mask.isEmpty,host.isVisible {
            engine.send(57,[Double(lane),Double(current),key])
        }
        // A different animation cell does not start another dream. A
        // blocked one retries only if its placement or local clip changes.
        // Value 3 requests one final visibility check for a new reply.
        // A second question can replace the previous answer in one tick.
        if decoration == 3 {
            dreamNotice = .pending
            nextDreamProbe=0
        }
        if decoration != 3 && (decoration != 1 || d[WalkPacket.inspect(lane)+2]<0) {
            dreamNotice = .pending
            nextDreamProbe=0
        } else if dreamNotice != .sent, dreamNotice == .pending || placementChanged,
                  let current,!held,host.isVisible {
            dreamNotice = .masked
            if !passingBehind && mask.count<=64 {
                // A moving window can change the mask on every tick.
                // Retry at a low rate until the cut clears, then immediately.
                if !mask.isEmpty {
                    let now=ProcessInfo.processInfo.systemUptime
                    if now<nextDreamProbe {dreamNotice = .pending;return}
                    nextDreamProbe=now+0.2
                }
                var fields=[Double(lane),Double(current),key]
                for cut in mask {
                    fields.append(contentsOf:[cut.minX,cut.minY,cut.width,cut.height])
                }
                if engine.send(71,fields)==1 {
                    if decoration==3 {approvedReply=true} else {dreamNotice = .sent}
                }
            }
        }
    }
}
