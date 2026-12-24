import SwiftUI
import AppKit

let teal=Color(red:0.04,green:0.51,blue:0.45)
let purple=Color(red:0.50,green:0.32,blue:0.73)
let levels=["0 끔","1","2","3","4","5 활발"]
struct ControlRoom:View {
    @ObservedObject var model:Studio
    static let version=Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? ""
    static let size=CGSize(width:806,height:552)
    let pages=["내 캐릭터","동작 보기","설정","캐릭터 연결"]
    let icons=["person.crop.square","play.rectangle","slider.horizontal.3","person.crop.circle.badge.plus"]
    var body:some View {
        HStack(spacing:0){
            VStack(alignment:.leading,spacing:5){
                Label("메이플 펫",systemImage:"leaf.fill").font(.system(size:17,weight:.bold)).padding(.horizontal,6).padding(.bottom,17)
                ForEach(0..<4,id:\.self){i in
                    Button{model.page=i} label:{
                        HStack(spacing:9){
                            Image(systemName:icons[i]).frame(width:19)
                            Text(pages[i]).fontWeight(model.page==i ? .semibold:.regular)
                            Spacer()
                        }.padding(.horizontal,10).frame(height:35).contentShape(Rectangle())
                    }.buttonStyle(.plain).background(RoundedRectangle(cornerRadius:8).fill(model.page==i ? teal.opacity(0.17):Color.clear))
                }
                Divider().padding(.vertical,12)
                Text("캐릭터").font(.caption).foregroundStyle(.secondary).padding(.leading,8)
                ForEach(Array(model.info.people.enumerated()),id:\.offset){i,p in
                    HStack(spacing:6){
                        Button{model.select(i)} label:{
                            HStack(spacing:7){
                                Circle().fill(p.lane==0 ? teal:purple).frame(width:9,height:9)
                                Text(p.name).lineLimit(1).truncationMode(.tail)
                                if p.waitingForGame {Image(systemName:"hourglass").accessibilityLabel("플레이 중 · 산책 대기")}
                                Spacer(minLength:0)
                            }.padding(.leading,9).frame(maxWidth:.infinity,minHeight:32).contentShape(Rectangle())
                        }.buttonStyle(.plain).help([p.name,p.world,p.waitingForGame ? "플레이 중 · 산책 대기":""].filter{!$0.isEmpty}.joined(separator:" · ")).accessibilityIdentifier("pet-\(i)")
                        Button{model.switchWalk(i)} label:{Image(systemName:p.walking ? "pause.fill":"play.fill").font(.system(size:11)).frame(width:24,height:32)}.buttonStyle(.plain)
                            .help(p.walking ? "산책 멈추기":"산책 시작").accessibilityLabel(p.name+(p.walking ? " 산책 멈추기":" 산책 시작"))
                    }.padding(.trailing,4).background(RoundedRectangle(cornerRadius:8).fill(i==model.focus ? Color.primary.opacity(0.075):Color.clear))
                }
                if model.info.people.count==2 {
                    let both=model.info.people.allSatisfy{$0.walking}
                    Button(both ? "모두 중지":"함께 산책"){model.all(!both)}.controlSize(.small).padding(.leading,8).padding(.top,7)
                }
                if let state=model.info.presence,state.active {
                    Button {model.page=3} label:{
                        Label("플레이 캐릭터 지정됨",systemImage:"gamecontroller")
                    }.controlSize(.small).padding(.leading,8).help(state.status)
                }
                Spacer()
                if !model.info.saved {Text("설정을 저장하지 못했어요.").foregroundStyle(.orange).font(.caption)}
                Button{model.onVisibility?(false)} label:{Label("트레이 모드",systemImage:"rectangle.dashed")}.buttonStyle(.plain).padding(7)
                UpdateControl(updater:model.updater,availableVersion:model.info.availableUpdate ?? "")
                Text(Self.version+"  ·  Apple Silicon").font(.caption2).foregroundStyle(.secondary).padding(.leading,7)
            }.padding(.horizontal,13).padding(.vertical,21).frame(width:188).background(.regularMaterial)
            Divider()
            VStack(alignment:.leading,spacing:12){
                HStack{
                    Text(pages[model.page]).font(.system(size:22,weight:.bold))
                    Spacer()
                    if model.page == 1 || model.page == 2 {
                        Text(model.pet.name).lineLimit(1).font(.headline).foregroundStyle(.secondary)
                    }
                }
                if !model.pet.problem.isEmpty || model.pet.failed>0 {
                    HStack{
                        Text(model.pet.problem.isEmpty ? "일부 동작을 받지 못했어요.":model.pet.problem).lineLimit(2).foregroundStyle(.orange)
                        Spacer()
                        Button("재시도"){model.engine.send(17,[Double(model.focus)])}
                    }.font(.caption)
                }
                switch model.page{
                case 0: Home(m:model).tint(teal)
                case 1: Gallery(m:model)
                case 2: ScrollView{WalkControl(m:model).tint(teal).padding(.trailing,4)}
                default: Account(m:model,fields:model.fields)
                }
            }.padding(.horizontal,23).padding(.vertical,20).frame(maxWidth:.infinity,maxHeight:.infinity,alignment:.topLeading)
        }.frame(width:Self.size.width,height:Self.size.height).background(Color(nsColor:.windowBackgroundColor))
    }
}
struct WalkControl:View{
    @ObservedObject var m:Studio
    @ObservedObject private var rules=WindowRules.shared
    func line(_ name:String,_ values:[String],_ binding:Binding<Int>)->some View{
        HStack{
            Text(name).frame(width:81,alignment:.leading)
            Picker(name,selection:binding){ForEach(values.indices,id:\.self){i in Text(values[i]).tag(i)}}.pickerStyle(.segmented).labelsHidden()
        }
    }
    func percent(_ title:String,_ field:WritableKeyPath<Pet,Int>,_ range:ClosedRange<Int>,_ step:Int,_ suffix:String)->some View {
        let ticket=m.pet.ticket
        return HStack{
            Text(title).frame(width:81,alignment:.leading)
            Slider(value:Binding(get:{Double(m.pet[keyPath:field])},set:{v in
                m.edit(ticket:ticket){$0[keyPath:field]=Int(v.rounded())}
            }),in:Double(range.lowerBound)...Double(range.upperBound),step:Double(step))
                .id(ticket).accessibilityLabel(title)
            Text("\(m.pet[keyPath:field])"+suffix).monospacedDigit().frame(width:69,alignment:.trailing)
        }
    }
    var body:some View{
        VStack(alignment:.leading,spacing:6){
            Text("이 캐릭터").font(.headline).padding(.bottom,3)
            line("성격",["활발","조용","느긋"],m.field(\.trait))
            line("걷기",levels,m.field(\.walk))
            line("점프",levels,m.field(\.jump)).help("바닥과 창 사이에서 뛰는 빈도")
            line("밧줄·사다리",levels,m.field(\.climb))
            line("생활 행동",levels,m.field(\.life))
            percent("이동 속도",\.speed,75...125,5,"%")
            percent("크기",\.size,50...150,5,"%")
            Toggle("높은 창으로 점프",isOn:m.field(\.high)).padding(.vertical,3)
            if m.info.people.count==2 {
                Divider().padding(.vertical,4)
                Text("두 캐릭터").font(.headline)
                line("관계",["친함","라이벌","어색함"],Binding(get:{m.info.bond},set:{v in m.info.bond=v;m.edit{_ in }}))
                line("인식 거리",["바로 옆","가까이","조금 멀리"],Binding(get:{m.info.range},set:{v in m.info.range=v;m.edit{_ in }}))
            }
            Divider().padding(.vertical,4)
            HStack {
                Text("앱 전체").font(.headline)
                Spacer()
                Button("창 블랙리스트…"){rules.open()}
                    .tint(nil as Color?)
                    .accessibilityIdentifier("window-exclusions")
                    .sheet(isPresented:$rules.presented){WindowRuleSheet(rules:rules).tint(teal)}
            }
            let rates=[4,6,8,10,12]
            line("모션 속도",rates.map{"\($0) FPS"},Binding(get:{rates.firstIndex(of:m.pet.fps) ?? 2},set:{i in
                if rates.indices.contains(i){m.motionSpeed(rates[i])}
            }))
            HStack(spacing:20){
                Toggle("클릭과 드래그",isOn:Binding(get:{m.info.drag},set:{v in
                    m.engine.send(14,[v ? 1:0]);m.refresh()
                })).help("끄면 캐릭터 위의 마우스 입력을 아래 창으로 보냅니다")
                Toggle("트레이 이동 알림",isOn:Binding(get:{m.info.trayNotice},set:{v in
                    m.engine.send(24,[v ? 1:0]);m.refresh()
                }))
            }.padding(.vertical,3)
            Spacer(minLength:0)
        }
    }
}
struct Gallery:View{
    @ObservedObject var m:Studio
    var body:some View {
        HStack(spacing:18){
            ScrollViewReader{proxy in
                ScrollView{
                    LazyVStack(alignment:.leading,spacing:1){
                        ForEach(m.info.motions.indices,id:\.self){i in
                            Button{m.engine.send(18,[Double(i)])} label:{
                                HStack{Text(String(format:"%02d",i)).foregroundStyle(.secondary).font(.caption.monospacedDigit());Text(m.info.motions[i]).lineLimit(1);Spacer()}.frame(height:26).padding(.horizontal,5).contentShape(Rectangle())
                            }.buttonStyle(.plain).id(i).background(RoundedRectangle(cornerRadius:5).fill(i==m.motion ? teal.opacity(0.17):.clear))
                        }
                    }
                }.frame(width:183).onChange(of:m.motion){_,v in if m.playing {proxy.scrollTo(v,anchor:.center)}}
            }
            VStack(spacing:13){
                ZStack {
                    RoundedRectangle(cornerRadius:18).fill(LinearGradient(colors:[teal.opacity(0.13),purple.opacity(0.10)],startPoint:.topLeading,endPoint:.bottomTrailing))
                    if let img=m.texture {Image(decorative:img,scale:1).interpolation(.none).scaleEffect(m.previewFactor).frame(width:256,height:224)}
                    else if m.pet.loading{ProgressView()}else{Text("그림 없음")}
                }.frame(maxWidth:.infinity).frame(height:244).clipped()
                Text(m.info.motions[m.motion]).font(.headline)
                HStack{
                    ForEach(0..<m.info.counts[m.motion],id:\.self){i in
                        Button("\(i+1)"){m.engine.send(18,[-2,Double(i)])}.foregroundStyle(m.index==i ? teal:.primary)
                    }
                }
                HStack(spacing:24){
                    Button{m.engine.send(18,[Double((m.motion+41)%42)])}label:{Image(systemName:"backward.end.fill")}.help("이전 동작")
                    Button{m.engine.send(18,[-1])}label:{Image(systemName:m.playing ? "pause.circle.fill":"play.circle.fill").font(.title)}.keyboardShortcut(.space,modifiers:[])
                    Button{m.engine.send(18,[Double((m.motion+1)%42)])}label:{Image(systemName:"forward.end.fill")}.help("다음 동작")
                }.buttonStyle(.plain)
                Text("동작 42종   ·   그림 \(m.pet.loaded)/113장").font(.caption).foregroundStyle(.secondary)
            }.frame(width:274)
        }.frame(maxHeight:.infinity).onMoveCommand{direction in
            switch direction{
            case .left,.up:m.engine.send(18,[Double((m.motion+41)%42)])
            case .right,.down:m.engine.send(18,[Double((m.motion+1)%42)])
            default:break
            }
        }
    }
}
final class AccessFields:ObservableObject {
    @Published var key=""
    @Published var remember:Bool
    init(remember:Bool) {self.remember=remember}
}
struct Account:View{
    @ObservedObject var m:Studio
    @ObservedObject var fields:AccessFields

    var body:some View{
        VStack(alignment:.leading,spacing:9){
            HStack{Text("오프라인 샘플").font(.headline);Spacer();Button("한 명"){m.samples(1)};Button("두 명"){m.samples(2)}}
            Divider()
            ScrollView {
                VStack(alignment:.leading,spacing:9){
                    Text("NEXON Open API").font(.headline)
                    HStack{
                        SecureField("본인 계정의 API 키",text:$fields.key).textFieldStyle(.roundedBorder)
                        Button("파일 열기"){m.keyFile()}.disabled(m.test || m.info.busy)
                        Button("목록 조회"){m.roster(fields.key,fields.remember);fields.key=""}.disabled(m.test || fields.key.isEmpty || m.info.busy)
                    }
                    HStack{
                        Toggle("키체인에 저장하고 자동 연결",isOn:Binding(get:{fields.remember},set:m.setRemember))
                            .disabled(m.info.busy)
                        Spacer()
                        Button("저장한 키로 조회"){
                            m.stored()
                        }.disabled(m.test || m.info.busy)
                        Button(m.reconnect ? "자동 연결 끄기":"자동 연결 켜기"){m.automatic(!m.reconnect)}.disabled(m.test)
                        Button("키 삭제"){m.forgetKey()}.disabled(m.test)
                    }.controlSize(.small)
                    if m.info.busy {HStack{ProgressView().controlSize(.small);Text("목록 조회 중");Button("취소"){m.cancel()}}}
                    if !m.keyNote.isEmpty {Text(m.keyNote).font(.caption)}
                    if !m.info.message.isEmpty {Text(m.info.message).foregroundStyle(.orange)}
                    if !m.info.names.isEmpty {
                        if let state=m.info.presence,state.available {
                            GameWalkControls(m:m,state:state)
                        } else {
                            Text("산책을 시작한 뒤 이 화면에서 플레이 중인 캐릭터를 제외할 수 있어요.").font(.caption).foregroundStyle(.secondary)
                        }
                        Divider()
                        HStack{
                            Text("산책할 캐릭터").font(.headline)
                            Text("선택 \(m.choices.count) / 2").font(.caption).foregroundStyle(.secondary)
                        }
                        ForEach(m.info.names.indices,id:\.self){i in
                            Toggle(m.info.names[i],isOn:Binding(get:{m.choices.contains(i)},set:{v in if v{m.choices.insert(i)}else{m.choices.remove(i)}})).disabled(!m.choices.contains(i) && m.choices.count>=2)
                        }
                    }
                }.frame(maxWidth:.infinity,alignment:.leading).padding(.trailing,10)
            }
            if !m.info.names.isEmpty {
                HStack {
                    Button(m.keepingGameSelection ? "내 캐릭터로 돌아가기":"선택한 캐릭터로 산책"){m.useRoster()}
                        .buttonStyle(.borderedProminent).disabled(m.choices.isEmpty)
                    if m.info.presence?.active==true && !m.keepingGameSelection {
                        Text("선택을 바꾸면 플레이 중인 캐릭터 제외를 해제해요.").font(.caption).foregroundStyle(.secondary)
                    }
                }
            }
            Text("Data based on NEXON Open API").font(.caption).foregroundStyle(.secondary)
        }.onDisappear{m.cancel()}
    }
}
