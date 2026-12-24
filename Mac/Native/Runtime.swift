import AppKit
import ImageIO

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
enum LaunchError:Error { case runtime,entry,frames }
final class Runtime {
    private let call:Call
    private var pixels=[UInt8](repeating:0,count:360000)
    private let textures=NSCache<NSNumber,Texture>()
    private var json=[UInt8](repeating:0,count:65536)
    init(test:Bool) throws {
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
        _=call(40,nil,0,unsafeBitCast(WindowExclusions.probeOwner,to:UnsafeMutablePointer<UInt8>.self),0)
        textures.countLimit=22; textures.totalCostLimit=22*360000
        let path=FileManager.default.urls(for:.applicationSupportDirectory,in:.userDomainMask).first!.appendingPathComponent("MapleAvatarMac/social-v1.json")
        let n = test ? 2 : UserDefaults.standard.integer(forKey:"robots")==1 ? 1:2
        guard send(1,[Double(n)],test ? "":path.path)>0 else {throw LaunchError.frames}
    }
    @discardableResult func send(_ op:Int32,_ numbers:[Double]=[],_ input:String="")->Int32{
        var args=numbers
        var bytes=Array(input.utf8)
        defer { if !bytes.isEmpty { bytes.resetBytes(in:0..<bytes.count) } }
        let n=Int32(args.count),b=Int32(bytes.count)
        return call(op,&args,n,&bytes,b)
    }
    func frame(_ data:inout [Double]) -> Bool {
        let n=Int32(data.count)
        return call(3,&data,n,nil,0)>0
    }
    func updateStatus()->UpdateProgress?{
        let size=Int(call(26,nil,0,&json,65536))
        guard size>0 else{return nil}
        return try? JSONDecoder().decode(UpdateProgress.self,from:Data(json.prefix(size)))
    }
    func snapshot()->Snapshot?{
        var cap=Int32(json.count)
        var size=Int(call(5,nil,0,&json,cap))
        if size>json.count && size<=1_048_576 {
            json=[UInt8](repeating:0,count:size)
            cap=Int32(size)
            size=Int(call(5,nil,0,&json,cap))
        }
        guard size>0 && size<=json.count else{return nil}
        return try? JSONDecoder().decode(Snapshot.self,from:Data(json.prefix(size)))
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
    var waitingForGame:Bool {walking && blocked==true}
}
struct PlayerPresence:Decodable,Equatable {
    let available:Bool
    let manual:Int
    let status:String
    let names:[String]
    var active:Bool {available && names.indices.contains(manual)}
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
}
