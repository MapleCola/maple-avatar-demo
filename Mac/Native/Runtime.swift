import AppKit
import ImageIO

// See Core/Mac.cs. Keep 0…93 and the two non-walking texture slots stable.
// Lanes are sparse and do not change when the list is reordered.
enum WalkPacket {
    static let maxPets=6
    private static let legacy=94, stride=40
    private static let tickets=legacy+(maxPets-2)*stride
    static let ticketCount=tickets+maxPets
    // 260…265 thoughts, 266…271 reserved for QA, 272…277 indoor seats.
    static let size=ticketCount+maxPets*3
    static func body(_ lane:Int)->Int {lane<2 ? lane*24:legacy+(lane-2)*stride}
    static func inkTop(_ lane:Int)->Int {lane<2 ? 62+lane:body(lane)+24}
    static func inspect(_ lane:Int)->Int {lane<2 ? 64+lane*5:body(lane)+25}
    static func fps(_ lane:Int)->Int {lane<2 ? 74+lane:body(lane)+30}
    static func home(_ lane:Int)->Int {lane<2 ? 76+lane:body(lane)+31}
    static func ink(_ lane:Int)->Int {lane<2 ? 78+lane*4:body(lane)+32}
    static func cover(_ lane:Int)->Int {lane<2 ? 86+lane:body(lane)+36}
    static func bounds(_ lane:Int)->Int {lane<2 ? 88+lane*2:body(lane)+37}
    static func support(_ lane:Int)->Int {lane<2 ? 92+lane:body(lane)+39}
    static func ticket(_ lane:Int)->Int {tickets+lane}
    static func thought(_ lane:Int)->Int {ticketCount+lane}
    static func indoor(_ lane:Int)->Int {ticketCount+maxPets*2+lane}
    static func image(_ lane:Int)->Int {lane<2 ? lane:lane+2}
}

typealias Call = @convention(c) (Int32, UnsafeMutablePointer<Double>?, Int32, UnsafeMutablePointer<UInt8>?, Int32) -> Int32
typealias Initialize = @convention(c) (UnsafePointer<CChar>, UnsafeRawPointer?, UnsafeMutablePointer<OpaquePointer?>) -> Int32
typealias GetDelegate = @convention(c) (OpaquePointer, Int32, UnsafeMutablePointer<UnsafeMutableRawPointer?>) -> Int32
typealias CloseRuntime = @convention(c) (OpaquePointer) -> Int32
typealias Load = @convention(c) (UnsafePointer<CChar>, UnsafePointer<CChar>, UnsafePointer<CChar>, UnsafeRawPointer?, UnsafeRawPointer?, UnsafeMutablePointer<UnsafeMutableRawPointer?>) -> Int32
typealias Decoder = @convention(c)(UnsafePointer<UInt8>, Int32, UnsafeMutablePointer<UInt8>) -> Int32
let rgba = CGColorSpace(name:CGColorSpace.sRGB)!
let bgra = CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue
let readPNG: Decoder = { bytes, size, out in
    autoreleasepool {
        guard size > 0, let src = CGImageSourceCreateWithData(Data(bytes:bytes,count:Int(size)) as CFData,nil),
              CGImageSourceGetCount(src)==1, let img=CGImageSourceCreateImageAtIndex(src,0,nil), img.width==300,img.height==300,
              let ctx=CGContext(data:out,width:300,height:300,bitsPerComponent:8,bytesPerRow:1200,space:rgba,bitmapInfo:bgra)
        else {return 0}
        ctx.setBlendMode(.copy);ctx.draw(img,in:CGRect(x:0,y:0,width:300,height:300))
        return 1
    }
}
// The shared icon reader establishes the PNG envelope and dimensions first.
// Return the small premultiplied bitmap at native resolution. Both hosts use
// the same pixel-aligned placement on the 300 × 300 sheet in IconTile.
let readIconPNG: Decoder = { bytes, size, out in
    autoreleasepool {
        guard size > 0, size <= 131072,
              let src=CGImageSourceCreateWithData(Data(bytes:bytes,count:Int(size)) as CFData,nil),
              CGImageSourceGetType(src) as String? == "public.png", CGImageSourceGetCount(src)==1,
              CGImageSourceGetStatus(src) == .statusComplete,
              let img=CGImageSourceCreateImageAtIndex(src,0,nil),
              (1...128).contains(img.width), (1...128).contains(img.height),
              CGImageSourceGetStatusAtIndex(src,0) == .statusComplete,
              let ctx=CGContext(data:out,width:img.width,height:img.height,bitsPerComponent:8,
                                bytesPerRow:4*img.width,space:rgba,bitmapInfo:bgra)
        else {return 0}
        ctx.interpolationQuality = .none
        ctx.setBlendMode(.copy)
        ctx.draw(img,in:CGRect(x:0,y:0,width:img.width,height:img.height))
        return 1
    }
}
enum LaunchError:Error { case runtime,entry,frames }
final class Runtime {
    private let call:Call
    private var pixels=[UInt8](repeating:0,count:360000)
    private let textures=NSCache<NSNumber,Texture>()
    private var json=[UInt8](repeating:0,count:65536)
    init(test:Bool,samples:Int?=nil) throws {
        let root=Bundle.main.resourceURL!
        let rt=root.appendingPathComponent("Runtime").path
        let dll=root.appendingPathComponent("Core/PetCore").path
        guard let lib=dlopen(rt+"/host/fxr/8.0.34/libhostfxr.dylib",RTLD_NOW|RTLD_LOCAL),
              let ini=dlsym(lib,"hostfxr_initialize_for_runtime_config"),
              let get=dlsym(lib,"hostfxr_get_runtime_delegate"),let close=dlsym(lib,"hostfxr_close")
        else {throw LaunchError.runtime}
        var ctx:OpaquePointer?
        var raw:UnsafeMutableRawPointer?
        var fn:UnsafeMutableRawPointer?
        let hr=rt.withCString{ path in
            (Bundle.main.executablePath ?? "").withCString { host in
                var parameters=(3*MemoryLayout<Int>.size,host,path)
                return withUnsafePointer(to:&parameters) {
                    unsafeBitCast(ini,to:Initialize.self)(dll+".runtimeconfig.json",UnsafeRawPointer($0),&ctx)
                }
            }
        }
        guard hr>=0,let ctx else{throw LaunchError.runtime}
        let state=unsafeBitCast(get,to:GetDelegate.self)(ctx,5,&raw)
        _=unsafeBitCast(close,to:CloseRuntime.self)(ctx)
        guard state==0, let raw,
              unsafeBitCast(raw,to:Load.self)(dll+".dll","Avatar.Mac, PetCore","Dispatch",UnsafeRawPointer(bitPattern:-1),nil,&fn)==0, let fn
        else {throw LaunchError.entry}
        call=unsafeBitCast(fn,to:Call.self)
        _=call(20,nil,0,unsafeBitCast(readPNG,to:UnsafeMutablePointer<UInt8>.self),0)
        var iconTarget=1.0
        _=call(20,&iconTarget,1,unsafeBitCast(readIconPNG,to:UnsafeMutablePointer<UInt8>.self),0)
        _=call(40,nil,0,unsafeBitCast(WindowExclusions.probeOwner,to:UnsafeMutablePointer<UInt8>.self),0)
        let path=test ? "" : FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask).first!.appendingPathComponent("MapleAvatarMac/social-v1.json").path
        let requested=test ? samples ?? 2 : UserDefaults.standard.integer(forKey:"robots")
        let n=(1...WalkPacket.maxPets).contains(requested) ? requested:2
        guard send(1,[Double(n)],path)>0 else {throw LaunchError.frames}
        DeviceEmoji.install(call)
    }
    @discardableResult func send(_ op:Int32,_ numbers:[Double]=[],_ input:String="")->Int32{
        var args=numbers
        var bytes=Array(input.utf8)
        defer { if !bytes.isEmpty { bytes.resetBytes(in:0..<bytes.count) } }
        let n=Int32(args.count),b=Int32(bytes.count)
        return call(op,&args,n,&bytes,b)
    }
    // A visible goal owns its picture. Never enter the walk texture cache.
    func partnerPicture(lane:Int,ticket:Int,generation:Int,key:String)->CGImage? {
        let limit=128,count=key.utf8.count,size=2+limit*limit*4
        guard (1...512).contains(count) else{return nil}
        var args=[Double(lane),Double(ticket),Double(generation),Double(count)]
        var bytes=[UInt8](repeating:0,count:size)
        defer {bytes.resetBytes(in:0..<size)}
        bytes.replaceSubrange(0..<count,with:key.utf8)
        guard call(175,&args,4,&bytes,Int32(size))==1 else{return nil}
        let width=Int(bytes[0]),height=Int(bytes[1])
        guard (1...limit).contains(width),(1...limit).contains(height),
              let provider=CGDataProvider(data:Data(bytes[2..<(2+width*height*4)]) as CFData) else{return nil}
        return CGImage(width:width,height:height,bitsPerComponent:8,bitsPerPixel:32,bytesPerRow:width*4,
                       space:rgba,bitmapInfo:CGBitmapInfo(rawValue:bgra),provider:provider,decode:nil,
                       shouldInterpolate:false,intent:.defaultIntent)
    }
    func frame(_ data:inout [Double]) -> Bool {
        let n=Int32(data.count)
        return call(3,&data,n,nil,0)>0
    }
    func cottagePixels(phase:Int?=nil)->Data? {
        guard phase.map({(0...3).contains($0)}) ?? true else{return nil}
        let size=PixelHome.byteCount
        var scene=Double(phase ?? 0)
        var pixels=Data(count:size)
        let copied=pixels.withUnsafeMutableBytes { buffer in
            let output=buffer.bindMemory(to:UInt8.self).baseAddress
            return phase==nil ? call(48,nil,0,output,Int32(size)):call(48,&scene,1,output,Int32(size))
        }
        return copied==1 ? pixels:nil
    }
    func roomFrame(work:CGRect,display:CGRect,side:Int,proposal:CGPoint?=nil)->CGRect? {
        var box:[Double]=[work.origin.x,work.origin.y,work.size.width,work.size.height,
                          display.origin.x,display.origin.y,display.size.width,display.size.height,Double(side)]
        if let proposal {box.append(proposal.x);box.append(proposal.y)}
        let count=Int32(box.count)
        guard call(51,&box,count,nil,0)==1 else{return nil}
        return CGRect(x:box[0],y:box[1],width:box[2],height:box[3])
    }
    func updateStatus()->UpdateProgress?{
        let size=Int(call(26,nil,0,&json,65536))
        guard size>0 else{return nil}
        return try? JSONDecoder().decode(UpdateProgress.self,from:Data(json.prefix(size)))
    }
    func snapshot()->Snapshot?{
        var cap=Int32(json.count)
        var size=Int(call(5,nil,0,&json,cap))
        // Several opened checklists can remain populated. Grow on demand
        // rather than dropping a six-pet update at the old two-pet limit.
        let maximum=WalkPacket.maxPets*1_048_576
        if size>json.count && size<=maximum {
            json=[UInt8](repeating:0,count:min(maximum,max(size,json.count*2)))
            cap=Int32(size)
            size=Int(call(5,nil,0,&json,cap))
        }
        guard size>0 && size<=json.count else{return nil}
        guard let state=try? JSONDecoder().decode(Snapshot.self,from:Data(json.prefix(size))),
              (1...WalkPacket.maxPets).contains(state.people.count),
              state.people.allSatisfy({(0..<WalkPacket.maxPets).contains($0.lane)}),
              Set(state.people.map(\.lane)).count==state.people.count else{return nil}
        // Seven walking poses per pet plus a small viewer/gesture reserve.
        let limit=8+7*max(2,state.people.count)
        if textures.countLimit != limit {
            textures.countLimit=limit; textures.totalCostLimit=limit*360000
        }
        return state
    }
    func texture(_ key:Double,_ lane:Int)->Texture? {
        guard key>0 else{return nil}
        let num=NSNumber(value:key)
        if let t=textures.object(forKey:num){return t}
        var l=Double(lane)
        guard call(4,&l,1,&pixels,360000)>0,let t=Texture(pixels) else{return nil}
        textures.setObject(t,forKey:num,cost:360000)
        return t
    }
    func clear(){textures.removeAllObjects()}
}
final class Texture: NSObject {
    let image:CGImage
    private let data:Data
    init?(_ pixels:[UInt8]){
        let raw=Data(pixels)
        guard let provider=CGDataProvider(data:raw as CFData),let img=CGImage(width:300,height:300,bitsPerComponent:8,bitsPerPixel:32,bytesPerRow:1200,space:rgba,bitmapInfo:CGBitmapInfo(rawValue:bgra),provider:provider,decode:nil,shouldInterpolate:false,intent:.defaultIntent) else{return nil}
        image=img;data=raw
    }
    func opaque(x:Int,y:Int)->Bool { x>=0 && x<300 && y>=0 && y<300 && data[(300*y+x)*4+3]>20 }
}
struct ChecklistRow:Decodable,Equatable {
    let icon,name,difficulty,tone,status,value,detail:String
    let fraction:Double?
    let iconSize:Int?
    var accessible:String {
        var seen=Set<String>()
        return [name,difficulty,value,detail,status].filter{!$0.isEmpty && seen.insert($0).inserted}.joined(separator:", ")
    }
}
struct ProgressLine:Decodable,Equatable {
    let title,label,summary,detail,tone:String
    var items:[ChecklistRow]?=nil
    var note:String?=nil
}
struct Pet:Decodable,Equatable {
    let name:String
    let lane,loaded,failed:Int
    let sample,current,walking,loading:Bool
    let problem:String
    var trait,speed,size,fps:Int
    var high:Bool
    var walk,jump,climb,life:Int
    let ticket:Int
    let world,job:String
    let level:Int?
    let menu:Bool
    let status:String
    let refreshing,refreshable,complete:Bool
    let rows:[ProgressLine]
    var blocked:Bool?=nil
    var partner:PartnerInfo?=nil
    var waitingForGame:Bool {walking && blocked==true}
}
struct PlayerPresence:Decodable,Equatable {
    let available:Bool
    let manual:Int
    let status:String
    let names:[String]
    var active:Bool {available && names.indices.contains(manual)}
}
struct PairInfo:Decodable,Equatable {
    let first,second,bond,range:Int
}
struct Snapshot:Decodable,Equatable {
    let availableUpdate:String?
    let portrait:[Int]
    let people:[Pet]
    var range,bond:Int
    let drag,trayNotice,rememberNewKey,saved,busy:Bool
    let message:String
    let names,motions:[String],counts:[Int]
    var presence:PlayerPresence?=nil
    var pairs:[PairInfo]=[]
    var speedPercent=100,sizePercent=80,homePercent=100,motionFps=8
    var useFaceEmotes=false
    var autoUpdate=false
}
