#if QA
import AppKit
import SwiftUI

// --qa 120 --gallery-check --count 6 [--record] <new-prefix>
// Drive this process's menu/shortcuts, then the same player commands as Gallery.
// Every sampled image has passed through an intervening WalkApp.tick().
final class GalleryCheck {
    private let counts=[3,3,4,4,1,2,1,1,2,2,3,3,2,3,3,3,4,3,3,4,3,3,3,4,2,2,3,3,3,4,3,5,3,1,4,3,1,2,2,2,2,1]
    // Independent of the list supplied to the view: never renumber A11 as A10.
    private let ids=Array(0...9)+Array(11...41)
    private let arrows:[(MoveCommandDirection,Int)]=[(.right,11),(.left,9),(.down,11),(.up,9)]
    private enum Phase {case open, loading, playing, frozen, arrow, automatic, wrapStart, wrapEnd}
    private var phase=Phase.open
    private var tickets=[Int]()
    private var actor=0, row=0, frame=0
    private var motion:Int {ids[row]}
    private var step=0, routes=0, skips=0, loaded=0
    private var sawNine=false
    private var changed=0.0
    private var shortcuts=0, plays=0, completed=0, pictures=0
    private var unique=0, duplicates=0, failed=0, issues=0
    private var keys=[Int:Data](), aliases=[Int:Int]()
    private var slot:Int {motion*10+frame}
    private func code(_ id:Int)->String {String(format:"A%02d.%d",id/10,id%10)}
    private var highlight:Bool {(actor==1 && slot==131) || (actor==5 && slot==410)}

    private func finish(_ q:Inspection,_ reason:String?=nil) {
        q.stop=true
        if let reason {print("gallery-check FAIL",reason)}
        let total=unique+duplicates+failed
        let ok=reason==nil && issues==0 && failed==0 && total==660 && completed==6 &&
            shortcuts==6 && plays==246 && pictures==2 && routes==6 && skips==6 && loaded==678
        print("gallery-check verdict",ok,"slots",total,"unique",unique,"duplicate",duplicates,
              "failed",failed,"actors",completed,"keys",shortcuts,"motions",plays,"snapshots",pictures,"issues",issues,
              "originalLoaded",loaded,"navigation",routes,"automatic",skips)
        if #available(macOS 15.0,*),let movie=q.movie as? Movie {movie.end()}
        else {DispatchQueue.main.async {q.a.quit()}}
    }

    private func chooseNext(_ q:Inspection,_ t:Double) {
        let a=q.a, m=a.model!
        actor=(m.focus+1)%6
        let digit=String(actor+1),codes:[UInt16]=[18,19,20,21,23,22]
        guard let menu=NSApp.mainMenu?.items.compactMap(\.submenu).first(where:{$0.title=="캐릭터"}),
              menu.numberOfItems==6,menu.item(at:actor)?.tag==tickets[actor],
              let key=NSEvent.keyEvent(with:.keyDown,location:.zero,modifierFlags:.command,
                    timestamp:ProcessInfo.processInfo.systemUptime,windowNumber:a.panel.windowNumber,context:nil,
                    characters:digit,charactersIgnoringModifiers:digit,isARepeat:false,keyCode:codes[actor]),
              menu.performKeyEquivalent(with:key),m.focus==actor,m.pet.current,m.pet.ticket==tickets[actor],
              m.page==1 else {finish(q,"shortcut "+digit);return}
        shortcuts+=1
        print("gallery-check shortcut",digit)
        keys.removeAll();aliases.removeAll()
        row=0;frame=0;changed=t;phase = .loading
    }

    private func play(_ q:Inspection) {
        let m=q.a.model!
        // Start the row playing so that the real scroll reader follows it.
        guard m.chooseMotion(motion),
              m.playing || m.engine.send(18,[-1])==1 else {finish(q,"select motion");return}
        phase = .playing
    }

    private func freeze(_ q:Inspection,_ t:Double) {
        guard q.a.engine.send(18,[-2,Double(frame)])==1 else {finish(q,"freeze");return}
        changed=t;phase = .frozen
    }

    private func pixels(_ image:CGImage)->Data? {
        let w=image.width,h=image.height,n=w*h*4
        guard (1...300).contains(w),(1...300).contains(h),
              let ctx=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,bytesPerRow:w*4,
                                space:rgba,bitmapInfo:bgra) else{return nil}
        ctx.setBlendMode(.copy)
        ctx.draw(image,in:CGRect(x:0,y:0,width:w,height:h))
        return withExtendedLifetime(ctx) {
            guard let bytes=ctx.data?.assumingMemoryBound(to:UInt8.self),
                  stride(from:3,to:n,by:4).contains(where:{bytes[$0]>20}) else{return nil}
            return Data(bytes:bytes,count:n)
        }
    }

    private func inspect(_ q:Inspection)->Bool {
        let a=q.a,m=a.model!,d=a.data
        func fail(_ why:String)->Bool {
            failed+=1
            print("gallery-check slot",actor+1,code(slot),"FAIL",why)
            return false
        }
        guard m.motion==motion,m.index==frame,!m.playing,
              d[49]==Double(motion),d[50]==Double(frame),d[51]==0 else{return fail("selection")}
        let args=[Double(tickets[actor]),Double(motion),Double(frame),d[48],d[58],d[59],d[60],d[61]]
        let status=Int(m.engine.send(70,args))
        switch status {
        case 0:return fail("pending")
        case -2:return fail("load")
        case -3:return fail("frame-key-or-bounds")
        case -4:return fail("duplicate-link")
        case -5:return fail("source-identity")
        case ..<0:return fail("bridge-or-selection")
        default:break
        }
        let crop=CGRect(x:d[58],y:d[59],width:d[60],height:d[61])
        guard d[48]>0,m.frameID==d[48],let shown=m.texture,
              Double(shown.width)==d[60],Double(shown.height)==d[61],
              let source=m.engine.texture(d[48],2)?.image.cropping(to:crop),
              let data=pixels(shown),data==pixels(source) else{return fail("empty-or-stale-preview")}
        guard let whole=m.engine.texture(d[48],2)?.image,let all=pixels(whole) else{return fail("missing-source")}
        keys[slot]=all
        if status==1 {unique+=1}
        else {duplicates+=1;aliases[slot]=status-2}
        print("gallery-check slot",actor+1,code(slot),status==1 ? "OK":"DUP "+code(status-2),
              "pixels",shown.width,shown.height)
        return true
    }

    private func snapshot(_ q:Inspection) {
        let name="gallery-\(actor+1)-\(code(slot))"
        let url=q.dest.appendingPathExtension(name+".png")
        // Only rasterize the app's own gallery content. Never capture a display.
        guard let view=q.a.panel.contentView as? NSHostingView<ControlRoom>,
              view.window===q.a.panel else {issues+=1;print("gallery-check FAIL content-view");return}
        view.layoutSubtreeIfNeeded();view.displayIfNeeded()
        let b=view.bounds
        if let rep=view.bitmapImageRepForCachingDisplay(in:b) {
            view.cacheDisplay(in:b,to:rep)
            if let png=rep.representation(using:.png,properties:[:]),!png.isEmpty,
               (try? png.write(to:url,options:.withoutOverwriting)) != nil {
                pictures+=1
                print("gallery-check snapshot",name,rep.pixelsWide,rep.pixelsHigh)
                return
            }
        }
        issues+=1;print("gallery-check FAIL snapshot",name)
    }

    private func completeActor(_ q:Inspection,_ t:Double) {
        let pet=q.a.model.pet
        loaded+=pet.loaded
        let expected=Set(ids.flatMap {id in (0..<counts[id]).map{id*10+$0}})
        // A visible duplicate can refer to one of the three hidden originals.
        // Op 70 verifies that source in the library without displaying it.
        var originals=[Int:Data](),links=true
        for (id,data) in keys {
            let source=aliases[id] ?? id
            if aliases[source] != nil || (keys[source]==nil && !(100...102).contains(source)) {links=false}
            if let prior=originals[source],prior != data {links=false}
            originals[source]=data
        }
        let ok=links && expected.count==110 && Set(keys.keys)==expected && Set(keys.values).count==originals.count &&
            pet.loaded==113 && pet.failed==0
        if !ok {issues+=1}
        print("gallery-check actor",actor+1,"slots",110,"unique",keys.count-aliases.count,
              "duplicate",aliases.count,"failed",110-keys.count,"loaded",pet.loaded,"loadFailures",pet.failed,
              "links",links,"pass",ok,"selectable",ids.count,"hidden",counts[10])
        completed+=1
        if completed==6 {finish(q)}
        else {chooseNext(q,t)}
    }

    func run(_ q:Inspection,_ t:Double) {
        let a=q.a
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,let m=a.model,m.test,
              m.info.people.count==6,m.info.people.allSatisfy(\.sample),
              m.info.motions.count==42,m.info.counts==counts,m.originalSlots==113,
              m.galleryIDs==ids,m.gallerySlots==110 else{
            finish(q,"expected six isolated samples, 41 selectable actions and 113 original frames");return
        }
        guard let duration=Double(q.args[2]),t<duration else{finish(q,"timeout");return}
        guard a.data[57]==0 else{finish(q,"runtime error");return}
        if phase == .open {
            guard t>=0.20 else{return}
            tickets=m.info.people.map(\.ticket)
            guard Set(tickets).count==6,let menu=a.item?.menu else{finish(q,"status menu");return}
            a.menuNeedsUpdate(menu)
            guard let item=menu.item(withTitle:"동작 보기"),item.isEnabled,
                  let action=item.action,item.target===a,NSApp.sendAction(action,to:item.target,from:item),
                  m.page==1,a.panel.isVisible else{finish(q,"gallery action");return}
            print("gallery-check menu OK")
            chooseNext(q,t)
            return
        }
        guard m.info.people.map(\.ticket)==tickets,m.focus==actor,m.pet.current,m.pet.ticket==tickets[actor],
              m.page==1,m.showViewer,a.panel.isVisible,!a.panel.isMiniaturized else{
            finish(q,"lost gallery focus");return
        }
        guard a.data[49] != 10,m.motion != 10 else {finish(q,"hidden action appeared");return}
        func stoppedAt(_ id:Int)->Bool {
            !m.playing && m.motion==id && m.index==0 && a.data[49]==Double(id) &&
                a.data[48]>0 && m.frameID==a.data[48] && m.texture != nil
        }
        switch phase {
        case .open:break
        case .loading:
            guard m.pet.loaded+m.pet.failed==113 || t-changed>=9 else{return}
            play(q)
        case .playing:
            guard m.playing,m.motion==motion else{finish(q,"play "+code(slot));return}
            plays+=1
            freeze(q,t)
        case .frozen:
            if highlight && t-changed<0.55 {return}
            let valid=inspect(q)
            if valid && highlight {snapshot(q)}
            frame+=1
            if frame<counts[motion] {freeze(q,t);return}
            frame=0
            if motion==9 {
                // Exercise exactly the commands used by the list and onMoveCommand.
                step=0
                guard !m.chooseMotion(10),m.moveMotion(arrows[step].0) else{finish(q,"list exclusion");return}
                phase = .arrow
            } else if motion==41 {
                guard m.moveMotion(.right) else{finish(q,"wrap forward");return}
                phase = .wrapStart
            } else {row+=1;play(q)}
        case .arrow:
            guard stoppedAt(arrows[step].1) else{finish(q,"arrow across gap");return}
            step+=1
            if step<arrows.count {
                guard m.moveMotion(arrows[step].0) else {finish(q,"move command");return}
            } else {
                guard m.engine.send(18,[-1])==1 else{finish(q,"resume A09");return}
                changed=t;sawNine=false;phase = .automatic
            }
        case .automatic:
            // Let the real player finish A09. No selecting or seeking during the transition.
            guard m.playing,t-changed<12 else{finish(q,"automatic advance timeout");return}
            if m.motion==9 {sawNine=true;return}
            guard sawNine,m.motion==11,a.data[49]==11 else{finish(q,"automatic gap");return}
            skips+=1;row+=1;play(q)
        case .wrapStart:
            guard stoppedAt(0),m.moveMotion(.left) else{finish(q,"wrap to A00");return}
            phase = .wrapEnd
        case .wrapEnd:
            guard stoppedAt(41) else{finish(q,"wrap to A41");return}
            routes+=1
            print("gallery-check navigation",actor+1,"A09-A11 both ways, automatic A09-A11 and A41-A00 both ways OK")
            completeActor(q,t)
        }
    }
}
#endif
