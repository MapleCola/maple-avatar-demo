import AppKit
import QuartzCore

struct Pose: Equatable {
    let index: Int
    let right: Bool
    let progress: Double
    static func at(_ elapsed: Double) -> Pose {
        // 11 full strides. Phase is measured in seconds, independent of refresh rate.
        let rest = 1.2, step = 0.15, travel = 44 * step
        let half = rest + travel
        let t = max(0, elapsed).truncatingRemainder(dividingBy: 2 * half)
        let right = t >= half
        let time = right ? t - half : t
        if time < rest {
            let index = [0,1,2,1][min(3, Int(time/(rest/4)))]
            // Turn midway through the pause, when the feet have settled.
            let lookingRight = time < rest/2 && elapsed >= half ? !right : right
            return Pose(index: index, right: lookingRight, progress: right ? 0 : 1)
        }
        let walking = time - rest
        let index = 3 + min(43, Int(walking / step)) % 4
        let distance = walking / travel
        return Pose(index: index, right: right, progress: right ? distance : 1-distance)
    }
}

@MainActor
final class Sprite: NSView {
    let set: WalkSet
    let scale: CGFloat
    let anchor: CGPoint
    private(set) var pose = Pose.at(0)
    override var isOpaque: Bool { false }

    init(set: WalkSet, screen: NSScreen) {
        self.set = set
        scale = screen.backingScaleFactor >= 2 ? 1.5 : 2
        // One symmetric viewport for the whole sequence, including mirrored poses.
        let bounds = set.extent
        let halfWidth = ceil(max(150-bounds.minX, bounds.maxX-150) * scale) + 4
        let above = ceil(max(0,200-bounds.minY) * scale) + 4
        let below = ceil(max(0,bounds.maxY-200) * scale) + 4
        anchor = CGPoint(x: halfWidth, y: below)
        super.init(frame: NSRect(x: 0, y: 0, width: halfWidth*2, height: above+below))
    }
    required init?(coder: NSCoder) { nil }

    func show(_ next: Pose) {
        if pose.index != next.index || pose.right != next.right { needsDisplay = true }
        pose = next
    }

    override func draw(_ dirtyRect: NSRect) {
        guard let ctx = NSGraphicsContext.current?.cgContext else { return }
        ctx.saveGState()
        ctx.clear(bounds)
        ctx.interpolationQuality = .none
        ctx.setShouldAntialias(false)
        ctx.translateBy(x: anchor.x, y: anchor.y)
        ctx.scaleBy(x: pose.right ? -scale : scale, y: scale)
        // Cocoa's vertical axis starts at the bottom. The API anchor is (150,200) from the top.
        ctx.draw(set.frames[pose.index].image, in: CGRect(x: -150, y: -100, width: 300, height: 300))
        ctx.restoreGState()
    }
}

@MainActor
final class Stage: NSObject {
    let panel: NSPanel
    let sprite: Sprite
    private var link: CADisplayLink?
    private var last: TimeInterval?
    private var elapsed = 0.0
    private var origin: CGPoint = .zero
    private var distance: CGFloat = 0

    init(_ set: WalkSet, screen: NSScreen) {
        sprite = Sprite(set: set, screen: screen)
        panel = NSPanel(contentRect: sprite.frame, styleMask: [.borderless, .nonactivatingPanel],
                        backing: .buffered, defer: false)
        super.init()
        panel.isReleasedWhenClosed = false
        panel.isRestorable = false
        panel.isOpaque = false
        panel.backgroundColor = .clear
        panel.hasShadow = false
        panel.hidesOnDeactivate = false
        panel.ignoresMouseEvents = true
        panel.isMovable = false
        panel.animationBehavior = .none
        panel.level = .floating
        panel.collectionBehavior = [.canJoinAllSpaces, .ignoresCycle, .fullScreenAuxiliary, .stationary]
        panel.contentView = sprite
        layout(on: screen)
        panel.orderFrontRegardless()
        let ticker = sprite.displayLink(target: self, selector: #selector(tick(_:)))
        ticker.preferredFrameRateRange = CAFrameRateRange(minimum: 30, maximum: 60, preferred: 60)
        ticker.add(to: .main, forMode: .common)
        link = ticker
    }

    func layout(on screen: NSScreen) {
        let safe = screen.visibleFrame.insetBy(dx: 16, dy: 8)
        let room = max(0, safe.width - sprite.bounds.width)
        distance = min(264 * sprite.scale, room)
        origin = CGPoint(x: safe.maxX - sprite.bounds.width - distance - min(36,(room-distance)/2),
                         y: safe.minY.rounded())
        render()
    }

    func stop() {
        link?.invalidate()
        link = nil
        panel.orderOut(nil)
    }

    @objc private func tick(_ sender: CADisplayLink) {
        let now = sender.targetTimestamp
        if let last { elapsed += max(0, min(0.08, now - last)) }
        last = now
        render()
    }

    private func render() {
        let pose = Pose.at(elapsed)
        let point = CGPoint(x: (origin.x + distance * pose.progress).rounded(), y: origin.y)
        if panel.frame.origin != point { panel.setFrameOrigin(point) }
        sprite.show(pose)
    }
}
