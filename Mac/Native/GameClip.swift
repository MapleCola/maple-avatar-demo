import CoreGraphics

// Top-left points in the same coordinate space as the walking engine.
// No images, window titles or character recognition are involved.
enum GameClip {
    struct Token:Hashable {
        let id:Int,owner:Int32
    }
    struct Window:Equatable {
        let id:Int
        let owner:Int32
        var frame:CGRect
        let game:Bool
        var normal=true
        var excluded=false
        var displayLevel=true
        // Extra geometry never becomes a ledge, menu choice or target restore.
        var coverOnly=false
        var token:Token {Token(id:id,owner:owner)}
    }

    struct Scene {
        var windows=[Window]()
        private(set) var coverWindows=[Window]()
        private(set) var homeCover=[CGRect]()
        private(set) var pointerCover:[CGRect]?=[]
        var gameCover=[CGRect]()
        var work=[CGRect]()
        var displays=[CGRect]()
        private(set) var fixedCover=[CGRect]()
        private(set) var baseCover=[CGRect]()
        private(set) var activity:Token?
        private(set) var foreground:Token?
        private var maximized=Set<Token>()
        var revision=0
        var touched:Token?
        var activated:Token?

        mutating func protect(_ token:Token?) {
            guard activity != token else{return}
            activity=token
            update(coverWindows,foreground:foreground)
        }
        func protected(_ window:Window)->Bool {window.game || window.token==activity || window.token==foreground}

        mutating func update(_ stack:[Window],clickedID:Int?=nil,activeOwner:Int32?=nil,foreground requested:Token?=nil) {
            revision+=1
            coverWindows=stack
            windows=stack.contains(where:{$0.coverOnly}) ? stack.filter{!$0.coverOnly}:stack
            gameCover=GameClip.visibleGames(stack,activity:activity)
            // An exclusion always covers its whole rectangle. A work-area
            // filling app also covers the Dock and menu bar on that display.
            // Keep these masks independent of the visible window fragments
            // so a smaller window in front cannot punch a hole through them.
            var masks=[CGRect]()
            maximized.removeAll(keepingCapacity:true)
            foreground=nil
            for window in stack where window.displayLevel {
                if window.token==requested && !window.frame.isEmpty {foreground=window.token}
                for i in work.indices where !work[i].isEmpty && window.frame.contains(work[i]) {
                    maximized.insert(window.token)
                    let screen=displays.indices.contains(i) ? displays[i]:work[i]
                    if !masks.contains(screen) {masks.append(screen)}
                }
            }
            // A room sits behind every raw frame, even the covered portion
            // of a selected window. Include the Dock/menu expansion too.
            homeCover=stack.map(\.frame)+masks
            // The active document takes precedence over all ordinary rules,
            // even on a higher ledge or when a helper floats above the document.
            for window in stack where (window.excluded || window.token==foreground) && !window.frame.isEmpty {
                if !masks.contains(where:{$0.contains(window.frame)}) {masks.append(window.frame)}
            }
            fixedCover=masks
            baseCover=masks.isEmpty ? gameCover:masks+gameCover
            pointerCover=GameClip.pointerRegions(baseCover,fixed:masks)
            touched=clickedID.flatMap { id in windows.first(where:{$0.id==id})?.token }
            activated=activeOwner.flatMap { owner in windows.first(where:{$0.normal && $0.owner==owner})?.token }
        }

        func temporary(_ window:Window)->Bool {
            // The foreground has its own fixed mask. Track an ordinary
            // crossing underneath it until the walker clears the window.
            window.normal && !window.game && window.token != activity && !window.excluded &&
            (maximized.isEmpty || !maximized.contains(window.token))
        }
    }

    struct Room {
        let left:CGFloat,right:CGFloat
        func hasExit(_ frame:CGRect)->Bool {frame.minX>=left || frame.maxX<=right}
    }

    // The support packet also carries the destination of a ladder or rope.
    // A reservation or an airborne target does not set the pet's depth.
    static func onLedge(_ support:Int,ground:Double,mode:Double,guide:Double)->Bool {
        guard support>0,ground==Double(support),guide==0 else{return false}
        // TravelMode.Walking, Riding, Prepare and Land in Windows/Transit.cs.
        return mode==0 || mode==1 || mode==2 || mode==5
    }

    struct PopupRide {
        private var source=0
        mutating func masks(_ id:Int,riding:Int,held:Bool)->Bool {
            // A direct grab can outlive the riding pose. Only the popup we
            // stood on gets out of the way until release.
            if !held {source=riding}
            if source != id {source=0}
            return source==0
        }
    }

    // A normal window can cover a pet once when *the window* comes forward.
    // Leaving that window consumes the event, independently for each pet.
    struct Passage {
        private var last=[Window]()
        private var priorBody=CGRect.null
        private var revision:Int?
        private var behind=Set<Token>()

        // A stationary pet can be clipped at the feet by the very window
        // the user just placed. A second cover or a game always takes priority.
        func partialCover(_ scene:Scene,body:CGRect)->Int {
            guard behind.count==1,let one=behind.first,
                  !scene.fixedCover.contains(where:{!$0.intersection(body).isEmpty}) else{return 0}
            for window in scene.coverWindows {
                if scene.protected(window) && !window.frame.intersection(body).isEmpty {return 0}
                if window.token==one && window.frame.contains(body) {return 0}
            }
            return one.id
        }

        mutating func regions(_ scene:Scene,body:CGRect,support:Int,held:Bool,onLedge:Bool=true,
                              room:Room?=nil,behindWithoutExit:Bool=true)->[CGRect] {
            defer {last=scene.windows;priorBody=body;revision=scene.revision}
            guard !held,!body.isEmpty else {behind.removeAll();return scene.baseCover}
            // Only ordinary windows in front of the current ledge can cover
            // its walker. Use the full stack for protected masks and whenever
            // the support is unknown, including the floor and aerial travel.
            let depth=onLedge && support>0 ? scene.windows.firstIndex(where:{$0.id==support}):nil
            let candidates=scene.windows[..<(depth ?? scene.windows.endIndex)]
            let screen=scene.work.first(where:{$0.contains(CGPoint(x:body.midX,y:body.midY))})
            func canExit(_ window:Window)->Bool {
                if let screen,window.frame.contains(screen) {return false}
                if let room {return room.hasExit(window.frame)}
                guard let screen else{return true}
                return window.frame.minX-screen.minX>=body.width || screen.maxX-window.frame.maxX>=body.width
            }
            if !behind.isEmpty {
                behind=Set(candidates.filter {
                    scene.temporary($0) && behind.contains($0.token) && $0.id != support && !body.intersection($0.frame).isEmpty &&
                    (behindWithoutExit || canExit($0))
                }.map(\.token))
            }
            let changed=revision != nil && revision != scene.revision && !priorBody.isEmpty
            if changed || behindWithoutExit {
                for (index,window) in candidates.enumerated()
                    where scene.temporary(window) && window.id != support &&
                          !behind.contains(window.token) && !body.intersection(window.frame).isEmpty {
                    let key=window.token
                    let noExit = !canExit(window)
                    guard noExit ? behindWithoutExit:changed else{continue}
                    let previousIndex=last.firstIndex(where:{$0.token==key})
                    let raised=previousIndex.map { oldIndex in
                        oldIndex>0 && last.prefix(oldIndex).contains { ahead in
                            ahead.normal && scene.windows.dropFirst(index+1).contains(where:{$0.token==ahead.token})
                        }
                    } ?? false
                    let movedOver=previousIndex.map { oldIndex in
                        // Measure only the area swept by the window across
                        // the previous pose, not the pet's own step forward.
                        let contact=window.frame.intersection(priorBody)
                        return last[oldIndex].frame != window.frame && !contact.isEmpty && !last[oldIndex].frame.contains(contact)
                    } ?? false
                    guard noExit || previousIndex==nil || raised || movedOver || scene.touched==key || scene.activated==key
                    else{continue}
                    // Do not arm a window that is itself hidden behind another.
                    var exposed=[body.intersection(window.frame)]
                    for nearer in scene.windows.prefix(index) where !exposed.isEmpty {
                        exposed=GameClip.remove(nearer.frame,from:exposed)
                    }
                    if !exposed.isEmpty {behind.insert(key)}
                }
            }
            if behind.isEmpty || behind.count==1 && behind.first==scene.foreground {return scene.baseCover}
            var transient=behind
            if let front=scene.foreground,transient.contains(front) {transient.remove(front)}
            let visible=GameClip.visibleGames(scene.coverWindows,also:transient,activity:scene.activity)
            return scene.fixedCover.isEmpty ? visible:scene.fixedCover+visible
        }
    }

    // Paint the window stack from the back. Each nearer window first
    // replaces what was beneath it, so even overlapping games cover once.
    static func visibleGames(_ frontToBack:[Window],also hidden:Set<Token>=[],activity:Token?=nil)->[CGRect] {
        var regions=[CGRect]()
        for window in frontToBack.reversed() where !window.frame.isEmpty {
            if !regions.isEmpty {regions=remove(window.frame,from:regions)}
            if window.game || window.token==activity || hidden.contains(window.token) {regions.append(window.frame)}
        }
        return regions
    }

    static func localMask(_ regions:[CGRect],in box:CGRect)->[CGRect] {
        regions.compactMap {
            let hit=box.intersection($0)
            return hit.isEmpty ? nil:hit.offsetBy(dx:-box.minX,dy:-box.minY)
        }
    }

    // Op 56 accepts 64 rectangles. Only compact its copy, once per scan.
    // Never trim the painted mask or bridge a gap to fit the wire format.
    static func pointerRegions(_ regions:[CGRect],fixed:[CGRect]=[])->[CGRect]? {
        guard regions.count>64 else{return regions}
        var pieces=regions
        if !fixed.isEmpty {
            // Fixed rectangles form the prefix. Do not split fragments
            // crossing their edges; that can *increase* the piece count.
            var kept=[CGRect]()
            for region in fixed where !kept.contains(where:{$0.contains(region)}) {
                kept.removeAll(where:{region.contains($0)})
                kept.append(region)
            }
            pieces=kept+regions.dropFirst(fixed.count).filter{r in !kept.contains(where:{$0.contains(r)})}
        }
        func joined(_ input:[CGRect],horizontal:Bool)->[CGRect] {
            func row(_ r:CGRect)->CGFloat {horizontal ? r.minY:r.minX}
            func end(_ r:CGRect)->CGFloat {horizontal ? r.maxY:r.maxX}
            func start(_ r:CGRect)->CGFloat {horizontal ? r.minX:r.minY}
            let sorted=input.sorted {a,b in
                if row(a) != row(b) {return row(a)<row(b)}
                if end(a) != end(b) {return end(a)<end(b)}
                return start(a)<start(b)
            }
            var out=[CGRect]()
            for r in sorted {
                if let last=out.last,row(last)==row(r),end(last)==end(r),
                   start(r)<=(horizontal ? last.maxX:last.maxY) {
                    let union=last.union(r)
                    // Negative origins plus fractional widths can lose an
                    // endpoint on conversion back to origin + size.
                    if union.minX==min(last.minX,r.minX),union.minY==min(last.minY,r.minY),
                       union.maxX==max(last.maxX,r.maxX),union.maxY==max(last.maxY,r.maxY) {
                        out[out.count-1]=union
                        continue
                    }
                }
                out.append(r)
            }
            return out
        }
        while pieces.count>64 {
            let count=pieces.count
            pieces=joined(pieces,horizontal:true)
            if pieces.count>64 {pieces=joined(pieces,horizontal:false)}
            if pieces.count==count {return nil}
        }
        return pieces
    }

    // A floating thought must not appear on its own over the top edge of
    // a window. Only suppress it once the entire character has gone behind.
    static func fullyCovered(_ body:CGRect,by covers:[CGRect])->Bool {
        guard !body.isEmpty,!covers.isEmpty else{return false}
        var visible=[body]
        for r in covers where r.intersects(body) {
            if r.contains(body) {return true}
            visible=remove(r,from:visible)
            if visible.isEmpty {return true}
        }
        return false
    }

    static func remove(_ cover:CGRect,from regions:[CGRect])->[CGRect] {
        var result=[CGRect]()
        for r in regions {
            let cut=r.intersection(cover)
            if cut.isEmpty {result.append(r);continue}
            if cut.minY>r.minY {result.append(CGRect(x:r.minX,y:r.minY,width:r.width,height:cut.minY-r.minY))}
            if cut.maxY<r.maxY {result.append(CGRect(x:r.minX,y:cut.maxY,width:r.width,height:r.maxY-cut.maxY))}
            if cut.minX>r.minX {result.append(CGRect(x:r.minX,y:cut.minY,width:cut.minX-r.minX,height:cut.height))}
            if cut.maxX<r.maxX {result.append(CGRect(x:cut.maxX,y:cut.minY,width:r.maxX-cut.maxX,height:cut.height))}
        }
        return result
    }
}
