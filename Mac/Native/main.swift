import AppKit
import SwiftUI
import QuartzCore

final class WalkApp:NSObject,NSApplicationDelegate,NSWindowDelegate,NSMenuDelegate {
    var engine:Runtime!
    var model:Studio!
    var panel:NSWindow!
    var item:NSStatusItem!
    private let focusMenu=NSMenu(title:"캐릭터")
    private(set) var notice:TrayNotice?
    var timer:Timer?
    var hz=0
    var desktop=Desktop()
    var layers=[Overlay]()
    private var partnerOrder=PartnerOrder()
    var data=[Double](repeating:0,count:WalkPacket.size)
    let quickTasks=TaskPanel()
    let home=PixelHome()
    private var homeDisplay=HomeDisplay()
    private var homeMonitors=[CGRect]()
    private var homeIDs=[UInt32]()
    private var homeScales=[CGFloat]()
    private var dragPlacement=RoomPlacement()
    private(set) var roomPlacement=RoomPlacement()
    private(set) var homeScreen=CGRect.zero
    #if QA
    private(set) var homeUpdates=0
    #endif
    var lastState=true
    var testing=false
    var isolated=false
    var busy=false
    var hot=false
    #if QA
    var test:Inspection?
    #endif
    private func sampleCount(_ args:[String])->Int {
        if args.contains("--six") || (testing && args.contains("--six-check")) {return WalkPacket.maxPets}
        if let i=args.firstIndex(of:"--count"),i+1<args.count,
           let n=Int(args[i+1]),(1...WalkPacket.maxPets).contains(n) {return n}
        return testing || args.contains("--pair") ? 2:1
    }
    private func ensureLayers() {
        // Allocate the familiar two panels initially. Grow through the
        // highest occupied lane, retaining holes when selections change.
        let highest=model.info.people.reduce(1){max($0,$1.lane)}
        while layers.count<=highest {
            let i=layers.count
            let o=Overlay(i)
            o.sprite.synthetic=desktop.synthetic
            desktop.ownIDs.insert(o.host.windowNumber)
            var pressOrigin:PressOrigin?
            o.sprite.onMouse={ [weak self,weak o] op,p in
                guard let self,let ticket=o?.ticket,ticket>0 else{return false}
                let now=CACurrentMediaTime()
                if op==31 {return self.openTasks(i,ticket,p,now)}
                if op==7 {
                    let origin=self.desktop.origin
                    self.desktop.update(self.engine,now,false,true,forPress:true)
                    guard origin==self.desktop.origin,self.canBeginInput(i,at:p) else{return false}
                    pressOrigin=origin
                }
                var packet=[Double(i),p.x,p.y,now,Double(ticket)]
                if op==8 && pressOrigin != PressOrigin.current {packet.append(0)}
                if op==9 {
                    self.desktop.update(self.engine,now,false,true,forPress:true)
                    let stable=pressOrigin != nil && pressOrigin==self.desktop.origin && pressOrigin==PressOrigin.current
                    packet.append(stable && self.roomPixel(at:p) ? 1:0)
                    packet.append(stable ? (self.canBeginInput(i,at:p,tap:true) ? 1:0):2)
                }
                return self.engine.send(op,packet)>0
            }
            layers.append(o)
        }
    }
    func applicationDidFinishLaunching(_ note:Notification) {
        #if QA
        testing=CommandLine.arguments.contains("--qa")
        #endif
        let args=CommandLine.arguments
        // A missing or malformed --count is still a sample launch. Never
        // fall through to the user's saved connection or update check.
        isolated=testing || ["--sample-check","--sample","--six","--count"].contains(where:args.contains)
        let samples=sampleCount(args)
        desktop.synthetic=testing || args.contains("--sample-check")
        WindowRules.shared.start(isolated:isolated)
        do {engine=try Runtime(test:isolated,samples:samples)} catch {
            if !testing {
                let a=NSAlert();a.messageText="산책을 준비하지 못했어요."
                a.informativeText="앱의 실행 파일과 Resources 폴더가 함께 있는지 확인해 주세요.";a.runModal()
            }
            NSLog("Startup failed: \(error)");NSApp.terminate(nil);return
        }
        model=Studio(engine,test:isolated)
        model.day.refresh={ [weak self] now in
            guard let self else{return nil}
            self.desktop.update(self.engine,now,false,true,forPress:true)
            return self.desktop
        }
        model.day.protect={ [weak self] token in self?.desktop.protectActivity(token) }
        model.onVisibility={ [weak self] show in if show{self?.show()}else{self?.hide()} }
        model.updater.restart={ [weak self] in self?.quit() }
        installMenu()
        panel=NSWindow(contentRect:NSRect(origin:.zero,size:ControlRoom.size),styleMask:[.titled,.closable,.miniaturizable],backing:.buffered,defer:false)
        panel.delegate=self;panel.isReleasedWhenClosed=false
        panel.title="메이플 파트너"
        panel.setContentSize(ControlRoom.size);panel.center()
        desktop.inspector=panel.windowNumber
        desktop.ownIDs.insert(quickTasks.windowNumber)
        desktop.ownIDs.insert(home.windowNumber)
        home.prepare(synthetic:desktop.synthetic)
        home.occupied={ [weak self] point in self?.overHome(point) ?? true }
        home.onMove={ [weak self] point,grip,original,finished in
            self?.moveHome(point,grip:grip,original:original,finished:finished)
        }
        ensureLayers()
        NotificationCenter.default.addObserver(self,selector:#selector(recheck),name:NSApplication.didChangeScreenParametersNotification,object:nil)
        if !desktop.synthetic {
            let workspace=NSWorkspace.shared.notificationCenter
            workspace.addObserver(self,selector:#selector(activated(_:)),name:NSWorkspace.didActivateApplicationNotification,object:nil)
            workspace.addObserver(self,selector:#selector(recheck),name:NSWorkspace.activeSpaceDidChangeNotification,object:nil)
        }
        NotificationCenter.default.addObserver(self,selector:#selector(power),name:ProcessInfo.thermalStateDidChangeNotification,object:nil)
        NotificationCenter.default.addObserver(self,selector:#selector(power),name:.NSProcessInfoPowerStateDidChange,object:nil)
        power()
        #if QA
        if testing {test=Inspection(self);test?.setup()}
        #endif
        if testing || !args.contains("--walk"){show()}
        if !isolated && model.reconnect {model.page=3;show();model.stored()}
        if !testing && args.contains("--sample-check"){
            DispatchQueue.main.asyncAfter(deadline:.now()+3){[self] in
                let start=CACurrentMediaTime(),c0=clock(),scans=desktop.scans
                DispatchQueue.main.asyncAfter(deadline:.now()+9){[self] in
                let dt=CACurrentMediaTime()-start
                let cpu=Double(clock()-c0)/Double(CLOCKS_PER_SEC)/dt*100
                var vm=task_vm_info_data_t()
                let words=MemoryLayout<task_vm_info_data_t>.stride/MemoryLayout<integer_t>.stride
                var size=mach_msg_type_number_t(words)
                let rc=withUnsafeMutablePointer(to:&vm){p in
                    p.withMemoryRebound(to:integer_t.self,capacity:words){
                        task_info(mach_task_self_,task_flavor_t(TASK_VM_INFO),$0,&size)
                    }
                }
                if rc==KERN_SUCCESS { print("footprintMiB",Double(vm.phys_footprint)/1048576) }
                print("duration",dt,"cpuPercent",cpu,"enumerations",desktop.scans-scans)
                let count=layers.filter{$0.host.isVisible && $0.sprite.texture != nil}.count
                let ok=count==samples && model.info.people.count==samples && data[57]==0 &&
                    model.info.people.allSatisfy{p in
                        p.sample && p.loaded>=7 && layers[p.lane].ticket==p.ticket &&
                        data[WalkPacket.body(p.lane)]>0 && data[WalkPacket.ticket(p.lane)]==Double(p.ticket)
                    }
                print("sample-check",ok ? "PASS":"FAIL","windows",count,"frames",model.info.people.map{$0.loaded},"errors",data[57],"scans",desktop.scans,"fps",hz)
                quit()
                }
            }
        }
        tick()
        model.updater.didStart()
        var checkVersion = !isolated
        #if QA
        if testing && args.contains("--badge-check") {checkVersion=true}
        #endif
        if checkVersion {engine.send(28,[],ControlRoom.version)}
    }
    @objc func power(){let p=ProcessInfo.processInfo;hot=p.isLowPowerModeEnabled || p.thermalState.rawValue>=ProcessInfo.ThermalState.serious.rawValue}
    @objc func recheck(){desktop.nextRead=0;homeMonitors=[]}
    @objc func activated(_ note:Notification) {
        desktop.nextRead=0
        guard let app=note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication,
              app.processIdentifier != getpid() else{return}
        desktop.activated(app.processIdentifier)
    }
    // A window can arrive between painting the sprite and the mouse-down.
    // Repeat the room's full cover check on the fresh scan, for either button.
    // A captured drag still owns its mouse-up even behind a protected window.
    private func canBeginInput(_ lane:Int,at point:CGPoint,tap:Bool=false)->Bool {
        guard desktop.hasInventory,desktop.origin != nil,desktop.origin==PressOrigin.current else{return false}
        let scene=desktop.clipScene,inside=WalkPacket.indoor(lane),k=WalkPacket.body(lane)
        var covers=scene.baseCover
        if data.indices.contains(inside),data[inside]==1 {
            covers+=homeCover(scene)
        } else if let popup=desktop.rising.cover {
            let riding=data[k+18]==1 && data[k+21]==Double(desktop.rising.id)
            if !riding {covers.append(popup)}
        }
        guard !covers.contains(where:{$0.contains(point)}) else{return false}
        let layer=layers[lane]
        return !tap || layer.sprite.exposed(in:layer.last,under:covers)
    }
    private func openTasks(_ lane:Int, _ ticket:Int, _ point:CGPoint, _ now:Double)->Bool {
        let origin=desktop.origin
        desktop.update(engine,now,false,true,forPress:true)
        guard origin==desktop.origin,canBeginInput(lane,at:point) else{return false}
        quickTasks.dismiss(respond:false)
        guard let pet=model.info.people.first(where:{$0.lane==lane && $0.ticket==ticket && $0.walking}),
              let screen=layers[lane].host.screen ?? NSScreen.main,
              engine.send(46,[Double(lane),point.x,point.y,now,Double(pet.ticket)])>0 else{return false}
        model.day.beginMenu(desktop)
        model.refresh()
        let actual=CGPoint(x:point.x,y:desktop.ceiling-point.y)
        let selected=NSScreen.screens.first(where:{$0.visibleFrame.contains(actual)}) ?? screen
        // Position the choices around the touched character. A ladder or
        // thought bubble can extend far beyond the character's body.
        func body(_ layer:Overlay)->CGRect {
            let ink=WalkPacket.ink(layer.lane)
            let rect=CGRect(x:data[ink],y:data[ink+1],width:data[ink+2],height:data[ink+3])
            return rect.isEmpty ? layer.host.frame:flip(rect,desktop.ceiling)
        }
        let others=layers.compactMap{ $0.lane != lane && $0.host.isVisible ? body($0):nil }
        quickTasks.present(pet,model,at:actual,near:body(layers[lane]),on:selected,
                           avoiding:others,blocked:desktop.menuCover,protectsFront:desktop.clipScene.foreground != nil)
        return quickTasks.isVisible
    }
    @objc func show(){
        guard let panel else{return}
        notice?.dismiss()
        if !(panel.contentView is NSHostingView<ControlRoom>) {
            panel.contentView=NSHostingView(rootView:ControlRoom(model:model))
            panel.setContentSize(ControlRoom.size)
        }
        NSApp.activate(ignoringOtherApps:true)
        if panel.isMiniaturized {panel.deminiaturize(nil)}
        panel.makeKeyAndOrderFront(nil);recheck()
    }
    @objc func hide(){
        guard panel.isVisible || panel.isMiniaturized else{return}
        let screen=panel.screen ?? NSScreen.main
        conceal()
        guard model.info.trayNotice,let screen else{return}
        if notice==nil {
            let popup=TrayNotice(synthetic:desktop.synthetic)
            popup.setEnabled={ [weak self] enabled in self?.setNotice(enabled) ?? false }
            desktop.ownIDs.insert(popup.windowNumber)
            notice=popup
        }
        notice?.present(on:screen)
    }
    @objc func toggleNotice(){
        notice?.dismiss()
        _=setNotice(!model.info.trayNotice)
    }
    private func setNotice(_ enabled:Bool)->Bool {
        engine.send(24,[enabled ? 1:0])
        model.refresh()
        return model.info.saved && model.info.trayNotice==enabled
    }
    func conceal(){
        model.cancel();panel.orderOut(nil);recheck()
        DispatchQueue.main.asyncAfter(deadline:.now()+1){ [weak self] in
            guard let self,!self.panel.isVisible,!self.panel.isMiniaturized else{return}
            self.panel.contentView=nil
        }
    }
    @objc func quit(){NSApp.terminate(nil)}
    func applicationShouldHandleReopen(_ sender:NSApplication,hasVisibleWindows flag:Bool)->Bool{show();return true}
    func windowShouldClose(_ sender:NSWindow)->Bool {
        guard sender===panel else{return true}
        hide();return false
    }
    @objc func controls(){model.page=2;show()}
    @objc func motions(){model.page=1;show()}
    @objc func progress(){model.page=0;show()}
    @objc func account(){model.page=3;show()}
    @objc func grab(){engine.send(14,[model.info.drag ? 0:1]);model.refresh()}
    @objc func resumeDay(){
        quickTasks.dismiss(respond:false)
        model.day.choose(.free)
    }
    @objc func one(_ sender:NSMenuItem){
        guard let i=model.info.people.firstIndex(where:{$0.ticket==sender.tag}) else{return}
        model.switchWalk(i,ticket:sender.tag)
        if !model.info.people.contains(where:{$0.walking}) {show()}
    }
    @objc private func choosePet(_ sender:NSMenuItem) {
        guard let i=model.info.people.firstIndex(where:{$0.ticket==sender.tag}) else{return}
        if let partner=quickTasks.partner,partner.person.ticket != sender.tag {
            quickTasks.dismiss(respond:false)
        }
        model.select(i,ticket:sender.tag)
        if !panel.isVisible || panel.isMiniaturized {show()}
    }
    private func refreshFocusMenu() {
        // Install actual app shortcuts. No global event monitor is needed.
        let people=model.info.people
        if focusMenu.numberOfItems != people.count ||
            !people.indices.allSatisfy({focusMenu.item(at:$0)?.tag==people[$0].ticket}) {
            focusMenu.removeAllItems()
            for (index,pet) in people.enumerated() {
                let item=focusMenu.addItem(withTitle:menuLabel(pet),action:#selector(choosePet(_:)),keyEquivalent:String(index+1))
                item.keyEquivalentModifierMask = .command
                item.target=self;item.tag=pet.ticket
            }
        }
        for (index,pet) in people.enumerated() {
            let state:NSControl.StateValue=pet.current ? .on:.off
            if let item=focusMenu.item(at:index),item.state != state {item.state=state}
        }
    }
    @objc func groupAction(){
        let all=model.info.people.allSatisfy{$0.walking}
        model.all(!all)
        if all {show()}
    }
    func menuNeedsUpdate(_ menu:NSMenu) {
        if menu===focusMenu {refreshFocusMenu();return}
        menu.removeAllItems()
        func add(_ t:String,_ s:Selector,_ key:String="")->NSMenuItem{
            let m=menu.addItem(withTitle:t,action:s,keyEquivalent:key);m.target=self;return m
        }
        _=add("내 캐릭터",#selector(progress))
        _=add("동작 보기",#selector(motions))
        _=add("설정",#selector(controls),",")
        if model.day.mode != .free {_=add("평소대로",#selector(resumeDay))}
        if let state=model.info.presence,state.available {
            _=add(state.active ? "플레이 캐릭터 지정됨 · 관리":"플레이 중인 캐릭터 지정",#selector(account))
        }
        add("클릭과 드래그",#selector(grab)).state=model.info.drag ? .on:.off
        menu.addItem(.separator())
        for p in model.info.people {
            add(menuLabel(p)+"  ·  "+p.walkCommand,#selector(one(_:))).tag=p.ticket
        }
        if model.info.people.count>1 {_=add(model.info.people.allSatisfy{$0.walking} ? "모두 중지":"함께 산책",#selector(groupAction))}
        menu.addItem(.separator())
        add("트레이 이동 알림",#selector(toggleNotice)).state=model.info.trayNotice ? .on:.off
        if panel.isVisible {_=add("트레이 모드",#selector(hide))}
        _=add("메이플 파트너 종료",#selector(quit),"q")
    }
    private func menuLabel(_ p:Pet)->String {
        guard !p.world.isEmpty,
              model.info.people.contains(where:{$0.name==p.name && $0.ticket != p.ticket}) else{return p.name}
        return p.name+" · "+p.world
    }
    func installMenu(){
        func actions()->NSMenu {
            let menu=NSMenu(title:"메이플 파트너")
            for (title,action,key) in [("설정 열기",#selector(controls),","),("트레이 모드",#selector(hide),"h"),("메이플 파트너 종료",#selector(quit),"q")] {
                if key=="q"{menu.addItem(.separator())}
                menu.addItem(withTitle:title,action:action,keyEquivalent:key).target=self
            }
            return menu
        }
        let main=NSMenu()
        main.addItem(withTitle:"메이플 파트너",action:nil,keyEquivalent:"").submenu=actions()
        let edit=NSMenu(title:"편집")
        for (n,s,k) in [("실행 취소","undo:","z"),("잘라내기","cut:","x"),("복사","copy:","c"),("붙여넣기","paste:","v"),("모두 선택","selectAll:","a")] {
            edit.addItem(withTitle:n,action:Selector(s),keyEquivalent:k)
        }
        main.addItem(NSMenuItem());main.items[1].submenu=edit
        focusMenu.delegate=self;refreshFocusMenu()
        main.addItem(NSMenuItem());main.items[2].submenu=focusMenu
        NSApp.mainMenu=main
        item=NSStatusBar.system.statusItem(withLength:NSStatusItem.squareLength)
        item.button?.toolTip="메이플 파트너"
        item.button?.image=NSImage(systemSymbolName:"leaf.fill",accessibilityDescription:"메이플 파트너")
        let quick=NSMenu();quick.delegate=self;item.menu=quick
    }
    func pace(_ fps:Int){
        if fps==hz{return}
        hz=fps;timer?.invalidate()
        let t=Timer(timeInterval:1/Double(hz),repeats:true){[weak self] _ in self?.tick()}
        t.tolerance=0.06/Double(hz);timer=t;RunLoop.main.add(t,forMode:.common)
    }
    func tick(){
        guard !busy else{return}
        busy=true;defer{busy=false}
        let now=CACurrentMediaTime()
        model.editing(model.page==0 && panel.isVisible && !panel.isMiniaturized)
        model.viewer(model.page==1 && panel.isVisible && !panel.isMiniaturized)
        let live=model.info.people.contains{$0.walking && $0.blocked != true}
        desktop.mousePosition=desktop.synthetic ? nil:NSEvent.mouseLocation
        desktop.ignoreCoverClick=home.dragging || layers.contains{$0.sprite.held}
        desktop.rising.feet(data)
        if live || lastState {desktop.update(engine,now,hz==10,!lastState);lastState=live}
        model.day.observe(desktop,now:now)
        home.flushDrag(now)
        // Use the last completed poses to agree on a single display before
        // any walker takes its next step into (or out of) the room.
        displayHome(live,now:now)
        data[0]=now
        guard engine.frame(&data) else{displayHome(false,now:now);pace(10);return}
        let changed=data[52] != model.lastRevision
        model.update(data)
        if changed {
            // An arriving pose can change the safe room position in this tick.
            if !homeScreen.isEmpty {displayHome(live,now:now)}
            ensureLayers();refreshFocusMenu()
        }
        if let pet=quickTasks.pet {
            let k=WalkPacket.body(pet.lane)
            if !model.info.drag || data[k]<=0 || data[WalkPacket.ticket(pet.lane)] != Double(pet.ticket) ||
                !model.info.people.contains(where:{$0.lane==pet.lane && $0.ticket==pet.ticket && $0.walking &&
                    (quickTasks.partner?.manual==true ? $0.partner?.manual==true && quickTasks.isKeyWindow : $0.menu)}) {
                quickTasks.dismiss(respond:false)
            } else {
                quickTasks.updateCover(desktop.menuCover,protectsFront:desktop.clipScene.foreground != nil)
                quickTasks.updatePointer(desktop.mousePosition)
                if quickTasks.partner != nil {
                    let i=WalkPacket.ink(pet.lane)
                    let ink=flip(CGRect(x:data[i],y:data[i+1],width:data[i+2],height:data[i+3]),desktop.ceiling)
                    quickTasks.protectPartner(ink,desktop:desktop)
                }
            }
        }
        let pt=desktop.mousePosition.map {CGPoint(x:$0.x,y:desktop.ceiling-$0.y)} ?? desktop.syntheticPointer
        var sleeping=false,any=false,seated=true
        var hands:Int32=0
        for o in layers {
            if o.sprite.held && !desktop.synthetic {o.sprite.checkCapture(now)}
            let k=WalkPacket.body(o.lane)
            if data[k]>0 {
                any=true
                if data[k+23]>0 {sleeping=true}
                if data[k+16]==0 || data[k+17]>0 || data[k+18] != 0 || data[k+22]>0 {seated=false}
            }
            o.update(data,engine,desktop.ceiling,pt,gameCover:desktop.gameCover,
                     scene:desktop.clipScene,popup:desktop.rising.cover,popupID:desktop.rising.id,
                     behindWithoutExit:WindowRules.shared.behindWithoutExit)
            data[WalkPacket.cover(o.lane)]=o.coverSignal
            if o.passingBehind,let controls=quickTasks.partner,controls.manual,
               controls.person.lane==o.lane,controls.person.ticket==o.ticket {
                quickTasks.dismiss(respond:false)
            }
            if data[WalkPacket.thought(o.lane)]==2 {hands |= 1 << o.lane}
        }
        // The last native clip can hide just one of two otherwise valid
        // signs. Keep both bodies, withdrawing only that pair's hand region.
        if hands != 0 {
            let missing=hands & ~max(0,engine.send(57))
            if missing != 0 {
                for o in layers where missing & (1 << o.lane) != 0 {
                    let view=o.sprite
                    guard let body=view.hitBody,body.minY>0 else {continue}
                    view.gameMask.append(CGRect(x:0,y:0,width:o.last.width,height:body.minY))
                    view.needsDisplay=true
                }
            }
        }
        partnerOrder.apply(layers,data)
        if !any && !homeScreen.isEmpty {displayHome(false,now:now)}
        home.updatePointer(pt)
        // Keep full cadence while any actor needs movement, reaction or drag.
        // A seated actor still blinks and must remain immediately grabbable.
        pace(home.dragging ? 40 : model.showViewer || data[56]>0 ? 30 : !live ? 4 : sleeping ? 10 : any && seated ? 20 : hot ? 25:40)
        #if QA
        test?.check(now)
        #endif
    }
    // The pet and its menu always take priority at a visible body pixel.
    private func overHome(_ p:CGPoint)->Bool {
        if quickTasks.isVisible && quickTasks.frame.contains(CGPoint(x:p.x,y:desktop.ceiling-p.y)) {return true}
        for o in layers {
            let s=o.sprite
            if s.held {return true}
            guard o.host.isVisible,o.last.contains(p),s.z>0,let image=s.texture else{continue}
            let local=CGPoint(x:p.x-o.last.minX,y:p.y-o.last.minY)
            guard s.hitBody?.contains(local)==true,!s.gameMask.contains(where:{$0.contains(local)}) else{continue}
            let x=Int(floor(150+(local.x-s.origin.x)/s.z)),y=Int(floor(200+(local.y-s.origin.y)/s.z))
            if image.opaque(x:s.right ? 299-x:x,y:y) {return true}
        }
        return false
    }
    private func updateHomeIDs(_ scene:GameClip.Scene) {
        guard scene.displays != homeMonitors else{return}
        homeMonitors=scene.displays
        if desktop.synthetic {
            homeIDs=scene.displays.indices.map{UInt32($0+1)}
            homeScales=scene.displays.map{_ in 1}
        } else {
            let screens=NSScreen.screens
            homeScales=[]
            homeIDs=scene.displays.map {frame in
                let screen=screens.first{flip($0.frame,desktop.ceiling)==frame}
                homeScales.append(screen?.backingScaleFactor ?? 1)
                return (screen?.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.uint32Value ?? 0
            }
        }
    }
    private func homeCover(_ scene:GameClip.Scene)->[CGRect] {
        var cover=scene.homeCover
        if let panel=desktop.rising.cover {cover.append(panel)}
        return cover
    }
    // A display or setting can change between the last paint and mouse-up.
    // Do not use a silhouette left at a previous size or position.
    private func roomPixel(at point:CGPoint)->Bool {
        let scene=desktop.clipScene,day=model.day
        guard desktop.hasInventory,day.homeVisible,home.visiblePixel(point),scene.displays==homeMonitors,
              let i=scene.work.firstIndex(of:homeScreen),scene.displays.indices.contains(i),
              scene.displays[i].contains(point),!homeCover(scene).contains(where:{$0.contains(point)}) else{return false}
        if let moved=day.homeAnchor?.index(in:scene.displays,ids:homeIDs),moved != i {return false}
        return engine.roomFrame(work:homeScreen,display:scene.displays[i],side:day.homeSide)==home.frame
    }
    private func moveHome(_ point:CGPoint,grip:CGPoint,original:HomeAnchor?,finished:Bool) {
        let day=model.day
        guard day.homeVisible,!homeScreen.isEmpty else{return}
        if finished {desktop.update(engine,CACurrentMediaTime(),false,true)}
        let scene=desktop.clipScene
        updateHomeIDs(scene)
        let cover=homeCover(scene)
        let index=scene.displays.firstIndex(where:{$0.contains(point)}) ?? scene.work.firstIndex(of:homeScreen)
        guard desktop.hasInventory,let i=index,scene.displays.indices.contains(i),scene.work.indices.contains(i),
              let room=dragPlacement.resolve(engine,work:scene.work[i],display:scene.displays[i],
                       side:day.homeSide,percent:model.info.homePercent),
              let target=HomeAnchor.move(point,grip:grip,size:room.size,in:scene.work[i],
                                        preserving:day.homeAnchor?.position),
              let shown=engine.roomFrame(work:scene.work[i],display:scene.displays[i],
                                         side:day.homeSide,proposal:target.point),
              home.canDrop(in:target.frame,cover:cover,scale:homeScales[i]),
              shown==target.frame || home.canDrop(in:shown,cover:cover,scale:homeScales[i]) else{
            // Keep the last reachable location. If a window also covered
            // that location just before release, fall back to the start.
            if finished && (!desktop.hasInventory || !home.canDrop(in:home.frame,cover:cover)) {
                day.placeHome(original)
            }
            return
        }
        day.placeHome(HomeAnchor(displayID:homeIDs[i],display:scene.displays[i],position:target.point))
    }
    private func displayHome(_ live:Bool,now:Double) {
        var next=CGRect.zero
        if live && model.day.homeVisible && desktop.hasInventory {
            let feet=model.info.people.compactMap { pet -> CGPoint? in
                let k=WalkPacket.body(pet.lane)
                guard pet.walking,pet.blocked != true,data[k]>0,
                      Double(pet.ticket)==data[WalkPacket.ticket(pet.lane)] else{return nil}
                return CGPoint(x:data[k+1],y:data[k+2]-1)
            }
            let scene=desktop.clipScene
            updateHomeIDs(scene)
            let site=model.day.homeAnchor
            let automatic=homeDisplay.choose(scene.work,feet:feet,now:now)
            let target=site?.index(in:scene.displays,ids:homeIDs)
            if !feet.isEmpty,let i=target ?? automatic.flatMap({scene.work.firstIndex(of:$0)}),
               scene.work.indices.contains(i),
               let room=roomPlacement.resolve(engine,work:scene.work[i],display:scene.displays.indices.contains(i) ?
                                               scene.displays[i]:.zero,side:model.day.homeSide,
                                               percent:model.info.homePercent,position:site?.position,
                                               revision:model.lastRevision) {
                if home.update(model.day,frame:room,ceiling:desktop.ceiling,cover:homeCover(scene)) {next=scene.work[i]}
            }
        } else {homeDisplay=HomeDisplay()}
        if next.isEmpty {home.hide()}
        guard next != homeScreen else{return}
        guard engine.send(50,[next.minX,next.minY,next.width,next.height])==1 else {
            home.hide()
            return
        }
        homeScreen=next
        #if QA
        homeUpdates+=1
        #endif
    }
    func applicationShouldTerminate(_ sender:NSApplication)->NSApplication.TerminateReply {
        model?.updater.finishBeforeQuit()==true ? .terminateLater : .terminateNow
    }
    func applicationWillTerminate(_ note:Notification){
        model?.updater.stop()
        timer?.invalidate();notice?.dismiss();quickTasks.dismiss(respond:false);home.hide()
        for o in layers{o.hide()}
        engine?.send(15)
    }
}
#if !QA
// A test invocation must never fall back to reconnecting a real account.
if CommandLine.arguments.dropFirst().contains("--qa") {
    FileHandle.standardError.write(Data("--qa 옵션은 시험용 빌드에서만 사용할 수 있습니다.\n".utf8))
    exit(64)
}
#endif
let app=NSApplication.shared
let delegate=WalkApp()
app.delegate=delegate
app.setActivationPolicy(.regular)
app.run()
