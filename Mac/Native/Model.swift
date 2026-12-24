import AppKit
import SwiftUI
import Security

final class Studio:ObservableObject {
    let fields:AccessFields
    private var allowKeyReplacement=false
    let engine:Runtime
    let updater:PetUpdater
    @Published var info:Snapshot
    @Published var page=0
    @Published var focus=0
    @Published var expanded:Int?
    @Published var copiedTicket:Int?
    @Published var texture:CGImage?
    var previewFactor=1.0
    @Published var motion=4
    @Published var index=0
    @Published var playing=true
    @Published var reconnect=false
    @Published var keyNote=""
    @Published var choices=Set<Int>()
    private(set) var confirmedChoices=Set<Int>()
    @Published var gameNote=""
    var showViewer=false
    private var showingDetail=false
    private var portraitKey=0
    @Published var portrait:CGImage?
    var frameID=0.0
    var lastRevision = -1.0
    var onVisibility:((Bool)->Void)?
    var pending:String?
    var didLoad=false
    let test:Bool
    init(_ engine:Runtime,test:Bool){
        self.test=test;self.engine=engine;updater=PetUpdater(engine,isolated:test)
        let initial=engine.snapshot()!
        info=initial
        let configured = !test && UserDefaults.standard.object(forKey:"reconnect") != nil
        fields=AccessFields(remember:initial.rememberNewKey && !configured)
        if !test {reconnect=UserDefaults.standard.bool(forKey:"reconnect")}
    }
    var pet:Pet {info.people[min(info.people.count-1,focus)]}
    func refresh() {
        guard let s=engine.snapshot(), !s.people.isEmpty else{return}
        let current=s.people.firstIndex(where:{$0.current}) ?? 0
        if focus != current {focus=current}
        if !info.people.indices.contains(current) || info.people[current].ticket != s.people[current].ticket {
            expanded=nil;copiedTicket=nil;texture=nil;frameID=0
        }
        if info != s {info=s}
        let key=s.portrait.first ?? 0
        if key != portraitKey {
            portraitKey=key
            if key>0,s.portrait.count==5 {
                let p=s.portrait
                portrait=engine.texture(Double(key),3)?.image.cropping(to:
                    CGRect(x:p[1],y:p[2],width:p[3],height:p[4]))
            } else {portrait=nil}
        }
        if !s.busy,let input=pending {
            pending=nil
            if !s.names.isEmpty && !test {
                if SecureKey.store(input,replace:allowKeyReplacement) {
                    automatic(true);keyNote="이 Mac의 키체인에 저장했어요."
                } else {keyNote="키체인에 저장하지 못했어요. 이번 실행에서만 사용해요."}
            }
        }
    }
    func select(_ n:Int){
        guard info.people.indices.contains(n) else{return}
        #if QA
        if test {print("select",n,info.people[n].lane)}
        #endif
        expanded=nil;focus=n;engine.send(13,[Double(n)]);refresh()
    }
    func editing(_ visible:Bool) {
        if visible != showingDetail {
            showingDetail=visible
            engine.send(22,[visible ? 1:0])
        }
    }
    func detail(from pet:Pet) {
        guard let n=info.people.firstIndex(where:{$0.ticket==pet.ticket}),
            engine.send(33,[Double(pet.lane),Double(pet.ticket)])>0 else{return}
        showingDetail=true
        showViewer=false;texture=nil;frameID=0
        expanded=nil
        focus=n
        page=0
        refresh()
        onVisibility?(true)
    }
    func reload(_ pet:Pet){
        guard let n=info.people.firstIndex(where:{$0.ticket==pet.ticket}) else{return}
        #if QA
        if test {print("refresh-button",pet.lane)}
        #endif
        engine.send(19,[Double(n),Double(pet.ticket)])
        refresh()
    }
    func viewer(_ on:Bool){
        if on==showViewer{return}
        showViewer=on;engine.send(12,[on ? 1:0])
        if !on {texture=nil;frameID=0}
    }
    func update(_ d:[Double]){
        if d[52] != lastRevision {lastRevision=d[52];refresh()}
        guard showViewer else{return}
        if d[48] != frameID {
            frameID=d[48]
            let r=CGRect(x:d[58],y:d[59],width:d[60],height:d[61])
            previewFactor=min(2.0,244/max(1,r.width),204/max(1,r.height))
            texture=engine.texture(d[48],2)?.image.cropping(to:r)
        }
        if Int(d[49]) != motion {motion=Int(d[49])}
        if Int(d[50]) != index {index=Int(d[50])}
        if (d[51]>0) != playing {playing=d[51]>0}
    }
    func samples(_ n:Int) {
        clearGameSelection()
        cancel();editing(false);choices=[];pending=nil;focus=0
        engine.clear();engine.send(11,[Double(-n)])
        if !test {UserDefaults.standard.set(n,forKey:"robots")}
        select(0);page=0
    }
    func cancel(){
        fields.key="";pending=nil
        if info.busy {engine.send(21);refresh()}
    }
    func setRemember(_ value:Bool) {
        allowKeyReplacement=value
        fields.remember=value
        if engine.send(29,[value ? 1:0])>0 {refresh()}
    }
    func automatic(_ value:Bool){
        guard !test else{return}
        pending=nil
        reconnect=value;UserDefaults.standard.set(value,forKey:"reconnect")
        setRemember(false)
    }
    func forgetKey(){
        guard !test else{return}
        clearGameSelection()
        pending=nil;fields.key="";choices=[]
        engine.send(21);automatic(false);refresh()
        keyNote=SecureKey.forget() ? "저장한 키와 연결 목록을 지웠어요. 현재 산책은 유지돼요." :
            "연결 목록을 비웠어요. 저장한 키가 없거나 키체인에서 삭제하지 못했어요."
    }
    func stored(){
        guard !test else{return}
        if let k=SecureKey.read(){roster(k,false)}else{keyNote="저장한 키를 읽지 못했어요."}
    }
    func keyFile(){
        guard !test else{return}
        let picker=NSOpenPanel()
        picker.canChooseDirectories=false;picker.allowsMultipleSelection=false
        picker.title="본인 NEXON Open API 키 파일 선택"
        guard picker.runModal() == .OK, let u=picker.url else{return}
        do {
            let values=try u.resourceValues(forKeys:[.fileSizeKey,.isRegularFileKey])
            guard values.isRegularFile==true,let len=values.fileSize,len>0,len<=4096 else{throw CocoaError(.fileReadCorruptFile)}
            let key=try String(contentsOf:u,encoding:.utf8).trimmingCharacters(in:.whitespacesAndNewlines)
            guard (1...512).contains(key.utf8.count),key.utf8.allSatisfy({$0>=33 && $0<=126}) else{throw CocoaError(.fileReadCorruptFile)}
            fields.key=key;keyNote="키 파일을 읽었어요. 목록 조회를 눌러 연결하세요."
        }catch{keyNote="키 파일을 확인해 주세요."}
    }
    func roster(_ key:String,_ remember:Bool){
        guard !test,!key.isEmpty else{return}
        clearGameSelection()
        choices=[];keyNote="";pending=remember ? key:nil
        guard engine.send(10,[],key)>0 else {
            pending=nil;keyNote="목록 조회를 시작하지 못했어요.";return
        }
        refresh()
    }
    func useRoster(){
        guard (1...2).contains(choices.count) else{return}
        if keepingGameSelection {page=0;return}
        gameNote=""
        editing(false);engine.clear()
        if engine.send(11,choices.sorted().map(Double.init))>0 {
            confirmedChoices=choices
            select(0);page=0
        }
    }
    var keepingGameSelection:Bool {info.presence?.active==true && confirmedChoices==choices}

    private func clearGameSelection() {
        gameNote="";confirmedChoices=[]
    }
    func setPlayed(_ index:Int) {
        guard let state=info.presence,state.available,
              index == -1 || state.names.indices.contains(index) else{return}
        gameNote=""
        let result=engine.send(36,[Double(index)])
        if result<=0 {gameNote="현재 산책 목록을 다시 확인해 주세요."}
        refresh()
    }
    #if QA
    func loadPresenceFixture(_ scenario:Int) {
        guard test else{return}
        clearGameSelection()
        guard engine.send(38,[Double(scenario)])>0 else{return}
        refresh()
        choices=Set(info.names.indices.suffix(2))
        confirmedChoices=choices
        page=3
    }
    #endif
    func motionSpeed(_ fps:Int) {
        if engine.send(23,[Double(fps)])>0 {refresh()}
    }
    func edit(ticket:Int?=nil,_ apply:(inout Pet)->Void){
        if let ticket, pet.ticket != ticket {return}
        var p=pet;apply(&p)
        let vals=[focus,p.trait,p.speed,p.size,p.fps,p.high ? 1:0,p.walk,p.jump,info.bond,info.range,0,p.life,p.climb]
        engine.send(6,vals.map(Double.init));refresh()
    }
    func field<T>(_ path:WritableKeyPath<Pet,T>)->Binding<T> {
        let ticket=pet.ticket
        return Binding(get:{self.pet[keyPath:path]},set:{v in self.edit(ticket:ticket){$0[keyPath:path]=v}})
    }
    func all(_ walking:Bool) {
        for i in info.people.indices where info.people[i].walking != walking {engine.send(16,[Double(i),walking ? 1:0])}
        refresh()
    }
    func switchWalk(_ n:Int){
        engine.send(16,[Double(n),info.people[n].walking ? 0:1]);refresh()
    }
}
enum SecureKey {
    private static var item:[String:Any] {
        [kSecClass as String:kSecClassGenericPassword,kSecAttrService as String:"local.maplecola.AvatarWalkMac.Nexon",kSecAttrAccount as String:"OpenAPI"]
    }
    static func store(_ value:String,replace:Bool)->Bool{
        let body=[kSecValueData as String:Data(value.utf8)]
        // A new profile can coexist with an old Keychain item. Only replace after a manual opt-in.
        if replace {
            let result=SecItemUpdate(item as CFDictionary,body as CFDictionary)
            if result != errSecItemNotFound {return result==errSecSuccess}
        }
        var all=item.merging(body){_,b in b}
        all[kSecAttrAccessible as String]=kSecAttrAccessibleWhenUnlockedThisDeviceOnly
        return SecItemAdd(all as CFDictionary,nil)==errSecSuccess
    }
    static func read()->String?{
        var q=item;q[kSecReturnData as String]=true
        var result:CFTypeRef?
        guard SecItemCopyMatching(q as CFDictionary,&result)==errSecSuccess,let data=result as? Data else{return nil}
        return String(data:data,encoding:.utf8)
    }
    static func forget()->Bool{
        let result=SecItemDelete(item as CFDictionary)
        return result==errSecSuccess || result==errSecItemNotFound
    }
}
