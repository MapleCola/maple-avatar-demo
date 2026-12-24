#if QA
import AppKit

// Same on-screen rectangle, two real AppKit windows. The transparent helper
// passes mouse input through. No frame or collision result is injected.
final class PlatformCheck {
    private var helper:NSWindow?
    private var origin:CGPoint?
    private var full=false,pass=false,solid=false,hidden=false
    private var held=0.0
    private var floor=0.0

    func setup(_ q:Inspection) {
        let a=q.a
        a.model.samples(1)
        a.model.edit {p in
            p.walk=0; p.jump=0; p.life=0; p.climb=0; p.size=100
        }
        let clear=NSWindow(contentRect:q.lake.frame,styleMask:.borderless,backing:.buffered,defer:false)
        clear.backgroundColor = .clear
        clear.isOpaque=false
        clear.ignoresMouseEvents=true
        clear.isReleasedWhenClosed=false
        clear.hasShadow=false
        clear.animationBehavior = .none
        helper=clear
        // The main panel is presented immediately after Inspection.setup.
        DispatchQueue.main.async {
            a.conceal()
            q.wall.setFrame(NSScreen.screens[0].visibleFrame,display:true)
            // A titled normal window may automatically come to the front
            // when the control panel resigns. Use AppKit's native child order
            // to *keep* the full-size window above it for the whole first drop.
            q.lake.orderFrontRegardless()
            q.lake.addChildWindow(q.wall,ordered:.above)
            q.wall.addChildWindow(clear,ordered:.above)
            q.wall.orderFrontRegardless()
            clear.orderFrontRegardless()
            a.desktop.nextRead=0
        }
        // Let the actual work-area-sized QA backdrop exercise full cover.
        a.desktop.wall=0
        let backdrop=q.wall.windowNumber,window=q.lake.windowNumber,ghost=clear.windowNumber
        a.desktop.traceWindow={[weak self] id,_,_,role in
            guard let self else{return}
            if id==backdrop && role=="full" {self.full=true}
            if id==ghost && role=="pass-through" {self.pass=true}
            if id==window && role=="support" {
                if self.helper?.isVisible==true {self.hidden=true}
                else {self.solid=true}
            }
        }
        title(q,"투명한 보조 창은 밟지 않아요")
    }

    private func title(_ q:Inspection,_ text:String) {
        let sky=q.wall.contentView as! Painted
        sky.legend=[text,"","","오프라인 샘플 · 같은 위치에 놓은 두 창"]
        sky.needsDisplay=true
    }

    func run(_ q:Inspection,_ t:Double) {
        let a=q.a, d=a.data
        let r=flip(q.lake.frame,topY())
        // Both drops use exactly the same mouse and foot destination.
        let center=CGPoint(x:d[1],y:d[2]-32*d[3])
        let target=CGPoint(x:r.midX,y:r.minY-32*d[3]+22)
        func hold(_ start:Double) {
            if t<start || t>start+1.70 {return}
            if origin==nil && t<start+0.15 {
                origin=center
                q.mouse(.leftMouseDown,center)
                q.expectHome(a.layers[0].sprite.held,"drag started")
            }
            guard let p=origin else{return}
            if t<start+1.46 {
                let f=0.5-0.5*cos(min(1,(t-start)/1.2)*Double.pi)
                q.mouse(.leftMouseDragged,CGPoint(x:p.x+(target.x-p.x)*f,y:p.y+(target.y-p.y)*f))
            }else{
                q.mouse(.leftMouseUp,target)
                origin=nil
            }
        }
        hold(1.9)
        hold(7.4)
        if q.last==Int(t){return}
        q.last=Int(t)
        print("ledge-check",q.last,d[1],d[2],Int(d[18]),Int(d[21]),a.quickTasks.isVisible)
        switch q.last {
        case 0:
            q.wall.setFrame(NSScreen.screens[0].visibleFrame,display:true)
            a.desktop.nextRead=0
            full=false;pass=false;hidden=false
        case 1: floor=d[2]
        case 5:
            print("roles full/pass/hidden behind seen",full,pass,hidden)
            q.expectHome(full && !hidden,"full cover hides the lower window")
            q.expectHome(pass,"helper has no edge")
            q.expectHome(d[21]==0 && abs(d[2]-floor)<=1 && d[0]>0,"drop through invisible helper to floor")
        case 6:
            if let helper {q.wall.removeChildWindow(helper);helper.orderOut(nil)}
            q.lake.removeChildWindow(q.wall)
            q.lake.makeKeyAndOrderFront(nil)
            title(q,"같은 자리에 창이 보이면 발을 디뎌요")
        case 10:
            q.expectHome(solid && Int(d[21])==q.lake.windowNumber && abs(d[2]-r.minY)<=1,
                "drop on visible window at identical coordinates")
            a.model.edit { $0.walk=4 }
        case 11:
            title(q,"우클릭하면 창 위에서도 잠깐 기다려요")
            q.expectHome(q.rightPet(0),"quick view on the ledge")
            held=d[1]
        case 13:
            q.expectHome(a.quickTasks.isVisible && d[1]==held && Int(d[21])==q.lake.windowNumber,
                "stationary while checking the list")
        case 14:
            title(q,"창이 사라지면 메뉴를 닫고 바닥으로 내려와요")
            q.lake.orderOut(nil)
        case 16:
            q.expectHome(!a.quickTasks.isVisible && !a.model.pet.menu && d[21]==0 &&
                abs(d[2]-floor)<=1 && d[0]>0 && d[57]==0,"support removal dismisses the menu and lands safely")
            a.desktop.traceWindow=nil
        default:break
        }
    }
}
#endif
