import AppKit
import SwiftUI
import Security

final class Studio:ObservableObject {
    let fields=AccessFields()
    let engine:Runtime
    let updater:PetUpdater
    @Published var info:Snapshot
    @Published var page=0
    @Published var focus=0
    @Published var texture:CGImage?
    var previewFactor=1.0
    @Published var motion=4
    @Published var index=0
    @Published var playing=true
    @Published var reconnect=false
    @Published var keyNote=""
    @Published var choices=Set<Int>()
    var showViewer=false
    var editLane = -1
    var frameID=0.0
    var lastRevision = -1.0
    var onVisibility:((Bool)->Void)?
    var pending:String?
    var didLoad=false
    let test:Bool
    init(_ engine:Runtime,test:Bool){
        self.test=test;self.engine=engine;updater=PetUpdater(engine,isolated:test);info=engine.snapshot()!
        if !test {reconnect=UserDefaults.standard.bool(forKey:"reconnect")}
    }
    var pet:Pet {info.people[min(info.people.count-1,focus)]}
    func refresh() {
        guard let s=engine.snapshot() else{return}
        if focus>=s.people.count {focus=0}
        if info != s {info=s}
        if !s.busy,let input=pending {
            pending=nil
            if !s.names.isEmpty && !test {
                if SecureKey.store(input) {
                    automatic(true);keyNote="이 Mac의 키체인에 저장했어요."
                } else {keyNote="키체인에 저장하지 못했어요. 이번 실행에서만 사용해요."}
            }
        }
    }
    func select(_ n:Int){
        focus=n;engine.send(13,[Double(n)]);refresh()
    }
    func editing(_ visible:Bool) {
        let n=visible ? pet.lane : -1
        if n != editLane{editLane=n;engine.send(22,[visible ? 1:0])}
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
        cancel();editing(false);choices=[];pending=nil;focus=0
        engine.clear();engine.send(11,[Double(-n)])
        if !test {UserDefaults.standard.set(n,forKey:"robots")}
        select(0);page=0
    }
    func cancel(){
        fields.key="";pending=nil
        if info.busy {engine.send(21);refresh()}
    }
    func automatic(_ value:Bool){
        guard !test else{return}
        reconnect=value;UserDefaults.standard.set(value,forKey:"reconnect")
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
        choices=[];keyNote="";pending=remember ? key:nil
        engine.send(10,[],key);refresh()
    }
    func useRoster(){
        guard (1...2).contains(choices.count) else{return}
        editing(false);engine.clear()
        if engine.send(11,choices.sorted().map(Double.init))>0 {select(0);page=0}
    }
    func motionSpeed(_ fps:Int) {
        if engine.send(23,[Double(fps)])>0 {refresh()}
    }
    func edit(_ apply:(inout Pet)->Void){
        var p=pet;apply(&p)
        let vals=[focus,p.trait,p.speed,p.size,p.fps,p.high ? 1:0,p.walk,p.jump,info.bond,info.range,p.badges,p.life]
        engine.send(6,vals.map(Double.init));refresh()
    }
    func field<T>(_ path:WritableKeyPath<Pet,T>)->Binding<T> {
        Binding(get:{self.pet[keyPath:path]},set:{v in self.edit{$0[keyPath:path]=v}})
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
    static func store(_ value:String)->Bool{
        let body=[kSecValueData as String:Data(value.utf8)]
        let result=SecItemUpdate(item as CFDictionary,body as CFDictionary)
        if result==errSecItemNotFound {
            var all=item.merging(body){_,b in b}
            all[kSecAttrAccessible as String]=kSecAttrAccessibleWhenUnlockedThisDeviceOnly
            return SecItemAdd(all as CFDictionary,nil)==errSecSuccess
        }
        return result==errSecSuccess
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
