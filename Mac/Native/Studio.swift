import SwiftUI
import AppKit

let teal=Color(red:0.04,green:0.51,blue:0.45)
let purple=Color(red:0.50,green:0.32,blue:0.73)
#if QA
let levels=["0 끔","1","2","3","4","5 활발"]
#endif
struct ControlRoom:View {
    @ObservedObject var model:Studio
    // The compatibility bundle has an older installer's version number.
    static let bundleVersion=Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? ""
    static let version=Bundle.main.infoDictionary?["MaplePartnerVersion"] as? String ?? bundleVersion
    static let size=CGSize(width:806,height:552)
    let pages=["내 캐릭터","동작 보기","설정","캐릭터 연결"]
    let icons=["person.crop.square","play.rectangle","slider.horizontal.3","person.crop.circle.badge.plus"]
    var body:some View {
        HStack(spacing:0){
            CharacterSidebar(model:model,pages:pages,icons:icons)
            Divider()
            VStack(alignment:.leading,spacing:12){
                HStack{
                    Text(pages[model.page]).font(.system(size:22,weight:.bold))
                    Spacer()
                    if model.page == 1 && !model.info.people.isEmpty {
                        Text(model.pet.walkName).lineLimit(1).truncationMode(.middle)
                            .font(.headline).foregroundStyle(.secondary).help(model.pet.walkName)
                    }
                }
                if model.page != 2, !model.info.people.isEmpty, !model.pet.problem.isEmpty || model.pet.failed>0 {
                    HStack{
                        Text(model.pet.problem.isEmpty ? "일부 동작을 받지 못했어요.":model.pet.problem).lineLimit(2).foregroundStyle(.orange)
                        Spacer()
                        let ticket=model.pet.ticket
                        Button("재시도"){
                            if model.pet.ticket==ticket {
                                model.engine.send(17,[Double(model.focus),Double(ticket)])
                            }
                        }
                    }.font(.caption)
                }
                switch model.page {
                case 0 where model.info.people.isEmpty, 1 where model.info.people.isEmpty:
                    Button("캐릭터 연결"){model.page=3}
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
    private func line(_ name:String,_ values:[String],_ binding:Binding<Int>)->some View{
        HStack{
            Text(name).frame(width:86,alignment:.leading)
            Picker(name,selection:binding){
                ForEach(values.indices,id:\.self){i in Text(values[i]).tag(i)}
            }.pickerStyle(.segmented).labelsHidden().accessibilityLabel(name)
        }
    }
    private func percent(_ title:String,_ field:KeyPath<Snapshot,Int>,_ range:ClosedRange<Int>,
                         _ set:@escaping (Int)->Void)->some View {
        HStack{
            Text(title).frame(width:86,alignment:.leading)
            Slider(value:Binding(get:{Double(m.info[keyPath:field])},set:{v in
                set(Int(v.rounded()))
            }),in:Double(range.lowerBound)...Double(range.upperBound),step:5)
                .accessibilityLabel(title)
                .accessibilityValue("\(m.info[keyPath:field])%")
            Text("\(m.info[keyPath:field])%").monospacedDigit().frame(width:58,alignment:.trailing)
        }
    }
    var body:some View{
        VStack(alignment:.leading,spacing:10){
            Text("모든 캐릭터").font(.headline).accessibilityAddTraits(.isHeader)
            percent("이동 속도",\.speedPercent,75...125){m.adjustWalk(speed:$0)}
            percent("캐릭터 크기",\.sizePercent,50...150){m.adjustWalk(size:$0)}
            line("감정 표시",["기기 이모지","캐릭터 얼굴"],Binding(get:{m.info.useFaceEmotes ? 1:0},
                set:{m.adjustWalk(faces:$0==1)}))
            let rates=[4,6,8,10,12]
            line("모션 속도",rates.map{"\($0) FPS"},Binding(get:{rates.firstIndex(of:m.info.motionFps) ?? 2},set:{i in
                if rates.indices.contains(i){m.motionSpeed(rates[i])}
            }))
            Divider().padding(.vertical,3)
            HomeLocation(day:m.day) {
                percent("집 크기",\.homePercent,65...180){m.adjustWalk(home:$0)}
            }
            Divider().padding(.vertical,3)
            HStack {
                Text("앱 전체").font(.headline).accessibilityAddTraits(.isHeader)
                Spacer()
                Button("창 블랙리스트…"){rules.open()}
                    .tint(nil as Color?)
                    .accessibilityIdentifier("window-exclusions")
                    .sheet(isPresented:$rules.presented){WindowRuleSheet(rules:rules).tint(teal)}
            }
            HStack(spacing:20){
                Toggle("클릭과 드래그",isOn:Binding(get:{m.info.drag},set:{v in
                    m.engine.send(14,[v ? 1:0]);m.refresh()
                })).help("끄면 캐릭터를 클릭해도 아래 창으로 전달돼요. 활동 메뉴를 열려면 다시 켜세요.")
                Toggle("트레이 이동 알림",isOn:Binding(get:{m.info.trayNotice},set:{v in
                    m.engine.send(24,[v ? 1:0]);m.refresh()
                }))
            }.padding(.vertical,3)
            HStack(spacing:12) {
                Toggle("자동 업데이트",isOn:Binding(get:{m.info.autoUpdate},set:m.setAutoUpdate))
                    .toggleStyle(.checkbox)
                    .accessibilityIdentifier("automatic-update")
                Text("켜면 다음 실행부터 새 버전이 있을 때 설치하고 다시 시작해요.")
                    .font(.caption).foregroundStyle(.secondary)
                    .fixedSize(horizontal:false,vertical:true)
            }
        }
    }
}
private struct HomeLocation<SizeControl:View>:View {
    @ObservedObject var day:DayController
    @ViewBuilder var sizeControl:()->SizeControl
    var body:some View {
        VStack(alignment:.leading,spacing:10) {
            HStack {
                Text("단풍나무 쉼터").font(.headline).accessibilityAddTraits(.isHeader)
                Spacer()
                Toggle("집 표시",isOn:Binding(get:{day.homeVisible},set:{day.setHomeVisible($0)}))
                    .accessibilityIdentifier("home-visible")
                    .help("집을 숨겨도 휴식 중에는 각자 바깥에서 쉬어요.")
            }
            sizeControl()
            HStack {
                Text("집 위치").frame(width:86,alignment:.leading)
                Picker("집 위치",selection:Binding(get:{day.homeMoved ? 0:day.homeSide},set:{side in
                    if side != 0 {day.setHome(side:side,visible:true)}
                })) {
                    Text("왼쪽").tag(-1)
                    if day.homeMoved {Text("자유 위치").tag(0).disabled(true)}
                    Text("오른쪽").tag(1)
                }.labelsHidden().pickerStyle(.segmented).accessibilityIdentifier("home-location")
            }
            Text("집 위치와 표시는 이번 실행에만 적용돼요.")
                .font(.caption).foregroundStyle(.secondary).padding(.leading,94)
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
                        ForEach(m.galleryIDs,id:\.self){i in
                            Button{m.chooseMotion(i)} label:{
                                HStack{Text(String(format:"A%02d",i)).foregroundStyle(.secondary).font(.caption.monospacedDigit());Text(m.info.motions[i]).lineLimit(1);Spacer()}.frame(height:26).padding(.horizontal,5).contentShape(Rectangle())
                            }.buttonStyle(.plain).id(i).background(RoundedRectangle(cornerRadius:5).fill(i==m.motion ? teal.opacity(0.17):.clear))
                            .accessibilityAddTraits(i==m.motion ? .isSelected:[])
                        }
                    }
                }.frame(width:183).onChange(of:m.motion,initial:true){_,v in proxy.scrollTo(v)}
            }
            VStack(spacing:13){
                ZStack {
                    RoundedRectangle(cornerRadius:18).fill(LinearGradient(colors:[teal.opacity(0.13),purple.opacity(0.10)],startPoint:.topLeading,endPoint:.bottomTrailing))
                    if let img=m.texture {Image(decorative:img,scale:1).interpolation(.none).scaleEffect(m.previewFactor).frame(width:256,height:224)}
                    else if m.pet.loading{ProgressView()}else{Text("그림 없음")}
                }.frame(maxWidth:.infinity).frame(height:244).clipped()
                HStack(spacing:9){
                    Text(String(format:"A%02d.%d",m.motion,m.index)).font(.caption.monospacedDigit()).foregroundStyle(.secondary)
                    Text(m.info.motions[m.motion]).font(.headline)
                }.lineLimit(1)
                HStack{
                    ForEach(0..<m.info.counts[m.motion],id:\.self){i in
                        Button("\(i+1)"){m.engine.send(18,[-2,Double(i)])}.foregroundStyle(m.index==i ? teal:.primary)
                    }
                }
                HStack(spacing:24){
                    Button{m.moveMotion(.left)}label:{Image(systemName:"backward.end.fill")}.help("이전 동작")
                    Button{m.engine.send(18,[-1])}label:{Image(systemName:m.playing ? "pause.circle.fill":"play.circle.fill").font(.title)}.keyboardShortcut(.space,modifiers:[])
                    Button{m.moveMotion(.right)}label:{Image(systemName:"forward.end.fill")}.help("다음 동작")
                }.buttonStyle(.plain)
                Text("선택 \(m.galleryIDs.count)종 \(m.gallerySlots)칸   ·   원본 \(m.pet.loaded)/\(m.originalSlots)칸")
                    .font(.caption).monospacedDigit().foregroundStyle(.secondary)
            }.frame(width:274)
        }.frame(maxHeight:.infinity).onMoveCommand {direction in m.moveMotion(direction)}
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
            HStack(spacing:6){
                Text("오프라인 샘플").font(.headline)
                Spacer(minLength:4)
                ForEach(1...WalkPacket.maxPets,id:\.self){n in
                    Button("\(n)명"){m.samples(n)}
                        .help("샘플 로봇 \(n)명으로 산책")
                        .accessibilityIdentifier("sample-\(n)")
                }
            }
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
                        HStack {
                            Text("산책할 캐릭터").font(.headline)
                            Text("레벨 순으로 최대 10명 표시").font(.caption).foregroundStyle(.secondary)
                        }
                        ForEach(Array(m.info.names.prefix(m.rosterIndices.count).enumerated()),id:\.offset){i,label in
                            let full = !m.choices.contains(i) && m.choices.count>=WalkPacket.maxPets
                            Toggle(label,isOn:Binding(get:{m.choices.contains(i)},set:{m.choose(i,$0)}))
                                .disabled(full || m.info.busy)
                                .fixedSize(horizontal:false,vertical:true)
                                .help(full ? "다른 캐릭터를 선택하려면 먼저 한 명을 해제해 주세요.":label)
                                .accessibilityIdentifier("roster-\(i)")
                        }
                    }
                }.frame(maxWidth:.infinity,alignment:.leading).padding(.trailing,10)
            }
            if !m.info.names.isEmpty {
                VStack(alignment:.leading,spacing:5) {
                    HStack {
                        Button(m.keepingGameSelection ? "내 캐릭터로 돌아가기":"선택한 캐릭터로 산책"){m.useRoster()}
                            .buttonStyle(.borderedProminent).disabled(!m.canUseRoster)
                            .accessibilityIdentifier("walk-roster")
                        Text("선택 \(m.choices.count) / \(WalkPacket.maxPets)")
                            .font(.callout.monospacedDigit()).accessibilityIdentifier("roster-count")
                        if m.choices.count==WalkPacket.maxPets {
                            Text("바꾸려면 먼저 한 명을 해제해 주세요.").font(.caption).foregroundStyle(.secondary)
                        }
                    }
                    if m.info.presence?.active==true && !m.keepingGameSelection {
                        Text("선택을 바꾸면 플레이 중인 캐릭터 제외를 해제해요.").font(.caption).foregroundStyle(.secondary)
                    }
                }
            }
            Text("Data based on NEXON Open API").font(.caption).foregroundStyle(.secondary)
        }.onDisappear{m.cancel()}
    }
}
