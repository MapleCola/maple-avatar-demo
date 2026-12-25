import SwiftUI

extension Pet {
    var walkTint:Color {
        switch lane {
        case 0:return teal
        case 1:return purple
        case 2:return Color(nsColor:.systemBlue)
        case 3:return Color(nsColor:.systemOrange)
        case 4:return Color(nsColor:.systemGreen)
        default:return Color(nsColor:.systemPink)
        }
    }

    var walkName:String {
        [name,world].filter{!$0.isEmpty}.joined(separator:" · ")
    }
    var walkCommand:String {
        if waitingForGame {return "산책 대기 취소"}
        return walking ? "산책 멈추기":"산책 시작"
    }
}

struct CharacterSidebar:View {
    @ObservedObject var model:Studio
    let pages,icons:[String]
    private var compact:Bool {model.info.people.count>2}
    private var rowHeight:CGFloat {compact ? 28:32}

    var body:some View {
        ScrollViewReader { proxy in
            ScrollView {
                content
                    .padding(.horizontal,13)
                    .padding(.vertical,compact ? 14:21)
                    .frame(minHeight:ControlRoom.size.height,alignment:.topLeading)
            }
            .scrollBounceBehavior(.basedOnSize)
            .onChange(of:model.info.people.first(where:{$0.current})?.ticket) { _,ticket in
                if compact,model.page != 2,let ticket {proxy.scrollTo(ticket)}
            }
        }.frame(width:188).background(.regularMaterial)
    }

    private var content:some View {
        VStack(alignment:.leading,spacing:compact ? 3:5){
            Label("메이플 파트너",systemImage:"leaf.fill")
                .font(.system(size:17,weight:.bold)).padding(.horizontal,6).padding(.bottom,compact ? 5:17)
            ForEach(pages.indices,id:\.self){i in
                Button{model.page=i} label:{
                    HStack(spacing:9){
                        Image(systemName:icons[i]).frame(width:19)
                        Text(pages[i]).fontWeight(model.page==i ? .semibold:.regular)
                        Spacer()
                    }.padding(.horizontal,10).frame(height:compact ? 31:35).contentShape(Rectangle())
                }.buttonStyle(.plain).background(RoundedRectangle(cornerRadius:8).fill(model.page==i ? teal.opacity(0.17):Color.clear))
                    .accessibilityAddTraits(model.page==i ? .isSelected:[])
                    .accessibilityIdentifier("page-\(i)")
            }
            Divider().padding(.vertical,compact ? 5:12)
            HStack {
                Text(compact ? "캐릭터 \(model.info.people.count)명":"캐릭터")
                    .font(.caption).foregroundStyle(.secondary).padding(.leading,8)
                if compact {Spacer(minLength:4);groupAction}
            }
            ForEach(Array(model.info.people.enumerated()),id:\.element.ticket){i,p in
                row(i,p).id(p.ticket)
            }
            if model.info.people.count==2 {groupAction.padding(.leading,8).padding(.top,7)}
            if let state=model.info.presence,state.active {
                Button {model.page=3} label:{
                    Label("플레이 캐릭터 지정됨",systemImage:"gamecontroller")
                }.controlSize(.small).padding(.leading,8).help(state.status)
            }
            Spacer(minLength:0)
            if !model.info.saved {Text("설정을 저장하지 못했어요.").foregroundStyle(.orange).font(.caption)}
            Button{model.onVisibility?(false)} label:{
                Label("트레이 모드",systemImage:"rectangle.dashed")
            }.buttonStyle(.plain).padding(7)
            UpdateControl(updater:model.updater,availableVersion:model.info.availableUpdate ?? "")
            Text(ControlRoom.version+"  ·  Apple Silicon").font(.caption2).foregroundStyle(.secondary).padding(.leading,7)
        }
    }

    private var groupAction:some View {
        let all=model.info.people.allSatisfy{$0.walking}
        return Button(all ? "모두 중지":"함께 산책"){model.all(!all)}
            .controlSize(.small).accessibilityIdentifier("walk-all")
    }

    private func row(_ i:Int,_ p:Pet)->some View {
        let detail=[p.walkName,p.waitingForGame ? "플레이 중 · 산책 대기":""].filter{!$0.isEmpty}.joined(separator:" · ")
        let duplicate = !p.world.isEmpty && model.info.people.contains{$0.name==p.name && $0.ticket != p.ticket}
        return HStack(spacing:6) {
            Button{model.select(i,ticket:p.ticket)} label:{
                HStack(spacing:compact ? 5:7) {
                    if compact {
                        Text("\(i+1)").font(.caption.monospacedDigit().weight(.semibold))
                            .frame(width:17,height:17)
                            .background(p.walkTint.opacity(0.22),in:Circle()).accessibilityHidden(true)
                    } else {Circle().fill(p.walkTint).frame(width:9,height:9)}
                    VStack(alignment:.leading,spacing:0){
                        Text(p.name).lineLimit(1).truncationMode(.middle)
                        if duplicate {Text(p.world).font(.caption2).lineLimit(1).foregroundStyle(.secondary)}
                    }
                    if p.waitingForGame {Image(systemName:"hourglass").accessibilityLabel("플레이 중 · 산책 대기")}
                    Spacer(minLength:0)
                }.padding(.leading,compact ? 5:9).frame(maxWidth:.infinity,minHeight:rowHeight).contentShape(Rectangle())
            }.buttonStyle(.plain)
                .help(detail+"  (⌘\(i+1))")
                .accessibilityLabel(detail).accessibilityAddTraits(model.page != 2 && model.focus==i ? .isSelected:[])
                .accessibilityIdentifier("pet-\(i)")
            Button{model.switchWalk(i,ticket:p.ticket)} label:{
                Image(systemName:p.walking ? "pause.fill":"play.fill")
                    .font(.system(size:11)).frame(width:24,height:rowHeight)
            }.buttonStyle(.plain)
                .help(p.walkCommand)
                .accessibilityLabel(p.walkName+" "+p.walkCommand)
                .accessibilityIdentifier("walk-\(i)")
        }.padding(.trailing,4)
            .background(RoundedRectangle(cornerRadius:8).fill(model.page != 2 && i==model.focus ? Color.primary.opacity(0.075):Color.clear))
    }
}
