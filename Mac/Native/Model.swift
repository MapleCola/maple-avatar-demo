import AppKit
import SwiftUI
import Security

final class Studio:ObservableObject {
    let fields:AccessFields
    private var allowKeyReplacement=false
    let engine:Runtime
    let day:DayController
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
    @Published private var chosenPartner:Int?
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
        self.test=test;self.engine=engine;day=DayController(engine)
        let initial=engine.snapshot()!
        info=initial
        updater=PetUpdater(engine,isolated:test,automaticAtLaunch:initial.autoUpdate && initial.saved)
        let configured = !test && UserDefaults.standard.object(forKey:"reconnect") != nil
        fields=AccessFields(remember:initial.rememberNewKey && !configured)
        if !test {reconnect=UserDefaults.standard.bool(forKey:"reconnect")}
    }
    var pet:Pet {info.people[min(info.people.count-1,focus)]}
    var partner:Pet? {
        let mine=pet.ticket
        if let other=chosenPartner,other != mine,let p=info.people.first(where:{$0.ticket==other}) {return p}
        return info.people.first(where:{$0.ticket != mine})
    }
    var pairing:PairInfo? {
        guard let other=partner,let n=info.people.firstIndex(where:{$0.ticket==other.ticket}) else{return nil}
        // A lane is an overlay slot. Pair IDs always use the current roster order.
        return info.pairs.first{$0.first==min(focus,n) && $0.second==max(focus,n)}
    }
    func choosePartner(_ other:Int,for ticket:Int) {
        guard pet.ticket==ticket,ticket != other,info.people.contains(where:{$0.ticket==other}) else{return}
        chosenPartner=other
    }
    func setPair(_ firstTicket:Int,_ secondTicket:Int,bond:Int?=nil,range:Int?=nil) {
        guard pet.ticket==firstTicket,partner?.ticket==secondTicket,let pair=pairing else{return}
        let relation=bond ?? pair.bond,distance=range ?? pair.range
        guard (0...2).contains(relation),(0...2).contains(distance) else{return}
        let values=[pair.first,pair.second,relation,distance,info.people[pair.first].ticket,info.people[pair.second].ticket]
        engine.send(43,values.map(Double.init));refresh()
    }
    func setAutoUpdate(_ enabled:Bool) {
        // An opt-out takes effect even if the preferences file cannot be saved.
        if !enabled {updater.disableAutomatic()}
        engine.send(55,[enabled ? 1:0])
        refresh()
    }
    func refresh() {
        guard let s=engine.snapshot() else{return}
        if !s.autoUpdate {updater.disableAutomatic()}
        updater.startupNotice(s.availableUpdate)
        if s.people.isEmpty {
            if page==2 && info != s {info=s}
            return
        }
        let current=s.people.firstIndex(where:{$0.current}) ?? 0
        let oldTicket=info.people.indices.contains(focus) ? info.people[focus].ticket:nil
        let newTicket=s.people[current].ticket
        if oldTicket != newTicket {
            if oldTicket != nil && partner?.ticket==newTicket {chosenPartner=oldTicket}
            expanded=nil;copiedTicket=nil;texture=nil;frameID=0
            portrait=nil;portraitKey=0
        }
        if let other=chosenPartner,!s.people.contains(where:{$0.ticket==other}) {chosenPartner=nil}
        if focus != current {focus=current}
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
    func select(_ n:Int,ticket:Int?=nil){
        guard info.people.indices.contains(n),ticket==nil || info.people[n].ticket==ticket else{return}
        #if QA
        if test {print("select",n,info.people[n].lane)}
        #endif
        expanded=nil;engine.send(13,[Double(n),Double(info.people[n].ticket)]);refresh()
    }
    func editing(_ visible:Bool) {
        if visible != showingDetail {
            showingDetail=visible
            engine.send(22,[visible ? 1:0])
        }
    }
    func detail(from pet:Pet) {
        guard info.people.contains(where:{$0.ticket==pet.ticket}),
            engine.send(33,[Double(pet.lane),Double(pet.ticket)])>0 else{return}
        showingDetail=true
        showViewer=false;texture=nil;frameID=0
        expanded=nil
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
    // A10 remains in the source library. Preserve the original A-codes on
    // either side of the gap instead of numbering the filtered rows again.
    private func galleryAllows(_ id:Int)->Bool {
        id != 10 && info.motions.indices.contains(id) && info.counts.indices.contains(id)
    }
    var galleryIDs:[Int] {info.motions.indices.filter(galleryAllows)}
    var gallerySlots:Int {galleryIDs.reduce(0){$0+info.counts[$1]}}
    var originalSlots:Int {info.counts.reduce(0,+)}
    @discardableResult func chooseMotion(_ id:Int)->Bool {
        galleryAllows(id) && engine.send(18,[Double(id)])==1
    }
    @discardableResult func moveMotion(_ direction:MoveCommandDirection)->Bool {
        let ids=galleryIDs
        guard let row=ids.firstIndex(of:motion) else{return false}
        switch direction {
        case .left,.up:return chooseMotion(ids[(row+ids.count-1)%ids.count])
        case .right,.down:return chooseMotion(ids[(row+1)%ids.count])
        default:return false
        }
    }
    func update(_ d:[Double]){
        if d[52] != lastRevision {lastRevision=d[52];refresh()}
        guard showViewer else{return}
        let selected=Int(d[49])
        guard galleryAllows(selected) else {
            // Never publish a hidden texture even if the core is out of date.
            if selected==10 {chooseMotion(motion==11 ? 9:11)}
            return
        }
        if d[48] != frameID {
            frameID=d[48]
            let r=CGRect(x:d[58],y:d[59],width:d[60],height:d[61])
            previewFactor=min(2.0,244/max(1,r.width),204/max(1,r.height))
            texture=engine.texture(d[48],2)?.image.cropping(to:r)
        }
        if selected != motion {motion=selected}
        if Int(d[50]) != index {index=Int(d[50])}
        if (d[51]>0) != playing {playing=d[51]>0}
    }
    func samples(_ n:Int) {
        guard (1...WalkPacket.maxPets).contains(n) else{return}
        cancel();editing(false);engine.clear()
        guard engine.send(11,[Double(-n)])>0 else{refresh();return}
        clearGameSelection();choices=[];chosenPartner=nil
        if !test {UserDefaults.standard.set(n,forKey:"robots")}
        refresh()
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
    var rosterIndices:Range<Int> {0..<min(10,info.names.count)}
    var canUseRoster:Bool {
        !info.busy && (1...WalkPacket.maxPets).contains(choices.count) && choices.allSatisfy(rosterIndices.contains)
    }
    func choose(_ index:Int,_ selected:Bool){
        guard !info.busy,rosterIndices.contains(index) else{return}
        if !selected {choices.remove(index)}
        else if choices.count<WalkPacket.maxPets {choices.insert(index)}
    }
    func useRoster(){
        guard canUseRoster else{return}
        if keepingGameSelection {page=0;return}
        gameNote=""
        editing(false);engine.clear()
        if engine.send(11,choices.sorted().map(Double.init))>0 {
            confirmedChoices=choices;chosenPartner=nil
            refresh()
            select(0);page=0
        } else {refresh()}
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
        choices=scenario==2 ? Set(rosterIndices.prefix(WalkPacket.maxPets)):Set(rosterIndices.suffix(2))
        confirmedChoices=choices
        page=3
    }
    #endif
    func motionSpeed(_ fps:Int) {
        if engine.send(23,[Double(fps)])>0 {refresh()}
    }
    // These four settings outlive both the current focus and the walking roster.
    func adjustWalk(speed:Int?=nil,size:Int?=nil,home:Int?=nil,faces:Bool?=nil) {
        let movement=speed ?? info.speedPercent
        let scale=size ?? info.sizePercent
        let house=home ?? info.homePercent
        let useFaces=faces ?? info.useFaceEmotes
        guard (75...125).contains(movement),(50...150).contains(scale),(65...180).contains(house),
              movement%5==0,scale%5==0,house%5==0 else{return}
        let values=[movement,scale,house,useFaces ? 1:0]
        if engine.send(52,values.map(Double.init))>0 {refresh()}
    }
    func edit(ticket:Int?=nil,_ apply:(inout Pet)->Void){
        if let ticket, pet.ticket != ticket {return}
        var p=pet;apply(&p)
        var vals=[focus,p.trait,p.speed,p.size,p.fps,p.high ? 1:0,p.walk,p.jump,info.bond,info.range,0,p.life,p.climb]
        if let ticket {vals.append(ticket)}
        engine.send(6,vals.map(Double.init));refresh()
    }
    func field<T>(_ path:WritableKeyPath<Pet,T>)->Binding<T> {
        let ticket=pet.ticket
        return Binding(get:{self.pet[keyPath:path]},set:{v in self.edit(ticket:ticket){$0[keyPath:path]=v}})
    }
    func all(_ walking:Bool) {
        for (i,p) in info.people.enumerated() where p.walking != walking {
            engine.send(16,[Double(i),walking ? 1:0,Double(p.ticket)])
        }
        refresh()
    }
    func switchWalk(_ n:Int,ticket:Int?=nil){
        guard info.people.indices.contains(n),ticket==nil || info.people[n].ticket==ticket else{return}
        let p=info.people[n]
        engine.send(16,[Double(n),p.walking ? 0:1,Double(p.ticket)]);refresh()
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
