#if QA
import AppKit

// --qa 24 --six-check. No user roster, settings, system pointer or outside window.
extension Inspection {
    private func expectSix(_ ok:Bool,_ label:String) {
        if !ok {sixPassed=false}
        print("six-check",ok ? "PASS":"FAIL",label)
    }

    private func samplePairs(_ m:Studio) {
        guard m.info.people.count==6 else{expectSix(false,"pair setup");return}
        let tickets=m.info.people.map(\.ticket)
        var valid=m.info.pairs.count==15
        for i in 0..<5 {
            m.select(i)
            for j in (i+1)..<6 {
                m.choosePartner(tickets[j],for:tickets[i])
                m.setPair(tickets[i],tickets[j],bond:(i+2*j)%3)
                m.setPair(tickets[i],tickets[j],range:(2*i+j+1)%3)
            }
        }
        // Read every pair from its opposite end after all other updates.
        for i in 1..<6 {
            m.select(i)
            for j in 0..<i {
                m.choosePartner(tickets[j],for:tickets[i])
                guard let pair=m.pairing else{valid=false;continue}
                if pair.first != j || pair.second != i || pair.bond != (j+2*i)%3 ||
                    pair.range != (2*j+i+1)%3 {valid=false}
            }
        }
        expectSix(valid,"15 independent pairs in both directions")
        let keep=m.info.pairs
        m.choosePartner(tickets[1],for:tickets[5])
        m.setPair(tickets[5],tickets[4],bond:2)
        expectSix(m.partner?.ticket==tickets[1] && m.info.pairs==keep,"ignore previous partner")
    }

    private func openSixth(_ p:Pet) ->Bool {
        let lane=p.lane,k=WalkPacket.body(lane),d=a.data
        guard a.layers.indices.contains(lane),d[k]>0,d[k+3]>0,
            let tex=a.layers[lane].sprite.texture else{return false}
        for y in [166,152,178,190,143,130,114] {
            for x in [150,142,158,136,164] where tex.opaque(x:x,y:y) {
                let point=CGPoint(x:d[k+1]+(Double(d[k+4]>0 ? 299-x:x)-149.5)*d[k+3],
                                  y:d[k+2]+(Double(y)-199.5)*d[k+3])
                mouse(.rightMouseDown,point,lane:lane)
                return a.quickTasks.isVisible && a.quickTasks.pet?.ticket==p.ticket && a.quickTasks.showHomework()
            }
        }
        return false
    }

    private func selectByKeys(_ m:Studio) ->Bool {
        guard let menu=NSApp.mainMenu?.items.compactMap(\.submenu).first(where:{$0.title=="캐릭터"}),
              menu.numberOfItems==6,m.info.people.count==6 else{return false}
        let page=m.page
        let keys:[UInt16]=[18,19,20,21,23,22]
        for (i,code) in keys.enumerated() {
            let digit=String(i+1)
            guard let key=NSEvent.keyEvent(with:.keyDown,location:.zero,modifierFlags:.command,
                timestamp:ProcessInfo.processInfo.systemUptime,windowNumber:a.panel.windowNumber,context:nil,
                characters:digit,charactersIgnoringModifiers:digit,isARepeat:false,keyCode:code),
                menu.performKeyEquivalent(with:key),m.focus==i,m.pet.current,m.page==page else{return false}
        }
        return true
    }

    private func scrollRoster(_ view:NSView) {
        if let pane=view as? NSScrollView,pane.bounds.width>320,let doc=pane.documentView,
           doc.bounds.height>pane.contentView.bounds.height {
            let y=doc.isFlipped ? doc.bounds.maxY-1:doc.bounds.minY
            doc.scrollToVisible(CGRect(x:doc.bounds.midX,y:y,width:1,height:1))
            return
        }
        for child in view.subviews {scrollRoster(child)}
    }

    func checkSix(_ step:Int) {
        guard a.testing,a.isolated,a.desktop.synthetic,let m=a.model,m.test,let view=a.panel.contentView else {
            expectSix(false,"offline sample harness")
            return
        }
        func save(_ name:String){view.layoutSubtreeIfNeeded();shot(view,name)}
        func ready(_ count:Int)->Bool {
            m.info.people.count==count && Set(m.info.people.map(\.ticket)).count==count &&
                Set(m.info.people.map(\.lane)).count==count && m.info.pairs.count==count*(count-1)/2
        }
        func visible(_ p:Pet)->Bool {
            let d=a.data
            return a.layers.indices.contains(p.lane) && d[WalkPacket.body(p.lane)]>0 &&
                Int(d[WalkPacket.ticket(p.lane)])==p.ticket &&
                a.layers[p.lane].host.isVisible && a.layers[p.lane].sprite.texture != nil
        }
        switch step {
        case 0:
            m.samples(1)
            expectSix(ready(1),"one sample")
            m.page=3
        case 1:
            save("choices")
            a.panel.makeKeyAndOrderFront(nil)
            clickView(a.panel,762,70)
        case 2:
            expectSix(ready(6) && m.page==0 && m.info.people.allSatisfy(\.sample),"six-sample button")
            if !ready(6){m.samples(6)}
        case 3:
            expectSix(ready(6) && m.info.people.allSatisfy(visible),"six live overlays and matching tickets")
            save("walkers")
            clickView(a.panel,54,382)
        case 4:
            guard ready(6) else{expectSix(false,"sixth sidebar");return}
            expectSix(m.focus==5 && m.pet.current,"sixth sidebar button")
            if m.focus != 5 {m.select(5)}
            let speed=m.pet.speed==115 ? 100:115
            m.adjustWalk(speed:speed)
            expectSix(m.info.speedPercent==speed && m.info.people.allSatisfy{$0.speed==speed},
                      "one speed with sixth selected")
            expectSix(m.pet.rows.count==5 && m.portrait != nil,"sixth homework and portrait")
            m.page=1
        case 5:
            expectSix(m.focus==5 && m.showViewer && m.texture != nil,"sixth motion preview")
            save("viewer")
            expectSix(selectByKeys(m),"Command 1 through 6 in viewer")
            m.page=2
            samplePairs(m)
        case 6:
            save("settings")
            guard ready(6) else{expectSix(false,"start/stop setup");return}
            m.switchWalk(5)
            expectSix(!m.info.people[5].walking && m.info.people.prefix(5).allSatisfy(\.walking),"stop only sixth")
            m.all(false)
        case 7:
            expectSix(m.info.people.allSatisfy{!$0.walking && !visible($0)},"stop all six")
            m.all(true);m.select(0);m.page=0
        case 8:
            expectSix(ready(6) && m.info.people.allSatisfy(visible),"resume six")
            if ready(6) {expectSix(openSixth(m.info.people[5]),"right-click sixth")}
        case 9:
            if let panel=a.quickTasks.contentView {shot(panel,"quick")}
            a.quickTasks.showDetail()
            expectSix(m.focus==5 && m.page==0 && !a.quickTasks.isVisible,"matching sixth detail")
        case 10:
            save("home")
            m.loadPresenceFixture(2)
        case 11:
            guard ready(6),m.info.names.count==10 else{expectSix(false,"local mock roster");return}
            let roster=Set(0..<6)
            expectSix(m.choices==roster && m.canUseRoster,"six selected from ten")
            m.choose(6,true)
            expectSix(m.choices==roster,"seventh blocked")
            m.choices.insert(6)
            let before=m.info.people.map(\.ticket)
            m.useRoster()
            expectSix(!m.canUseRoster && m.page==3 && m.info.people.map(\.ticket)==before,"oversized roster rejected")
            m.choices=roster
            save("account")
            scrollRoster(view)
        case 12:
            save("blocked")
            guard ready(6) else{expectSix(false,"manual setup");return}
            let a=m.info.people[1],b=m.info.people[5]
            expectSix(a.name==b.name && a.world != b.world && a.walkName != b.walkName,"duplicate names by world")
            m.select(1);m.setPlayed(1)
            let speed=m.pet.speed
            m.edit(ticket:a.ticket){$0.speed=speed==125 ? 100:125}
            expectSix(ready(6) && m.pet.name=="여울" && m.pet.level==255 && m.pet.speed==speed &&
                m.info.people[5].ticket==b.ticket && m.keepingGameSelection,"highest remaining substitute and stale edit")
            m.adjustWalk(speed:105,size:95)
            expectSix(m.info.people.allSatisfy{$0.speed==105 && $0.size==95},"global controls include substitute")
            m.page=0
        case 13:
            m.page=3
        case 14:
            save("replacement")
            guard ready(6) else{expectSix(false,"manual switch");return}
            let before=m.info.people[1].ticket
            m.setPlayed(5)
            expectSix(m.info.people[1].name=="달빛산책" && m.info.people[5].ticket==before,"substitute moves to other duplicate")
            m.setPlayed(-1)
            expectSix(m.info.presence?.active==false && m.info.people[5].name=="달빛산책" &&
                m.info.people.allSatisfy{$0.speed==105 && $0.size==95},"restore original six with global settings")
            m.choose(0,false);m.choose(9,true);m.useRoster()
        case 15:
            guard ready(6) else{expectSix(false,"reordered roster");return}
            expectSix(m.page==0 && m.info.people.last?.name=="하늘빛" && !m.choices.contains(0),"select tenth")
            samplePairs(m)
            m.page=2
        case 16:
            save("reordered")
            m.page=3
        case 17:
            m.loadPresenceFixture(1)
            m.setPlayed(0)
        case 18:
            expectSix(m.info.people.map(\.waitingForGame)==[true,false] &&
                m.info.people.first?.walkCommand=="산책 대기 취소","missing substitute holds one slot")
            save("waiting")
            m.samples(2)
            expectSix(ready(2) && m.info.presence?.active != true,"return to original two samples")
        case 19,20,21:
            let n=step-16
            m.samples(n)
            expectSix(ready(n),"sample count \(n)")
        case 22:
            m.samples(6)
            let keep=m.info.people.map(\.ticket)
            m.samples(7)
            expectSix(ready(6) && keep==m.info.people.map(\.ticket),"reject seven samples")
            m.select(5)
            m.page=3
        case 23:
            save("sample")
            expectSix(a.data[57]==0 && ready(6) && m.info.people.allSatisfy(visible),"live after resizing")
            print("six-check verdict",sixPassed)
        default:break
        }
    }
}
#endif
