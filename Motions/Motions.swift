import Foundation

struct Motion {
    let id: Int
    let name: String
    let official: String
    let count: Int
    var code: String { String(format: "A%02d", id) }
    func action(_ index: Int) -> String { "\(code).\(index)" }
    var interval: Double {
        if count == 1 { return 2.65 }
        if id < 4 || id >= 34 { return 0.23 }
        return 0.21
    }
    var repeats: Int { count == 1 ? 1 : max(3,Int(ceil(2.65 / (interval * Double(count))))) }
    static let all: [Motion] = {
        let list: [(String,String,Int)] = [
            ("서기 1","stand1",3), ("서기 2","stand2",3), ("걷기 1","walk1",4), ("걷기 2","walk2",4),
            ("엎드리기","prone",1), ("날기","fly",2), ("점프","jump",1), ("앉기","sit",1),
            ("사다리 오르기","ladder",2), ("밧줄 오르기","rope",2), ("회복","heal",3), ("경계 자세","alert",3),
            ("엎드려 찌르기","proneStab",2),
            ("한손 휘두르기 1","swingO1",3), ("한손 휘두르기 2","swingO2",3), ("한손 휘두르기 3","swingO3",3), ("한손 휘두르기 F","swingOF",4),
            ("장병기 휘두르기 1","swingP1",3), ("장병기 휘두르기 2","swingP2",3), ("장병기 휘두르기 F","swingPF",4),
            ("두손 휘두르기 1","swingT1",3), ("두손 휘두르기 2","swingT2",3), ("두손 휘두르기 3","swingT3",3), ("두손 휘두르기 F","swingTF",4),
            ("한손 찌르기 1","stabO1",2), ("한손 찌르기 2","stabO2",2), ("한손 찌르기 F","stabOF",3),
            ("두손 찌르기 1","stabT1",3), ("두손 찌르기 2","stabT2",3), ("두손 찌르기 F","stabTF",4),
            ("사격 1","shoot1",3), ("사격 2","shoot2",5), ("사격 F","shootF",3), ("쓰러지기","dead",1),
            ("유령 걷기","ghostwalk",4), ("유령 서기","ghoststand",3), ("유령 점프","ghostjump",1),
            ("유령 엎드려 찌르기","ghostproneStab",2), ("유령 사다리","ghostladder",2),
            ("유령 밧줄","ghostrope",2), ("유령 날기","ghostfly",2), ("유령 앉기","ghostsit",1)
        ]
        return list.enumerated().map { Motion(id:$0.offset, name:$0.element.0, official:$0.element.1, count:$0.element.2) }
    }()
}

struct Player {
    var current = 4
    var index = 0
    var playing = true
    var elapsed = 0.0
    var motion: Motion { Motion.all[current] }
    mutating func select(_ id: Int) {
        current = (id+42)%42
        index = 0; elapsed = 0
    }
    mutating func jump(_ frame: Int) {
        guard (0..<motion.count).contains(frame) else { return }
        index = frame; elapsed = 0; playing = false
    }
    mutating func tick(_ seconds: Double) {
        guard playing else { return }
        elapsed += seconds
        if elapsed >= motion.interval * Double(motion.count * motion.repeats) {
            select(current+1)
        }
    }
    var showing: Int { (index + Int(elapsed/motion.interval)) % motion.count }
}

enum Slot {
    case waiting
    case ready(Frame)
    case failed(FetchFailure)
    var image: Frame? { if case let .ready(f) = self { return f }; return nil }
    var pending: Bool { if case .waiting = self { return true }; return false }
    var issue: String? {
        guard case .failed(let why) = self else { return nil }
        switch why {
        case .empty: return "빈 이미지"
        case .invalid: return "이미지 오류"
        case .missing: return "누락"
        case .limit: return "요청 한도"
        case .connection: return "연결 오류"
        default: return "조회 오류"
        }
    }
}

struct Library {
    var slots = Motion.all.map { Array(repeating: Slot.waiting, count:$0.count) }
    private(set) var available = 0
    private(set) var processed = 0
    private(set) var unique = [Data:String]()
    private(set) var copies = [String:String]()
    private(set) var extent = CGRect.null
    func complete(_ id: Int) -> Bool { !slots[id].contains(where: { $0.pending }) }
    func next(_ id: Int) -> (Int,Int)? {
        for i in 0..<42 {
            let k = (id + i) % 42
            if let frame = slots[k].firstIndex(where: { $0.pending }) { return (k,frame) }
        }
        return nil
    }
    mutating func store(_ slot: Slot, at id: Int, _ index: Int) {
        guard slots[id][index].pending, !slot.pending else { return }
        slots[id][index] = slot
        processed += 1
        if let item = slot.image {
            available += 1
            extent = extent.union(item.visible)
            let action = Motion.all[id].action(index)
            if let prior = unique[item.pixels] { copies[action] = prior }
            else { unique[item.pixels] = action }
        }
    }
    var summary: String {
        let full = slots.filter { $0.allSatisfy { $0.image != nil } }.count
        let partial = slots.filter { $0.contains { $0.image != nil } }.count - full
        var empty = 0, missing = 0, invalid = 0, other = 0, within = 0, same = 0, edge = 0
        for group in slots {
            let loaded = group.compactMap { $0.image }
            let distinct = Set(loaded.map { $0.pixels }).count
            within += loaded.count - distinct
            if group.count > 1 && distinct == 1 && loaded.count == group.count { same += 1 }
            for slot in group {
                if case .failed(let e) = slot {
                    switch e {
                    case .empty: empty += 1
                    case .missing: missing += 1
                    case .invalid: invalid += 1
                    default: other += 1
                    }
                }
                if let v = slot.image?.visible, v.minX == 0 || v.minY == 0 || v.maxX == 300 || v.maxY == 300 { edge += 1 }
            }
        }
        return "complete=\(full) partial=\(partial) loaded=\(available) unique=\(unique.count) duplicate=\(copies.count) within=\(within) allSame=\(same) empty=\(empty) missing=\(missing) invalid=\(invalid) other=\(other) pending=\(113-processed) touchesEdge=\(edge)"
    }
}
