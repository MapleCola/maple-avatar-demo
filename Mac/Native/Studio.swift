import SwiftUI
import AppKit

private let teal=Color(red:0.04,green:0.51,blue:0.45)
private let purple=Color(red:0.50,green:0.32,blue:0.73)
let levels=["안 함","낮음","보통","높음","자동"]
struct ControlRoom:View {
    @ObservedObject var model:Studio
    let pages=["산책 설정","동작 보기","숙제 표시","캐릭터 연결"]
    let icons=["figure.walk","play.rectangle","checklist","person.crop.circle.badge.plus"]
    var body:some View {
        HStack(spacing:0){
            VStack(alignment:.leading,spacing:5){
                Label("아바타 산책",systemImage:"leaf.fill").font(.system(size:17,weight:.bold)).padding(.horizontal,6).padding(.bottom,17)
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
                                Spacer(minLength:0)
                            }.contentShape(Rectangle()).padding(.leading,9)
                        }.buttonStyle(.plain).help(p.name)
                        Button{model.switchWalk(i)} label:{Image(systemName:p.walking ? "pause.fill":"play.fill").font(.system(size:11)).frame(width:24,height:32)}.buttonStyle(.plain)
                            .help(p.walking ? "산책 멈추기":"산책 시작").accessibilityLabel(p.name+(p.walking ? " 산책 멈추기":" 산책 시작"))
                    }.padding(.trailing,4).background(RoundedRectangle(cornerRadius:8).fill(i==model.focus ? Color.primary.opacity(0.075):Color.clear))
                }
                if model.info.people.count==2 {
                    let both=model.info.people.allSatisfy{$0.walking}
                    Button(both ? "모두 중지":"함께 산책"){model.all(!both)}.controlSize(.small).padding(.leading,8).padding(.top,7)
                }
                Spacer()
                if !model.info.saved {Text("설정을 저장하지 못했어요.").foregroundStyle(.orange).font(.caption)}
                Button{model.onVisibility?(false)} label:{Label("창 숨기고 산책",systemImage:"rectangle.dashed")}.buttonStyle(.plain).padding(7)
                Text("1.17.0  ·  Apple Silicon").font(.caption2).foregroundStyle(.secondary).padding(.leading,7)
            }.padding(.horizontal,13).padding(.vertical,21).frame(width:181).background(.regularMaterial)
            Divider()
            VStack(alignment:.leading,spacing:12){
                HStack{
                    Text(pages[model.page]).font(.system(size:22,weight:.bold))
                    Spacer()
                    if model.page != 3 {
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
                case 0: WalkControl(m:model)
                case 1: Gallery(m:model)
                case 2: Tasks(m:model)
                default: Account(m:model,fields:model.fields)
                }
            }.padding(.horizontal,23).padding(.vertical,20).frame(maxWidth:.infinity,maxHeight:.infinity,alignment:.topLeading)
        }.tint(teal).frame(width:734,height:538)
    }
}
struct WalkControl:View{
    @ObservedObject var m:Studio
    func line(_ name:String,_ values:[String],_ binding:Binding<Int>)->some View{
        HStack{
            Text(name).frame(width:81,alignment:.leading)
            Picker(name,selection:binding){ForEach(values.indices,id:\.self){i in Text(values[i]).tag(i)}}.pickerStyle(.segmented).labelsHidden()
        }
    }
    func percent(_ title:String,_ field:WritableKeyPath<Pet,Int>,_ range:ClosedRange<Int>,_ step:Int,_ suffix:String)->some View {
        HStack{
            Text(title).frame(width:81,alignment:.leading)
            Slider(value:Binding(get:{Double(m.pet[keyPath:field])},set:{v in m.edit{$0[keyPath:field]=Int(v.rounded())}}),in:Double(range.lowerBound)...Double(range.upperBound),step:Double(step)).accessibilityLabel(title)
            Text("\(m.pet[keyPath:field])"+suffix).monospacedDigit().frame(width:69,alignment:.trailing)
        }
    }
    var body:some View{
        VStack(alignment:.leading,spacing:9){
            line("성격",["활발","조용","느긋"],m.field(\.trait))
            line("걷기",levels,m.field(\.walk))
            line("점프·등반",levels,m.field(\.jump))
            VStack(alignment:.leading,spacing:5) {
                line("생활 행동",levels,m.field(\.life))
                    .help("앉기, 두리번거리기, 꼼지락거리기 같은 몸짓의 빈도입니다. 인사와 무입력 휴식은 유지됩니다.")
                Text(m.pet.life==0 ? "혼자 하는 몸짓만 쉬어요. 인사와 무입력 휴식은 유지돼요." :
                         "걷기와 점프·등반을 꺼도 제자리에서 앉거나 꼼지락거려요.")
                    .font(.caption).foregroundStyle(.secondary).padding(.leading,89)
            }
            percent("이동 속도",\.speed,75...125,5,"%")
            percent("크기",\.size,50...150,5,"%")
            HStack(spacing:24) {
                Toggle("높은 창으로 점프",isOn:m.field(\.high))
                Toggle("바로 드래그",isOn:Binding(get:{m.info.drag},set:{v in m.engine.send(14,[v ? 1:0]);m.refresh()}))
            }.padding(.vertical,3)
            Divider()
            VStack(alignment:.leading,spacing:5) {
                let rates=[4,6,8,10,12]
                let names=["매우 느리게","느리게","보통 · 기본","빠르게","매우 빠르게"]
                let band=["3∼5","4.5∼7.5","6∼10","7.5∼12.5","9∼15"]
                let index=rates.firstIndex(of:m.pet.fps) ?? 2
                line("모션 속도",rates.map{"\($0) FPS"},Binding(get:{index},set:{i in
                    if rates.indices.contains(i){m.motionSpeed(rates[i])}
                }))
                .help("모든 캐릭터의 모션과 표정에 적용돼요. 이동 속도와 행동 빈도는 유지돼요.")
                Text("전체 적용  ·  \(names[index])  ·  호기심과 피로에 따라 걸을 때 \(band[index]) FPS")
                    .font(.caption).foregroundStyle(.secondary).padding(.leading,89).fixedSize(horizontal:false,vertical:true)
            }
            if m.info.people.count==2 {
                Text("둘이 만났을 때").font(.headline)
                line("관계",["친함","라이벌","어색함"],Binding(get:{m.info.bond},set:{v in m.info.bond=v;m.edit{_ in }}))
                line("인식 거리",["바로 옆","가까이","조금 멀리"],Binding(get:{m.info.range},set:{v in m.info.range=v;m.edit{_ in }}))
                Text("같은 발판에서 가까워지면 가끔 인사해요. 인사가 끝나면 30초 동안은 지나쳐요.").font(.caption).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
            }else{Text("두 명을 꺼내면 관계와 인식 거리를 고를 수 있어요.").foregroundStyle(.secondary)}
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
struct Tasks:View{
    @ObservedObject var m:Studio
    func bit(_ i:Int)->Binding<Bool>{Binding(get:{m.pet.badges & i != 0},set:{v in m.edit{p in p.badges=v ? p.badges | i:p.badges & ~i}})}
    var body:some View{
        VStack(alignment:.leading,spacing:21){
            Toggle("캐릭터 위에 진행도 표시",isOn:bit(1)).toggleStyle(.switch)
            Divider()
            HStack{Toggle("주간 보스",isOn:bit(2));Spacer();Text(m.pet.boss)}
            HStack{Toggle("몬스터파크",isOn:bit(4));Spacer();Text(m.pet.park)}
            HStack{Text(m.pet.status).foregroundStyle(.secondary);Spacer();Button("새로 고침"){m.engine.send(19,[Double(m.focus)])}.disabled(m.pet.badges&1==0)}
            if m.pet.sample {Text("샘플 로봇은 예시 값으로 표시해요.").foregroundStyle(.secondary)}
            Text("실제 캐릭터는 표시를 켜고 산책하거나 이 탭을 보는 동안에만 스케줄러를 조회해요. 확인하지 못한 항목은 완료 횟수와 구분해요.").font(.callout).foregroundStyle(.secondary)
            Spacer()
        }.padding(.top,10)
    }
}
final class AccessFields:ObservableObject {
    @Published var key=""
    @Published var remember=false
}
struct Account:View{
    @ObservedObject var m:Studio
    @ObservedObject var fields:AccessFields

    var body:some View{
        VStack(alignment:.leading,spacing:11){
            HStack{Text("오프라인 샘플").font(.headline);Spacer();Button("한 명"){m.samples(1)};Button("두 명"){m.samples(2)}}
            Divider()
            Text("NEXON Open API").font(.headline)
            HStack{
                SecureField("본인 계정의 API 키",text:$fields.key).textFieldStyle(.roundedBorder)
                Button("파일 열기"){m.keyFile()}.disabled(m.test || m.info.busy)
                Button("목록 조회"){m.roster(fields.key,fields.remember);fields.key=""}.disabled(m.test || fields.key.isEmpty || m.info.busy)
            }
            HStack{
                Toggle("키체인에 저장하고 자동 연결",isOn:$fields.remember)
                Spacer()
                Button("저장한 키로 조회"){
                    m.stored()
                }.disabled(m.test || m.info.busy)
                Button(m.reconnect ? "자동 연결 끄기":"자동 연결 켜기"){m.automatic(!m.reconnect)}.disabled(m.test)
                Button("키 삭제"){m.automatic(false);m.keyNote=SecureKey.forget() ? "키체인에서 삭제했어요.":"저장한 키가 없거나 삭제하지 못했어요."}.disabled(m.test)
            }.controlSize(.small)
            Text("목록에서 최대 두 명을 선택하세요. 키는 넥슨 API로만 보내고 캐릭터 그림은 메모리에서 사용해요.").font(.caption).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
            if m.info.busy {HStack{ProgressView().controlSize(.small);Text("목록 조회 중");Button("취소"){m.cancel()}}}
            if !m.keyNote.isEmpty {Text(m.keyNote).font(.caption)}
            if !m.info.message.isEmpty {Text(m.info.message).foregroundStyle(.orange)}
            if !m.info.names.isEmpty {
                ScrollView{
                    VStack(alignment:.leading,spacing:8){
                        ForEach(m.info.names.indices,id:\.self){i in
                            Toggle(m.info.names[i],isOn:Binding(get:{m.choices.contains(i)},set:{v in if v{m.choices.insert(i)}else{m.choices.remove(i)}})).disabled(!m.choices.contains(i) && m.choices.count>=2)
                        }
                    }.frame(maxWidth:.infinity,alignment:.leading)
                }
                Button("선택한 캐릭터로 산책"){m.useRoster()}.buttonStyle(.borderedProminent).disabled(m.choices.isEmpty)
            }
            Spacer()
            Text("Data based on NEXON Open API").font(.caption).foregroundStyle(.secondary)
        }.onDisappear{m.cancel()}
    }
}
