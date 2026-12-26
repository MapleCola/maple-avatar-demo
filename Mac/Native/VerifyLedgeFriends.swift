#if QA
import AppKit

// --qa 24 --ledge-friends [--ledge-watch | --ledge-look | --ledge-miss | --ledge-cover |
// --ledge-close | --ledge-narrow] [--count 1 | --count 6] [--quiet-scene] <destination>
// Two real windows in this process. After arranging one initial walk, this
// inspector changes windows only. Never tell the walkers which edge to visit,
// who should jump, whom to invite, or how to answer.
final class LedgeFriendsCheck {
    private enum Scene {case follow, watch, look, narrow, miss, cover, close, solo}
    private enum Stage {case loading, hidden, opening, observe, reading, covered, partial, restored}
    // Read-only diagnostic bits from LedgeQA.Apply, separate from WalkPacket.
    private enum Beat:Int {
        case free,notice,approach,jump,invite,follow,yield,watch,show,miss,together,cancel,solo,look
        var caption:String? {
            [nil,"창턱 발견","가까이 가는 중","폴짝!","친구를 부르는 중","친구 따라가기",
             "옆자리 내주기","아래에서 구경","아래 친구 보기","그대로 지나가기",
             "마주보기","창턱이 사라졌어요","혼자 둘러보기","눈 맞추기"][rawValue]
        }
    }
    private struct State {
        let bits:Int
        var beat:Beat {Beat(rawValue:(bits>>14)&15) ?? .free}
        var engaged:Bool {bits & (1<<18) != 0}
        var peer:Int {((bits>>19)&7)-1}
        var target:Int {bits>>22}
        func saw(_ beat:Beat)->Bool {bits & (1<<beat.rawValue) != 0}
    }
    private var scene=Scene.follow,stage=Stage.loading
    private var since=0.0,count=0,passed=true,reordered=false
    private var rearID=0,edge=CGRect.zero,wide=CGRect.zero,side=CGRect.zero
    private var badges=[Portrait](),last=[State]()
    private var onTarget=false,rose=false,landed=false,paired=false
    private var landedWithFriend=false,jumpedAgain=false,passedHit=false
    private var firstX:Double?,missX:Double?
    private var guestJumped=false,returnedToFloor=false
    private var interrupted=false,metResponse=false
    private var watchStart:Double?,watchFrames=0,facingFrames=0

    func setup(_ q:Inspection) {
        let a=q.a
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              let sky=q.wall.contentView as? Painted,
              a.model.info.people.allSatisfy(\.sample) else{return}
        count=a.model.info.people.count
        if count==1 {scene = .solo}
        else if q.args.contains("--ledge-narrow") {scene = .narrow}
        else if q.args.contains("--ledge-watch") {scene = .watch}
        else if q.args.contains("--ledge-look") {scene = .look}
        else if q.args.contains("--ledge-miss") {scene = .miss}
        else if q.args.contains("--ledge-cover") {scene = .cover}
        else if q.args.contains("--ledge-close") {scene = .close}
        // Match the controls for every sample. Only the immediate situation
        // (position, heading, curiosity and fatigue) varies between them.
        for i in (0..<count).reversed() {
            a.model.select(i)
            a.model.edit {p in
                p.trait=2;p.speed=100;p.size=80;p.walk=3;p.jump=3;p.climb=3;p.life=3
            }
        }
        let n=min(count,2),w=q.wall.frame.width
        if !q.quietScene && w>=CGFloat(n)*430 && q.wall.frame.height>575 {
            for i in 0..<n {
                let x=w/2+CGFloat(i)*430-CGFloat(n)*215+10
                let badge=Portrait(frame:CGRect(x:x,y:116,width:410,height:118))
                badge.title=a.model.info.people[i].name+"   ·   확대"
                badge.lane=i;sky.addSubview(badge);badges.append(badge)
            }
        }
        title(q,"앞 창이 작아지면 어떤 일이 생길까요?")
        DispatchQueue.main.async {
            a.conceal()
            // Include both physical windows in the app before the recorder
            // starts its own stream. Only the first observed frame primes pets.
            if q.movie != nil,let screen=NSScreen.screens.first {
                let top=screen.frame.maxY
                self.install(q,flip(screen.visibleFrame,top),top)
            }
        }
    }
    private func title(_ q:Inspection,_ text:String) {
        guard let sky=q.wall.contentView as? Painted,!sky.quietScene,sky.legend.first != text else{return}
        sky.legend=[text,"","","창턱 산책   ·   오프라인 샘플 \(count)명"]
        sky.needsDisplay=true
    }
    private func expect(_ ok:Bool,_ text:String) {
        passed = passed && ok
        print("ledge-friends",ok ? "PASS":"FAIL",text)
    }
    private func finish(_ q:Inspection,_ error:String?=nil) {
        if let error {
            expect(false,error)
            trace(q,"failure")
            print("ledge-friends stage",stage,"states",last.map(\.bits),
                  "target",onTarget,"rise",rose,"land",landed,"pair",paired,
                  "together",landedWithFriend,"encore",jumpedAgain,"hit",passedHit)
        }
        q.stop=true
        print("ledge-friends verdict",passed,scene,"count",count)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async{q.a.quit()}}
    }
    private func install(_ q:Inspection,_ work:CGRect,_ top:CGFloat) {
        guard let rear=q.hills,let front=q.lake,work.width>=940,work.height>=430 else{return}
        let start=work.minX+min(max(306,(work.width*0.36).rounded()),work.width-634)
        let width=min(570,work.maxX-start-194)
        edge=CGRect(x:start,y:work.maxY-116,width:width,height:108)
        // Keep a thin strip of the *bottom* visible to AppKit even when the
        // entire top edge is occluded. The walker cannot stand on that strip.
        wide=CGRect(x:start-6,y:work.maxY-295,width:work.maxX-start-2,height:275)
        rear.setFrame(flip(edge,top),display:true)
        front.setFrame(flip(wide,top),display:true)
        rear.order(.above,relativeTo:q.wall.windowNumber)
        front.makeKeyAndOrderFront(nil)
        front.order(.above,relativeTo:rear.windowNumber)
        rearID=rear.windowNumber
        q.a.desktop.qaFrontOwner=getpid()
        q.a.desktop.nextRead=0
    }

    private func trace(_ q:Inspection,_ reason:String) {
        guard let rear=q.hills,let front=q.lake else{return}
        let a=q.a,desktop=a.desktop
        func name(_ id:Int?)->String {
            guard let id,id>0 else{return "none"}
            if id==front.windowNumber {return "front"}
            if id==rear.windowNumber {return "rear"}
            if id==q.wall.windowNumber {return "wall"}
            if id==a.panel.windowNumber {return "inspector"}
            return "other"
        }
        // No other application's window names, owners or frames are logged.
        let native=(NSWindow.windowNumbers(options:[]) ?? []).map{name($0.intValue)}.filter{$0 != "other"}
        let seen=desktop.clipScene.windows
        print("ledge-friends windows",reason,"record",q.movie != nil,"appActive",NSApp.isActive,
              "appKit",native,"engine",seen.map{name($0.id)},"active",name(desktop.activeWindow),
              "mask",name(desktop.clipScene.foreground?.id),"key",name(NSApp.keyWindow?.windowNumber),
              "inventory",desktop.hasInventory,"testOwner",desktop.qaFrontOwner==getpid(),
              "scans",desktop.scans)
        for w in [front,rear] {
            print("ledge-friends frame",name(w.windowNumber),"visible",w.isVisible,
                  "onScreen",w.occlusionState.contains(.visible),"ignores",w.ignoresMouseEvents,
                  "actual",flip(w.frame,desktop.ceiling),
                  "seen",seen.first(where:{$0.id==w.windowNumber})?.frame ?? .null)
        }
    }

    private func prime(_ q:Inspection,_ now:Double,_ work:CGRect)->Int32 {
        let start=edge.minX,width=edge.width
        var openUntil=edge.maxX+14
        if scene == .narrow {
            // The host window stays wide. Recover each walker's physical
            // clearance from the current floor limits, which include the
            // ink's own half-width, and expose only a single landing strip.
            let d=q.a.data
            func clearance(_ i:Int)->Double {
                let x=d[WalkPacket.body(i)+1],k=WalkPacket.ink(i)
                let ink=max(x-d[k],d[k]+d[k+2]-x)
                return d[WalkPacket.bounds(i)]-work.minX-ink
            }
            let first=clearance(0),second=clearance(1)
            guard first.isFinite,second.isFinite,first>0,second>0 else{return 0}
            // Match the exposed part to the explorer's footprint. A wide
            // cape must not require a second cape on the visitor as well.
            let strip=ceil(first*2+max(67,min(second,first)))
            print("ledge-friends narrow footprint",first,second,"strip",strip)
            guard strip<width,strip<2*(first+second) else{return -1}
            openUntil=edge.minX+strip
        }
        side=CGRect(x:openUntil,y:wide.minY,width:wide.maxX-openUntil,height:wide.height)
        let x=start-90
        var p:[Double]=scene == .look ? [now,x,1.0,0.90,0.69] : [now,x,1.0,0.95,0.02]
        if count>1 {
            switch scene {
            case .watch,.look:p += [x-140,1,0.65,0.75]
            case .miss:p += [x-140,0,0.10,0.35]
            default:p += [x-140,1,0.90,0.04]
            }
        }
        // Additional walkers start out of the pair's path. They retain all
        // the same controls and may continue walking during the experiment.
        for i in 2..<max(2,count) {
            p += [work.maxX-96-Double(i-2)*98,1,0.15,0.4]
        }
        return q.a.engine.send(41,p)
    }

    // Render one pixel from the sample view into memory, not the desktop.
    private func alpha(_ s:SpriteView,_ p:CGPoint)->UInt8? {
        guard let c=CGContext(data:nil,width:1,height:1,bitsPerComponent:8,
                              bytesPerRow:4,space:rgba,bitmapInfo:bgra) else{return nil}
        c.clear(CGRect(x:0,y:0,width:1,height:1))
        c.translateBy(x:0.5-p.x,y:0.5+p.y);c.scaleBy(x:1,y:-1)
        s.paint(c)
        return c.data?.assumingMemoryBound(to:UInt8.self)[3]
    }
    // Probe the real hit-test path at an opaque body pixel. Intercept the
    // two in-process callbacks here, so a successful probe cannot start a drag
    // or open a menu. Never post an event to a device or another application.
    private func hit(_ q:Inspection,covered:Bool,partial:CGPoint?=nil)->Bool {
        let a=q.a,o=a.layers[0],s=o.sprite
        guard let point=partial ?? q.pointForPet(0),a.data[9]>0,!s.held,o.host.isVisible else{return false}
        o.update(a.data,a.engine,a.desktop.ceiling,point,scene:a.desktop.clipScene,
                 behindWithoutExit:WindowRules.shared.behindWithoutExit)
        let local=CGPoint(x:point.x-o.last.minX,y:point.y-o.last.minY)
        guard let body=s.hitBody,body.contains(local),let pixel=alpha(s,local),
              covered ? pixel==0:pixel>20,
              o.passingBehind==(covered || partial != nil),o.accepting != covered,
              o.host.ignoresMouseEvents==covered,
              GameClip.fullyCovered(body,by:s.gameMask)==(covered && partial==nil) else{return false}
        let callback=s.onMouse
        defer {s.onMouse=callback}
        var sent=[Int32]()
        s.onMouse={op,_ in sent.append(op);return false}
        q.mouse(.leftMouseDown,point);q.mouse(.rightMouseDown,point)
        return sent==(covered ? []:[7,31]) && !s.held && !a.quickTasks.isVisible
    }

    // Two points on the same moving pose. Use the real foreground frame as
    // the reference, independent of the overlay's clipping calculation.
    private func boundary(_ q:Inspection,_ front:CGRect)->Bool {
        let d=q.a.data
        guard let texture=q.a.layers[0].sprite.texture else{return false}
        var clear:CGPoint?,masked:CGPoint?
        for y in [168,155,180,158,148,190,135,124] {
            for x in stride(from:126,through:174,by:2) where texture.opaque(x:x,y:y) {
                let p=CGPoint(x:d[1]+(Double(d[4]>0 ? 299-x:x)-149.5)*d[3],
                              y:d[2]+(Double(y)-199.5)*d[3])
                if front.insetBy(dx:3,dy:3).contains(p) {masked=p}
                if !front.insetBy(dx:-3,dy:-3).contains(p) {clear=p}
                if let clear,let masked {
                    return hit(q,covered:false,partial:clear) && hit(q,covered:true,partial:masked)
                }
            }
        }
        return false
    }

    func run(_ q:Inspection,_ t:Double,_ now:Double) {
        let a=q.a,d=a.data
        guard (1...WalkPacket.maxPets).contains(count),let rear=q.hills,
              a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              a.model.info.people.count==count,a.model.info.people.allSatisfy(\.sample)
        else {finish(q,"isolated samples and two local windows required");return}
        guard t<(Double(q.args[2]) ?? 24)-0.15 else {finish(q,"timeout");return}
        guard d[57]==0 else {finish(q,"engine error");return}
        guard let work=a.desktop.work.first else{return}
        guard work.width>=940,work.height>=430 else{finish(q,"insufficient space for two windows");return}
        let front=q.lake!,top=a.desktop.ceiling
        let elapsed=t-since
        func go(_ next:Stage) {stage=next;since=t}
        func resize(_ rect:CGRect) {
            front.setFrame(flip(rect,top),display:true)
            a.desktop.nextRead=0
        }
        func cover() {
            resize(CGRect(x:work.minX+4,y:wide.minY,width:work.width-8,height:work.maxY-wide.minY+8))
            go(.covered)
        }
        func split() {
            let x=d[1].rounded()
            let left=x>work.midX
            resize(CGRect(x:left ? work.minX+4:x,y:wide.minY,
                          width:left ? x-work.minX-4:work.maxX-x-4,height:work.maxY-wide.minY+8))
        }
        guard a.layers.count>=count,(0..<count).allSatisfy({d[WalkPacket.body($0)]>0 && a.layers[$0].host.isVisible})
        else {if stage != .loading {finish(q,"a sample disappeared")};return}
        if stage == .loading {
            if rearID==0 || edge.minY != work.maxY-116 {install(q,work,top)}
            let result=prime(q,now,work)
            if result<0 {finish(q,"initial walk rejected");return}
            guard result==1 else{return}
            print("ledge-friends begin",scene,"count",count,"edge",edge,"front",wide,"side",side)
            go(.hidden);return
        }
        let windows=a.desktop.clipScene.windows
        let active=a.desktop.activeWindow==front.windowNumber && a.desktop.clipScene.foreground?.id==front.windowNumber
        let frontIndex=windows.firstIndex{$0.id==front.windowNumber}
        let rearIndex=windows.firstIndex{$0.id==rearID && $0.frame==edge}
        let ordered=active && (frontIndex ?? Int.max)<(rearIndex ?? -1)
        let frontFrame=flip(front.frame,top)
        var states=[State]()
        for i in 0..<count {
            let value=Int(a.engine.send(41,[Double(i),Double(rearID)]))
            guard value>=0 else{finish(q,"walker diagnostic unavailable");return}
            let s=State(bits:value)
            states.append(s)
            if last.indices.contains(i)==false || last[i].bits != value {
                let k=WalkPacket.body(i)
                print("ledge-friends",String(format:"%.2f",t),i,s.beat,"peer",s.peer,
                      "target",s.target,"feet",Int(d[k+1]),Int(d[k+2]),"mode",Int(d[k+18]),"on",Int(d[k+21]))
            }
            if badges.indices.contains(i) {
                badges[i].ledgeCaption=s.beat.caption
                badges[i].update(a.layers[i].sprite,d,i)
            }
        }
        last=states
        let lead=states[0],peer=count>1 ? states[1]:State(bits:0)
        if peer.beat == .watch {
            if let start=watchStart {
                if t-start>0.40 {
                    guard d[40]==1,d[69]==7 else {finish(q,"observer stood up mid-replay");return}
                    watchFrames+=1
                }
            } else {watchStart=t}
        }
        func onEdge(_ i:Int)->Bool {
            let k=WalkPacket.body(i)
            return (d[k+18]==0 || d[k+18]==5) && Int(d[k+21])==rearID && abs(d[k+2]-edge.minY)<1.5 &&
                   d[k+1]>=edge.minX && d[k+1]<=edge.maxX
        }
        if stage == .opening || stage == .observe {
            if !ordered {finish(q,"rear window became active or moved");return}
            if lead.engaged && lead.target==1 {onTarget=true}
            if lead.engaged && lead.target==2 {finish(q,"leader selected another window");return}
            if lead.peer==1 && peer.peer==0 && peer.target==1 {paired=true}
            if lead.saw(.jump) && d[2]<work.maxY-8 && d[18]==3 {rose=true}
            if peer.saw(.follow) && d[42]==3 && d[26]<work.maxY-8 {guestJumped=true}
            if scene == .miss && lead.saw(.invite) && missX==nil {missX=d[25]}
            if onEdge(0) && rose {
                landed=true
                if firstX==nil {firstX=d[1]}
                if !passedHit {passedHit=hit(q,covered:false)}
                if guestJumped && onEdge(1) && abs(d[1]-d[25])>24,
                   let firstX,abs(d[1]-firstX)>24 {landedWithFriend=true}
                if count>1,(d[4]>0)==(d[1]<d[25]),(d[28]>0)==(d[25]<d[1]),
                   (lead.beat == .together && peer.beat == .together && onEdge(1)) ||
                   (lead.beat == .look && peer.beat == .watch && d[45]==0 && d[40]==1 &&
                    d[69]==7 && abs(d[26]-work.maxY)<1.5) {facingFrames+=1}
            }
            if landed && lead.saw(.show) && d[21]==0 && abs(d[2]-work.maxY)<1.5 {returnedToFloor=true}
            if returnedToFloor && d[18]==3 && d[2]<work.maxY-8 {jumpedAgain=true}
        }
        switch stage {
        case .loading:return
        case .hidden:
            guard elapsed>0.35 else{return}
            if !ordered {
                if !reordered {
                    trace(q,"before one retry")
                    reordered=true
                    install(q,work,top)
                    go(.hidden)
                } else if elapsed>1.0 {finish(q,"unable to establish front/rear order")}
                return
            }
            trace(q,"initial order")
            let topStrip=CGRect(x:edge.minX,y:edge.minY-1,width:edge.width,height:3)
            guard frontFrame.contains(topStrip),!lead.engaged,!lead.saw(.jump),d[21]==0 else {
                finish(q,"concealed ledge attracted a walker");return
            }
            expect(true,"the active window hides the entire inactive ledge")
            go(.opening)
        case .opening:
            let f=min(1,elapsed/0.60)
            let x=wide.minX+((side.minX-wide.minX)*f*f*(3-2*f)).rounded()
            resize(CGRect(x:x,y:wide.minY,width:wide.maxX-x,height:wide.height))
            if f==1 {go(.observe)}
        case .observe:
            guard frontFrame.intersects(edge)==(scene == .narrow),abs(frontFrame.minX-side.minX)<1 else{
                finish(q,"unexpected exposed ledge width");return
            }
            if !landed {title(q,"뒤에 있던 창턱이 보이기 시작했어요")}
            else if count>1 && lead.saw(.invite) {title(q,"먼저 올라간 친구가 아래를 돌아봐요")}
            guard lead.saw(.notice),onTarget,rose,landed,passedHit else{return}
            switch scene {
            case .cover,.close:
                guard lead.saw(.invite) else{return}
                interrupted=true
                if scene == .cover {
                    title(q,"다시 가려진 창턱에서 내려와요")
                    cover();return
                }
                title(q,"뒤 창이 닫히면 어떻게 될까요?")
                rear.close();a.desktop.nextRead=0
                go(.reading);return
            case .solo:
                guard lead.saw(.solo),!lead.saw(.invite) else{return}
                title(q,"혼자서도 창턱에 올라가요")
            case .follow:
                guard paired,lead.saw(.invite),lead.saw(.yield),peer.saw(.follow),
                      lead.saw(.together),landedWithFriend,facingFrames>=4 else{return}
                print("ledge-friends PASS facing each other on the ledge",facingFrames,"frames")
                title(q,"자리를 내줘서 둘이 나란히 섰어요")
            case .look:
                guard paired,lead.saw(.invite),lead.saw(.look),peer.saw(.watch),
                      !lead.engaged,!peer.engaged else{return}
                guard !lead.saw(.cancel),!peer.saw(.cancel),!lead.saw(.together),
                      !peer.saw(.jump),!lead.saw(.yield),!returnedToFloor,!jumpedAgain,
                      watchFrames>=12,facingFrames>=4 else{finish(q,"incomplete watch from below");return}
                print("ledge-friends PASS seated and facing each other without replay",watchFrames,facingFrames,"frames")
                title(q,"잠깐 눈을 맞추고 각자 산책을 계속해요")
            case .watch,.narrow:
                guard paired,lead.saw(.invite),peer.saw(.watch),jumpedAgain,onEdge(0),lead.saw(.together),
                      !lead.saw(.yield),!peer.saw(.follow),!onEdge(1) else{return}
                guard watchFrames>=12 else {finish(q,"missing seated observer");return}
                print("ledge-friends PASS seated observer during replay",watchFrames,"frames")
                if scene == .narrow {
                    expect(frontFrame.minX<edge.maxX && d[1]<frontFrame.minX,
                           "only \(Int(frontFrame.minX-edge.minX)) points exposed, eager friend watches from below")
                    title(q,"한 명만 설 수 있어서 아래에서 지켜봐요")
                } else {title(q,"아래에서 지켜보자 한 번 더 뛰었어요")}
            case .miss:
                guard let missX,abs(d[25]-missX)>3,lead.saw(.miss) || peer.saw(.miss),
                      !peer.saw(.follow),!peer.saw(.watch),!onEdge(1) else{return}
                title(q,"친구는 눈치채지 못하고 지나갔어요")
            }
            metResponse=true
            expect(true,"rear ledge reached, visible body accepts clicks and response matches \(scene)")
            go(.reading)
        case .reading:
            if interrupted {
                guard lead.saw(.cancel),!lead.saw(.together),!lead.engaged,Int(d[21]) != rearID,
                      !windows.contains(where:{$0.id==rearID}) else{return}
                if !metResponse {
                    metResponse=true
                    expect(true,"closing the supporting window cancels the invitation")
                }
            }
            guard elapsed>1.35 else{return}
            title(q,"앞 창 뒤로 가면 클릭도 통과해요")
            cover()
        case .covered:
            guard elapsed>0.5,active,hit(q,covered:true) else{return}
            if scene == .cover {
                guard interrupted,lead.saw(.cancel),!lead.saw(.together),!lead.engaged,Int(d[21]) != rearID else{return}
                metResponse=true
                expect(true,"covering the supporting window cancels the invitation")
            }
            expect(true,"front window masks the body and blocks both sample click callbacks")
            rear.orderOut(nil)
            title(q,"창에 가린 쪽만 클릭이 통과해요")
            split();go(.partial)
        case .partial:
            guard active,!windows.contains(where:{$0.id==rearID}) else{return}
            guard elapsed>0.45,boundary(q,frontFrame) else{split();return}
            expect(true,"one pose, only the exposed side paints and accepts left and right clicks")
            front.orderOut(nil);a.desktop.qaFrontOwner=nil
            title(q,"창이 사라지면 다시 산책을 이어가요")
            go(.restored)
        case .restored:
            guard elapsed>1.2,!active,d[21]==0,abs(d[2]-work.maxY)<1.5,
                  hit(q,covered:false) else{return}
            expect(metResponse && passedHit && landed && rose && onTarget,"back on the floor, input restored")
            finish(q)
        }
    }
}
#endif
