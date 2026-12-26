#if QA
import AppKit

// Exercise AppKit's real panel order using only disposable, click-through
// windows in this process. No screen recording or external window access.
func verifyPartnerOrder() {
    let layers=(0..<WalkPacket.maxPets).map(Overlay.init)
    defer {for l in layers {l.hide()}}
    let spot=NSScreen.screens[0].visibleFrame.origin
    let box=CGRect(x:spot.x+12,y:spot.y+12,width:32,height:32)
    var frame=[Double](repeating:0,count:WalkPacket.size)
    let all=(1 << layers.count)-1
    var pass=true,stack=PartnerOrder()
    func expect(_ ok:Bool,_ name:String) {
        print("peer-order",ok ? "PASS":"FAIL",name)
        pass = pass && ok
    }
    func order(_ mask:Int)->[Int] {
        PartnerOrder.current(layers,visible:mask)
    }
    @discardableResult
    func set(_ pairs:Int,_ held:Int=0)->Int {
        for i in layers.indices {
            let k=WalkPacket.body(i)
            frame[k]=1
            frame[k+17]=(pairs & (1 << i))==0 ? 0:1
            frame[k+18]=(held & (1 << i))==0 ? 0:6
        }
        return stack.apply(layers,frame)
    }
    let baseline=[3,1,4,0,5,2]
    for i in baseline.reversed(){layers[i].host.show(at:box)}
    expect(order(all)==baseline && set(0)==0,"preserve initial panel order")
    // Cross the front and back panels without a greeting. Only a grip
    // changes the order, and letting go restores the pre-crossing stack.
    func cross(_ x:CGFloat) {
        layers[2].host.show(at:box.offsetBy(dx:x,dy:0))
        layers[3].host.show(at:box.offsetBy(dx:80-x,dy:0))
    }
    var stable=true
    for x:CGFloat in [0,20,40,60,80] {
        cross(x)
        if set(0) != 0 || order(all) != baseline {stable=false}
    }
    expect(stable,"ordinary crossing keeps the same front panel")
    let raised=[2,3,1,4,0,5]
    layers[2].sprite.held=true
    expect(set(0)>0 && order(all)==raised,"capture alone promotes the rear walker")
    cross(40)
    layers[2].sprite.held=false
    expect(set(0,1<<2)==0 && order(all)==raised,"the held packet keeps priority through overlap")
    cross(0)
    expect(set(0)>0 && order(all)==baseline,"release after crossing restores the original stack")
    expect(set(0,1<<2)>0 && order(all)==raised && set(0)>0 && order(all)==baseline,
           "a new engine-only grip works without a prior greeting")
    layers[3].host.show(at:box)
    let pair=(1<<2)|(1<<5)
    set(pair)
    expect(order(all)==[5,2,3,1,4,0],"a pair covers all four passing panels")
    var moves=0
    for i in 0..<120 {
        frame[WalkPacket.body(2)]=Double(i+1)
        frame[WalkPacket.body(4)+19]=Double(i%2)
        moves+=set(pair)
    }
    expect(moves==0 && order(all)==[5,2,3,1,4,0],"pose and bubble changes keep the same order")
    set(pair,1)
    expect(order(all)==[0,5,2,3,1,4],"a captured partner remains within reach")
    let two=pair | (1<<1) | (1<<4)
    set(two)
    expect(order(all)==[1,4,5,2,3,0],"two pairs and two passers")
    set(all)
    expect(order(all)==baseline,"three pairs retain their relative order")
    set(two)
    layers[5].hide()
    let reduced=all & ~(1<<5)
    set((1<<1)|(1<<4))
    expect(order(reduced)==[1,4,3,0,2],"one party leaves while another interaction continues")
    layers[5].host.show(at:box)
    set((1<<1)|(1<<4))
    expect(order(all)==[1,4,5,3,0,2],"a newly shown panel stays behind an existing pair")
    set(0)
    expect(order(all)==[5,3,1,4,0,2],"end of conversation restores the original visible order")
    expect(layers.allSatisfy{$0.host.ignoresMouseEvents && !$0.host.canBecomeKey && $0.host.level == .floating},
           "input policy, focus and levels stay unchanged")
    print("peer-order verdict",pass)
}
#endif
