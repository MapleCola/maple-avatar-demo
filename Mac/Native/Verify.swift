#if QA
import AppKit
import QuartzCore
final class Inspection {
    unowned let a:WalkApp
    var wall:NSWindow!, lake:NSWindow!, hills:NSWindow?
    var began=0.0, stop=false, last = -1, ticks=0
    var cpu=clock()
    let args=CommandLine.arguments
    var movie:AnyObject?
    var modes=[Set<Int>(),Set<Int>()]
    var rests=[Set<Int>(),Set<Int>()]
    var seats=[0,0]
    var flags=[-1,-1]
    let dest:URL
    init(_ a:WalkApp) {self.a=a;dest=URL(fileURLWithPath:CommandLine.arguments.last!)}
    func setup(){
        setbuf(stdout,nil)
        let work=NSScreen.screens[0].visibleFrame
        print("screen",work,"pid",getpid())
        wall=NSWindow(contentRect:work,styleMask:.borderless,backing:.buffered,defer:false)
        let sky=Painted();sky.sky=true;wall.contentView=sky;wall.isReleasedWhenClosed=false
        wall.animationBehavior = .none;wall.orderFrontRegardless()
        a.desktop.wall=wall.windowNumber;a.desktop.qaIdle=0
        let dual=args.contains("--two")
        let f=dual ? CGRect(x:work.minX+work.width*0.08,y:work.minY+32,width:work.width*0.40,height:work.height*0.40).integral :
            CGRect(x:work.minX+work.width*0.24,y:work.minY+18,width:work.width*0.52,height:work.height*0.335).integral
        lake=NSWindow(contentRect:f,styleMask:[.titled,.resizable,.closable,.miniaturizable],backing:.buffered,defer:false)
        lake.title="저녁 호수";lake.contentView=Painted();lake.isReleasedWhenClosed=false
        if dual {
            let g=CGRect(x:work.minX+work.width*0.55,y:work.minY+work.height*0.14,width:work.width*0.38,height:work.height*0.54).integral
            let view=Painted();view.alternate=true
            let w=NSWindow(contentRect:g,styleMask:lake.styleMask,backing:.buffered,defer:false)
            w.title="여름 언덕";w.contentView=view;w.isReleasedWhenClosed=false;w.animationBehavior = .none
            hills=w
        }
        lake.animationBehavior = .none;a.panel.animationBehavior = .none
        a.panel.setFrameOrigin(CGPoint(x:work.midX-367,y:work.midY-a.panel.frame.height/2+28))
        if args.contains("--record"),#available(macOS 15.0,*) {
            let recorder=Movie();movie=recorder
            DispatchQueue.main.asyncAfter(deadline:.now()+0.65){Task{@MainActor in await recorder.start(self.dest.appendingPathExtension("mp4"))}}
        }
        DispatchQueue.main.asyncAfter(deadline:.now()+(Double(args[2]) ?? 10)+15){NSApp.terminate(nil)}
    }
    func shot(_ v:NSView,_ name:String){
        let b=v.bounds
        if let rep=v.bitmapImageRepForCachingDisplay(in:b){
            v.cacheDisplay(in:b,to:rep)
            try? rep.representation(using:.png,properties:[:])?.write(to:dest.appendingPathExtension(name+".png"))
        }
    }
    var pointer:CGPoint?
    var phase=0.0
    var process=0.0
    var reads=0
    var count=0
    func measure(_ t:Double,_ label:String) {
        let c=Double(clock())/Double(CLOCKS_PER_SEC)
        var stats=rusage();getrusage(RUSAGE_SELF,&stats)
        var vm=task_vm_info_data_t()
        let memoryCount=MemoryLayout<task_vm_info_data_t>.stride/MemoryLayout<integer_t>.stride
        var size=mach_msg_type_number_t(memoryCount)
        let rc=withUnsafeMutablePointer(to:&vm){ ptr in
            ptr.withMemoryRebound(to:integer_t.self,capacity:memoryCount){
                task_info(mach_task_self_,task_flavor_t(TASK_VM_INFO),$0,&size)
            }
        }
        if rc==KERN_SUCCESS {print("memory",label,Double(vm.phys_footprint)/1048576,"MiB")}
        if phase>0{print("PROFILE",label,"sec",t-phase,"CPU%",100*(c-process)/(t-phase),"scans",a.desktop.scans-reads,"ticks",ticks-count,"maxRSS MiB",Double(stats.ru_maxrss)/1048576)}
        reads=a.desktop.scans;count=ticks;phase=t;process=c
    }
    func mouse(_ kind:NSEvent.EventType,_ point:CGPoint){
        let o=a.layers[0]
        let local=o.host.convertPoint(fromScreen:CGPoint(x:point.x,y:topY()-point.y))
        let e=NSEvent.mouseEvent(with:kind,location:local,modifierFlags:[],timestamp:CACurrentMediaTime(),windowNumber:o.host.windowNumber,context:nil,eventNumber:1,clickCount:1,pressure:1)!
        switch kind {
        case .leftMouseDown:o.sprite.mouseDown(with:e)
        case .leftMouseDragged:o.sprite.mouseDragged(with:e)
        default:o.sprite.mouseUp(with:e)
        }
    }
    func drag(_ t:Double){
        let d=a.data
        if t>=1.1 && t<2 && pointer==nil && d[9]>0 {
            let p=CGPoint(x:d[1],y:d[2]-32*d[3])
            let o=a.layers[0]
            mouse(.leftMouseDown,p)
            if o.sprite.held {pointer=p;print("press",p)}
        } else if let p=pointer {
            if t<2.45 {
                let f=min(1,max(0,(t-1.1)/1.1))
                mouse(.leftMouseDragged,CGPoint(x:p.x-435*f,y:p.y-260*sin(f*Double.pi*0.75)))
            }else{
                print("held",d[18],d[1],d[2]);mouse(.leftMouseUp,p);pointer=nil
            }
        }
    }
    func check(_ now:Double){
        guard !stop else{return}
        if #available(macOS 15.0,*),let movie=movie as? Movie,!movie.started{return}
        if began==0 {began=now;cpu=clock()}
        let t=now-began
        ticks+=1
        let d=a.data
        for i in 0..<2 where d[24*i]>0{
            modes[i].insert(Int(d[24*i+18]));rests[i].insert(Int(d[24*i+20]))
            if d[24*i+16] != 0 {seats[i]+=1}
            let b=24*i
            let flag=Int(d[b+18])*10000 + Int(d[b+20])*100 + Int(d[b+16]) + 2*Int(d[b+17]) + 4*Int(d[b+19]) + 8*Int(d[b+10])
            if flag != flags[i] {
                flags[i]=flag
                print("event",String(format:"%.3f",t),i,[18,20,16,17,19,10,21].map{Int(d[b+$0])})
            }
        }
        if t >= Double(args[2])! {
            stop=true
            print("duration",t,"ticks",ticks,"scans",a.desktop.scans,"cpu",Double(clock()-cpu)/Double(CLOCKS_PER_SEC),"modes",modes,"acts",rests,"seated",seats,"counts",Array(d[53...57]))
            if #available(macOS 15.0,*),let movie=movie as? Movie {movie.end()}else{DispatchQueue.main.async{NSApp.terminate(nil)}}
            return
        }
        if args.contains("--profile") || args.contains("--drag") {drag(t)}
        if last==Int(t){return};last=Int(t)
        print(last,"win",a.desktop.frontCount,a.hz,"xy mode pose ledge", [1,2,18,20,21,25,26,42,44,45,53,54,55,57].map{Int(d[$0])})
        if last==1 {print("frames",a.model.info.people.map{$0.loaded},a.model.info.motions.count,"drag",a.model.info.drag,"ids",a.desktop.inspector,lake.windowNumber)}
        if args.contains("--profile") {
            switch last{
            case 3: a.hide();lake.makeKeyAndOrderFront(nil)
            case 5: measure(t,"start")
            case 21: measure(t,"active");a.desktop.qaIdle=61
            case 23: measure(t,"rest-transition")
            case 33: measure(t,"rest");a.model.all(false)
            case 35: measure(t,"stop-transition")
            case 41: measure(t,"stopped");a.desktop.qaIdle=0;a.model.all(true)
            case 42: print("resumed",d[0],d[24],d[57])
            default:break
            }
        }else if args.contains("--inspect"){
            switch last {
            case 1:shot(a.panel.contentView!,"walk");shot(a.layers[0].sprite,"bot");a.model.page=1
            case 3:shot(a.panel.contentView!,"motion")
            case 6:print("viewer",d[48],a.model.info.people.map{$0.loaded});a.model.page=2;a.model.edit{$0.badges=7}
            case 7:print("badge",a.layers[0].badgeValue);shot(a.panel.contentView!,"tasks");a.model.page=3
            case 8:shot(a.panel.contentView!,"account");a.model.samples(1)
            case 9:print("one",d[0],d[24]);a.model.samples(2)
            case 10:print("two",d[0],d[24]);a.hide();lake.makeKeyAndOrderFront(nil)
            default: break
            }
        }else if last==4 {a.hide();hills?.orderFrontRegardless();lake.makeKeyAndOrderFront(nil)}
    }
}
#endif
