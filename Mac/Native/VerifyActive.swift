#if QA
import AppKit

// Two app-owned windows plus the inspector. Only the identity of the foreground
// application is simulated. AppKit supplies the order and the geometry.
final class ActiveWindowCheck {
    private var stage=0,next=0.0
    private var passed=true,landed=false,fell=false
    private var side=CGRect.zero,edge=CGRect.zero
    private var initial=[CGRect]()

    func setup(_ q:Inspection) {
        q.a.model.samples(1)
        q.a.model.edit {p in
            p.size=50;p.walk=0;p.jump=0;p.climb=0;p.life=0
        }
        DispatchQueue.main.async {q.a.conceal()}
    }

    private func expect(_ ok:Bool,_ label:String) {
        if !ok {passed=false}
        print("active-window",ok ? "PASS":"FAIL",label)
    }
    private func finish(_ q:Inspection) {
        q.a.desktop.qaKeepFront=false
        if q.a.testing && q.a.isolated && !WindowRules.shared.persists {
            WindowRules.shared.setBehindWithoutExit(true)
        }
        q.stop=true
        print("active-window verdict",passed)
        DispatchQueue.main.async {q.a.quit()}
    }

    // This window never moved and was already present before the walker.
    // It used to miss both the temporary passage and no-exit triggers.
    private func checkDepth() {
        let frame=CGRect(x:-360,y:60,width:290,height:290)
        let front=GameClip.Window(id:101,owner:71,frame:frame,game:false)
        let ledge=GameClip.Window(id:102,owner:71,frame:CGRect(x:-330,y:295,width:180,height:260),game:false)
        let helper=GameClip.Window(id:103,owner:71,frame:frame,game:false,normal:false,displayLevel:false)
        var scene=GameClip.Scene(),p=GameClip.Passage()
        scene.work=[CGRect(x:-1280,y:25,width:1280,height:775)]
        scene.update([helper,ledge,front],foreground:front.token)
        let body=CGRect(x:-250,y:225,width:74,height:74)
        let room=GameClip.Room(left:-245,right:-215)
        func mask(_ body:CGRect,_ support:Int=0,_ held:Bool=false)->[CGRect] {
            p.regions(scene,body:body,support:support,held:held,room:room,behindWithoutExit:false)
        }
        let outside=body.offsetBy(dx:-300,dy:0)
        let route=[outside,body,outside,body]
        expect(route.map{GameClip.fullyCovered($0,by:mask($0))}==[false,true,false,true],
               "a stationary active document covers both passes with no-exit disabled")
        expect(mask(body,ledge.id)==[frame] && mask(body,front.id)==[frame] && mask(body,0,true)==[frame] &&
               p.partialCover(scene,body:body)==0,
               "foreground protection outranks a higher ledge, recovered support and drag")
        let clear=CGRect(x:-250,y:355,width:60,height:60)
        let expanded=CGRect(x:-270,y:305,width:105,height:110)
        let covers=mask(clear)
        expect(GameClip.localMask(covers,in:clear).isEmpty &&
               GameClip.localMask(covers,in:expanded)==[CGRect(x:0,y:0,width:105,height:45)],
               "the expanded bubble or weapon region is clipped even with a clear body")
        scene.protect(ledge.token)
        expect(scene.foreground==front.token && mask(body).contains(frame),
               "pinning an activity never drops the active document")
        scene.protect(nil)
        scene.update([front,ledge],foreground:ledge.token)
        expect(scene.fixedCover==[ledge.frame] && scene.foreground==ledge.token,
               "switching siblings replaces only the foreground mask")
        let reused=GameClip.Window(id:ledge.id,owner:99,frame:ledge.frame,game:false)
        scene.update([reused],foreground:ledge.token)
        expect(scene.foreground==nil && scene.fixedCover.isEmpty,
               "a reused window number cannot inherit another owner's focus")

        // Switching to a different window does not end a crossing that
        // began when the user moved their active window over the walker.
        var crossing=GameClip.Passage(),sliding=front
        let roomToPass=GameClip.Room(left:-1180,right:-40)
        func coversPet(_ region:CGRect)->Bool {
            GameClip.fullyCovered(region,by:crossing.regions(scene,body:region,support:0,
                held:false,room:roomToPass,behindWithoutExit:false))
        }
        sliding.frame=frame.offsetBy(dx:-500,dy:0)
        scene.update([sliding,ledge],foreground:sliding.token)
        let beganClear = !coversPet(body)
        scene.update([front,ledge],foreground:front.token)
        let crossed=coversPet(body)
        scene.update([ledge,front],foreground:ledge.token)
        let stayed=coversPet(body)
        let cleared = !coversPet(outside)
        expect(beganClear && crossed && stayed && cleared && !coversPet(body),
               "one ordinary crossing survives a focus change and ends on exit")
    }

    // Render this one sample's view into memory. No display capture.
    private func opaque(_ layer:Overlay)->Int {
        let w=Int(ceil(layer.last.width)),h=Int(ceil(layer.last.height))
        guard (1...1024).contains(w),(1...1024).contains(h),
              let c=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,
                bytesPerRow:w*4,space:rgba,bitmapInfo:bgra) else{return -1}
        c.clear(CGRect(x:0,y:0,width:w,height:h))
        c.translateBy(x:0,y:CGFloat(h));c.scaleBy(x:1,y:-1)
        layer.sprite.paint(c)
        return withExtendedLifetime(c) {
            guard let data=c.data?.assumingMemoryBound(to:UInt8.self) else{return -1}
            var total=0
            for i in 0..<(w*h) where data[4*i+3]>20 {total+=1}
            return total
        }
    }

    func run(_ q:Inspection,_ t:Double) {
        let a=q.a,d=a.data
        guard a.testing && a.isolated && a.desktop.synthetic && !WindowRules.shared.persists,
              let rear=q.hills else {
            expect(false,"isolated two-window fixture required");finish(q);return
        }
        if t >= (Double(q.args[2]) ?? 15)-0.15 {
            expect(false,"timeout at stage "+String(stage));finish(q);return
        }
        guard t>0.45,d[0]>0,d[57]==0,let work=a.desktop.work.first else{return}
        let front=q.lake!,top=a.desktop.ceiling
        let active=a.desktop.activeWindow,windows=a.desktop.clipScene.windows
        let layer=a.layers[0],menu=a.quickTasks
        let onRear=Int(d[21])==rear.windowNumber && abs(d[2]-edge.minY)<=1
        let onFloor=d[21]==0 && d[18]==0 && abs(d[2]-work.maxY)<=1
        if stage==4 && d[21] != 0 {landed=true}
        if (stage==8 || stage==17) && d[18]==4 && d[2]>edge.minY && d[2]<work.maxY {fell=true}
        guard t>=next else{return}
        func advance(_ delay:Double=0.2) {stage+=1;next=t+delay}
        func focus(_ window:NSWindow) {
            window.makeKeyAndOrderFront(nil)
            a.desktop.qaFrontOwner=getpid()
        }
        func press() {
            q.mouse(.leftMouseDown,CGPoint(x:d[1],y:d[2]-32*d[3]))
            q.mouse(.leftMouseDragged,CGPoint(x:edge.midX-55,y:edge.minY-32*d[3]-55))
            advance()
        }
        func release() {
            expect(a.layers[0].sprite.held && d[18]==6,"direct drag at stage "+String(stage))
            q.mouse(.leftMouseUp,CGPoint(x:edge.midX,y:edge.minY-32*d[3]+20))
            advance(1.15)
        }
        switch stage {
        case 0:
            checkDepth()
            expect(a.model.info.people.count==1 && a.model.pet.sample && onFloor,"one offline walker")
            edge=CGRect(x:work.minX+work.width*0.16,y:work.midY-25,width:work.width*0.30,height:148).integral
            side=edge.offsetBy(dx:(work.width*0.41).rounded(),dy:0)
            rear.setFrame(flip(edge,top),display:true)
            front.setFrame(flip(edge,top),display:true)
            rear.orderFrontRegardless();front.orderFrontRegardless()
            a.desktop.qaFrontOwner=pid_t.max
            advance()
        case 1:
            expect(active==0 && windows.contains{$0.id==front.windowNumber} &&
                   windows.contains{$0.id==rear.windowNumber},"front app without a window excludes nothing")
            focus(front)
            advance()
        case 2:
            expect(active==front.windowNumber && windows.first?.id==active &&
                   windows.first?.frame==edge && windows.contains{$0.id==rear.windowNumber && $0.frame==edge},
                   "only the front window is active and both rectangles remain")
            press()
        case 3,6,10,15:release()
        case 4:
            expect(!landed && onFloor,"active window cannot be landed on and hides the rear edge")
            front.setFrame(flip(side,top),display:true)
            focus(front)
            advance()
        case 5:
            expect(active==front.windowNumber && windows.first?.frame==side,"same owner has an exposed rear window")
            press()
        case 7:
            expect(onRear && active==front.windowNumber,"identical drop lands on the inactive sibling")
            focus(rear)
            advance(1.35)
        case 8:
            expect(active==rear.windowNumber && fell && onFloor,"activation causes a fall and a floor landing")
            focus(front)
            advance()
        case 9:
            expect(active==front.windowNumber,"switching back restores the previous candidate")
            press()
        case 11:
            expect(onRear,"re-entry has no pull-down pause")
            a.desktop.qaGameWindows=[front.windowNumber]
            advance()
        case 12:
            expect(active==0 && onRear && !a.desktop.gameCover.isEmpty,
                   "an already excluded front window does not exclude its sibling")
            a.desktop.qaGameWindows=[]
            rear.orderOut(nil)
            a.model.page=2
            a.panel.setFrame(flip(edge,top),display:true)
            focus(a.panel)
            advance(1.35)
        case 13:
            expect(active==a.desktop.inspector && active==a.panel.windowNumber && onFloor,
                   "the active inspector does not catch the fall")
            focus(front)
            advance()
        case 14:
            expect(active==front.windowNumber && windows.contains{$0.id==a.desktop.inspector && $0.frame==edge},
                   "the inactive inspector is still a candidate")
            press()
        case 16:
            expect(Int(d[21])==a.desktop.inspector && abs(d[2]-edge.minY)<=1,
                   "identical drop lands on the inactive inspector")
            fell=false
            focus(a.panel)
            advance(1.35)
        case 17:
            expect(active==a.desktop.inspector && fell && onFloor,
                   "activating the inspector releases the walker too")
            expect(a.desktop.clipScene.foreground?.id==a.desktop.inspector && a.desktop.externalFront==nil,
                   "the inspector is protected but cannot become an external activity")
            WindowRules.shared.setBehindWithoutExit(false)
            a.conceal();front.orderOut(nil);rear.orderOut(nil)
            a.desktop.qaFrontOwner=nil
            advance(0.35)
        case 18:
            guard let point=q.pointForPet(0) else{expect(false,"visible body probe");finish(q);return}
            a.desktop.syntheticPointer=point
            layer.update(d,a.engine,top,point,scene:a.desktop.clipScene,behindWithoutExit:false)
            expect(layer.accepting && opaque(layer)>100,"visible body starts clickable")
            front.styleMask = .borderless
            let strip=CGRect(x:work.minX+2,y:work.maxY-180,width:work.width-4,height:190)
            front.setFrame(flip(strip,top),display:true)
            focus(front)
            advance(0.35)
        case 19:
            let point=a.desktop.syntheticPointer
            expect(active==front.windowNumber && layer.passingBehind && opaque(layer)==0 &&
                   !layer.accepting && layer.host.ignoresMouseEvents,
                   "no-exit preference cannot uncover an active app or intercept its clicks")
            let callback=layer.sprite.onMouse
            var sent=0
            layer.sprite.onMouse={op,p in sent+=1;return callback?(op,p) ?? false}
            q.mouse(.leftMouseDown,point);q.mouse(.rightMouseDown,point)
            layer.sprite.onMouse=callback
            expect(sent==0 && !layer.sprite.held && !menu.isVisible,
                   "a covered left or right click never reaches the engine")
            a.desktop.qaKeepFront=true
            a.desktop.qaFrontOwner=nil
            rear.styleMask = .borderless
            rear.alphaValue=0.42;rear.ignoresMouseEvents=true
            rear.setFrame(front.frame,display:true);rear.orderFrontRegardless()
            advance(0.3)
        case 20:
            expect(a.desktop.clipScene.foreground?.id==front.windowNumber &&
                   !windows.contains{$0.id==rear.windowNumber} && opaque(layer)==0,
                   "transient focus and a translucent pass-through helper retain the actual document")
            expect(a.desktop.externalFront==nil,
                   "a retained focus mask is not a fresh game or video menu choice")
            rear.orderOut(nil)
            front.setFrame(flip(side,top),display:true)
            a.desktop.qaKeepFront=false
            a.desktop.qaFrontOwner=getpid()
            advance(0.3)
        case 21:
            guard let point=q.pointForPet(0) else{expect(false,"restored body probe");finish(q);return}
            layer.update(d,a.engine,top,point,scene:a.desktop.clipScene,behindWithoutExit:false)
            expect(active==front.windowNumber && layer.accepting && !layer.passingBehind && opaque(layer)>100,
                   "moving the active window restores pixels and input together")
            q.mouse(.rightMouseDown,point)
            guard let plan=menu.menuState?.layout,plan.bubbles.count==5 else {
                expect(false,"five visible choices");finish(q);return
            }
            initial=plan.bubbles
            expect(menu.isVisible && !plan.intersects(a.desktop.menuCover) &&
                   initial.allSatisfy{$0.width==54 && $0.height==54},
                   "menu starts with five full-sized choices outside the active document")
            // Simulate the key panel taking focus, then the same document
            // moving beneath a single button without giving the panel focus.
            a.desktop.qaKeepFront=true
            front.setFrame(initial[0].insetBy(dx:-12,dy:-6),display:true)
            a.desktop.nextRead=0
            advance(0.4)
        case 22:
            let plan=menu.menuState?.layout
            expect(menu.isVisible && a.desktop.clipScene.foreground?.id==front.windowNumber &&
                   plan?.bubbles != initial && plan?.bubbles.map(\.size)==initial.map(\.size) &&
                   plan?.intersects(a.desktop.menuCover)==false,
                   "an open activity menu moves away without shrinking its choices")
            front.setFrame(flip(work,top),display:true)
            a.desktop.nextRead=0
            advance(0.4)
        case 23:
            expect(!menu.isVisible && menu.pet==nil && a.model.day.mode == .free && opaque(layer)==0,
                   "with no safe place the menu closes without choosing an activity")
            front.orderOut(nil);a.desktop.nextRead=0
            advance(0.35)
        case 24:
            expect(a.desktop.clipScene.foreground==nil && !layer.passingBehind && opaque(layer)>100,
                   "closing the retained document restores the visible walker")
            finish(q)
        default:break
        }
    }
}
#endif
