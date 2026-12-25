#if QA
import AppKit

// The lake is the only simulated game. Use the two local robots and render
// their own SpriteViews in memory, never read any pixels from the display.
final class GameCoverCheck {
    private var stage=0,role=""
    private var next=0.0
    private var passed=true
    private var game=CGRect.null
    private var pressOffset=CGPoint.zero
    private var pointer=CGPoint.zero
    private var hiddenAt:CGFloat?
    private var through=false
    private var peerX:CGFloat=0
    private var stationaryX:CGFloat=0
    private enum Mode:String,CaseIterable {
        case game="game-cover",ordinary="window-cover",maximized="cover-max",ledge="cover-ledge"
        case excluded="cover-excluded"
    }
    private let mode:Mode
    private var prefix:String {mode.rawValue}
    var needsSecondWindow:Bool {mode != .game}

    init?(_ args:[String]) {
        guard let selected=Mode.allCases.first(where:{args.contains("--"+$0.rawValue)}) else{return nil}
        mode=selected
    }

    func setup(_ q:Inspection) {
        let a=q.a
        a.model.samples(2)
        for i in [1,0] {
            a.model.select(i)
            a.model.edit {p in
                p.size=50;p.speed=125;p.walk=0;p.jump=0;p.climb=0;p.life=0
            }
        }
        q.lake.styleMask = .borderless
        q.lake.hasShadow=false
        let id=q.lake.windowNumber
        if mode == .ledge || mode == .excluded || mode == .maximized {
            q.hills?.styleMask = .borderless
            q.hills?.hasShadow=false
            a.desktop.qaGameWindows=[]
        } else {
            a.desktop.qaGameWindows=[needsSecondWindow ? q.hills!.windowNumber:id]
        }
        a.desktop.traceWindow={ [weak self] number,_,_,kind in
            if number==id {self?.role=kind}
        }
        // Activation can resize visibleFrame when a Dock moves. Keep the
        // fixture backdrop on this entire display, even with a second display.
        DispatchQueue.main.async {
            a.conceal()
            q.wall.setFrame(NSScreen.screens[0].frame,display:true)
            a.desktop.nextRead=0
        }
    }

    private func expect(_ ok:Bool,_ label:String) {
        if !ok {passed=false}
        print(prefix,ok ? "PASS":"FAIL",label)
    }

    private func finish(_ q:Inspection) {
        q.stop=true
        q.a.desktop.traceWindow=nil
        if mode == .excluded {WindowRules.shared.fixture=nil}
        if (mode == .maximized || mode == .ledge || mode == .excluded) && q.a.testing && q.a.isolated && !WindowRules.shared.persists {
            WindowRules.shared.setBehindWithoutExit(true)
        }
        WindowExclusions.apply(blockMaple:WindowRules.shared.blockMaple,appKeys:[],windowIds:[])
        print(prefix,"verdict",passed)
        DispatchQueue.main.async {q.a.quit()}
    }

    private func place(_ q:Inspection,_ frame:CGRect) {
        let top=q.a.desktop.ceiling
        role=""
        q.lake.setFrame(flip(frame.integral,top),display:true)
        q.lake.orderFrontRegardless()
        game=flip(q.lake.frame,top)
        q.a.desktop.nextRead=0
    }

    private enum Coverage { case clear,partial,full }

    // Compare with the very same texture, pivot and pose without a mask.
    // Use the fixture's global window frame as oracle, not the computed mask.
    private func paints(_ o:Overlay,_ cover:CGRect,_ expected:Coverage)->Bool {
        let v=o.sprite
        guard v.texture != nil,o.host.isVisible else{return false}
        let w=Int(ceil(o.last.width)),h=Int(ceil(o.last.height))
        guard w>0,h>0,w<=1024,h<=1024 else{return false}
        let reference=SpriteView(frame:CGRect(origin:.zero,size:o.last.size))
        reference.texture=v.texture;reference.origin=v.origin
        reference.z=v.z;reference.right=v.right;reference.rail=v.rail
        func render(_ view:SpriteView)->CGContext? {
            guard let c=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,
                bytesPerRow:w*4,space:rgba,bitmapInfo:bgra) else{return nil}
            c.clear(CGRect(x:0,y:0,width:w,height:h))
            c.translateBy(x:0,y:CGFloat(h));c.scaleBy(x:1,y:-1)
            view.paint(c)
            return c
        }
        guard let before=render(reference),let after=render(v) else{return false}
        return withExtendedLifetime((before,after)) {
            guard let raw=before.data?.assumingMemoryBound(to:UInt8.self),
                  let shown=after.data?.assumingMemoryBound(to:UInt8.self) else{return false}
            var visible=0,hidden=0
            for y in 0..<h {
                for x in 0..<w {
                    let offset=4*(w*y+x)+3
                    let point=CGPoint(x:o.last.minX+CGFloat(x)+0.5,y:o.last.minY+CGFloat(y)+0.5)
                    if cover.contains(point) {
                        if shown[offset] != 0 {return false}
                        if raw[offset]>20 {hidden+=1}
                    } else {
                        if raw[offset] != shown[offset] {return false}
                        if raw[offset]>20 {visible+=1}
                    }
                }
            }
            switch expected {
            case .clear:return visible>100 && hidden==0
            case .full:return visible==0 && hidden>100
            case .partial:return visible>100 && hidden>100
            }
        }
    }

    // Ask the production overlay about two opaque points, one on each side
    // of the window boundary. Never move or click the system pointer.
    private func accepts(_ a:WalkApp,_ point:CGPoint,_ expected:Bool,scene:GameClip.Scene?=nil)->Bool {
        let o=a.layers[0]
        o.update(a.data,a.engine,a.desktop.ceiling,point,gameCover:a.desktop.gameCover,
                 scene:scene ?? a.desktop.clipScene,behindWithoutExit:WindowRules.shared.behindWithoutExit)
        return o.accepting==expected && o.host.ignoresMouseEvents != expected
    }

    // Two fixed displays make this independent of the test Mac's layout.
    // Leave space for both a bottom Dock and a side Dock.
    private func displays() {
        let left=CGRect(x:-900,y:-150,width:900,height:780)
        let right=CGRect(x:0,y:0,width:1280,height:900)
        var scene=GameClip.Scene(),walk=GameClip.Passage()
        scene.displays=[left,right]
        scene.work=[CGRect(x:-900,y:-124,width:900,height:700),CGRect(x:0,y:26,width:1216,height:874)]
        let frame=scene.work[0]
        let full=GameClip.Window(id:1,owner:1,frame:frame,game:false)
        let front=GameClip.Window(id:2,owner:2,frame:frame.insetBy(dx:110,dy:10),game:false)
        let other=GameClip.Window(id:3,owner:3,frame:scene.work[1],game:false)
        let feet=CGRect(x:-450,y:frame.maxY-70,width:52,height:82)
        let rail=CGRect(x:-451,y:frame.minY-8,width:68,height:frame.height+28)
        let beside=CGRect(x:12,y:100,width:40,height:70)
        func mask(_ body:CGRect,_ held:Bool=false)->[CGRect] {
            walk.regions(scene,body:body,support:0,held:held,behindWithoutExit:false)
        }
        scene.update([front,full],activeOwner:front.owner)
        let first=mask(feet)
        expect(first==[left] && GameClip.localMask(first,in:rail)==[CGRect(origin:.zero,size:rail.size)] &&
               GameClip.localMask(first,in:beside).isEmpty,"one monitor includes the Dock and ladder under a smaller front window")
        scene.update([front,full,other])
        expect(mask(beside,true)==[left,right],"two maximized displays also clip a held pet")
        scene.update([other])
        expect(mask(feet)==[right],"restoring one display leaves the other covered")
        var panel=other
        panel.displayLevel=false;panel.normal=false
        scene.update([panel])
        expect(mask(beside).isEmpty,"a floating panel is not a maximized app")
    }

    private func excluded(_ q:Inspection,_ t:Double,_ work:CGRect,_ center:CGPoint) {
        let a=q.a,rules=WindowRules.shared,d=a.data,o=a.layers[0],peer=a.layers[1]
        guard a.testing && a.isolated && a.desktop.synthetic && !rules.persists,
              let hills=q.hills else {
            expect(false,"isolated two-window fixture required");finish(q);return
        }
        let top=a.desktop.ceiling,x=d[1],z=d[3],id=q.lake.windowNumber
        let owner=WindowOwner(pid:getpid(),owner:"")
        let selected=WindowChoice(id:id,appKey:owner.appKey,name:"Lake",x:0,y:0,width:178,height:248,isMaple:false)
        let stack=a.desktop.clipScene.windows
        func advance(_ delay:Double=0.16) {stage+=1;next=t+delay}
        func drag(_ target:CGFloat) {
            pointer=CGPoint(x:target+pressOffset.x,y:work.maxY+pressOffset.y)
            q.mouse(.leftMouseDragged,pointer)
        }
        func front(_ point:CGFloat) {
            let r=CGRect(x:point-68,y:work.maxY-166,width:136,height:194)
            hills.setFrame(flip(r.integral,top),display:true)
            hills.orderFrontRegardless()
            a.desktop.nextRead=0
        }
        switch stage {
        case 1:
            rules.fixture=[selected]
            rules.setBehindWithoutExit(false)
            place(q,CGRect(x:x-178,y:work.maxY-220,width:178,height:248))
            rules.addWindow(selected)
            advance()
        case 2:
            let right=CGPoint(x:x+12*z,y:center.y),left=CGPoint(x:x-12*z,y:center.y)
            expect(!rules.behindWithoutExit && role=="excluded" && a.desktop.gameCover.isEmpty &&
                   paints(o,game,.partial) && accepts(a,left,false) && accepts(a,right,true),
                   "an excluded ordinary window clips only the overlap with the switch off")
            pressOffset=CGPoint(x:right.x-x,y:right.y-d[2])
            q.mouse(.leftMouseDown,right)
            drag(game.midX+20)
            advance()
        case 3:
            expect(o.sprite.held && d[18]==6 && paints(o,game,.full),
                   "a grab stays captured while entering the excluded window")
            front(game.midX)
            drag(game.midX-20)
            advance()
        case 4:
            expect(o.sprite.held && d[18]==6 && x<game.midX && paints(o,game,.full) &&
                   stack.first?.id==hills.windowNumber && stack.first?.excluded==false &&
                   stack.contains(where:{$0.id==id && $0.excluded}),
                   "a same-app sibling in front cannot expose the excluded rectangle")
            hills.orderOut(nil);a.desktop.nextRead=0
            q.mouse(.leftMouseUp,pointer)
            advance(0.45)
        case 5:
            expect(!o.sprite.held && d[18]==0 && o.passingBehind && o.coverSignal==1 &&
                   paints(o,game,.full) && accepts(a,center,false),
                   "release under the mask passes clicks and restores walking")
            rules.removeWindow(id)
            advance()
        case 6:
            expect(role=="support" && !o.passingBehind && paints(o,.null,.clear) && accepts(a,center,true),
                   "removing the window rule restores pixels and support in place")
            rules.addApp(selected)
            front(d[25])
            advance()
        case 7:
            expect(role=="excluded" && !owner.appKey.isEmpty &&
                   stack.contains(where:{$0.id==id && $0.excluded}) &&
                   stack.contains(where:{$0.id==hills.windowNumber && $0.excluded}) &&
                   paints(o,game,.full) && paints(peer,flip(hills.frame,top),.full) &&
                   o.passingBehind && peer.passingBehind && accepts(a,center,false),
                   "an app rule also covers a second window opened after selection")
            rules.removeApp(owner.appKey)
            advance()
        case 8:
            expect(role=="support" && !o.passingBehind && !peer.passingBehind &&
                   paints(o,.null,.clear) && paints(peer,.null,.clear) && accepts(a,center,true),
                   "removing the app rule immediately releases both windows")
            rules.addWindow(selected)
            advance()
        case 9:
            expect(o.passingBehind && !peer.passingBehind && paints(o,game,.full) &&
                   paints(peer,.null,.clear),"the one-window rule leaves the sibling free")
            stationaryX=x
            a.model.select(0);a.model.edit { $0.walk=5 }
            advance(0)
        case 10:
            if !through && abs(x-stationaryX)>6 {
                through=true
                expect(o.passingBehind && paints(o,game,.full) && accepts(a,center,false),
                       "the autonomous walker moves behind the excluded window")
            }
            if through && !game.intersects(o.last) {
                expect(!o.passingBehind && paints(o,.null,.clear) && accepts(a,center,true),
                       "walking out restores the walker")
                a.model.edit { $0.walk=0 }
                pressOffset=CGPoint(x:0,y:center.y-d[2])
                q.mouse(.leftMouseDown,center)
                drag(work.maxX-2)
                q.mouse(.leftMouseUp,pointer)
                advance(0.45)
            }
        case 11:
            expect(o.last.minX>game.maxX && !o.sprite.held && !o.passingBehind,
                   "the second pass starts outside the stationary window")
            a.model.edit { $0.walk=5 }
            advance(0)
        case 12:
            guard o.last.maxX<game.maxX && o.last.minX>game.minX else{return}
            expect(o.passingBehind && paints(o,game,.full) && accepts(a,center,false) && !peer.passingBehind,
                   "the second autonomous pass stays behind the same excluded window")
            a.model.edit { $0.walk=0 }
            q.lake.orderOut(nil);a.desktop.nextRead=0
            advance()
        case 13:
            expect(!o.passingBehind && paints(o,.null,.clear) && accepts(a,center,true),
                   "an offscreen window does not leave a stale mask")
            q.lake.orderFrontRegardless();a.desktop.nextRead=0
            advance()
        case 14:
            expect(role=="excluded" && o.passingBehind && paints(o,game,.full) &&
                   accepts(a,center,false),"returning the selected window restores the mask")
            rules.removeWindow(id)
            finish(q)
        default:break
        }
    }

    // Isolate the depth rules from AppKit's support scan. A newly raised
    // window can otherwise take away the walking route before the next draw.
    private func ledgeMasks() {
        // 2x fixture. The lower window starts at y=160 px, the upper ends
        // at y=163 px. Both windows belong to one app.
        let ledge=GameClip.Window(id:11,owner:44,frame:CGRect(x:100,y:80,width:197.5,height:235),game:false)
        let rear=GameClip.Window(id:22,owner:44,frame:CGRect(x:-350,y:-260,width:544,height:341.5),game:false)
        let screen=CGRect(x:-450,y:-345,width:1280,height:720)
        let body=CGRect(x:105.5,y:20,width:81,height:68.5)
        let upper=CGPoint(x:157.5,y:45),lower=CGPoint(x:157.5,y:81)
        let room=GameClip.Room(left:209.5,right:188)
        var scene=GameClip.Scene(),passage=GameClip.Passage()
        scene.displays=[screen];scene.work=[screen.insetBy(dx:0,dy:13)]
        func mask(_ id:Int=11,mode:Double=1,ground:Double?=nil,guide:Double=0,
                  held:Bool=false,route:GameClip.Room?=nil)->[CGRect] {
            let onLedge=GameClip.onLedge(id,ground:ground ?? Double(id),mode:mode,guide:guide)
            return passage.regions(scene,body:body,support:id,held:held,onLedge:onLedge,room:route ?? room)
        }
        func covers(_ masks:[CGRect],_ point:CGPoint)->Bool {masks.contains{$0.contains(point)}}
        scene.update([ledge,rear])
        expect([0.0,1,2,5].allSatisfy{mask(mode:$0).isEmpty},
               "walking, riding, preparing and landing keep the whole walker above rear siblings")
        scene.update([rear,ledge])
        let front=mask()
        expect(covers(front,upper) && covers(front,lower) && passage.partialCover(scene,body:body)==rear.id,
               "a nearer ordinary window still clips a supported walker")
        scene.update([ledge,rear])
        expect(mask().isEmpty && passage.partialCover(scene,body:body)==0,
               "raising the ledge clears an existing cover without a step")
        let wide=GameClip.Room(left:0,right:350)
        scene.update([ledge]);_ = mask(route:wide)
        scene.update([ledge,rear],clickedID:rear.id)
        expect(mask(route:wide).isEmpty,"a new rear sibling cannot arm a pass on a wide ledge")
        expect([3.0,4,7,8].allSatisfy{covers(mask(mode:$0),upper)} &&
               covers(mask(ground:0),upper) && covers(mask(guide:1),upper),
               "jump, fall, skip, climb and reserved targets keep ordinary cover")
        scene.update([ledge])
        expect(mask(mode:8,ground:0,guide:2).isEmpty,
               "a climbing destination never masks its own guide")
        scene.update([ledge,rear])
        expect(covers(mask(0),upper) && covers(mask(999),upper) && mask(mode:6,held:true).isEmpty,
               "the floor, unknown support and direct grab retain their cover rules")
        var excluded=rear
        excluded.excluded=true
        scene.update([ledge,excluded])
        expect(mask()==[rear.frame] && mask(held:true)==[rear.frame],
               "manual exclusion keeps its full rectangle behind a ledge and during a grab")
        var full=rear
        full.frame=screen
        scene.update([ledge,full])
        expect(mask()==[screen],"a maximized rear window still protects the entire display")
        let game=GameClip.Window(id:rear.id,owner:rear.owner,frame:rear.frame,game:true)
        scene.update([ledge,game])
        let gameMask=mask()
        expect(covers(gameMask,upper) && !covers(gameMask,lower),
               "a rear game still protects the part visible above the ledge")
        scene.update([ledge,rear]);scene.protect(rear.token)
        expect(mask()==gameMask && mask(held:true)==gameMask,
               "a pinned activity still protects visible pixels even during a grab")
    }

    // The floor would have two exits around this small window. A robot
    // standing on the narrow hills directly below it has neither.
    private func ledge(_ q:Inspection,_ t:Double,_ work:CGRect,_ center:CGPoint) {
        let a=q.a,rules=WindowRules.shared,d=a.data,o=a.layers[0],peer=a.layers[1]
        guard a.testing && a.isolated && a.desktop.synthetic && !rules.persists,
              let hills=q.hills,d.count>=94 else {
            expect(false,"isolated two-window fixture required");finish(q);return
        }
        let top=a.desktop.ceiling,platform=flip(hills.frame,top)
        let x=d[1],y=d[2],z=d[3],id=Double(hills.windowNumber)
        func advance(_ delay:Double=0.15) {stage+=1;next=t+delay}
        switch stage {
        case 1:
            let frame=CGRect(x:x-94,y:work.maxY-238,width:188,height:150).integral
            hills.setFrame(flip(frame,top),display:true)
            hills.orderFrontRegardless();a.desktop.nextRead=0
            advance()
        case 2:
            expect(a.desktop.gameCover.isEmpty && a.desktop.clipScene.windows.first?.id==hills.windowNumber,
                   "the narrow support is an ordinary window")
            rules.setBehindWithoutExit(false)
            q.mouse(.leftMouseDown,center)
            q.mouse(.leftMouseDragged,CGPoint(x:platform.midX-55,y:platform.minY-52*z-55))
            advance()
        case 3:
            expect(o.sprite.held && d[18]==6,"drag onto the narrow support")
            q.mouse(.leftMouseUp,CGPoint(x:platform.midX,y:platform.minY-52*z+26))
            advance(0.45)
        case 4:
            ledgeMasks()
            expect(d[21]==id && d[92]==id && abs(y-platform.minY)<1 && !o.passingBehind,
                   "the support itself does not cover the landed pet")
            expect(d[88]>platform.minX && d[89]<platform.maxX && d[90]<platform.minX &&
                   d[91]>platform.maxX && d[93]==0,"each robot uses its own walking route")
            // A separate window behind the ledge overlaps the upper body
            // without touching the ledge itself.
            place(q,CGRect(x:x-64,y:y-150,width:128,height:150-26*z))
            hills.orderFrontRegardless()
            advance()
        case 5:
            expect(role=="support" && d[88]>game.minX && d[89]<game.maxX &&
                   !o.passingBehind && paints(o,.null,.clear) && accepts(a,center,true),
                   "with the switch off a ledge without an exit stays visible")
            rules.setBehindWithoutExit(true)
            advance()
        case 6:
            expect(d[92]==id && !game.intersects(platform) && !o.passingBehind &&
                   paints(o,.null,.clear) && accepts(a,center,true),
                   "a detached ordinary window behind the ledge leaves input and pixels intact")
            expect(!peer.passingBehind && paints(peer,.null,.clear) && d[93]==0,
                   "the robot on the floor remains free")
            var front=a.desktop.clipScene
            guard let ledge=front.windows.first(where:{$0.id==hills.windowNumber}),
                  let other=front.windows.first(where:{$0.id==q.lake.windowNumber}) else {
                expect(false,"missing ledge or rear window");finish(q);return
            }
            // Change only the order for a single overlay update. Keep the
            // same actor, mask pipeline, input test, texture and ground.
            front.update([other,ledge])
            expect(accepts(a,center,false,scene:front) && o.passingBehind && paints(o,game,.partial),
                   "a nearer ordinary window clips both upper-body pixels and pointer hits")
            expect(accepts(a,center,true) && !o.passingBehind && paints(o,.null,.clear),
                   "restoring the real ledge order clears the previous mask immediately")
            place(q,CGRect(x:x-64,y:y-150,width:128,height:152))
            hills.orderFrontRegardless()
            advance()
        case 7:
            expect(d[92]==id && game.intersects(platform) && role=="support" &&
                   a.desktop.clipScene.windows.first?.id==hills.windowNumber &&
                   !o.passingBehind && paints(o,.null,.clear) && accepts(a,center,true),
                   "an overlapping rear sibling leaves the entire body visible and clickable")
            q.lake.orderOut(nil);hills.orderOut(nil);a.desktop.nextRead=0
            advance(0.5)
        case 8:
            guard d[18]==0 && d[21]==0 && d[22]==0 else{return}
            expect(d[92]==0 && d[88]<game.minX && d[89]>game.maxX && abs(y-work.maxY)<1 &&
                   !o.passingBehind && paints(o,.null,.clear),"removing the ledge restores both floor exits")
            finish(q)
        default:break
        }
    }

    func run(_ q:Inspection,_ t:Double) {
        let a=q.a,d=a.data,o=a.layers[0],peer=a.layers[1]
        if t >= (Double(q.args[2]) ?? 20)-0.1 {
            expect(false,"timeout at step "+String(stage));finish(q);return
        }
        if stage==0 && (t<0.45 || d[0]==0 || d[24]==0 || d[56]>0) {return}
        guard let work=a.desktop.work.first else{return}
        guard d[0]>0,d[24]>0,d[57]==0,(d[21]==0 || mode == .ledge),d[45]==0 else {
            expect(false,"both robots remain active on expected routes at step "+String(stage));finish(q);return
        }
        guard t>=next else{return}
        let x=d[1],y=d[2],z=d[3]
        let center=CGPoint(x:x,y:y-52*z)
        let right=CGPoint(x:x+12*z,y:center.y),left=CGPoint(x:x-12*z,y:center.y)
        func advance(_ delay:Double=0.12) {stage+=1;next=t+delay}
        func drag(_ target:CGFloat) {
            pointer=CGPoint(x:target+pressOffset.x,y:work.maxY+pressOffset.y)
            q.mouse(.leftMouseDragged,pointer)
        }
        func window(_ right:CGFloat,_ width:CGFloat)->CGRect {
            CGRect(x:right-width,y:work.maxY-220,width:width,height:248)
        }
        if mode == .ledge && stage>0 {ledge(q,t,work,center);return}
        if mode == .excluded && stage>0 {excluded(q,t,work,center);return}
        if mode == .maximized && stage>0 {
            let rules=WindowRules.shared
            guard a.testing && a.isolated && !rules.persists else {
                expect(false,"isolated rules required");finish(q);return
            }
            func hidden()->Bool {
                let mask=role=="full" ? flip(NSScreen.screens[0].frame,a.desktop.ceiling):game
                return o.passingBehind && peer.passingBehind && paints(o,mask,.full) && paints(peer,mask,.full)
            }
            func visible()->Bool {
                !o.passingBehind && !peer.passingBehind && paints(o,.null,.clear) && paints(peer,.null,.clear)
            }
            switch stage {
            case 1:
                displays()
                expect(rules.behindWithoutExit && visible(),"cover without an exit is enabled by default")
                expect(d.count>=94 && d[88]<x && x<d[89] && d[90]<d[25] && d[25]<d[91] &&
                       d[92]==d[21] && d[93]==d[45],"both routes and floor supports present")
                place(q,work)
                advance()
            case 2:
                expect(role=="full" && a.desktop.gameCover.isEmpty && hidden() &&
                       accepts(a,center,false),"maximized ordinary window covers both robots and passes clicks")
                stationaryX=x
                advance(1.6)
            case 3:
                expect(hidden() && x==stationaryX,"no automatic release while the window stays maximized")
                rules.setBehindWithoutExit(false)
                advance()
            case 4:
                expect(!rules.behindWithoutExit && hidden() && accepts(a,center,false),
                       "maximized ordinary window stays in front with the switch off")
                WindowExclusions.apply(blockMaple:false,appKeys:[],windowIds:[])
                a.desktop.qaGameWindows=[q.lake.windowNumber];a.desktop.nextRead=0
                advance()
            case 5:
                expect(!a.desktop.gameCover.isEmpty && hidden() && accepts(a,center,false),
                       "a game stays in front with both switches off")
                a.desktop.qaGameWindows=[]
                q.hills?.setFrame(flip(window(x+86,172),a.desktop.ceiling),display:true)
                q.hills?.orderFrontRegardless()
                a.desktop.qaFrontOwner=getpid()
                advance()
            case 6:
                expect(a.desktop.gameCover.isEmpty && hidden() && accepts(a,center,false) &&
                       a.desktop.activeWindow==q.hills?.windowNumber,
                       "the smaller active window cannot expose the maximized display")
                a.desktop.qaFrontOwner=nil
                q.hills?.orderOut(nil)
                // A short window can still block the whole route. Leave a
                // sliver at each edge, too small for either robot to fit.
                place(q,window(work.maxX-3,work.width-6))
                advance()
            case 7:
                expect(role=="support" && visible(),"no-exit window stays behind with switch off")
                rules.setBehindWithoutExit(true)
                advance()
            case 8:
                expect(hidden() && accepts(a,center,false),"no exit along the route even without maximizing")
                place(q,window(x+89,178))
                advance()
            case 9:
                expect(o.passingBehind && paints(o,game,.full) && !peer.passingBehind &&
                       paints(peer,.null,.clear),"restoring the window only uncovers the free robot")
                stationaryX=x
                a.model.select(0);a.model.edit { $0.walk=5 }
                advance(0)
            case 10:
                if !through && abs(x-stationaryX)>6 {
                    through=true
                    expect(o.passingBehind && paints(o,game,.full) && accepts(a,center,false),
                           "the covered robot walks behind the restored window")
                }
                if through && !game.intersects(o.last) {
                    expect(visible() && accepts(a,center,true),"walking fully out restores pixels and input")
                    a.model.edit { $0.walk=0 }
                    place(q,work)
                    advance()
                }
            case 11:
                expect(hidden(),"maximizing again covers both robots")
                stationaryX=x
                rules.setBehindWithoutExit(false)
                a.model.edit { $0.walk=5 }
                advance()
            case 12:
                guard abs(x-stationaryX)>8 else{return}
                expect(hidden() && accepts(a,center,false),"the hidden robot keeps walking with the switch off")
                q.lake.orderOut(nil);a.desktop.nextRead=0
                advance()
            case 13:
                expect(abs(x-stationaryX)>8 && visible() && accepts(a,center,true),
                       "hiding the maximized window reveals the current position")
                a.model.edit { $0.walk=0 }
                place(q,CGRect(x:work.midX,y:work.minY+50,width:140,height:120))
                let helper=q.hills!
                helper.contentView=NSView()
                helper.isOpaque=false;helper.backgroundColor = .clear
                helper.ignoresMouseEvents=true
                helper.setFrame(NSScreen.screens[0].frame,display:true)
                helper.orderFrontRegardless()
                a.desktop.qaFrontOwner=getpid()
                advance()
            case 14:
                expect(visible() && accepts(a,center,true) && role=="active" &&
                       a.desktop.activeWindow==q.lake.windowNumber && a.desktop.clipScene.fixedCover==[game] &&
                       !a.desktop.clipScene.windows.contains(where:{$0.id==q.hills?.windowNumber}),
                       "a display-sized click-through helper preserves the real window underneath")
                q.hills?.orderOut(nil);a.desktop.qaFrontOwner=nil
                place(q,work)
                advance()
            case 15:
                expect(hidden(),"the maximized window covers the same display on return")
                q.lake.close();a.desktop.nextRead=0
                advance()
            case 16:
                expect(visible() && accepts(a,center,true),"closing the maximized window restores both robots")
                finish(q)
            default:break
            }
            return
        }
        if mode == .ordinary && stage>0 {
            switch stage {
            case 1:
                place(q,window(x-o.last.width-25,178))
                advance()
            case 2:
                expect(!o.passingBehind && paints(o,.null,.clear) && role=="support",
                    "ordinary window starts away from the body")
                stationaryX=x
                place(q,window(x+89,178))
                advance()
            case 3:
                expect(o.passingBehind && x==stationaryX && paints(o,game,.full) &&
                    accepts(a,center,false),"moving an ordinary window over the pet covers it")
                expect(!peer.passingBehind && paints(peer,.null,.clear),"only the covered pet changes layer")
                a.model.select(0);a.model.edit { $0.walk=5 }
                advance(0)
            case 4:
                if !through && abs(x-stationaryX)>6 {
                    through=true
                    expect(o.passingBehind && paints(o,game,.full),"walk continues behind that window")
                }
                if through && !game.intersects(o.last) {
                    expect(!o.passingBehind && paints(o,.null,.clear) &&
                        accepts(a,center,true),"leaving fully releases the temporary cover")
                    a.model.edit { $0.walk=0 }
                    // Only reposition outside the window. The approach back
                    // into that same stationary window must be on foot.
                    pressOffset=CGPoint(x:0,y:center.y-y)
                    q.mouse(.leftMouseDown,center)
                    drag(work.maxX-2)
                    q.mouse(.leftMouseUp,pointer)
                    advance(0.45)
                }
            case 5:
                expect(o.last.minX>game.maxX && !o.sprite.held && !o.passingBehind,
                    "second approach starts outside the same window")
                a.model.edit { $0.walk=5 }
                advance(0)
            case 6:
                if o.last.maxX<game.maxX && o.last.minX>game.minX {
                    expect(!o.passingBehind && !o.sprite.held && paints(o,.null,.clear) &&
                        accepts(a,center,true),"walking back in front does not re-arm the cover")
                    a.model.edit { $0.walk=0 }
                    // Bring another app-owned window above the lake, away
                    // from either robot, then model a click that raises it.
                    let top=CGRect(x:game.minX,y:game.minY-60,width:160,height:90)
                    q.hills?.setFrame(flip(top,a.desktop.ceiling),display:true)
                    q.hills?.orderFrontRegardless();a.desktop.nextRead=0
                    advance()
                }
            case 7:
                expect(!o.passingBehind && paints(o,.null,.clear) &&
                    a.desktop.clipScene.windows.first?.id==q.hills?.windowNumber,
                    "unrelated foreground change leaves the pet visible")
                a.desktop.qaCoverClick=CGPoint(x:game.midX,y:game.minY+48)
                q.lake.orderFrontRegardless();a.desktop.nextRead=0
                advance()
            case 8:
                expect(o.passingBehind && paints(o,game,.full) && accepts(a,center,false) &&
                    a.desktop.clipScene.touched?.id==q.lake.windowNumber,
                    "clicking the ordinary window back to the front re-arms cover")
                q.lake.orderOut(nil);q.hills?.orderOut(nil);a.desktop.nextRead=0
                advance()
            case 9:
                expect(!o.passingBehind && paints(o,.null,.clear) && accepts(a,center,true),
                    "hiding the window releases cover without moving the pet")
                q.lake.orderFrontRegardless();a.desktop.nextRead=0
                advance()
            case 10:
                expect(o.passingBehind && paints(o,game,.full),"newly visible window covers the pet")
                place(q,window(d[25]+89,178))
                advance()
            case 11:
                expect(!o.passingBehind && paints(o,.null,.clear) && peer.passingBehind &&
                    paints(peer,game,.full),"moving the window to the other robot transfers cover")
                finish(q)
            default:break
            }
            return
        }
        switch stage {
        case 0:
            expect(a.testing && a.isolated && a.model.info.people.count==2 &&
                a.model.info.people.allSatisfy{$0.sample} && a.desktop.gameCover.isEmpty,"two local robots")
            expect(d.count>=88 && d[80]>0 && d[81]>0 && d[84]>0 && d[85]>0 &&
                d[79]==d[62] && d[83]==d[63],"both native body bounds present")
            peerX=d[25]
            // Establish room on both sides with an ordinary in-app drag.
            pressOffset=CGPoint(x:0,y:center.y-y)
            q.mouse(.leftMouseDown,center)
            drag(work.minX+0.77*work.width)
            q.mouse(.leftMouseUp,pointer)
            advance(0.45)
        case 1:
            expect(abs(y-work.maxY)<=1 && d[18]==0 && paints(o,.null,.clear),"uncovered floor baseline")
            place(q,window(x,max(174,o.last.width+80)))
            advance()
        case 2:
            expect(role=="excluded" && !a.desktop.gameCover.isEmpty &&
                !o.sprite.gameMask.isEmpty && paints(o,game,.partial),"partial body clipped by game")
            expect(accepts(a,left,false) && accepts(a,right,true),"clicks pass through the hidden half only")
            expect(peer.sprite.gameMask.isEmpty && paints(peer,game,.clear),"second robot stays visible")
            pressOffset=CGPoint(x:right.x-x,y:right.y-y)
            q.mouse(.leftMouseDown,right)
            drag(game.midX+20)
            advance()
        case 3:
            expect(o.sprite.held && d[18]==6 && paints(o,game,.full),"drag stays captured behind game")
            hiddenAt=x
            drag(game.midX-20)
            advance()
        case 4:
            expect(o.sprite.held && d[18]==6 && x<(hiddenAt ?? x)-25 &&
                paints(o,game,.full),"fully hidden drag still moves")
            drag(game.minX-o.last.width*0.6-12)
            advance()
        case 5:
            expect(o.sprite.held && x<game.minX && paints(o,game,.clear),"emerges on the left")
            drag(game.midX)
            advance()
        case 6:
            expect(o.sprite.held && paints(o,game,.full),"return trip behind the same game")
            drag(game.maxX+o.last.width*0.6+12)
            advance()
        case 7:
            expect(o.sprite.held && x>game.maxX && paints(o,game,.clear),"emerges on the right")
            q.mouse(.leftMouseUp,pointer)
            advance(0.45)
        case 8:
            stationaryX=x
            expect(!o.sprite.held && d[18]==0 && accepts(a,center,true),"release restores ordinary input")
            WindowExclusions.apply(blockMaple:false,appKeys:[],windowIds:[])
            place(q,window(x+150,300))
            advance()
        case 9:
            expect(role=="support" && paints(o,game,.full) && accepts(a,center,false) &&
                x==stationaryX,"turning off climbing exclusion still clips a stationary pet")
            WindowExclusions.apply(blockMaple:true,appKeys:[],windowIds:[])
            place(q,CGRect(x:x-120,y:center.y,width:240,height:148))
            advance()
        case 10:
            expect(paints(o,game,.partial) && x==stationaryX,"moving game clips the lower half only")
            q.lake.orderOut(nil);a.desktop.nextRead=0
            advance()
        case 11:
            expect(a.desktop.gameCover.isEmpty && o.sprite.gameMask.isEmpty &&
                paints(o,.null,.clear) && accepts(a,center,true),"hiding the game restores pixels and input")
            // Start at the right end. Keep the test window still for a
            // complete autonomous crossing, with neither pointer nor pose input.
            pressOffset=CGPoint(x:0,y:center.y-y)
            q.mouse(.leftMouseDown,center)
            drag(work.maxX-2)
            q.mouse(.leftMouseUp,pointer)
            advance(0.4)
        case 12:
            hiddenAt=nil
            place(q,window(x-1,max(112,o.last.width+35)))
            a.model.select(0)
            a.model.edit { $0.walk=5 }
            advance(0.04)
        case 13:
            if !through && x>game.minX+o.last.width/2 && x<game.maxX-o.last.width/2 {
                if hiddenAt==nil {hiddenAt=x}
                if x<(hiddenAt ?? x)-7 {
                    through=true
                    expect(!o.sprite.held && d[18]==0 && paints(o,game,.full) &&
                        accepts(a,center,false),"autonomous walk progresses while fully hidden")
                }
            }
            if through && o.last.maxX<game.minX {
                expect(!o.sprite.held && paints(o,game,.clear) &&
                    accepts(a,center,true),"autonomous walker exits the opposite side")
                expect(d[25]==peerX && paints(peer,game,.clear) && d[57]==0,"peer and walking surface remain intact")
                finish(q)
            }
        default:break
        }
    }
}
#endif
