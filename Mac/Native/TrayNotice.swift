import AppKit

/// A local, non-activating panel. No system notification permission is needed.
final class TrayNotice:NSPanel {
    let skip=NSButton(checkboxWithTitle:"다시 보지 않기",target:nil,action:nil)
    let confirm=NSButton(title:"확인",target:nil,action:nil)
    private let error=NSTextField(labelWithString:"설정 저장 실패 · 이번 실행에만 적용")
    var setEnabled:((Bool)->Bool)?
    private var deadline:Timer?
    private var hovering=false
    private let synthetic:Bool
    override var canBecomeKey:Bool {true}

    init(synthetic:Bool=false){
        self.synthetic=synthetic
        let rect=NSRect(x:0,y:0,width:304,height:116)
        super.init(contentRect:rect,styleMask:[.nonactivatingPanel,.borderless],backing:.buffered,defer:false)
        title="메이플 파트너"
        isReleasedWhenClosed=false;hidesOnDeactivate=false;level = .floating
        collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary,.transient,.ignoresCycle]
        isOpaque=false;backgroundColor = .clear;hasShadow=true;animationBehavior = .none
        let card=NSVisualEffectView(frame:rect)
        card.material = .popover;card.state = .active
        card.wantsLayer=true;card.layer?.cornerRadius=16;card.layer?.masksToBounds=true
        contentView=card
        let image=NSImageView(frame:NSRect(x:17,y:59,width:34,height:38))
        image.image=NSImage(systemSymbolName:"leaf.fill",accessibilityDescription:nil)
        image.symbolConfiguration = .init(pointSize:25,weight:.medium)
        image.contentTintColor = .systemMint
        let name=NSTextField(labelWithString:title)
        name.font = .systemFont(ofSize:12,weight:.semibold);name.textColor = .secondaryLabelColor
        name.frame=NSRect(x:61,y:82,width:220,height:18)
        let message=NSTextField(labelWithString:"트레이 모드로 이동했어요.")
        message.font = .systemFont(ofSize:16,weight:.semibold)
        message.frame=NSRect(x:61,y:57,width:235,height:23)
        skip.frame=NSRect(x:17,y:17,width:173,height:25)
        skip.target=self;skip.action=#selector(change)
        confirm.frame=NSRect(x:207,y:12,width:85,height:34)
        confirm.target=self;confirm.action=#selector(dismiss);confirm.keyEquivalent="\r"
        error.frame=NSRect(x:16,y:3,width:272,height:17)
        error.font = .systemFont(ofSize:11);error.textColor = .systemOrange
        for view in [image,name,message,skip,confirm,error] as [NSView] {card.addSubview(view)}
        if !synthetic {card.addTrackingArea(NSTrackingArea(rect:.zero,options:[.mouseEnteredAndExited,.activeAlways,.inVisibleRect],owner:self,userInfo:nil))}
    }
    func present(on screen:NSScreen){
        let area=screen.visibleFrame
        setFrameTopLeftPoint(NSPoint(x:max(area.minX,area.maxX-frame.width-16),y:area.maxY-16))
        skip.state = .off;error.isHidden=true
        orderFrontRegardless()
        hovering = !synthetic && frame.contains(NSEvent.mouseLocation)
        schedule()
    }
    @objc private func change(){
        error.isHidden=setEnabled?(skip.state != .on) == true
    }
    @objc func dismiss(){
        deadline?.invalidate();deadline=nil
        orderOut(nil)
    }
    override func cancelOperation(_ sender:Any?){dismiss()}
    override func mouseEntered(with event:NSEvent){hovering=true;schedule()}
    override func mouseExited(with event:NSEvent){hovering=false;schedule()}
    override func becomeKey(){super.becomeKey();schedule()}
    override func resignKey(){super.resignKey();schedule()}
    private func schedule(){
        deadline?.invalidate();deadline=nil
        guard isVisible,!hovering,!isKeyWindow else{return}
        let timer=Timer(timeInterval:12,repeats:false){ [weak self] _ in self?.dismiss() }
        deadline=timer;RunLoop.main.add(timer,forMode:.common)
    }
}
