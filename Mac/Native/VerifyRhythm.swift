#if QA
import AppKit

// Drive the packaged engine before the normal timer and window survey start.
// One invented display, two local sample robots and a clock in 25 ms steps.
final class RhythmCheck {
    private struct Failure:Error {let reason:String}
    private let app:WalkApp
    private var now=4200.0
    private var count=2
    private var d:[Double] {app.data}
    private var failures=0
    private let floor=900.0
    init(_ app:WalkApp) {self.app=app}

    func run()->Never {
        do {
            guard app.testing && app.isolated && app.desktop.synthetic && !WindowRules.shared.persists &&
                  app.model.info.people.count==2 && app.model.info.people.allSatisfy(\.sample)
            else {throw Failure(reason:"isolated samples required")}
            try activity()
            try rest()
            for bond in 0...2 {
                do {try corners(bond)}
                catch let f as Failure {check(false,"bond \(bond) \(f.reason)")}
            }
        } catch let f as Failure {check(false,f.reason)}
        catch {check(false,"engine")}
        app.engine.send(15)
        print("rhythm verdict",failures==0)
        exit(failures==0 ? 0:1)
    }

    private func check(_ ok:Bool,_ name:String) {
        if !ok {failures+=1}
        print("rhythm",ok ? "PASS":"FAIL",name)
    }

    private func advance(_ idle:Int,loading:Bool=false) throws {
        now+=0.025
        let packet:[Double]=[Double(idle),0,1,0,0,0,0,0, 0,0,1800,floor,0,0,1800,960, 0,1,0,0]
        guard app.engine.send(2,packet)>0 else {throw Failure(reason:"desktop packet")}
        app.data[0]=now
        guard app.engine.frame(&app.data) && d[57]==0 else {throw Failure(reason:"simulation frame")}
        if !loading && (d[0]<=0 || (count==2 && d[24]<=0)) {throw Failure(reason:"missing robot")}
    }

    private func setup(_ members:Int,walk:Int,life:Int,travel:Int=0) throws {
        count=members
        app.engine.send(15)
        app.engine.clear()
        frames.removeAll()
        guard app.engine.send(1,[Double(count)])>0 else {throw Failure(reason:"samples")}
        app.model.refresh()
        guard app.model.info.people.count==count && app.model.info.people.allSatisfy(\.sample) else {
            throw Failure(reason:"sample roster")
        }
        for lane in (0..<count).reversed() {
            app.model.select(lane)
            app.model.edit { p in
                p.trait=0;p.speed=100;p.size=65;p.walk=walk;p.life=life;p.jump=travel;p.climb=travel
            }
        }
        for _ in 0..<500 {
            try advance(0,loading:true)
            if d[56]==0 && d[0]>0 && (count==1 || d[24]>0) {return}
            Thread.sleep(forTimeInterval:0.002)
        }
        throw Failure(reason:"loading samples")
    }

    private struct Walk {
        var distance=0.0,moving=0,samples=0
        var fraction:Double {Double(moving)/Double(samples)}
    }

    private func measured(_ seconds:Int,step:Int=1) throws->Walk {
        var result=Walk()
        for _ in 0..<3 {
            try setup(1,walk:2,life:0)
            for i in 0..<(59*40) {
                let before=d[1]
                let age=seconds==0 ? 0:(i%(seconds*40))/step*step*25
                try advance(age)
                guard d[23]==0 && d[18]==0 && d[21]==0 else {throw Failure(reason:"walking floor")}
                if i<6*40 {continue}
                let distance=abs(d[1]-before)
                if distance>0.01 {result.moving+=1}
                result.distance+=distance
                result.samples+=1
            }
        }
        print("rhythm walk",seconds,"step",step,"moving",result.fraction,"distance",result.distance)
        return result
    }

    private func activity() throws {
        let busy=try measured(0),regular=try measured(4),slow=try measured(15),quiet=try measured(59)
        let repeated=try measured(4,step:10)
        check(busy.distance>regular.distance && regular.distance>slow.distance && slow.distance>quiet.distance,
              "input intervals change distance")
        check(busy.fraction>quiet.fraction && regular.fraction>slow.fraction && quiet.fraction>0,
              "frequent activity increases walking time")
        check(abs(repeated.fraction-regular.fraction)<0.12 &&
              abs(repeated.distance-regular.distance)<regular.distance*0.18,"repeated samples preserve cadence")
    }

    // Only the sample robot's own immutable 300x300 texture, before compositing.
    // Inspect both the face and the boots. Metadata alone misses stale textures.
    private struct Pixels {
        let boots,face:Data
        let closed:Bool
    }
    private struct Seat {
        let x,y:Double
        let pixels:Pixels
    }
    private var frames=[Double:Pixels]()
    private func texture(_ lane:Int) throws->Pixels {
        let key=d[lane*24]
        if let saved=frames[key] {return saved}
        guard let image=app.engine.texture(key,lane)?.image,image.width==300,image.height==300,
              let bytes=image.dataProvider?.data,CFDataGetLength(bytes)==360000,
              let pixel=CFDataGetBytePtr(bytes) else{throw Failure(reason:"sample texture")}
        // E06.0, E06.1 and E06.2 all report expression 6; only the second is closed.
        var closed=true
        for x in [134,156] {
            let upper=(154*300+x)*4,lower=(156*300+x)*4
            if pixel[upper+3] != 255 || pixel[lower+3] != 255 ||
               pixel[upper+1] != 0x40 || pixel[lower+1]<0xd0 {closed=false}
        }
        let value=Pixels(boots:Data(bytes:pixel+180*1200,count:32*1200),
                         face:Data(bytes:pixel+145*1200,count:21*1200),closed:closed)
        frames[key]=value
        return value
    }

    private func closed(_ lane:Int) throws->Bool {
        guard d[lane*24+16]==1 && d[64+lane*5]==7 && d[65+lane*5]==6 else{return false}
        return try texture(lane).closed
    }

    private func anchors() throws->[Seat] {
        try (0..<2).map {i in Seat(x:d[24*i+1],y:d[24*i+2],pixels:try texture(i))}
    }

    private func seated(_ pair:[Seat],_ stage:String,_ tick:Int,neutral:Bool=true,lane:Int?=nil) throws {
        for i in 0..<2 where lane==nil || lane==i {
            let k=24*i,t=64+5*i,ref=pair[i],image=try texture(i)
            guard d[k+16]==1 && d[t]==7 && d[k+21]==0 && d[k+18]==0 &&
                    d[k+1]==ref.x && d[k+2]==ref.y && ref.pixels.boots==image.boots &&
                    (!neutral || (d[t+1]==0)==(image.face==ref.pixels.face)) else {
                print("rhythm seat",stage,tick,i,"art",d[t],"expression",d[t+1],"seat",d[k+16],
                      "anchor",ref.x,ref.y,"actual",d[k+1],d[k+2],"body",image.boots==ref.pixels.boots)
                throw Failure(reason:"\(stage) seated frame \(tick) lane \(i)")
            }
        }
    }

    private func rest() throws {
        try setup(2,walk:5,life:3)
        var onset=0,both=0,open=0,run=0,longest=0,early=0
        var seats:[Seat]?
        for i in 0..<(140*40) {
            let ms=i*25
            try advance(ms)
            let resting=d[23]==1 && d[47]==1
            guard d[23]==d[47] else {throw Failure(reason:"both see the same idle time")}
            if resting && onset==0 {onset=ms}
            let asleep=try closed(0) && closed(1)
            run=asleep ? run+1:0
            if seats==nil && resting && d[16]==1 && d[40]==1 {seats=try anchors()}
            if let seats {try seated(seats,"rest",i,neutral:false)}
            if ms<120000 {early=max(early,run);continue}
            if asleep {both+=1} else if d[16]==1 && d[40]==1 {open+=1}
            longest=max(longest,run)
        }
        print("rhythm rest begins ms",onset,"simultaneous closed ms",both*25,"longest ms",longest*25)
        check((60000...60500).contains(onset) && early<20,"one minute rest before prolonged sleep")
        check(longest>=40 && open>0,"both seated with closed eyes and reopening")
        check(seats != nil,"resting bodies and anchors stay seated until wake")
        var returned:Int?,start=[0.0,0.0],moved=[Int](repeating:-1,count:2)
        for tick in 0..<(12*40) {
            try advance(0)
            if returned==nil && d[23]==0 && d[47]==0 {returned=tick;start=[d[1],d[25]]}
            guard let first=returned else{continue}
            for lane in 0..<2 where moved[lane]<0 {
                if abs(d[lane*24+1]-start[lane])>0.1 {moved[lane]=(tick-first)*25}
            }
            if moved.allSatisfy({$0>=0}) {break}
        }
        print("rhythm wake first nonidle ms",(returned ?? -1)*25,"resumed ms",moved)
        check(returned.map{$0<=16}==true && moved.allSatisfy({$0>=350 && $0<12000}),
              "both wake then resume without teleporting")
        try setup(2,walk:5,life:0)
        var plain=true
        for i in 0..<240 {
            try advance(124000+i*25)
            if i>=40 {plain=plain && d[23]==1 && d[47]==1 && d[16]==0 && d[40]==0 && d[65] != 6 && d[70] != 6}
        }
        check(plain,"lifestyle off suppresses sleep art")
    }

    private func sittingTap(_ pair:[Seat]) throws {
        app.engine.send(14,[1])
        let x=d[1],y=d[2]-32*d[3]
        guard app.engine.send(7,[0,x,y,now])>0 else {throw Failure(reason:"seated press")}
        for i in 0..<2 {
            try advance(0)
            try seated(pair,"press",i)
        }
        app.engine.send(9,[0,x,y,now])
        var reply=false,returned=false
        for i in 0..<120 {
            if i<16 {Thread.sleep(forTimeInterval:0.001)}
            try advance(0)
            try seated(pair,"tap",i)
            if d[19]==1 && [1.0,2.0,5.0].contains(d[65]) {reply=true}
            if reply && d[19]==0 && d[65]==0 {returned=true}
        }
        check(returned,"tap changes face then restores the same seat")
        var resting=false,asleep=false,wake=false
        for i in 0..<520 {
            let age=i<120 ? 61000+i*25:i<440 ? 121000+(i-120)*25:0
            try advance(age)
            try seated(pair,"corner idle",i)
            if i<120 && d[23]==1 && d[47]==1 {resting=true}
            if i>=120 && i<440,try closed(0),try closed(1) {asleep=true}
            if i>=440 && d[23]==0 && d[47]==0 && d[65]==0 && d[70]==0 {wake=true}
        }
        check(resting && asleep && wake,"seated through idle sleep and return to corner")
    }

    private func corners(_ bond:Int) throws {
        try setup(2,walk:5,life:3,travel:3)
        app.model.info.bond=bond
        app.model.edit {_ in}
        guard app.model.info.bond==bond else {throw Failure(reason:"bond setting")}
        let start=now
        var apart:[Seat]?,together:[Seat]?
        var settled=0.0,left=[false,false]
        var previous=0,replies=[Int](),duration=0,recovered=0
        let expected=[[2,1,1,2,2,1],[4,4,4,5,4,4],[5,5,2,5,5,2]][bond]
        for tick in 0..<(130*40) {
            if tick%8==0 {Thread.sleep(forTimeInterval:0.001)}
            try advance(0)
            let low=min(d[1],d[25]),high=max(d[1],d[25])
            let both=d[16]==1 && d[40]==1
            if apart==nil && low<150 && high>1650 && both && d[65]==0 && d[70]==0 {
                let seats=try anchors()
                try seated(seats,"apart",tick)
                check(now-start>=12,"separate corner seats \(bond)")
                print("rhythm corners",bond,"rest s",now-start,"positions",d[1],d[25])
                apart=seats
                settled=now
                if bond==0 {try sittingTap(seats)}
                continue
            }
            guard let apart else {continue}
            if together==nil {
                if d[17]==0 && d[41]==0 {
                    for i in 0..<2 where !left[i] {
                        if now-settled>=29.95 && (d[64+i*5]==2 || d[64+i*5]==3) {left[i]=true}
                        else {try seated(apart,"waiting",tick,lane:i)}
                    }
                    continue
                }
                guard (high<300 || low>1500) && high-low<200 && high>low && left.contains(true) &&
                        d[65]==0 && d[70]==0 else {
                    print("rhythm start",bond,tick,d[1],d[25],"art",d[64],d[69],
                          "faces",d[65],d[70],"reaction",d[17],d[41],"left",left)
                    throw Failure(reason:"adjacent neutral seats")
                }
                // Reuse each robot's original neutral pixels. Only its X can
                // change, and only after a genuine walk to join the other.
                together=(0..<2).map {i in
                    Seat(x:left[i] ? d[24*i+1]:apart[i].x,y:apart[i].y,pixels:apart[i].pixels)
                }
                print("rhythm corners",bond,"greeting s",now-start,"positions",d[1],d[25])
            }
            guard let together else {continue}
            try seated(together,"greeting",tick)
            if d[17]==0 && d[41]==0 {
                if d[65]==0 && d[70]==0 {recovered+=1}
                if recovered>=20 {break}
                continue
            }
            duration+=1
            guard d[65]==0 || d[70]==0 else {throw Failure(reason:"two simultaneous replies")}
            let face=Int(d[65]-d[70])
            if face != 0 && face != previous {replies.append(face)}
            previous=face
        }
        let sequence=expected.enumerated().map {$0.offset%2==0 ? $0.element : -$0.element}
        let seconds=Double(duration)/40
        print("rhythm turns",bond,"elapsed s",seconds,"replies",replies,"neutral",recovered)
        check(replies==sequence && abs(seconds-[8.1,7.2,9.0][bond])<0.1 && recovered>=20,
              "six alternating seated replies and neutral return \(bond)")
    }
}
#endif
