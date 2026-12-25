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
            let row=CGFloat(i/2),col=CGFloat(i%2)
            let contact=point(104+row*12+col*104,326-row*104)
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
                m.edit {p in p.walk=0;p.jump=0;p.climb=0;p.life=3;p.size=100}
            }
            day.setHome(side:1,visible:true)
            expect(day.mode == .free && day.placeHome(HomeAnchor(displayID:1,display:display,
                   position:CGPoint(x:0.6,y:0.24))),"ordinary activity and free-standing house")
        case 1:
            // The Dock can change the work area as the inspector closes.
            // Only the current display sample is authoritative thereafter.
            print("house-visit placement","changed",work != launchWork,"matches",a.homeScreen==work,
                  "contains",work.contains(a.home.frame),"outside",!inside(a,0) && !inside(a,1))
            room=a.home.frame
            expect(work.contains(room) && !room.isEmpty && a.homeScreen==work &&
                   !inside(a,0) && !inside(a,1),"visible house and two outside partners")
            guard !room.isEmpty else{return}
            expect(!a.home.visiblePixel(point(0.25,0.25)) && !a.home.visiblePixel(point(336,192)) &&
                   a.home.visiblePixel(point(116,192)),"drop pixels respect transparent and exterior edges")
            place(q,room)
        case 2:
            // Beyond the old left bench's 46-unit horizontal hit box.
            let edge=point(62,192)
            expect(role=="pass-through" && !a.desktop.clipScene.windows.contains{$0.id==lake.windowNumber} &&
                   a.home.hits(edge),"small transparent helper leaves a visible drop point")
            expect(drag(q,0,to:edge),"native panel accepts a drop outside the old seat box")
        case 3:
            expect(seat(a,0)==2,"a visible interior point chooses its nearest bench")
            lake.orderOut(nil)
            lake.ignoresMouseEvents=false
            lake.isOpaque=true
            lake.backgroundColor = .windowBackgroundColor
            a.desktop.nextRead=0
        case 4:
            expect(a.data[16]==1 && seat(a,0)==2,"the directly placed partner sits")
            expect(drag(q,1,to:point(130,192)),"a second partner drops onto the occupied place")
        case 5:
            expect(seat(a,0)==2 && seat(a,1)==3,
                   "the second partner uses another nearby empty seat")
            expect(drag(q,0,to:point(232,88),release:false),"grab a seated miniature and move it")
        case 6:
            let held=a.layers[0].sprite.held && a.data[18]==6 && !a.home.dragging
            send(a,0,.leftMouseUp,pending)
            expect(held && !a.layers[0].sprite.held,"the same panel owns the release after rescaling")
        case 7:
            expect(seat(a,0)==5 && seat(a,1)==3 && day.mode == .free,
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
            guard let p=q.pointForPet(0),aim(q,0,p) else{expect(false,"exposed miniature");return}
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
                   "the uncovered miniature can be dragged back outside")
            expect(day.choose(.free),"return to ordinary activity")
        case 15:
            expect(!inside(a,0) && !a.layers[0].sprite.held && !a.home.dragging,
                   "removal releases the indoor position and pointer")
            expect(drag(q,0,to:point(116,192),release:false),"hold a partner over an empty place")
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
            expect(drag(q,0,to:point(116,192)),"drag across the room during an explicit game")
        case 19:
            expect(!inside(a,0) && day.mode == .game && day.target?.token.id==lake.windowNumber,
                   "the game activity keeps priority over a room drop")
            lake.orderOut(nil)
            a.desktop.qaFrontOwner=nil
            _=day.choose(.free)
            day.setHomeVisible(false)
        case 20:
            expect(a.homeScreen.isEmpty && a.home.frame.isEmpty && drag(q,0,to:point(116,192)),
                   "release over the former location of the hidden house")
        case 21:
            expect(!inside(a,0) && !a.layers[0].sprite.held,"no invisible room receives the partner")
            day.setHomeVisible(true)
        case 22:
            expect(a.home.frame==room && day.mode == .free && drag(q,0,to:point(116,192)),
                   "the same place accepts a new drop after showing the house")
        case 23:
            expect(seat(a,0)==2 && a.data[57]==0 && !a.layers.contains{$0.sprite.held} &&
                   !a.home.dragging && !a.quickTasks.isVisible,"offline run finishes with one occupied seat and no stuck inputs")
            a.desktop.traceWindow=nil
            print("house-visit verdict",passed)
        default:break
        }
    }
}
#endif
