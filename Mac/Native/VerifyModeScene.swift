#if QA
import AppKit

// --qa 30 --mode-scene video --count 6 [--quiet-scene] [--record] <prefix>
// Change only the activity, the simulated idle age and this app's two windows.
// --greet-start explicitly arranges an initial two-person encounter in hunt.
final class ModeSceneCheck {
    private typealias Cue=(at:Double,name:String,title:String)
    private var cues=[Cue](),phase = -1
    private var mode=DayMode.free,count=0,greet=false,placed=false
    private var duration=0.0,started=0.0,changed=0.0,nextSample=0.0
    private var failure:String?
    private var observed=Set<Int>(),painted=Set<Int>()
    private var lifts=Set<Int>(),seenGreet=false,seenGesture=false
    private var quietPace=1001,activePace = -1
    private var maskChecks=0,frames=0
    private var states=[[Int]]()
    private var left:CGFloat=0

    func setup(_ q:Inspection) {
        let a=q.a,args=q.args
        count=a.model.info.people.count
        greet=args.contains("--greet-start")
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              a.model.info.people.allSatisfy(\.sample),[1,2,6].contains(count),
              let ix=args.firstIndex(of:"--mode-scene"),ix+2<args.count,
              let seconds=Double(args[2]),seconds.isFinite,
              let n=args.firstIndex(of:"--count"),n+1<args.count,Int(args[n+1])==count,
              let selected=[DayMode.free,.game,.video,.work,.boss,.hunt,.rest].first(where:{
                  String(describing:$0)==args[ix+1]
              }),!greet || (selected == .hunt && count==2) else{
            failure="expected an isolated scene, mode name and --count 1, 2 or 6";return
        }
        mode=selected;duration=seconds
        switch mode {
        case .free:
            cues=[(0,"open","창 옆에 넓은 자리가 있어요"),(4,"narrow","창이 커지고 양옆에 작은 자리가 남았어요")]
        case .work:
            cues=[(0,"quiet","작업을 잠시 멈췄어요"),(6,"active","다시 작업을 시작했어요"),
                  (14,"switch","다른 창에서 작업을 이어가요")]
        case .video:
            cues=[(0,"open","호수 창을 볼 수 있어요"),(12,"partial","호수 창이 일부만 보여요"),
                  (16,"covered","호수 창을 모두 가렸어요"),(22,"return","같은 창이 다시 보여요")]
        case .game:cues=[(0,"game","일반 게임 창 옆에 넓은 자리가 있어요")]
        case .boss:cues=[(0,"boss","메이플 보스전")]
        case .hunt:cues=[(0,"hunt",greet ? "재획 중 두 친구가 마주쳤어요":"메이플 재획")]
        case .rest:cues=[(0,"rest","집을 열어 두고 쉬어요")]
        }
        guard duration>=cues.last!.at+5 else{failure="duration too short for final phase";return}
        states=Array(repeating:[],count:count)
        a.desktop.qaIdle=mode == .work ? 24:0
        a.desktop.qaFrontOwner=mode == .rest ? nil:getpid()
        a.desktop.qaWorkCode=mode == .work ? 1:nil
        if mode == .boss || mode == .hunt {a.desktop.qaGameWindows=[q.lake.windowNumber]}
        a.model.day.setHomeVisible(mode == .rest)
        if mode == .rest {a.home.showOnTestWallpaper()}
        DispatchQueue.main.async {a.conceal()}
    }

    private func finish(_ q:Inspection,_ error:String?=nil) {
        q.stop=true
        if let error {print("mode-scene FAIL",error)}
        print("mode-scene observed",observed.sorted(),"painted",painted.sorted(),"mask intersections",maskChecks,
              "activity lanes",lifts.sorted(),"greeting",seenGreet,"game gesture frame",seenGesture)
        if mode == .work,quietPace<=1000,activePace>=0 {print("mode-scene pace per mille",quietPace,activePace)}
        print("mode-scene verdict",error==nil,mode,"count",count,"frames",frames)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async {q.a.quit()}}
    }

    private func advance(_ q:Inspection,_ t:Double,_ now:Double,_ work:CGRect) {
        let a=q.a,top=a.desktop.ceiling
        guard let lake=q.lake,let hills=q.hills else{finish(q,"missing fixture");return}
        phase+=1;changed=t;nextSample=t
        if phase==0 {
            started=t
            print("mode-scene columns seconds phase lane x y art face travel seated indoors greeting covered pace1000 lift video game corner friend")
        }
        let cue=cues[phase]
        if let sky=q.wall.contentView as? Painted,!sky.quietScene {
            sky.legend=[cue.title,"","","오프라인 시험 창   ·   \(count)명"]
            sky.needsDisplay=true
        }
        func show(_ window:NSWindow,_ frame:CGRect) {
            window.setFrame(flip(frame.integral,top),display:true)
            window.orderFrontRegardless()
        }
        func floor(_ inset:CGFloat,_ right:CGFloat)->CGRect {
            let y=work.minY+max(128,work.height*0.32)
            return CGRect(x:work.minX+inset,y:y,width:work.width-inset-right,height:work.maxY-y)
        }
        let w=work.width,h=work.height
        switch mode {
        case .free:
            if phase==0 {
                // Recover the actual two walking radii, including wide outfits.
                var radii=[CGFloat]()
                for i in 0..<min(2,count) {
                    let d=a.data,x=d[WalkPacket.body(i)+1],ink=WalkPacket.ink(i)
                    let half=max(x-d[ink],d[ink]+d[ink+2]-x)
                    let r=d[WalkPacket.bounds(i)]-work.minX-half
                    guard r.isFinite,r>0 else{finish(q,"missing floor clearance");return}
                    radii.append(r)
                }
                left=min(w*0.35,ceil(2*(radii[0]+radii.last!)+52))
                show(hills,CGRect(x:work.minX+w*0.44,y:work.minY+max(112,h*0.19),
                                  width:w*0.32,height:h*0.3))
            }
            show(lake,floor(phase==0 ? w*0.42:left,phase==0 ? w*0.18:w*0.08))
        case .work:
            if phase==0 {show(lake,floor(w*0.32,w*0.16))}
            if phase==1 {a.desktop.qaIdle=0}
            if phase==2 {show(hills,floor(w*0.35,w*0.19))}
        case .video:
            let area=CGRect(x:work.minX+w*0.23,y:work.minY+max(122,h*0.2),
                            width:w*0.54,height:h*0.44).integral
            if phase==0 {show(lake,area)}
            if phase==1 {show(hills,area.offsetBy(dx:round(area.width*0.36),dy:0))}
            if phase==2 {show(hills,area.insetBy(dx:-8,dy:-8))}
            if phase==3 {hills.orderOut(nil);lake.orderFrontRegardless()}
        case .game,.boss,.hunt:show(lake,floor(w*0.42,w*0.14))
        case .rest:break
        }
        a.desktop.nextRead=0
        if phase==0 {
            a.desktop.update(a.engine,now,false,true)
            let day=a.model.day
            day.beginMenu(a.desktop)
            guard day.choose(mode) else{finish(q,"could not select requested activity");return}
        }
        print("mode-scene phase",stamp(t),cue.name,"idle seconds",a.desktop.qaIdle ?? -1,
              "lake",flip(lake.frame,top),"hills",hills.isVisible ? flip(hills.frame,top):.zero)
    }

    private func stamp(_ t:Double)->String {String(format:"%.3f",t)}

    // Draw the current sprite into an in-memory bitmap. A live panel number
    // or a non-zero texture alone does not prove any body pixel was painted.
    static func hasInk(_ view:SpriteView,_ body:CGRect)->Bool {
        let w=Int(ceil(body.width)),h=Int(ceil(body.height))
        guard (1...1024).contains(w),(1...1024).contains(h),
              let c=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,
                              bytesPerRow:w*4,space:rgba,bitmapInfo:bgra) else{return false}
        c.clear(CGRect(x:0,y:0,width:w,height:h))
        c.translateBy(x:-body.minX,y:CGFloat(h)+body.minY);c.scaleBy(x:1,y:-1)
        view.paint(c)
        return withExtendedLifetime(c) {
            guard let bytes=c.data?.assumingMemoryBound(to:UInt8.self) else{return false}
            return stride(from:3,to:w*h*4,by:4).contains {bytes[$0]>20}
        }
    }

    private func inspect(_ q:Inspection,_ t:Double)->String? {
        let a=q.a,d=a.data,day=a.model.day,scene=a.desktop.clipScene
        guard let lake=q.lake,let hills=q.hills,a.desktop.hasInventory,day.mode==mode else{return "fixture lost"}
        let video=mode == .video,hidden=video && phase==2
        let second=(video && (phase==1 || hidden)) || (mode == .work && phase==2)
        let target=GameClip.Token(id:lake.windowNumber,owner:getpid())
        let pinned=video || mode == .game || mode == .boss || mode == .hunt
        let active=second ? hills:lake
        var masks=[CGRect]()
        if mode != .rest {
            let frame=flip(active.frame,a.desktop.ceiling)
            guard active.isVisible,scene.foreground?.id==active.windowNumber,
                  GameClip.fullyCovered(frame,by:scene.baseCover) else{return "active window not protected"}
            masks.append(frame)
        }
        if pinned {
            let frame=flip(lake.frame,a.desktop.ceiling)
            guard day.pinned==target,day.target?.token==target || (hidden && day.target==nil),
                  scene.activity==target || (hidden && scene.activity==nil),
                  GameClip.fullyCovered(frame,by:scene.baseCover) else{return "lost pin or target mask"}
            if video && second {
                let front=flip(hills.frame,a.desktop.ceiling),cut=front.intersection(frame)
                guard hidden ? front.contains(frame):(!cut.isEmpty && cut.width<frame.width) else {
                    return "wrong extent of video cover"
                }
                masks.append(frame)
            }
        } else if day.pinned != nil || day.target != nil {return "unexpected pin"}
        if mode == .free && !scene.windows.contains(where:{$0.id==hills.windowNumber && !$0.game}) {
            return "missing ordinary window"
        }
        if mode == .rest {
            guard !a.homeScreen.isEmpty,let home=NSApp.window(withWindowNumber:a.home.windowNumber),
                  home.isVisible,home.level.rawValue>q.wall.level.rawValue else{return "missing or obscured rest house"}
        }
        let sample=t>=nextSample
        if sample {nextSample=t+1}
        for i in 0..<count {
            let layer=a.layers[i],sprite=layer.sprite,k=WalkPacket.body(i),art=WalkPacket.inspect(i)
            guard layer.host.isVisible,let body=sprite.hitBody,sprite.texture != nil,
                  d[k]>0,d[k]==sprite.key,layer.ticket==Int(d[WalkPacket.ticket(i)]) else{return "missing live panel \(i)"}
            for region in masks {
                let hit=layer.last.intersection(region)
                if hit.isEmpty {continue}
                maskChecks+=1
                let local=hit.offsetBy(dx:-layer.last.minX,dy:-layer.last.minY)
                guard GameClip.fullyCovered(local,by:sprite.gameMask) else{return "unmasked panel \(i)"}
            }
            let value=Int(a.engine.send(69,[Double(i),Double(mode.rawValue),Double(day.target?.token.id ?? 0)]))
            guard value>=0 else{return "rejected mode diagnostic \(i)"}
            func flag(_ bit:Int)->Int {(value>>bit)&1}
            let pace=value&1023,watching=flag(11)
            if mode == .work {
                guard flag(16)==1 else{return "writing fixture not recognized"}
                if phase==0 {quietPace=min(quietPace,pace)} else {activePace=max(activePace,pace)}
                if flag(10)==1 {lifts.insert(i)}
            }
            if video || mode == .game {
                if hidden {
                    guard watching==0,day.target==nil || flag(15)==1 else{return "still watching covered video"}
                } else if flag(14)==0 {return "visible window reported hidden or unknown"}
            }
            let covered=GameClip.fullyCovered(body,by:sprite.gameMask)
            // A few visible pixels below the protected window are not a
            // visible companion. Require one complete unmasked body per lane.
            if !painted.contains(i) && !sprite.gameMask.contains(where:{!$0.intersection(body).isEmpty}) &&
                Self.hasInk(sprite,body) {
                painted.insert(i)
                print("mode-scene unobstructed",stamp(t),i,"body",body.size)
            }
            let friend=flag(17)==1 && d[k+17]==1 && sprite.gameMask.isEmpty
            let state=[Int(d[art]),Int(d[art+1]),Int(d[k+18]),Int(d[k+16]),Int(d[WalkPacket.indoor(i)]),
                       Int(d[k+17]),covered ? 1:0,flag(10),watching,flag(12),flag(13),friend ? 1:0]
            if sample || states[i] != state {
                print("mode-scene sample",stamp(t),cues[phase].name,i,Int(d[k+1]),Int(d[k+2]),
                      state[0],state[1],state[2],state[3],state[4],state[5],state[6],pace,
                      state[7],state[8],state[9],state[10],state[11])
                states[i]=state
            }
            if placed && state[5]==1 && sprite.gameMask.isEmpty {
                seenGreet=true
                if friend && ([4,6].contains(state[0]) || (12...32).contains(state[0]) ||
                              (state[0]==0 && [2,3].contains(state[1]))) && Self.hasInk(sprite,body) {
                    seenGesture=true
                }
            }
        }
        frames+=1
        observed.insert(phase)
        return nil
    }

    func run(_ q:Inspection,_ t:Double,_ now:Double) {
        let a=q.a
        if let failure {finish(q,failure);return}
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              a.data[57]==0,a.model.info.people.count==count,a.model.info.people.allSatisfy(\.sample) else{
            finish(q,"lost isolated samples or core failure");return
        }
        if q.args.contains("--record") && q.movie==nil {finish(q,"own-window recording unavailable");return}
        if t>=duration {
            if observed.count != cues.count || painted.count != count {finish(q,"incomplete phases or body pixels")}
            else if mode == .work && (quietPace>350 || activePace<700) {finish(q,"missing pace contrast")}
            else if greet && (!placed || !seenGreet || !seenGesture) {finish(q,"no clear game gesture during encounter")}
            else {finish(q)}
            return
        }
        guard let work=a.desktop.work.first,work.width>=940,work.height>=500,!a.panel.isVisible,
              a.layers.count>=count,(0..<count).allSatisfy({a.data[WalkPacket.body($0)]>0}) else{
            if phase>=0 || t>3 {finish(q,"need visible sample panels on a 940 x 500 pt display")}
            return
        }
        if phase<0 || (phase+1<cues.count && t-started>=cues[phase+1].at) {
            advance(q,t,now,work);return
        }
        if mode == .work && phase==0 {a.desktop.qaIdle=24+t-started}
        // Wait for one full inventory and activity refresh after a reorder.
        guard t-changed>=0.25 else{return}
        if greet && !placed {
            let reply=a.engine.send(68,[now])
            if reply<0 {finish(q,"greeting fixture rejected");return}
            if reply==1 {placed=true;print("mode-scene greeting",stamp(t))}
            return
        }
        if let error=inspect(q,t) {finish(q,error)}
    }
}
#endif
