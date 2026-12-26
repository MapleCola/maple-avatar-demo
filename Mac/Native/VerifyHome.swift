#if QA
import AppKit
import QuartzCore
import SwiftUI

// Runs in the isolated sample process. Inputs use AppKit window coordinates.
// The only fabricated result is the scheduler's *next response*, parsed by
// SchedulerParser. No pose, walk destination or animation frame is forced.
struct HomeProbe {
    var rows=[ProgressLine]()
    var sameTarget:Double?
    var peerAt:Double?
    var peerMoved=false
    var wink=false
    var smile=false
    var jumping=false
    var celebrations=0
    var lastCue=false
    var sawLook=false
    var failedMotion=false
    var selectionCount=0, selectionFails=0, sequence=0
    var sentAt=0.0
    var quickEnded=false
    var sentEscape=false
    var point:CGPoint?
    var y=0.0
}
extension Inspection {
    func expectHome(_ ok:Bool,_ condition:String){
        print(ok ? "HOME PASS":"HOME FAIL",condition)
    }
    private func title(_ s:String){
        let sky=wall.contentView as! Painted
        sky.legend=[s,"","","오프라인 샘플 두 명 · 모의 숙제 기록"]
        sky.needsDisplay=true
    }
    func pointForPet(_ lane:Int)->CGPoint?{
        let d=a.data, k=WalkPacket.body(lane)
        guard d[k]>0,d[k+3]>0,let tex=a.layers[lane].sprite.texture else{return nil}
        for y in [168,155,180,158,148,190,135,124,102,95] {
            for x in [150,142,158,136,164] where tex.opaque(x:x,y:y) {
                return CGPoint(x:d[k+1]+(Double(d[k+4]>0 ? 299-x:x)-149.5)*d[k+3],
                               y:d[k+2]+(Double(y)-199.5)*d[k+3])
            }
        }
        return nil
    }
    @discardableResult func rightPet(_ lane:Int)->Bool{
        guard let p=pointForPet(lane) else{return false}
        mouse(.rightMouseDown,p,lane:lane)
        return a.quickTasks.isVisible && a.quickTasks.pet?.lane==lane && a.quickTasks.showHomework()
    }
    private func escapeMenu(){
        if let event=NSEvent.keyEvent(with:.keyDown,location:.zero,modifierFlags:[],
            timestamp:CACurrentMediaTime(),windowNumber:a.quickTasks.windowNumber,context:nil,
            characters:"\u{1b}",charactersIgnoringModifiers:"\u{1b}",isARepeat:false,keyCode:53){
            NSApp.sendEvent(event)
        }
    }
    // Dispatch a complete click to the app's own window, never the system cursor.
    func clickView(_ window:NSWindow,_ x:CGFloat,_ y:CGFloat){
        guard let content=window.contentView else{return}
        let loc=content.convert(CGPoint(x:x,y:content.isFlipped ? y:content.bounds.height-y),to:nil)
        homeProbe.sequence+=1
        let serial=homeProbe.sequence, start=ProcessInfo.processInfo.systemUptime
        func event(_ type:NSEvent.EventType) -> NSEvent {
            NSEvent.mouseEvent(with:type,location:loc,modifierFlags:[],
                timestamp:start+(type == .leftMouseUp ? 0.056:0),
                windowNumber:window.windowNumber,context:nil,eventNumber:serial,clickCount:1,
                pressure:type == .leftMouseUp ? 0:1)!
        }
        // Enqueue a matched pair outside the render callback. A nested
        // sendEvent can lose the up event to AppKit's button tracking loop.
        let up=event(.leftMouseUp)
        let release=Timer(timeInterval:0.056,repeats:false){_ in NSApp.postEvent(up,atStart:true)}
        release.fireDate=Date(timeIntervalSinceNow:0.056)
        RunLoop.main.add(release,forMode:.common)
        NSApp.postEvent(event(.leftMouseDown),atStart:true)
    }
    func selectionFrame(_ t:Double){
        guard t>1,t-homeProbe.sentAt>=0.25,homeProbe.selectionCount<=48 else{return}
        let n=homeProbe.selectionCount
        if n>0 && (a.model.pet.lane != n%2 || !a.model.pet.current) {
            print("miss",n,a.model.focus,a.panel.isKeyWindow,a.panel.isVisible)
            homeProbe.selectionFails+=1
        }
        if n==48 {
            print("selector-switches",n,"misses",homeProbe.selectionFails)
            expectHome(homeProbe.selectionFails==0,"sidebar event loop")
        } else {
            clickView(a.panel,54,n%2==0 ? 324:287)
        }
        homeProbe.selectionCount+=1
        homeProbe.sentAt=t
    }
    func homeFrame(_ t:Double) {
        let d=a.data
        if (3.15..<6.95).contains(t),!a.quickTasks.isVisible,!homeProbe.quickEnded {
            homeProbe.quickEnded=true
            print("home early dismissal",String(format:"%.3f",t),"app active",NSApp.isActive,
                  "menu",a.model.info.people[1].menu,"visible",d[24]>0)
        }
        if (3.15..<6.95).contains(t),a.quickTasks.pet?.lane==1 {
            if let start=homeProbe.sameTarget {
                if abs(start-d[25])>0.1 {homeProbe.failedMotion=true}
            } else {homeProbe.sameTarget=d[25];homeProbe.peerAt=d[1]}
            if let x=homeProbe.peerAt,abs(d[1]-x)>3 {homeProbe.peerMoved=true}
        }
        if (7.05..<8.6).contains(t), d[77]==1 {homeProbe.sawLook=true}
        if (16.05..<22).contains(t){
            let gesture=d[77]==2
            if gesture && !homeProbe.lastCue {homeProbe.celebrations+=1}
            homeProbe.lastCue=gesture
            if gesture {
                if d[70]==1 {homeProbe.wink=true}
                if d[70]==2 {homeProbe.smile=true}
                if d[26]<homeProbe.y-4 {homeProbe.jumping=true}
                print("home-frame",String(format:"%.3f",t),"face",Int(d[70]),"y",Int(d[26]))
            }
        }
    }
    // --qa 12 --checklist verifies the real disclosures against the offline
    // scheduler. Capture only this window, never any part of the desktop.
    @MainActor func checkChecklist(_ second:Int) {
        guard let m=a.model,let content=a.panel.contentView,(1...11).contains(second) else{return}
        let names=["boss","daily","park","culvert","epic"]
        if second==1 {
            let files=Bundle.main.urls(forResourcesWithExtension:"png",subdirectory:"ChecklistIcons") ?? []
            expectHome(files.isEmpty,"no checklist artwork bundled")
            expectHome(m.pet.rows.flatMap{$0.items ?? []}.allSatisfy{$0.icon.isEmpty},
                       "offline sample offers no download IDs")
            expectHome(m.pet.sample && m.pet.rows.count==5,"offline scheduler connected")
        }
        if second==11 {
            expectHome(m.expanded==nil,"checklist closed")
            return
        }
        let index=(second-1)/2
        if second%2==1 {
            // An inactive test window can consume the first click to take focus.
            if !a.panel.isKeyWindow {a.panel.makeKeyAndOrderFront(nil)}
            content.layoutSubtreeIfNeeded()
            clickView(a.panel,504,253+45*CGFloat(index))
        } else {
            guard m.pet.rows.indices.contains(index) else{expectHome(false,"missing section");return}
            let row=m.pet.rows[index],tasks=row.items ?? []
            expectHome(m.expanded==index,"opened " + names[index])
            if tasks.isEmpty {
                expectHome(["none","old","unknown"].contains(row.tone) && !row.detail.isEmpty,
                           "explained unavailable " + names[index])
            } else {
                expectHome(tasks.allSatisfy{item in
                    !item.name.isEmpty && item.accessible.contains(item.status) &&
                    item.icon.isEmpty && item.iconSize==0
                },"accessible " + names[index])
            }
            shot(content,names[index])
            m.expanded=nil
        }
    }
    func checkHome(_ second:Int) {
        let m=a.model!,quick=a.quickTasks
        switch second {
        case 1:
            expectHome(m.pet.lane==0 && m.pet.rows.count==5 && m.portrait != nil && m.pet.loaded<113,"home and cached portrait, without opening the viewer")
            shot(a.panel.contentView!,"home")
        case 2:
            a.conceal()
            title("보라를 우클릭하면 보라의 숙제가 열려요")
        case 3:
            expectHome(rightPet(1),"right mouse down on violet")
        case 4:
            let b=m.info.people[1]
            expectHome(m.pet.lane==0 && b.menu && b.rows.count==5 && b.rows[1].tone=="pending" &&
                      b.rows.filter{$0.tone=="done"}.count==4,"A selected, B menu populated")
            homeProbe.rows=b.rows
            if let view=quick.contentView {shot(view,"quick")}
        case 6:
            expectHome(quick.isVisible && !homeProbe.quickEnded && homeProbe.sameTarget != nil &&
                !homeProbe.failedMotion && homeProbe.peerMoved,
                "only B stays put while A is moving")
        case 7:
            title("자세히 보기를 누르면 같은 캐릭터로 연결돼요")
            print("home detail target",quick.isVisible,quick.isKeyWindow,quick.contentView != nil)
            guard quick.isVisible,quick.pet?.lane==1,quick.contentView != nil else {
                // A click elsewhere can legitimately dismiss a nonactivating menu.
                // Report a failed precondition; never post follow-up input to a
                // closed window or count the dependent checks as having run.
                expectHome(false,"quick menu no longer present before detail click")
                stop=true
                if #available(macOS 15.0,*),let movie=movie as? Movie {movie.end()}
                else {DispatchQueue.main.async{self.a.quit()}}
                return
            }
            clickView(quick,286,245)
        case 8:
            expectHome(a.panel.isVisible && !quick.isVisible && m.pet.lane==1 &&
                m.pet.rows==homeProbe.rows && m.page==0,"B detail matches B quick view")
            if let v=a.panel.contentView {shot(v,"violet")}
        case 9:
            expectHome(homeProbe.sawLook,"one pending acknowledgement")
            clickView(a.panel,504,298)
        case 10:
            expectHome(m.expanded==1,"daily quest disclosure")
            if let v=a.panel.contentView {shot(v,"expanded")}
        case 12:
            title("캐릭터를 바꾸면 남은 목록도 달라져요")
            clickView(a.panel,54,287)
        case 13:
            expectHome(a.panel.isVisible && m.pet.lane==0 && m.pet.rows != homeProbe.rows && m.expanded==nil,
                "sidebar A is independent")
        case 14: clickView(a.panel,54,324)
        case 15:
            if let v=a.panel.contentView {shot(v,"reselected")}
            expectHome(m.pet.lane==1 && !m.pet.complete,"B still has the last daily task")
            title("마지막 일퀘를 마친 보라가 한 번 폴짝!")
        case 16:
            homeProbe.y=a.data[26]
            guard m.pet.lane==1 else{print("HOME FAIL no target for mock completion");return}
            expectHome(a.engine.send(34,[Double(m.pet.lane),Double(m.pet.ticket)])>0,"complete the pending mock item")
        case 17:
            expectHome(m.pet.lane==1 && m.pet.complete && m.pet.rows.allSatisfy{$0.tone=="done"},"all five completed")
            if let v=a.panel.contentView {shot(v,"complete")}
        case 19:
            title("같은 기록을 다시 읽어도 축하는 한 번만 해요")
            clickView(a.panel,764,205)
        case 21:
            print("home-verdict",homeProbe.celebrations,homeProbe.wink,homeProbe.smile,homeProbe.jumping)
            expectHome(homeProbe.celebrations==1 && homeProbe.wink && homeProbe.smile && homeProbe.jumping,
                "exactly one visible wink, hop and smile sequence")
            a.conceal()
        case 22:
            title("산책하다가도 다시 확인할 수 있어요")
            expectHome(rightPet(1),"reopen from the desktop")
        case 23:
            expectHome(quick.isVisible && m.info.people[1].complete,"completed snapshot retained")
            if let v=quick.contentView {shot(v,"again")}
        case 25:
            title("Esc로 닫으면 둘 다 산책을 이어가요")
            guard quick.isVisible,quick.pet?.lane==1 else {
                expectHome(false,"quick menu no longer present before Escape")
                return
            }
            homeProbe.sentEscape=true
            escapeMenu()
        case 26:
            expectHome(homeProbe.sentEscape && !quick.isVisible && !m.info.people.contains{$0.menu} && a.data[43]==0,
                "escape closes without replay")
        case 28: expectHome(a.data[0]>0 && a.data[24]>0 && a.data[57]==0,"both overlays remain healthy")
        default:break
        }
    }
    func checkHomeEdges(_ second:Int) {
        let m=a.model!
        switch second {
        case 0:
            let box=CGRect(x:0,y:0,width:1512,height:875)
            let selfFrame=CGRect(x:600,y:20,width:124,height:180)
            let peerFrame=CGRect(x:818,y:20,width:124,height:180)
            let alt=TaskPanel.placement(selfFrame,CGPoint(x:660,y:92),in:box,avoiding:peerFrame)
            expectHome(alt.maxX<selfFrame.minX && !alt.intersects(peerFrame),"menu chooses the side away from the other pet")
            for r in [CGRect(x:0,y:38,width:1512,height:875),CGRect(x:-870,y:-872,width:870,height:600),
                      CGRect(x:1290,y:-45,width:314,height:268),CGRect(x:12,y:1060,width:1024,height:768)] {
                let ok=[r.minX,r.maxX].allSatisfy{x in [r.minY,r.maxY].allSatisfy{y in
                    let p=CGPoint(x:x,y:y)
                    return r.contains(TaskPanel.placement(CGRect(x:x-50,y:y-88,width:100,height:90),p,in:r))
                }}
                expectHome(ok,"popup stays in \(r.width) × \(r.height) work area")
            }
        case 1:
            expectHome(rightPet(1),"edge setup B")
        case 2:
            clickView(a.panel,54,287)
        case 3:
            expectHome(!a.quickTasks.isVisible && !m.info.people[1].menu,"outside click releases B")
            a.grab()
            expectHome(!rightPet(1) && !m.info.drag,"click-through blocks menu")
            expectHome(m.pet.rows.count==5 && m.pet.refreshable,"home still available")
            a.grab()
        case 4:
            if let p=pointForPet(0) {
                mouse(.leftMouseDown,p)
                mouse(.leftMouseDragged,CGPoint(x:p.x-20,y:p.y-20))
                expectHome(a.layers[0].sprite.held,"real press and drag")
                mouse(.rightMouseDown,p)
                expectHome(!a.quickTasks.isVisible && !a.layers[0].sprite.held,"right down during drag cancels only")
            }
        case 5:
            expectHome(rightPet(1),"B menu before stop")
            m.switchWalk(1)
        case 6:
            expectHome(!a.quickTasks.isVisible && !m.info.people[1].menu && a.data[24]==0,"stopping B releases menu")
            m.switchWalk(1)
        case 7:
            expectHome(rightPet(1),"B menu before removing B")
            homeProbe.y=Double(m.info.people[1].ticket)
            m.samples(1)
        case 8:
            expectHome(!a.quickTasks.isVisible && m.info.people.count==1 && !m.pet.menu,"removing B releases menu")
            m.samples(2)
        case 9:
            expectHome(rightPet(1),"replacement B")
            expectHome(a.engine.send(33,[1,homeProbe.y])==0 && m.pet.lane==0,
                       "stale ticket cannot select replacement B")
            escapeMenu()
        case 10:expectHome(!a.quickTasks.isVisible && m.info.people.allSatisfy{!$0.menu} && a.data[57]==0,"clean teardown")
        default:break
        }
    }

    // Layout-only fixtures. Use a second, disconnected Swift presentation model
    // in the actual native window so its test state never reaches the engine.
    func checkHomeLayout(_ second:Int) {
        guard (1...6).contains(second) else{return}
        let labels=["offline","loading","error","older","details","account"]
        if let view=a.panel.contentView {
            let key=labels[second-1]
            expectHome(view.bounds.size==ControlRoom.size,"native size " + key)
            shot(view,key)
        }
        guard second<6 else{return}
        let m=Studio(a.engine,test:true), s=a.model.info
        let busy=second==1
        let failed=second==2
        let prior=second==3
        var rows=s.people[0].rows.map{ r in
            ProgressLine(title:r.title,label:busy || failed || prior ? "확인 불가":r.label,
                summary:busy ? "조회 중":failed ? "조회 실패":prior ? "이전 · " + r.summary:r.summary,
                detail:busy ? "숙제를 조회하고 있습니다.":failed ? "조회하지 못했습니다.":r.detail,
                tone:busy || failed ? "unknown":prior ? "old":r.tone)
        }
        if second==4 {
            rows[0]=ProgressLine(title:"주간 보스",label:"진행 중",summary:"등록 2/12 · 주간 7/12",
                detail:(1...14).map{"등록 보스 \($0) · 확인할 항목"}.joined(separator:"\n"),tone:"pending")
            m.expanded=0
        }
        let hero=Pet(name:"아주아주긴한글별명을가진테스트캐릭터",lane:0,loaded:busy ? 0:1,failed:0,
            sample:false,current:true,walking:false,loading:busy,problem:failed ? "캐릭터를 불러올 수 없습니다.":"",
            trait:2,speed:100,size:100,fps:8,high:true,walk:3,jump:3,climb:3,life:3,ticket:9,
            world:"테스트월드",job:"아주긴직업명이들어와도보이는지검사",level:290,menu:false,
            status:busy ? "갱신 중":failed ? "갱신 실패":prior ? "호출 한도 도달 · 최근 조회 12.24 18:52 KST":"최근 조회 12.24 18:52 KST",
            refreshing:busy,refreshable:second==4,complete:false,rows:rows)
        m.info=Snapshot(availableUpdate:nil,portrait:[],people:[hero,s.people[1]],range:s.range,bond:s.bond,
            drag:true,trayNotice:true,rememberNewKey:true,saved:true,busy:false,message:"",names:[],motions:s.motions,counts:s.counts)
        if !busy && !failed {m.portrait=a.model.portrait}
        if second==5 {m.page=3}
        let view=NSHostingView(rootView:ControlRoom(model:m))
        a.panel.contentView=view
        a.panel.setContentSize(ControlRoom.size)
    }
}
#endif
