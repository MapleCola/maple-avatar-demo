import AppKit

struct WindowChoice:Identifiable {
    let id:Int
    let appKey:String, name:String
    let x:Int, y:Int, width:Int, height:Int
    let isMaple:Bool
}

// App metadata only, never the window title. A Wine process in Nexon's
// official Mac bundle can have a different name from the game it hosts.
struct WindowOwner {
    private static let mapleID="com.nexon.maplestory.kr.v1"
    private static let mapleRoot="/Library/Application Support/Nexon/Maple/MapleStory.app/Contents/"
    private static let gameNames:Set<String>=["maplestory","maplestory.exe","메이플스토리"]
    let appKey:String, name:String
    let official:Bool, isMaple:Bool

    init(bundle:String,executable:URL?,label:String,owner:String) {
        let id=bundle.lowercased()
        let file=executable?.lastPathComponent ?? ""
        official=id==Self.mapleID || executable?.standardizedFileURL.path.hasPrefix(Self.mapleRoot)==true
        isMaple=official || [file,label,owner].contains { Self.gameNames.contains($0.lowercased()) }
        name=official ? "MapleStory" : [label,owner,file,id].first(where:{!$0.isEmpty}) ?? ""
        appKey=official ? Self.mapleID : [id,file,owner,label].first(where:{!$0.isEmpty})?.lowercased() ?? ""
    }

    init(pid:pid_t,owner:String) {
        let app=NSRunningApplication(processIdentifier:pid)
        self.init(bundle:app?.bundleIdentifier ?? "",executable:app?.executableURL,
                  label:app?.localizedName ?? "",owner:owner)
    }
}

enum WindowExclusions {
    private(set) static var revision=0
    private(set) static var blockGame=true
    private static var apps=Set<String>()
    private static var windows=[Int:pid_t]()
    // Bound the render-time cache to decisions, not names, paths or a list of apps.
    private static var cache=[pid_t:(until:Double,manual:Bool,game:Bool)]()

    // Geometry beyond the normal desktop budget may use already-known
    // owner rules, but must not fan out into extra process/window probes.
    static func knownProtection(_ id:Int,owner:pid_t,now:Double)->(manual:Bool,game:Bool) {
        if let saved=windows[id],saved != owner {windows[id]=0}
        let picked=windows[id]==owner
        guard let known=cache[owner],known.until>now else{return (picked,false)}
        return (picked || known.manual,known.game)
    }

    // Query only this ID, including minimized and off-screen windows.
    // An empty result means closed. A failed lookup must preserve a pause.
    static let probeOwner:@convention(c)(CGWindowID)->pid_t = { id in
        WindowExclusions.owner(of:Int(id)) ?? -1
    }
    static func windowInfo(_ id:CGWindowID)->[[String:Any]]? {
        guard id != kCGNullWindowID else{return nil}
        // Core Graphics expects raw CGWindowID values, not NSNumber objects.
        var raw=UnsafeRawPointer(bitPattern:UInt(id))
        guard let ids=CFArrayCreate(nil,&raw,1,nil) else{return nil}
        return CGWindowListCreateDescriptionFromArray(ids) as? [[String:Any]]
    }
    static func windowInfo(_ numbers:[CGWindowID])->[[String:Any]]? {
        guard !numbers.isEmpty,!numbers.contains(kCGNullWindowID) else{return nil}
        if numbers.count==1 {return windowInfo(numbers[0])}
        var raw=numbers.map {UnsafeRawPointer(bitPattern:UInt($0))}
        guard let ids=CFArrayCreate(nil,&raw,numbers.count,nil) else{return nil}
        return CGWindowListCreateDescriptionFromArray(ids) as? [[String:Any]]
    }
    static func retire(_ id:Int,owner:pid_t) {
        if windows[id]==owner {windows[id]=0}
    }
    private static func owner(of id:Int)->pid_t? {
        guard let number=CGWindowID(exactly:id),let info=windowInfo(number) else{return nil}
        if info.isEmpty {return 0}
        guard let item=info.first(where:{$0[kCGWindowNumber as String] as? Int==id}),
              let pid=item[kCGWindowOwnerPID as String] as? pid_t,pid>0 else{return nil}
        return pid
    }
    static func isOpen(_ id:Int)->Bool {
        guard let pid=owner(of:id) else{return windows[id] != nil}
        return pid>0 && (windows[id]==nil || windows[id]==pid)
    }
    static func apply(blockMaple:Bool,appKeys:[String],windowIds:[Int]) {
        var next=[Int:pid_t]()
        // Remember invalid selections until the picker removes them. Another
        // settings edit must not re-bind a closed window ID to a new owner.
        for id in windowIds {
            let pid=owner(of:id) ?? windows[id] ?? 0
            next[id]=(windows[id] ?? pid)==pid ? pid : 0
        }
        windows=next
        blockGame=blockMaple
        apps=Set(appKeys.filter{!$0.isEmpty}.map{$0.lowercased()})
        cache.removeAll(keepingCapacity:true)
        revision+=1
    }
    static func excludes(_ app:WindowOwner)->Bool {
        (blockGame && app.isMaple) || apps.contains(app.appKey)
    }
    // The game's visual cover is independent of the climbing preference.
    static func classify(_ item:[String:Any],id:Int,now:Double)->(excluded:Bool,game:Bool) {
        let rule=policy(item,id:id,now:now)
        return (rule.excluded,rule.game)
    }
    static func policy(_ item:[String:Any],id:Int,now:Double)->(excluded:Bool,game:Bool,manual:Bool) {
        guard let pid=item[kCGWindowOwnerPID as String] as? pid_t,pid>0 else{return (false,false,false)}
        // Never rebind a session rule after observing a different owner.
        if let saved=windows[id],saved != pid {windows[id]=0}
        if cache[pid].map({now >= $0.until}) ?? true {
            let app=WindowOwner(pid:pid,owner:item[kCGWindowOwnerName as String] as? String ?? "")
            if cache.count>=256 {cache.removeAll(keepingCapacity:true)}
            cache[pid]=(now+2,apps.contains(app.appKey),app.isMaple)
        }
        let value=cache[pid]!
        let manual=windows[id]==pid || value.manual
        return (manual || (blockGame && value.game),value.game,manual)
    }

    // Separate on-demand picker. Include windows already excluded, even if a
    // fullscreen window in front would end the normal ledge scan.
    static func candidates()->[WindowChoice] {
        let list=CGWindowListCopyWindowInfo([.optionOnScreenOnly,.excludeDesktopElements],kCGNullWindowID) as? [[String:Any]] ?? []
        var owners=[pid_t:WindowOwner]()
        var result=[WindowChoice]()
        for item in list.prefix(256) {
            guard item[kCGWindowLayer as String] as? Int==0,
                  let id=item[kCGWindowNumber as String] as? Int,
                  let pid=item[kCGWindowOwnerPID as String] as? pid_t, pid != getpid(),
                  (item[kCGWindowAlpha as String] as? Double ?? 1)>=0.04,
                  let rect=item[kCGWindowBounds as String] as? NSDictionary,
                  let r=CGRect(dictionaryRepresentation:rect), r.width>12, r.height>12
            else {continue}
            let app=owners[pid] ?? WindowOwner(pid:pid,owner:item[kCGWindowOwnerName as String] as? String ?? "")
            owners[pid]=app
            result.append(WindowChoice(id:id,appKey:app.appKey,name:app.name,
                x:Int(r.minX),y:Int(r.minY),width:Int(r.width),height:Int(r.height),isMaple:app.isMaple))
            if result.count==64 {break}
        }
        return result
    }
}
