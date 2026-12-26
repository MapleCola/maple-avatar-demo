import SwiftUI
import AppKit

struct PartnerCard:View {
    @ObservedObject var actions:PartnerControls
    @ObservedObject var model:Studio
    typealias Page=PartnerControls.Page
    private var person:Pet {actions.person}
    private var page:Page {actions.page}

    var body:some View {
        let current=page
        VStack(spacing:0) {
            HStack(spacing:8) {
                if current != .active {
                    Button {actions.back(current)} label:{
                        Image(systemName:"chevron.left").frame(width:26,height:26)
                    }.buttonStyle(.plain)
                        .accessibilityLabel(current == .menu ? "활동으로 돌아가기":"함께하기로 돌아가기")
                        .help("돌아가기").partnerMark("back")
                }
                VStack(alignment:.leading,spacing:3) {
                    Text(current.rawValue).font(.headline)
                    HStack(spacing:5) {
                        Circle().fill(person.walkTint).frame(width:8,height:8)
                        Text(verbatim:person.walkName)
                            .font(.callout).lineLimit(2).truncationMode(.middle)
                            .help(person.walkName).accessibilityLabel(person.walkName)
                    }
                }
                Spacer(minLength:2)
                if current == .active {
                    Button("조작 종료") {actions.close()}.buttonStyle(.borderedProminent)
                        .help("조작 종료 (Esc)").partnerMark("stop")
                } else {
                    Button {actions.close()} label:{
                        Image(systemName:"xmark.circle.fill").frame(width:26,height:26)
                            .font(.system(size:16))
                    }.buttonStyle(.plain).accessibilityLabel("닫기").help("닫기 (Esc)")
                        .partnerMark("close")
                }
            }.padding(.horizontal,14).padding(.vertical,10)
            Divider()
            ScrollView {
                VStack(alignment:.leading,spacing:10) {
                    if !actions.note.isEmpty {
                        Label(actions.note,systemImage:"info.circle").font(.callout)
                            .fixedSize(horizontal:false,vertical:true)
                    }
                    if let state=actions.state {
                        switch current {
                        case .menu:choices
                        case .guide,.active:guide(state,active:current == .active)
                        case .pins:pins(state)
                        case .stories:stories(state)
                        case .outfits:PartnerOutfits(actions:actions,state:state.wardrobe)
                        }
                    } else {
                        Text("산책 상태가 바뀌었어요. 창을 닫고 다시 선택해 주세요.")
                    }
                }.frame(maxWidth:.infinity,alignment:.leading)
                    .padding(.horizontal,16).padding(.vertical,12)
            }.id(current)
        }
        .background(Color(nsColor:.windowBackgroundColor),in:RoundedRectangle(cornerRadius:15))
        .overlay(RoundedRectangle(cornerRadius:15).stroke(.secondary.opacity(0.3)))
        .clipShape(RoundedRectangle(cornerRadius:15))
        .accessibilityIdentifier("partner-card")
    }

    private func ask(_ ask:PartnerControls.Ask,_ symbol:String)->some View {
        Button {actions.ask(ask)} label:{
            HStack(spacing:6) {
                Image(systemName:symbol).foregroundStyle(Color.accentColor).frame(width:19)
                Text(ask.title).fontWeight(.medium).fixedSize(horizontal:false,vertical:true)
            }.frame(maxWidth:.infinity,minHeight:24)
        }.buttonStyle(.bordered).controlSize(.regular)
            .accessibilityLabel(ask.title).partnerMark("ask-\(ask.rawValue)")
    }
    private func link(_ to:Page,_ symbol:String,from:Page = .menu)->some View {
        Button {actions.go(to,from:from)} label:{
            HStack(spacing:7) {
                Image(systemName:symbol).frame(width:17)
                Text(to.rawValue).fontWeight(.medium)
                Spacer(minLength:0)
                Image(systemName:"chevron.right").font(.caption.weight(.semibold))
                    .foregroundStyle(.secondary)
            }.frame(minHeight:35).padding(.horizontal,5).contentShape(Rectangle())
        }.buttonStyle(.plain).accessibilityLabel(to.rawValue).partnerMark("open-\(to.rawValue)")
    }
    private var choices:some View {
        VStack(spacing:8) {
            HStack(spacing:8) {ask(.pet,"hand.raised");ask(.cheer,"hands.clap")}
            HStack(spacing:8) {ask(.recent,"questionmark.circle");ask(.pending,"list.bullet")}
            ask(.wish,"gift")
            Divider().padding(.vertical,2)
            HStack(spacing:16) {link(.guide,"gamecontroller");link(.pins,"heart")}
            HStack(spacing:16) {link(.stories,"arrow.triangle.2.circlepath");link(.outfits,"tshirt")}
        }
    }
    @ViewBuilder private func guide(_ state:PartnerInfo,active:Bool)->some View {
        if !active {
            Text("이 창에 포커스가 있는 동안만 조작해요. 다른 창을 선택하면 바로 끝나요.")
                .fixedSize(horizontal:false,vertical:true)
        }
        VStack(alignment:.leading,spacing:6) {
            Text("← →  이동      ↑ ↓  사다리·밧줄      ↓  엎드리기")
            Text("Space  점프·놓기      ↓ + Space  하강")
            Text("X  공격      ↓ + X  찌르기      Esc  종료")
        }.font(.callout.weight(.medium)).fixedSize(horizontal:false,vertical:true)
        if !state.manualStatus.isEmpty {
            Text(verbatim:state.manualStatus).font(.callout).foregroundStyle(.secondary)
                .fixedSize(horizontal:false,vertical:true)
        }
        if !active {
            Button(state.canManual ? "조작 시작":"시작 가능 여부 다시 확인") {
                actions.begin(readyAtDisplay:state.canManual)
            }.buttonStyle(.borderedProminent).partnerMark("start")
        }
    }

    @ViewBuilder private func pins(_ state:PartnerInfo)->some View {
        Text("이번 실행 동안 이 캐릭터의 목표 한 개만 찜해요. 게임에서 구매하거나 선물하지 않아요.")
            .fixedSize(horizontal:false,vertical:true)
        if state.topics.isEmpty {
            Text("찜할 수 있는 목표가 없어요.").font(.callout).foregroundStyle(.secondary)
            link(.stories,"arrow.triangle.2.circlepath",from:.pins)
        } else {
            ForEach(state.topics,id:\.key) { topic in
                PartnerGoalButton(actions:actions,topic:topic,generation:state.generation,selected:state.pinned==topic.key)
            }
        }
    }

    @ViewBuilder private func stories(_ state:PartnerInfo)->some View {
        let offline=model.test || person.sample
        if offline {
            Label("오프라인  ·  실시간 조회 꺼짐",systemImage:"wifi.slash").font(.headline)
        }
        if !state.status.isEmpty {
            Text(verbatim:state.status).fontWeight(.medium).fixedSize(horizontal:false,vertical:true)
        }
        if let asOf=state.asOf {
            Text("한국 시각  "+asOf+" 기준").font(.callout).foregroundStyle(.secondary)
        }
        if offline {
            if state.asOf != nil {
                Text("이 캐릭터에 저장된 정보와 그림만 사용해요.").fixedSize(horizontal:false,vertical:true)
            }
        } else {
            Text("선택한 캐릭터의 기본 정보·장비·세트·6차 스킬·심볼·펫·HEXA·무릉·코디를 확인해요.")
                .fixedSize(horizontal:false,vertical:true)
            Text("본인 API 키로 9건을 조회하고 공개 아이콘을 최대 24장 불러와요. 모두 합쳐 최대 33회 요청해요.")
                .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
            if state.busy {
                HStack {
                    ProgressView().controlSize(.small)
                    Button("조회 취소") {actions.stories(cancel:true)}.partnerMark("cancel-stories")
                }
            } else {
                Button(state.asOf==nil ? "게임 정보 불러오기":"게임 정보 갱신") {actions.stories(cancel:false)}
                    .buttonStyle(.borderedProminent).disabled(!state.canRefresh).partnerMark("refresh-stories")
            }
        }
        Text("Data based on NEXON Open API").font(.caption).foregroundStyle(.secondary)
    }
}

// A bordered SwiftUI button may rasterize its label at a fractional
// scale. Draw the source once in its own backing-aligned, click-through
// view so small equipment details keep their original colors.
private struct PartnerTile:NSViewRepresentable {
    let image:CGImage
    final class Tile:NSView {
        var picture:CGImage?
        override func hitTest(_ point:NSPoint)->NSView? {nil}
        override func draw(_ dirtyRect:NSRect) {
            guard let picture,let context=NSGraphicsContext.current?.cgContext else{return}
            let w=CGFloat(picture.width),h=CGFloat(picture.height)
            let scale=min(1,bounds.width/w,bounds.height/h)
            let target=CGRect(x:bounds.midX-w*scale/2,y:bounds.midY-h*scale/2,width:w*scale,height:h*scale)
            let aligned=backingAlignedRect(target,options:.alignAllEdgesNearest).intersection(bounds)
            context.saveGState()
            defer {context.restoreGState()}
            context.interpolationQuality = .none
            context.setShouldAntialias(false)
            context.draw(picture,in:aligned)
        }
    }
    func makeNSView(context:Context)->Tile {Tile()}
    func updateNSView(_ view:Tile,context:Context) {
        if view.picture !== image {view.picture=image;view.needsDisplay=true}
    }
}

private struct PartnerGoalButton:View {
    let actions:PartnerControls
    let topic:PartnerInfo.Topic
    let generation:Int
    let selected:Bool
    @State private var picture:(generation:Int,image:CGImage)?
    var body:some View {
        Button {actions.pin(selected ? nil:topic.key,generation:generation)} label:{
            HStack(spacing:7) {
                Image(systemName:selected ? "heart.fill":"heart")
                if let picture,picture.generation==generation {
                    PartnerTile(image:picture.image)
                        .frame(width:32,height:32).accessibilityHidden(true)
                        #if QA
                        .background(PartnerMarker(id:"pin-picture",key:topic.key))
                        #endif
                }
                Text(verbatim:topic.name).fixedSize(horizontal:false,vertical:true)
                    .multilineTextAlignment(.leading)
                Spacer(minLength:2)
                Text(selected ? "찜 해제":"찜").fixedSize()
            }.frame(minHeight:32).padding(.horizontal,4).contentShape(Rectangle())
        }.buttonStyle(.bordered)
            .accessibilityLabel(topic.name+(selected ? " 찜 해제":" 찜하기"))
            .accessibilityAddTraits(selected ? .isSelected:[])
            .partnerMark(selected ? "unpin":"pin")
            .onDisappear {picture=nil}
            .task(id:generation) { @MainActor in
                guard !Task.isCancelled else{return}
                picture=actions.pinPicture(topic,generation:generation).map{(generation,$0)}
                // Catalog expiry has its own Changed notification. A shorter
                // individual deadline needs just one cancellable wake-up.
                guard let until=topic.until else{return}
                let delay=(TimeInterval(until)+1)/1000-Date().timeIntervalSince1970
                if delay>0 {
                    do {try await Task.sleep(for:.seconds(delay))} catch {return}
                }
                guard !Task.isCancelled else{return}
                picture=nil
                actions.pinExpired(generation)
            }
    }
}

private struct PartnerOutfits:View {
    let actions:PartnerControls
    let state:PartnerInfo.Outfit
    @State private var choice:Date?
    private var enabled:Bool {state.available && !actions.person.sample && !actions.model.test && !state.busy}
    var body:some View {
        VStack(alignment:.leading,spacing:11) {
            Text(state.expired ? "기존 코디의 사용 기한이 지났어요." :
                actions.model.test || actions.person.sample ? "오프라인 코디" : "적용 중  ·  "+(state.date ?? "최신 코디"))
                .fontWeight(.semibold).fixedSize(horizontal:false,vertical:true)
            if let fetched=state.fetched {
                Text("가져온 시각  \(fetched)  (한국)").font(.callout).foregroundStyle(.secondary)
                    .fixedSize(horizontal:false,vertical:true)
            }
            if !state.status.isEmpty {
                Text(verbatim:state.status).fixedSize(horizontal:false,vertical:true)
            }
            if actions.person.sample || actions.model.test {
                Text("오프라인에서는 새 코디를 불러올 수 없어요.").fixedSize(horizontal:false,vertical:true)
            }
            if state.busy {
                HStack {
                    ProgressView().controlSize(.small)
                    Text(state.requestedDate ?? "최신 코디")
                    Button("취소") {actions.outfit(.cancel,revision:state.revision)}.partnerMark("cancel-outfit")
                }
            } else {
                HStack {
                    Button("최신 코디") {actions.outfit(.latest,revision:state.revision)}.partnerMark("latest")
                    Button("현재 코디 새로고침") {actions.outfit(.refresh,revision:state.revision)}.partnerMark("refresh-outfit")
                }.disabled(!enabled)
            }
            Divider()
            if let first=PartnerDate.read(state.first),let last=PartnerDate.read(state.last),first<=last {
                Text("한국 날짜  ·  \(state.first) ∼ \(state.last)").font(.callout)
                    .fixedSize(horizontal:false,vertical:true)
                let current=choice ?? state.date.flatMap(PartnerDate.read) ?? last
                let selected=min(last,max(first,current))
                HStack(spacing:8) {
                    DatePicker("코디 날짜",selection:Binding(get:{selected},set:{choice=$0}),
                               in:first...last,displayedComponents:.date)
                        .datePickerStyle(.field).labelsHidden()
                        .environment(\.locale,Locale(identifier:"ko_KR")).environment(\.timeZone,PartnerDate.korea)
                        .environment(\.calendar,PartnerDate.calendar)
                        .accessibilityLabel("코디 날짜, 한국 시각")
                    Button("이 날짜 적용") {actions.outfit(.day(choice ?? selected),revision:state.revision)}
                        .buttonStyle(.borderedProminent).partnerMark("day")
                }.disabled(!enabled)
            }
            Text("선택한 캐릭터의 기본 정보 1건과 산책 그림 7장을 확인한 뒤 다른 동작을 차례로 불러와요.")
                .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
            Text("Data based on NEXON Open API").font(.caption).foregroundStyle(.secondary)
        }
    }
}

extension View {
    func partnerMark(_ id:String)->some View {
        #if QA
        accessibilityIdentifier("partner-"+id).background(PartnerMarker(id:id))
        #else
        accessibilityIdentifier("partner-"+id)
        #endif
    }
}
#if QA
struct PartnerMarker:NSViewRepresentable {
    let id:String
    var key:String?
    final class Mark:NSView {
        var id=""
        var key:String?
        override func hitTest(_ point:NSPoint)->NSView? {nil}
    }
    func makeNSView(context:Context)->Mark {Mark()}
    func updateNSView(_ nsView:Mark,context:Context) {nsView.id=id;nsView.key=key}
    func sizeThatFits(_ proposal:ProposedViewSize,nsView:Mark,context:Context)->CGSize? {
        proposal.replacingUnspecifiedDimensions()
    }
}
#endif
