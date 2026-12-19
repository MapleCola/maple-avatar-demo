import AppKit

enum Style {
    static let ink = NSColor(srgbRed:0.105,green:0.19,blue:0.22,alpha:1)
    static let subtle = NSColor(srgbRed:0.32,green:0.40,blue:0.43,alpha:1)
    static let accent = NSColor(srgbRed:0.02,green:0.40,blue:0.36,alpha:1)
    static let soft = NSColor(srgbRed:0.86,green:0.94,blue:0.91,alpha:1)
    static let rail = NSColor(srgbRed:0.955,green:0.965,blue:0.964,alpha:1)
    static let line = NSColor(srgbRed:0.855,green:0.89,blue:0.89,alpha:1)
    static let warning = NSColor(srgbRed:0.67,green:0.29,blue:0.05,alpha:1)
}

final class TopView: NSView {
    override var isFlipped: Bool { true }
    init(_ frame: CGRect, _ color: NSColor) {
        super.init(frame:frame)
        wantsLayer = true
        layer?.backgroundColor = color.cgColor
    }
    required init?(coder: NSCoder) { nil }
}

@MainActor @discardableResult
func label(_ view:NSView, _ text:String, _ box:CGRect, _ size:CGFloat = 13,
           _ weight:NSFont.Weight = .regular, _ color:NSColor = Style.ink,
           _ alignment:NSTextAlignment = .left) -> NSTextField {
    let v = NSTextField(labelWithString: text)
    v.frame = box
    v.font = .monospacedDigitSystemFont(ofSize:size, weight:weight)
    v.textColor = color
    v.alignment = alignment
    view.addSubview(v)
    return v
}

// Each pose keeps the original anchor. Leave room on all four sides.
// Reduce the common zoom only when the accumulated bounds require it.
func placement(_ area: CGRect, _ extent:CGRect, _ preview:Bool, _ retina:CGFloat) -> (CGPoint,CGFloat) {
    let pin = CGPoint(x: area.midX.rounded(),y: (area.minY + area.height*0.315).rounded())
    let above = (area.maxY-pin.y) / max(1,200-extent.minY)
    let below = (pin.y-area.minY) / max(1,extent.maxY-200)
    let side = (area.width/2) / max(1,150-extent.minX,extent.maxX-150)
    let room = min(above,below,side,preview ? 1 : 3)
    let snapped = (room * retina).rounded(.down)/retina
    return (pin, preview || snapped < 1 ? room : snapped)
}

@MainActor
func drawFrame(_ image:CGImage, _ area:CGRect, _ extent:CGRect, _ preview:Bool, _ retina:CGFloat) {
    guard let context = NSGraphicsContext.current?.cgContext else { return }
    let (pin,zoom) = placement(area,extent,preview,retina)
    context.saveGState()
    context.interpolationQuality = preview ? .high : .none
    context.translateBy(x:pin.x,y:pin.y)
    context.scaleBy(x:zoom,y:zoom)
    context.draw(image,in:CGRect(x:-150,y:-100,width:300,height:300))
    context.restoreGState()
}

final class Canvas: NSView {
    var slotID = -1
    var didRender: ((Int) -> Void)?
    var extent = CGRect.null
    var shown: CGImage? { didSet { prompt.isHidden = shown != nil } }
    private lazy var prompt = label(self,"",CGRect(x:0,y:144,width:444,height:22),15,.medium,Style.subtle,.center)
    var message = "기본 정보 확인 중…" { didSet { prompt.stringValue = message; prompt.isHidden = shown != nil } }
    override func draw(_ dirtyRect:NSRect) {
        let path = NSBezierPath(roundedRect:bounds.insetBy(dx:0.5,dy:0.5),xRadius:14,yRadius:14)
        NSGradient(starting:NSColor(srgbRed:0.932,green:0.97,blue:0.964,alpha:1),
                   ending:NSColor(srgbRed:0.969,green:0.98,blue:0.966,alpha:1))?.draw(in:path,angle:-90)
        Style.line.setStroke(); path.stroke()
        Style.accent.withAlphaComponent(0.14).setFill()
        for x in stride(from:bounds.midX-208,through:bounds.midX+208,by:16) {
            for y in stride(from:bounds.midY-144,through:bounds.midY+144,by:16) {
                NSBezierPath(ovalIn:CGRect(x:x-0.75,y:y-0.75,width:1.5,height:1.5)).fill()
            }
        }
        guard let image = shown else { return }
        drawFrame(image,bounds.insetBy(dx:14,dy:12),extent,false,window?.backingScaleFactor ?? 2)
        didRender?(slotID)
    }
}

final class Thumb: NSButton {
    var extent = CGRect.null
    var chosen = false
    private lazy var mark = label(self,"",CGRect(x:0,y:21,width:76,height:22),15,.semibold,Style.subtle,.center)
    var slot = Slot.waiting {
        didSet {
            mark.stringValue = slot.pending ? "…" : "!"
            mark.isHidden = slot.image != nil
        }
    }
    override func hitTest(_ point:NSPoint) -> NSView? { super.hitTest(point) == nil ? nil : self }
    override var isFlipped: Bool { false }
    override func draw(_ dirtyRect:NSRect) {
        let path = NSBezierPath(roundedRect:bounds.insetBy(dx:1,dy:1),xRadius:9,yRadius:9)
        (chosen ? Style.soft : Style.rail).setFill(); path.fill()
        (chosen ? Style.accent : Style.line).setStroke(); path.lineWidth = chosen ? 2 : 1; path.stroke()
        if let item = slot.image {
            drawFrame(item.image,bounds.insetBy(dx:5,dy:4),extent,true,window?.backingScaleFactor ?? 2)
        }
    }
}

final class MotionRow: NSButton {
    private var num:NSTextField!
    private var nameField:NSTextField!
    private var flag:NSTextField!
    override var isFlipped: Bool { true }
    var chosen = false { didSet { repaint() } }
    var issue = false { didSet { repaint() } }
    override func hitTest(_ point:NSPoint) -> NSView? {
        super.hitTest(point) == nil ? nil : self
    }
    func configure(_ motion:Motion) {
        num = label(self,motion.code,CGRect(x:8,y:9,width:38,height:18),12,.medium,Style.subtle)
        num.font = .monospacedSystemFont(ofSize:12,weight:.medium)
        nameField = label(self,motion.name,CGRect(x:45,y:8,width:142,height:20),13)
        flag = label(self,"!",CGRect(x:184,y:8,width:12,height:20),14,.bold,Style.warning)
        repaint()
    }
    private func repaint() {
        num.textColor = chosen ? .white : Style.subtle
        nameField.font = .systemFont(ofSize:13,weight:chosen ? .semibold : .regular)
        nameField.textColor = chosen ? .white : Style.ink
        flag.isHidden = !issue
        flag.textColor = chosen ? .white : Style.warning
        needsDisplay = true
    }
    override func draw(_ dirtyRect:NSRect) {
        if chosen || isHighlighted {
            (chosen ? Style.accent : Style.soft).setFill()
            NSBezierPath(roundedRect:bounds.insetBy(dx:1,dy:1),xRadius:7,yRadius:7).fill()
        }
    }
}

final class GalleryWindow: NSWindow {
    var handleKey: ((UInt16) -> Bool)?
    override func sendEvent(_ event: NSEvent) {
        if event.type == .keyDown, event.modifierFlags.intersection([.control,.command,.option]).isEmpty,
           handleKey?(event.keyCode) == true { return }
        super.sendEvent(event)
    }
}
