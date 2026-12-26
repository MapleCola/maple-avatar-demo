#if QA
import AppKit

extension Inspection {
    private func expectActivity(_ ok:Bool,_ label:String) {
        if !ok {activityMenuPassed=false}
        print("activity-menu",ok ? "PASS":"FAIL",label)
    }

    // Only our in-process views at their real AppKit offsets. Never capture
    // the screen or a different application's windows.
    private func activityPreview(_ name:String)->Bool {
        let panel=a.quickTasks
        guard let overlay=panel.pet?.lane,let menu=panel.contentView,
              a.layers.indices.contains(overlay),let plan=panel.menuState?.layout else{return false}
        let target=plan.target
        let body=a.layers[overlay].sprite
        var area=a.layers[overlay].host.frame.union(panel.frame)
        var views:[NSView]=[body,menu]
        if name=="around-indoor" {
            guard let home=NSApp.window(withWindowNumber:a.home.windowNumber),
                  home.isVisible,let room=home.contentView else{return false}
            area=area.union(home.frame)
            views.insert(room,at:0)
        }
        let bounds=area.insetBy(dx:-14,dy:-14).integral
        let scale=panel.backingScaleFactor
        guard let rep=NSBitmapImageRep(bitmapDataPlanes:nil,pixelsWide:Int(bounds.width*scale),
            pixelsHigh:Int(bounds.height*scale),bitsPerSample:8,samplesPerPixel:4,hasAlpha:true,
            isPlanar:false,colorSpaceName:.deviceRGB,bytesPerRow:0,bitsPerPixel:0),
              let context=NSGraphicsContext(bitmapImageRep:rep) else{return false}
        NSGraphicsContext.saveGraphicsState()
        NSGraphicsContext.current=context
        context.cgContext.scaleBy(x:scale,y:scale)
        context.cgContext.clear(CGRect(origin:.zero,size:bounds.size))
        for view in views {
            view.layoutSubtreeIfNeeded()
            guard let window=view.window,let bitmap=view.bitmapImageRepForCachingDisplay(in:view.bounds) else{continue}
            view.cacheDisplay(in:view.bounds,to:bitmap)
            let rect=window.frame.offsetBy(dx:-bounds.minX,dy:-bounds.minY)
            // The transparent middle of the arc must preserve the walker.
            // NSImageRep.draw(in:) copies transparent bytes over prior pixels.
            if let picture=bitmap.cgImage {
                context.cgContext.setBlendMode(.normal)
                context.cgContext.draw(picture,in:rect)
            }
        }
        NSGraphicsContext.restoreGraphicsState()
        rep.size=bounds.size
        guard let png=rep.representation(using:.png,properties:[:]) else{return false}
        do {try png.write(to:dest.appendingPathExtension(name+".png"))} catch {return false}
        let relative=[target.minX-bounds.minX,bounds.maxY-target.maxY,target.width,target.height]
        let centers=plan.bubbles.map{[$0.midX-bounds.minX,bounds.maxY-$0.midY]}
        print("activity-menu points",name,"scale",scale,"target",relative,"centers",centers)
        var filled=0
        for y in 1...9 {for x in 1...9 {
            let sampleX=Int((target.minX-bounds.minX+target.width*CGFloat(x)/10)*scale)
            let sampleY=Int((bounds.maxY-target.maxY+target.height*CGFloat(y)/10)*scale)
            if sampleX>=0 && sampleY>=0 && sampleX<rep.pixelsWide && sampleY<rep.pixelsHigh &&
                (rep.colorAt(x:sampleX,y:sampleY)?.alphaComponent ?? 0)>0.1 {filled+=1}
        }}
        return filled>=10
    }
    // Sample the panel only. The halo test uses a ring outside the emoji,
    // since the rest and reward glyphs have yellow pixels even when idle.
    private func activityPixels(_ lit:Int?)->Bool {
        guard let view=a.quickTasks.contentView,let plan=a.quickTasks.menuState?.layout,
              !plan.scrolling,!plan.bubbles.isEmpty else{return false}
        return Self.activityColors(view,plan,lit)
    }
    private static func activityColors(_ view:NSView,_ plan:ActivityLayout,_ lit:Int?)->Bool {
        view.layoutSubtreeIfNeeded()
        guard let bitmap=view.bitmapImageRepForCachingDisplay(in:view.bounds) else{return false}
        view.cacheDisplay(in:view.bounds,to:bitmap)
        let sx=CGFloat(bitmap.pixelsWide)/plan.frame.width,sy=CGFloat(bitmap.pixelsHigh)/plan.frame.height
        for (i,r) in plan.bubbles.enumerated() {
            func pixel(_ x:CGFloat,_ y:CGFloat)->NSColor? {
                let px=Int((r.midX-plan.frame.minX+x)*sx),py=Int((plan.frame.maxY-r.midY+y)*sy)
                guard px>=0,px<bitmap.pixelsWide,py>=0,py<bitmap.pixelsHigh else{return nil}
                return bitmap.colorAt(x:px,y:py)?.usingColorSpace(.sRGB)
            }
            var ring=0,ink=0
            for n in 0..<12 {
                let a=CGFloat(n)*CGFloat.pi/6
                guard let c=pixel(cos(a)*20,sin(a)*20),c.alphaComponent>0.9 else{return false}
                let yellow=c.redComponent-c.blueComponent>0.18
                if c.redComponent>0.85 && c.greenComponent>0.79 && yellow==(lit==i) {ring+=1}
            }
            for y in -10...10 {for x in -10...10 {
                if let c=pixel(CGFloat(x),CGFloat(y)),min(c.redComponent,c.greenComponent)<0.70 {ink+=1}
            }}
            guard ring>=10,ink>=8 else{return false}
        }
        return true
    }
    private func activityPoint(_ lane:Int)->CGPoint? {
        let k=WalkPacket.body(lane),d=a.data
        guard a.layers.indices.contains(lane),d[k]>0,d[k+3]>0,let tex=a.layers[lane].sprite.texture else{return nil}
        for y in [168,155,180,158,148,190,135,124,102,95] {
            for x in [150,142,158,136,164] where tex.opaque(x:x,y:y) {
                return CGPoint(x:d[k+1]+(Double(d[k+4]>0 ? 299-x:x)-149.5)*d[k+3],
                               y:d[k+2]+(Double(y)-199.5)*d[k+3])
            }
        }
        return nil
    }
    private func activityKey(_ code:UInt16,_ text:String) {
        let panel=a.quickTasks
        guard panel.isVisible,let key=NSEvent.keyEvent(with:.keyDown,location:.zero,modifierFlags:[],
            timestamp:ProcessInfo.processInfo.systemUptime,windowNumber:panel.windowNumber,context:nil,
            characters:text,charactersIgnoringModifiers:text,isARepeat:false,keyCode:code) else{return}
        NSApp.sendEvent(key)
    }
    private func activityClick(_ index:Int) {
        let panel=a.quickTasks
        guard panel.isVisible,!panel.showingHomework,let plan=panel.menuState?.layout,!plan.scrolling else{
            expectActivity(false,"menu target \(index)");return
        }
        let center:CGPoint
        if index<0 {
            let id = -index-1
            guard plan.auxiliary.indices.contains(id),!plan.auxiliary[id].isNull else {
                expectActivity(false,"auxiliary target \(index)");return
            }
            let box=plan.auxiliary[id]
            center=CGPoint(x:box.midX,y:box.midY)
        } else if plan.bubbles.indices.contains(index) {
            let r=plan.bubbles[index]
            center=CGPoint(x:r.midX,y:r.midY)
        } else {expectActivity(false,"command target \(index)");return}
        panel.contentView?.layoutSubtreeIfNeeded()
        clickView(panel,center.x-panel.frame.minX,panel.frame.maxY-center.y)
    }
    private func activityArcChecks() {
        let screen=CGRect(x:-1512,y:74,width:1512,height:875)
        let body=CGRect(x:-822,y:75,width:132,height:180)
        func plan(_ rect:CGRect,_ covers:[CGRect]=[],_ active:Bool=false)->ActivityLayout? {
            ActivityLayout.fit(near:rect,in:screen,peers:[rect.offsetBy(dx:176,dy:0)],
                               blocked:covers,maple:false,error:false,active:active)
        }
        guard let normal=plan(body),normal.bubbles.count==5 else {
            expectActivity(false,"arc setup");return
        }
        let b=normal.bubbles
        var press=ActivityPress()
        let game=ActivityPress.Choice(index:0,maple:false,mode:.game)
        let selected=ActivityPress.Choice(index:0,maple:false,mode:.free)
        let boss=ActivityPress.Choice(index:0,maple:true,mode:.boss)
        press.begin(game,at:1)
        expectActivity(!press.finish(selected,at:2) && !press.finish(game,at:3),
                       "same button with a different action consumes a stale press")
        press.begin(game,at:4)
        expectActivity(!press.finish(boss,at:5),"same slot on a different page cannot inherit a press")
        press.begin(game,at:6)
        press.cancel()
        expectActivity(!press.finish(game,at:7),"a key or cancellation consumes the old selection")
        press.begin(game,at:9)
        expectActivity(!press.finish(game,at:8) && press.finish(game,at:10) && !press.finish(game,at:11),
                       "an older release cannot steal a newer selection")
        expectActivity(abs(b[0].midX-body.midX)<=1 && b[0].minY>body.maxY &&
            b[1].maxX<body.minX && b[2].minX>body.maxX &&
            b[1].midY<body.maxY && b[1].midY>body.midY && b[2].midY==b[1].midY,
            "game overhead and two ear choices")
        expectActivity(b[3].maxX<body.minX && b[4].minX>body.maxX && b[3].midY<body.midY &&
            b[4].midY==b[3].midY && b[3].midX<b[1].midX && b[4].midX>b[2].midX,
            "Maple at left foot and rest at right foot")
        let active=plan(body,[],true)
        expectActivity(active?.bubbles==b && normal.auxiliary[1].isNull &&
            active?.auxiliary[1].isNull==false,"active keeps size and exposes release")
        let edgeBody=body.offsetBy(dx:screen.minX+3-body.minX,dy:0)
        let edge=plan(edgeBody)
        expectActivity(edge?.bubbles.count==5 && screen.contains(edge!.frame) &&
            edge!.bubbles[2].minX>edgeBody.maxX && edge!.bubbles[4].minX>edgeBody.maxX &&
            !edge!.intersects([edgeBody]),"edge keeps both safe right-hand choices")
        let protected=plan(body,[b[3]])
        expectActivity(protected?.bubbles.count==5 && !protected!.intersects([b[3]]) &&
            [0,1,2,4].allSatisfy{protected!.bubbles[$0]==b[$0]},"cover moves only one blocked choice")
        let main=ActivityCommand.main,sub=ActivityCommand.maple
        expectActivity(main.map(\.symbol)==["🎮","📺","💼","🍁","😴"] &&
            sub.map(\.symbol)==["🐉","💰"] && (main+sub).allSatisfy{$0.symbol.count==1},
            "one native emoji per activity in shortcut order")
        expectActivity((main+sub).allSatisfy {
            !$0.title.isEmpty && $0.hint(active:true).contains($0.title) && $0.hint(active:false).contains($0.title)
        },"the tooltip always names the command")
        expectActivity(b.allSatisfy {r in
            let dx=body.midX-r.midX,dy=body.midY-r.midY,f=(r.width/2+4)/hypot(dx,dy)
            return (52...56).contains(r.width) && r.width==r.height &&
                normal.contains(CGPoint(x:r.midX+f*dx,y:r.midY+f*dy)) &&
                !normal.contains(CGPoint(x:r.minX+1,y:r.minY+1))
        },"round hit regions include the pet-facing tails but pass corner clicks through")
        expectActivity([0.19,0.5,1.0,1.5].allSatisfy{scale in
            let t=CGRect(x:body.midX-body.width*scale/2,y:body.minY,width:body.width*scale,height:body.height*scale)
            guard let layout=plan(t,[],true) else{return false}
            return layout.bubbles.count==5 && !layout.intersects([t]) &&
                !layout.contains(CGPoint(x:t.midX,y:t.midY))
        },"miniature and 50, 100, 150 percent pets have a clear center")
        func marks(_ items:[ActivityCommand],_ mode:DayMode)->[Int] {
            items.indices.filter{items[$0].selected(mode)}
        }
        expectActivity(marks(main,.free).isEmpty && marks(sub,.free).isEmpty,"no glow in free mode")
        expectActivity(marks(main,.game)==[0] && marks(main,.video)==[1] && marks(main,.work)==[2] &&
            marks(main,.rest)==[4],"only the chosen activity glows")
        expectActivity(marks(main,.boss)==[3] && marks(main,.hunt)==[3] &&
            marks(sub,.boss)==[0] && marks(sub,.hunt)==[1],"Maple glows with one subchoice")
    }
    // --qa 24 --activity-menu. Add --indoor-menu and use 32 seconds to
    // exercise a real seat with the sample walker and our own room window.
    // Pointer and key events stay in the app's synthetic fixture.
    func checkActivityMenu(_ step:Int) {
        guard a.testing,a.isolated,a.desktop.synthetic,let m=a.model,m.test,let lake,
              let work=a.desktop.work.first else{expectActivity(false,"isolated input");return}
        let panel=a.quickTasks,day=m.day
        let middle=m.info.people.map(\.lane).filter{$0 != 0 && activityPoint($0) != nil}.min {
            abs(a.data[WalkPacket.body($0)+1]-work.midX)<abs(a.data[WalkPacket.body($1)+1]-work.midX)
        } ?? 1
        func open(_ requested:Int?=nil)->Bool {
            let lane=requested ?? middle
            guard let point=activityPoint(lane) else{return false}
            mouse(.rightMouseDown,point,lane:lane)
            return panel.isVisible && !panel.showingHomework && panel.pet?.lane==lane &&
                panel.menuState?.items.count==5 && panel.menuState?.maple==false
        }
        func closed(_ mode:DayMode)->Bool {
            day.mode==mode && !panel.isVisible && panel.pet==nil &&
                !m.info.people.contains(where:\.menu)
        }
        func save(_ name:String) {
            if let view=panel.contentView {view.layoutSubtreeIfNeeded();shot(view,name)}
        }
        func key(_ n:Int) {
            let codes:[UInt16]=[18,19,20,21,23]
            activityKey(codes[n-1],String(n))
        }
        switch step {
        case 0:
            a.conceal()
            m.samples(6)
            for i in m.info.people.indices.reversed() {
                m.select(i)
                m.edit {p in p.walk=0;p.jump=0;p.life=0;p.climb=0}
            }
            a.desktop.qaFrontOwner=nil
            expectActivity(m.info.people.allSatisfy(\.sample) && day.mode == .free,"offline pair")
            activityArcChecks()
        case 1:
            guard let selected=m.info.people.firstIndex(where:{$0.lane==middle}) else {
                expectActivity(false,"center sample");return
            }
            let before=m.info.people[selected].status
            expectActivity(open(),"right-click opens five choices")
            expectActivity(m.info.people[selected].status==before && !m.info.people[selected].refreshing &&
                !m.info.people[selected].refreshable,"activity menu does not request homework")
            if let plan=panel.menuState?.layout {
                let area=panel.menuState!.display
                expectActivity(area.contains(panel.frame) && plan.bubbles.count==5 &&
                    !plan.intersects([plan.target]),"menu fits and leaves pet uncovered")
                let b=plan.bubbles
                expectActivity(b.count==5 && b[0].minY>plan.target.maxY &&
                    b[1].maxX<plan.target.minX && b[3].maxX<plan.target.minX &&
                    b[2].minX>plan.target.maxX && b[4].minX>plan.target.maxX &&
                    b[3].midY<b[1].midY && b[4].midY<b[2].midY,"real walker centered inside the arc")
                panel.updatePointer(CGPoint(x:plan.target.midX,y:plan.target.midY))
                let passes=panel.ignoresMouseEvents
                if let help=plan.auxiliary.first {panel.updatePointer(CGPoint(x:help.midX,y:help.midY))}
                expectActivity(passes && !panel.ignoresMouseEvents,"gaps pass through and controls accept clicks")
            }
            // Queue a real local click immediately, without a dwell timer.
            activityClick(-1)
        case 2:
            let target=m.info.people.first{$0.ticket==panel.pet?.ticket}
            expectActivity(panel.isVisible && panel.showingHomework && target?.lane != 0 &&
                target?.rows.count==5 && target?.status != "조회 전","one click opens homework")
            save("homework")
            activityKey(51,"\u{8}")
        case 3:
            expectActivity(panel.isVisible && !panel.showingHomework && panel.menuState?.items.count==5,
                           "back from homework")
            let owner=m.info.people.first{$0.ticket==panel.pet?.ticket}
            expectActivity(owner?.refreshing==false && owner?.refreshable==false,
                           "back leaves the activity menu open without watching homework")
            save("choices");expectActivity(activityPreview("around-pet"),"pet visible through free menu")
            expectActivity(activityPixels(nil),"all five unlit bubbles have visible device glyphs")
            activityClick(3)
        case 4:
            expectActivity(panel.menuState?.maple==true && panel.menuState?.items.map(\.title)==["보스","재획"],
                           "maple has exactly two choices")
            save("maple")
            activityClick(0)
        case 5:
            expectActivity(panel.isVisible && day.mode == .free && !day.message.isEmpty &&
                panel.menuState?.message==day.message,"missing game keeps menu and explains")
            save("missing")
            activityKey(51,"\u{8}")
        case 6:
            expectActivity(panel.menuState?.maple==false,"return to five choices")
            activityClick(2)
        case 7:
            expectActivity(closed(.work),"click work closes menu")
            expectActivity(open(),"reopen active work")
        case 8:
            save("active")
            expectActivity(activityPreview("around-active"),"pet visible through lit menu")
            expectActivity(activityPixels(2),"only the work glyph has a lit background")
            expectActivity(panel.menuState?.items.indices.filter{
                panel.menuState?.items[$0].selected(day.mode)==true
            }==[2],"current activity")
            key(3)
            expectActivity(closed(.free),"same choice returns to free")
        case 9:
            expectActivity(open(),"keyboard setup")
            activityKey(48,"\t")
            expectActivity(panel.menuState?.focus==0,"Tab focuses first choice")
            activityKey(36,"\r")
            expectActivity(!day.message.isEmpty && day.mode == .free && panel.isVisible,
                           "no front window does not start game")
            activityKey(53,"\u{1b}")
            expectActivity(closed(.free),"Escape closes without selecting")
        case 10:
            expectActivity(open(0),"second pet can open menu")
            key(5)
            expectActivity(closed(.rest),"number key selects rest")
        case 11:
            expectActivity(open(0),"open for release")
            activityClick(-2)
        case 12:
            expectActivity(closed(.free),"ordinary release button")
            m.samples(2)
            m.page=2;a.show()
            let previous=m.pet
            m.adjustWalk(speed:110)
            m.adjustWalk(size:90,home:115,faces:true)
            expectActivity(m.info.people.allSatisfy{$0.speed==110 && $0.size==90} &&
                m.info.homePercent==115 && m.info.useFaceEmotes && m.pet.trait==previous.trait &&
                m.pet.walk==previous.walk && m.pet.climb==previous.climb && m.pet.jump==previous.jump &&
                m.pet.life==previous.life && m.pet.high==previous.high,"global controls preserve other behavior")
            m.select(1)
            expectActivity(m.page==2 && m.info.speedPercent==110 && m.info.sizePercent==90 &&
                m.info.homePercent==115 && m.info.useFaceEmotes,"settings remain global after selection")
        case 13:
            if let v=a.panel.contentView {shot(v,"settings")}
            m.adjustWalk(home:100,faces:false)
            m.select(0)
            a.conceal()
            let zone=CGRect(x:work.minX+0.10*work.width,y:work.minY+0.10*work.height,
                            width:0.32*work.width,height:0.24*work.height).integral
            lake.setFrame(flip(zone,a.desktop.ceiling),display:true)
            lake.orderFrontRegardless()
            a.desktop.qaGameWindows=[lake.windowNumber]
        case 14:
            expectActivity(open(),"maple window setup")
            key(4);key(1)
            expectActivity(closed(.boss) && day.target?.token.id==lake.windowNumber,"boss uses game fixture")
        case 15:
            expectActivity(open(),"switch from boss")
            expectActivity(activityPreview("around-maple") && activityPixels(3),"Maple lights up for boss")
            key(4)
            save("maple-active")
            expectActivity(activityPreview("around-boss") && activityPixels(0),"only the dragon is lit in the submenu")
            key(2)
            expectActivity(closed(.hunt) && day.target?.token.id==lake.windowNumber,"hunt uses game fixture")
        case 16:
            expectActivity(open(),"reopen hunt")
            key(4);key(2)
            expectActivity(closed(.free),"same maple subchoice cancels")
            a.desktop.qaGameWindows=[];a.desktop.qaFrontOwner=getpid()
        case 17:
            expectActivity(open(),"ordinary front window")
            key(2)
            expectActivity(closed(.video) && day.target?.token.id==lake.windowNumber,"video uses front fixture")
        case 18:
            expectActivity(open(),"open during video")
            key(1)
            expectActivity(closed(.game) && day.target?.token.id==lake.windowNumber,"game uses front fixture")
        case 19:
            expectActivity(open(),"dismiss setup")
            key(1)
            expectActivity(closed(.free),"game can be cancelled")
            lake.orderOut(nil);a.desktop.qaFrontOwner=nil
            m.page=2;a.show()
        case 20:
            expectActivity(open(),"outside-click setup")
            clickView(a.panel,54,287)
        case 21:
            expectActivity(closed(.free) && m.pet.lane==0,"outside click reaches original app window")
            expectActivity(open(1),"open for shortcut")
            activityKey(4,"h")
        case 22:
            expectActivity(panel.isVisible && panel.showingHomework,"homework shortcut")
            if panel.showingHomework {clickView(panel,286,245)}
        case 23:
            expectActivity(closed(.free) && m.page==0 && m.pet.lane==1 && m.pet.rows.count==5,
                           "detail opens correct pet")
            expectActivity(a.data[57]==0 && m.info.people.allSatisfy(\.sample),"offline run without core errors")
            if !args.contains("--indoor-menu") {print("activity-menu verdict",activityMenuPassed)}
        case 24...31 where args.contains("--indoor-menu"):
            let indoor=WalkPacket.indoor(0)
            let inside=a.data.indices.contains(indoor) && a.data[indoor]==1
            switch step {
            case 24:
                a.conceal()
                m.samples(1)
                m.edit {p in p.size=100;p.walk=0;p.jump=0;p.climb=0;p.life=3}
                day.setHome(side:1,visible:true)
                expectActivity(m.info.people.count==1 && m.pet.sample && day.homeVisible && day.mode == .free,
                               "one local robot with a visible home enabled")
            case 25:
                guard let home=NSApp.window(withWindowNumber:a.home.windowNumber),home.isVisible,
                      let start=activityPoint(0) else{expectActivity(false,"indoor drag fixture");return}
                let frame=flip(home.frame,a.desktop.ceiling)
                // Center of the open area over the left middle bench. Derive
                // it from the actual panel, including that display's scale.
                let end=CGPoint(x:frame.minX+frame.width*116/336,y:frame.minY+frame.height*192/360)
                mouse(.leftMouseDown,start)
                mouse(.leftMouseDragged,end)
                let grabbed=a.layers[0].sprite.held
                mouse(.leftMouseUp,end)
                expectActivity(grabbed && !a.layers[0].sprite.held,"the sample is dragged into the room")
            case 26:
                expectActivity(inside && a.data[0]>0 && a.data[9]>0,"the indoor packet has an interactive body")
            case 27:
                expectActivity(inside && open(0),"right click opens the miniature's activity menu")
            case 28:
                guard let plan=panel.menuState?.layout else{expectActivity(false,"indoor layout");return}
                expectActivity(inside && plan.bubbles.count==5 && !plan.intersects([plan.target]) &&
                               activityPreview("around-indoor") && activityPixels(nil),
                               "the miniature is clear inside the device emoji arc")
                activityClick(2)
            case 29:
                expectActivity(inside && closed(.work),"an indoor click chooses work without leaving the room")
            case 30:
                expectActivity(inside && open(0),"the miniature can reopen the menu")
            default:
                let lit=activityPixels(2)
                key(3)
                expectActivity(lit && closed(.free) && a.data[57]==0,"indoor work glow and keyboard release")
                print("activity-menu verdict",activityMenuPassed)
            }
        default:break
        }
    }
}
#endif
