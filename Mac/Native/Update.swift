import AppKit
import SwiftUI

struct UpdateProgress:Decodable {
    let State,Text,Stage,Version:String
}

struct UpdateControl:View {
    @ObservedObject var updater:PetUpdater
    let availableVersion:String
    private var showDot:Bool {!availableVersion.isEmpty && !updater.busy && !updater.installing}
    var body:some View {
        VStack(alignment:.leading,spacing:3) {
            Button(action:updater.press) {
                HStack(spacing:6) {
                    Label(updater.label,systemImage:updater.busy ? "xmark.circle":"arrow.down.circle").lineLimit(1)
                    if showDot {
                        Circle().fill(Color(nsColor:.systemRed)).frame(width:8,height:8).accessibilityHidden(true)
                    }
                }.padding(.horizontal,7).frame(minHeight:25).contentShape(Rectangle())
            }.buttonStyle(.plain).disabled(updater.installing)
             .accessibilityLabel(showDot ? "업데이트, 새 버전 \(availableVersion) 사용 가능" : updater.label)
             .help(updater.busy ? "다운로드 취소" : showDot ? "새 버전 \(availableVersion) 설치 후 다시 시작합니다." : "새 버전이 있으면 설치 후 다시 시작합니다.")
            if !updater.note.isEmpty {
                Text(updater.note).font(.caption).foregroundStyle(.secondary)
                    .fixedSize(horizontal:false,vertical:true).padding(.leading,7)
            }
        }
    }
}

final class PetUpdater:ObservableObject {
    @Published var label="업데이트"
    @Published var note=""
    @Published var busy=false
    @Published var installing=false
    var restart:(()->Void)?
    private let runtime:Runtime
    private let isolated:Bool
    private var poll:Timer?
    private var cancelling=false
    private var quitting=false
    private let app=Bundle.main.bundleURL
    init(_ runtime:Runtime,isolated:Bool){self.runtime=runtime;self.isolated=isolated}

    func press(){
        guard !installing else{return}
        if busy {cancelling=true;runtime.send(27);label="취소 중";return}
        let parent=app.deletingLastPathComponent()
        guard !app.path.contains("/AppTranslocation/"),FileManager.default.isWritableFile(atPath:parent.path) else{
            note="쓰기 가능한 폴더로 앱을 옮겨 주세요.";return
        }
        guard let data=try? JSONEncoder().encode([ControlRoom.version,parent.path]),
              runtime.send(25,[],String(decoding:data,as:UTF8.self))==1 else{note="확인 실패 · 다시 시도";return}
        note="";busy=true;cancelling=false;label="확인 중"
        let timer=Timer(timeInterval:0.2,repeats:true){ [weak self] _ in self?.read() }
        poll=timer
        RunLoop.main.add(timer,forMode:.common)
        RunLoop.main.add(timer,forMode:.modalPanel)
    }

    func finishBeforeQuit()->Bool{
        guard busy else{return false}
        quitting=true;cancelling=true;runtime.send(27)
        return true
    }
    func stop(){
        poll?.invalidate();poll=nil
        if busy {runtime.send(27)}
    }
    private func read(){
        let result=runtime.updateStatus()
        if result?.State=="busy" {
            if !cancelling,let value=result?.Text,label != value {label=value}
            return
        }
        poll?.invalidate();poll=nil;busy=false;label="업데이트"
        defer {if quitting {NSApp.reply(toApplicationShouldTerminate:true)}}
        guard let result else{note="확인 실패 · 다시 시도";return}
        guard result.State=="ready" else{note=cancelling ? "" : result.Text;return}
        let stage=URL(fileURLWithPath:result.Stage,isDirectory:true)
        if cancelling {try? FileManager.default.removeItem(at:stage);return}
        installing=true;label="설치 준비 중"
        let helper=Process()
        helper.executableURL=app.appendingPathComponent("Contents/Helpers/MapleUpdate")
        helper.arguments=[stage.lastPathComponent,result.Version,isolated ? "sample":"normal"]
        let pipe=Pipe()
        helper.standardOutput=pipe
        do {try helper.run()} catch {fail(stage);return}
        // Wait off the main thread for the helper to verify the bundle and take ownership.
        DispatchQueue.global(qos:.userInitiated).async {
            let ready=pipe.fileHandleForReading.readData(ofLength:1)==Data([1])
            DispatchQueue.main.async {
                if ready {self.restart?()} else {self.fail(stage)}
            }
        }
    }
    private func fail(_ stage:URL){
        try? FileManager.default.removeItem(at:stage)
        installing=false;label="업데이트";note="설치 준비 실패"
    }
    func didStart(){
        let args=CommandLine.arguments
        if args.contains("--update-reverted"){note="설치 실패 · 기존 버전 유지";return}
        guard let i=args.firstIndex(of:"--update-receipt"),i+1<args.count else{return}
        let id=args[i+1]
        guard id.count==32,id.allSatisfy({$0.isHexDigit}) else{return}
        let stage=app.deletingLastPathComponent().appendingPathComponent(".maple-pet-"+id)
        let file=stage.appendingPathComponent("ready")
        guard (try? Data(ControlRoom.version.utf8).write(to:file,options:.withoutOverwriting)) != nil else{return}
        note="업데이트 완료"
    }
}
