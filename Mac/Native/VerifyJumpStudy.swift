#if QA
import AppKit

// --qa 55 --two --jump-study --count 1 --quiet-scene [--record] <prefix>
// Showcase the default physical trajectory. Raise the frequency in settings
// and expose a rear window. Never set the walker, route, launch or clock.
final class JumpStudy {
    private var setup=false,ground=false,ledge=false,shown=false
    private var lastT=0.0,lastX=0.0,lastY=0.0,began=0.0,launchX=0.0,launchY=0.0
    private var peak=0.0,peakAt=0.0,entered=0.0,preSpeed=0.0
    private var priorX:Double?
    private var mode=0,frames=0

    private func end(_ q:Inspection,_ issue:String?=nil) {
        q.stop=true
        if let issue {print("jump-study FAIL",issue)}
        print("jump-study verdict",issue==nil && ground && ledge,"running",ground,"high",ledge)
        if #available(macOS 15.0,*),let film=q.movie as? Movie {film.end()}
        else {DispatchQueue.main.async{q.a.quit()}}
    }
    func tick(_ q:Inspection,_ t:Double) {
        let a=q.a,d=a.data
        guard a.testing,a.isolated,a.desktop.synthetic,!WindowRules.shared.persists,
            a.model.info.people.count==1,a.model.info.people[0].sample,
            let front=q.lake,let rear=q.hills,let work=a.desktop.work.first,
            work.width>940,work.height>680,d[57]==0 else{end(q,"isolated single actor required");return}
        if !setup {
            setup=true
            a.data.append(.nan) // QA-only lane 0 position before pixel rounding.
            a.conceal()
            q.wall.level=NSWindow.Level(rawValue:NSWindow.Level.normal.rawValue-2)
            for w in [front,rear] {w.orderOut(nil);w.styleMask = .borderless;w.hasShadow=false}
            a.model.select(0)
            a.model.edit {p in p.size=80;p.speed=100;p.walk=5;p.jump=5;p.high=true;p.climb=0;p.life=0}
            a.desktop.qaIdle=0
            a.desktop.nextRead=0
            return
        }
        if t>(Double(q.args[2]) ?? 55)-0.15 {end(q,"no complete trajectory");return}
        if ledge && t-entered>1 {end(q);return}
        guard d[0]>0,a.layers[0].host.isVisible,let rect=a.layers[0].sprite.hitBody else{return}
        if ground && !shown && t-entered>1 {
            shown=true
            let w=work.width,top=a.desktop.ceiling
            let shelf=CGRect(x:work.minX+w*0.22,y:work.maxY-410,width:w*0.56,height:330).integral
            let corner=CGRect(x:work.minX+24,y:work.minY+24,width:220,height:108)
            rear.setFrame(flip(shelf,top),display:true)
            front.setFrame(flip(corner,top),display:true)
            rear.order(.above,relativeTo:q.wall.windowNumber)
            front.makeKeyAndOrderFront(nil)
            front.order(.above,relativeTo:rear.windowNumber)
            a.desktop.qaFrontOwner=getpid()
            a.desktop.nextRead=0
            print("jump-study raised ledge",t,shelf)
        }
        let next=Int(d[18]),x=d[1],y=d[2],rawX=d[WalkPacket.size]
        guard rawX.isFinite,abs(x-rawX)<=1 else{end(q,"walk position disagrees with drawing");return}
        if next==3 || next==7 {
            if mode != next {
                began=lastT;launchX=lastX;launchY=lastY;peak=0;frames=0
                print("jump-study takeoff",began,"mode",next,"foot",launchX,launchY,"prior speed",preSpeed)
            }
            guard d[WalkPacket.inspect(0)]==6 else{end(q,"missing A06");return}
            if launchY-y>peak {peak=launchY-y;peakAt=t}
            if frames==0 && !ModeSceneCheck.hasInk(a.layers[0].sprite,rect) {end(q,"missing pixels");return}
            frames+=1
        } else if mode==3 || mode==7 {
            let dt=t-began
            print("jump-study landed",t,"duration",dt,"height",peak,"apex",peakAt-began,
                  "dx",x-launchX,"feet",x,y,"frames",frames)
            if mode==7 && !ground {
                guard next==5,frames>=10,abs(launchY-y)<2,
                      (0.64...0.76).contains(dt),abs(peak-139.8)<4,
                      abs(x-launchX-preSpeed*0.68265)<5,abs(x-launchX)>1 else{
                    end(q,"unexpected floor jump or lost stride");return
                }
                ground=true;entered=t
            }
            if mode==3 && shown && Int(d[21])==rear.windowNumber {
                guard next==5,frames>=10,abs(launchY-y-410)<2,peak>launchY-y+55,
                      peak<launchY-y+93 else{end(q,"wrong clearance or arrival");return}
                ledge=true;entered=t
            }
        } else if t>lastT {
            // Momentum belongs to the final tick, including a partial first
            // step after a rest. Keep the screen-space landing check above.
            if let previous=priorX {preSpeed=(rawX-previous)/(t-lastT)}
        }
        priorX=rawX
        mode=next;lastT=t;lastX=x;lastY=y
    }
}
#endif
