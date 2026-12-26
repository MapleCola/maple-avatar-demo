#if QA
import AppKit

// --qa 20 --count 2 --conversation-study --quiet-scene [--conversation-seed 1] [--record] <prefix>
// The two actors, their cached poses and their local albums belong to the
// existing isolated session. Do not capture or export any picture or name.
final class ConversationStudy {
    private var configured=false
    private var seed=1
    private var start:Double?
    private var nextProbe=0.0
    private var first:Int?
    private var opened:Double?,answered:Double?,overlapEnd:Double?,gone:Double?
    private var frames=[0,0],both=0
    private var tickets=[Double]()
    private let proof=WalkPacket.size+1+8*WalkPacket.maxPets

    private func finish(_ q:Inspection,_ error:String?=nil) {
        q.stop=true
        if let error {print("conversation-study FAIL",error)}
        print("conversation-study verdict",error==nil,"seed",seed,"frames",frames,"together",both)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async {q.a.quit()}}
    }

    // Inspect only the same live AppKit SpriteView as the walking panel.
    // A blank speech panel or a valid managed texture alone does not pass.
    // Inside the rounded border the 28 x 26 centre has a solid backdrop
    // until the ordinary icon compositor adds the speaker's miniature.
    private func paintedIcon(_ o:Overlay)->Bool {
        let s=o.sprite
        guard o.host.isVisible,s.texture != nil,s.z>0,let body=s.hitBody,
              let c=CGContext(data:nil,width:28,height:26,bitsPerComponent:8,bytesPerRow:112,
                              space:rgba,bitmapInfo:bgra) else{return false}
        let x=s.origin.x+(s.right ? -8:8)*s.z,y=body.minY-36*s.z
        let area=CGRect(x:x-14*s.z,y:y-13*s.z,width:28*s.z,height:26*s.z)
        guard s.bounds.contains(area),!s.gameMask.contains(where:{$0.intersects(area)}) else{return false}
        c.clear(CGRect(x:0,y:0,width:28,height:26))
        c.translateBy(x:14-x/s.z,y:13+y/s.z)
        c.scaleBy(x:1/s.z,y:-1/s.z)
        s.paint(c)
        return withExtendedLifetime(c) {
            guard let p=c.data?.assumingMemoryBound(to:UInt8.self) else{return false}
            var opaque=0,changes=0
            for i in stride(from:0,to:28*26*4,by:4) where p[i+3]>160 {
                opaque+=1
                if i>=4 && i%112 != 0 && p[i-1]>160 &&
                    (abs(Int(p[i])-Int(p[i-4]))>7 || abs(Int(p[i+1])-Int(p[i-3]))>7 ||
                     abs(Int(p[i+2])-Int(p[i-2]))>7) {changes+=1}
            }
            return opaque>540 && changes>=5
        }
    }

    private func reason(_ code:Int)->String {
        switch code {
        case -2:return "no different live picture in a matching category and equipment slot"
        case -3:return "insufficient floor space"
        case -4:return "this encounter offered a game"
        case -5:return "no live mutual topic or pair interrupted"
        case -6:return "no matching reply from the listener on this draw"
        case -7:return "album, category or picture no longer matches"
        default:return "requires two isolated walking samples in free mode"
        }
    }

    func run(_ q:Inspection,_ t:Double) {
        let a=q.a
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
              a.model.info.people.count==2,a.model.info.people.allSatisfy(\.sample),
              let n=q.args.firstIndex(of:"--count"),n+1<q.args.count,q.args[n+1]=="2"
        else {finish(q,reason(-1));return}
        guard t < (Double(q.args[2]) ?? 18)-0.15 else {finish(q,"timeout waiting for both cached seats, albums and painted replies");return}
        if !configured {
            configured=true
            if let i=q.args.firstIndex(of:"--conversation-seed") {
                guard i+1<q.args.count,let value=Int(q.args[i+1]),(1...1_000_000).contains(value)
                else {finish(q,"invalid seed");return}
                seed=value
            }
            if q.args.contains("--record") && q.movie==nil {finish(q,"own-window recording unavailable");return}
            guard a.data.count==WalkPacket.size else {finish(q,"another QA tail is active");return}
            a.data.append(contentsOf:[Double](repeating:0,count:1+9*WalkPacket.maxPets))
            a.conceal()
            a.model.all(true)
            a.model.day.setHomeVisible(false)
            a.model.adjustWalk(size:125,faces:true)
            a.desktop.nextRead=0
            return
        }
        let d=a.data
        guard d.count>=proof+WalkPacket.maxPets,d[57]==0 else {finish(q,"engine error or short QA packet");return}
        let lanes=[0,1]
        let current=lanes.map {d[WalkPacket.ticket($0)]}
        guard a.layers.count>=2,current.allSatisfy({$0>0}),
              lanes.allSatisfy({d[WalkPacket.body($0)]>0 && a.layers[$0].host.isVisible})
        else {if start != nil {finish(q,"one panel vanished")};return}
        guard let start else {
            guard t>0.9,t>=nextProbe,a.desktop.hasInventory,
                  lanes.allSatisfy({d[WalkPacket.body($0)+18]==0 && d[WalkPacket.body($0)+21]==0}) else{return}
            nextProbe=t+0.15
            let result=Int(a.engine.send(207,[Double(seed)]))
            if result==0 {return}
            guard result==1 || result==3 else {finish(q,reason(result));return}
            self.start=t;first=(result>>1)&1;tickets=current
            print("conversation-study seated",t,"opener",first ?? -1,"seed",seed)
            return
        }
        guard let first,current==tickets else{finish(q,"lane owner changed");return}
        let reply=1-first
        let flags=Int(a.engine.send(207))
        guard flags>=0 else {finish(q,reason(flags));return}
        guard flags&3==1+first*2 else {finish(q,"turn changed");return}
        guard lanes.allSatisfy({ lane in
            let k=WalkPacket.body(lane),v=a.layers[lane].sprite
            guard let body=v.hitBody else{return false}
            return d[k+16]==1 && d[k+17]==1 && d[k+18]==0 && d[k+21]==0 &&
                d[WalkPacket.inspect(lane)]==7 && d[WalkPacket.inspect(lane)+2]<0 &&
                v.key==d[k] && !a.layers[lane].passingBehind &&
                !v.gameMask.contains(where:{$0.intersects(body)}) && ModeSceneCheck.hasInk(v,body)
        }),d[1]<d[25],d[4]==1,d[28]==0 else {finish(q,"lost seated bodies, opposing gaze or texture");return}
        let shown=lanes.map {d[proof+$0]==2}
        for lane in lanes {
            if d[proof+lane]>2 {finish(q,"wish or foreign speech picture");return}
            if !shown[lane] {continue}
            let mark=d[WalkPacket.thought(lane)]
            guard mark==(frames[lane]==0 ? 3:1),paintedIcon(a.layers[lane])
            else {finish(q,"unpainted picture, repeat receipt or wrong speech mark");return}
            frames[lane]+=1
        }
        if shown[first] && opened==nil {
            guard !shown[reply],flags&4 != 0,flags&8==0 else {finish(q,"no unique first receipt");return}
            opened=t
            print("conversation-study first receipt",t,"lane",first)
        }
        if shown[reply] && answered==nil {
            guard let opened,shown[first],flags&12==12,(0.40...0.82).contains(t-opened)
            else {finish(q,"reply missing its visible prompt, receipt or timing");return}
            answered=t
            print("conversation-study reply receipt",t,"lane",reply,"delay",t-opened)
        }
        if shown[first] && shown[reply] {both+=1;overlapEnd=t}
        if opened != nil && answered==nil && !shown[first] {finish(q,"prompt ended before any answer");return}
        if let answered,!shown[0],!shown[1] {
            if gone==nil {gone=t}
            if let gone,t-gone>=0.18 {
                guard let overlapEnd,overlapEnd-answered>=0.16,both>=3,flags&12==12
                else {finish(q,"two pictures did not remain visible together");return}
                print("conversation-study PASS separate matching own pictures","overlap",overlapEnd-answered,"elapsed",t-start)
                finish(q)
            }
        }
    }
}
#endif
