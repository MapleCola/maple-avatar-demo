import AppKit

// Each overlay paints the partner and its thought into the same surface.
// Reorder only these panels. Neither the activity panel's level nor any
// application's window is changed, and the existing paint masks still apply.
struct PartnerOrder {
    private var original=[Int]()
    private var previous = -1

    static func desired(_ baseline:[Int],pairs:Int,held:Int)->[Int] {
        let grabbed=baseline.filter {held & (1 << $0) != 0}
        let talking=baseline.filter {held & (1 << $0) == 0 && pairs & (1 << $0) != 0}
        let passing=baseline.filter {(held | pairs) & (1 << $0) == 0}
        return grabbed+talking+passing
    }

    static func current(_ layers:[Overlay],visible:Int)->[Int] {
        // front to back, limited to this app's on-screen pet panels
        let numbers=NSWindow.windowNumbers(options:[]) ?? []
        return numbers.compactMap { id in
            layers.first { visible & (1 << $0.lane) != 0 && $0.host.windowNumber==id.intValue }?.lane
        }
    }

    // Return the move count so the offline check can detect per-frame churn.
    @discardableResult
    mutating func apply(_ layers:[Overlay],_ frame:[Double])->Int {
        var pairs=0,visible=0,held=0
        for pet in layers where pet.host.isVisible {
            let k=WalkPacket.body(pet.lane)
            guard frame.count>k+18 && frame[k]>0 else{continue}
            let bit=1 << pet.lane
            visible |= bit
            if frame[k+17] != 0 {pairs |= bit}
            if pet.sprite.held || frame[k+18]==6 {held |= bit}
        }
        // A rear walker can be grabbed directly during a normal crossing.
        // Capture its original order even if nobody is greeting.
        if pairs==0 && held==0 && original.isEmpty {return 0}
        let signature=visible | (pairs << 6) | (held << 12)
        if signature==previous {return 0}
        if visible.nonzeroBitCount<2 {
            original.removeAll(keepingCapacity:true)
            previous = -1
            return 0
        }
        var live=Self.current(layers,visible:visible)
        guard live.count==visible.nonzeroBitCount else{return 0}
        // A restored or newly selected partner may appear while a different
        // pair is still talking. Keep its natural position among the survivors.
        var keep=original.filter { visible & (1 << $0) != 0 }.makeIterator()
        original=live.map {original.contains($0) ? keep.next() ?? $0 : $0}
        let want=Self.desired(original,pairs:pairs,held:held)
        var changes=0
        for i in 1..<want.count {
            let lower=want[i],upper=want[i-1]
            guard let a=live.firstIndex(of:lower),let b=live.firstIndex(of:upper),a<b else{continue}
            // Only lower the out-of-place peer. Never raise a whole scene
            // above an unrelated panel, even when two pairs greet at once.
            layers[lower].host.order(.below,relativeTo:layers[upper].host.windowNumber)
            live.remove(at:a)
            live.insert(lower,at:b)
            changes+=1
        }
        previous=signature
        if pairs==0 && held==0 {
            original.removeAll(keepingCapacity:true)
            previous = -1
        }
        return changes
    }
}
