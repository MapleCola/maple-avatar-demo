#if QA
import AppKit
import QuartzCore
final class Inspection {
    unowned let a:WalkApp
    var wall:NSWindow!, lake:NSWindow!, hills:NSWindow?
    var began=0.0, stop=false, last = -1, ticks=0
    var cpu=clock()
    let args=CommandLine.arguments
    var quietScene:Bool {args.contains("--quiet-scene")}
    var movie:AnyObject?
    var homeProbe=HomeProbe()
    var platform:PlatformCheck?
    var windowCheck=WindowRuleCheck()
    var gameCoverCheck:GameCoverCheck?
    var activeCheck:ActiveWindowCheck?
    var ledgeCheck:LedgeFriendsCheck?
    var pointerCheck:PointerPlayCheck?
    var passingCheck:PassThroughCheck?
    var modeScene:ModeSceneCheck?
    let galleryCheck=GalleryCheck()
    var friendlyCheck=FriendlyRoundCheck()
    let jumpStudy=JumpStudy()
    let conversationStudy=ConversationStudy()
    var sixPassed=true
    var activityMenuPassed=true
    let partnerPanelCheck=PartnerPanelCheck()
    var dayPassed=true,daySends=0
    let roomCheck=RoomCheck()
    let visitCheck=HouseVisitCheck()
    var modes=[Set<Int>(),Set<Int>()]
    var rests=[Set<Int>(),Set<Int>()]
    var seats=[0,0]
    var flags=[-1,-1]
    let dest:URL
    init(_ a:WalkApp) {self.a=a;dest=URL(fileURLWithPath:CommandLine.arguments.last!)}
    func setup(){
        setbuf(stdout,nil)
        if args.contains("--check-rising") {RisingCheck(a).run()}
        if args.contains("--check-rhythm") {RhythmCheck(a).run()}
        if args.contains("--tray-check") || args.contains("--update-check") || args.contains("--badge-check") || args.contains("--checklist") {
            a.panel.animationBehavior = .none
            if args.contains("--checklist") {
                a.panel.appearance=NSAppearance(named:args.contains("--light") ? .aqua : .darkAqua)
            }
            DispatchQueue.main.asyncAfter(deadline:.now()+35){NSApp.terminate(nil)}
            return
        }
        let work=NSScreen.screens[0].visibleFrame
        print("screen",work,"pid",getpid())
        wall=NSWindow(contentRect:work,styleMask:.borderless,backing:.buffered,defer:false)
        let sky=Painted();sky.sky=true;sky.quietScene=quietScene
        wall.contentView=sky;wall.isReleasedWhenClosed=false
        wall.animationBehavior = .none;wall.orderFrontRegardless()
        a.desktop.wall=wall.windowNumber;a.desktop.qaIdle=0
        gameCoverCheck=GameCoverCheck(args)
        if args.contains("--active-window") {activeCheck=ActiveWindowCheck()}
        if args.contains("--ledge-friends") {ledgeCheck=LedgeFriendsCheck()}
        if args.contains("--pointer-play") {pointerCheck=PointerPlayCheck()}
        if args.contains("--pass-through") {passingCheck=PassThroughCheck()}
        if args.contains("--mode-scene") {modeScene=ModeSceneCheck()}
        let dual=args.contains("--two") || args.contains("--day-check") || modeScene != nil || gameCoverCheck?.needsSecondWindow==true || activeCheck != nil || ledgeCheck != nil
        let story=args.contains("--story")
        let f=dual ? CGRect(x:work.minX+work.width*0.08,y:work.minY+32,width:work.width*0.40,height:work.height*(story ? 0.32:0.40)).integral :
            CGRect(x:work.minX+work.width*0.24,y:work.minY+18,width:work.width*0.52,height:work.height*0.335).integral
        lake=NSWindow(contentRect:f,styleMask:[.titled,.resizable,.closable,.miniaturizable],backing:.buffered,defer:false)
        lake.title="저녁 호수";lake.contentView=Painted();lake.isReleasedWhenClosed=false
        if dual {
            let g=CGRect(x:work.minX+work.width*0.55,y:work.minY+work.height*(story ? 0.06:0.14),width:work.width*0.38,height:work.height*(story ? 0.31:0.54)).integral
            let view=Painted();view.alternate=true
            let w=NSWindow(contentRect:g,styleMask:lake.styleMask,backing:.buffered,defer:false)
            w.title="여름 언덕";w.contentView=view;w.isReleasedWhenClosed=false;w.animationBehavior = .none
            hills=w
        }
        if quietScene {
            // Hide presentation chrome only on the disposable sample windows.
            // Keep real AppKit frames, level, key status and normal hit testing.
            for w in [lake,hills].compactMap({$0}) {
                let original=w.frame
                w.titleVisibility = .hidden;w.titlebarAppearsTransparent=true
                w.styleMask.insert(.fullSizeContentView)
                for button:NSWindow.ButtonType in [.closeButton,.miniaturizeButton,.zoomButton] {
                    w.standardWindowButton(button)?.isHidden=true
                }
                w.setFrame(original,display:false)
            }
        }
        lake.animationBehavior = .none;a.panel.animationBehavior = .none
        a.panel.setFrameOrigin(CGPoint(x:work.midX-ControlRoom.size.width/2,y:work.midY-a.panel.frame.height/2+(story ? -16:28)))
        if ["--tempo-ui","--tempo","--tap-check","--life","--inspect"].contains(where:args.contains){a.model.page=2}
        if args.contains("--life") { lifePhase(0) }
        if args.contains("--story") {
            for i in [1,0] {
                a.model.select(i)
                a.model.edit { p in
                    p.trait=i;p.size=125;p.life=self.args.contains("--tempo") ? 2 : 5;p.walk=3;p.jump=3;p.climb=3
                }
            }
            sky.legend=["민트와 보라의 저녁 산책","보라    ·    조용","민트    ·    활발","생활 행동 5    ·    걷기와 점프 3"]
            for i in 0..<2 {
                let badge=Portrait(frame:CGRect(x:work.width/2+(i==1 ? -422:12),y:116,width:410,height:118))
                badge.lane=i;sky.addSubview(badge);portraits.append(badge)
            }
        }
        if args.contains("--home-check") || args.contains("--home-edges") {
            for i in [1,0] {
                a.model.select(i)
                a.model.edit { p in
                    p.trait=i==1 ? 0:1;p.size=125;p.life=2;p.walk=4;p.jump=1;p.climb=0
                }
            }
            sky.legend=["내 캐릭터에서 오늘의 진행도를 확인해요","","","오프라인 샘플 두 명 · 모의 숙제 기록"]
            a.panel.setFrameOrigin(CGPoint(x:work.midX-ControlRoom.size.width/2,y:work.minY+work.height-a.panel.frame.height-118))
        }
        if args.contains("--home-platform") {
            platform=PlatformCheck()
            platform?.setup(self)
        }
        gameCoverCheck?.setup(self)
        activeCheck?.setup(self)
        ledgeCheck?.setup(self)
        pointerCheck?.setup(self)
        passingCheck?.setup(self)
        modeScene?.setup(self)
        if args.contains("--record"),#available(macOS 15.0,*) {
            let recorder=Movie();movie=recorder
            DispatchQueue.main.asyncAfter(deadline:.now()+0.65){Task{@MainActor in await recorder.start(self.dest.appendingPathExtension("mp4"))}}
        }
        DispatchQueue.main.asyncAfter(deadline:.now()+(Double(args[2]) ?? 10)+15){NSApp.terminate(nil)}
    }
    // Only exercise settings through the native model. No input to motion,
    // timing, random choice, poses, coordinates or destinations.
    func lifePhase(_ stage:Int) {
        let model=a.model!
        for i in [1,0] {
            model.select(i)
            model.edit { pet in
                pet.trait=0
                pet.speed=100
                pet.walk=(stage==0 && i==0) ? 0 : 5
                pet.jump=stage==2 ? 5 : 0;pet.climb=pet.jump
                pet.life=(stage<2 && i==1) ? 0 : 5
            }
        }
        let titles=["제자리에서도 생활해요","같이 걸어도 쉬는 모습은 달라요","창 위까지 자유롭게"]
        let info=model.info.people
        let rows=[1,0].map { i in
            let p=info[i]
            return p.name+"     걷기 "+levels[p.walk]+"    ·    생활 행동 "+levels[p.life]
        }
        let sky=wall.contentView as! Painted
        sky.legend=[titles[stage],rows[0],rows[1],"점프·등반 "+levels[info[0].jump]]
        sky.needsDisplay=true
        print("settings",stage,sky.legend)
    }
    func shot(_ v:NSView,_ name:String){
        let b=v.bounds
        if let rep=v.bitmapImageRepForCachingDisplay(in:b){
            v.cacheDisplay(in:b,to:rep)
            try? rep.representation(using:.png,properties:[:])?.write(to:dest.appendingPathExtension(name+".png"))
        }
    }
    var portraits=[Portrait]()
    var lastArt=[-1,-1]
    var lastTexture=[0.0,0.0]
    // The demo edits the same Studio control as the UI. Never inject
    // a mood, a step, a destination or an animation into either walker.
    func tempoStage(_ name:String,_ value:Int?) {
        if let v=value {a.model.motionSpeed(v)}
        let state=a.model.info.people.map{$0.fps}
        let sky=wall.contentView as! Painted
        sky.legend=["\(name)    ·    기준 \(state[0]) FPS","","","걷는 동안 각자의 그림 속도가 표시돼요"]
        sky.needsDisplay=true
        print("tempo-stage",name,state)
    }
    var pointer:CGPoint?
    private var pulledLane:Int?
    private var pulledAt=0.0
    private var landedAt:Double?
    // Send events to an actual climbing sprite. Only the sample windows are involved.
    private func pullDown(_ t:Double) {
        let work=NSScreen.screens[0].visibleFrame
        let floor=topY()-work.minY
        let d=a.data
        if last<0 {
            last=0
            a.conceal()
            for i in [1,0] {
                a.model.select(i)
                a.model.edit { p in p.walk=5; p.jump=0; p.climb=5; p.life=0 }
            }
            lake.setFrame(CGRect(x:work.minX+work.width*0.22,y:work.minY+24,
                width:work.width*0.56,height:work.height*0.62).integral,display:true)
            lake.orderFrontRegardless()
            a.desktop.nextRead=0
            return
        }
        guard let lane=pulledLane else {
            for i in 0..<2 {
                let k=i*24
                guard d[k+18]==8, d[k+10]>0, d[k+2]<floor-150 else {continue}
                let p=CGPoint(x:d[k+1],y:d[k+2]-32*d[k+3])
                mouse(.leftMouseDown,p,lane:i)
                guard a.layers[i].sprite.held else{continue}
                let target=CGPoint(x:p.x,y:floor-56-32*d[k+3])
                mouse(.leftMouseDragged,target,lane:i)
                pointer=target;pulledLane=i;pulledAt=t
                print("pull started",i,"guide",d[k+10],"feet",d[k+2])
                break
            }
            return
        }
        let k=lane*24
        if let target=pointer {
            guard t-pulledAt>0.2 else{return}
            print("pull held",a.layers[lane].sprite.held && d[k+18]==6 && d[k+10]==0 &&
                abs(d[k+2]-floor+56)<1.1)
            mouse(.leftMouseUp,target,lane:lane)
            pointer=nil
        } else if landedAt==nil {
            if d[k+18]==0 && d[k+21]==0 && abs(d[k+2]-floor)<1.1 {
                landedAt=t
                print("pull landed",!a.layers[lane].sprite.held && d[k+19]==0)
            }
        } else if d[18]==8 || d[42]==8 || d[21] != 0 || d[45] != 0 {
            print("pull unexpected return",t)
        } else if last==0 && t-(landedAt ?? t)>5 {
            last=1
            print("pull resumed",d[0]>0 && d[24]>0 && d[57]==0)
        }
    }
    var phase=0.0
    var process=0.0
    var reads=0
    var count=0
    func measure(_ t:Double,_ label:String) {
        let c=Double(clock())/Double(CLOCKS_PER_SEC)
        var stats=rusage();getrusage(RUSAGE_SELF,&stats)
        var vm=task_vm_info_data_t()
        let memoryCount=MemoryLayout<task_vm_info_data_t>.stride/MemoryLayout<integer_t>.stride
        var size=mach_msg_type_number_t(memoryCount)
        let rc=withUnsafeMutablePointer(to:&vm){ ptr in
            ptr.withMemoryRebound(to:integer_t.self,capacity:memoryCount){
                task_info(mach_task_self_,task_flavor_t(TASK_VM_INFO),$0,&size)
            }
        }
        if rc==KERN_SUCCESS {print("memory",label,Double(vm.phys_footprint)/1048576,"MiB")}
        if phase>0{print("PROFILE",label,"sec",t-phase,"CPU%",100*(c-process)/(t-phase),"scans",a.desktop.scans-reads,"ticks",ticks-count,"maxRSS MiB",Double(stats.ru_maxrss)/1048576)}
        reads=a.desktop.scans;count=ticks;phase=t;process=c
    }
    func mouse(_ kind:NSEvent.EventType,_ point:CGPoint,lane:Int=0){
        let o=a.layers[lane]
        let local=o.host.convertPoint(fromScreen:CGPoint(x:point.x,y:topY()-point.y))
        let e=NSEvent.mouseEvent(with:kind,location:local,modifierFlags:[],timestamp:CACurrentMediaTime(),windowNumber:o.host.windowNumber,context:nil,eventNumber:1,clickCount:1,pressure:1)!
        switch kind {
        case .leftMouseDown:o.sprite.mouseDown(with:e)
        case .leftMouseDragged:o.sprite.mouseDragged(with:e)
        case .rightMouseDown:o.sprite.rightMouseDown(with:e)
        default:o.sprite.mouseUp(with:e)
        }
    }
    func drag(_ t:Double){
        let d=a.data
        if t>=1.1 && t<2 && pointer==nil && d[9]>0 {
            let p=CGPoint(x:d[1],y:d[2]-32*d[3])
            let o=a.layers[0]
            mouse(.leftMouseDown,p)
            if o.sprite.held {pointer=p;print("press",p)}
        } else if let p=pointer {
            if t<2.45 {
                let f=min(1,max(0,(t-1.1)/1.1))
                mouse(.leftMouseDragged,CGPoint(x:p.x-435*f,y:p.y-260*sin(f*Double.pi*0.75)))
            }else{
                print("held",d[18],d[1],d[2])
                mouse(.leftMouseUp,CGPoint(x:p.x-435,y:p.y-260*sin(Double.pi*0.75)))
                pointer=nil
            }
        }
    }
    // Use actual view events, including a short hold before release, in an isolated sample.
    private var tapFaces=[Int]()
    private var tapActive=false, tapRuns=0, lastTapFace=0
    // A glance has no expression. A visible expression may fade before the
    // gesture ends, but it cannot change or start again within the same tap.
    private var tapFacesValid:Bool {
        tapFaces.count<=1 && tapFaces.allSatisfy { [1,2,5].contains($0) }
    }
    private var repeatCount=0
    private func checkTap(_ second:Int) {
        let d=a.data
        switch second {
        case 0:
            a.model.select(0)
            a.model.edit { $0.trait=0; $0.walk=5; $0.life=0; $0.jump=0; $0.climb=0 }
        case 1: shot(a.panel.contentView!,"levels")
        case 2:
            a.model.samples(1); a.conceal()
            let badge=Portrait(frame:CGRect(x:wall.frame.width/2-205,y:120,width:410,height:118))
            wall.contentView!.addSubview(badge);portraits.append(badge)
        case 3,7,11,15,19,23:
            let trait=second>11 ? 0 : (second-3)/4
            a.model.edit { $0.trait=trait; $0.walk=5; $0.life=0; $0.jump=0; $0.climb=0 }
            let sky=wall.contentView as! Painted
            sky.legend=["한 번 누르면 눈길이나 표정으로 답해요","","","클릭 반응 시험판    /    오프라인 샘플"]
            sky.needsDisplay=true
            portraits[0].title="민트   /   자동 산책    \((second-3)/4+1)번째"
            let p=CGPoint(x:d[1],y:d[2]-32*d[3])
            mouse(.leftMouseDown,p)
            tapFaces=[]
            tapActive=false;tapRuns=0;lastTapFace=0
            repeatCount=0
            if !a.layers[0].sprite.held {print("FAIL press",trait);return}
            pointer=p
            DispatchQueue.main.asyncAfter(deadline:.now()+0.12) { self.mouse(.leftMouseUp,p) }
            for n in 1...6 {
                DispatchQueue.main.asyncAfter(deadline:.now()+0.38+Double(n)*0.16) { [self] in
                    guard pointer==p else{return}
                    let active=a.data[19]==1
                    mouse(.leftMouseDown,p)
                    if active && a.layers[0].sprite.held {repeatCount+=1}
                    mouse(.leftMouseUp,p)
                    sky.legend[0]="연속 클릭   \(repeatCount)회   ·   같은 반응 유지"
                    sky.needsDisplay=true
                }
            }
        case 4,8,12,16,20,24:
            let trait=second>12 ? 0 : (second-4)/4
            print("tap",trait,"x",d[1],"face",d[65],"gesture",d[19])
            guard let p=pointer,d[19]==1,abs(d[1]-p.x)<0.01,tapRuns==1,tapFacesValid else {
                print("FAIL tap",trait,tapFaces);return
            }
            shot(a.layers[0].sprite,"tap-\((second-4)/4)")
        case 6,10,14,18,22,26:
            if d[19] != 0 || d[18] != 0 || d[57] != 0 || tapRuns != 1 || !tapFacesValid || repeatCount != 6 {
                print("FAIL resume",second,repeatCount,tapFaces,"gestures",tapRuns)
            }
            print("tap released",second,d[1],"faces",tapFaces,"repeated",repeatCount)
            let sky=wall.contentView as! Painted
            sky.legend[0]="산책 재개   ·   다시 클릭할 수 있어요"
            sky.needsDisplay=true
            pointer=nil
        default:break
        }
    }
    // Exercise the AppKit event path with a sample and an actual test window.
    // The final mouse-up position intentionally differs from the last move.
    private func checkLanding(_ second:Int) {
        let d=a.data, frame=flip(lake.frame,topY())
        let x=frame.midX, y=frame.minY
        let onTop=d[0]>0 && Int(d[21])==lake.windowNumber &&
            abs(d[1]-x)<=1 && abs(d[2]-y)<=1 && a.layers[0].host.isVisible
        switch second {
        case 0:
            a.model.samples(1)
            a.model.edit { $0.walk=0; $0.life=0; $0.jump=0; $0.climb=0 }
        case 1: a.conceal();lake.makeKeyAndOrderFront(nil)
        case 2:
            mouse(.leftMouseDown,CGPoint(x:d[1],y:d[2]-32*d[3]))
            mouse(.leftMouseDragged,CGPoint(x:x-55,y:y-32*d[3]-55))
        case 3: mouse(.leftMouseUp,CGPoint(x:x,y:y-32*d[3]+26))
        case 4:
            print("landing release",onTop)
            lake.setFrameOrigin(CGPoint(x:lake.frame.minX+45,y:lake.frame.minY+30))
        case 5:
            print("landing follow",onTop)
            lake.orderOut(nil)
        case 7:
            print("landing recover",d[0]>0 && d[21]==0 && d[22]==0 && d[57]==0)
            lake.orderFrontRegardless()
        case 8:
            lake.setFrameTopLeftPoint(CGPoint(x:lake.frame.minX,y:topY()-d[2]+26))
        case 10:
            print("landing window",onTop,"expected",x,y,"actual",d[1],d[2])
        default: break
        }
    }
    // Keep this isolated from both the real account and the QA movie stage.
    private func trayCheck(_ second:Int){
        func verify(_ ok:Bool,_ text:String) {
            print("tray",ok ? "PASS":"FAIL",text)
        }
        func menuItem(_ title:String)->NSMenuItem? {
            guard let menu=a.item.menu else{return nil}
            a.menuNeedsUpdate(menu)
            return menu.item(withTitle:title)
        }
        func choose(_ title:String){
            guard let row=menuItem(title),let action=row.action else{verify(false,title);return}
            NSApp.sendAction(action,to:row.target,from:row)
        }
        switch second {
        case 1...4:
            guard let view=a.panel.contentView else{verify(false,"content");return}
            shot(view,["walk","motion","tasks","account"][second-1])
            if second<4 {a.model.page=second}
            else {
                verify(a.panel.title=="메이플 파트너" && a.model.info.trayNotice,"defaults")
                verify(a.item.button?.toolTip=="메이플 파트너" && menuItem("메이플 파트너 종료") != nil &&
                    NSApp.mainMenu?.items.first?.submenu?.item(withTitle:"메이플 파트너 종료") != nil,"partner menus")
                a.panel.performClose(nil)
            }
        case 5:
            verify(!a.panel.isVisible && a.notice?.isVisible==true,"red close")
            verify(a.layers.allSatisfy{$0.host.isVisible && $0.sprite.texture != nil},"both walking")
            if let view=a.notice?.contentView {shot(view,"tray")}
            a.notice?.skip.performClick(nil)
            verify(!a.model.info.trayNotice && a.model.info.saved,"suppress")
            choose("설정")
        case 6:
            verify(a.panel.isVisible && a.notice?.isVisible==false,"reopen")
            a.model.onVisibility?(false)
            verify(!a.panel.isVisible && a.notice?.isVisible==false,"button suppressed")
            verify(menuItem("트레이 이동 알림")?.state == .off,"menu off")
            choose("트레이 이동 알림")
            verify(a.model.info.trayNotice && menuItem("트레이 이동 알림")?.state == .on,"restore")
            choose("설정")
        case 7:
            a.model.onVisibility?(false)
            verify(a.notice?.isVisible==true && a.notice?.skip.state == .off,"button")
            a.notice?.confirm.performClick(nil)
            verify(a.notice?.isVisible==false,"confirm")
            a.show()
        case 8:a.panel.performClose(nil)
        case 10:verify(a.panel.contentView==nil && a.notice?.isVisible==true,"hidden settings released")
        case 21:
            verify(a.notice?.isVisible==false,"12 second timeout away from pointer")
            verify(a.layers.allSatisfy{$0.host.isVisible} && a.data[57]==0,"walk continuity")
            choose("설정")
        case 22:verify(a.panel.isVisible && a.panel.contentView != nil,"rebuilt")
        default:break
        }
    }
    private func captureNotice(_ name:String){
        let updater=a.model.updater
        print(name,"installed",ControlRoom.version,"available",a.model.info.availableUpdate ?? "unknown",
              "busy",updater.busy,"installing",updater.installing,"note",updater.note)
        shot(a.panel.contentView!,name)
    }
    func check(_ now:Double){
        guard !stop else{return}
        if #available(macOS 15.0,*),let movie=movie as? Movie,!movie.started{return}
        if began==0 {began=now;cpu=clock()}
        let t=now-began
        ticks+=1
        if args.contains("--conversation-study") {conversationStudy.run(self,t);return}
        if args.contains("--gallery-check") {galleryCheck.run(self,t);return}
        if args.contains("--jump-study") {jumpStudy.tick(self,t);return}
        if args.contains("--dream-study") {visitCheck.dreamStudy(self,t);return}
        if args.contains("--indoor-fit") {
            if last != Int(t) {last=Int(t);visitCheck.hats(self,last)}
            return
        }
        if args.contains("--door-study") {visitCheck.departure(self,t);return}
        if let modeScene {modeScene.run(self,t,now);return}
        if let ledgeCheck {ledgeCheck.run(self,t,now);return}
        if let pointerCheck {pointerCheck.run(self,t,now);return}
        if let passingCheck {passingCheck.run(self,t,now);return}
        if args.contains("--friendly-round") {friendlyCheck.step(self,now);return}
        if let gameCoverCheck {gameCoverCheck.run(self,t);return}
        if let activeCheck {activeCheck.run(self,t);return}
        if args.contains("--badge-check"){
            if last == -1 && (a.model.info.availableUpdate != nil || t>10) {
                last=0
                DispatchQueue.main.asyncAfter(deadline:.now()+0.5){ [self] in
                    captureNotice("badge")
                    a.conceal()
                    DispatchQueue.main.asyncAfter(deadline:.now()+1.4){ [self] in
                        a.show()
                        DispatchQueue.main.asyncAfter(deadline:.now()+0.5){ [self] in
                            captureNotice("reopened")
                            a.quit()
                        }
                    }
                }
            }
            return
        }
        if args.contains("--update-check"){
            let button=a.model.updater
            if last == -1 && t>0.8 {
                last=0;shot(a.panel.contentView!,"button")
                button.press()
            } else if last==0 && t>1.5 && !button.busy && !button.installing {
                last=1
                print("update result",button.note,"version",ControlRoom.version)
                shot(a.panel.contentView!,"result")
                DispatchQueue.main.async{self.a.quit()}
            }
            return
        }
        if args.contains("--tray-check"){
            if t>=23 {stop=true;DispatchQueue.main.async{self.a.quit()};return}
            if last != Int(t) {last=Int(t);trayCheck(last)}
            return
        }
        let d=a.data
        for i in 0..<2 where d[24*i]>0{
            modes[i].insert(Int(d[24*i+18]));rests[i].insert(Int(d[24*i+20]))
            if d[24*i+16] != 0 {seats[i]+=1}
            let b=24*i
            if args.contains("--tap-check") && i==0 {
                portraits.first?.update(a.layers[0].sprite,d,0)
                if let p=pointer {
                    let active=d[19]==1
                    if active && !tapActive {tapRuns+=1}
                    tapActive=active
                    if active && abs(d[1]-p.x)>0.01 {print("FAIL movement",d[1],p.x)}
                    let face=active ? Int(d[65]) : 0
                    if face != 0 && face != lastTapFace {tapFaces.append(face)}
                    lastTapFace=face
                }
            }
            if args.contains("--story") {
                let k=64+5*i
                let art=Int(d[k]),face=Int(d[k+1]),dream=Int(d[k+2])
                let code=art+100*face+10000*(dream+1)
                if code != lastArt[i] {
                    lastArt[i]=code
                    print("draw",String(format:"%.3f",t),i,art,face,dream,Int(d[b+20]),Int(d[k+3]*100),Int(d[k+4]*100))
                }
                portraits[i].update(a.layers[i].sprite,d,i)
                if args.contains("--tempo") {
                    let key=a.layers[i].sprite.key
                    if key != lastTexture[i] {
                        lastTexture[i]=key
                        print("sprite",String(format:"%.4f",t),i,art,Int(key),String(format:"%.4f",d[74+i]),Int(d[k+3]*100),Int(d[k+4]*100),a.model.info.people[0].fps)
                    }
                }
            }
            let flag=Int(d[b+18])*10000 + Int(d[b+20])*100 + Int(d[b+16]) + 2*Int(d[b+17]) + 4*Int(d[b+19]) + 8*Int(d[b+10])
            if flag != flags[i] {
                flags[i]=flag
                print("event",String(format:"%.3f",t),i,[18,20,16,17,19,10,21].map{Int(d[b+$0])})
            }
        }
        if t >= Double(args[2])! {
            stop=true
            print("duration",t,"ticks",ticks,"scans",a.desktop.scans,"cpu",Double(clock()-cpu)/Double(CLOCKS_PER_SEC),"modes",modes,"acts",rests,"seated",seats,"counts",Array(d[53...57]))
            if #available(macOS 15.0,*),let movie=movie as? Movie {movie.end()}else{DispatchQueue.main.async{NSApp.terminate(nil)}}
            return
        }
        if let platform {platform.run(self,t);return}
        if args.contains("--peer-order") {
            if last<0 && t>0.3 {last=0;verifyPartnerOrder()}
            return
        }
        if args.contains("--pull-down") {pullDown(t);return}
        if args.contains("--window-check") {windowCheck.run(self,t);return}
        if args.contains("--partner-panel") {partnerPanelCheck.run(self,t);return}
        if args.contains("--activity-menu") {
            if last != Int(t) {last=Int(t);checkActivityMenu(last)}
            return
        }
        if args.contains("--day-check") {
            if last != Int(t) {last=Int(t);checkDay(last)}
            return
        }
        if args.contains("--room-controls") {
            if last != Int(t) {last=Int(t);roomCheck.run(self,last)}
            return
        }
        if args.contains("--house-visit") {
            if last != Int(t) {last=Int(t);visitCheck.run(self,last)}
            return
        }
        if args.contains("--six-check") {
            if last != Int(t) {last=Int(t);checkSix(last)}
            return
        }
        if args.contains("--presence-check") {
            if last != Int(t) {last=Int(t);checkPresence(last)}
            return
        }
        if args.contains("--home-check") {homeFrame(t)}
        if args.contains("--home-switches") {selectionFrame(t);return}
        if args.contains("--profile") || args.contains("--drag") {drag(t)}
        if last==Int(t){return};last=Int(t)
        if args.contains("--checklist") {MainActor.assumeIsolated {checkChecklist(last)};return}
        print(last,"win",a.desktop.frontCount,a.hz,"xy mode pose ledge", [1,2,18,20,21,25,26,42,44,45,53,54,55,57].map{Int(d[$0])})
        if last==1 {print("frames",a.model.info.people.map{$0.loaded},a.model.info.motions.count,"drag",a.model.info.drag,"ids",a.desktop.inspector,lake.windowNumber)}
        if args.contains("--home-check") {checkHome(last)}
        else if args.contains("--home-edges") {checkHomeEdges(last)}
        else if args.contains("--home-layout") {checkHomeLayout(last)}
        else if args.contains("--tap-check") { checkTap(last) }
        else if args.contains("--landing") { checkLanding(last) }
        else if args.contains("--tempo-ui") {
            switch last {
            case 1: shot(a.panel.contentView!,"normal"); a.model.motionSpeed(6)
            case 2: a.model.select(1); print("slow",a.model.info.people.map{$0.fps})
            case 3: shot(a.panel.contentView!,"slow"); a.model.motionSpeed(12)
            case 4: shot(a.panel.contentView!,"fast"); a.model.samples(1)
            case 5: shot(a.panel.contentView!,"solo"); print("solo",a.model.pet.fps); a.model.samples(2)
            case 6: print("pair",a.model.info.people.map{$0.fps});a.model.motionSpeed(8)
            default:break
            }
        }else if args.contains("--tempo") {
            switch last {
            case 0: tempoStage("보통",nil)
            case 2: shot(a.panel.contentView!,"settings")
            case 4: a.conceal()
            case 22: tempoStage("느리게",6)
            case 41: tempoStage("빠르게",10)
            case 60: tempoStage("보통",8)
            case 63: lake.makeKeyAndOrderFront(nil)
            case 75: hills?.orderFrontRegardless()
            case 93: lake.orderOut(nil)
            case 102: hills?.orderOut(nil)
            default:break
            }
        }else if args.contains("--story") {
            switch last {
            case 0:a.conceal()
            case 21:lake.makeKeyAndOrderFront(nil)
            case 53:hills?.orderFrontRegardless()
            case 82:lake.orderOut(nil)
            case 102:hills?.orderOut(nil)
            default:break
            }
        }else if args.contains("--life") {
            switch last {
            case 1: shot(a.panel.contentView!,"settings")
            case 4: a.conceal()
            case 30: lifePhase(1)
            case 64: lifePhase(2);lake.makeKeyAndOrderFront(nil)
            default: break
            }
        }else if args.contains("--profile") {
            switch last{
            case 3: a.conceal();lake.makeKeyAndOrderFront(nil)
            case 5: measure(t,"start")
            case 21: measure(t,"active");a.desktop.qaIdle=61
            case 23: measure(t,"rest-transition")
            case 33: measure(t,"rest");a.model.all(false)
            case 35: measure(t,"stop-transition")
            case 41: measure(t,"stopped");a.desktop.qaIdle=0;a.model.all(true)
            case 42: print("resumed",d[0],d[24],d[57])
            default:break
            }
        }else if args.contains("--inspect"){
            switch last {
            case 1:shot(a.panel.contentView!,"walk");shot(a.layers[0].sprite,"bot");a.model.page=1
            case 3:shot(a.panel.contentView!,"motion")
            case 6:print("viewer",d[48],a.model.info.people.map{$0.loaded});a.model.page=0
            case 7:print("tasks",a.model.pet.rows.count);shot(a.panel.contentView!,"tasks");a.model.page=3
            case 8:shot(a.panel.contentView!,"account");a.model.samples(1)
            case 9:print("one",d[0],d[24]);a.model.samples(2)
            case 10:print("two",d[0],d[24]);a.conceal();lake.makeKeyAndOrderFront(nil)
            default: break
            }
        }else if last==4 {a.conceal();hills?.orderFrontRegardless();lake.makeKeyAndOrderFront(nil)}
    }
}
#endif
