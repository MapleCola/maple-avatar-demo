import SwiftUI
import AppKit

// AppKit screen coordinates, in points. A gap between two bubbles is never
// part of either button, even when the panel spans the walker in the middle.
struct ActivityLayout {
    let frame:CGRect
    let bubbles:[CGRect]
    let auxiliary:[CGRect] // Homework/back, release (optional), close.
    let notice:CGRect
    let target:CGRect
    let scrolling:Bool
    var controls:[CGRect] {(bubbles+auxiliary+[notice]).filter{!$0.isNull}}

    func intersects(_ covers:[CGRect])->Bool {
        let areas=scrolling ? [frame]:controls
        return covers.contains { cover in areas.contains { $0.insetBy(dx:-10,dy:-10).intersects(cover) } }
    }
    // Use the same round outline and tapered tail for drawing and hit testing.
    // In each coordinate space the vector points from this bubble to the pet.
    static func outline(_ rect:CGRect,toward aim:CGPoint)->CGPath {
        let r=min(rect.width,rect.height)/2,center=CGPoint(x:rect.midX,y:rect.midY)
        let angle=atan2(aim.y,aim.x),dx=cos(angle),dy=sin(angle)
        func point(_ along:CGFloat,_ across:CGFloat)->CGPoint {
            CGPoint(x:center.x+dx*along-dy*across,y:center.y+dy*along+dx*across)
        }
        let side:CGFloat=0.31
        let path=CGMutablePath()
        path.addArc(center:center,radius:r,startAngle:angle+side,endAngle:angle+2*CGFloat.pi-side,clockwise:false)
        path.addQuadCurve(to:point(r+8,0),control:point(r,-5))
        path.addQuadCurve(to:point(r*cos(side),r*sin(side)),control:point(r,5))
        path.closeSubpath()
        return path
    }
    func contains(_ point:CGPoint)->Bool {
        guard frame.contains(point) else{return false}
        if scrolling || notice.contains(point) {return true}
        for r in auxiliary where r.contains(point) {
            return CGPath(roundedRect:r,cornerWidth:8,cornerHeight:8,transform:nil).contains(point)
        }
        for r in bubbles where r.insetBy(dx:-8,dy:-8).contains(point) {
            let aim=CGPoint(x:target.midX-r.midX,y:target.midY-r.midY)
            if Self.outline(r,toward:aim).contains(point) {return true}
        }
        return false
    }

    // Keep overlapping free bands: two short blocks on the same side should
    // not erase a full-height strip on the other side of the pet.
    private static func subtract(_ block:CGRect,from spaces:[CGRect])->[CGRect] {
        var next=[CGRect]()
        for r in spaces {
            let i=r.intersection(block)
            if i.isEmpty {next.append(r);continue}
            for room in [CGRect(x:r.minX,y:r.minY,width:i.minX-r.minX,height:r.height),
                         CGRect(x:i.maxX,y:r.minY,width:r.maxX-i.maxX,height:r.height),
                         CGRect(x:r.minX,y:r.minY,width:r.width,height:i.minY-r.minY),
                         CGRect(x:r.minX,y:i.maxY,width:r.width,height:r.maxY-i.maxY)]
                where room.width>=28 && room.height>=28 {
                if !next.contains(where:{$0.contains(room)}) {next.append(room)}
            }
        }
        if next.count>64 {return Array(next.sorted{$0.width*$0.height>$1.width*$1.height}.prefix(64))}
        return next
    }

    static func fit(near target:CGRect,in display:CGRect,peers:[CGRect],blocked:[CGRect],
                    maple:Bool,error:Bool,active:Bool=false,fixedDiameter:CGFloat?=nil)->Self? {
        let margin:CGFloat=12
        let limit=display.insetBy(dx:margin,dy:margin)
        guard limit.width>0,limit.height>0 else{return nil}
        let avoid=blocked.filter{$0.intersects(display)}+[target]
        var available=[limit]
        for obstacle in avoid {
            available=subtract(obstacle.insetBy(dx:-margin,dy:-margin),from:available)
            if available.isEmpty {return nil}
        }
        let x=target.midX
        func rect(_ cx:CGFloat,_ cy:CGFloat,_ w:CGFloat,_ h:CGFloat)->CGRect {
            CGRect(x:(cx-w/2).rounded(),y:(cy-h/2).rounded(),width:w,height:h)
        }
        // Prefer a horseshoe at every size. First reserve ALL ideal positions
        // that fit. A wall or game then displaces only the remaining choices.
        func arc(compact:Bool)->Self? {
            let diameter:CGFloat=compact ? 52:54
            let radius=diameter/2
            let feet=max(limit.minY+radius+1,target.midY-max(33,target.height*0.37))
            let ears=maple ? max(limit.minY+radius+1,target.midY+target.height*0.18) :
                max(feet+diameter+14,target.midY+target.height*0.29)
            let head=max(target.maxY+radius+14,ears+22)
            // Keep a clear center for the indoor miniature as well. Preserve
            // the foot pair below the ears even when the Dock limits the arc.
            let dx=max(target.width/2+radius+14,maple ? 0:diameter+14)
            let low=dx+min(10,target.height/12)
            func bubble(_ x:CGFloat,_ y:CGFloat)->CGRect {rect(x,y,diameter,diameter)}
            let pair=[bubble(x-dx,ears),bubble(x+dx,ears)]
            let ideal=maple ? pair:[bubble(x,head)]+pair+[bubble(x-low,feet),bubble(x+low,feet)]
            var bubbles=Array(repeating:CGRect.null,count:ideal.count)
            var spaces=available
            func keep(_ r:CGRect) {
                spaces=subtract(r.insetBy(dx:-13,dy:-13),from:spaces)
            }
            func nearby(_ wanted:CGRect)->CGRect? {
                var best:CGRect?,rank=CGFloat.infinity
                for room in spaces {
                    let left=ceil(room.minX),right=floor(room.maxX-wanted.width)
                    let bottom=ceil(room.minY),top=floor(room.maxY-wanted.height)
                    guard right>=left,top>=bottom else{continue}
                    let p=CGPoint(x:min(right,max(left,wanted.minX)),y:min(top,max(bottom,wanted.minY)))
                    let r=CGRect(origin:p,size:wanted.size)
                    var d=hypot(r.midX-wanted.midX,r.midY-wanted.midY)
                    for peer in peers where peer.intersects(r) {
                        let overlap=peer.intersection(r)
                        d+=min(43,overlap.width*overlap.height/90)
                    }
                    if (wanted.midX-x)*(r.midX-x)<0 {d+=32}
                    if d<rank {rank=d;best=r}
                }
                return best
            }
            for (i,r) in ideal.enumerated() where spaces.contains(where:{$0.contains(r)}) {
                bubbles[i]=r
                keep(r)
            }
            for i in ideal.indices where bubbles[i].isNull {
                guard let spot=nearby(ideal[i]) else{return nil}
                bubbles[i]=spot
                keep(spot)
            }

            // Small, ordinary controls use the empty shoulders of the arc.
            // No banner above the pet, and no sixth speech balloon.
            let center=maple ? x:bubbles[0].midX
            let y=maple ? target.maxY+30:bubbles[0].midY
            let spacing:CGFloat=maple ? 22:radius+27
            let rightWidth:CGFloat=active ? 62:28
            guard let leading=nearby(rect(center-spacing,y,28,28)) else{return nil}
            keep(leading)
            guard let trailing=nearby(rect(center+spacing+rightWidth/2-14,y,rightWidth,28)) else{return nil}
            keep(trailing)
            let reset=active ? CGRect(x:trailing.minX,y:trailing.minY,width:28,height:28):.null
            let close=CGRect(x:trailing.maxX-28,y:trailing.minY,width:28,height:28)
            var box=bubbles.reduce(leading.union(trailing)){$0.union($1)}
            var notice=CGRect.null
            if error {
                guard let warning=nearby(rect(x,box.maxY+37,compact ? 202:250,44)) else{return nil}
                notice=warning
                box=box.union(warning)
            }
            return Self(frame:box.insetBy(dx:-margin,dy:-margin),bubbles:bubbles,
                        auxiliary:[leading,reset,close],notice:notice,target:target,scrolling:false)
        }
        // When a document is active, only move the existing buttons. Don't
        // shrink them or turn them into a scroll panel to fit a thin strip.
        if let fixedDiameter {return arc(compact:fixedDiameter<54)}
        if let plan=arc(compact:false) ?? arc(compact:true) {return plan}
        // Only when no arc fits: keep legible controls in the nearest narrow
        // strip and let the scroll view bring each focused option into view.
        var scroll:Self?,rank=CGFloat.infinity
        for room in available where room.width>=(error ? 126:88) && room.height>=56 {
            let w=min(error ? 228:114,floor(room.width)),h=min(maple ? 278:456,floor(room.height))
            let px=min(room.maxX-w,max(room.minX,x-w/2))
            let py=min(room.maxY-h,max(room.minY,target.midY-h/2))
            let box=CGRect(x:px,y:py,width:w,height:h)
            let d=hypot(box.midX-x,box.midY-target.midY)-h-w/2
            if d<rank {
                rank=d
                scroll=Self(frame:box,bubbles:[],auxiliary:[],notice:.null,target:target,scrolling:true)
            }
        }
        return scroll
    }
}

struct ActivityCommand {
    let title:String,symbol:String,mode:DayMode?,detail:String
    init(_ title:String,_ symbol:String,_ mode:DayMode?,_ detail:String=""){
        self.title=title;self.symbol=symbol;self.mode=mode;self.detail=detail
    }
    static let main=[
        Self("게임할 거야","🎮",.game),
        Self("유튜브 볼 거야","📺",.video),
        Self("일할 거야","💼",.work),
        Self("메이플 할 거야","🍁",nil),
        Self("나 쉴 거야","😴",.rest)
    ]
    static let maple=[
        Self("보스","🐉",.boss,"게임 밖에서 조용히 응원해요"),
        Self("재획","💰",.hunt,"게임 밖에서 뛰놀며 오래 어울려요")
    ]
    func selected(_ current:DayMode)->Bool {
        if let mode {return current==mode}
        return current == .boss || current == .hunt
    }
    func hint(active:Bool)->String {
        if mode==nil {return title+" · 보스 또는 재획"}
        if active {return title+" · 다시 누르면 해제"}
        if !detail.isEmpty {return title+" · "+detail}
        if mode == .game || mode == .video {return title+" · 고른 창을 가리지 않아요"}
        return title
    }
}

final class ActivityMenu:ObservableObject {
    weak var panel:TaskPanel?
    let day:DayController
    let target,display:CGRect
    let peers:[CGRect]
    let point:CGPoint
    var blocked:[CGRect]
    var protectsFront=false
    // Leave a little more than the normal tail margin for the active glow.
    var obstacles:[CGRect] {protectsFront ? blocked.map{$0.insetBy(dx:-12,dy:-12)}:blocked}
    private(set) var layout:ActivityLayout?
    private(set) var maple=false
    private(set) var message:String
    @Published private(set) var focus:Int?
    var items:[ActivityCommand] {maple ? ActivityCommand.maple:ActivityCommand.main}

    init(_ panel:TaskPanel,_ day:DayController,near target:CGRect,at point:CGPoint,
         display:CGRect,peers:[CGRect],blocked:[CGRect]) {
        self.panel=panel;self.day=day;self.target=target;self.point=point
        self.display=display;self.peers=peers;self.blocked=blocked;message=day.message
    }
    func show(_ sub:Bool=false,message:String="",reflow:Bool=false) {
        guard let panel,panel.menuState===self else{return}
        let diameter:CGFloat?=protectsFront ? (layout?.bubbles.first?.width ?? 54):nil
        guard let plan=ActivityLayout.fit(near:target,in:display,peers:peers,blocked:obstacles,
                                        maple:sub,error:!message.isEmpty,active:day.mode != .free,
                                        fixedDiameter:diameter) else{
            panel.dismiss(respond:false)
            return
        }
        if !reflow {focus=nil}
        maple=sub;self.message=message;layout=plan
        panel.renderActivities(plan,view:ActivityOptions(menu:self,day:day,layout:plan))
    }
    func choose(_ index:Int) {
        guard let panel,panel.menuState===self,!panel.showingHomework else{return}
        let count=items.count
        if index==count {if maple {show()} else {panel.showHomework()};return}
        if index==count+2 {panel.dismiss(respond:false);return}
        let requested:DayMode
        if index==count+1 {requested = .free}
        else {
            guard items.indices.contains(index) else{return}
            guard let mode=items[index].mode else{show(true);return}
            requested=day.mode==mode ? .free:mode
        }
        if day.choose(requested) {panel.dismiss(respond:false)}
        else {show(maple,message:day.message)}
    }
    func keyboard(_ event:NSEvent)->Bool {
        if !event.modifierFlags.intersection([.command,.control,.option]).isEmpty {return false}
        let count=items.count
        let order=Array(0...count)+(day.mode == .free ? []:[count+1])+[count+2]
        switch event.keyCode {
        case 51,117:
            if maple {show()}
            else {panel?.dismiss(respond:false)}
        case 48,123,124,125,126:
            let previous=event.keyCode==123 || event.keyCode==126 ||
                (event.keyCode==48 && event.modifierFlags.contains(.shift))
            if let focus,let old=order.firstIndex(of:focus) {
                self.focus=order[(old+(previous ? -1:1)+order.count)%order.count]
            } else {focus=previous ? order.last:order.first}
        case 36,49,76:
            if let focus {choose(focus)} else {focus=0}
        case 4:
            panel?.showHomework()
        default:
            guard let value=Int(event.charactersIgnoringModifiers ?? ""),(1...count).contains(value)
                else{return false}
            choose(value-1)
        }
        return true
    }
}

private struct SpeechShape:Shape {
    let aim:CGPoint // vector from the bubble to the pet in SwiftUI coordinates
    func path(in rect:CGRect)->Path {
        Path(ActivityLayout.outline(rect,toward:aim))
    }
}

private enum ActivityInk {
    static let paper=Color(red:255/255,green:253/255,blue:246/255)
    static let navy=Color(red:32/255,green:57/255,blue:80/255)
    static let green=Color(red:0,green:111/255,blue:98/255)
    static let glow=Color(red:255/255,green:242/255,blue:162/255)
    static let amber=Color(red:133/255,green:82/255,blue:5/255)
}

private struct SpeechButton:View {
    let command:ActivityCommand
    let index:Int
    let active,focused:Bool
    let shape:SpeechShape
    let action:()->Void
    @State private var over=false
    private var outline:Color {
        if active {return ActivityInk.amber}
        if focused {return ActivityInk.navy}
        return over ? ActivityInk.green:ActivityInk.navy.opacity(0.34)
    }
    private var background:some View {
        shape.fill(active ? ActivityInk.glow:ActivityInk.paper)
            .shadow(color:active ? Color.orange.opacity(0.45):ActivityInk.navy.opacity(0.21),
                    radius:active ? 4:2,x:0,y:active ? 0:1)
            .shadow(color:active ? Color.yellow.opacity(0.52):.clear,radius:5)
            .overlay(shape.stroke(outline,lineWidth:active ? 2.8:over || focused ? 1.8:1))
            .overlay {
                if focused {shape.stroke(ActivityInk.navy,style:StrokeStyle(lineWidth:1.6,dash:[3,3])).padding(-3)}
            }
    }
    var body:some View {
        Button(action:action) {
            Text(verbatim:command.symbol)
                .font(.custom("AppleColorEmoji",fixedSize:27))
                .fixedSize()
                .frame(maxWidth:.infinity,maxHeight:.infinity)
                .background(background)
                .contentShape(shape)
        }.buttonStyle(.plain)
            .onHover{over=$0}
            .accessibilityIdentifier("activity-choice-\(index+1)")
            .accessibilityLabel(command.title)
            .accessibilityValue(active ? "현재 활동":"")
            .accessibilityHint(command.hint(active:active)+" 단축키 \(index+1)")
            .accessibilityAddTraits(active ? .isSelected:[])
            .help(command.hint(active:active)+"  (\(index+1))")
    }
}

struct ActivityOptions:View {
    @ObservedObject var menu:ActivityMenu
    @ObservedObject var day:DayController
    let layout:ActivityLayout
    let entries:[ActivityCommand]
    let maple:Bool
    let message:String
    init(menu:ActivityMenu,day:DayController,layout:ActivityLayout) {
        self.menu=menu;self.day=day;self.layout=layout
        entries=menu.items;maple=menu.maple;message=menu.message
    }
    private func command(_ index:Int)->some View {
        let id=entries.count+index,focused=menu.focus==id
        let titles=[maple ? "돌아가기":"숙제 보기","해제","닫기"]
        let helps=[maple ? "돌아가기 (⌫)":"숙제 보기 (H)","해제 · 평소대로 산책해요","닫기 (Esc)"]
        let symbols=[maple ? "↩️":"📋","🔄","×"]
        return Button{menu.choose(id)} label:{
            Text(verbatim:symbols[index])
                .font(index==2 ? .system(size:18,weight:.medium):.custom("AppleColorEmoji",fixedSize:16))
                .fixedSize()
                .foregroundStyle(focused ? Color.white:ActivityInk.navy)
                .frame(maxWidth:.infinity,maxHeight:.infinity)
            .background {
                RoundedRectangle(cornerRadius:8).fill(focused ? ActivityInk.navy:ActivityInk.paper)
                    .shadow(color:ActivityInk.navy.opacity(0.2),radius:2,y:1)
                    .overlay(RoundedRectangle(cornerRadius:8).stroke(ActivityInk.navy.opacity(0.36)))
            }
            .contentShape(RoundedRectangle(cornerRadius:8))
        }.buttonStyle(.plain).accessibilityLabel(titles[index]).help(helps[index])
            .accessibilityIdentifier(["activity-"+(maple ? "back":"homework"),"activity-release","activity-close"][index])
    }
    private var warning:some View {
        Text(message).font(.system(size:11.5,weight:.medium)).lineLimit(3)
            .foregroundStyle(Color(red:0.56,green:0.22,blue:0.1))
            .multilineTextAlignment(.center)
            .padding(.horizontal,8).padding(.vertical,4)
            .frame(maxWidth:.infinity,maxHeight:.infinity)
            .background(ActivityInk.paper,in:RoundedRectangle(cornerRadius:9))
            .overlay(RoundedRectangle(cornerRadius:9).stroke(ActivityInk.amber.opacity(0.55)))
            .accessibilityIdentifier("activity-error")
    }
    private func bubble(_ i:Int,at rect:CGRect)->some View {
        let vector=CGPoint(x:layout.target.midX-rect.midX,y:rect.midY-layout.target.midY)
        let shape=SpeechShape(aim:vector)
        return SpeechButton(command:entries[i],index:i,active:entries[i].selected(day.mode),
                            focused:menu.focus==i,shape:shape){
            menu.choose(i)
        }
    }
    private func centered(_ r:CGRect)->CGPoint {
        CGPoint(x:r.midX-layout.frame.minX,y:layout.frame.maxY-r.midY)
    }
    private var narrow:some View {
        ScrollViewReader { reader in
            ScrollView {
                VStack(spacing:16) {
                    HStack(spacing:5) {
                        command(0).frame(width:28,height:28)
                        if day.mode != .free && layout.frame.width>=108 {command(1).frame(width:28,height:28)}
                        command(2).frame(width:28,height:28)
                    }.id(entries.count)
                    if day.mode != .free && layout.frame.width<108 {command(1).frame(width:28,height:28)}
                    if !message.isEmpty {warning.fixedSize(horizontal:false,vertical:true)}
                    ForEach(entries.indices,id:\.self){i in
                        bubble(i,at:layout.frame).frame(width:54,height:54).id(i)
                    }
                }.padding(.vertical,12)
            }
            .onChange(of:menu.focus){_,i in if let i {reader.scrollTo(min(entries.count,i))}}
        }
        .background(.regularMaterial,in:RoundedRectangle(cornerRadius:11))
    }
    var body:some View {
        let frame=layout.frame
        Group {
            if layout.scrolling {narrow}
            else {
                ZStack(alignment:.topLeading) {
                    ForEach(layout.bubbles.indices,id:\.self){i in
                        let rect=layout.bubbles[i]
                        bubble(i,at:rect).frame(width:rect.width,height:rect.height).position(centered(rect))
                    }
                    ForEach(layout.auxiliary.indices,id:\.self){i in
                        let rect=layout.auxiliary[i]
                        if !rect.isNull {
                            command(i).frame(width:rect.width,height:rect.height).position(centered(rect))
                        }
                    }
                    if !layout.notice.isNull {
                        warning.frame(width:layout.notice.width,height:layout.notice.height)
                            .position(centered(layout.notice))
                    }
                }
            }
        }.frame(width:frame.width,height:frame.height)
    }
}
