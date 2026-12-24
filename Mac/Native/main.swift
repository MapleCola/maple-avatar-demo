import AppKit
import SwiftUI
import QuartzCore

final class WalkApp:NSObject,NSApplicationDelegate,NSWindowDelegate,NSMenuDelegate {
    var engine:Runtime!
    var model:Studio!
    var panel:NSWindow!
    var item:NSStatusItem!
    private(set) var notice:TrayNotice?
    var timer:Timer?
    var hz=0
    var desktop=Desktop()
    var layers=[Overlay]()
    var data=[Double](repeating:0,count:94)
    let quickTasks=TaskPanel()
    var lastState=true
    var testing=false
    var isolated=false
    var busy=false
    var hot=false
    #if QA
    var test:Inspection?
    #endif
    func applicationDidFinishLaunching(_ note:Notification) {
        #if QA
        testing=CommandLine.arguments.contains("--qa")
        #endif
        let args=CommandLine.arguments
        isolated=testing || args.contains("--sample-check") || args.contains("--sample")
        desktop.synthetic=testing || args.contains("--sample-check")
        WindowRules.shared.start(isolated:isolated)
        do {engine=try Runtime(test:isolated)} catch {
            if !testing {
                let a=NSAlert();a.messageText="산책을 준비하지 못했어요."
                a.informativeText="앱의 실행 파일과 Resources 폴더가 함께 있는지 확인해 주세요.";a.runModal()
            }
            NSLog("Startup failed: \(error)");NSApp.terminate(nil);return
        }
        model=Studio(engine,test:isolated)
        if !testing && isolated && !args.contains("--pair"){model.samples(1)}
        model.onVisibility={ [weak self] show in if show{self?.show()}else{self?.hide()} }
        model.updater.restart={ [weak self] in self?.quit() }
        installMenu()
        panel=NSWindow(contentRect:NSRect(origin:.zero,size:ControlRoom.size),styleMask:[.titled,.closable,.miniaturizable],backing:.buffered,defer:false)
        panel.delegate=self;panel.isReleasedWhenClosed=false
        panel.title="메이플 펫"
        panel.setContentSize(ControlRoom.size);panel.center()
        desktop.inspector=panel.windowNumber
        desktop.ownIDs.insert(quickTasks.windowNumber)
        for i in 0..<2 {
            let o=Overlay(i)
            o.sprite.synthetic=desktop.synthetic
            desktop.ownIDs.insert(o.host.windowNumber)
            o.sprite.onMouse={ [weak self] op,p in
                guard let self else{return false}
                let now=CACurrentMediaTime()
                if op==31 {return self.openTasks(i,p,now)}
                if op==9 {self.desktop.update(self.engine,now,false,true)}
                return self.engine.send(op,[Double(i),p.x,p.y,now])>0
            }
            layers.append(o)
        }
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
                let ok=count==model.info.people.count && data[57]==0 && model.info.people.allSatisfy{$0.sample && $0.loaded>=7}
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
    @objc func recheck(){desktop.nextRead=0}
    @objc func activated(_ note:Notification) {
        desktop.nextRead=0
        guard let app=note.userInfo?[NSWorkspace.applicationUserInfoKey] as? NSRunningApplication,
              app.processIdentifier != getpid() else{return}
        desktop.activated(app.processIdentifier)
    }
    private func openTasks(_ lane:Int, _ point:CGPoint, _ now:Double)->Bool {
        quickTasks.dismiss(respond:false)
        guard let pet=model.info.people.first(where:{$0.lane==lane && $0.walking}),
              let screen=layers[lane].host.screen ?? NSScreen.main,
              engine.send(31,[Double(lane),point.x,point.y,now,Double(pet.ticket)])>0 else{return false}
        model.refresh()
        let actual=CGPoint(x:point.x,y:desktop.ceiling-point.y)
        let selected=NSScreen.screens.first(where:{$0.visibleFrame.contains(actual)}) ?? screen
        let other=layers[1-lane].host
        quickTasks.present(pet,model,at:actual,near:layers[lane].host.frame,on:selected,
                           avoiding:other.isVisible ? other.frame : nil)
        return true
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
    @objc func one(_ sender:NSMenuItem){
        guard let i=model.info.people.firstIndex(where:{$0.ticket==sender.tag}) else{return}
        model.switchWalk(i)
        if !model.info.people.contains(where:{$0.walking}) {show()}
    }
    @objc func groupAction(){
        let all=model.info.people.allSatisfy{$0.walking}
        model.all(!all)
        if all {show()}
    }
    func menuNeedsUpdate(_ menu:NSMenu) {
        menu.removeAllItems()
        func add(_ t:String,_ s:Selector,_ key:String="")->NSMenuItem{
            let m=menu.addItem(withTitle:t,action:s,keyEquivalent:key);m.target=self;return m
        }
        _=add("내 캐릭터",#selector(progress))
        _=add("동작 보기",#selector(motions))
        _=add("설정",#selector(controls),",")
        if let state=model.info.presence,state.available {
            _=add(state.active ? "플레이 캐릭터 지정됨 · 관리":"플레이 중인 캐릭터 지정",#selector(account))
        }
        add("클릭과 드래그",#selector(grab)).state=model.info.drag ? .on:.off
        menu.addItem(.separator())
        for p in model.info.people {
            add(p.name+(p.walking ? "  ·  중지":"  ·  시작"),#selector(one(_:))).tag=p.ticket
        }
        if model.info.people.count>1 {_=add(model.info.people.allSatisfy{$0.walking} ? "모두 중지":"함께 산책",#selector(groupAction))}
        menu.addItem(.separator())
        add("트레이 이동 알림",#selector(toggleNotice)).state=model.info.trayNotice ? .on:.off
        if panel.isVisible {_=add("트레이 모드",#selector(hide))}
        _=add("메이플 펫 종료",#selector(quit),"q")
    }
    func installMenu(){
        func actions()->NSMenu {
            let menu=NSMenu()
            for (title,action,key) in [("설정 열기",#selector(controls),","),("트레이 모드",#selector(hide),"h"),("메이플 펫 종료",#selector(quit),"q")] {
                if key=="q"{menu.addItem(.separator())}
                menu.addItem(withTitle:title,action:action,keyEquivalent:key).target=self
            }
            return menu
        }
        let main=NSMenu()
        main.addItem(NSMenuItem());main.items[0].submenu=actions()
        let edit=NSMenu(title:"편집")
        for (n,s,k) in [("실행 취소","undo:","z"),("잘라내기","cut:","x"),("복사","copy:","c"),("붙여넣기","paste:","v"),("모두 선택","selectAll:","a")] {
            edit.addItem(withTitle:n,action:Selector(s),keyEquivalent:k)
        }
        main.addItem(NSMenuItem());main.items[1].submenu=edit;NSApp.mainMenu=main
        item=NSStatusBar.system.statusItem(withLength:NSStatusItem.squareLength)
        item.button?.toolTip="메이플 펫"
        item.button?.image=NSImage(systemSymbolName:"leaf.fill",accessibilityDescription:"메이플 펫")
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
        desktop.ignoreCoverClick=layers.contains{$0.sprite.held}
        desktop.rising.feet(data)
        if live || lastState {desktop.update(engine,now,hz==10,!lastState);lastState=live}
        data[0]=now
        guard engine.frame(&data) else{pace(10);return}
        model.update(data)
        if let pet=quickTasks.pet {
            let k=pet.lane*24
            if !model.info.drag || data[k]<=0 ||
                !model.info.people.contains(where:{$0.ticket==pet.ticket && $0.menu && $0.walking}) {
                quickTasks.dismiss(respond:false)
            }
        }
        let pt=desktop.mousePosition.map {CGPoint(x:$0.x,y:desktop.ceiling-$0.y)} ?? desktop.syntheticPointer
        for o in layers {
            if o.sprite.held && !desktop.synthetic {o.sprite.checkCapture(now)}
            o.update(data,engine,desktop.ceiling,pt,gameCover:desktop.gameCover,
                     scene:desktop.clipScene,popup:desktop.rising.cover,popupID:desktop.rising.id,
                     behindWithoutExit:WindowRules.shared.behindWithoutExit,
                     ticket:model.info.people.first(where:{$0.lane==o.lane})?.ticket)
            data[86+o.lane]=o.coverSignal
        }
        let sleeping=data[23]>0 || data[47]>0
        // Keep full cadence while any actor needs movement, reaction or drag.
        // A seated actor still blinks and must remain immediately grabbable.
        func quiet(_ k:Int)->Bool {
            data[k]==0 || (data[k+16]>0 && data[k+17]==0 && data[k+18]==0 && data[k+22]==0)
        }
        let seated=(data[0]>0 || data[24]>0) && quiet(0) && quiet(24)
        pace(model.showViewer || data[56]>0 ? 30 : !live ? 4 : sleeping ? 10 : seated ? 20 : hot ? 25:40)
        #if QA
        test?.check(now)
        #endif
    }
    func applicationShouldTerminate(_ sender:NSApplication)->NSApplication.TerminateReply {
        model?.updater.finishBeforeQuit()==true ? .terminateLater : .terminateNow
    }
    func applicationWillTerminate(_ note:Notification){
        model?.updater.stop()
        timer?.invalidate();notice?.dismiss();quickTasks.dismiss(respond:false)
        for o in layers{o.hide()}
        engine?.send(15)
    }
}
let app=NSApplication.shared
let delegate=WalkApp()
app.delegate=delegate
app.setActivationPolicy(.regular)
app.run()
