#if QA
import AppKit

// Drive the packaged engine before the normal timer and window survey start.
// One invented display, two local sample robots and a clock in 25 ms steps.
final class RhythmCheck {
    private struct Failure:Error {let reason:String}
    private let app:WalkApp
    private var ticks=0
    private var now:Double {4200+Double(ticks)/40}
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
            try cornerWake(apart().pair,sustained:true)
            try corners(afterTap:true)
            try corners(afterTap:false)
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
        ticks+=1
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
            app.model.edit(ticket:app.model.info.people[lane].ticket) { p in
                p.speed=100;p.size=65;p.walk=walk;p.life=life;p.jump=travel;p.climb=travel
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
        // Thought bubbles can produce many unique textures across greetings.
        if frames.count>=32 {frames.removeAll(keepingCapacity:true)}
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
    }

    // Genuine opposite corner seats on this 1,800-point display at 65%.
    // An ordinary lifestyle pause near either edge also uses the seat art.
    private func apart() throws->(pair:[Seat],settled:Int) {
        let start=ticks
        try setup(2,walk:5,life:3,travel:3)
        var settled:Int?
        for _ in 0..<(80*40) {
            try advance(0)
            let seatedAtEdges=min(d[1],d[25])==65 && max(d[1],d[25])==1735 &&
                d[16]==1 && d[40]==1 && d[20] == -1 && d[44] == -1
            guard seatedAtEdges else {
                if settled != nil {throw Failure(reason:"left corner during initial blink")}
                continue
            }
            // Simulation already runs while setup loads optional art. Start
            // the 30 s wait at contact, not after a blink has finished.
            if settled==nil {settled=ticks}
            guard let settled,d[65]==0 && d[70]==0 else {continue}
            let pair=try anchors()
            try seated(pair,"apart",ticks)
            print("rhythm opposite seats ms",(settled-start)*25,"neutral delay ms",(ticks-settled)*25)
            check(settled-start>=12*40 && pair.allSatisfy{$0.y==floor},"separate corner seats after grace")
            return (pair,settled)
        }
        throw Failure(reason:"no opposite corner seats")
    }

    private func walkingFrom(_ seat:Seat,_ lane:Int) -> Bool {
        let k=24*lane,x=d[k+1],art=d[64+5*lane]
        // At 150 pt/s a 25 ms step moves at most four whole pixels.
        return abs(x-seat.x)<=4 && abs(x-900)<abs(seat.x-900) &&
            d[k+2]==floor && d[k+16]==0 && (art==2 || art==3)
    }

    private func cornerWake(_ pair:[Seat],sustained:Bool) throws {
        var resting=false,asleep=false
        for i in 0..<440 {
            try advance(i<120 ? 61000+i*25 : 121000+(i-120)*25)
            try seated(pair,"corner idle",i)
            if i<120 && d[23]==1 && d[47]==1 {resting=true}
            if i>=120,try closed(0),try closed(1) {asleep=true}
        }
        check(resting && asleep,"both corners pass from idle to sleep")
        // Age counts up after one wake event. Repeated zero means continued
        // activity. Keep watching through the 3...15 s confirmation window
        // unless both samples have already resumed their walk.
        var wake:Int?,left=[-1,-1]
        for i in 0..<(16*40) {
            try advance(sustained ? 0:i*25)
            if wake==nil && d[23]==0 && d[47]==0 && d[65]==0 && d[70]==0 {wake=i}
            for lane in 0..<2 where left[lane]<0 {
                if sustained && walkingFrom(pair[lane],lane) {
                    guard let wake,i-wake>=3*40,i-wake<=15*40 else {
                        throw Failure(reason:"wrong departure at \(i) lane \(lane)")
                    }
                    left[lane]=i
                } else {try seated(pair,"corner wake",i,lane:lane)}
            }
            if sustained && left.allSatisfy({$0>=0}) {break}
        }
        print("rhythm corner wake sustained",sustained,"first neutral tick",wake ?? -1,"walk ticks",left)
        check(wake.map{$0<=16}==true && (!sustained || left.allSatisfy{$0>=0}),
              sustained ? "both walk after sustained input":"one input keeps both seated")
    }

    private func corners(afterTap:Bool) throws {
        let (pair,settled)=try apart()
        if afterTap {
            try sittingTap(pair)
            try cornerWake(pair,sustained:false)
        }
        var left=[false,false]
        for i in 0..<(90*40) {
            let prior=[d[1],d[25]]
            try advance(0)
            for lane in 0..<2 where abs(d[24*lane+1]-prior[lane])>4 {
                throw Failure(reason:"jumped to partner at \(i) lane \(lane)")
            }
            if d[17]==0 && d[41]==0 {
                for lane in 0..<2 where !left[lane] {
                    if walkingFrom(pair[lane],lane) {
                        let elapsed=ticks-settled
                        print("rhythm first step ms",elapsed*25,"after tap",afterTap)
                        // Both sleep and the tap interrupt the seated clock.
                        // Without interruptions the first move is due at 30 s.
                        check(afterTap ? elapsed>=40*40:(1200...1202).contains(elapsed),
                              afterTap ? "sleep pauses the corner wait":"thirty seconds of seated waiting")
                        left[lane]=true
                    } else {try seated(pair,"waiting",i,lane:lane)}
                }
                continue
            }
            let low=min(d[1],d[25]),high=max(d[1],d[25])
            guard (high<300 || low>1500) && high-low<200 && high>low &&
                  left.filter({$0}).count==1 && d[65]==0 && d[70]==0 else {
                throw Failure(reason:"adjacent neutral seats at \(ticks-settled) ticks")
            }
            // Only the pet that walked can have a new X. Neither can have
            // changed its seated boots, baseline or neutral facial pixels.
            let together=(0..<2).map {i in
                Seat(x:left[i] ? d[24*i+1]:pair[i].x,y:pair[i].y,pixels:pair[i].pixels)
            }
            try exchanges(together,one:afterTap)
            return
        }
        throw Failure(reason:"did not walk to join the seated partner")
    }

    // The engine chooses a fresh relationship at each greeting. Infer it
    // from the first answer and validate the entire exchange, including
    // repeats. The first speaker switches at every encounter.
    private func exchanges(_ pair:[Seat],one:Bool) throws {
        let sequences=[[2,-1,1,-2,2,-1],[4,-4,4,-5,4,-4],[5,-5,2,-5,5,-2]]
        var seen=Set<Int>()
        // QA 58 carries the live FriendlyAnswer above the portrait flags.
        // Here we drive the core only, without committing native hand frames.
        // A play invitation must therefore abort one tick after its reveal.
        let offerLengths=[1:3.05,2:2.85,3:4.15,4:3.15]
        var faces=[[Double:Data](),[Double:Data]()]
        for encounter in 0..<64 {
            var previous=0,replies=[Int](),duration=0,recovered=0,offer=0
            for tick in 0..<(32*40) {
                if encounter>0 || tick>0 {try advance(0)}
                try seated(pair,"greeting",tick)
                if d[17]==0 && d[41]==0 {
                    if duration==0 {continue}
                    guard d[65]==0 && d[70]==0 else {throw Failure(reason:"missing neutral recovery")}
                    recovered+=1
                    if recovered==20 {break}
                    continue
                }
                // Read after the answer but before the shortest exchange ends.
                if duration==52 {
                    let observation=Int(app.engine.send(58))
                    guard observation==0 || observation>0 && observation&7==1 &&
                          offerLengths[observation>>5] != nil else {throw Failure(reason:"invalid seated reply")}
                    offer=observation>>5
                }
                if offer==4 && Int(app.engine.send(58))&7>1 {throw Failure(reason:"unpainted game scored")}
                if duration%8==0 {Thread.sleep(forTimeInterval:0.001)}
                // Every expression code must keep its own pixels even when
                // a thought bubble changes the texture key above the head.
                for lane in 0..<2 {
                    let code=d[65+5*lane]
                    if code==0 {continue}
                    let pixels=try texture(lane).face
                    if faces[lane].contains(where:{($0.key==code) != ($0.value==pixels)}) {
                        throw Failure(reason:"stale reply pixels for lane \(lane)")
                    }
                    faces[lane][code]=pixels
                }
                guard recovered==0 && (d[65]==0 || d[70]==0) else {throw Failure(reason:"overlapping replies")}
                duration+=1
                let face=Int(d[65]-d[70])*(encounter%2==0 ? 1:-1)
                if face != 0 && face != previous {replies.append(face)}
                previous=face
            }
            let seconds=Double(duration)/40
            print("rhythm exchange",encounter,"elapsed s",seconds,"replies",replies,"neutral",recovered)
            if let expected=offerLengths[offer] {
                guard abs(seconds-expected)<0.10,recovered==20 else {
                    throw Failure(reason:"incorrect short exchange \(offer)")
                }
                print("rhythm PASS seated short reply",offer,"recovered",recovered)
                // No short encounter can stand in for any of the original
                // sequences, even when the test follows a tap.
                continue
            }
            guard let bond=sequences.firstIndex(where:{$0.first==replies.first}),
                  replies==sequences[bond],abs(seconds-[8.1,7.2,9.0][bond])<0.1,recovered==20 else {
                throw Failure(reason:"inconsistent or missing exchange \(encounter)")
            }
            if one {return}
            seen.insert(bond)
            if seen.count==3 {break}
        }
        for bond in 0..<3 {
            check(seen.contains(bond),"six alternating seated replies and neutral return \(bond)")
        }
    }
}
#endif
