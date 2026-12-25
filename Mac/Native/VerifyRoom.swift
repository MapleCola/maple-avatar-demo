#if QA
import AppKit

// --qa 20 --room-controls. Dispatch mouse events to the local tile view
// only. The desktop inventory and pointer are the same offline fixtures
// used by --day-check. No external event, capture or permission is needed.
final class RoomCheck {
    private var passed=true
    private var dragEnd=CGPoint.zero
    private var moved=CGRect.zero
    private var location:HomeAnchor?
    private var initial=CGRect.zero
    private var small=CGSize.zero
    private var rightCorner=CGRect.zero
    private func expect(_ ok:Bool,_ label:String) {
        if !ok {passed=false}
        print("room-controls",ok ? "PASS":"FAIL",label)
    }
    func run(_ q:Inspection,_ step:Int) {
        let a=q.a,home=a.home
        guard a.testing && a.isolated && a.desktop.synthetic && home.synthetic && !WindowRules.shared.persists,
              let model=a.model,model.test,let lake=q.lake,let panel=NSApp.window(withWindowNumber:home.windowNumber),
              let view=panel.contentView else{expect(false,"isolated room fixture");return}
        let day=model.day,top=a.desktop.ceiling,work=a.homeScreen,frame=home.frame
        func local(_ p:CGPoint)->CGPoint {
            panel.convertPoint(fromScreen:CGPoint(x:p.x,y:top-p.y))
        }
        func event(_ type:NSEvent.EventType,_ p:CGPoint)->NSEvent {
            NSEvent.mouseEvent(with:type,location:local(p),modifierFlags:[],timestamp:CACurrentMediaTime(),
                               windowNumber:panel.windowNumber,context:nil,eventNumber:1,clickCount:1,pressure:1)!
        }
        func tilePoint()->CGPoint? {
            guard frame.width>0,frame.height>0 else{return nil}
            for y in [0.4,0.6,0.25,0.75,0.1,0.9] {
                for x in [0.5,0.3,0.7,0.2,0.8,0.1,0.9] {
                    let p=CGPoint(x:frame.minX+x*frame.width,y:frame.minY+y*frame.height)
                    if home.hits(p) {return p}
                }
            }
            return nil
        }
        func down(_ p:CGPoint) {
            home.updatePointer(p)
            view.mouseDown(with:event(.leftMouseDown,p))
        }
        func release(_ p:CGPoint) {
            view.mouseUp(with:event(.leftMouseUp,p))
        }
        func resize(_ pct:Int)->Bool {
            let s=model.info
            let result=a.engine.send(52,[Double(s.speedPercent),Double(s.sizePercent),Double(pct),s.useFaceEmotes ? 1:0])
            model.refresh()
            return result==1 && model.info.homePercent==pct
        }
        func anchored()->Bool {
            guard let p=location?.position,location==day.homeAnchor else{return false}
            return work.contains(frame) && abs(frame.minX-work.minX-(work.width-frame.width)*p.x)<=0.51 &&
                   abs(frame.minY-work.minY-(work.height-frame.height)*p.y)<=0.51
        }
        switch step {
        case 0:
            a.conceal()
            model.samples(1)
            model.edit {p in p.walk=0;p.life=0;p.jump=0;p.climb=0}
            a.engine.send(14,[1]);model.refresh()
            day.setHome(side:1,visible:true)
            _=resize(100)
        case 1:
            initial=frame
            expect(!work.isEmpty && work.contains(frame) && panel.isVisible && !panel.canBecomeKey &&
                   !panel.canBecomeMain && !panel.isKeyWindow && panel.level.rawValue<NSWindow.Level.normal.rawValue,
                   "nonactivating panel below applications")
            let tiles=(0...3).compactMap {day.cottagePixels(phase:$0)}
            expect(tiles.count==4 && tiles.allSatisfy{$0.count==168*180*4} &&
                   Set(tiles).count==4 && tiles.first==day.cottagePixels(),"four distinct scenes and legacy night")
            expect(home.phase==day.homePhase() && home.phase != nil && day.cottagePixels(phase:4)==nil,
                   "current local phase uses one valid scene")
            let minute=Int(Date.timeIntervalSinceReferenceDate/60)
            home.update(day,frame:frame,ceiling:top,cover:[],minute:minute)
            let first=home.phaseQueries
            for _ in 0..<90 {home.update(day,frame:frame,ceiling:top,cover:[],minute:minute)}
            home.update(day,frame:frame,ceiling:top,cover:[],minute:minute+1)
            expect(home.phaseQueries==first+1 && home.frame==initial,"minute tick skips redundant phase polling")
        case 2:
            guard let p=tilePoint() else{expect(false,"opaque room point");return}
            let clear=CGPoint(x:frame.minX+0.25,y:frame.minY+0.25)
            home.updatePointer(clear)
            expect(panel.ignoresMouseEvents && !home.hits(clear) && view.hitTest(local(clear))==nil,
                   "transparent corner passes to desktop")
            view.mouseEntered(with:event(.mouseMoved,p))
            let right=event(.rightMouseDown,p),prior=home.rightClicks
            let hit=view.hitTest(local(p))
            hit?.rightMouseDown(with:right)
            hit?.rightMouseUp(with:event(.rightMouseUp,p))
            expect(!panel.ignoresMouseEvents && hit===view && home.rightClicks==prior+1 &&
                   view.menu(for:right)==nil && !home.dragging && !panel.isKeyWindow &&
                   !a.quickTasks.isVisible && frame==initial,"same-tick entry and right click have no menu")
        case 3:
            guard let p=tilePoint() else{expect(false,"clickable room");return}
            down(p)
            let held=home.dragging
            release(CGPoint(x:p.x+1,y:p.y))
            expect(held && !home.dragging && !day.homeMoved && home.frame==initial,
                   "short left click is consumed without moving")
        case 4:
            guard let p=tilePoint() else{expect(false,"draggable room");return}
            moved=CGRect(x:work.minX+((work.width-frame.width)*0.3).rounded(),
                         y:work.minY+((work.height-frame.height)*0.3).rounded(),
                         width:frame.width,height:frame.height)
            dragEnd=CGPoint(x:p.x+moved.minX-frame.minX,y:p.y+moved.minY-frame.minY)
            down(p)
            view.mouseDragged(with:event(.leftMouseDragged,dragEnd))
        case 5:
            expect(home.dragging && day.homeMoved && frame==moved && !panel.ignoresMouseEvents,
                   "two-axis drag keeps the picked pixel under the pointer")
            release(dragEnd)
            location=day.homeAnchor
            expect(!home.dragging && anchored() && !panel.isKeyWindow,"drop commits normalized coordinates")
        case 6:day.setHomeVisible(false)
        case 7:
            expect(!panel.isVisible && work.isEmpty && !home.dragging && day.homeMoved,
                   "hide keeps session position and releases input")
            day.setHomeVisible(true)
        case 8:
            expect(frame==moved && anchored(),"show restores the last free position")
            expect(resize(65),"request 65 percent")
        case 9:
            small=frame.size
            expect(anchored() && frame.width<initial.width && frame.height<initial.height &&
                   view.bounds.size==small && frame.size==panel.frame.size,"smaller room stays anchored")
            expect(resize(180),"request 180 percent")
        case 10:
            expect(anchored() && frame.width>small.width && frame.height>small.height &&
                   view.bounds.size==frame.size && frame.size==panel.frame.size,"larger room stays visible inside work area")
            expect(resize(100),"restore 100 percent")
        case 11:
            expect(anchored() && frame==moved,"scale round trip has no drift")
            rightCorner=CGRect(x:work.maxX-frame.width,y:work.maxY-frame.height,width:frame.width,height:frame.height)
            lake.setFrame(flip(rightCorner,top),display:true)
            lake.orderFrontRegardless();a.desktop.nextRead=0
        case 12:
            guard let p=tilePoint() else{expect(false,"visible start for rejected drop");return}
            let destination=CGPoint(x:rightCorner.minX+p.x-frame.minX,y:rightCorner.minY+p.y-frame.minY)
            down(p)
            let held=home.dragging
            release(destination)
            expect(held && !home.dragging && day.homeAnchor==location && frame==moved &&
                   !home.canDrop(in:rightCorner,cover:[flip(lake.frame,top)]),
                   "drop behind a covering application keeps the prior location")
            lake.orderOut(nil);a.desktop.nextRead=0
        case 13:
            guard let p=tilePoint() else{expect(false,"upper left drag");return}
            down(p);release(CGPoint(x:work.minX+1,y:work.minY+1))
        case 14:
            expect(frame.minX==work.minX && frame.minY==work.minY && work.contains(frame),
                   "upper left drag clamps at work area")
            guard let p=tilePoint() else{expect(false,"lower right drag");return}
            down(p);release(CGPoint(x:work.maxX-1,y:work.maxY-1))
        case 15:
            expect(frame==rightCorner && day.homeMoved && day.homeSide==1,"lower right drag clamps at work area")
            day.setHome(side:1,visible:true)
        case 16:
            expect(!day.homeMoved && frame==initial,"choosing the same corner exits free placement")
            guard let p=tilePoint() else{expect(false,"visible tile for local cuts");return}
            let block=CGRect(x:p.x-10,y:p.y-10,width:20,height:20)
            home.update(day,frame:frame,ceiling:top,cover:[block])
            home.updatePointer(p)
            expect(panel.ignoresMouseEvents && !home.hits(p) && view.hitTest(local(p))==nil &&
                   tilePoint() != nil,"covered area passes through without losing the remaining room")
            let almost=[CGRect(x:frame.minX+1,y:frame.minY,width:frame.width-1,height:frame.height),
                        CGRect(x:frame.minX,y:frame.minY+1,width:1,height:frame.height-1)]
            expect(!home.canDrop(in:frame,cover:almost),"transparent remnant cannot receive a drop")
            home.update(day,frame:frame,ceiling:top,cover:[])
        case 17:
            guard let p=q.pointForPet(0),let pixels=day.cottagePixels(phase:home.phase) else{
                expect(false,"sample pet over room");return
            }
            let x=min(work.maxX-frame.width,max(work.minX,(p.x-frame.width/2).rounded()))
            let y=min(work.maxY-frame.height,max(work.minY,(p.y-frame.height/2).rounded()))
            let below=CGRect(x:x,y:y,width:frame.width,height:frame.height)
            home.update(day,frame:below,ceiling:top,cover:[])
            home.updatePointer(p)
            let layer=a.layers[0]
            layer.update(a.data,a.engine,top,p,scene:a.desktop.clipScene)
            let behind=PixelHome.Sampler(below.size,panel.backingScaleFactor)?.opaque(
                CGPoint(x:p.x-below.minX,y:p.y-below.minY),pixels)==true
            let clear=panel.ignoresMouseEvents && !home.hits(p)
            q.mouse(.rightMouseDown,p)
            expect(behind && clear && layer.accepting && a.quickTasks.isVisible && !home.dragging,
                   "pet right click wins over an opaque room pixel")
            a.quickTasks.dismiss(respond:false)
            home.update(day,frame:frame,ceiling:top,cover:[])
        case 18:
            let left=CGRect(x:-1440,y:-90,width:1440,height:900)
            let right=CGRect(x:0,y:0,width:2560,height:1440)
            let anchor=HomeAnchor(displayID:2,display:left,position:CGPoint(x:0.25,y:0.7))
            expect(anchor.index(in:[left,right],ids:[2,5])==0 && anchor.index(in:[right,left],ids:[5,2])==1 &&
                   anchor.index(in:[right],ids:[5])==nil,"display identity survives reordering and disconnect")
            let grip=CGPoint(x:0.25,y:0.6)
            let target=HomeAnchor.move(CGPoint(x:-820,y:320),grip:grip,size:CGSize(width:252,height:270),
                                       in:left,preserving:nil)
            expect(target?.frame==CGRect(x:-883,y:158,width:252,height:270),
                   "negative-origin display retains relative grip")
        case 19:
            expect(a.data[57]==0 && model.info.people.allSatisfy(\.sample) &&
                   !home.dragging && !a.quickTasks.isVisible && !day.homeMoved,"offline run finishes without stuck input")
            print("room-controls verdict",passed)
        default:break
        }
    }
}
#endif
