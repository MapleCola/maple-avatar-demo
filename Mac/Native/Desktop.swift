import AppKit

// NSScreen uses bottom-left coordinates. Core Graphics and the engine use top-left
// points referred to the primary screen, even if another display is active.
func topY()->CGFloat { NSScreen.screens.first?.frame.maxY ?? 0 }
func flip(_ r:CGRect,_ top:CGFloat)->CGRect {
    CGRect(x:r.minX,y:top-r.maxY,width:r.width,height:r.height)
}
func globalPointer(_ top:CGFloat)->CGPoint {
    let m=NSEvent.mouseLocation
    return CGPoint(x:m.x,y:top-m.y)
}
struct Desktop {
    var scans=0
    var frontCount=0
    var ceiling:CGFloat=0
    var nextRead:Double=0
    var work=[CGRect]()
    var wall=0
    #if QA
    var qaIdle:Double?
    var hitChecks=0
    var traceWindow:((Int,Int,CGRect,String)->Void)?
    #else
    private let qaIdle:Double?=nil
    #endif
    var inspector=0
    var ownIDs=Set<Int>()
    private var previous=[Double]()
    private var empty=0
    mutating func update(_ engine:Runtime,_ now:Double,_ resting:Bool,_ force:Bool=false) {
        guard force || now>=nextRead else{return}
        let screens=NSScreen.screens
        guard let primary=screens.first else{return}
        ceiling=primary.frame.maxY
        work=screens.map{flip($0.visibleFrame,ceiling)}
        // Idle age only, never read the contents of keystrokes.
        let idle:Double = qaIdle ?? CGEventSource.secondsSinceLastEventType(.combinedSessionState,eventType:CGEventType(rawValue:UInt32.max) ?? .mouseMoved)
        var d=[min(idle,600)*1000,Double(inspector),Double(work.count),0.0,0.0,0.0,0.0,0.0]
        for (i,s) in screens.enumerated() {
            let w=work[i],r=flip(s.frame,ceiling)
            d += [w.minX,w.minY,w.width,w.height,r.minX,r.minY,r.width,r.height]
        }
        // Removing the last screen leaves an identical prefix. Never pair a
        // cached extra screen and its windows with a shorter list of live IDs.
        let refresh = force || nextRead==0 || now>=scanAt || previous.count<d.count ||
            previous[2] != d[2] || !previous[8..<d.count].elementsEqual(d.dropFirst(8))
        if refresh {
            scans+=1
            let list=CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements],kCGNullWindowID) as? [[String:Any]] ?? []
            var count=0,above=0
            let popup=Int(CGWindowLevelForKey(.popUpMenuWindow))
            for item in list.prefix(256) {
                guard let level=item[kCGWindowLayer as String] as? Int, let id=item[kCGWindowNumber as String] as? Int else {continue}
                if wall>0 && id==wall { break }
                // Exclude all nearer windows from this window's mouse hit test,
                // including our own overlays. Never send a mouse event.
                defer {above=id}
                if ownIDs.contains(id) || level<0 || level>popup || (item[kCGWindowAlpha as String] as? Double ?? 1)<0.04 {continue}
                guard let dict=item[kCGWindowBounds as String] as? NSDictionary,
                      let r=CGRect(dictionaryRepresentation:dict),r.width>12,r.height>12 else{continue}
                var idx=0,best:CGFloat=0
                for (i,w) in work.enumerated(){let a=r.intersection(w);if !a.isNull && a.width*a.height>best {idx=i;best=a.width*a.height}}
                guard best>0 else {continue}
                if level==popup {
                    if d[6]==0 {d[4]=r.minX;d[5]=r.minY;d[6]=r.width;d[7]=r.height}
                }
                // A clear borderless helper can report a global alpha of 1.
                // Only offer a normal, interactive edge. A zero handle is a
                // rectangle that can obscure other edges but cannot be climbed.
                let full=r.contains(work[idx])
                var supports=false
                if level != popup && !(level==0 && full) {
                    let visible=r.intersection(work[idx])
                    let point=NSPoint(x:visible.midX,y:ceiling-visible.minY-min(12,visible.height/2))
                    #if QA
                    hitChecks+=1
                    #endif
                    let hit=NSWindow.windowNumber(at:point,belowWindowWithWindowNumber:above)==id
                    // Ignore non-interactive HUDs above the ordinary window layer.
                    if level>0 && !hit {continue}
                    supports=level==0 && hit
                }
                #if QA
                traceWindow?(id,level,r,supports ? "support" : full ? "full" : level>0 ? "raised" : "pass-through")
                #endif
                d += [supports ? Double(id) : 0,Double(idx),r.minX,r.minY,r.width,r.height]
                count+=1
                if count>=64 || (full && work.allSatisfy({r.contains($0)})) {break}
            }
            d[3]=Double(count);frontCount=count;previous=d
            empty=count==0 ? min(4,empty+1) : 0
            scanAt=now+(resting ? 0.8 : count>0 ? 0.149 : 0.18*Double(max(1,empty)))
        }else{
            d=previous
            d[0]=min(idle,600)*1000
        }
        d.append(NSEvent.pressedMouseButtons & 1 == 0 ? 0 : 1)
        // Optional trailer after the button state keeps the original geometry
        // packet readable by old engines. IDs are local to the display session.
        for screen in screens {
            d.append((screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber)?.doubleValue ?? 0)
        }
        engine.send(2,d)
        nextRead=now+(resting ? 0.25:0.15)
    }
    private var scanAt=0.0
}
final class FloatPanel:NSPanel {
    override var canBecomeKey:Bool{false}
    override var canBecomeMain:Bool{false}
    init() {
        super.init(contentRect:NSRect(x:0,y:0,width:4,height:4),styleMask:[.borderless,.nonactivatingPanel],backing:.buffered,defer:false)
        hasShadow=false;isOpaque=false;backgroundColor = .clear;level = .floating
        hidesOnDeactivate=false;becomesKeyOnlyIfNeeded=true;isReleasedWhenClosed=false
        ignoresMouseEvents=true;isMovable=false;animationBehavior = .none
        collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle,.stationary]
    }
    override func constrainFrameRect(_ frameRect:NSRect,to screen:NSScreen?)->NSRect{frameRect}
    func show(at rect:CGRect){
        if frame.size != rect.size {setFrame(rect,display:false)}
        else if frame.origin != rect.origin {setFrameOrigin(rect.origin)}
        if !isVisible {orderFrontRegardless()}
    }
}
struct Rungs:Equatable{
    var kind=0,x=0.0,start=0.0,bottom=0.0,rung=0.0,step=0.0
}
final class SpriteView:NSView {
    var texture:Texture?
    var right=false
    var z=1.0
    var origin=CGPoint.zero
    var rail=Rungs()
    var onMouse:((Int32,CGPoint)->Bool)?
    private func at(_ e:NSEvent)->CGPoint{let p=window?.convertPoint(toScreen:e.locationInWindow) ?? NSEvent.mouseLocation;return CGPoint(x:p.x,y:topY()-p.y)}
    private var releasedAt:Double?
    // AppKit may queue mouseUp behind the render tick that first observes the button up.
    func checkCapture(_ now:Double) {
        guard held && NSEvent.pressedMouseButtons & 1 == 0 else {releasedAt=nil;return}
        if let t=releasedAt {if now-t>0.12 {releaseMouse()}}
        else {releasedAt=now}
    }
    var held=false {didSet {releasedAt=nil}}
    var key=0.0
    override var isFlipped:Bool {true}
    override func acceptsFirstMouse(for event:NSEvent?)->Bool{true}
    override func mouseDown(with event:NSEvent){
        if event.modifierFlags.contains(.control) {rightMouseDown(with:event);return}
        held=onMouse?(7,at(event)) ?? false
    }
    override func mouseDragged(with event:NSEvent){if held {held=onMouse?(8,at(event)) ?? false}}
    override func mouseUp(with event:NSEvent){
        if held { _=onMouse?(9,at(event)); held=false }
    }
    override func rightMouseDown(with event:NSEvent){
        if held {releaseMouse();return}
        _=onMouse?(31,at(event))
    }
    func releaseMouse(){if held {_=onMouse?(30,globalPointer(topY()));held=false}}
    func paint(_ c:CGContext) {
        guard let texture else{return}
        if rail.kind>0 {
            let g=rail
            func line(_ a:CGFloat,_ b:CGFloat,_ x:CGFloat,_ y:CGFloat,_ width:CGFloat,_ color:NSColor) {
                c.setStrokeColor(color.cgColor);c.setLineWidth(width*z);c.move(to:CGPoint(x:a,y:b));c.addLine(to:CGPoint(x:x,y:y));c.strokePath()
            }
            let dark=NSColor(srgbRed:0.22,green:0.15,blue:0.18,alpha:1)
            let wood=NSColor(srgbRed:1,green:0.74,blue:0.36,alpha:1)
            for x in (g.kind==1 ? [g.x]:[g.x-12*z,g.x+12*z]){
                line(x,g.start,x,g.bottom,4,dark);line(x,g.start,x,g.bottom,2,wood)
            }
            if g.step>0 {
                var y=g.rung
                while y<g.bottom {
                    if g.kind==1 {line(g.x-z,y,g.x+z,y+2*z,1.25,dark)}
                    else {line(g.x-z*12,y,g.x+z*12,y,3.5,dark);line(g.x-z*12,y,g.x+z*12,y,1.8,wood)}
                    y+=g.step
                }
            }
        }
        c.saveGState()
        c.interpolationQuality = .none
        c.translateBy(x:origin.x,y:origin.y+100*z)
        c.scaleBy(x:right ? -z:z,y:-z)
        c.draw(texture.image,in:CGRect(x:-150,y:0,width:300,height:300))
        c.restoreGState()
    }
    override func draw(_ rect:NSRect){
        guard let c=NSGraphicsContext.current?.cgContext else{return}
        c.clear(rect);paint(c)
    }
}
final class Overlay {
    let lane:Int
    let host=FloatPanel(), sprite=SpriteView()
    var accepting=false
    var last=CGRect.zero
    private var lastCeiling:CGFloat?
    init(_ lane:Int) {
        self.lane=lane
        host.contentView=sprite
        host.title="메이플 펫 \(lane+1)"
    }
    func hide(){
        sprite.releaseMouse()
        if host.isVisible {host.orderOut(nil)}
        sprite.texture=nil;sprite.key=0
    }
    func update(_ d:[Double],_ engine:Runtime,_ top:CGFloat,_ pointer:CGPoint) {
        let k=lane*24
        let key=d[k]
        if key==0{if sprite.key != 0 || sprite.held || host.isVisible {hide()};return}
        let x=d[k+1], y=d[k+2], z=d[k+3],right=d[k+4] != 0
        let box=CGRect(x:d[k+5],y:d[k+6],width:d[k+7],height:d[k+8])
        guard box.width>0 && box.height>0 && box.width<8000 && box.height<8000 else{hide();return}
        let origin=CGPoint(x:x-box.minX,y:y-box.minY)
        let rail = d[k+10]==0 ? Rungs():Rungs(kind:Int(d[k+10]),x:d[k+11]-box.minX,start:d[k+12]-box.minY,bottom:d[k+13]-box.minY,rung:d[k+14]-box.minY,step:d[k+15])
        let redraw=sprite.key != key || sprite.origin != origin || sprite.z != z || sprite.right != right || sprite.rail != rail || box.size != last.size
        if sprite.key != key {sprite.texture=engine.texture(key,lane);sprite.key=key}
        if redraw {sprite.origin=origin;sprite.z=z;sprite.right=right;sprite.rail=rail;sprite.needsDisplay=true}
        let hitX=Int(floor(150+(pointer.x-x)/z))
        let hitY=Int(floor(200+(pointer.y-y)/z))
        let handle=sprite.held || (d[k+9]>0 && box.contains(pointer) && sprite.texture?.opaque(x:right ? 299-hitX:hitX,y:hitY)==true)
        if accepting != handle {host.ignoresMouseEvents = !handle;accepting=handle}
        if box != last || top != lastCeiling || !host.isVisible {
            host.show(at:flip(box,top));last=box;lastCeiling=top
        }
    }
}
