#if QA
import AppKit

// --qa 24 --day-check. Exercise the native binding with two mock windows
// owned by this process. No external target or live mouse event is needed.
extension Inspection {
    private static var updatesAtVideo=0
    private static var queriesAtVideo=0
    private func dayExpect(_ ok:Bool,_ label:String) {
        if !ok {dayPassed=false}
        print("day-check",ok ? "PASS":"FAIL",label)
    }

    // Replay the same sample pose and a stationary ordinary window. Toggling
    // only the indoor slot must change both the actual paint and hit testing.
    private func checkIndoorInput(_ id:Int) {
        guard let p=pointForPet(0),a.data.count==278,a.data[18] != 6 else {
            dayExpect(false,"indoor packet with an opaque sample")
            return
        }
        let layer=a.layers[0],sprite=layer.sprite,top=a.desktop.ceiling
        let normalInput=sprite.onMouse
        var sent=0
        sprite.onMouse={op,position in
            sent+=1
            return normalInput?(op,position) ?? false
        }
        defer {
            sprite.onMouse=normalInput
            if sprite.held {mouse(.leftMouseUp,p)}
            a.quickTasks.dismiss(respond:false)
            layer.update(a.data,a.engine,top,a.desktop.syntheticPointer,scene:a.desktop.clipScene,
                         behindWithoutExit:WindowRules.shared.behindWithoutExit)
        }
        let w=Int(ceil(layer.last.width)),h=Int(ceil(layer.last.height))
        func opaque()->Int {
            guard (1...1024).contains(w),(1...1024).contains(h),
                  let g=CGContext(data:nil,width:w,height:h,bitsPerComponent:8,
                                  bytesPerRow:w*4,space:rgba,bitmapInfo:bgra) else{return -1}
            g.clear(CGRect(x:0,y:0,width:w,height:h))
            g.translateBy(x:0,y:CGFloat(h));g.scaleBy(x:1,y:-1)
            sprite.paint(g)
            return withExtendedLifetime(g) {
                guard let pixels=g.data?.assumingMemoryBound(to:UInt8.self) else{return -1}
                var count=0
                for i in 0..<(w*h) where pixels[i*4+3]>20 {count+=1}
                return count
            }
        }
        var scene=GameClip.Scene(),packet=a.data
        var window=GameClip.Window(id:id,owner:getpid(),frame:layer.last,game:false)
        scene.update([window])
        func paint() {layer.update(packet,a.engine,top,p,scene:scene,behindWithoutExit:false)}
        // Establish a stationary window without a temporary cover event.
        packet[18]=6;packet[272]=0;paint()
        packet[18]=a.data[18];paint()
        let before=opaque()
        dayExpect(before>100 && layer.accepting && !layer.host.ignoresMouseEvents && scene.baseCover.isEmpty,
                  "a normal walker remains visible at a stationary window")
        packet[272]=1;paint()
        mouse(.leftMouseDown,p);mouse(.rightMouseDown,p)
        dayExpect(opaque()==0 && !layer.accepting && layer.host.ignoresMouseEvents && !sprite.held &&
                  sent==0 && !a.quickTasks.isVisible,"indoor flag hides the body and blocks both mouse buttons")
        packet[272]=0;paint()
        dayExpect(opaque()==before && layer.accepting,"leaving the room restores the body and hit testing")
        window.frame.size.width=ceil(window.frame.width/2)
        scene.update([window])
        packet[272]=1;paint()
        let partial=opaque()
        dayExpect(partial>0 && partial<before,"partial room cover leaves a visible part of the body")
    }

    // Move the selected fixture over an opaque point, dispatch only to our
    // own view, then restore it before the next engine tick.
    private func checkDayInput(_ window:NSWindow,_ work:CGRect) {
        guard let point=pointForPet(0),a.desktop.clipScene.activity?.id==window.windowNumber else {
            dayExpect(false,"opaque sample point and a pinned window")
            return
        }
        let layer=a.layers[0],old=window.frame,top=a.desktop.ceiling
        func refresh(_ frame:CGRect,_ pointer:CGPoint) {
            window.setFrame(frame,display:true)
            a.desktop.update(a.engine,CACurrentMediaTime(),false,true)
            layer.update(a.data,a.engine,top,pointer,scene:a.desktop.clipScene,
                         behindWithoutExit:WindowRules.shared.behindWithoutExit)
        }
        refresh(old,point)
        let available=layer.accepting && !layer.host.ignoresMouseEvents && !layer.sprite.held
        defer {
            if layer.sprite.held {mouse(.leftMouseUp,point)}
            a.quickTasks.dismiss(respond:false)
            refresh(old,a.desktop.syntheticPointer)
        }
        let rect=CGRect(x:max(work.minX,min(point.x-old.width/2,work.maxX-old.width)),
                        y:max(work.minY,min(point.y-old.height/2,work.maxY-old.height)),
                        width:old.width,height:old.height)
        mouse(.leftMouseDown,point)
        let captured=layer.sprite.held
        refresh(flip(rect,top),point)
        mouse(.rightMouseDown,point)
        dayExpect(captured && !layer.sprite.held && !a.quickTasks.isVisible,
                  "a right-click cancels an existing grip even when its pixel has just been covered")
        refresh(flip(rect,top),point)
        let covered=a.desktop.gameCover.contains(where:{$0.contains(point)}) &&
            a.desktop.clipScene.windows.contains(where:{$0.id==window.windowNumber && !$0.game}) &&
            !layer.accepting && layer.host.ignoresMouseEvents && !layer.sprite.gameMask.isEmpty
        mouse(.leftMouseDown,point)
        dayExpect(available && covered && !layer.sprite.held,"pinned ordinary window blocks drag start on opaque body")
        mouse(.rightMouseDown,point)
        dayExpect(available && covered && !a.quickTasks.isVisible && a.quickTasks.pet==nil,
                  "pinned ordinary window blocks right click on opaque body")
    }

    // Draw the app's own tile into a new bitmap. No window capture is used.
    // Compare all four channels against the shared, unscaled source tile.
    private func checkHomePixels(_ day:DayController,_ house:NSWindow?) {
        let top=a.desktop.ceiling
        let work=a.homeScreen,scene=a.desktop.clipScene
        guard let house,let view=house.contentView,let phase=a.home.phase,
              let source=day.cottagePixels(phase:phase),source.count==168*180*4,
              let i=scene.work.firstIndex(of:work),scene.displays.indices.contains(i),
              var frame=a.roomPlacement.frame,frame.size==view.bounds.size else {
            dayExpect(false,"native home and shared source tile")
            return
        }
        let display=scene.displays[i],original=frame
        let factor=min(2.5,max(0.75,(min(display.width,display.height)/1080*4).rounded()/4))
        let expected=CGSize(width:336*factor,height:360*factor)
        let inset=min((10*factor).rounded(),work.width-expected.width)
        let left=day.homeSide<0 ? work.minX+inset:work.maxX-expected.width-inset
        print("day-check room size",Int(frame.width),Int(frame.height),"scale",factor)
        dayExpect(frame==CGRect(origin:CGPoint(x:left,y:work.maxY-expected.height),size:expected),
                  "native room matches its full display and Dock work area")
        let data=[UInt8](source),width=Int(frame.width),height=Int(frame.height)
        func render(_ cuts:[CGRect])->Bool {
            guard house.isVisible,house.frame==flip(frame,top),view.bounds.size==expected,
                let bitmap=CGContext(data:nil,width:width,
                height:height,bitsPerComponent:8,bytesPerRow:width*4,space:rgba,bitmapInfo:bgra) else{return false}
            NSGraphicsContext.saveGraphicsState()
            defer {NSGraphicsContext.restoreGraphicsState()}
            NSGraphicsContext.current=NSGraphicsContext(cgContext:bitmap,flipped:false)
            view.draw(view.bounds)
            guard let pixels=bitmap.data?.assumingMemoryBound(to:UInt8.self) else{return false}
            // Sample each destination pixel's centre, with CoreGraphics'
            // lower source index at an exact edge. Never interpolate colors.
            let xs=(0..<width).map {((2*$0+1)*168-1)/(2*width)}
            var shown=0,hidden=0,mismatches=0
            for y in 0..<height {
                let sy=((2*y+1)*180-1)/(2*height)
                for x in 0..<width {
                    let i=4*(y*width+x),j=4*(sy*168+xs[x])
                    let p=CGPoint(x:frame.minX+CGFloat(x)+0.5,y:frame.minY+CGFloat(y)+0.5)
                    let cut=cuts.contains(where:{$0.contains(p)})
                    if data[j+3]>0 {if cut {hidden+=1} else {shown+=1}}
                    for c in 0..<4 where pixels[i+c] != (cut ? 0:data[j+c]) {mismatches+=1}
                }
            }
            print("day-check house pixels",shown,"covered",hidden,"channel differences",mismatches)
            return mismatches==0 && shown>100 && (cuts.isEmpty || hidden>100)
        }
        dayExpect(render([]),"native room preserves nearest-neighbor colors and alpha")
        func cut(_ x:CGFloat,_ y:CGFloat,_ w:CGFloat,_ h:CGFloat)->CGRect {
            CGRect(x:frame.minX+(x*factor).rounded(),y:frame.minY+(y*factor).rounded(),
                   width:(w*factor).rounded(),height:(h*factor).rounded())
        }
        let cuts=[cut(51,37,145,131),cut(146,103,132,191)]
        a.home.update(day,frame:frame,ceiling:top,cover:cuts)
        dayExpect(render(cuts),"overlapping covers clear only obscured house pixels")
        let placed=a.home.update(day,frame:frame,ceiling:top,cover:[frame])
        dayExpect(placed && !house.isVisible && a.homeScreen==work,"fully covered house hides its native panel")
        a.home.update(day,frame:frame,ceiling:top,cover:[])
        dayExpect(render([]),"uncovered house restores its exact pixels")
        let side=day.homeSide
        day.setHome(side:-side,visible:true)
        frame=a.engine.roomFrame(work:work,display:display,side:-side) ?? .zero
        a.home.update(day,frame:frame,ceiling:top,cover:[])
        dayExpect(day.homeSide == -side && render([]),"opposite side preserves all indoor seats without mirroring")
        day.setHome(side:side,visible:true)
        a.home.update(day,frame:original,ceiling:top,cover:[])
    }

    private func checkRoomScale() {
        // Explicit expected sizes at rounding boundaries, including portrait
        // and negative origins. These aren't computed by the product formula.
        let cases:[(CGFloat,CGFloat,CGFloat,CGFloat)]=[
            (480,252,270,8),(944,252,270,8),(945,336,360,10),(1214,336,360,10),
            (1215,420,450,13),(1485,504,540,15),(1755,588,630,18),(2025,672,720,20),
            (2295,756,810,23),(2565,840,900,25),(3600,840,900,25)]
        dayExpect(cases.allSatisfy {edge,w,h,gap in
            let wide=CGRect(x:-5000,y:0,width:5000,height:edge)
            let tall=CGRect(x:0,y:-5000,width:edge,height:5000)
            return a.engine.roomFrame(work:wide,display:wide,side:-1)==CGRect(x:-5000+gap,y:edge-h,width:w,height:h) &&
                   a.engine.roomFrame(work:tall,display:tall,side:1)==CGRect(x:edge-gap-w,y:-h,width:w,height:h)
        },"landscape and portrait scale in quarters across both limits")
        let small=CGRect(x:-1920,y:0,width:1920,height:1080)
        let large=CGRect(x:-2560,y:0,width:2560,height:1440)
        let work=CGRect(x:-1000,y:60,width:1000,height:670)
        var cache=RoomPlacement()
        func place(_ screen:CGRect,_ area:CGRect,_ side:Int)->CGRect? {
            cache.resolve(a.engine,work:area,display:screen,side:side)
        }
        let first=CGRect(x:-990,y:370,width:336,height:360)
        dayExpect((0..<100).allSatisfy{_ in place(small,work,-1)==first} && cache.queries==1 &&
                  place(large,work,-1)==CGRect(x:-987,y:280,width:420,height:450) && cache.queries==2,
                  "a monitor change resizes a cached room even with identical work area")
        let moved=work.offsetBy(dx:0,dy:24)
        dayExpect(place(large,moved,-1)==CGRect(x:-987,y:304,width:420,height:450) &&
                  place(large,moved,1)==CGRect(x:-433,y:304,width:420,height:450) && cache.queries==4,
                  "moving the Dock and changing sides invalidate placement once each")
        let tiny=CGRect(x:-500,y:60,width:400,height:300)
        dayExpect((0..<100).allSatisfy{_ in place(large,tiny,1)==nil} && cache.queries==5 &&
                  a.engine.send(51,[-500,60,400,300,-2560,0,2560,1440,1])==0,
                  "a valid but unavailable room does not repeat a layout query")
        let invalid:[[Double]]=[[],[0,0,900,600,0,0,900,600],[0,0,900,600,0,0,900,600,0],
                                [0,0,900,600,0,0,800,600,1],[0,0,900,600,0,0,0,600,1],
                                [0,0,900,600,0,0,.nan,600,1],[0,0,-1,1,0,0,0,0,-1]]
        dayExpect(invalid.allSatisfy{a.engine.send(51,$0) == -1} &&
                  a.engine.send(51,[0,0,900,600,0,0,900,600,1],"x") == -1,
                  "malformed display layouts are rejected")
    }

    private func dayGeometry() {
        let left=CGRect(x:-900,y:-300,width:900,height:600)
        let right=CGRect(x:0,y:0,width:1100,height:800)
        let p=CGPoint(x:-20,y:299),q=CGPoint(x:90,y:799)
        var home=HomeDisplay()
        func place(_ feet:[CGPoint],_ now:Double)->CGRect? {
            home.choose([right,left],feet:feet,now:now)
        }
        dayExpect(place([p,q],0)==left,"tie uses first walker on negative-origin display")
        dayExpect(place([q,q,p],0.1)==left && place([p,q],0.2)==left,"brief crossing does not move home")
        dayExpect(place([p,q,q],0.3)==left && place([p,q,q],0.6)==right && place([],1)==nil,
                  "majority settles on one display and last departure clears it")
        dayExpect(place([p,p,p,p,q,q],2)==left && place([q,p,q,p,q,p],2.1)==left &&
                  place([q,p,q,p,q,p],2.6)==left && place([p,q,q,q,q,p],2.7)==left &&
                  place([p,q,q,q,q,p],3)==right && home.choose([left],feet:[p],now:4)==left,
                  "six walkers keep a settled tie and leave a disconnected display")
        func fallback(_ work:CGRect,_ side:Int)->CGRect? {
            a.engine.roomFrame(work:work,display:.zero,side:side)
        }
        dayExpect(fallback(left,-1)==CGRect(x:-890,y:-60,width:336,height:360) &&
                  fallback(left,1)==CGRect(x:-346,y:-60,width:336,height:360) &&
                  fallback(right,1)==CGRect(x:754,y:440,width:336,height:360),
                  "room uses the same bottom inset and size on either side")
        let snug=CGRect(x:-336,y:0,width:336,height:360)
        dayExpect(fallback(snug,1)==snug &&
                  fallback(snug.insetBy(dx:0,dy:0.5),1)==nil &&
                  fallback(snug.insetBy(dx:0.5,dy:0),-1)==nil &&
                  fallback(right,0)==nil && PixelHome.bitmap(Data(count:56*45*4))==nil,
                  "room must fit and old tile size is rejected")
        checkRoomScale()
        let invalid:[[Double]]=[[],[1,2,3],[0,0,0,0,1],[0,0,-1,1],[0,0,100,0],[1,0,0,0],
                                [.infinity,0,900,600],[0,0,.nan,600],[2147483640,0,900,600]]
        dayExpect(invalid.allSatisfy{a.engine.send(50,$0) == -1} && a.engine.send(50,[0,0,0,0],"x") == -1,
                  "malformed home screen messages are rejected")
        dayExpect(a.data.count==278 && WalkPacket.indoor(0)==272 && WalkPacket.indoor(5)==277 &&
                  WalkPacket.thought(5)==265,"indoor lanes preserve thought and diagnostic fields")
        var scene=GameClip.Scene()
        let front=GameClip.Window(id:5,owner:2,frame:CGRect(x:0,y:0,width:50,height:100),game:false)
        let pinned=GameClip.Window(id:6,owner:3,frame:CGRect(x:0,y:0,width:100,height:100),game:false)
        scene.update([front,pinned])
        scene.protect(pinned.token)
        let exposed=CGRect(x:50,y:0,width:50,height:100)
        var passage=GameClip.Passage()
        dayExpect(scene.gameCover==[exposed] &&
                  passage.regions(scene,body:exposed,support:6,held:true,behindWithoutExit:false)==[exposed],
                  "pinned mask follows visible fragments even during drag")
        let reused=GameClip.Window(id:6,owner:4,frame:pinned.frame,game:false)
        scene.update([reused])
        dayExpect(scene.gameCover.isEmpty,"reused ID with another owner is not protected")
        dayExpect(GameClip.fullyCovered(pinned.frame,by:[front.frame,exposed]) &&
                  !GameClip.fullyCovered(pinned.frame,by:[front.frame]),
                  "thought hidden only when all of the body is behind")
    }

    func checkDay(_ step:Int) {
        guard a.testing && a.isolated && a.desktop.synthetic && !WindowRules.shared.persists,
              let lake,let hills,let work=a.desktop.work.first,let m=a.model else{
            dayExpect(false,"isolated two-window fixture")
            return
        }
        let day=m.day,top=a.desktop.ceiling
        let first=lake.windowNumber,second=hills.windowNumber
        let side=CGRect(x:work.minX+0.10*work.width,y:work.minY+0.12*work.height,
                        width:0.30*work.width,height:0.24*work.height).integral
        let other=side.offsetBy(dx:(work.width*0.48).rounded(),dy:0)
        func show(_ window:NSWindow,_ frame:CGRect) {
            window.setFrame(flip(frame,top),display:true)
            window.orderFrontRegardless()
            a.desktop.nextRead=0
        }
        func menu() {
            if let point=pointForPet(0) {mouse(.rightMouseDown,point)}
            dayExpect(a.quickTasks.isVisible && !a.quickTasks.showingHomework,"right-click step "+String(step))
        }
        func choose(_ mode:DayMode) {
            dayExpect(day.choose(mode) && day.mode==mode,"select "+String(describing:mode))
            a.quickTasks.dismiss(respond:false)
        }
        func trace(_ phase:String) {
            func role(_ id:Int?)->String {id==first ? "lake":id==second ? "hills":"other"}
            let stack=a.desktop.clipScene.windows.filter{$0.id==first || $0.id==second}
            print("day-check focus",phase,"order",stack.map{role($0.id)},
                  "front",role(a.desktop.externalFront?.id),"pin",role(day.pinned?.id),
                  "target",role(day.target?.token.id))
        }
        switch step {
        case 0:
            a.conceal()
            m.samples(1)
            m.edit {p in p.walk=0;p.life=0;p.jump=0;p.climb=0}
            a.engine.send(14,[1]);m.refresh()
            a.desktop.qaFrontOwner=nil
            dayGeometry()
        case 1:
            dayExpect(day.mode == .free && day.homeVisible && day.homeSide==1,"session defaults")
            menu()
            dayExpect(!day.choose(.game) && !day.message.isEmpty && a.quickTasks.isVisible,"missing focused target keeps menu")
            dayExpect(!day.choose(.boss) && day.mode == .free && day.sends==0,"no game cannot attach to another app")
            a.quickTasks.dismiss(respond:false)
            day.setHome(side:-1,visible:false)
            day.setHome(side:-1,visible:false)
            dayExpect(day.sends==1 && day.homeSide == -1 && !day.homeVisible,"one home update")
        case 2:
            dayExpect(a.homeScreen.isEmpty && NSApp.window(withWindowNumber:a.home.windowNumber)?.isVisible != true,
                      "hide only the house")
            day.setHome(side:-1,visible:true)
            show(lake,side);a.desktop.qaFrontOwner=getpid()
        case 3:
            menu()
            show(hills,other)
            choose(.video)
            dayExpect(day.target?.token.id==first && day.target?.frame==side,"capture window before a different window comes forward")
            daySends=day.sends
            Self.updatesAtVideo=a.homeUpdates
            Self.queriesAtVideo=a.roomPlacement.queries
        case 4:
            dayExpect(day.sends==daySends && day.target?.token.id==first &&
                      a.desktop.clipScene.gameCover.contains(side) && a.desktop.menuCover.contains(flip(side,top)),
                      "stable window masks both pet and menu without repeated commands")
            let wrong=GameClip.Token(id:first,owner:getpid()+1)
            dayExpect(DayWindow(a.desktop,mode:.video,token:wrong)==nil,"owner mismatch cannot claim the pin")
            checkDayInput(lake,work)
        case 5:
            lake.setFrame(flip(side.insetBy(dx:8,dy:9).offsetBy(dx:19,dy:14),top),display:true)
            a.desktop.nextRead=0
        case 6:
            dayExpect(day.target?.frame==flip(lake.frame,top) && day.sends==daySends+1,"move and resize update the same target once")
            dayExpect(a.desktop.work.contains(a.homeScreen) && Self.updatesAtVideo>0 &&
                      a.homeUpdates==Self.updatesAtVideo && a.roomPlacement.queries==Self.queriesAtVideo,
                      "window movement does not resend the home work area")
            lake.orderOut(nil);a.desktop.nextRead=0
        case 7:
            dayExpect(day.mode == .video && day.target==nil && day.pinned?.id==first &&
                      day.sends==daySends+2 && !day.message.isEmpty,"absence waits instead of adopting sibling")
            show(lake,side)
        case 8:
            dayExpect(day.target?.token.id==first && day.message.isEmpty && day.sends==daySends+3,"same ID and owner resume")
            menu();choose(.game)
            dayExpect(day.target?.token.id==first && a.desktop.clipScene.activity?.id==first,"ordinary game window")
        case 9:
            a.desktop.qaGameWindows=[second]
            menu();choose(.boss)
            dayExpect(day.target?.token.id==second,"Maple target is independent of focused window")
        case 10:
            // Two independent mock game windows have the same owner. Moving
            // the other one forward must not change the boss/hunt binding.
            a.desktop.qaGameWindows=[first,second]
            lake.orderFrontRegardless()
            menu()
            hills.orderOut(nil)
            dayExpect(!day.choose(.hunt) && day.mode == .boss && day.pinned?.id==second && day.target==nil,
                      "missing boss window cannot redirect hunt to a sibling")
            show(hills,other)
            lake.orderFrontRegardless()
            choose(.hunt)
            dayExpect(day.target?.token.id==second,"hunt keeps boss window behind a different game")
            // Inject only owner evidence into a copy of the inventory. No
            // unrelated process is opened, inspected or used as a fixture.
            var duplicate=a.desktop
            duplicate.observeActivityOwner(second,0)
            duplicate.observeActivityOwner(first,getpid()+1)
            dayExpect(!duplicate.replacedActivity,"unknown owner and a different ID are inconclusive")
            duplicate.observeActivityOwner(second,getpid()+1)
            day.observe(duplicate,now:CACurrentMediaTime())
            day.observe(a.desktop,now:CACurrentMediaTime())
            dayExpect(day.mode == .hunt && day.target==nil && day.pinned==nil &&
                      a.desktop.clipScene.activity==nil && a.desktop.gameCover.contains(other),
                      "retired owner cannot resume and independent game protection survives")
            a.desktop.qaGameWindows=[second]
        case 11:
            menu();choose(.work)
            dayExpect(day.target==nil && day.pinned==nil && a.desktop.clipScene.activity==nil &&
                      a.desktop.gameCover.contains(other),"work releases activity but keeps actual game cover")
            a.desktop.qaGameWindows=[]
            hills.orderOut(nil);lake.orderOut(nil);a.desktop.qaFrontOwner=nil
        case 12:
            menu();choose(.rest)
            dayExpect(day.target==nil && day.pinned==nil,"rest requires no window")
        case 13:
            let tray=NSMenu()
            a.menuNeedsUpdate(tray)
            if let item=tray.item(withTitle:"평소대로"),let action=item.action {
                _=NSApp.sendAction(action,to:item.target,from:item)
            }
            dayExpect(day.mode == .free && day.target==nil && day.pinned==nil,"return from the tray")
            m.all(false)
        case 14:
            dayExpect(a.homeScreen.isEmpty && NSApp.window(withWindowNumber:a.home.windowNumber)?.isVisible != true,
                      "no house when everyone is stopped")
            m.all(true)
        case 15:
            let house=NSApp.window(withWindowNumber:a.home.windowNumber)
            dayExpect(house?.isVisible==true && house?.ignoresMouseEvents==true &&
                      !a.desktop.clipScene.windows.contains(where:{$0.id==a.home.windowNumber}),
                      "empty desktop accepts clicks outside the house and excludes it as a target")
            checkHomePixels(day,house)
            checkIndoorInput(first)
            show(lake,side);a.desktop.qaFrontOwner=getpid()
        case 16:
            menu();choose(.video)
            daySends=day.sends
            show(hills,other)
        case 17:
            dayExpect(day.target?.token.id==first && day.sends==daySends,"unrelated window change sends nothing")
            a.desktop.qaFrontOwner=nil
        case 18:
            menu()
            dayExpect(!day.choose(.game) && day.mode == .video && day.pinned?.id==first &&
                      day.sends==daySends && a.quickTasks.isVisible,"invalid reselection preserves previous activity")
            a.quickTasks.dismiss(respond:false)
            a.desktop.qaFrontOwner=getpid()
        case 19:
            // Both documents have the same PID. Dismissing a key panel may
            // restore the old document, so recreate the user's window choice.
            trace("after dismissal")
            hills.makeKeyAndOrderFront(nil)
            menu()
            trace("right click")
            dayExpect(a.desktop.externalFront?.id==second && day.pinned?.id==first,
                      "new foreground before click is distinct from old pin")
            choose(.game)
            trace("reselected")
            dayExpect(day.target?.token.id==second,"explicit reselection picks new window")
            hills.orderOut(nil);a.desktop.nextRead=0
        case 20:
            dayExpect(day.mode == .game && day.target==nil && day.pinned?.id==second,"second window disappears")
            a.resumeDay()
        case 21:
            show(hills,other)
        case 22:
            dayExpect(day.mode == .free && day.target==nil && day.pinned==nil &&
                      a.desktop.clipScene.activity==nil && a.desktop.gameCover.isEmpty,
                      "a restored window cannot revive a cancelled activity")
        case 23:
            dayExpect(a.data[57]==0 && m.info.people.allSatisfy(\.sample),"offline run without core errors")
            print("day-check verdict",dayPassed)
        default:break
        }
    }
}
#endif
