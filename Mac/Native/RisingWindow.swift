import AppKit

// Geometry only. The usual desktop scan must see a Dock panel at the
// work-area floor before this can ask about one specific window again.
struct RisingWindow {
    struct Panel {
        let id:Int,owner:pid_t,level:Int,work:CGRect
        var rect:CGRect
    }
    private var panel:Panel?
    private var first:CGPoint?,second:CGPoint?
    private var deadline=0.0,next=0.0,observed=0.0
    private var lastCost=0.0,olderCost=0.0
    private var still=0
    private var eligible=false,moved=false
    var id:Int {panel?.id ?? 0}
    var cover:CGRect? {panel?.rect}
    #if QA
    var qaWindow:Int?
    var isolated:Bool {qaWindow != nil}
    private(set) var qaFastReads=0,qaRises=0
    private(set) var qaSlow=false
    var qaTracking:Bool {deadline>0}
    #else
    var isolated:Bool {false}
    #endif

    mutating func feet(_ data:[Double]) {
        func foot(_ k:Int)->CGPoint? {
            guard data.count>k+18,data[k]>0,data[k+18]==0 else{return nil}
            return CGPoint(x:data[k+1],y:data[k+2])
        }
        first=foot(0);second=foot(24)
    }

    private static func atBottom(_ r:CGRect,_ work:CGRect)->Bool {
        r.width>=180 && r.height>=44 && r.minX>=work.minX-24 && r.maxX<=work.maxX+24 &&
        r.maxY>=work.maxY-12 && r.minY<work.maxY && r.minY>work.minY+32
    }
    func candidate(_ item:[String:Any],_ id:Int,_ level:Int,_ r:CGRect,_ work:CGRect)->Panel? {
        guard id>0,level>=Int(CGWindowLevelForKey(.dockWindow)),Self.atBottom(r,work),
              let pid=item[kCGWindowOwnerPID as String] as? pid_t,pid>0 else{return nil}
        #if QA
        if let qaWindow {
            guard id==qaWindow,pid==getpid() else{return nil}
            return Panel(id:id,owner:pid,level:level,work:work,rect:r)
        }
        #endif
        guard pid != getpid(),NSRunningApplication(processIdentifier:pid)?.bundleIdentifier=="com.apple.dock"
        else{return nil}
        return Panel(id:id,owner:pid,level:level,work:work,rect:r)
    }

    // A fully open, static panel only clips the drawing. No timer or global
    // lookup is started. Only a partially exposed edge under a foot qualifies.
    mutating func scan(_ found:Panel?,_ now:Double,_ resting:Bool) {
        guard let found else{close();return}
        if let old=panel,old.id==found.id,old.owner==found.owner,old.level==found.level {
            if old.work != found.work || resting {stop()}
            measure(found,now)
            return
        }
        let r=found.rect,floor=found.work.maxY
        func under(_ p:CGPoint?)->Bool {
            guard let p else{return false}
            return abs(p.y-floor)<=12 && p.x>=r.minX && p.x<=r.maxX
        }
        close()
        panel=found;observed=now
        if !resting && floor-r.minY<=12 && (under(first) || under(second)) {
            eligible=true;deadline=now+0.4;next=now+0.022
        }
    }
    private mutating func stop() {deadline=0;eligible=false}
    private mutating func close() {
        stop();panel=nil;still=0;moved=false;lastCost=0;olderCost=0
    }
    private mutating func measure(_ found:Panel,_ now:Double) {
        guard let old=panel else{return}
        let delta=old.rect.minY-found.rect.minY
        if delta < -1 || abs(old.rect.midX-found.rect.midX)>12 || now-observed>0.22 {stop()}
        if deadline>0 {
            if delta>=1 {
                still=0;moved=true
                #if QA
                qaRises+=1
                #endif
            } else if now-observed>=0.02 {still+=1}
            if now+0.000001>=deadline || still>=2 {deadline=0;eligible=moved}
        }
        panel=found;observed=now;next=now+0.022
    }

    // At most two stationary samples. A real rise can use the remainder of
    // the same 400 ms budget. The render loop is the only scheduler.
    mutating func poll(_ now:Double)->Bool {
        guard var old=panel,deadline>0 else{return false}
        // Accept the last 400 ms frame, including a little timer jitter.
        // Otherwise its final upward step could reach the next slow scan.
        guard now<=deadline+0.010 else{deadline=0;eligible=moved;return !moved}
        guard now>=next,let number=CGWindowID(exactly:old.id) else{return false}
        #if QA
        qaFastReads+=1
        #endif
        let start=CACurrentMediaTime()
        let rows=WindowExclusions.windowInfo(number)
        let cost=CACurrentMediaTime()-start
        guard let rows else{stop();return true}
        guard let item=rows.first,item[kCGWindowNumber as String] as? Int==old.id,
              item[kCGWindowOwnerPID as String] as? pid_t==old.owner,
              item[kCGWindowLayer as String] as? Int==old.level,
              item[kCGWindowIsOnscreen as String] as? Bool==true,
              (item[kCGWindowAlpha as String] as? Double ?? 1)>=0.04,
              let bounds=item[kCGWindowBounds as String] as? NSDictionary,
              let r=CGRect(dictionaryRepresentation:bounds),Self.atBottom(r,old.work)
        else {close();return true}
        old.rect=r
        if cost>=0.012 || cost+lastCost+olderCost>=0.020 {
            stop()
            #if QA
            qaSlow=true
            #endif
        }
        olderCost=lastCost;lastCost=cost
        measure(old,now)
        return true
    }

    // Only this panel's ID, actual bounds, observation time and fit flag.
    var packet:[Double] {
        guard let p=panel else{return []}
        let r=p.rect
        return [Double(p.id),r.minX,r.minY,r.width,r.height,observed,eligible ? 1:0]
    }
}
