#if QA
import AppKit

// --qa 28 --pointer-play --count 1 <scratch-prefix>
// --qa 12 --pointer-play --pointer-work --count 1 <scratch-prefix>
// Move an artificial point inside the isolated scene only. Never move
// the desktop cursor or post an event. The walker's decisions are read-only.
final class PointerPlayCheck {
    private enum Phase:Int {case free,look,flinch,notice,approach,reach,gather,air,finish}
    private enum Stage {case load,working,released,high,parked,low,covered,wait,pass,returning}
    private var stage=Stage.load,phase=Phase.free
    private var since=0.0,claimed=0.0,attempts=0,up=false,walked=false,started=false
    private var ground=0.0,origin=0.0,raisedFrames=0,coveredFrames=0
    private var initialPass=false
    private var workFrames=0
    private let marker=Marker(frame:CGRect(x:0,y:0,width:34,height:40))
    private var markerPanel:NSPanel?

    private final class Marker:NSView {
        override var isFlipped:Bool {true}
        override func hitTest(_ p:NSPoint)->NSView? {nil}
        override func draw(_ dirtyRect:NSRect) {
            let arrow=NSBezierPath()
            arrow.move(to:CGPoint(x:3,y:3))
            for p in [(3,29),(10,23),(15,34),(21,31),(16,21),(25,21)] {
                arrow.line(to:CGPoint(x:p.0,y:p.1))
            }
            arrow.close();arrow.lineWidth=2;arrow.lineJoinStyle = .round
            NSColor.white.setFill();arrow.fill()
            NSColor(srgbRed:0.09,green:0.20,blue:0.27,alpha:1).setStroke();arrow.stroke()
        }
    }

    private func title(_ q:Inspection,_ text:String) {
        guard let sky=q.wall.contentView as? Painted else{return}
        sky.legend=[text,"","","오프라인 샘플   ·   앱 안의 모의 포인터"]
        sky.needsDisplay=true
    }
    private func move(_ q:Inspection,_ point:CGPoint?) {
        q.a.desktop.syntheticPointer=point ?? CGPoint(x:-100000,y:-100000)
        guard let panel=markerPanel else{return}
        guard let point else{panel.orderOut(nil);return}
        let frame=CGRect(x:point.x-3,y:point.y-3,width:34,height:40)
        panel.setFrame(flip(frame,q.a.desktop.ceiling),display:true)
        if !panel.isVisible {panel.orderFrontRegardless()}
    }
    private func isolated(_ a:WalkApp)->Bool {
        a.testing && a.isolated && a.desktop.synthetic && !WindowRules.shared.persists &&
        a.model.test && a.model.info.people.count==1 && a.model.info.people[0].sample
    }
    func setup(_ q:Inspection) {
        let a=q.a
        guard isolated(a) else{return}
        // Show the simulated pointer above the sprite, just like a real
        // cursor. An ear or a large hat must not cover the point of aim.
        let panel=NSPanel(contentRect:marker.bounds,styleMask:[.borderless,.nonactivatingPanel],
                          backing:.buffered,defer:false)
        panel.isReleasedWhenClosed=false
        panel.ignoresMouseEvents=true
        panel.hasShadow=false;panel.backgroundColor = .clear;panel.isOpaque=false
        panel.level=NSWindow.Level(rawValue:NSWindow.Level.floating.rawValue+1)
        panel.animationBehavior = .none
        panel.contentView=marker
        a.desktop.ownIDs.insert(panel.windowNumber)
        markerPanel=panel
        move(q,nil)
        title(q,"모의 포인터로 산책을 살펴봐요")
        a.model.day.setHome(side:1,visible:false)
        a.model.edit {p in p.walk=3;p.speed=100;p.size=100;p.jump=1;p.life=1;p.climb=0}
        DispatchQueue.main.async {a.conceal()}
    }
    private func finish(_ q:Inspection,_ issue:String?=nil) {
        q.stop=true
        markerPanel?.orderOut(nil)
        if q.args.contains("--pointer-work") {
            q.a.desktop.qaWorkCode=nil
            q.a.desktop.qaFrontOwner=nil
            q.a.desktop.qaIdle=0
            print("pointer-work verdict",issue==nil,"synthetic writing window")
        }
        if let issue {print("pointer-play FAIL",issue,stage,phase)}
        print("pointer-play verdict",issue==nil,"synthetic pointer","jumps",attempts,
              "visible air frames",raisedFrames,"blocked frames",coveredFrames)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async{q.a.quit()}}
    }
    func run(_ q:Inspection,_ t:Double,_ now:Double) {
        let a=q.a,d=a.data
        guard isolated(a) else{finish(q,"requires isolated --count 1 sample");return}
        guard t<(Double(q.args[2]) ?? 28)-0.15 else{finish(q,"timeout");return}
        guard d[57]==0 else{finish(q,"engine error");return}
        guard let work=a.desktop.work.first,d[0]>0,a.layers[0].host.isVisible else{return}
        let result=Int(a.engine.send(59))
        guard result>=0,let current=Phase(rawValue:result & 15) else{finish(q,"unavailable state");return}
        let open=(result & 16) != 0
        let ready=d[18]==0 && d[21]==0 && d[22]==0 && d[23]==0 && d[20]<0
        let u=d[3]*0.5
        let elapsed=t-since
        func go(_ next:Stage) {stage=next;since=t}
        func aim(_ height:Double) {
            let span=145*u
            var direction=d[4]>0 ? 1.0 : -1.0
            if d[1]+span*direction<=work.minX+10 || d[1]+span*direction>=work.maxX-10 {direction *= -1}
            move(q,CGPoint(x:d[1]+direction*span,y:work.maxY-height*u))
            origin=d[1];ground=work.maxY
        }
        if phase != current {
            print("pointer-play",String(format:"%.2f",t),stage,current)
            phase=current
        }
        switch stage {
        case .load:
            guard t>0.45,ready,a.desktop.hasInventory else{return}
            if q.args.contains("--pointer-work") {
                // Keep the whole protected window beyond the walker's path.
                // A window overhead can veto the visit before work is considered.
                let right=d[4]>0
                let point=CGPoint(x:d[1]+(right ? 198 : -198)*u,y:work.maxY-65*u)
                let left=right ? point.x+88 : point.x-88-360
                let box=CGRect(x:left,y:point.y-180,width:360,height:180)
                guard work.contains(box) else{return}
                title(q,"글을 쓰는 동안엔 기다려요")
                ground=work.maxY
                move(q,point)
                q.lake.setFrame(flip(box,a.desktop.ceiling),display:true)
                q.lake.orderFrontRegardless()
                a.desktop.qaIdle=0
                a.desktop.qaFrontOwner=getpid()
                a.desktop.qaWorkCode=1
                go(.working);return
            }
            title(q,"손이 닿지 않으면 몇 번 뛸까요?")
            aim(158);go(.high)
        case .working:
            guard phase == .free else{finish(q,"visit during input");return}
            guard elapsed>0.4 else{return}
            guard open,result & 64 != 0 else{finish(q,"missing writing window or point");return}
            if result & 32 != 0 {workFrames+=1}
            guard elapsed>0.85 else{return}
            guard workFrames>=3 else{finish(q,"point not noticed during input");return}
            print("pointer-work PASS deferred while writing",workFrames,"observed frames")
            title(q,"입력이 멈추면 같은 포인터에 다가가요")
            a.desktop.qaIdle=1
            go(.released)
        case .released:
            guard open,result & 96 == 96 else{finish(q,"lost writing window, point or cue");return}
            if phase == .notice {started=true}
            if phase == .reach {
                guard started,abs(d[1]-a.desktop.syntheticPointer.x)<55*u,abs(d[2]-ground)<1.1
                else{finish(q,"release missed its target");return}
                print("pointer-work PASS same point after input stopped")
                finish(q)
            }
        case .high:
            guard open else{finish(q,"open point missing");return}
            if phase == .notice && !started {claimed=now;started=true;origin=d[1]}
            if phase == .approach && abs(d[1]-origin)>2 {walked=true}
            if phase == .air || phase == .gather {
                guard d[65]==0,d[WalkPacket.thought(0)]==0 else{finish(q,"expression changed before landing");return}
                let lifted=d[2]<ground-2
                if lifted && !up {attempts+=1}
                if lifted {raisedFrames+=1}
                up=lifted
            }
            if phase == .finish {
                guard started,walked,(2...3).contains(attempts),raisedFrames>=8,abs(d[2]-ground)<1.1
                else {finish(q,"feet or approach did not match the series");return}
                print("pointer-play PASS approach, original face, landings",attempts)
                title(q,"가만히 두면 더 이상 쫓지 않아요")
                go(.parked)
            }
        case .parked:
            guard phase == .free || phase == .finish else{finish(q,"repeated stationary response");return}
            guard elapsed>3.1,now-claimed>5.25,ready else{return}
            print("pointer-play PASS no repeated approach")
            move(q,nil);started=false;go(.low)
        case .low:
            if !started && elapsed<0.2 {return}
            if !started {
                guard ready else{return}
                title(q,"손 높이에서 다시 만나 봐요")
                aim(65);started=true;claimed=now;return
            }
            if phase == .reach {
                guard open,abs(d[1]-a.desktop.syntheticPointer.x)<55*u,abs(d[2]-ground)<1.1
                else{finish(q,"reach missed its target");return}
                print("pointer-play PASS nearby reach")
                go(.covered);started=false
            }
        case .covered:
            if !started {
                guard phase == .free else{return}
                let box=CGRect(x:work.midX-160,y:work.minY+110,width:320,height:160)
                q.lake.setFrame(flip(box,a.desktop.ceiling),display:true)
                q.lake.orderFrontRegardless()
                a.desktop.qaGameWindows=[q.lake.windowNumber]
                move(q,CGPoint(x:box.midX,y:box.midY))
                title(q,"게임 창 위의 포인터는 전달하지 않아요")
                started=true;since=t;return
            }
            guard !open,phase == .free,a.desktop.gameCover.contains(where:{$0.contains(a.desktop.syntheticPointer)})
            else{finish(q,"mock game did not shield the point");return}
            coveredFrames+=1
            if elapsed>1 {
                print("pointer-play PASS no pointer in mock game")
                q.lake.orderOut(nil);a.desktop.qaGameWindows=[]
                move(q,nil);go(.wait)
            }
        case .wait:
            guard now-claimed>6.1,elapsed>0.3,ready else{return}
            title(q,"빠르게 스치면 잠깐 움찔해요")
            initialPass=false;go(.pass)
        case .pass:
            let right=d[4]>0
            let side=(right != initialPass) ? -1.0:1.0
            if phase == .flinch {
                guard open,d[19]==1 else{finish(q,"invisible flinch");return}
                print("pointer-play PASS fast pass")
                go(.returning);return
            }
            if elapsed>0.42 {finish(q,"no response to a fast pass");return}
            let x=min(work.maxX-6,max(work.minX+6,d[1]+side*100*u))
            move(q,CGPoint(x:x,y:ground-66*u))
            initialPass.toggle()
        case .returning:
            if phase == .free && elapsed>0.9 {finish(q)}
        }
    }
}
#endif
