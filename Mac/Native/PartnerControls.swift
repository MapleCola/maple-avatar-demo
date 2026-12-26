import AppKit
import SwiftUI

// Do not decode account credentials, raw game responses or preview paths.
struct PartnerInfo:Decodable,Equatable {
    struct Topic:Decodable,Equatable {
        let key,name:String
        let until:Int64?
    }
    struct Outfit:Decodable,Equatable {
        let available,busy,expired:Bool
        let date,requestedDate,fetched:String?
        let first,last,status:String
        let revision:Int
    }
    let manual,canManual,canRefresh,busy:Bool
    let manualStatus,reply,status:String
    let generation:Int
    let topics:[Topic]
    let pinned,asOf:String?
    let wardrobe:Outfit
}

enum PartnerDate {
    static let korea=TimeZone(secondsFromGMT:9*3600)!
    static var calendar:Calendar {
        var result=Calendar(identifier:.gregorian)
        result.timeZone=korea
        return result
    }
    static func read(_ iso:String)->Date? {
        let pieces=iso.split(separator:"-",omittingEmptySubsequences:false)
        guard pieces.count==3,pieces[0].count==4,pieces[1].count==2,pieces[2].count==2,
              let y=Int(pieces[0]),let m=Int(pieces[1]),let d=Int(pieces[2]),(1...9999).contains(y),
              let date=calendar.date(from:DateComponents(year:y,month:m,day:d,hour:12)),
              code(date)==Double(y*10000+m*100+d) else{return nil}
        return date
    }
    static func code(_ date:Date)->Double {
        let parts=calendar.dateComponents([.year,.month,.day],from:date)
        guard let y=parts.year,let m=parts.month,let d=parts.day else{return .nan}
        return Double(y*10000+m*100+d)
    }
}

struct PartnerKeys {
    private(set) var held=0
    static func bit(_ code:UInt16)->Int? {
        switch code {
        case 123:return 1
        case 124:return 2
        case 126:return 4
        case 125:return 8
        case 49:return 16
        case 7:return 32
        default:return nil
        }
    }
    mutating func set(_ bit:Int,down:Bool)->Bool {
        let previous=held
        held=down ? held|bit:held & ~bit
        return held != previous
    }
}

extension TaskPanel {
    // A floating prompt must never cover the selected body or a protected
    // window. A compact scrollable card can fit beside a narrow document.
    static func partnerPlacement(near target:CGRect,on display:CGRect,blocked:[CGRect],
                                 peers:[CGRect],manual:Bool=false)->CGRect? {
        let margin:CGFloat=10
        var rooms=[display.insetBy(dx:margin,dy:margin)]
        for r in [target]+blocked where r.intersects(display) {
            rooms=ActivityLayout.subtract(r.insetBy(dx:-margin,dy:-margin),from:rooms)
            if rooms.isEmpty {return nil}
        }
        let ideal=manual ? CGSize(width:332,height:182):CGSize(width:340,height:360)
        var winner:CGRect?,best=CGFloat.infinity
        for room in rooms where room.width>=276 && room.height >= (manual ? 142:150) {
            let w=min(ideal.width,floor(room.width)),h=min(ideal.height,floor(room.height))
            let xs=[target.minX-w-margin,target.maxX+margin,target.midX-w/2]
            let ys=manual ? [room.maxY-h,target.minY-h-margin] :
                [target.midY-h/2,target.maxY+margin,target.minY-h-margin]
            for x in xs {for y in ys {
                let r=CGRect(x:min(room.maxX-w,max(room.minX,x.rounded())),
                             y:min(room.maxY-h,max(room.minY,y.rounded())),width:w,height:h)
                let distance=hypot(target.midX-r.midX,target.midY-r.midY)
                let loss=(ideal.width-w)*3+(ideal.height-h)*2
                var cost=loss+distance
                // Aim above the path of the walker after control is handed over.
                if manual {cost=loss+(display.maxY-r.maxY)*2+distance/5}
                for peer in peers where r.intersects(peer) {
                    let overlap=r.intersection(peer)
                    cost+=min(280,overlap.width*overlap.height/20)
                }
                if cost<best {winner=r;best=cost}
            }}
        }
        return winner
    }

    // This check also runs for keyboard and accessibility activation. A
    // button should not act through a document that arrived after mouse-down.
    func partnerSafe(_ menu:ActivityMenu)->Bool {
        guard isVisible,isKeyWindow,menuState===menu,let origin=menu.origin,
              origin==PressOrigin.current,let scan=menu.day.refresh?(CACurrentMediaTime()),
              scan.hasInventory,scan.origin==origin else{return false}
        let regions=scan.menuCover
        guard !regions.contains(where:frame.intersects),
              !GameClip.fullyCovered(menu.target,by:regions),
              scan.rising.cover.map({flip($0,scan.ceiling).intersects(frame)}) != true else{return false}
        menu.blocked=regions
        menu.protectsFront=scan.clipScene.foreground != nil
        return true
    }
}

final class PartnerControls:ObservableObject {
    enum Page:String,CaseIterable {
        case menu="함께하기", guide="직접 조작", pins="찜", stories="게임 정보", outfits="코디", active="직접 조작 중"
    }
    enum Ask:Int,CaseIterable {
        case pet=1,recent,pending,wish,cheer
        var title:String {
            switch self {
            case .pet:return "쓰다듬기"
            case .recent:return "뭐 해?"
            case .pending:return "뭐 남았어?"
            case .wish:return "뭐 갖고 싶어?"
            case .cheer:return "응원하기"
            }
        }
    }
    private weak var panel:TaskPanel?
    private weak var menu:ActivityMenu?
    let model:Studio
    let person:Pet
    @Published private(set) var page=Page.menu
    @Published private(set) var note=""
    private(set) var keys=PartnerKeys()
    var manual:Bool {page == .active}
    private var target:[Double] {[Double(person.lane),Double(person.ticket)]}
    private var owned:Bool {panel?.partner===self && panel?.menuState===menu}
    var state:PartnerInfo? {
        model.info.people.first{$0.lane==person.lane && $0.ticket==person.ticket}?.partner
    }
    init(_ panel:TaskPanel,_ menu:ActivityMenu,_ model:Studio,_ person:Pet) {
        self.panel=panel;self.menu=menu;self.model=model;self.person=person
    }
    func close() {
        guard owned else{return}
        panel?.dismiss(respond:false)
    }
    func back(_ from:Page) {
        guard owned,page==from else{return}
        if manual {close();return}
        note=""
        if page == .menu {menu?.show()} else {page = .menu}
    }
    func go(_ next:Page,from:Page) {
        guard owned,page==from,!manual,next != .active else{return}
        note="";page=next
    }
    private func ready(_ from:Page)->Bool {
        guard owned,page==from,!manual,let menu,let panel else{return false}
        guard panel.partnerSafe(menu) else{close();return false}
        return true
    }
    func ask(_ ask:Ask) {
        guard ready(.menu) else{return}
        if model.engine.send(171,target+[Double(ask.rawValue)])==1 {close();return}
        model.refresh()
        guard let state else{close();return}
        note=state.reply.isEmpty ? "지금은 반응할 수 없어요. 잠시 뒤에 다시 시도해 주세요.":state.reply
    }
    func pin(_ key:String?,generation:Int) {
        guard ready(.pins) else{return}
        let accepted=model.engine.send(172,target+[Double(generation)],key ?? "")==1
        model.refresh()
        note=accepted ? "":"목표 목록이 바뀌었어요. 다시 골라 주세요."
    }
    func pinPicture(_ topic:PartnerInfo.Topic,generation:Int)->CGImage? {
        guard owned,page == .pins,panel?.isKeyWindow==true,let state,
              state.generation==generation,state.topics.contains(topic) else{return nil}
        return model.engine.partnerPicture(lane:person.lane,ticket:person.ticket,generation:generation,key:topic.key)
    }
    func pinExpired(_ generation:Int) {
        if owned,page == .pins,state?.generation==generation {model.refresh()}
    }
    func stories(cancel:Bool) {
        guard ready(.stories),let state,state.busy==cancel,
              cancel || (!model.test && !person.sample && state.canRefresh) else{return}
        let result=model.engine.send(cancel ? 174:173,target)
        note=result==1 ? "":"게임 정보 상태를 확인해 주세요."
        model.refresh()
    }
    enum OutfitAction {case day(Date),latest,refresh,cancel}
    func outfit(_ action:OutfitAction,revision:Int) {
        guard ready(.outfits),let w=state?.wardrobe,w.revision==revision else{return}
        let result:Int32
        switch action {
        case .cancel:
            guard w.busy else{return}
            result=model.engine.send(182,target)
        default:
            guard !model.test,!person.sample,!w.busy,w.available else{return}
            if case .day(let date)=action {result=model.engine.send(180,target+[PartnerDate.code(date)])}
            else if case .refresh=action {result=model.engine.send(181,target)}
            else {result=model.engine.send(180,target)}
        }
        note=result==1 ? "":"코디 상태와 날짜를 확인해 주세요."
        model.refresh()
    }

    func begin(readyAtDisplay:Bool) {
        guard ready(.guide),let menu,let panel,panel.isKeyWindow else{return}
        // The ground or window cover can change without a session event.
        // A recheck click only refreshes the guide, even if the pet is ready now.
        guard readyAtDisplay,state?.canManual==true else{
            note=""
            model.refresh()
            if state==nil {close()}
            return
        }
        guard let frame=TaskPanel.partnerPlacement(near:menu.target,on:menu.display,
                    blocked:menu.obstacles,peers:menu.peers,manual:true) else{
            note="조작 안내를 펼칠 공간을 조금 더 확보해 주세요.";return
        }
        guard model.engine.send(190,target)==1 else{
            model.refresh();note="지금은 조작을 시작할 수 없어요.";return
        }
        keys=PartnerKeys()
        note=""
        page = .active
        model.refresh()
        guard owned,panel.isKeyWindow,state?.manual==true else{close();return}
        panel.renderPartner(self,frame:frame)
    }
    func end() {
        guard manual else{return}
        keys=PartnerKeys()
        model.engine.send(192,target)
        page = .guide
    }

    // Called solely by the key panel's sendEvent. Store six action bits,
    // never characters, event objects or a history of pressed keys.
    func handle(_ event:NSEvent)->Bool {
        guard event.type == .keyDown || event.type == .keyUp || event.type == .flagsChanged,
              owned,let panel,panel.isKeyWindow,panel===event.window else{return false}
        if !event.modifierFlags.intersection([.command,.option,.control]).isEmpty {
            // A shortcut can arrive before its flagsChanged event. Release motion once.
            if manual && keys.held != 0 {keys=PartnerKeys();sendKeys()}
            return false
        }
        if event.type == .keyDown && event.keyCode==53 {close();return true}
        if !manual {
            if event.type == .keyDown && !event.isARepeat &&
                (event.keyCode==51 || event.keyCode==117) && page != .outfits {back(page);return true}
            return false
        }
        guard event.type == .keyDown || event.type == .keyUp,let bit=PartnerKeys.bit(event.keyCode) else{return false}
        let down=event.type == .keyDown
        if !down && (keys.held & bit)==0 {return false}
        if (!down || !event.isARepeat) && keys.set(bit,down:down) {sendKeys()}
        return true
    }
    private func sendKeys() {
        if model.engine.send(191,target+[Double(keys.held)]) != 1 {close()}
    }
}

extension TaskPanel {
    func protectPartner(_ body:CGRect,desktop:Desktop) {
        guard let menu=menuState,let partner else{return}
        guard desktop.hasInventory,menu.origin==desktop.origin,!body.isEmpty,
              !menu.blocked.contains(where:body.intersects) || !GameClip.fullyCovered(body,by:menu.blocked),
              desktop.rising.cover.map({!flip($0,desktop.ceiling).intersects(frame)}) != false else{
            dismiss(respond:false);return
        }
        // When a manually controlled walker reaches the prompt, move the
        // prompt clear once. Keep still on every ordinary animation frame.
        if body.intersects(frame) {
            guard partner.manual,let position=Self.partnerPlacement(near:body,on:menu.display,
                    blocked:menu.obstacles,peers:menu.peers,manual:true) else{dismiss(respond:false);return}
            if position.size==frame.size {setFrameOrigin(position.origin)}
            else {renderPartner(partner,frame:position)}
        }
    }
}
