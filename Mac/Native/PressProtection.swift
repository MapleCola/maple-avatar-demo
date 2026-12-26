import AppKit
import SwiftUI

// Both the origin and its owner matter. Two equal-sized monitors can swap
// positions without changing the AppKit-to-CG conversion's numeric height.
struct PressOrigin:Equatable {
    let id:UInt32
    let frame:CGRect
    init?(_ screen:NSScreen?) {
        guard let screen,let number=screen.deviceDescription[NSDeviceDescriptionKey("NSScreenNumber")] as? NSNumber else{return nil}
        id=number.uint32Value
        frame=screen.frame
    }
    static var current:Self? {PressOrigin(NSScreen.screens.first)}
}

extension SpriteView {
    // The release point can be just beyond a moving boot. Preserve capture
    // if any of this pet's ink is still visible, even through a narrow slit.
    func exposed(in host:CGRect,under covers:[CGRect])->Bool {
        guard let texture,let hitBody,z>0 else{return false}
        let body=hitBody.offsetBy(dx:host.minX,dy:host.minY)
        guard !body.isEmpty else{return false}
        var remaining=[body]
        for cut in covers where body.intersects(cut) {
            remaining=GameClip.remove(cut,from:remaining)
            if remaining.isEmpty {return false}
        }
        if remaining.count==1 && remaining.first==body {return true}
        let x=host.minX+origin.x,y=host.minY+origin.y
        for r in remaining {
            let x0=max(0,Int(floor(150+(r.minX-x)/z))),x1=min(300,Int(ceil(150+(r.maxX-x)/z)))
            let y0=max(0,Int(floor(200+(r.minY-y)/z))),y1=min(300,Int(ceil(200+(r.maxY-y)/z)))
            guard x0<x1,y0<y1 else{continue}
            for row in y0..<y1 {
                for col in x0..<x1 where texture.opaque(x:right ? 299-col:col,y:row) {return true}
            }
        }
        return false
    }
}

extension ActivityLayout {
    // Use the same contour as the drawing. Tails extend beyond the frame
    // of a 54-point button, while the transparent corners are never buttons.
    static func hits(_ rect:CGRect,point:CGPoint,arrow:CGPoint?)->Bool {
        guard rect.insetBy(dx:-8,dy:-8).contains(point) else{return false}
        if let arrow {return outline(rect,toward:arrow).contains(point)}
        return CGPath(roundedRect:rect,cornerWidth:8,cornerHeight:8,transform:nil).contains(point)
    }

    func button(at point:CGPoint)->Int? {
        guard frame.contains(point),!scrolling else{return nil}
        for (i,r) in auxiliary.enumerated() where !r.isNull && Self.hits(r,point:point,arrow:nil) {
            return bubbles.count+i
        }
        for (i,r) in bubbles.enumerated() {
            let arrow=CGPoint(x:target.midX-r.midX,y:target.midY-r.midY)
            if Self.hits(r,point:point,arrow:arrow) {return i}
        }
        return nil
    }
}

// In the narrow layout the stack actually moves underneath the pointer.
// These transparent, non-interactive markers follow the live scroll offset.
struct ActivityMarker:NSViewRepresentable {
    let index:Int
    final class Mark:NSView {
        var index=0
        override func hitTest(_ point:NSPoint)->NSView? {nil}
    }
    func makeNSView(context:Context)->Mark {Mark()}
    func updateNSView(_ view:Mark,context:Context) {view.index=index}
    func sizeThatFits(_ proposal:ProposedViewSize,nsView:Mark,context:Context)->CGSize? {
        proposal.replacingUnspecifiedDimensions()
    }
    static func button(in view:NSView,screen:CGPoint,layout:ActivityLayout,count:Int)->Int? {
        if let mark=view as? Mark,let window=mark.window,!mark.isHiddenOrHasHiddenAncestor,!mark.bounds.isEmpty {
            let r=window.convertToScreen(mark.convert(mark.bounds,to:nil))
            let arrow=mark.index<count ? CGPoint(x:layout.target.midX-layout.frame.midX,
                                                   y:layout.target.midY-layout.frame.midY):nil
            return ActivityLayout.hits(r,point:screen,arrow:arrow) ? mark.index:nil
        }
        for child in view.subviews {
            if let i=button(in:child,screen:screen,layout:layout,count:count) {return i}
        }
        return nil
    }
}

// No delayed click callback. The panel consumes the actual down and up,
// and commits at most one release whose button and meaning both match.
struct ActivityPress {
    struct Choice:Equatable {
        let index:Int,maple:Bool,mode:DayMode?
    }
    private var pending:(choice:Choice,stamp:TimeInterval)?
    var active:Bool {pending != nil}
    mutating func cancel() {pending=nil}
    mutating func begin(_ choice:Choice?,at time:TimeInterval) {
        pending=choice.map{($0,time)}
    }
    mutating func finish(_ choice:Choice?,at time:TimeInterval)->Bool {
        guard let pending,time>=pending.stamp else{return false}
        cancel()
        return pending.choice==choice
    }
}
