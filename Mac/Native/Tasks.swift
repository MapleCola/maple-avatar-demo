import AppKit
import SwiftUI

private extension ProgressLine {
    var ink: Color {
        switch tone {
        case "done": return Color(nsColor:.systemGreen)
        case "pending": return Color(nsColor:.systemOrange)
        default: return .secondary
        }
    }
}

private struct ProgressRow:View {
    let row:ProgressLine
    let compact:Bool
    var body:some View {
        HStack(spacing:compact ? 7:12){
            Text(row.title).fontWeight(.medium).fixedSize(horizontal:true,vertical:false)
            Spacer(minLength:0)
            if row.summary != row.label && !row.summary.isEmpty {
                Text(row.summary).foregroundStyle(.secondary).monospacedDigit().lineLimit(1)
                    .truncationMode(.tail).help(row.summary)
            }
            Text(row.label).font(.system(size:compact ? 11:12,weight:.semibold))
                .frame(width:compact ? 59:68).padding(.vertical,4)
                .background(row.ink.opacity(0.13),in:RoundedRectangle(cornerRadius:6))
        }.font(.system(size:compact ? 12:13)).accessibilityElement(children:.combine)
    }
}

// The shared scheduler emits only public item IDs for real daily quests.
// Draw the text first. Neither samples nor other task groups contact NEXON.
private final class SymbolTransport:NSObject,URLSessionTaskDelegate {
    func urlSession(_ session:URLSession,task:URLSessionTask,
                    willPerformHTTPRedirection response:HTTPURLResponse,
                    newRequest request:URLRequest,
                    completionHandler:@escaping (URLRequest?)->Void) {
        completionHandler(nil)
    }
    private static let session:URLSession = {
        let config=URLSessionConfiguration.ephemeral
        config.httpCookieStorage=nil
        config.urlCredentialStorage=nil
        config.urlCache=nil
        config.httpMaximumConnectionsPerHost=2
        config.timeoutIntervalForResource=8
        return URLSession(configuration:config,delegate:SymbolTransport(),delegateQueue:nil)
    }()

    static func read(_ code:String) async -> CGImage? {
        guard code.hasPrefix("KEID"),code.utf8.count==8,
              code.utf8.allSatisfy({(65...90).contains($0)}),
              let url=URL(string:"https://open.api.nexon.com/static/maplestory/item/icon/"+code)
        else{return nil}
        do {
            let (stream,reply)=try await session.bytes(from:url)
            guard (reply as? HTTPURLResponse)?.statusCode==200,
                  reply.expectedContentLength<=32768,reply.url==url else{return nil}
            var data=Data()
            for try await byte in stream {
                guard data.count<32768 else{return nil}
                data.append(byte)
            }
            return decode(data)
        } catch {return nil}
    }

    static func decode(_ data:Data)->CGImage? {
        guard data.count>=33,data.count<=32768,
              data.starts(with:[137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82]),
              data[16...18].allSatisfy({$0==0}),(8...64).contains(data[19]),
              data[20...22].allSatisfy({$0==0}),(8...64).contains(data[23]),
              data.suffix(8).elementsEqual([73,69,78,68,174,66,96,130]),
              let provider=CGDataProvider(data:data as CFData),
              let image=CGImage(pngDataProviderSource:provider,decode:nil,shouldInterpolate:false,intent:.defaultIntent),
              (8...64).contains(image.width),(8...64).contains(image.height) else{return nil}
        return image
    }
}

@MainActor
enum ChecklistArtwork {
    private static var cache=[String:(until:Date,task:Task<CGImage?,Never>)]()

    static func image(_ code:String) async -> CGImage? {
        guard !code.isEmpty else{return nil}
        if let entry=cache[code],entry.until>Date() {return await entry.task.value}
        let task=Task { await SymbolTransport.read(code) }
        // Coalesce requests from every character. An unavailable image is only
        // retried when the list is opened again, after a short quiet period.
        cache[code]=(Date().addingTimeInterval(120),task)
        let picture=await task.value
        if picture != nil {cache[code]=(Date().addingTimeInterval(86400),task)}
        return picture
    }
}

private struct ChecklistEntry:View {
    let task:ChecklistRow
    let section:String
    @State private var loaded:(code:String,image:CGImage)?
    @Environment(\.colorScheme) var scheme

    private var badgeInk:Color {
        let light=scheme == .light
        let rgb:Int = switch task.difficulty {
        case "이지":light ? 0x00645A:0x7BE6CF
        case "노멀":light ? 0x19588C:0x91D2FF
        case "하드":light ? 0x874305:0xFFC286
        case "카오스":light ? 0x6D3892:0xDDACFF
        case "익스트림":light ? 0x9F204A:0xFFABC5
        default:light ? 0x455160:0xCCD0DC
        }
        return Color(.sRGB,red:Double(rgb>>16)/255,green:Double((rgb>>8)&255)/255,blue:Double(rgb&255)/255)
    }
    private var statusInk:Color {
        switch task.tone {
        case "done":return scheme == .dark ? Color(red:0.46,green:0.88,blue:0.76) : Color(red:0,green:0.37,blue:0.31)
        case "pending":return scheme == .dark ? Color(red:1,green:0.78,blue:0.53) : Color(red:0.50,green:0.25,blue:0.04)
        default:return .secondary
        }
    }

    var body:some View {
        HStack(spacing:12) {
            if !task.icon.isEmpty,let loaded,loaded.code==task.icon {
                let side=CGFloat(task.iconSize ?? 28)
                Image(decorative:loaded.image,scale:1).resizable().interpolation(.none).scaledToFit()
                    .frame(width:side,height:side)
            }
            VStack(alignment:.leading,spacing:3) {
                Text(task.name).font(.system(size:13,weight:.medium))
                    .fixedSize(horizontal:false,vertical:true)
                if !task.detail.isEmpty,task.detail != task.value {
                    Text(task.detail).font(.system(size:11)).foregroundStyle(.secondary)
                        .fixedSize(horizontal:false,vertical:true)
                }
            }
            Spacer(minLength:2)
            if !task.difficulty.isEmpty {
                Text(task.difficulty).font(.system(size:12,weight:.semibold))
                    .foregroundStyle(badgeInk)
                    .multilineTextAlignment(.center).fixedSize(horizontal:false,vertical:true)
                    .frame(minWidth:48,maxWidth:task.difficulty.count>5 ? 96:48)
                    .padding(.horizontal,6).padding(.vertical,3)
                    .background(badgeInk.opacity(scheme == .dark ? 0.13:0.09),in:RoundedRectangle(cornerRadius:6))
                    .layoutPriority(1)
            }
            if !task.value.isEmpty {
                Text(task.value).font(.system(size:section=="수로" ? 15:13,weight:.semibold))
                    .monospacedDigit().multilineTextAlignment(.trailing)
                    .fixedSize(horizontal:false,vertical:true).layoutPriority(1)
            }
            Text(task.status).font(.system(size:12,weight:.semibold))
                .foregroundStyle(statusInk).frame(minWidth:52,alignment:.trailing)
                .fixedSize(horizontal:true,vertical:false).help("게임 기록 · 읽기 전용")
        }.padding(.horizontal,12).padding(.vertical,6).frame(minHeight:41)
            .contentShape(Rectangle()).accessibilityElement(children:.ignore)
            .accessibilityLabel(task.accessible)
            .task(id:task.icon) {
                let code=task.icon
                guard !code.isEmpty else{loaded=nil;return}
                let picture=await ChecklistArtwork.image(code)
                guard !Task.isCancelled else{return}
                loaded=picture.map{(code,$0)}
            }
    }
}

private struct ChecklistDetails:View {
    let row:ProgressLine
    private func annotation(_ tasks:[ChecklistRow])->String {
        if tasks.isEmpty {return row.detail.isEmpty ? row.label : row.detail}
        let warnings=Set(tasks.map(\.detail))
        return (row.note ?? "").components(separatedBy:"\n")
            .filter{!$0.isEmpty && !warnings.contains($0)}.joined(separator:"\n")
    }
    var body:some View {
        let tasks=row.items ?? []
        let text=annotation(tasks)
        VStack(alignment:.leading,spacing:0) {
            if !tasks.isEmpty {
                LazyVStack(alignment:.leading,spacing:0) {
                    ForEach(tasks.indices,id:\.self){i in
                        ChecklistEntry(task:tasks[i],section:row.title)
                        if i+1<tasks.count {
                            Divider().padding(.horizontal,12)
                        }
                    }
                }.padding(.vertical,2)
                    .background(.quaternary.opacity(0.44),in:RoundedRectangle(cornerRadius:10))
            }
            if !text.isEmpty {
                Text(text).font(.callout).foregroundStyle(.secondary).lineSpacing(4).textSelection(.enabled)
                    .frame(maxWidth:.infinity,alignment:.leading).fixedSize(horizontal:false,vertical:true)
                    .padding(.horizontal,12).padding(.top,tasks.isEmpty ? 0:8)
            }
        }.padding(.horizontal,14).padding(.bottom,12)
    }
}

private struct Reload:View {
    @ObservedObject var m:Studio
    let pet:Pet
    var body:some View {
        Button{m.reload(pet)}label:{
            if pet.refreshing {ProgressView().controlSize(.small).frame(width:18,height:17)}
            else{Image(systemName:"arrow.clockwise").frame(width:18,height:17)}
        }.buttonStyle(.bordered).controlSize(.regular).disabled(!pet.refreshable || pet.refreshing)
            .accessibilityLabel("숙제 새로고침").help("숙제 새로고침")
    }
}

private struct TaskInfo:View {
    @ObservedObject var m:Studio
    let p:Pet
    private var copied:Bool {m.copiedTicket==p.ticket}
    private var hasNickname:Bool {
        !p.sample && !p.name.trimmingCharacters(in:.whitespacesAndNewlines).isEmpty
    }
    var body:some View {
        HStack(spacing:18) {
            ZStack {
                let hue=p.walkTint
                RoundedRectangle(cornerRadius:16)
                    .fill(LinearGradient(colors:[hue.opacity(0.18),hue.opacity(0.07)],startPoint:.topLeading,endPoint:.bottomTrailing))
                if let pic=m.portrait {
                    Image(decorative:pic,scale:1).resizable().interpolation(.none)
                        .aspectRatio(contentMode:.fit).padding(10)
                } else if p.loading {ProgressView().controlSize(.small)}
                else {Image(systemName:"person.crop.square").foregroundStyle(.secondary).font(.title)}
            }.frame(width:108,height:108).accessibilityLabel("현재 외형")
            VStack(alignment:.leading,spacing:5) {
                HStack(spacing:6){
                    Text(p.name).font(.system(size:19,weight:.bold)).lineLimit(1)
                        .minimumScaleFactor(0.78).help(p.name).textSelection(.enabled)
                    if hasNickname {
                        Button{
                            let board=NSPasteboard.general
                            board.clearContents()
                            if board.setString(p.name,forType:.string) {
                                m.copiedTicket=p.ticket
                                DispatchQueue.main.asyncAfter(deadline:.now()+1.5) {
                                    if m.copiedTicket==p.ticket {m.copiedTicket=nil}
                                }
                            }
                        }label:{
                            Image(systemName:copied ? "checkmark":"doc.on.doc").frame(width:20,height:20)
                        }.buttonStyle(.plain).foregroundStyle(.secondary)
                            .accessibilityLabel("닉네임 복사").help(copied ? "복사했어요":"닉네임 복사")
                    }
                }
                if p.sample {
                    Text("오프라인 샘플   ·   모의 진행도").foregroundStyle(.secondary)
                } else {
                    Text([p.world, p.job, p.level.map{"Lv. \($0)"} ?? ""].filter{!$0.isEmpty}.joined(separator:"   ·   "))
                        .foregroundStyle(.secondary).lineLimit(2).fixedSize(horizontal:false,vertical:true)
                }
                HStack(spacing:6) {
                    Image(systemName:p.waitingForGame ? "hourglass":p.walking ? "figure.walk":"pause.circle")
                    Text(p.waitingForGame ? "플레이 중 · 산책 대기":p.walking ? "산책 중":"산책 중지")
                }.font(.callout).foregroundStyle(.secondary).padding(.top,3)
            }
        }.frame(maxWidth:.infinity,alignment:.leading)
    }
}

// The disclosure scrolls to its title. If the content is a little too short
// to put it at the top, add at most one header's worth of trailing space so
// the scroll limit lands between rows, never halfway through a title.
private struct ChecklistBounds:Layout {
    static let titleHeight:CGFloat=44
    let viewport,divider:CGFloat
    let expanded:Int?
    func sizeThatFits(proposal:ProposedViewSize,subviews:Subviews,cache:inout ())->CGSize {
        guard let list=subviews.first else{return .zero}
        var size=list.sizeThatFits(.init(width:proposal.width,height:nil))
        let step=Self.titleHeight+divider
        let overflow=size.height-viewport
        if let expanded,overflow>0,overflow<CGFloat(expanded)*step {
            size.height=viewport+ceil(overflow/step)*step
        }
        return size
    }
    func placeSubviews(in bounds:CGRect,proposal:ProposedViewSize,subviews:Subviews,cache:inout ()) {
        subviews.first?.place(at:bounds.origin,anchor:.topLeading,proposal:.init(width:bounds.width,height:nil))
    }
}

struct Home:View {
    @ObservedObject var m:Studio
    @Environment(\.displayScale) var scale
    var body:some View {
        let p=m.pet
        VStack(alignment:.leading,spacing:13) {
            TaskInfo(m:m,p:p).id(p.ticket)
            Divider()
            HStack(spacing:10) {
                Text("숙제").font(.system(size:16,weight:.bold))
                if p.complete {
                    Label("모두 완료",systemImage:"checkmark.seal.fill").foregroundStyle(.primary).fontWeight(.semibold)
                } else {
                    let done=p.rows.filter{$0.tone=="done"}.count
                    let live=p.rows.filter{$0.tone=="pending"}.count
                    if done+live>0 {
                        Text("완료 \(done)개").font(.callout).foregroundStyle(.secondary)
                    }
                }
                Spacer(minLength:6)
                Text(p.status).lineLimit(2).font(.caption).foregroundStyle(.secondary)
                    .multilineTextAlignment(.trailing).help(p.status)
                Reload(m:m,pet:p)
            }
            GeometryReader { area in
                ScrollViewReader{scroll in
                    ScrollView{
                        ChecklistBounds(viewport:area.size.height,divider:1/scale,expanded:m.expanded) {
                            sections(p,scroll)
                        }
                    }
                }
            }.id(p.ticket)
            if !p.sample {
                Text("Data based on NEXON Open API").font(.caption2).foregroundStyle(.secondary)
            }
        }.onChange(of:p.ticket){_,_ in m.expanded=nil}
    }
    private func sections(_ p:Pet,_ scroll:ScrollViewProxy)->some View {
        VStack(alignment:.leading,spacing:0) {
            ForEach(Array(p.rows.enumerated()),id:\.offset){i,row in
                VStack(alignment:.leading,spacing:0) {
                    Button {
                        m.expanded=m.expanded==i ? nil:i
                        if m.expanded==i {
                            DispatchQueue.main.async {
                                if m.expanded==i {scroll.scrollTo(i,anchor:.top)}
                            }
                        }
                    }label:{
                        HStack(spacing:11){
                            ProgressRow(row:row,compact:false)
                            Image(systemName:m.expanded==i ? "chevron.up":"chevron.down")
                                .font(.caption.weight(.semibold)).foregroundStyle(.secondary).frame(width:12)
                        }.padding(.horizontal,14).frame(minHeight:ChecklistBounds.titleHeight).contentShape(Rectangle())
                    }.buttonStyle(.plain)
                        .accessibilityHint(m.expanded==i ? "상세 접기":"상세 보기")
                        .accessibilityIdentifier("task-\(i)")
                    if m.expanded==i {ChecklistDetails(row:row)}
                }.id(i)
                if i+1<p.rows.count {Divider().padding(.horizontal,14)}
            }
        }.background(RoundedRectangle(cornerRadius:13).fill(Color(nsColor:.controlBackgroundColor)))
    }
}

// The panel owns a session ticket. The home sidebar can point at a different pet.
private struct QuickTasks:View {
    @ObservedObject var model:Studio
    let ticket:Int
    let reveal:()->Void
    let close:()->Void
    let back:()->Void
    var body:some View {
        if let p=model.info.people.first(where:{$0.ticket==ticket}) {
            VStack(alignment:.leading,spacing:8){
                HStack(spacing:7){
                    Button(action:back) {Image(systemName:"chevron.left").frame(width:18,height:18)}
                        .buttonStyle(.plain).accessibilityLabel("활동으로 돌아가기").help("활동으로 돌아가기 (⌫)")
                        .accessibilityIdentifier("back-to-activities")
                    Circle().fill(p.walkTint).frame(width:9,height:9)
                    Text(p.walkName).font(.headline).lineLimit(1).truncationMode(.middle).help(p.walkName)
                    Spacer(minLength:0)
                    if p.sample {Text("샘플").font(.caption).foregroundStyle(.secondary)}
                    Button(action:close){Image(systemName:"xmark.circle.fill").font(.body).foregroundStyle(.secondary)}
                        .buttonStyle(.plain).accessibilityLabel("닫기")
                }
                Divider()
                ForEach(p.rows,id:\.title){item in
                    ProgressRow(row:item,compact:true).frame(minHeight:23)
                }
                Divider()
                Text(p.status).font(.caption).foregroundStyle(.secondary).lineLimit(2).help(p.status)
                HStack {
                    Reload(m:model,pet:p)
                    Spacer()
                    if !p.sample {Text("Data based on NEXON Open API").font(.system(size:10)).foregroundStyle(.secondary)}
                    Button("자세히 보기",action:reveal).keyboardShortcut(.defaultAction)
                        .buttonStyle(.borderedProminent).accessibilityIdentifier("show-chores")
                }
            }.padding(16)
        }
    }
}

final class TaskPanel:NSPanel {
    private(set) var pet:Pet?
    private weak var model:Studio?
    private var monitor:Any?
    private(set) var menuState:ActivityMenu?
    private(set) var showingHomework=false
    private(set) var partner:PartnerControls?
    private var requestedHomework=false
    private var lastPointer:CGPoint?
    #if QA
    // These probes send events only to their own panels. Keep the user's
    // current app as key owner. The platform test removes the support to
    // dismiss the panel. --home-check and --day-check still exercise real
    // AppKit activation, key loss, Escape and outside-click dismissal.
    private var localInputProbe:Bool {
        model?.test==true && (CommandLine.arguments.contains("--activity-menu") ||
                              CommandLine.arguments.contains("--home-platform") ||
                              CommandLine.arguments.contains("--six-check"))
    }
    #endif
    override var canBecomeKey:Bool {
        #if QA
        if localInputProbe {return false}
        #endif
        return true
    }
    override var canBecomeMain:Bool {false}

    init(){
        super.init(contentRect:.zero,styleMask:[.nonactivatingPanel,.borderless],backing:.buffered,defer:false)
        title="숙제"
        isFloatingPanel=true
        level=NSWindow.Level(rawValue:NSWindow.Level.floating.rawValue+1)
        isReleasedWhenClosed=false
        hasShadow=true
        isOpaque=false
        backgroundColor = .clear
        animationBehavior = .none
        hidesOnDeactivate=false
        collectionBehavior=[.canJoinAllSpaces,.fullScreenAuxiliary,.ignoresCycle,.stationary]
    }
    static func placement(_ target:CGRect, _ point:CGPoint, in visible:CGRect, avoiding peer:CGRect?=nil) -> CGRect {
        let margin=min(8,min(visible.width,visible.height)/6)
        let box=visible.insetBy(dx:margin,dy:margin)
        let width=min(352,box.width),height=min(280,box.height)
        let right=target.maxX+8,left=target.minX-8-width
        // Pick a free side once on opening. Never chase the second pet with the panel.
        let rightFits=right+width<=box.maxX, leftFits=left>=box.minX
        let peerToRight=peer.map{box.intersects($0) && $0.midX>target.midX} ?? false
        let origin=leftFits && (!rightFits || peerToRight) ? left : rightFits ? right :
            target.midX<box.midX ? box.maxX-width : box.minX
        return CGRect(x:min(max(box.minX,origin.rounded()),box.maxX-width),
                      y:min(max(box.minY,(point.y-height+40).rounded()),box.maxY-height),
                      width:width,height:height)
    }
    static func placement(_ target:CGRect, _ point:CGPoint, in visible:CGRect, avoiding peers:[CGRect]) -> CGRect {
        let nearby=peers.filter{$0.intersects(visible)}
        let usual=placement(target,point,in:visible,avoiding:nearby.first)
        guard nearby.count>1,nearby.contains(where:usual.intersects) || usual.intersects(target) else{return usual}
        let margin=min(8,min(visible.width,visible.height)/6)
        let box=visible.insetBy(dx:margin,dy:margin)
        func candidate(_ x:CGFloat,_ y:CGFloat)->CGRect {
            CGRect(x:min(max(box.minX,x),box.maxX-usual.width),
                   y:min(max(box.minY,y),box.maxY-usual.height),
                   width:usual.width,height:usual.height)
        }
        func overlap(_ panel:CGRect,_ body:CGRect)->CGFloat {
            let r=panel.intersection(body)
            return r.isEmpty ? 0:r.width*r.height
        }
        func rank(_ panel:CGRect)->(CGFloat,CGFloat,CGFloat) {
            let covered=nearby.reduce(CGFloat(0)){$0+overlap(panel,$1)}
            let distance=abs(panel.midX-target.midX)+abs(panel.midY-target.midY)
            return (overlap(panel,target),covered,distance)
        }
        // Try the sides first. A crowded row may have room just above it.
        // Calculate once when the panel opens so it never chases another walker.
        var best=usual
        let xs=[target.maxX+8,target.minX-8-usual.width,target.midX-usual.width/2]
        let ys=[usual.minY,target.maxY+8,target.minY-8-usual.height]
        for x in xs {for y in ys {
            let rect=candidate(x.rounded(),y.rounded())
            if rank(rect)<rank(best){best=rect}
        }}
        return best
    }
    func present(_ p:Pet, _ m:Studio, at point:CGPoint, near target:CGRect, on screen:NSScreen,
                 avoiding peers:[CGRect],blocked:[CGRect]=[],protectsFront:Bool=false) {
        model=m
        pet=p
        requestedHomework=false
        let menu=ActivityMenu(self,m.day,near:target,at:point,display:screen.visibleFrame,
                              peers:peers,blocked:blocked)
        menu.protectsFront=protectsFront
        menuState=menu
        menu.show(message:m.day.message)
        guard pet != nil else{return}
        monitor=NSEvent.addLocalMonitorForEvents(matching:[.leftMouseDown,.rightMouseDown,.otherMouseDown,.keyDown]){ [weak self] event in
            guard let self else{return event}
            if event.type == .keyDown {
                // Only this panel can handle partner controls, via sendEvent.
                if self.partner != nil || event.window !== self {return event}
                if event.keyCode==53 {self.dismiss();return nil}
                if self.showingHomework {
                    if event.keyCode==51 || event.keyCode==117 {self.menuState?.show();return nil}
                } else if self.menuState?.keyboard(event)==true {return nil}
            } else if event.window !== self {self.dismiss()}
            return event
        }
        #if QA
        if localInputProbe {orderFront(nil);return}
        #endif
        makeKeyAndOrderFront(nil)
    }
    override func sendEvent(_ event:NSEvent) {
        if let partner {
            if partner.handle(event) {return}
            super.sendEvent(event)
            return
        }
        guard let menu=menuState,!showingHomework else {super.sendEvent(event);return}
        switch event.type {
        case .rightMouseDown,.otherMouseDown:
            menu.press.cancel()
            return
        case .leftMouseDown,.leftMouseUp:
            // Deliver pointer choices here as one synchronous transaction.
            // SwiftUI still handles keyboard and accessibility activation.
            let down=event.type == .leftMouseDown
            if down {
                menu.press.cancel()
                if event.modifierFlags.contains(.control) {return}
            } else if !menu.press.active {return}
            let presentation=menu.presentation
            let now=CACurrentMediaTime()
            let point=convertPoint(toScreen:event.locationInWindow)
            guard let scan=menu.day.refresh?(now),scan.hasInventory,let origin=menu.origin,
                  origin==scan.origin,origin==PressOrigin.current else{dismiss(respond:false);return}
            menu.day.observe(scan,now:now)
            let pixel=CGPoint(x:point.x,y:scan.ceiling-point.y)
            guard !scan.clipScene.baseCover.contains(where:{$0.contains(pixel)}),
                  scan.rising.cover?.contains(pixel) != true else{dismiss(respond:false);return}
            updateCover(scan.menuCover,protectsFront:scan.clipScene.foreground != nil)
            guard menuState===menu,presentation==menu.presentation,
                  let plan=menu.layout,frame.contains(point),let view=contentView else{
                menu.press.cancel();return
            }
            let index=plan.scrolling ? ActivityMarker.button(in:view,screen:point,layout:plan,count:menu.items.count) :
                plan.button(at:point)
            let choice=index.flatMap(menu.choice)
            if down {menu.press.begin(choice,at:event.timestamp)}
            else if menu.press.finish(choice,at:event.timestamp),let index {menu.choose(index,observed:scan)}
        default:super.sendEvent(event)
        }
    }
    func showPartner() {
        guard let p=pet,let m=model,let menu=menuState,partner==nil,!showingHomework,
              !requestedHomework,!menu.maple,isKeyWindow,
              m.info.people.contains(where:{$0.lane==p.lane && $0.ticket==p.ticket && $0.menu && $0.partner != nil})
              else{return}
        menu.press.cancel()
        guard let origin=menu.origin,let scan=menu.day.refresh?(CACurrentMediaTime()),
              scan.hasInventory,origin==scan.origin,origin==PressOrigin.current else{dismiss(respond:false);return}
        menu.blocked=scan.menuCover
        menu.protectsFront=scan.clipScene.foreground != nil
        let popup=scan.rising.cover.map{[flip($0,scan.ceiling)]} ?? []
        guard !GameClip.fullyCovered(menu.target,by:menu.blocked+popup) else{dismiss(respond:false);return}
        guard let room=Self.partnerPlacement(near:menu.target,on:menu.display,
                blocked:menu.obstacles+popup,peers:menu.peers) else{
            menu.show(message:"함께하기를 펼칠 자리가 부족해요. 창을 조금 줄여 주세요.")
            return
        }
        let controls=PartnerControls(self,menu,m,p)
        partner=controls
        renderPartner(controls,frame:room)
    }
    func renderPartner(_ controls:PartnerControls,frame room:CGRect) {
        guard partner===controls else{return}
        title=controls.page.rawValue
        hasShadow=true
        ignoresMouseEvents=false
        contentView=NSHostingView(rootView:PartnerCard(actions:controls,model:controls.model)
            .frame(width:room.width,height:room.height))
        setFrame(room,display:true)
    }
    func renderActivities(_ plan:ActivityLayout,view:some View) {
        if partner?.manual==true {dismiss(respond:false);return}
        partner=nil
        if requestedHomework {
            guard let p=pet,let m=model,m.engine.send(60,[Double(p.lane),Double(p.ticket)])==1 else {
                dismiss(respond:false);return
            }
            requestedHomework=false
            m.refresh()
        }
        title="산책 활동"
        showingHomework=false
        hasShadow=false
        contentView=NSHostingView(rootView:view)
        setFrame(plan.frame,display:true)
        updatePointer(lastPointer)
    }
    // The host spans the spaces between balloons. Let the underlying app
    // receive a normal click there, using the existing walk pointer sample.
    func updatePointer(_ point:CGPoint?) {
        lastPointer=point
        let pass = partner==nil && !showingHomework && menuState?.press.active != true && point.map{menuState?.layout?.contains($0)==false}==true
        if ignoresMouseEvents != pass {ignoresMouseEvents=pass}
    }
    func updateCover(_ regions:[CGRect],protectsFront:Bool=false) {
        guard let menu=menuState,menu.blocked != regions || menu.protectsFront != protectsFront else{return}
        menu.blocked=regions
        menu.protectsFront=protectsFront
        if protectsFront && partner?.manual != true && GameClip.fullyCovered(menu.target,by:regions) {
            dismiss(respond:false);return
        }
        if showingHomework || partner != nil {
            if regions.contains(where:frame.intersects) {dismiss(respond:false)}
        } else if menu.layout?.intersects(menu.obstacles)==true {
            // Never replace a button under a captured press. Otherwise keep
            // the current submenu, keyboard focus and choice sizes intact.
            if !protectsFront || (model?.test != true && NSEvent.pressedMouseButtons & 1 != 0) {
                dismiss(respond:false)
            } else {
                menu.show(menu.maple,message:menu.message,reflow:true)
            }
        }
    }
    @discardableResult func showHomework()->Bool {
        guard let p=pet,let m=model,let menu=menuState else{return false}
        if showingHomework {return true}
        guard partner==nil else{return false}
        menu.press.cancel()
        var r=Self.placement(menu.target,menu.point,in:menu.display,avoiding:menu.peers)
        if menu.blocked.contains(where:r.intersects) {
            // A protected window can leave just a strip of usable desktop.
            // Use the existing scroll view there; never cover the game.
            var slots=[menu.display]
            for box in menu.blocked+[menu.target] {
                slots=GameClip.remove(box,from:slots)
            }
            let choices=slots.filter{$0.width>=304 && $0.height>=112}
                .map{Self.placement(menu.target,menu.point,in:$0,avoiding:menu.peers)}
            guard let room=choices.max(by:{$0.width*$0.height<$1.width*$1.height}) else{
                menu.show(message:"숙제를 펼칠 자리가 부족해요. 창을 조금 줄여 주세요.")
                return false
            }
            r=room
        }
        if !requestedHomework {
            guard m.engine.send(45,[Double(p.ticket)])>0 else{
                menu.show(message:"숙제를 열지 못했어요. 다시 시도해 주세요.")
                return false
            }
            requestedHomework=true
            m.refresh()
        }
        title="숙제"
        showingHomework=true
        hasShadow=true
        ignoresMouseEvents=false
        // The same panel can show another ticket before a previous SwiftUI
        // callback arrives. Do not send that action into the new menu.
        let page=menu.presentation
        func active(_ panel:TaskPanel?)->Bool {
            panel?.menuState===menu && panel?.showingHomework==true && menu.presentation==page
        }
        let list=QuickTasks(model:m,ticket:p.ticket,reveal:{[weak self] in if active(self) {self?.showDetail()}},
                            close:{[weak self] in if active(self) {self?.dismiss()}},
                            back:{[weak self] in if active(self) {menu.show()}})
        contentView=NSHostingView(rootView:
            ScrollView {list.frame(maxWidth:.infinity,alignment:.leading)}
                .frame(width:r.width,height:r.height)
                .background(.regularMaterial,in:RoundedRectangle(cornerRadius:15))
                .overlay(RoundedRectangle(cornerRadius:15).stroke(.secondary.opacity(0.25)))
                .clipShape(RoundedRectangle(cornerRadius:15)))
        setFrame(r,display:true)
        return true
    }
    func showDetail() {
        guard showingHomework,let p=pet,let m=model else{return}
        #if QA
        if m.test {print("menu action: detail")}
        #endif
        // Transfer the lease before resigning key so an in-flight lookup is shared.
        tearDown()
        m.detail(from:p)
    }
    func dismiss(respond:Bool=true) {
        guard let p=pet,let m=model else{return}
        let acknowledge=respond && requestedHomework
        #if QA
        if m.test {print("menu dismissed",respond ? "client":"engine","active",NSApp.isActive,"key",isKeyWindow)}
        #endif
        tearDown()
        m.engine.send(32,[Double(p.lane),Double(p.ticket),acknowledge ? 1:0])
        m.refresh()
    }
    private func tearDown(){
        partner?.end();partner=nil
        pet=nil
        model?.day.endMenu()
        menuState?.press.cancel()
        menuState=nil;showingHomework=false;requestedHomework=false
        lastPointer=nil;ignoresMouseEvents=false
        if let monitor {NSEvent.removeMonitor(monitor);self.monitor=nil}
        orderOut(nil)
        contentView=nil
        model=nil
    }
    override func close() {
        if pet != nil {dismiss(respond:false)}
        super.close()
    }
    override func cancelOperation(_ sender:Any?) {dismiss()}
    override func resignKey(){
        partner?.end()
        super.resignKey()
        #if QA
        if model?.test==true && pet != nil {print("menu focus lost",NSApp.isActive)}
        #endif
        if pet != nil {dismiss()}
    }
}
