#if QA
import AppKit

// Two app-owned windows plus the inspector. Only the identity of the foreground
// application is simulated. AppKit supplies the order and the geometry.
final class ActiveWindowCheck {
    private var stage=0,next=0.0
    private var passed=true,landed=false,fell=false
    private var side=CGRect.zero,edge=CGRect.zero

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
        q.stop=true
        print("active-window verdict",passed)
        DispatchQueue.main.async {q.a.quit()}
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
            expect(onRear,"re-entry has no five-minute drag pause")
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
            finish(q)
        default:break
        }
    }
}
#endif
