// Run without a desktop session:
// swiftc Native/GameClip.swift Checks/MaskChecks.swift -o /tmp/mask-check
import CoreGraphics

@main struct MaskChecks {
    typealias Window=GameClip.Window
    static func box(_ x:CGFloat,_ y:CGFloat,_ w:CGFloat,_ h:CGFloat)->CGRect {
        CGRect(x:x,y:y,width:w,height:h)
    }
    static func has(_ masks:[CGRect],_ x:CGFloat,_ y:CGFloat)->Bool {
        masks.contains{$0.contains(CGPoint(x:x,y:y))}
    }

    static func main() {
        var scene=GameClip.Scene(),passage=GameClip.Passage()
        scene.displays=[box(-100,-10,100,100),box(0,-10,100,110)]
        scene.work=[box(-100,-10,100,90),box(0,-10,100,100)]
        let front=Window(id:2,owner:2,frame:box(-1,11,7,56),game:false)
        let fillers=(3...64).map{Window(id:$0,owner:3,frame:box(85,45,15,20),game:false)}
        let game=Window(id:65,owner:4,frame:box(75,47,22,30),game:true)
        let first=[front]+fillers+[game]
        var target=Window(id:66,owner:5,frame:box(-100,-10,101,90),game:false,normal:false,coverOnly:true)
        scene.protect(target.token)
        let body=box(0,10,1,10)
        var checks=0
        for w in [CGFloat(1),9,80] {
            target.frame.size.width=100+w
            for rule in 0...3 {
                target.excluded=rule==1
                let active=rule==2
                scene.protect(rule==3 ? nil:target.token)
                scene.update(first+[target],foreground:active ? target.token:nil)
                precondition(scene.windows==first && scene.coverWindows.count==65)
                let masks=passage.regions(scene,body:body,support:0,held:true)
                precondition(has(masks,76,68) && has(scene.homeCover,0,15) && has(scene.homeCover,-99,89))
                for x:CGFloat in [-101,-100,-1,0,0.5,1,5.99,6,w-0.5,w] {
                    for y:CGFloat in [-11,-10,10,11,66.99,67,79,80,89.5,90] {
                        let expanded=x >= -100 && x<0 && y >= -10 && y<90
                        let frontHere=x<6 && y>=11 && y<67
                        let raw=x>=0 && x<w && y >= -10 && y<80
                        let rearGame=x>=75 && x<97 && y>=47 && y<77 && !(x>=85 && y<65)
                        let expected=expanded || rearGame || (raw && (active || rule==1 || rule==0 && !frontHere))
                        precondition(has(masks,x,y)==expected && has(scene.baseCover,x,y)==expected)
                        precondition(has(scene.pointerCover!,x,y)==expected)
                        checks+=1
                    }
                }
            }
        }
        precondition(checks==1200)
        scene.protect(target.token)
        target.frame=box(-100,-10,200,100)
        scene.update(first+[target])
        precondition(has(scene.baseCover,-50,89) && has(scene.baseCover,99,99))
        target.frame.size.height-=1
        scene.update(first+[target])
        precondition(!has(scene.baseCover,99,99) && has(scene.baseCover,-50,89))
        scene.update(first)
        precondition(!has(scene.baseCover,-50,89) && !has(scene.homeCover,-50,89))
        let thin=Window(id:67,owner:5,frame:box(1,5,0.5,14),game:false,normal:false,excluded:true,coverOnly:true)
        scene.update(first+[thin])
        precondition(has(scene.baseCover,1,5) && !has(scene.baseCover,1.5,5) && !has(scene.baseCover,1,19))
        precondition(GameClip.localMask([thin.frame],in:box(1,4,1,10))==[box(0,1,0.5,9)])
        let caption=box(-60,0,120,60)
        precondition(GameClip.fullyCovered(caption,by:[box(-60,0,60,60),box(0,0,60,60)]))
        precondition(!GameClip.fullyCovered(caption,by:[box(-60,0,60,60),box(0.5,0,60,60)]))
        print("PASS",checks,"seam probes, tail geometry, full displays, thin masks and caption coverage")

        let row=(0..<65).map{box(CGFloat($0),1,1,1)}
        let col=(0..<65).map{box(1,CGFloat($0),1,1)}
        let islands=(0..<65).map{box(CGFloat($0*2),1,1,1)}
        precondition(GameClip.pointerRegions(row)==[box(0,1,65,1)])
        precondition(GameClip.pointerRegions(col)==[box(1,0,1,65)])
        precondition(GameClip.pointerRegions(islands)==nil)
        let fixed=Array(islands.prefix(64))
        precondition(GameClip.pointerRegions(fixed+[box(0,1,0.5,0.5)],fixed:fixed)==fixed)
        let nested=[box(0.1,1.1,0.5,0.5)]+fixed
        precondition(GameClip.pointerRegions(nested,fixed:nested)==fixed)
        let fractional=[box(-1024,10,1024,1),box(0,10,100.1,1)]
        precondition(GameClip.pointerRegions(Array(islands.prefix(63))+fractional)==nil)
        let crossing=fixed+[box(-12,1.2,15,0.5)]
        precondition(GameClip.pointerRegions(crossing,fixed:fixed)==nil)
        let stripes=islands.enumerated().map{Window(id:$0.offset+1,owner:2,frame:$0.element,game:true)}
        scene.update(stripes)
        precondition(scene.pointerCover==nil && scene.baseCover.count==65 && has(scene.baseCover,128,1))
        print("PASS exact wire joins, disconnected regions, fractional endpoints and unchanged painted masks")
    }
}
