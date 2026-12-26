#if QA
import AppKit
import QuartzCore

// --qa 14 --pass-through <destination>
// Use the two live panels and the normal automatic walking policy. No
// destinations, panel ordering, motion frames or clock are supplied by QA.
final class PassThroughCheck {
    private enum Stage {case loading, facing, approaching, overlapping, apart}
    private var stage=Stage.loading,ready=false
    private var stack=[Int](),prior=[Double]()
    private var began=0.0,finished=0.0
    private var overlapFrames=0,nearest=Double.infinity
    private var verifiedInput=false
    private var inputStages=Set<String>()
    private var inputPending="no shared opaque point"

    private func trace(_ name:String,_ details:@autoclosure ()->String) {
        if inputStages.insert(name).inserted {print("pass-through input",name,details())}
    }

    func setup(_ q:Inspection) {
        let a=q.a
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              a.model.info.people.count==2,a.model.info.people.allSatisfy(\.sample) else{return}
        // Keep the automatic walk. Isolate it from the optional conversation,
        // climb and jump activities, which have their own separate checks.
        for i in [1,0] {
            a.model.select(i)
            a.model.edit {p in
                p.walk=3;p.life=0;p.jump=0;p.climb=0;p.speed=75;p.size=75
            }
        }
        ready=true
        title(q,"두 친구가 서로 마주 보고 있어요")
        DispatchQueue.main.async {a.conceal()}
    }
    private func title(_ q:Inspection,_ text:String) {
        guard let sky=q.wall.contentView as? Painted,!sky.quietScene else{return}
        sky.legend=[text,"","","오프라인 샘플   ·   스쳐 지나가기"]
        sky.needsDisplay=true
    }
    private func finish(_ q:Inspection,_ error:String?=nil) {
        q.stop=true
        if let error {
            print("pass-through FAIL",stage,error)
            if !verifiedInput {print("pass-through input pending",inputPending)}
        }
        print("pass-through verdict",error==nil,"order",stack,"shared frames",overlapFrames,
              "closest",nearest,"input",verifiedInput)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async {q.a.quit()}}
    }

    // A pair of overlapping rectangular panels can contain only transparent
    // margins. Find a pixel actually occupied by both current body textures.
    private func sharedPoint(_ a:WalkApp,_ overlap:CGRect)->CGPoint? {
        guard overlap.width>2,overlap.height>2 else{return nil}
        let d=a.data
        func ink(_ i:Int,_ p:CGPoint)->Bool {
            let k=WalkPacket.body(i),s=a.layers[i].sprite
            guard d[k+3]>0,let texture=s.texture,s.gameMask.isEmpty else{return false}
            let x=Int(floor(150+(p.x-d[k+1])/d[k+3]))
            let y=Int(floor(200+(p.y-d[k+2])/d[k+3]))
            return texture.opaque(x:d[k+4]>0 ? 299-x:x,y:y)
        }
        // Prefer the interior. The first opaque texel on a moving outline
        // can fall on an adjacent transparent screen pixel after snapping.
        var nearestPoint:CGPoint?,distance=CGFloat.infinity
        for y in stride(from:overlap.minY+1,through:overlap.maxY-1,by:3) {
            for x in stride(from:overlap.minX+1,through:overlap.maxX-1,by:3) {
                let p=CGPoint(x:x,y:y)
                let dx=x-overlap.midX,dy=y-overlap.midY,r=dx*dx+dy*dy
                if r<distance && ink(0,p) && ink(1,p) {nearestPoint=p;distance=r}
            }
        }
        return nearestPoint
    }
    // Resolve the point through the window stack before sending events
    // within the resolved panel. Try another frame while it is ineligible.
    private func checkInput(_ q:Inspection,_ point:CGPoint)->Bool? {
        let a=q.a
        let free = !a.quickTasks.isVisible && !a.layers[0].sprite.held && !a.layers[1].sprite.held
        trace("available","\(free) point \(point)")
        inputPending="menu open or a sprite is holding a drag"
        guard free else{return nil}
        func sample(_ p:CGPoint) {
            for i in 0..<2 {
                a.layers[i].update(a.data,a.engine,a.desktop.ceiling,p,scene:a.desktop.clipScene,
                                   popup:a.desktop.rising.cover,popupID:a.desktop.rising.id,
                                   behindWithoutExit:WindowRules.shared.behindWithoutExit)
            }
        }
        sample(point)
        defer {sample(a.desktop.syntheticPointer)}
        // This probe runs inside the drawing tick, before AppKit's normal
        // end-of-turn commit of the changed frames and hit regions.
        for i in 0..<2 {a.layers[i].host.displayIfNeeded()}
        CATransaction.flush()
        let order=PartnerOrder.current(a.layers,visible:3)
        let screen=CGPoint(x:point.x,y:topY()-point.y)
        trace("stack","\(order) expected \(stack) screen \(screen)")
        inputPending="panel order \(order), expected \(stack)"
        guard order==stack,order.count==2 else{return nil}
        for i in order {
            let o=a.layers[i]
            let base=o.host.convertPoint(fromScreen:screen)
            let local=o.sprite.convert(base,from:nil)
            let parent=o.sprite.superview?.convert(base,from:nil) ?? base
            let attached=o.host.isVisible && o.sprite.window===o.host
            let body=o.sprite.hitBody?.contains(local)==true,hit=o.sprite.hitTest(parent)===o.sprite
            let detail="attached \(attached) accepts \(o.accepting) ignores \(o.host.ignoresMouseEvents) body \(body) hit \(hit) local \(local)"
            trace("panel \(i)",detail)
            guard attached,o.accepting,!o.host.ignoresMouseEvents,body,hit else {
                inputPending="panel \(i) ineligible: \(detail)"
                return nil
            }
        }
        let number=NSWindow.windowNumber(at:screen,belowWindowWithWindowNumber:0)
        let matched=order.first(where:{a.layers[$0].host.windowNumber==number})
        let label=matched.map{"panel \($0)"} ?? (number==q.wall.windowNumber ? "backdrop":number>0 ? "other":"none")
        trace("window","\(label) expected panel \(order[0])")
        inputPending="window at test point was \(label), expected panel \(order[0])"
        guard number>0,let target=matched,target==order[0] else{return nil}
        let panel=a.layers[target].host
        let owned=NSApp.window(withWindowNumber:number)===panel
        trace("ownership","\(owned) lane \(target)")
        inputPending="resolved panel \(target) was not owned by this app"
        guard owned else{return nil}

        // Deliver only inside the owned panel and let AppKit hit-test its
        // views. Intercept callbacks so neither starts a drag or menu.
        let front=a.layers[target].sprite,rear=a.layers[order[1]].sprite
        let frontCallback=front.onMouse,rearCallback=rear.onMouse
        defer {front.onMouse=frontCallback;rear.onMouse=rearCallback}
        var received=[Int32](),other=[Int32]()
        front.onMouse={op,_ in received.append(op);return false}
        rear.onMouse={op,_ in other.append(op);return false}
        let location=panel.convertPoint(fromScreen:screen)
        let events:[NSEvent.EventType]=[.leftMouseDown,.leftMouseUp,.rightMouseDown,.rightMouseUp]
        for (index,kind) in events.enumerated() {
            let down=kind == .leftMouseDown || kind == .rightMouseDown
            guard let event=NSEvent.mouseEvent(with:kind,location:location,modifierFlags:[],
                timestamp:CACurrentMediaTime(),windowNumber:number,context:nil,
                eventNumber:index+1,clickCount:1,pressure:down ? 1:0) else {
                inputPending="could not create in-process event \(kind)"
                return false
            }
            panel.sendEvent(event)
        }
        let ok=received==[7,31] && other.isEmpty && !front.held && !rear.held && !a.quickTasks.isVisible
        inputPending="panel dispatch callbacks front \(received) rear \(other), held \(front.held)/\(rear.held), menu \(a.quickTasks.isVisible)"
        print("pass-through",ok ? "PASS":"FAIL","AppKit target",target,
              inputPending)
        return ok
    }

    func run(_ q:Inspection,_ t:Double,_ now:Double) {
        let a=q.a,d=a.data
        guard ready,d[57]==0 else{finish(q,"two isolated samples required");return}
        guard t<(Double(q.args[2]) ?? 14)-0.15 else{finish(q,"timeout");return}
        guard let work=a.desktop.work.first,d[0]>0,d[24]>0,
              a.layers[0].host.isVisible,a.layers[1].host.isVisible else{
            if stage != .loading {finish(q,"lost an overlay")}
            return
        }
        if stage == .loading {
            let half=(work.width*0.053).rounded(),center=work.midX.rounded()
            let result=a.engine.send(41,[now,center-half,1,0.92,0.05,center+half,0,0.92,0.05])
            if result<0 {finish(q,"sample walk rejected");return}
            guard result==1 else{return}
            stage = .facing;began=t
            return
        }
        let order=PartnerOrder.current(a.layers,visible:3)
        guard order.count==2 else{finish(q,"missing partner in the AppKit stack");return}
        if stack.isEmpty {stack=order}
        guard order==stack else{finish(q,"panel order changed during the pass");return}
        if stage == .apart {
            if t-finished>1.4 {finish(q)}
            return
        }
        guard d[17]==0,d[41]==0,d[18]==0,d[42]==0,d[21]==0,d[45]==0,
              abs(d[2]-d[26])<2 else {finish(q,"not walking on the same level");return}
        let gap=d[25]-d[1]
        func body(_ i:Int)->CGRect {
            let k=WalkPacket.ink(i)
            return CGRect(x:d[k],y:d[k+1],width:d[k+2],height:d[k+3])
        }
        let first=body(0),second=body(1)
        guard !first.isEmpty,!second.isEmpty else{finish(q,"missing ink");return}
        if prior.isEmpty {
            guard gap>0,d[4]>0,d[28]==0,!first.intersects(second) else{
                finish(q,"expected separate, facing samples");return
            }
            print("pass-through PASS separate and facing",d[1],d[25],"stack",stack)
        } else {
            let dx=d[1]-prior[0],dy=prior[1]-d[25]
            guard dx>=0,dy>=0 else{finish(q,"reversed before crossing");return}
            if stage == .facing && dx>0 && dy>0 {
                stage = .approaching
                title(q,"두 친구가 서로를 향해 걸어와요")
            }
        }
        prior=[d[1],d[25]]
        nearest=min(nearest,abs(gap))
        if let point=sharedPoint(a,first.intersection(second)) {
            guard stage == .approaching || stage == .overlapping else{
                finish(q,"overlap without two moving walkers");return
            }
            if stage == .approaching {
                stage = .overlapping
                let name=a.model.info.people[stack[0]].name
                title(q,name+"이 앞에서 지나가요")
                print("pass-through PASS shared opaque pixel at",t-began,"front",stack[0])
            }
            overlapFrames+=1
            if !verifiedInput,let result=checkInput(q,point) {
                guard result else{finish(q,"unexpected shared-point callbacks");return}
                verifiedInput=true
            }
        }
        if gap<0 && first.minX>second.maxX {
            guard stage == .overlapping,overlapFrames>=3,verifiedInput,
                  nearest<min(first.width,second.width)*0.3 else{
                finish(q,"missing physical overlap or shared hit point");return
            }
            stage = .apart;finished=t
            print("pass-through PASS swapped sides and separated",d[1],d[25],"stack",order)
            title(q,"서로를 지나 반대편으로 걸어갔어요")
        }
    }
}
#endif
