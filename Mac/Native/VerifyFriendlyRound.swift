#if QA
import AppKit

// --qa 14 --friendly-round [--friendly-chat | --friendly-cover | --friendly-drag] <destination>
// --qa 16 --friendly-round --friendly-brief <destination> (body cover before reveal)
// --qa 75 --friendly-round --friendly-reunion <destination> (30s quiet interval and both free)
// Two isolated sample robots. Paint their own SpriteViews into memory. Never
// read the screen, post an event to the system or use a signed-in character.
final class FriendlyRoundCheck {
    private var configured=false, began:Double?, firstReveal:Double?
    private var speaker:Int?,askedAt:Double?,answeredAt:Double?,lastBoth:Double?
    private var togetherFrames=0
    private var signs=[Int](), target:CGPoint?, originalX=0.0
    private var covered=false, released=false, showedResult=false, revealed=false
    private var dragCount=0,dragBegan=0.0,interruptedAt=0.0
    private var encounters=0.0,rolls=0.0,chatBegan:Double?
    private var choices=0,pausedAt:Double?,delay=0.0

    private func finish(_ q:Inspection,_ error:String?=nil) {
        q.stop=true
        if let error {print("friendly-round FAIL",error)}
        print("friendly-round verdict",error==nil,"signs",signs,
              "result",showedResult,"covered",covered,"released",released)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async {q.a.quit()}}
    }

    // The interior is a 28-source-pixel device glyph. White padding alone,
    // a clipped bubble, or just a valid data packet cannot pass this check.
    private func ink(_ o:Overlay)->Int {
        let v=o.sprite
        guard o.host.isVisible,v.texture != nil,v.z>0,let body=v.hitBody,
              let c=CGContext(data:nil,width:32,height:32,bitsPerComponent:8,bytesPerRow:128,
                              space:rgba,bitmapInfo:bgra) else{return -1}
        let x=v.origin.x+(v.right ? -8:8)*v.z,y=body.minY-36*v.z
        c.clear(CGRect(x:0,y:0,width:32,height:32))
        c.translateBy(x:16-x/v.z,y:16+y/v.z)
        c.scaleBy(x:1/v.z,y:-1/v.z)
        v.paint(c)
        guard let bytes=c.data?.assumingMemoryBound(to:UInt8.self) else{return -1}
        var yellow=0
        for i in stride(from:0,to:32*32*4,by:4) where bytes[i+3]>175 {
            let b=Int(bytes[i]),g=Int(bytes[i+1]),r=Int(bytes[i+2])
            if r>170 && g>90 && r>b+42 && g>b+18 {yellow+=1}
        }
        return yellow
    }

    // Move away and back twice using the same app-local mouse path. The
    // first return stays in range *past* the quiet interval. Only a fresh
    // second encounter and a real new greeting roll can start the QA chat.
    private func reunionStep(_ q:Inspection,_ now:Double,_ status:Int,_ marks:[Int]) {
        let a=q.a,d=a.data
        if dragCount==0 {
            guard status==1,marks==[2,2] else {finish(q,"lost the live reveal before drag");return}
            originalX=d[1];encounters=d[54];rolls=d[55];interruptedAt=now
        } else {
            guard !marks.contains(2),status<=1 else {finish(q,"old hands or score after drag");return}
            if dragCount==4,d[54]==encounters+2 {
                guard released,!a.layers[0].sprite.held,d[18]==0,abs(d[1]-originalX)<3
                else {finish(q,"second return failed to land at the original spot");return}
                guard d[55]==rolls+1 else {finish(q,"new encounter did not roll exactly once");return}
                guard a.engine.send(58,[now,3])==1 else {finish(q,"new chat fixture rejected");return}
                chatBegan=now
                print("friendly-round PASS new encounter and roll, QA selects friendship and chat response")
                return
            }
            guard status==0,d[17]==0,d[41]==0,d[55]==rolls,d[54]<=encounters+1
            else {finish(q,"old game resumed or rerolled during the quiet return");return}
            if now-interruptedAt>2.5 && d[54] != encounters+1 {
                finish(q,"no quick encounter after the first return");return
            }
        }
        if let end=target {
            guard now-dragBegan>=0.24 else{return}
            let expected=originalX-(dragCount%2==1 ? 192:0)
            guard d[18]==6,abs(d[1]-expected)<2 else {finish(q,"reunion grip displacement");return}
            q.mouse(.leftMouseUp,end)
            target=nil;released=true
            return
        }
        if dragCount>0 {
            guard !a.layers[0].sprite.held else {finish(q,"grip remained active");return}
            guard d[18]==0,now-dragBegan>=0.62 else{return}
            let expected=originalX-(dragCount%2==1 ? 192:0)
            guard abs(d[1]-expected)<3 else {finish(q,"drop was not preserved");return}
            if dragCount==2 {
                guard now-interruptedAt>=30.75 else{return}
                // A busy participant can legitimately defer or skip the roll.
                // Keep checking the quiet return until a free interval.
                let ready=a.engine.send(58,[now,6])
                guard ready>=0 else {finish(q,"missing reunion availability");return}
                if ready==0 {return}
                print("friendly-round PASS quick return stayed unpaired past cooldown, no hands, score or reroll, both free",
                      now-interruptedAt,"seconds since drag")
            }
            if dragCount==4 {return}
        }
        guard let point=q.pointForPet(0) else {finish(q,"missing reunion drag source");return}
        let x=originalX-(dragCount%2==0 ? 192:0)
        let end=CGPoint(x:point.x+x-d[1],y:point.y)
        q.mouse(.leftMouseDown,point)
        q.mouse(.leftMouseDragged,end)
        guard a.layers[0].sprite.held else {finish(q,"reunion drag rejected");return}
        dragCount+=1;dragBegan=now;target=end;released=false
    }

    // Unlike the clipped-hand test, cover only one body during wind-up.
    // Feed no pause, clock or sign into the engine. Read back the original
    // pair and compare its choices with the actual later hand packets.
    private func briefFailure(_ q:Inspection,_ now:Double,_ t:Double,_ status:Int,
                              _ marks:[Int],_ cues:[Int])->String? {
        let a=q.a,d=a.data,state=Int(a.engine.send(58,[now,5]))
        guard state>0,d[17]==1,d[41]==1,d[4]==1,d[28]==0 else{return "lost the original facing pair"}
        if choices==0 {choices=state&2047}
        guard choices==state&2047 else{return "choices changed while hidden"}
        let first=a.layers[0],second=a.layers[1]
        if t>=2.2 && !covered && !q.lake.isVisible {
            let k=WalkPacket.ink(0)
            let body=CGRect(x:d[k],y:d[k+1],width:d[k+2],height:d[k+3])
            q.lake.setFrame(flip(body.insetBy(dx:-10,dy:-18).integral,a.desktop.ceiling),display:true)
            q.lake.orderFrontRegardless()
            a.desktop.nextRead=0
        }
        if state&2048 != 0 {
            guard status==1,marks==[0,0],delay==0 else{return "hands or score while paused"}
            if !covered {
                guard q.lake.isVisible,first.passingBehind,!second.passingBehind,
                      let body=first.sprite.hitBody,GameClip.fullyCovered(body,by:first.sprite.gameMask)
                else {return "missing one-body window mask"}
                covered=true;pausedAt=t
            }
            if let pausedAt,t-pausedAt>=0.5,q.lake.isVisible {
                q.lake.orderOut(nil)
                a.desktop.nextRead=0
            }
        } else if let pausedAt,delay==0 {
            delay=Double(state>>12)/1000
            guard !q.lake.isVisible,!first.passingBehind,!second.passingBehind,
                  (0.49...1.2).contains(delay),abs(t-pausedAt-delay)<0.01
            else {return "incorrect pause duration or mask still applied"}
            print("friendly-round PASS brief cover lifted, same facing pair and choices",choices,"pause",delay)
        }
        if marks.contains(2) {
            guard delay>0,cues[0]*100+cues[1]==choices,t>=3.09+delay,
                  firstReveal != nil || t<=3.4+delay else{return "hands changed or wrong resumed clock"}
        }
        if status>1 && t<4.49+delay {return "result ignored pause"}
        return nil
    }

    func step(_ q:Inspection,_ now:Double) {
        let a=q.a,d=a.data
        let chat=q.args.contains("--friendly-chat")
        let reunion=q.args.contains("--friendly-reunion")
        let brief=q.args.contains("--friendly-brief")
        let cover=q.args.contains("--friendly-cover"),drag=q.args.contains("--friendly-drag")
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              a.model.info.people.count==2,a.model.info.people.allSatisfy(\.sample),[chat,cover,drag,reunion,brief].filter({$0}).count<=1
        else {finish(q,"need two isolated samples and one scenario");return}
        guard now-q.began<(Double(q.args[2]) ?? 14)-0.12 else {finish(q,"timeout");return}
        guard d[57]==0 else {finish(q,"engine error");return}
        if !configured {
            configured=true
            a.conceal()
            for i in [1,0] {
                a.model.select(i)
                a.model.edit {p in p.walk=0;p.jump=3;p.climb=0;p.life=3}
            }
            a.model.adjustWalk(size:100,faces:true)
            if cover || brief {
                q.lake.styleMask = .borderless
                q.lake.hasShadow=false
                a.desktop.qaGameWindows=[q.lake.windowNumber]
            }
            a.desktop.nextRead=0
            return
        }
        guard a.layers.count>=2,d[0]>0,d[24]>0,a.layers[0].host.isVisible,a.layers[1].host.isVisible
        else {if began != nil {finish(q,"a visible sample disappeared")};return}
        guard let start=began else {
            guard now-q.began>0.7,a.model.info.useFaceEmotes else{return}
            let result=a.engine.send(58,brief ? [now,4]:reunion ? [now,2]:chat ? [now,1]:[now])
            if result<0 {finish(q,"failed to prepare native hands or sample pair");return}
            if result==1 {began=now;print("friendly-round ready",brief ? "brief":reunion ? "reunion":cover ? "cover":drag ? "drag":chat ? "chat":"play")}
            return
        }
        let t=now-start,code=Int(a.engine.send(58)),status=code&7
        guard code>=0 else {finish(q,"fixture unavailable");return}
        let marks=[Int(d[WalkPacket.thought(0)]),Int(d[WalkPacket.thought(1)])]
        let cues=(0..<2).map { -Int(d[WalkPacket.thought($0)+WalkPacket.maxPets]) }
        let faces=(0..<2).map { Int(d[WalkPacket.inspect($0)+1]) }
        func visiblePair()->Bool {
            (0..<2).allSatisfy { lane in
                let layer=a.layers[lane],sprite=layer.sprite
                guard layer.host.isVisible,let rect=sprite.hitBody,sprite.texture != nil,
                      !sprite.gameMask.contains(where:{!$0.intersection(rect).isEmpty}) else{return false}
                return ModeSceneCheck.hasInk(sprite,rect)
            }
        }
        if marks.contains(2) && t<3.05 {finish(q,"a hand appeared before the reveal");return}
        if brief,status>0,let error=briefFailure(q,now,t,status,marks,cues) {finish(q,error);return}
        if reunion && revealed && chatBegan==nil {
            reunionStep(q,now,status,marks)
            return
        }
        if chat || chatBegan != nil {
            guard status<=1,!marks.contains(2) else {finish(q,"chat showed a hand or a result");return}
            if reunion && (d[54] != encounters+2 || d[55] != rolls+1 || status==1 && code>>5 != 3) {
                finish(q,"changed encounter or response during the new chat");return
            }
            // The isolated pair has both real faces. Inspect the accepted
            // drawings after the invitation instead of requiring duplicate
            // portrait bubbles or a silent gap between the two expressions.
            if status==1,now-(chatBegan ?? start)>=1.9 {
                guard marks==[0,0],code&24==0 else{finish(q,"unexpected second portrait");return}
                if let lane=faces.firstIndex(of:5) {
                    guard speaker==nil || speaker==lane else{finish(q,"changed first face");return}
                    if speaker==nil {
                        guard faces[1-lane]==0,visiblePair() else{finish(q,"missing first face");return}
                        speaker=lane;askedAt=now
                    }
                    if faces[1-lane]==1 {
                        guard visiblePair() else{finish(q,"unpainted overlap");return}
                        if answeredAt==nil {answeredAt=now}
                        togetherFrames+=1;lastBoth=now
                    }
                } else if faces.contains(1) && answeredAt==nil {
                    finish(q,"reply before seeing the first face or only after it ended");return
                }
            }
            if status==0 && t>0.1 {
                guard let askedAt,let answeredAt,let lastBoth,
                      (0.43...0.78).contains(answeredAt-askedAt),lastBoth-answeredAt>=0.22,
                      togetherFrames>=3,d[17]==0,d[41]==0 else {finish(q,"missing overlap or stale partner");return}
                if let chatBegan {
                    guard now-chatBegan>=4.14 else {finish(q,"chat was cut short");return}
                    print("friendly-round PASS reunion chat finished",now-chatBegan,"seconds")
                }
                print("friendly-round PASS painted faces E05 to E01, delay",answeredAt-askedAt,
                      "overlap",lastBoth-answeredAt,"frames",togetherFrames,"no duplicate balloons")
                finish(q)
            }
            return
        }
        if drag {
            guard status<=1,!marks.contains(2) else {finish(q,"drag left a hand or result");return}
            if target==nil && t>=2.15 {
                guard status==1,let point=q.pointForPet(0) else {finish(q,"missing drag source");return}
                originalX=d[1]
                let end=CGPoint(x:point.x-144,y:point.y)
                q.mouse(.leftMouseDown,point)
                q.mouse(.leftMouseDragged,end)
                guard a.layers[0].sprite.held else {finish(q,"synthetic drag rejected");return}
                target=end
            } else if let end=target,!released,t>=2.48 {
                guard d[18]==6,abs(originalX-d[1]-144)<2 else {finish(q,"grip failed to move");return}
                q.mouse(.leftMouseUp,end)
                released=true
            } else if released,t>5.2 {
                guard status==0,d[17]==0,d[41]==0,!a.layers[0].sprite.held,d[18]==0,
                      abs(originalX-d[1]-144)<3 else {finish(q,"former partner pulled the guest back");return}
                print("friendly-round PASS direct drag cancels both hands and preserves the drop")
                finish(q)
            }
            return
        }
        if cover {
            guard status<=1 else {finish(q,"covered hand produced a result");return}
            if t>=2.25 && !q.lake.isVisible {
                let z=d[3],top=d[WalkPacket.ink(0)+1]
                let cap=CGRect(x:d[1]-43*z,y:top-64*z,width:86*z,height:52*z)
                q.lake.setFrame(flip(cap.integral,a.desktop.ceiling),display:true)
                q.lake.orderFrontRegardless()
                a.desktop.nextRead=0
            }
            if marks[0]==2 && marks[1]==2 && !covered {
                let first=a.layers[0],second=a.layers[1]
                guard !first.passingBehind,first.sprite.gameMask.count>=2,ink(first)==0,
                      !second.passingBehind,second.sprite.gameMask.count==1,ink(second)==0
                else {finish(q,"a clipped hand left an orphan sign or hid a body");return}
                covered=true
            }
            if t>5.2 {
                guard covered,status==0,d[17]==0,d[41]==0 else {finish(q,"missing clipped reveal or release");return}
                print("friendly-round PASS one native hand clipped, both withdrawn, no result")
                finish(q)
            }
            return
        }
        if marks.contains(2) {
            guard marks==[2,2],status==1,cues.allSatisfy({(9...11).contains($0)}),
                  code&24==0,signs.isEmpty || cues==signs else {finish(q,"hand timing or identity changed");return}
            if firstReveal==nil {
                signs=cues
                firstReveal=t
                guard ink(a.layers[0])>28,ink(a.layers[1])>28 else {finish(q,"missing native glyph pixels");return}
                print("friendly-round PASS simultaneous native hand pixels",signs)
            }
            if let firstReveal,t-firstReveal>0.45 {revealed=true}
        }
        if status>1 {
            guard revealed,signs.count==2 else {finish(q,"premature result");return}
            let expected=[[2,4,3],[3,2,4],[4,3,2]][signs[0]-9][signs[1]-9]
            guard status==expected else {finish(q,"incorrect result");return}
            if !showedResult,faces.allSatisfy({$0>0}) {
                let first=status==3 ? 0:1
                let matches=status==2 ? faces==[2,2] :
                    [9,2].contains(faces[first]) && [5,3].contains(faces[1-first])
                guard matches,marks==[0,0],code&24==0,visiblePair()
                else {finish(q,"winner or guest face mismatch");return}
                showedResult=true
                print("friendly-round PASS result matches both painted faces",faces)
            }
        }
        if status==0 && t>0.1 {
            guard revealed,showedResult,d[17]==0,d[41]==0,!marks.contains(2)
            else {finish(q,"round ended without both hands and reactions");return}
            finish(q)
        }
    }
}
#endif
