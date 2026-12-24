import SwiftUI
import AppKit

// Only the switches and explicitly chosen apps survive relaunch. Window
// numbers, geometry and the list of other apps never enter the settings file.
final class WindowRules:ObservableObject {
    static let shared=WindowRules()
    private struct Saved:Codable {
        var blockMaple=true
        // Older files omit this switch. Keep their game and app rules intact.
        var behindWithoutExit:Bool?
        var apps=[String:String]()
    }
    private var file:URL?
    private var unreadable=false
    @Published private var saved=Saved()
    @Published private(set) var windows=[Int:WindowChoice]()
    @Published private(set) var choices=[WindowChoice]()
    @Published private(set) var warning=""
    @Published var presented=false
    @Published var showList=false
    var blockMaple:Bool { saved.blockMaple }
    var behindWithoutExit:Bool { saved.behindWithoutExit ?? true }
    var apps:[String:String] { saved.apps }
    var count:Int { apps.count+windows.count }
    var persists:Bool { file != nil && warning.isEmpty }
    #if QA
    var fixture:[WindowChoice]?
    #endif

    func start(isolated:Bool) {
        load(isolated ? nil : URL.applicationSupportDirectory
            .appendingPathComponent("MapleAvatarMac/window-exclusions-v1.json"))
    }
    func load(_ location:URL?) {
        file=location
        defer { apply() }
        guard let url=file,FileManager.default.fileExists(atPath:url.path) else{return}
        do {
            guard let size=try url.resourceValues(forKeys:[.fileSizeKey]).fileSize,size<=2_000_000 else{throw CocoaError(.fileReadCorruptFile)}
            let data=try Data(contentsOf:url)
            let loaded=try JSONDecoder().decode(Saved.self,from:data)
            guard loaded.apps.allSatisfy({!$0.key.isEmpty && !$0.value.isEmpty}) else{throw CocoaError(.fileReadCorruptFile)}
            saved=loaded
        } catch {
            unreadable=true
            warning="제외 설정을 읽지 못했어요. 변경한 내용은 이번 실행에만 적용해요."
        }
    }
    private func apply(save:Bool=false) {
        windows=windows.filter { WindowExclusions.isOpen($0.key) }
        WindowExclusions.apply(blockMaple:blockMaple,appKeys:Array(apps.keys),windowIds:Array(windows.keys))
        guard save,!unreadable,let url=file else{return}
        do {
            try FileManager.default.createDirectory(at:url.deletingLastPathComponent(),withIntermediateDirectories:true)
            try JSONEncoder().encode(saved).write(to:url,options:.atomic)
            warning=""
        } catch {
            warning="제외 설정을 저장하지 못했어요. 이번 실행에만 적용해요."
        }
    }
    func open() {
        showList=false
        refresh()
        presented=true
    }
    func clearChoices(){choices=[]}
    func refresh() {
        #if QA
        choices=fixture ?? WindowExclusions.candidates()
        #else
        choices=WindowExclusions.candidates()
        #endif
        var current=windows
        for (id,old) in windows {
            if let live=choices.first(where:{$0.id==id}) {
                // An opaque or minimized window may disappear from the picker.
                // Never transfer the exception to an identified different app.
                if !old.appKey.isEmpty && !live.appKey.isEmpty && old.appKey != live.appKey {
                    current.removeValue(forKey:id)
                } else { current[id]=live }
            }
        }
        windows=current
        apply()
    }
    func setMaple(_ on:Bool) {
        saved.blockMaple=on
        apply(save:true)
    }
    func setBehindWithoutExit(_ on:Bool) {
        saved.behindWithoutExit=on
        apply(save:true)
    }
    func addWindow(_ w:WindowChoice) {
        // The picker can stay open while the chosen app is closed or replaced.
        refresh()
        guard let live=choices.first(where:{$0.id==w.id && $0.appKey==w.appKey}) else{return}
        windows[live.id]=live
        apply()
    }
    func removeWindow(_ id:Int) {
        windows.removeValue(forKey:id)
        apply()
    }
    func addApp(_ w:WindowChoice) {
        guard !w.appKey.isEmpty else{return}
        saved.apps[w.appKey]=w.label
        apply(save:true)
    }
    func removeApp(_ key:String) {
        saved.apps.removeValue(forKey:key)
        apply(save:true)
    }
}

private extension WindowChoice {
    var label:String { name.isEmpty ? (appKey.isEmpty ? "이름을 알 수 없는 앱":appKey) : name }
    var geometry:String { "위치 (\(x), \(y))  ·  \(width) × \(height)  ·  #\(id)" }
}

struct WindowRuleSheet:View {
    static let coverage="펫은 게임 창, 최대화한 창, 직접 제외한 창·앱 뒤로만 지나가요. 게임 입력은 막지 않아요."
    static let ordinary="끄면 최대화하지 않은 일반 창에서 빠져나갈 길이 없을 때만 앞에서 걸어요."
    private static let gameHelp="게임 창에 오를 수 있는지만 바꿔요. 꺼도 게임 창 뒤로만 지나가요."
    private static let ordinaryHelp="최대화한 창, 직접 제외한 창·앱과 게임 창에는 적용되지 않아요."
    @ObservedObject var rules:WindowRules
    @Environment(\.dismiss) private var dismiss
    var body:some View {
        VStack(alignment:.leading,spacing:13) {
            HStack {
                Text("창 블랙리스트").font(.title2.bold())
                Spacer()
                Toggle("메이플스토리 게임 창을 발판에서 제외",isOn:Binding(get:{rules.blockMaple},set:rules.setMaple))
                    .help(Self.gameHelp).accessibilityHint(Text(Self.gameHelp))
            }
            Text(Self.coverage)
                .font(.callout).fixedSize(horizontal:false,vertical:true)
            VStack(alignment:.leading,spacing:4) {
                Toggle("나갈 곳 없는 일반 창에서도 뒤로 걷기",
                       isOn:Binding(get:{rules.behindWithoutExit},set:rules.setBehindWithoutExit))
                    .accessibilityIdentifier("window-behind-without-exit")
                    .help(Self.ordinaryHelp).accessibilityHint(Text(Self.ordinaryHelp))
                Text(Self.ordinary)
                    .font(.callout).fixedSize(horizontal:false,vertical:true)
            }.frame(minHeight:44)
            HStack(spacing:12) {
                Picker("목록",selection:$rules.showList) {
                    Text("열린 창").tag(false)
                    Text("직접 제외한 항목 \(rules.count)").tag(true)
                }.pickerStyle(.segmented).labelsHidden()
                Button("새로고침"){rules.refresh()}.keyboardShortcut("r").tint(nil as Color?)
            }
            ScrollView {
                LazyVStack(alignment:.leading,spacing:0) {
                    if rules.showList {
                        ForEach(rules.apps.keys.sorted(),id:\.self) { key in
                            let label=rules.apps[key] ?? key
                            row(label,"앱 전체  ·  "+key) {
                                Button("제외 해제"){rules.removeApp(key)}.accessibilityLabel(label+" 앱 전체 제외 해제")
                            }
                        }
                        ForEach(rules.windows.keys.sorted(),id:\.self) { id in
                            if let w=rules.windows[id] {
                                row(w.label,"이 창만  ·  "+w.geometry) {
                                    Button("제외 해제"){rules.removeWindow(id)}.accessibilityLabel(w.label+" \(id)번 창 제외 해제")
                                }
                            }
                        }
                    } else {
                        ForEach(rules.choices,id:\.id) { w in
                            row(w.label,w.geometry) { actions(w) }
                        }
                    }
                }
            }
            .overlay {
                if rules.showList ? rules.count==0 : rules.choices.isEmpty {
                    Text(rules.showList ? "직접 제외한 창이나 앱이 없어요." : "선택할 창이 없어요. 창을 연 뒤 새로고침하세요.")
                        .foregroundStyle(.secondary)
                }
            }
            .background(Color(nsColor:.controlBackgroundColor),in:RoundedRectangle(cornerRadius:8))
            HStack {
                if !rules.warning.isEmpty {
                    Text(rules.warning).font(.callout).foregroundStyle(.red)
                } else {
                    Text(rules.persists
                         ? "모든 캐릭터에 적용해요. 개별 창은 이번 실행에만, 앱 전체는 다음 실행에도 제외해요."
                         : "모든 캐릭터에 적용해요. 지금은 창과 앱 모두 이번 실행에만 제외해요.")
                        .font(.callout).foregroundStyle(.secondary).fixedSize(horizontal:false,vertical:true)
                }
                Spacer()
                Button("완료"){dismiss()}.keyboardShortcut(.defaultAction)
            }
        }.padding(22).frame(width:606,height:529)
            .background(Color(nsColor:.windowBackgroundColor))
            .onDisappear { rules.clearChoices() }
    }
    private func row<Buttons:View>(_ name:String,_ detail:String,@ViewBuilder buttons:()->Buttons)->some View {
        VStack(spacing:0) {
            HStack(spacing:9) {
                VStack(alignment:.leading,spacing:4) {
                    Text(name).fontWeight(.medium).lineLimit(1).truncationMode(.middle).help(name)
                    Text(detail).font(.caption.monospacedDigit()).foregroundStyle(.secondary)
                        .lineLimit(1).truncationMode(.middle).help(detail)
                }
                Spacer(minLength:2)
                HStack(spacing:6) { buttons() }.tint(nil as Color?).fixedSize(horizontal:true,vertical:false)
            }.padding(.vertical,10)
            Divider()
        }.padding(.horizontal,12)
    }
    @ViewBuilder private func actions(_ w:WindowChoice)->some View {
        if w.isMaple && rules.blockMaple {
            Text("발판에서 제외 중").foregroundStyle(.secondary)
        } else if rules.apps[w.appKey] != nil {
            Button("앱 제외 해제"){rules.removeApp(w.appKey)}.accessibilityLabel(w.label+" 앱 제외 해제")
        } else {
            if rules.windows[w.id] != nil {
                Button("창 제외 해제"){rules.removeWindow(w.id)}.accessibilityLabel(w.label+" \(w.id)번 창 제외 해제")
            } else {
                Button("이 창만 제외"){rules.addWindow(w)}.accessibilityLabel(w.label+" \(w.id)번 창만 제외")
                    .help("이 창 뒤로만 지나가요. 직접 끌어 놓아도 올라서지 않아요.")
                    .accessibilityHint("이번 실행 동안 이 창에는 어떤 펫도 올려놓을 수 없어요.")
            }
            if w.isMaple {
                Button("게임 창 발판 제외"){rules.setMaple(true)}
                    .accessibilityLabel("모든 메이플스토리 게임 창을 발판에서 제외")
                    .help(Self.gameHelp).accessibilityHint(Text(Self.gameHelp))
            } else if !w.appKey.isEmpty {
                Button("앱 전체 제외"){rules.addApp(w)}.accessibilityLabel(w.label+" 앱 전체 제외")
                    .help("이 앱의 모든 창 뒤로만 지나가요. 직접 끌어 놓아도 올라서지 않아요.")
                    .accessibilityHint("이 앱의 모든 창에 적용해요. 새로 연 창도 제외해요.")
            }
        }
    }
}
