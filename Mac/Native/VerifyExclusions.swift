#if QA
import AppKit

// All labels and other choices are fixtures. Only the QA lake is a real
// window and only its support role is observed. No desktop list is printed.
final class WindowRuleCheck {
    private var role=""
    private var passed=true
    private var next=0.0
    private let testFile=FileManager.default.temporaryDirectory
        .appendingPathComponent("maple-window-test-"+UUID().uuidString+".json")
    private func expect(_ ok:Bool,_ check:String) {
        if !ok {passed=false}
        print("window-check",ok ? "PASS":"FAIL",check)
    }
    func run(_ q:Inspection,_ time:Double) {
        guard time>=next,q.last<11 else{return}
        next=time+0.65
        q.last+=1
        let app=q.a, rules=WindowRules.shared
        let lake=q.lake.windowNumber
        func sheet(_ name:String) {
            guard let view=app.panel.attachedSheet?.contentView else{expect(false,"visible "+name);return}
            q.shot(view,name)
        }
        // Coordinates are in this app's fixed 606 × 529 point sheet. Use the
        // same paired AppKit events as the sidebar QA, never the system mouse.
        func click(_ x:CGFloat,_ y:CGFloat) {
            guard let sheet=app.panel.attachedSheet else{expect(false,"attached sheet");return}
            q.clickView(sheet,x,y)
        }
        switch q.last {
        case 0:
            NSApp.appearance=NSAppearance(named:CommandLine.arguments.contains("--light") ? .aqua : .darkAqua)
            do {
                let legacy=WindowRules()
                try Data(#"{"blockMaple":false,"apps":{"sample.legacy":"예전 앱"}}"#.utf8).write(to:testFile)
                legacy.load(testFile)
                expect(legacy.behindWithoutExit && !legacy.blockMaple && legacy.apps["sample.legacy"] != nil &&
                    legacy.warning.isEmpty,"old settings keep game and app rules and default to behind")
                legacy.setBehindWithoutExit(false)
                let upgraded=WindowRules()
                upgraded.load(testFile)
                expect(!upgraded.behindWithoutExit && !upgraded.blockMaple &&
                    upgraded.apps==legacy.apps,"old settings upgrade without lost choices")
                try FileManager.default.removeItem(at:testFile)
            } catch {expect(false,"legacy settings fixture")}
            rules.load(testFile)
            app.model.page=2
            q.lake.orderFrontRegardless()
            app.panel.orderFrontRegardless()
            app.desktop.traceWindow={ [weak self] id,_,_,role in if id==lake {self?.role=role} }
            app.desktop.nextRead=0
            rules.fixture=[
                WindowChoice(id:lake,appKey:"sample.lake",name:"저녁 호수",x:310,y:504,width:780,height:320,isMaple:false),
                WindowChoice(id:900003,appKey:"sample.notes",name:"아주 긴 이름이 표시되는 앱의 두 번째 작업 창",x:-1920,y:0,width:1400,height:980,isMaple:false),
                WindowChoice(id:900004,appKey:"sample.notes",name:"아주 긴 이름이 표시되는 앱의 두 번째 작업 창",x:106,y:402,width:630,height:244,isMaple:false),
                WindowChoice(id:900005,appKey:"com.nexon.maplestory.kr.v1",name:"메이플스토리",x:0,y:40,width:1300,height:720,isMaple:true),
                WindowChoice(id:900006,appKey:"",name:"",x:774,y:210,width:522,height:350,isMaple:false)
            ]
        case 1:
            expect(role=="support" && rules.blockMaple && rules.count==0,"support and game default")
            if let view=app.panel.contentView {q.shot(view,"settings")}
            // Center of the window blacklist button in the global settings row.
            q.clickView(app.panel,726,360)
        case 2:
            expect(rules.presented && rules.choices.count==5,"open from settings")
            expect(rules.behindWithoutExit,"ordinary windows without an exit cover by default")
            if let view=app.panel.attachedSheet?.contentView {
                let room=view.bounds.width-44
                let lines=[WindowRuleSheet.coverage,WindowRuleSheet.ordinary]
                expect(room>0 && lines.allSatisfy { line in
                    (line as NSString).size(withAttributes:[.font:NSFont.systemFont(ofSize:13)]).width<=room
                },"coverage and ordinary-window notes fit at body size")
            } else {expect(false,"rule sheet size")}
            sheet("open")
            click(432,204)
        case 3:
            expect(role=="excluded" && rules.windows[lake] != nil && rules.count==1,"exclude one window")
            click(526,258)
        case 4:
            expect(role=="excluded" && rules.count==2 && rules.windows[lake] != nil &&
                rules.apps["sample.notes"] != nil,"window and app excluded")
            click(30,95)
        case 5:
            expect(!rules.behindWithoutExit && rules.blockMaple && role=="excluded" &&
                rules.windows[lake] != nil && rules.apps["sample.notes"] != nil,
                "foreground preference keeps explicit window and app exclusions")
            sheet("blocked")
            click(202,152)
        case 6:
            expect(rules.showList,"switch to excluded list")
            sheet("list")
            let restored=WindowRules()
            restored.load(testFile)
            expect(restored.apps==rules.apps && restored.count==1 && restored.windows.isEmpty &&
                !restored.behindWithoutExit && restored.blockMaple &&
                restored.warning.isEmpty,"only explicit apps survive restart alongside both preferences")
            rules.fixture?.removeLast()
            click(312,152)
        case 7:
            expect(rules.choices.count==4 && role=="excluded","refresh candidates")
            click(536,204)
        case 8:
            expect(rules.apps.isEmpty && rules.windows[lake] != nil,"release app only")
            click(536,204)
        case 9:
            expect(rules.count==0 && role=="support" && !rules.behindWithoutExit && rules.blockMaple,
                "release window without changing either preference")
            click(437,32)
        case 10:
            expect(role=="support" && rules.count==0 && !rules.blockMaple,"restored support and empty list")
            sheet("empty")
            click(559,495)
        case 11:
            expect(app.panel.attachedSheet==nil && rules.choices.isEmpty,"picker released")
            let restored=WindowRules()
            restored.load(testFile)
            expect(!restored.blockMaple && restored.count==0 && restored.warning.isEmpty,"save game switch")
            expect(!restored.behindWithoutExit,"ordinary foreground preference survives restart")
            restored.setBehindWithoutExit(true)
            let reset=WindowRules()
            reset.load(testFile)
            expect(reset.behindWithoutExit && !reset.blockMaple,"re-enabled behind survives restart")
            do {try FileManager.default.removeItem(at:testFile)} catch {expect(false,"temporary file cleanup")}
            print("window-verdict",passed)
        default:break
        }
    }
}
#endif
