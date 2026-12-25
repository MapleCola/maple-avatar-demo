// Executed from the installed app. No path or command comes from the network.
import AppKit
import Darwin

let fm=FileManager.default
let args=CommandLine.arguments
let parent=getppid()
let leaf=".maple-pet-"
guard args.count==4,args[1].hasPrefix(leaf),args[1].count==leaf.count+32,
      args[1].dropFirst(leaf.count).allSatisfy({$0.isHexDigit}),parent>1 else{exit(1)}
let id=String(args[1].dropFirst(leaf.count))
let version=args[2]
let sample=args[3]=="sample"
func executable(_ pid:pid_t)->URL? {
    var buf=[CChar](repeating:0,count:4096)
    guard proc_pidpath(pid,&buf,UInt32(buf.count))>0 else{return nil}
    return URL(fileURLWithPath:String(cString:buf)).resolvingSymlinksInPath()
}
guard let me=executable(getpid()) else{exit(1)}
let app=me.deletingLastPathComponent().deletingLastPathComponent().deletingLastPathComponent()
let stage=app.deletingLastPathComponent().appendingPathComponent(args[1],isDirectory:true)
let next=stage.appendingPathComponent("메이플 파트너.app",isDirectory:true)
let receipt=stage.appendingPathComponent("ready")
guard app.pathExtension=="app",executable(parent)?.path==app.appendingPathComponent("Contents/MacOS/MapleAvatar").path,
      next.resolvingSymlinksInPath().path==next.path,!fm.fileExists(atPath:receipt.path),
      let info=NSDictionary(contentsOf:next.appendingPathComponent("Contents/Info.plist")),
      info["CFBundleIdentifier"] as? String=="local.maplecola.AvatarWalkMac",
      info["CFBundleExecutable"] as? String=="MapleAvatar",
      info["CFBundleShortVersionString"] as? String==version,
      fm.isExecutableFile(atPath:next.appendingPathComponent("Contents/MacOS/MapleAvatar").path),
      fm.isExecutableFile(atPath:next.appendingPathComponent("Contents/Helpers/MapleUpdate").path)
else{exit(1)}

let verify=Process()
verify.executableURL=URL(fileURLWithPath:"/usr/bin/codesign")
verify.arguments=["--verify","--deep","--strict",next.path]
verify.standardOutput=FileHandle.nullDevice
do {try verify.run();verify.waitUntilExit()}catch{exit(1)}
guard verify.terminationStatus==0,getppid()==parent else{exit(1)}
FileHandle.standardOutput.write(Data([1]))
for _ in 0..<300 {
    if getppid() != parent {break}
    usleep(100_000)
}
guard getppid() != parent else{exit(1)}

// RENAME_SWAP keeps the old app intact on the same volume until the new UI is ready.
func swap()->Bool { renamex_np(app.path,next.path,UInt32(RENAME_SWAP))==0 }
func launch(_ options:[String])->NSRunningApplication? {
    let config=NSWorkspace.OpenConfiguration()
    config.arguments=options+(sample ? ["--sample","--pair"]:[])
    config.createsNewApplicationInstance=true
    var done=false
    var child:NSRunningApplication?
    NSWorkspace.shared.openApplication(at:app,configuration:config){ instance,_ in
        DispatchQueue.main.async {child=instance;done=true}
    }
    let until=Date().addingTimeInterval(40)
    while !done && Date()<until {RunLoop.current.run(until:Date().addingTimeInterval(0.1))}
    // A pending macOS approval dialog may still open the app. Keep both copies.
    if !done {exit(2)}
    return child
}
// Only the known inactive app is recycled. Never recursively delete the install directory.
func recycleInactiveApp(){
    try? fm.trashItem(at:next,resultingItemURL:nil)
    try? fm.removeItem(at:receipt)
    _ = rmdir(stage.path)
}
func restore(){
    recycleInactiveApp()
    _=launch(["--update-reverted"])
}
guard swap() else{restore();exit(1)}
if let child=launch(["--update-receipt",id]) {
    for _ in 0..<300 {
        if child.isTerminated {break}
        if (try? String(contentsOf:receipt,encoding:.utf8))==version {
            recycleInactiveApp()
            exit(0)
        }
        usleep(100_000)
    }
    // Don't replace the app underneath a live process if startup is still pending.
    if !child.isTerminated {exit(2)}
}
if swap(){restore()}
exit(1)
