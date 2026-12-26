#if QA
import AppKit

// --qa 20 --partner-panel --count 2 <destination prefix>
// Only the synthetic desktop, the sample app's windows and local AppKit
// events participate. Never activate a real account or request a refresh.
final class PartnerPanelCheck {
    private var step=0,passed=true
    private var next=0.0
    private var lane=1,originX=0.0,originY=0.0,direction:UInt16=123
    private var jumped=false,hadTopics=false,prone=false,stab=false
    private var prior:PartnerControls?
    private var pinGeneration:Int?
    private var wishFrames=0,wrongFrames=0
    private var reactions=[Int](repeating:0,count:3)

    private func expect(_ result:Bool,_ name:String) {
        if !result {passed=false}
        print("partner-panel",result ? "PASS":"FAIL",name)
    }
    private func find(_ id:String,in view:NSView,key:String?=nil)->NSView? {
        if let tag=view as? PartnerMarker.Mark,tag.id==id,!tag.isHiddenOrHasHiddenAncestor,
           key==nil || tag.key==key {return tag}
        for child in view.subviews {
            if let item=find(id,in:child,key:key) {return item}
        }
        return nil
    }
    // Re-read each original by key. After the click only the selected goal,
    // inside the release button itself, can satisfy the check.
    private func visiblePictures(_ panel:TaskPanel,selected:Bool)->Bool {
        guard let root=panel.contentView,let controls=panel.partner,let state=controls.state else{return false}
        root.layoutSubtreeIfNeeded()
        guard let rep=root.bitmapImageRepForCachingDisplay(in:root.bounds) else{return false}
        root.cacheDisplay(in:root.bounds,to:rep)
        // The composited panel can be Display P3. Normalize its backing
        // pixels through the same CGColorSpace used for decoding the tile.
        // NSBitmapImageRep.colorAt can reinterpret cached device RGB.
        let pw=rep.pixelsWide,ph=rep.pixelsHigh
        guard let screen=rep.cgImage,screen.width==pw,screen.height==ph,
              let surface=CGContext(data:nil,width:pw,height:ph,bitsPerComponent:8,
                  bytesPerRow:pw*4,space:rgba,bitmapInfo:bgra),
              let base=surface.data else{return false}
        surface.setBlendMode(.copy)
        surface.draw(screen,in:CGRect(x:0,y:0,width:pw,height:ph))
        let pixels=Data(bytes:base,count:pw*ph*4)
        var checked=0
        for topic in state.topics where !selected || topic.key==state.pinned {
            guard let image=controls.pinPicture(topic,generation:state.generation),
                  let mark=find("pin-picture",in:root,key:topic.key) else{
                print("partner-panel missing original or picture marker");return false
            }
            let rect=mark.convert(mark.bounds,to:root)
            if !selected && !root.bounds.contains(rect) {continue} // Offscreen scroll rows.
            if selected {
                guard let row=find("unpin",in:root),row.convert(row.bounds,to:root).contains(rect) else{
                    print("partner-panel picture outside selected row");return false
                }
            }
            guard root.bounds.contains(rect),!mark.visibleRect.isEmpty,
                  matchesPicture(image,at:rect,in:root,bitmap:rep,pixels:pixels) else{return false}
            checked+=1
        }
        return checked>0
    }
    private func matchesPicture(_ image:CGImage,at rect:CGRect,in root:NSView,bitmap rep:NSBitmapImageRep,pixels:Data)->Bool {
        let w=image.width,h=image.height
        guard let data=image.dataProvider?.data,CFDataGetLength(data)==w*h*4 else{return false}
        let bytes=data as Data
        let fit=min(1,32/CGFloat(max(w,h)))
        let sx=CGFloat(rep.pixelsWide)/root.bounds.width,sy=CGFloat(rep.pixelsHigh)/root.bounds.height
        let left=rect.midX-root.bounds.minX-CGFloat(w)*fit/2
        let top=(root.isFlipped ? rect.midY-root.bounds.minY:root.bounds.maxY-rect.midY)-CGFloat(h)*fit/2
        var samples=0,matches=0
        for y in 0..<h {for x in 0..<w {
            let i=(y*w+x)*4
            guard bytes[i+3]==255 else{continue}
            let px=Int((left+(CGFloat(x)+0.5)*fit)*sx),py=Int((top+(CGFloat(y)+0.5)*fit)*sy)
            samples+=1
            // Fractional point sizes can snap to an adjacent backing pixel.
            neighborhood: for dy in [0,-1,1] {for dx in [0,-1,1] {
                guard (0..<rep.pixelsWide).contains(px+dx),(0..<rep.pixelsHigh).contains(py+dy) else{continue}
                let index=((py+dy)*rep.pixelsWide+px+dx)*4
                if (0..<3).allSatisfy({abs(Int(pixels[index+$0])-Int(bytes[i+$0]))<18}) {
                    matches+=1;break neighborhood
                }
            }}
        }}
        print("partner-panel original",w,h,"opaque matches",matches,"of",samples)
        return samples>=8 && matches*4>=samples*3
    }

    private func geometry() {
        let display=CGRect(x:-1440,y:20,width:1440,height:840)
        var good=true
        for x in [-1439.0,-830,-103] {
            let target=CGRect(x:x,y:31,width:93,height:150)
            for manual in [true,false] {
                for blocked in [[],[CGRect(x:-1060,y:45,width:680,height:800)]] {
                    guard let card=TaskPanel.partnerPlacement(near:target,on:display,blocked:blocked,
                                   peers:[target.offsetBy(dx:190,dy:0)],manual:manual),
                          display.contains(card),!card.intersects(target),!blocked.contains(where:card.intersects)
                      else{good=false;continue}
                }
            }
        }
        expect(good && TaskPanel.partnerPlacement(near:display,on:display,blocked:[display],peers:[])==nil,
               "protected regions, screen edges and negative origin")
        let strip=CGRect(x:0,y:0,width:1024,height:800)
        let protected=[CGRect(x:94,y:0,width:930,height:800),CGRect(x:0,y:480,width:1024,height:320)]
        let compact=ActivityLayout.fit(near:CGRect(x:10,y:5,width:64,height:85),in:strip,peers:[],
                        blocked:protected,maple:false,error:false,fixedDiameter:54)
        expect(compact?.bubbles.count==5 && compact?.intersects(protected)==false,
               "thin protected strip keeps all existing modes")
        expect(PartnerDate.read("2024-02-29").map(PartnerDate.code)==20240229 &&
               PartnerDate.read("2025-02-29")==nil,"Gregorian date in Korea")
        var keys=PartnerKeys()
        expect(keys.set(1,down:true) && !keys.set(1,down:true) && keys.set(32,down:true) &&
               keys.held==33 && keys.set(1,down:false) && keys.held==32 && keys.set(32,down:false) &&
               keys.held==0,"chords and repeated transitions")
    }

    func run(_ q:Inspection,_ t:Double) {
        let a=q.a,panel=a.quickTasks
        guard a.testing,a.isolated,a.desktop.synthetic,let model=a.model,model.test,
              model.info.people.count>=2,model.info.people.allSatisfy(\.sample) else{
            if step==0 {expect(false,"requires at least two isolated samples");step=100}
            return
        }
        let k=WalkPacket.body(lane)
        if step==16 && a.data[k]>0 && a.data[k+2]<originY-3 {jumped=true}
        if step==17 && a.data[k]>0 {
            let art=a.data[WalkPacket.inspect(lane)]
            if art==4 {prone=true}
            if prone && art==12 {stab=true}
        }
        let wishes=q.args.contains("--partner-wish")
        let proof=WalkPacket.size+1+WalkPacket.maxPets*8
        if wishes && step==0 && a.data.count==WalkPacket.size {
            a.data.append(contentsOf:[Double](repeating:0,count:1+WalkPacket.maxPets*9))
        }
        if wishes && step==41 && a.data.count>=proof+WalkPacket.maxPets {
            if a.data[k]>0 && a.data[WalkPacket.thought(lane)]>0 && a.data[proof+lane]==3 {
                if wishFrames==0 {print("partner-panel wish appeared",t)}
                wishFrames+=1
            }
            for i in 0..<WalkPacket.maxPets where i != lane && a.data[proof+i]==3 {wrongFrames+=1}
        }
        if wishes && [50,52,54].contains(step) && a.data[k]>0 {
            let i=(step-50)/2
            let face=a.data[WalkPacket.inspect(lane)+1]
            let content=a.data[WalkPacket.thought(lane)]
            if (i==1 && (face==1 || face==2 || face==6)) || (content>0 && content != 2) {
                reactions[i]+=1
            }
        }
        guard t>=next,step<100 else{return}
        let phase=step
        step+=1
        if wishes {print("partner-panel at",phase,t)}
        next=t+(wishes && [1,2,3,4,40,10,11,12].contains(phase) ? 1.25 : 0.50)
        func page(_ p:PartnerControls.Page)->Bool {
            panel.isVisible && panel.isKeyWindow && panel.pet?.lane==lane && panel.partner?.page==p
        }
        func snapshot(_ label:String) {
            if let view=panel.contentView {view.layoutSubtreeIfNeeded();q.shot(view,"partner-"+label)}
        }
        func click(_ id:String) {
            guard let root=panel.contentView,panel.isKeyWindow else{expect(false,"panel focus before click");return}
            root.layoutSubtreeIfNeeded()
            guard let control=find(id,in:root),!control.bounds.isEmpty else{
                expect(false,"visible control "+id);return
            }
            let box=control.convert(control.bounds,to:root)
            guard root.bounds.contains(box),!control.visibleRect.isEmpty else{
                expect(false,"control inside panel "+id);return
            }
            q.clickView(panel,box.midX,root.isFlipped ? box.midY:root.bounds.height-box.midY)
        }
        func key(_ code:UInt16,up:Bool=false,repeatKey:Bool=false) {
            guard panel.isVisible,panel.isKeyWindow,
                  let e=NSEvent.keyEvent(with:up ? .keyUp:.keyDown,location:.zero,modifierFlags:[],
                      timestamp:ProcessInfo.processInfo.systemUptime,windowNumber:panel.windowNumber,context:nil,
                      characters:"",charactersIgnoringModifiers:"",isARepeat:repeatKey,keyCode:code) else{
                expect(false,"local key target");return
            }
            // Deliver straight to the owned NSPanel. No system-wide injection.
            panel.sendEvent(e)
        }
        func open(heart:Bool=false) {
            guard let p=q.pointForPet(lane) else{expect(false,"sample ink");return}
            q.mouse(.rightMouseDown,p,lane:lane)
            guard let menu=panel.menuState,let plan=menu.layout,
                  panel.pet?.lane==lane,panel.isKeyWindow,!panel.showingHomework,
                  plan.auxiliary.indices.contains(3),!plan.auxiliary[3].isNull else{
                expect(false,"open right-click menu");return
            }
            if heart {
                let box=plan.auxiliary[3]
                expect(plan.button(at:CGPoint(x:box.midX,y:box.midY))==menu.items.count+3 &&
                    !box.intersects(plan.target),"heart beside activity controls")
                snapshot("activities")
                q.clickView(panel,box.midX-panel.frame.minX,panel.frame.maxY-box.midY)
            } else {menu.choose(menu.items.count+3)}
        }
        func stopped()->Bool {
            !panel.isVisible && panel.partner==nil &&
            !model.info.people.contains{$0.menu || $0.partner?.manual==true}
        }
        switch phase {
        case 0:
            a.conceal()
            for i in model.info.people.indices.reversed() {
                model.select(i)
                model.edit {p in p.walk=0;p.jump=0;p.life=(wishes && i==1) ? 2:0;p.climb=0}
            }
            lane=model.info.people[1].lane
            a.desktop.qaFrontOwner=nil
            geometry()
            next=t+1.1
        case 1:open(heart:true)
        case 2:
            guard let p=panel.pet,let state=panel.partner?.state else{expect(false,"menu state");return}
            let other=model.info.people[0]
            expect(page(.menu) && p.ticket != other.ticket && !state.manual && !state.busy &&
                   !state.wardrobe.busy && !other.menu && !other.refreshing,
                   "secondary ticket, no automatic lookup")
            expect(a.engine.send(190,[Double(lane),Double(other.ticket)])==0 &&
                   a.engine.send(191,[Double(lane),Double(p.ticket),1]) != 1,
                   "refuse stale ticket and pre-start movement")
            prior=panel.partner
            snapshot("menu")
            click("open-찜")
        case 3:
            expect(page(.pins),"bookmark page")
            snapshot("pins")
            hadTopics=panel.partner?.state?.topics.isEmpty==false
            if q.args.contains("--require-pin") {expect(hadTopics,"fixture includes a live goal")}
            if let state=panel.partner?.state,let goal=state.topics.first,let root=panel.contentView {
                pinGeneration=state.generation
                let other=model.info.people[0]
                expect(model.engine.partnerPicture(lane:lane,ticket:other.ticket,generation:state.generation,key:goal.key)==nil,
                       "wrong ticket cannot borrow a picture")
                if wishes || q.args.contains("--require-pin") || find("pin-picture",in:root) != nil {
                    expect(visiblePictures(panel,selected:false),"visible goals match their original pictures")
                }
                click("pin")
            }
        case 4:
            if hadTopics {
                expect(panel.partner?.state?.pinned != nil,"explicit selection")
                snapshot("pinned")
                if let prior=pinGeneration,let owner=panel.pet,let key=panel.partner?.state?.pinned {
                    expect(model.engine.partnerPicture(lane:lane,ticket:owner.ticket,generation:prior,key:key)==nil,
                           "a new selection invalidates the previous picture request")
                }
                if wishes || q.args.contains("--require-pin") {
                    expect(visiblePictures(panel,selected:true),"the selected button retains its own original picture")
                }
                if wishes {click("back");step=40}
                else if panel.partner?.state?.pinned != nil {click("unpin")}
            }
        case 40:
            expect(page(.menu),"back before wish")
            click("ask-4")
            next=t+3.1
        case 41:
            print("partner-panel wish",wishFrames,"other",wrongFrames,"declined",panel.partner?.note.isEmpty==false)
            expect(stopped() && wishFrames>2 && wrongFrames==0,"only the owner answers with the pinned picture")
            open()
        case 42:click("open-찜")
        case 43:
            expect(page(.pins) && panel.partner?.state?.pinned != nil,"explicit wish survives close")
            click("unpin")
            step=5
        case 5:
            expect(page(.pins) && panel.partner?.state?.pinned==nil,"empty list or explicit release")
            click("back")
        case 6:click("open-게임 정보")
        case 7:
            expect(page(.stories) && panel.partner?.state?.canRefresh==false &&
                   panel.partner?.state?.busy==false,"offline game information")
            if let root=panel.contentView {
                expect(find("pin-picture",in:root)==nil && find("refresh-stories",in:root)==nil &&
                       find("cancel-stories",in:root)==nil,"offline page has no goal picture or live query actions")
            }
            snapshot("stories")
            click("back")
        case 8:click("open-코디")
        case 9:
            expect(page(.outfits) && panel.partner?.state?.wardrobe.available==false &&
                   panel.partner?.state?.wardrobe.busy==false,"read-only wardrobe")
            snapshot("outfits")
            click("back")
        case 10:click("open-직접 조작")
        case 11:
            expect(page(.guide) && panel.partner?.state?.manual==false,"guide does not start movement")
            snapshot("guide")
            click("start")
        case 12:
            expect(page(.active) && panel.partner?.state?.manual==true &&
                   !model.info.people.contains(where:\.menu),"explicit start leaves normal menu")
            snapshot("active")
            originX=a.data[k+1]
            direction=originX<(a.desktop.work.first.map{Double($0.midX)} ?? originX) ? 124:123
            key(direction)
            key(direction,repeatKey:true)
        case 13:
            expect(page(.active) && abs(a.data[k+1]-originX)>2 &&
                   panel.partner?.keys.held==PartnerKeys.bit(direction),"held direction reaches walker")
            key(direction,up:true)
        case 14:originY=a.data[k+2]
        case 15:
            key(49);key(49,up:true)
            next=t+1.15
        case 16:
            expect(page(.active) && jumped && panel.partner?.keys.held==0,"jump edge and key release")
            key(125);key(7)
            expect(panel.partner?.keys.held==40,"combined controls")
            next=t+0.75
        case 17:
            print("partner-panel observed","bookmarks",hadTopics,"prone",prone,"stab",stab)
            if q.args.contains("--require-prone") {expect(prone && stab,"prone and stab pictures in order")}
            key(7,up:true);key(125,up:true);key(53)
            expect(stopped(),"Escape releases control")
        case 18:open()
        case 19:
            expect(page(.menu),"menu reopens after manual action")
            prior?.close()
            expect(prior != nil && panel.partner !== prior && page(.menu),"stale action cannot touch the new presentation")
            prior=nil
            click("open-직접 조작")
        case 20:click("start")
        case 21:
            expect(page(.active),"second manual session")
            key(direction)
            a.show()
        case 22:
            expect(stopped() && a.panel.isKeyWindow,"real key loss clears held movement")
            a.conceal()
            model.select(1)
            model.edit{$0.life=2}
            model.select(0)
        case 23:open()
        case 24:click("ask-3")
        case 25:
            expect(page(.menu) && panel.partner?.note.isEmpty==false,"offline answer explains missing record")
            snapshot("unavailable")
            if page(.menu) {click("ask-5")}
            if wishes {step=50;next=t+2.1}
        case 50:
            expect(stopped() && reactions[0]>2,"visible encouragement")
            open()
        case 51:
            click("ask-1")
            next=t+1.85
        case 52:
            expect(stopped() && reactions[1]>2,"visible pat")
            open()
        case 53:
            click("ask-2")
            next=t+1.8
        case 54:
            expect(stopped() && reactions[2]>2,"visible recent event after pat")
            print("partner-panel reactions",reactions)
            step=27
        case 26:
            expect(stopped() || (page(.menu) && panel.partner?.note.isEmpty==false),
                   "response completes or explains refusal")
            panel.dismiss(respond:false)
        case 27:
            open()
            expect(page(.menu),"open for protection check")
            panel.updateCover([panel.frame],protectsFront:true)
            expect(stopped(),"new cover closes menu")
        case 28:
            expect(a.data[57]==0 && model.info.people.allSatisfy{$0.sample && !$0.refreshing && !$0.menu},
                   "offline run without bridge errors")
            print("partner-panel verdict",passed)
            step=100
        default:break
        }
    }
}
#endif
