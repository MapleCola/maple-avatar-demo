#if QA
import AppKit

// A maximized backdrop may end enumeration early. After lowering its top,
// the backdrop and the lake may both be candidates, but the lake is hidden.
private struct CoverCheck {
    enum Layer {case helper,wall,lake}
    var layers=[(Layer,CGRect,String)]()
    var scan:Int
    var samples=0,full=0,ordinary=0
    var intact=true
    var transparent=true
    var landed=false

    mutating func observe(_ number:Int,_ work:CGRect?,_ lake:CGRect,_ onLake:Bool) {
        landed = landed || onLake
        guard number != scan else{return}
        defer {layers.removeAll(keepingCapacity:true);scan=number;samples+=1}
        let pass=layers.first?.0 == .helper && layers.first?.2=="pass-through"
        transparent = transparent && pass
        guard number==scan+1,let work,pass,layers.count==2 || layers.count==3,
              layers[0].1==lake,layers[1].0 == .wall,layers[1].1.contains(lake),
              layers.count==2 || layers[2].0 == .lake && layers[2].1==lake
        else {intact=false;return}
        let wall=layers[1].1
        if layers[1].2=="full" && wall.contains(work) && ordinary==0 {
            full+=1
        } else if layers[1].2=="support" && layers.count==3 &&
                  wall.minY>work.minY+8 && wall.maxY>=work.maxY &&
                  wall.minX<=work.minX && wall.maxX>=work.maxX {
            ordinary+=1
        } else {intact=false}
    }
}

// Same on-screen rectangle, two real AppKit windows. The transparent helper
// passes mouse input through. No frame or collision result is injected.
final class PlatformCheck {
    private var helper:NSWindow?
    private var origin:CGPoint?
    private var cover:CoverCheck?
    private var solid=false
    private var firstFrame=CGRect.null
    private var probe:CGPoint?
    private var phase=0
    private var held=0.0
    private var floor=0.0

    func setup(_ q:Inspection) {
        let a=q.a
        a.model.samples(1)
        a.model.edit {p in
            p.walk=0; p.jump=0; p.life=0; p.climb=0; p.size=100
        }
        // When the lake comes forward after drop one, leave the walker on
        // the floor clear of its lower edge for the second direct grab.
        let lift=min(160,(NSScreen.screens[0].visibleFrame.height*0.2).rounded())
        q.lake.setFrameOrigin(CGPoint(x:q.lake.frame.minX,y:q.lake.frame.minY+lift))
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
            // The Dock can resize visibleFrame after activation. Start with
            // the whole display covered without touching the next display.
            q.wall.setFrame(NSScreen.screens[0].frame,display:true)
            // A titled normal window may automatically come to the front
            // when the control panel resigns. Use AppKit's native child order
            // to keep the backdrop above it for the whole first drop.
            q.lake.orderFrontRegardless()
            q.lake.addChildWindow(q.wall,ordered:.above)
            q.wall.addChildWindow(clear,ordered:.above)
            q.wall.orderFrontRegardless()
            clear.orderFrontRegardless()
            self.firstFrame=flip(q.lake.frame,topY())
            self.cover=CoverCheck(scan:a.desktop.scans)
            a.desktop.nextRead=0
        }
        // Let the actual QA backdrop exercise full cover.
        a.desktop.wall=0
        let backdrop=q.wall.windowNumber,window=q.lake.windowNumber,ghost=clear.windowNumber
        a.desktop.traceWindow={[weak self] id,_,rect,role in
            guard let self else{return}
            if id==ghost {self.cover?.layers.append((.helper,rect,role))}
            if id==backdrop {self.cover?.layers.append((.wall,rect,role))}
            if id==window {
                self.cover?.layers.append((.lake,rect,role))
                if self.helper?.isVisible != true && role=="support" {self.solid=true}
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
        let rules=WindowRules.shared
        let isolated=a.testing && a.isolated && a.desktop.synthetic && !rules.persists && a.model.pet.sample
        // Probe the same opaque body pixel with the real drawing and input mask.
        func passesThrough(_ point:CGPoint)->Bool {
            let o=a.layers[0]
            q.mouse(.leftMouseDown,point)
            let through=o.passingBehind && !o.sprite.gameMask.isEmpty && !o.accepting &&
                o.host.ignoresMouseEvents && !o.sprite.held
            q.mouse(.leftMouseUp,point)
            return through
        }
        if let probe,phase==0,t>=1.2 {
            let through=passesThrough(probe)
            q.expectHome(isolated && center==probe && rules.behindWithoutExit &&
                         (cover?.full ?? 0)>0 && through,"full cover passes input through before the switch")
            if isolated {rules.setBehindWithoutExit(false)}
            phase=1
        } else if let probe,phase==1,t>=1.55 {
            let through=passesThrough(probe)
            q.expectHome(isolated && center==probe && !rules.behindWithoutExit && through,
                         "maximized cover still passes input through with switch off")
            // Lower only the top of the same wall. Leave the floor blocked
            // from side to side and the entire lake behind the wall.
            if isolated {
                rules.setBehindWithoutExit(true)
                var frame=q.wall.frame
                frame.size.height-=min(frame.height*0.20,(frame.maxY-q.lake.frame.maxY)*0.5).rounded()
                q.wall.setFrame(frame,display:true)
                helper?.setFrame(q.lake.frame,display:true)
                a.desktop.nextRead=0
            }
            phase=2
        } else if let probe,phase==2,t>=1.95 {
            let through=passesThrough(probe)
            q.expectHome(isolated && center==probe && rules.behindWithoutExit &&
                         (cover?.ordinary ?? 0)>0 && through,"ordinary no-exit cover passes input through with switch on")
            if isolated {rules.setBehindWithoutExit(false)}
            phase=3
        }
        func hold(_ start:Double) {
            if t<start || t>start+1.70 {return}
            if origin==nil && t<start+0.15 {
                if cover != nil {
                    let o=a.layers[0]
                    q.expectHome(phase==3 && !rules.behindWithoutExit && center==probe &&
                        !o.passingBehind && o.accepting && !o.host.ignoresMouseEvents,
                        "switch restores input at the same body point")
                }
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
        // Mouse-up forces an additional scan during the same render tick.
        // Keep its layer order separate and test the actual support every tick.
        func observeCover() {
            cover?.observe(a.desktop.scans,a.desktop.work.first,r,Int(d[21])==q.lake.windowNumber)
        }
        observeCover()
        hold(2.35)
        observeCover()
        hold(7.4)
        if q.last==Int(t){return}
        q.last=Int(t)
        print("ledge-check",q.last,d[1],d[2],Int(d[18]),Int(d[21]),a.quickTasks.isVisible)
        switch q.last {
        case 1:
            floor=d[2]
            probe=center
            a.desktop.syntheticPointer=center
        case 5:
            let checked=(cover?.full ?? 0)>0 && (cover?.ordinary ?? 0)>0
            print("platform cover scans",cover?.samples ?? 0,"intact",cover?.intact==true,"on lake",cover?.landed==true)
            print("platform scans maximized",cover?.full ?? 0,"ordinary",cover?.ordinary ?? 0)
            q.expectHome(checked && cover?.intact==true && cover?.landed==false,"full cover hides the lower window")
            q.expectHome(checked && cover?.transparent==true,"helper has no edge")
            q.expectHome(d[21]==0 && abs(d[2]-floor)<=1 && d[0]>0,"drop through invisible helper to floor")
            cover=nil
        case 6:
            if let helper {q.wall.removeChildWindow(helper);helper.orderOut(nil)}
            q.lake.removeChildWindow(q.wall)
            q.lake.makeKeyAndOrderFront(nil)
            title(q,"같은 자리에 창이 보이면 발을 디뎌요")
        case 10:
            q.expectHome(solid && r==firstFrame && Int(d[21])==q.lake.windowNumber && abs(d[2]-r.minY)<=1,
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
            if isolated && phase != 0 {rules.setBehindWithoutExit(true)}
        default:break
        }
    }
}
#endif
