#if QA
import AppKit

extension Inspection {
    // Local roster and the same controls used on the connection page.
    func checkPresence(_ step:Int) {
        let m=a.model!
        func check(_ passed:Bool,_ tag:String){ print("PRESENCE",passed ? "PASS":"FAIL",tag) }
        func save(_ tag:String){if let v=a.panel.contentView {shot(v,tag)}}
        func names()->[String]{m.info.people.map(\.name)}
        let original=["여울","하늘빛"], substitute=["한라별","하늘빛"]
        switch step {
        case 0:
            m.loadPresenceFixture(0)
        case 1:
            check(m.info.presence?.available==true && m.info.presence?.active==false &&
                  m.info.names.count==4 && names()==original,"connected")
            save("ready")
            let editing=m.pet.ticket
            m.setPlayed(2)
            let speed=m.pet.speed
            m.edit(ticket:editing){$0.speed=speed==125 ? 100:125}
            check(m.pet.speed==speed,"stale-slider")
        case 2:
            check(m.info.presence?.manual==2 && names()==substitute,"highest-manual")
            save("manual")
            if m.keepingGameSelection {m.useRoster()}
            check(m.page==0 && names()==substitute,"keep-selection")
            m.page=3
            m.setPlayed(99)
            check(m.info.presence?.manual==2 && names()==substitute,"invalid-index")
            m.setPlayed(3)
        case 3:
            check(m.info.presence?.manual==3 && names()==["여울","한라별"],"switch-manual")
            save("changed")
            m.setPlayed(1)
            check(m.info.presence?.manual==1 && names()==original,"outside-walk")
            m.setPlayed(-1)
            check(names()==original && m.info.presence?.active==false,"manual-off")
        case 4:
            guard m.info.people.count==2 else {check(false,"pause");return}
            if m.info.people[0].walking {m.switchWalk(0)}
            m.setPlayed(2)
            let paused = !m.info.people[0].walking
            m.setPlayed(-1)
            check(paused && !m.info.people[0].walking && m.info.people[1].walking,"pause")
            m.loadPresenceFixture(1)
            m.setPlayed(0)
        case 5:
            check(names()==original && m.info.people.map(\.waitingForGame)==[true,false],"no-spare")
            save("waiting")
            m.setPlayed(1)
            check(names()==original && m.info.people.map(\.waitingForGame)==[false,true],"switch-waiting")
            m.setPlayed(-1)
            check(names()==original && m.info.people.allSatisfy{$0.walking && !$0.waitingForGame},"waiting-release")
        case 6:
            save("restored")
        case 7:
            m.setPlayed(0)
            m.samples(2)
            check(m.info.presence?.available==false && m.info.people.allSatisfy{$0.sample},"samples")
        default:break
        }
    }
}
#endif
