import AppKit

// Session-local display IDs avoid jumping to another monitor when AppKit
// changes the order of its screens. The point is in the free travel area,
// so either edge stays anchored when the room or the Dock changes size.
struct HomeAnchor:Equatable {
    let displayID:UInt32
    let display:CGRect
    let position:CGPoint

    func index(in displays:[CGRect],ids:[UInt32])->Int? {
        if displayID != 0 {
            if let i=ids.firstIndex(of:displayID),displays.indices.contains(i) {return i}
            if ids.contains(where:{$0 != 0}) {return nil}
        }
        return displays.firstIndex(of:display)
    }
    static func move(_ pointer:CGPoint,grip:CGPoint,size:CGSize,in work:CGRect,
                     preserving prior:CGPoint?)->(point:CGPoint,frame:CGRect)? {
        guard pointer.x.isFinite,pointer.y.isFinite,grip.x.isFinite,grip.y.isFinite,
              size.width>0,size.height>0,work.width>=size.width,work.height>=size.height else{return nil}
        func axis(_ distance:CGFloat,_ travel:CGFloat,_ fallback:CGFloat)->(CGFloat,CGFloat) {
            guard travel>0 else{return (fallback,0)}
            let offset=max(0,min(distance.rounded(),travel))
            return (offset/travel,offset)
        }
        let x=axis(pointer.x-grip.x*size.width-work.minX,work.width-size.width,prior?.x ?? 0.5)
        let y=axis(pointer.y-grip.y*size.height-work.minY,work.height-size.height,prior?.y ?? 0.5)
        return (CGPoint(x:x.0,y:y.0),CGRect(x:work.minX+x.1,y:work.minY+y.1,width:size.width,height:size.height))
    }
}

// The walk engine owns the scale and seat layout. Cache a negative fit too,
// so waiting for space never calls into the engine on each animation frame.
struct RoomPlacement {
    private struct Input:Equatable {
        let work,display:CGRect
        let side,percent:Int
        let position:CGPoint?
        let revision:Double
    }
    private var previous:Input?
    private(set) var frame:CGRect?
    #if QA
    private(set) var queries=0
    #endif
    mutating func resolve(_ engine:Runtime,work:CGRect,display:CGRect,side:Int,
                          percent:Int=100,position:CGPoint?=nil,revision:Double=0)->CGRect? {
        let key=Input(work:work,display:display,side:side,percent:percent,position:position,revision:revision)
        if previous != key {
            previous=key
            frame=engine.roomFrame(work:work,display:display,side:side)
            #if QA
            queries+=1
            #endif
        }
        return frame
    }
}

// The panel stays below ordinary windows. The tile consumes an opaque click
// without becoming key. Transparent holes and higher overlays keep priority.
final class PixelHome {
    // One unmirrored source tile. The panel can move between monitors
    // without fetching a new image or accumulating scaling error.
    static let sourceWidth=168,sourceHeight=180
    static let byteCount=sourceWidth*sourceHeight*4
    // CoreGraphics rounds boundary samples differently at some fractional
    // scales. Render index strips with the same nearest-neighbour settings
    // as the tile, once per size. This costs one byte per row and column.
    struct Sampler {
        let size:CGSize,scale:CGFloat
        private let xs,ys:[UInt8]
        private static func axis(_ src:Int,_ dest:Int,horizontal:Bool)->[UInt8]? {
            var indices=[UInt8]()
            for i in 0..<src {indices += [UInt8(i),0,0,255]}
            let width=horizontal ? dest:1,height=horizontal ? 1:dest
            guard let provider=CGDataProvider(data:Data(indices) as CFData),
                  let image=CGImage(width:horizontal ? src:1,height:horizontal ? 1:src,bitsPerComponent:8,
                    bitsPerPixel:32,bytesPerRow:horizontal ? src*4:4,space:rgba,
                    bitmapInfo:CGBitmapInfo(rawValue:bgra),provider:provider,decode:nil,shouldInterpolate:false,intent:.defaultIntent),
                  let g=CGContext(data:nil,width:width,height:height,bitsPerComponent:8,
                                  bytesPerRow:width*4,space:rgba,bitmapInfo:bgra) else{return nil}
            g.interpolationQuality = .none
            g.setShouldAntialias(false)
            g.draw(image,in:CGRect(x:0,y:0,width:width,height:height))
            return withExtendedLifetime(g) {
                guard let pixels=g.data?.assumingMemoryBound(to:UInt8.self) else{return nil}
                return (0..<dest).map{pixels[$0*4]}
            }
        }
        init?(_ size:CGSize,_ scale:CGFloat) {
            let w=(size.width*scale).rounded(),h=(size.height*scale).rounded()
            guard scale>0,(1...8192).contains(w),(1...8192).contains(h),
                  let x=Self.axis(sourceWidth,Int(w),horizontal:true),
                  let y=Self.axis(sourceHeight,Int(h),horizontal:false) else{return nil}
            xs=x;ys=y;self.size=size;self.scale=scale
        }
        func opaque(_ local:CGPoint,_ data:Data)->Bool {
            guard local.x>=0,local.y>=0,local.x<size.width,local.y<size.height,data.count==byteCount else{return false}
            let x=Int(xs[min(xs.count-1,Int(local.x*scale))])
            let y=Int(ys[min(ys.count-1,Int(local.y*scale))])
            return data[(y*sourceWidth+x)*4+3]>0
        }
    }
    private final class Host:NSPanel {
        override var canBecomeKey:Bool {false}
        override var canBecomeMain:Bool {false}
        override func constrainFrameRect(_ frameRect:NSRect,to screen:NSScreen?)->NSRect {frameRect}
    }
    private final class Tile:NSView {
        weak var owner:PixelHome?
        var image:CGImage?
        var holes:[CGRect]=[]
        override func hitTest(_ point:NSPoint)->NSView? {
            guard let owner else{return nil}
            let local=convert(point,from:superview)
            return owner.hits(owner.point(convert(local,to:nil))) ? self:nil
        }
        override func acceptsFirstMouse(for event:NSEvent?)->Bool {true}
        override func shouldDelayWindowOrdering(for event:NSEvent)->Bool {true}
        override func menu(for event:NSEvent)->NSMenu? {nil}
        override func mouseDown(with event:NSEvent) {
            NSApp.preventWindowOrdering()
            guard !event.modifierFlags.contains(.control),let owner else{return}
            owner.press(owner.point(event.locationInWindow))
        }
        override func rightMouseDown(with event:NSEvent) {
            NSApp.preventWindowOrdering()
            #if QA
            owner?.rightClicks+=1
            #endif
        }
        override func rightMouseUp(with event:NSEvent) {}
        override func mouseDragged(with event:NSEvent) {
            guard let owner else{return}
            owner.drag(to:owner.point(event.locationInWindow),finished:false)
        }
        override func mouseUp(with event:NSEvent) {
            guard let owner else{return}
            owner.drag(to:owner.point(event.locationInWindow),finished:true)
        }
        override func mouseEntered(with event:NSEvent) {mouseMoved(with:event)}
        override func mouseExited(with event:NSEvent) {mouseMoved(with:event)}
        override func mouseMoved(with event:NSEvent) {
            guard let owner else{return}
            owner.updatePointer(owner.point(event.locationInWindow))
        }
        override func draw(_ dirtyRect:NSRect) {
            guard let g=NSGraphicsContext.current?.cgContext else{return}
            g.clear(bounds)
            guard let image else{return}
            g.saveGState()
            g.interpolationQuality = .none
            g.setShouldAntialias(false)
            g.draw(image,in:bounds)
            // Overlapping cuts must never restore the pixels between them.
            for rect in holes {g.clear(rect)}
            g.restoreGState()
        }
    }
    private let host:NSPanel
    private let tile=Tile(frame:CGRect(x:0,y:0,width:sourceWidth*2,height:sourceHeight*2))
    private struct Drag {
        let origin,grip:CGPoint
        let original:HomeAnchor?
        var moved=false
    }
    private var capture:Drag?
    private var pending:CGPoint?
    private var releasedAt:Double?
    private var bytes=Data()
    private var sampler:Sampler?
    private var dropSampler:Sampler?
    private var ceiling:CGFloat=0
    private var lastMinute:Int?
    private weak var day:DayController?
    private(set) var phase:Int?
    private(set) var frame=CGRect.zero
    private(set) var synthetic=false
    var dragging:Bool {capture != nil}
    var occupied:((CGPoint)->Bool)?
    var onMove:((CGPoint,CGPoint,HomeAnchor?,Bool)->Void)?
    #if QA
    private(set) var rightClicks=0
    private(set) var phaseQueries=0
    #endif
    var windowNumber:Int {host.windowNumber}
    init(){
        host=Host(contentRect:tile.bounds,styleMask:[.borderless,.nonactivatingPanel],
                     backing:.buffered,defer:false)
        host.isOpaque=false
        host.hidesOnDeactivate=false
        host.backgroundColor = .clear
        host.hasShadow=false
        host.isReleasedWhenClosed=false
        host.ignoresMouseEvents=true
        host.becomesKeyOnlyIfNeeded=true
        host.isMovable=false
        host.animationBehavior = .none
        host.level=NSWindow.Level(rawValue:NSWindow.Level.normal.rawValue-1)
        host.collectionBehavior=[.canJoinAllSpaces,.stationary,.ignoresCycle]
        host.contentView=tile
        tile.owner=self
        tile.autoresizingMask=[.width,.height]
        tile.setAccessibilityElement(false)
    }
    #if QA
    // In a recorded rest scene the disposable wallpaper is itself a
    // normal window. Keep the room above that wall and below the pets.
    func showOnTestWallpaper() {
        guard synthetic else{return}
        host.level=NSWindow.Level(rawValue:NSWindow.Level.normal.rawValue+1)
    }
    #endif
    func prepare(synthetic:Bool) {
        self.synthetic=synthetic
        guard !synthetic else{return}
        host.acceptsMouseMovedEvents=true
        tile.addTrackingArea(NSTrackingArea(rect:.zero,options:[.activeAlways,.inVisibleRect,
             .mouseEnteredAndExited,.mouseMoved],owner:tile,userInfo:nil))
    }
    func hide() {
        capture=nil;pending=nil;releasedAt=nil;frame = .zero
        host.ignoresMouseEvents=true
        if host.isVisible {host.orderOut(nil)}
    }
    private func point(_ windowPoint:CGPoint)->CGPoint {
        let global=host.convertPoint(toScreen:windowPoint)
        return CGPoint(x:global.x,y:ceiling-global.y)
    }
    func hits(_ point:CGPoint)->Bool {
        visiblePixel(point) && occupied?(point) != true
    }
    // A captured partner owns the pointer while being moved. A release
    // still needs the visible room pixel directly underneath that partner.
    func visiblePixel(_ point:CGPoint)->Bool {
        guard host.isVisible,frame.contains(point) else{return false}
        let scale=host.backingScaleFactor
        if sampler?.size != frame.size || sampler?.scale != scale {sampler=Sampler(frame.size,scale)}
        let local=CGPoint(x:point.x-frame.minX,y:point.y-frame.minY)
        let sample=CGPoint(x:(floor(local.x*scale)+0.5)/scale,y:frame.height-(floor(local.y*scale)+0.5)/scale)
        return !tile.holes.contains(where:{$0.contains(sample)}) && sampler?.opaque(local,bytes)==true
    }
    func updatePointer(_ point:CGPoint) {
        guard host.isVisible else{return}
        // Outside the panel no events can reach it. Keep it ready for a fast
        // entry and click, without waiting for the next (possibly idle) tick.
        let wants=dragging || (!synthetic && !frame.contains(point)) || hits(point)
        if host.ignoresMouseEvents==wants {host.ignoresMouseEvents = !wants}
    }
    private func press(_ point:CGPoint) {
        guard !dragging,hits(point) else{return}
        let grip=CGPoint(x:(point.x-frame.minX)/frame.width,y:(point.y-frame.minY)/frame.height)
        capture=Drag(origin:point,grip:grip,original:day?.homeAnchor)
        pending=nil;releasedAt=nil
        host.ignoresMouseEvents=false
    }
    private func drag(to point:CGPoint,finished:Bool) {
        guard var held=capture else{return}
        if abs(point.x-held.origin.x)>=3 || abs(point.y-held.origin.y)>=3 {held.moved=true}
        if finished {
            pending=nil
            if held.moved {onMove?(point,held.grip,held.original,true)}
            capture=nil;releasedAt=nil
            updatePointer(point)
        } else {
            capture=held
            if held.moved {pending=point}
        }
    }
    func flushDrag(_ now:Double) {
        guard let held=capture else{return}
        if let point=pending {
            pending=nil
            onMove?(point,held.grip,held.original,false)
        }
        guard !synthetic,NSEvent.pressedMouseButtons & 1 == 0 else {releasedAt=nil;return}
        // Do not hold the cursor forever if AppKit loses a mouse-up during
        // a Space change. Give an already queued release time to arrive.
        if let releasedAt,now-releasedAt>0.12 {
            capture=nil;self.releasedAt=nil
        } else if releasedAt==nil {releasedAt=now}
    }
    func canDrop(in rect:CGRect,cover:[CGRect],scale:CGFloat=1)->Bool {
        guard !rect.isEmpty,bytes.count==Self.byteCount else{return false}
        var visible=[rect]
        for window in cover where window.intersects(rect) {
            visible=GameClip.remove(window,from:visible)
            if visible.isEmpty {return false}
        }
        if dropSampler?.size != rect.size || dropSampler?.scale != scale {dropSampler=Sampler(rect.size,scale)}
        guard let lookup=dropSampler else{return false}
        // A cutout can leave just a transparent exterior corner. Require a
        // visible piece of the tile, not merely a nonempty window rectangle.
        for hit in visible {
            let x=Int(ceil(hit.minX-rect.minX)),y=Int(ceil(hit.minY-rect.minY))
            let right=Int(floor(hit.maxX-rect.minX)),bottom=Int(floor(hit.maxY-rect.minY))
            guard right>x,bottom>y else{continue}
            for row in y..<bottom {
                for col in x..<right {
                    if lookup.opaque(CGPoint(x:CGFloat(col)+0.5,y:CGFloat(row)+0.5),bytes) {return true}
                }
            }
        }
        return false
    }
    static func bitmap(_ data:Data)->CGImage? {
        guard data.count==byteCount,let provider=CGDataProvider(data:data as CFData) else{return nil}
        return CGImage(width:sourceWidth,height:sourceHeight,bitsPerComponent:8,bitsPerPixel:32,bytesPerRow:sourceWidth*4,
                       space:rgba,bitmapInfo:CGBitmapInfo(rawValue:bgra),provider:provider,
                       decode:nil,shouldInterpolate:false,intent:.defaultIntent)
    }
    // A covered room remains on its assigned display. Only an unavailable
    // room loses its seats and reports no work area to the walking engine.
    @discardableResult func update(_ day:DayController,frame rect:CGRect,ceiling:CGFloat,cover:[CGRect],
                                   minute:Int=Int(Date.timeIntervalSinceReferenceDate/60))->Bool {
        guard day.homeVisible,!rect.isEmpty else{hide();return false}
        self.day=day;self.ceiling=ceiling;frame=rect
        if lastMinute != minute {
            lastMinute=minute
            #if QA
            phaseQueries+=1
            #endif
            let next=day.homePhase() ?? phase ?? 0
            if next != phase,let data=day.cottagePixels(phase:next),let image=Self.bitmap(data) {
                phase=next;bytes=data;tile.image=image;tile.needsDisplay=true
            }
        }
        guard tile.image != nil else{hide();return false}
        var cuts=[CGRect]()
        for item in cover where rect.intersects(item) {
            if item.contains(rect) && !dragging {hide();return true}
            let part=item.intersection(rect)
            guard !part.isEmpty else{continue}
            cuts.append(CGRect(x:part.minX-rect.minX,y:rect.maxY-part.maxY,
                                width:part.width,height:part.height).integral)
        }
        if tile.holes != cuts {tile.holes=cuts;tile.needsDisplay=true}
        let dest=flip(rect,ceiling)
        if host.frame.size != dest.size {tile.needsDisplay=true}
        if host.frame != dest {host.setFrame(dest,display:true)}
        if !host.isVisible {host.orderBack(nil)}
        return true
    }
}
