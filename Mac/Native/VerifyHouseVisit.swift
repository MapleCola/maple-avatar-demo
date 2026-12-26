#if QA
import AppKit

// --qa 24 --house-visit. Two local robots, one disposable window. Use
// the app's own NSPanel dispatch, never system input or an external window.
final class HouseVisitCheck {
    private var passed=true
    private var room=CGRect.zero
    private var launchWork=CGRect.zero
    private var role=""
    private var pending=CGPoint.zero
    private var serial=0

    private func expect(_ ok:Bool,_ label:String) {
        if !ok {passed=false}
        print("house-visit",ok ? "PASS":"FAIL",label)
    }

    private func point(_ x:CGFloat,_ y:CGFloat)->CGPoint {
        CGPoint(x:room.minX+room.width*x/336,y:room.minY+room.height*y/360)
    }
    // Independent reference points from the selected 168 x 180 maple shelter.
    // Use the actual deck, not a transparent gap between branches, for drops.
    private let decks:[CGPoint]=[
        .init(x:49,y:163),.init(x:113,y:163),.init(x:59,y:111),
        .init(x:114,y:111),.init(x:48,y:59),.init(x:109,y:59)
    ]
    private func deck(_ index:Int,drop:Bool=false)->CGPoint {
        let p=decks[index]
        return point(2*p.x,2*p.y-(drop ? 4:0))
    }
    private var expectedScale=0.0
    private func configure(_ m:Studio,_ display:CGRect) {
        m.adjustWalk(speed:100,size:80,home:145)
        expect(m.info.sizePercent==80 && m.info.homePercent==145 &&
               m.info.people.allSatisfy{$0.size==80},"walker 80%, shelter 145%")
        let factor=min(2.5,max(0.75,(min(display.width,display.height)/270).rounded()/4))
        expectedScale=Double(factor)*1.6
    }
    private func scaleMatches(_ a:WalkApp,_ lane:Int)->Bool {
        let k=WalkPacket.body(lane)
        return a.data[k]>0 && abs(a.data[k+3]-expectedScale)<0.00001 &&
               abs(a.layers[lane].sprite.z-expectedScale)<0.00001
    }
    private func inside(_ a:WalkApp,_ lane:Int)->Bool {
        a.data[WalkPacket.indoor(lane)]==1
    }
    // Validate the rendered position. The torso may sit slightly below a
    // standing contact, but never in the next row or the opposite column.
    private func seat(_ a:WalkApp,_ lane:Int)->Int? {
        guard inside(a,lane),!room.isEmpty else{return nil}
        let k=WalkPacket.body(lane),d=a.data
        guard d[k]>0,d[k+9]>0 else{return nil}
        return (0..<6).first {i in
            let contact=deck(i)
            return abs(d[k+1]-contact.x)<=2 && abs(d[k+2]-contact.y)<room.height/12
        }
    }

    private func send(_ a:WalkApp,_ lane:Int,_ kind:NSEvent.EventType,_ p:CGPoint) {
        let panel=a.layers[lane].host
        let location=panel.convertPoint(fromScreen:CGPoint(x:p.x,y:a.desktop.ceiling-p.y))
        serial+=1
        guard let event=NSEvent.mouseEvent(with:kind,location:location,modifierFlags:[],
               timestamp:CACurrentMediaTime(),windowNumber:panel.windowNumber,context:nil,
               eventNumber:serial,clickCount:1,pressure:kind == .leftMouseUp ? 0:1) else {
            expect(false,"create local event");return
        }
        panel.sendEvent(event)
    }
    private func aim(_ q:Inspection,_ lane:Int,_ p:CGPoint)->Bool {
        let a=q.a,o=a.layers[lane]
        a.desktop.syntheticPointer=p
        o.update(a.data,a.engine,a.desktop.ceiling,p,scene:a.desktop.clipScene,
                 behindWithoutExit:WindowRules.shared.behindWithoutExit)
        a.home.updatePointer(p)
        return o.host.isVisible && o.accepting && !o.host.ignoresMouseEvents && !a.home.hits(p)
    }
    private func drag(_ q:Inspection,_ lane:Int,to end:CGPoint,release:Bool=true)->Bool {
        let a=q.a,o=a.layers[lane]
        guard let p=q.pointForPet(lane),aim(q,lane,p) else{return false}
        pending=end
        send(a,lane,.leftMouseDown,p)
        let captured=o.sprite.held
        a.desktop.syntheticPointer=end
        send(a,lane,.leftMouseDragged,end)
        let moved=o.sprite.held && !a.home.dragging
        if release {send(a,lane,.leftMouseUp,end)}
        return captured && moved && o.sprite.held != release
    }
    private func place(_ q:Inspection,_ rect:CGRect) {
        role=""
        q.lake.setFrame(flip(rect.integral,q.a.desktop.ceiling),display:true)
        q.lake.orderFrontRegardless()
        q.a.desktop.nextRead=0
    }
    private func blocked(_ q:Inspection,_ label:String) {
        let a=q.a,o=a.layers[0]
        guard let p=q.pointForPet(0) else{expect(false,label);return}
        let local=CGPoint(x:p.x-o.last.minX,y:p.y-o.last.minY)
        let clipped=o.sprite.gameMask.contains(where:{$0.contains(local)})
        let accepts=aim(q,0,p)
        // Challenge both view guards even though the window is pass-through.
        q.mouse(.leftMouseDown,p)
        let captured=o.sprite.held
        q.mouse(.leftMouseUp,p)
        q.mouse(.rightMouseDown,p)
        expect(inside(a,0) && clipped && !accepts && o.host.ignoresMouseEvents && !captured &&
               !a.quickTasks.isVisible && !a.home.hits(p),label)
        a.quickTasks.dismiss(respond:false)
    }

    // --qa 20 --indoor-fit --count 6 --quiet-scene [--record] <prefix>
    // Move six local samples through the real drag route. No choice of
    // clothing, posture, sleep duration or expression is injected.
    private var lying=Set<Int>()
    func hats(_ q:Inspection,_ step:Int) {
        let a=q.a
        func finish() {
            q.stop=true
            print("indoor-fit verdict",passed,"prone samples",lying.sorted())
            if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
            else {DispatchQueue.main.async {a.quit()}}
        }
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              let m=a.model,m.test,m.info.people.count==6,m.info.people.allSatisfy(\.sample),
              let display=a.desktop.clipScene.displays.first else{
            expect(false,"isolated six-sample fixture");finish();return
        }
        if step==0 {
            a.conceal()
            q.wall.level=NSWindow.Level(rawValue:NSWindow.Level.normal.rawValue-2)
            q.lake.orderOut(nil)
            for lane in (0..<6).reversed() {
                m.select(lane)
                m.edit {p in
                    if !q.args.contains("--mobile-wake") {p.walk=0;p.jump=0;p.climb=0}
                    if lane==0 {print("fixture walk",p.walk,"jump",p.jump,"climb",p.climb)}
                    p.life=3;p.size=80
                }
            }
            configure(m,display)
            m.day.setHome(side:1,visible:true)
            expect(m.day.mode == .free && m.day.placeHome(HomeAnchor(displayID:1,display:display,
                   position:CGPoint(x:0.5,y:0.39))),"house placed above the walking floor")
        } else if step<=6 {
            room=a.home.frame
            let lane=step-1,target=deck(lane,drop:true)
            if lane==0 {print("indoor-fit room",room,"scale",expectedScale,"display",display)}
            guard a.layers.count>=6,!room.isEmpty,a.home.visiblePixel(target),
                  drag(q,lane,to:target) else {
                expect(false,"local panel drop for lane \(lane)");finish();return
            }
            a.desktop.syntheticPointer=CGPoint(x:8,y:96)
        } else if step==7 {
            expect((0..<6).allSatisfy{seat(a,$0)==$0 && scaleMatches(a,$0)},
                   "six intended seats reached at outdoor scale")
            expect(m.day.choose(.rest),"rest after six manual drops")
        } else if step>=13 {
            var states=[String]()
            for lane in 0..<6 {
                let overlay=a.layers[lane],view=overlay.sprite,idx=WalkPacket.inspect(lane)
                let art=Int(a.data[idx]),face=Int(a.data[idx+1])
                let k=WalkPacket.body(lane)
                states.append("\(lane)=A\(art)E\(face)@\(a.data[k+3])")
                guard overlay.host.isVisible,seat(a,lane)==lane,scaleMatches(a,lane),let body=view.hitBody,
                      view.texture != nil,ModeSceneCheck.hasInk(view,body),
                      view.bounds.insetBy(dx:-1,dy:-1).contains(body),
                      !view.gameMask.contains(where:{!$0.intersection(body).isEmpty}) else{
                    expect(false,"unobstructed indoor body for lane \(lane)");continue
                }
                if art==4 {lying.insert(lane)}
            }
            print("indoor-fit",step,states)
            if step==16 {
                expect(!lying.isEmpty && a.data[57]==0 && !a.layers.contains{$0.sprite.held},
                       "observed real prone body inside the room and released all input")
                finish()
            }
        }
    }

    // --qa 24 --door-study --house-right [--high-house] --count 1 --quiet-scene [--record] <prefix>
    // Drag a local sample onto a real bench, then let its ordinary visit expire.
    private var placed=false,rested=false,enteredAt=0.0,landedAt=0.0
    private var sawWalk=false,sawJump=false,ropeTicks=0,rail=[0,0],lastArt = -1
    private var cameOut=false,tapHeight=0.0,heldTicks=0
    private var walkAt=0.0,jumpAt=0.0,ropeAt=0.0
    private var scaleMin=Double.infinity,scaleMax=0.0,scaleFrames=0
    private var beforeJump = -1,landingArt = -1,stands=0,airFrames=0
    func departure(_ q:Inspection,_ t:Double) {
        let a=q.a,d=a.data
        func end(_ reason:String?=nil) {
            if let reason {expect(false,reason)}
            q.stop=true
            print("door-study timing walk",walkAt,"rope",ropeAt,"jump",jumpAt,"land",landedAt)
            print("door-study scale range",scaleMin,scaleMax,"frames",scaleFrames,"expected",expectedScale)
            print("door-study transitions before-jump",beforeJump,"jump-frames",airFrames,
                  "landing",landingArt,"standing frames on decks",stands)
            print("door-study verdict",passed && cameOut,"ladder",rail,"walk",sawWalk,"jump",sawJump,"rope",ropeTicks,"supported pause",heldTicks)
            if #available(macOS 15.0,*),let film=q.movie as? Movie {film.end()}
            else {DispatchQueue.main.async {a.quit()}}
        }
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              let m=a.model,m.test,m.info.people.count==1,m.info.people[0].sample,
              let display=a.desktop.clipScene.displays.first,let work=a.desktop.work.first else {
            end("isolated single sample and work area required");return
        }
        let left = !q.args.contains("--house-right"),high=q.args.contains("--high-house")
        let touch=q.args.contains("--tap-rope")
        if q.last == -1 {
            q.last=0
            a.conceal()
            q.wall.level=NSWindow.Level(rawValue:NSWindow.Level.normal.rawValue-2)
            q.lake.orderOut(nil)
            m.select(0)
            m.edit {p in p.walk=3;p.jump=3;p.climb=3;p.life=3;p.size=80;p.speed=100}
            configure(m,display)
            m.day.setHome(side:left ? -1:1,visible:true)
            expect(m.day.mode == .free && m.day.placeHome(HomeAnchor(displayID:1,display:display,
                   position:CGPoint(x:left ? 0.34:0.66,y:high ? 0.25:0.68))),"choose a raised room")
            a.desktop.syntheticPointer=CGPoint(x:8,y:96)
            return
        }
        guard t<(Double(q.args[2]) ?? 22)-0.1 else{end("no completed departure");return}
        if !placed {
            guard t>1.1,d[0]>0,d[9]>0,!a.home.frame.isEmpty else{return}
            room=a.home.frame
            guard let panel=NSApp.window(withWindowNumber:a.home.windowNumber),panel.isVisible,
                  panel.level.rawValue>q.wall.level.rawValue,
                  scaleMatches(a,0),a.home.visiblePixel(deck(5,drop:true)),
                  drag(q,0,to:deck(5,drop:true)) else {end("top bench drop or outdoor scale");return}
            a.desktop.syntheticPointer=CGPoint(x:8,y:96)
            placed=true;enteredAt=t
            print("door-study room",room,"bottom",work.maxY,"time",t,"work",work,
                  "display",display,"sill",point(left ? 304:32,326))
            print("door-study columns seconds art absolute-x absolute-y scale indoor guide local-x local-y")
            return
        }
        guard scaleMatches(a,0) else {end("renderer scale changed at \(t): \(d[3])");return}
        scaleMin=min(scaleMin,d[3]);scaleMax=max(scaleMax,d[3]);scaleFrames+=1
        if !rested {
            if seat(a,0)==5 && d[16]==1 {rested=true;print("door-study seated",t)}
            else if t-enteredAt>4 {end("did not sit at upper right")}
            return
        }
        guard d[0]>0,a.layers[0].host.isVisible,let body=a.layers[0].sprite.hitBody,
              !body.isEmpty,ModeSceneCheck.hasInk(a.layers[0].sprite,body) else{end("lost body");return}
        let x=(d[1]-room.minX)*336/room.width,y=(d[2]-room.minY)*360/room.height
        let art=Int(d[WalkPacket.inspect(0)]),prior=lastArt
        let stepping=(art==2 || art==3),indoors=inside(a,0)
        if !sawWalk && stepping && indoors {
            walkAt=t;sawWalk=true
            print("door-study walk",t,"feet",d[1],d[2])
        }
        if sawWalk {
            print("door-study frame",t,art,d[1],d[2],d[3],indoors ? 1:0,Int(d[10]),x,y)
        }
        if art != lastArt {
            print("door-study draw",t,art,x,y,indoors,"scale",d[3])
            lastArt=art
        }
        if d[10]==1 {
            guard high,(art==8 || art==9),abs(d[11]-d[1])<=1,d[12]<=room.maxY,d[13]>room.maxY,
                  !a.layers[0].accepting else {end("rope pivot, height or hit test");return}
            ropeTicks+=1
            if ropeTicks==1 {
                ropeAt=t
                print("door-study rope",t,"feet",d[1],d[2],"guide",d[11],d[12],d[13])
                a.desktop.syntheticPointer=CGPoint(x:d[11],y:d[13]-10)
            }
            if ropeTicks==3 {a.desktop.syntheticPointer=CGPoint(x:8,y:96)}
            if touch && ropeTicks==16 {
                guard let p=q.pointForPet(0),aim(q,0,p) else {end("no contact on grip");return}
                send(a,0,.leftMouseDown,p)
                // A press owns mouseUp immediately. The body only leaves
                // the room's depth after an actual drag, not on mouseDown.
                let layer=a.layers[0]
                var scene=a.desktop.clipScene
                let strip=CGRect(x:d[11]-80,y:d[13]-80,width:160,height:40)
                scene.update([GameClip.Window(id:901,owner:75,frame:strip,game:false)])
                layer.update(d,a.engine,a.desktop.ceiling,p,scene:scene,behindWithoutExit:false)
                let middle=CGPoint(x:strip.midX-layer.last.minX,y:strip.midY-layer.last.minY)
                expect(layer.sprite.held && layer.accepting &&
                       layer.sprite.gameMask.contains(where:{$0.contains(middle)}),
                       "press keeps the hanging rope behind an ordinary window")
                layer.update(d,a.engine,a.desktop.ceiling,p,scene:a.desktop.clipScene,
                             behindWithoutExit:WindowRules.shared.behindWithoutExit)
                send(a,0,.leftMouseUp,p)
                a.desktop.syntheticPointer=CGPoint(x:8,y:96)
                tapHeight=d[2]
            } else if touch && ropeTicks>16 && abs(tapHeight-d[2])<1 {heldTicks+=1}
        } else if d[10] != 0 {end("orphan guide after descent");return}
        if cameOut {
            if t-landedAt>1 {end()}
            return
        }
        if !indoors {
            cameOut=true;landedAt=t;landingArt=art
            print("door-study landed",t,"feet",d[1],d[2],"prior art",prior,"landing art",art)
            expect(stands==0 || touch,"no idle flash between traversals and grips")
            expect(prior==6 && stepping && airFrames>=3,"jump leads directly into landing stride")
            expect(scaleFrames>0 && scaleMax-scaleMin<0.00001,"no scale changes from placement to landing")
            expect(abs(d[2]-work.maxY)<2 && d[57]==0 && !a.layers[0].sprite.held,
                   "released onto the desktop floor")
            if touch {expect(heldTicks>=12,"the tapped walker holds the rope until descent resumes")}
            expect(high ? ropeTicks>=16:ropeTicks==0,"guide is limited to a high house")
            expect(sawWalk && rail.min()!>=4 && sawJump,"walked to the rails, descended both and left the sill")
            return
        }
        if sawWalk && !sawJump && (art==0 || art==1) {stands+=1}
        if art==6 && y>=300 && !sawJump {
            sawJump=true;jumpAt=t;beforeJump=prior
            print("door-study takeoff",t,"feet",d[1],d[2],"prior art",prior)
            expect(high ? (prior==8 || prior==9):(prior==2 || prior==3),
                   "no standing frame between walk or rope and takeoff")
        }
        if sawJump {
            guard art==6 else {end("interrupted jump at \(t), art \(art)");return}
            airFrames+=1
        }
        if (138...202).contains(y) || (242...306).contains(y) {
            let section=y<222 ? 0:1
            let from=section==0 ? 268.0:64.0,to=section==0 ? 282.0:52.0
            let fraction=(y-(section==0 ? 118:222))/104
            let expected=from+(to-from)*fraction
            if abs(x-expected)<4 && (art==8 || art==9) {rail[section]+=1}
            else if rail[section]>=0 {expect(false,"missing grip or off ladder at \(x), \(y), A\(art)");rail[section] = -1}
        }
    }

    func run(_ q:Inspection,_ step:Int) {
        let a=q.a
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              let m=a.model,m.test,m.info.people.count==2,m.info.people.allSatisfy(\.sample),
              let lake=q.lake,let work=a.desktop.work.first,let display=a.desktop.clipScene.displays.first else{
            expect(false,"isolated two-robot fixture");return
        }
        let day=m.day
        switch step {
        case 0:
            a.conceal()
            launchWork=work
            // The fixture wall is a desktop backdrop, lower than the room.
            q.wall.level=NSWindow.Level(rawValue:NSWindow.Level.normal.rawValue-2)
            lake.styleMask = .borderless
            lake.hasShadow=false
            lake.ignoresMouseEvents=true
            lake.isOpaque=false
            lake.contentView=NSView()
            lake.backgroundColor = .clear
            let id=lake.windowNumber
            a.desktop.traceWindow={ [weak self] number,_,_,value in
                if number==id {self?.role=value}
            }
            for i in [1,0] {
                m.select(i)
                m.edit {p in p.walk=0;p.jump=0;p.climb=0;p.life=3;p.size=80}
            }
            configure(m,display)
            day.setHome(side:1,visible:true)
            expect(day.mode == .free && day.placeHome(HomeAnchor(displayID:1,display:display,
                   position:CGPoint(x:0.6,y:0.24))),"ordinary activity and free-standing house")
        case 1:
            // The Dock can change the work area as the inspector closes.
            // Only the current display sample is authoritative thereafter.
            print("house-visit placement","changed",work != launchWork,"matches",a.homeScreen==work,
                  "contains",work.contains(a.home.frame),"outside",!inside(a,0) && !inside(a,1))
            room=a.home.frame
            print("house-visit room",room,"scale",expectedScale)
            expect(work.contains(room) && !room.isEmpty && a.homeScreen==work &&
                   !inside(a,0) && !inside(a,1) && scaleMatches(a,0) && scaleMatches(a,1),
                   "visible house and two outside partners at expected scale")
            guard !room.isEmpty else{return}
            expect(!a.home.visiblePixel(point(0.25,0.25)) && !a.home.visiblePixel(point(336,192)) &&
                   a.home.visiblePixel(deck(2,drop:true)),"drop pixels respect transparent and exterior edges")
            place(q,room)
        case 2:
            // On the middle deck, 54 units left of seat 2 and outside its hit box.
            let edge=point(64,225)
            expect(role=="pass-through" && !a.desktop.clipScene.windows.contains{$0.id==lake.windowNumber} &&
                   a.home.hits(edge),"small transparent helper leaves a visible drop point")
            expect(drag(q,0,to:edge),"native panel accepts a visible deck drop outside the seat box")
        case 3:
            expect(seat(a,0)==2,"a visible interior point chooses its nearest bench")
            lake.orderOut(nil)
            lake.ignoresMouseEvents=false
            lake.isOpaque=true
            lake.backgroundColor = .windowBackgroundColor
            a.desktop.nextRead=0
        case 4:
            expect(a.data[16]==1 && seat(a,0)==2 && scaleMatches(a,0),"seated partner keeps outdoor scale")
            expect(drag(q,1,to:point(145,191)),"a second partner drops onto the occupied place")
        case 5:
            expect(seat(a,0)==2 && seat(a,1)==3,
                   "the second partner uses another nearby empty seat")
            expect(drag(q,0,to:deck(5,drop:true),release:false),"grab a seated partner and move it")
        case 6:
            let held=a.layers[0].sprite.held && a.data[18]==6 && !a.home.dragging
            send(a,0,.leftMouseUp,pending)
            expect(held && !a.layers[0].sprite.held,"the same panel owns the release when moving to a different deck")
        case 7:
            expect(seat(a,0)==5 && seat(a,1)==3 && day.mode == .free &&
                   scaleMatches(a,0) && scaleMatches(a,1),
                   "manual reseating leaves the neighbour in place")
            if let p=q.pointForPet(0),aim(q,0,p) {
                send(a,0,.rightMouseDown,p)
                send(a,0,.rightMouseUp,p)
            }
            expect(a.quickTasks.isVisible && a.quickTasks.pet?.lane==0 && !a.home.dragging,
                   "the indoor partner receives the right click before the house")
            a.quickTasks.dismiss(respond:false)
            expect(day.choose(.work),"select work while already seated")
        case 8:
            // The new window is not in the old sprite mask. No render tick
            // intervenes before these two button presses.
            guard let p=q.pointForPet(0),aim(q,0,p) else{expect(false,"exposed partner");return}
            place(q,room)
            q.mouse(.leftMouseDown,p)
            let held=a.layers[0].sprite.held
            q.mouse(.leftMouseUp,p)
            q.mouse(.rightMouseDown,p)
            expect(!held && !a.quickTasks.isVisible && role=="support" &&
                   a.desktop.clipScene.baseCover.isEmpty,"incoming ordinary window blocks both buttons before repaint")
            a.quickTasks.dismiss(respond:false)
        case 9:
            blocked(q,"ordinary window covers the partner and its input")
            a.desktop.qaFrontOwner=getpid()
        case 10:
            expect(role=="active" && a.desktop.activeWindow==lake.windowNumber,"active fixture is selected")
            blocked(q,"the active document stays in front of the indoor partner")
            a.desktop.qaFrontOwner=nil
            a.desktop.qaGameWindows=[lake.windowNumber]
        case 11:
            expect(!a.desktop.gameCover.isEmpty,"the game fixture is recognized")
            blocked(q,"the game stays in front of the indoor partner")
            a.desktop.qaGameWindows=[]
            WindowExclusions.apply(blockMaple:true,appKeys:[],windowIds:[lake.windowNumber])
        case 12:
            expect(role=="excluded" && a.desktop.gameCover.isEmpty,"individual window exclusion is active")
            blocked(q,"an excluded window stays in front of the indoor partner")
            WindowExclusions.apply(blockMaple:true,appKeys:[],windowIds:[])
            WindowRules.shared.setBehindWithoutExit(false)
            place(q,display)
        case 13:
            print("house-visit coverage",role,"contains",flip(lake.frame,a.desktop.ceiling).contains(work))
            expect(!WindowRules.shared.behindWithoutExit && role=="full" &&
                   a.desktop.clipScene.fixedCover.contains(where:{$0.contains(display)}),
                   "maximized cover persists with the no-exit option off")
            blocked(q,"a maximized window protects the entire room")
            WindowRules.shared.setBehindWithoutExit(true)
            lake.orderOut(nil)
            a.desktop.nextRead=0
        case 14:
            expect(a.home.frame==room && inside(a,0) && day.mode == .work,
                   "uncovering restores the same room and activity")
            expect(drag(q,0,to:CGPoint(x:work.minX+work.width*0.2,y:work.maxY-36)),
                   "the uncovered partner can be dragged back outside")
            expect(day.choose(.free),"return to ordinary activity")
        case 15:
            expect(!inside(a,0) && !a.layers[0].sprite.held && !a.home.dragging,
                   "removal releases the indoor position and pointer")
            expect(drag(q,0,to:deck(2,drop:true),release:false),"hold a partner over an empty place")
        case 16:
            // The room was clear while dragging. Force a new scan through
            // the production mouse-up handler after covering it.
            place(q,room)
            a.desktop.qaGameWindows=[lake.windowNumber]
            let captured=a.layers[0].sprite.held
            send(a,0,.leftMouseUp,pending)
            expect(captured && !a.layers[0].sprite.held && !a.desktop.gameCover.isEmpty,
                   "a newly covering game cannot swallow the captured release")
        case 17:
            expect(!inside(a,0) && !a.home.dragging && !a.layers[0].sprite.held,
                   "a covered drop never takes an invisible seat")
            a.desktop.qaGameWindows=[]
            a.desktop.qaFrontOwner=getpid()
            place(q,CGRect(x:work.minX+24,y:work.minY+24,width:work.width*0.18,height:work.height*0.18))
        case 18:
            day.beginMenu(a.desktop)
            expect(day.choose(.game) && day.target?.token.id==lake.windowNumber && a.home.frame==room,
                   "select a game away from the house")
            expect(drag(q,0,to:deck(2,drop:true)),"drag across the room during an explicit game")
        case 19:
            expect(!inside(a,0) && day.mode == .game && day.target?.token.id==lake.windowNumber,
                   "the game activity keeps priority over a room drop")
            lake.orderOut(nil)
            a.desktop.qaFrontOwner=nil
            _=day.choose(.free)
            day.setHomeVisible(false)
        case 20:
            expect(a.homeScreen.isEmpty && a.home.frame.isEmpty && drag(q,0,to:deck(2,drop:true)),
                   "release over the former location of the hidden house")
        case 21:
            expect(!inside(a,0) && !a.layers[0].sprite.held,"no invisible room receives the partner")
            day.setHomeVisible(true)
        case 22:
            expect(a.home.frame==room && day.mode == .free && drag(q,0,to:deck(2,drop:true)),
                   "the same place accepts a new drop after showing the house")
        case 23:
            expect(seat(a,0)==2 && scaleMatches(a,0) && a.data[57]==0 && !a.layers.contains{$0.sprite.held} &&
                   !a.home.dragging && !a.quickTasks.isVisible,"offline run finishes with one occupied seat and no stuck inputs")
            a.desktop.traceWindow=nil
            print("house-visit verdict",passed)
        default:break
        }
    }
    // Native, isolated fixtures. The regular app has neither these controls
    // nor the diagnostic packet. An actual nap selects its own dream.
    private var leftBench=Set<Int>(),leftTree=Set<Int>()
    private var sleepFrames=0,closeFrames=0,comicFrames=0,events=0,dreamFrames=0
    private var napStart=[Double](repeating:-1,count:6)
    private var shown=[Int](repeating:-1,count:6)
    private var savedFace=[Int](repeating:-1,count:6)
    private var lastLift=[Int](repeating:-100,count:6)
    private var dreamKinds=Set<Int>(),sleepers=Set<Int>()
    private var awakeAt = -1.0
    private var lastTreasure = -1000.0
    private var lastDreamStart = -1000.0
    private var problems=Set<String>()
    private func verifySleep(_ ok:Bool,_ why:String) {
        if !ok && problems.insert(why).inserted {expect(false,why)}
    }

    func dreamStudy(_ q:Inspection,_ t:Double) {
        let a=q.a
        let duration=Double(q.args[2]) ?? 28
        let floor=q.args.contains("--dream-floor")
        let urgent=q.args.contains("--wake-on-dream")
        let tail=WalkPacket.size+1
        func finish() {
            q.stop=true
            print("dream-study verdict",passed,"episodes",events,"visible",dreamFrames,"asleep",sleepFrames,
                  "closed",closeFrames,"comic",comicFrames,"actors",sleepers.sorted(),"kinds",dreamKinds.sorted())
            if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
            else {DispatchQueue.main.async {a.quit()}}
        }
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              let m=a.model,m.test,m.info.people.count==6,m.info.people.allSatisfy(\.sample),
              a.data[57]==0 else {expect(false,"isolated six-sample fixture without errors");finish();return}
        if q.last < 0 {
            q.last=0
            a.data.append(contentsOf:[Double](repeating:0,count:1+48))
            hats(q,0)
            if floor {
                if q.args.contains("--floor-inset") {
                    a.desktop.qaBottomInset=88
                    a.desktop.nextRead=0
                }
                m.day.setHome(side:1,visible:false)
            }
            a.desktop.syntheticPointer=CGPoint(x:8,y:96)
            return
        }
        if t>=1 && q.last<7 && t>=Double(q.last+1) {
            q.last+=1
            if !floor {hats(q,q.last)}
            else if q.last==4 {expect(m.day.choose(.rest),"regular rest with home hidden")}
            if q.stop {return}
        }
        guard a.layers.count>=6 && t>=(floor ? 4:7) else{return}
        let d=a.data
        let timestamp=String(format:"%.3f",t)
        var bubbles=[CGRect]()
        for lane in 0..<6 {
            let k=WalkPacket.body(lane),idx=WalkPacket.inspect(lane),e=tail+8*lane
            let layer=a.layers[lane],view=layer.sprite
            guard d[k]>0,layer.host.isVisible,view.texture != nil else{continue}
            let art=Int(d[idx]),lid=Int(d[idx+1]),kind=Int(d[idx+2])
            if awakeAt>0 && q.args.contains("--mobile-wake") {
                if seat(a,lane) != lane && leftBench.insert(lane).inserted {
                    print("rose",timestamp,lane,"at",d[k+1],d[k+2],"art",art)
                }
                if !inside(a,lane) && leftTree.insert(lane).inserted {
                    print("landed",timestamp,lane,"at",d[k+1],d[k+2],"art",art)
                }
            }
            let sleeping=d[e]==1 && d[e+1]==1
            if sleeping {
                sleepFrames+=1
                sleepers.insert(lane)
                if lid==6 {closeFrames+=1}
                if lid==8 {comicFrames+=1}
                if savedFace[lane]<0 {
                    print("sleep",timestamp,"lane",lane,"pose",art,"face",lid,"at",d[k+1],d[k+2])
                } else {verifySleep(savedFace[lane]==lid,"no facial flicker within nap \(lane)")}
                savedFace[lane]=lid
                verifySleep(lid==6 || lid==8,"verified lids for this actor \(lane)")
            } else {savedFace[lane] = -1}
            if shown[lane] != kind {
                if shown[lane]>=0 {
                    print("end",timestamp,"lane",lane,"id",shown[lane],"length",String(format:"%.3f",t-napStart[lane]))
                }
                shown[lane]=kind
                napStart[lane] = -1;lastLift[lane] = -100
                if kind>=0 {
                    verifySleep(t-lastDreamStart>=0.86,"staggered starts")
                    lastDreamStart=t
                    if kind==90 {
                        verifySleep(t-lastTreasure>=34.90,"no repeated reward on this screen")
                        lastTreasure=t
                    }
                    events+=1;dreamKinds.insert(kind);napStart[lane]=t
                    print("dream",timestamp,"lane",lane,"id",kind,"item",Int(d[e+7]),"pose",art,"face",lid,
                          "pos",d[k+1],d[k+2],"box",d[e+2],d[e+3],d[e+4],d[e+5],"scale",d[k+3])
                }
            }
            guard kind>=0 else {continue}
            dreamFrames+=1
            verifySleep(sleeping && (lid==6 || lid==8),"sleep-only visible dream \(lane)")
            verifySleep(awakeAt<0,"no dream after wake \(lane)")
            verifySleep(kind != 10 && (kind==90 ? d[e+7]>=0:d[e+7] == -1),"approved dream content \(lane)")
            verifySleep(d[WalkPacket.thought(lane)]==1 && scaleMatches(a,lane),"displayed at correct scale \(lane)")
            let box=CGRect(x:d[e+2],y:d[e+3],width:d[e+4],height:d[e+5])
            let local=box.offsetBy(dx:-layer.last.minX,dy:-layer.last.minY)
            verifySleep(box.width>0 && box.height>0 && layer.last.insetBy(dx:-1,dy:-1).contains(box)
                && !view.gameMask.contains(where:{!$0.intersection(local).isEmpty}),"complete visible decoration \(lane)")
            verifySleep(!bubbles.contains(where:{!box.intersection($0).isEmpty}),"dreams do not cover one another")
            bubbles.append(box)
            if let body=view.hitBody {
                verifySleep(ModeSceneCheck.hasInk(view,body) && view.bounds.insetBy(dx:-1,dy:-1).contains(body)
                    && !view.gameMask.contains(where:{!$0.intersection(body).isEmpty}),"visible unclipped sleeper \(lane)")
            } else {verifySleep(false,"missing body \(lane)")}
            let lift=Int(d[e+6])
            if lift != lastLift[lane] && (kind==6 || kind==90) {
                lastLift[lane]=lift
                print("lift",timestamp,lane,kind,lift)
            }
        }
        if awakeAt<0 && (t>=duration-2.8 || (urgent && napStart.contains(where:{$0>0 && t-$0>=0.4}))) {
            print("waking",timestamp,"active",shown.filter{$0>=0}.count)
            awakeAt=t
            expect(m.day.choose(.free),"native wake request")
        }
        if t>=duration || (urgent && awakeAt>=0 && t-awakeAt >= (q.args.contains("--mobile-wake") ? 19:2.6)) {
            expect(m.info.people.allSatisfy{$0.loaded>=7 && $0.failed==0},"six active libraries without load errors")
            expect(dreamFrames>0 && events>0,"at least one actual dream")
            expect(m.day.mode == .free && awakeAt>0 && shown.allSatisfy{$0<0},"clean wake")
            finish()
        }
    }

}
#endif
