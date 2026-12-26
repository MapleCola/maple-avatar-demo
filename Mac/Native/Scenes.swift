#if QA
import AppKit
import Foundation
import CoreGraphics
import CoreText
import AVFoundation
import ImageIO
import CoreVideo
import Darwin

let W=1600, H=900, rate:Int32=40
let rgb=CGColorSpace(name: CGColorSpace.sRGB)!
let info=CGImageAlphaInfo.premultipliedFirst.rawValue | CGBitmapInfo.byteOrder32Little.rawValue
let viewport=CGRect(x:0,y:0,width:W,height:H)
func color(_ n:Int,_ a:CGFloat=1)->CGColor {
    return CGColor(colorSpace:rgb,components:[CGFloat(n>>16)/255,CGFloat(n>>8&255)/255,CGFloat(n&255)/255,a])!
}
typealias P = CGPoint
func line(_ c:CGContext,_ col:Int,_ w:CGFloat,_ x:CGFloat,_ y:CGFloat,_ x1:CGFloat,_ y1:CGFloat,_ alpha:CGFloat=1) {
    c.beginPath();c.move(to:P(x:x,y:y));c.addLine(to:P(x:x1,y:y1))
    c.setStrokeColor(color(col,alpha));c.setLineWidth(w);c.strokePath()
}
func disk(_ c:CGContext,_ x:CGFloat,_ y:CGFloat,_ r:CGFloat,_ col:Int,_ opacity:CGFloat=1) {
    c.setFillColor(color(col,opacity));c.fillEllipse(in:CGRect(x:x-r,y:y-r,width:2*r,height:2*r))
}
func fade(_ c:CGContext,_ r:CGRect,_ colors:[Int],_ loc:[CGFloat]?=nil) {
    c.saveGState();c.clip(to:r)
    let g=CGGradient(colorsSpace:rgb,colors:colors.map{color($0)} as CFArray,locations:loc)!
    c.drawLinearGradient(g,start:P(x:r.minX,y:r.minY),end:P(x:r.minX,y:r.maxY),options:[])
    c.restoreGState()
}
func glow(_ c:CGContext,_ x:CGFloat,_ y:CGFloat,_ r:CGFloat,_ col:Int,_ alpha:CGFloat) {
    let p=P(x:x,y:y)
    let g=CGGradient(colorsSpace:rgb,colors:[color(col,alpha),color(col,0)] as CFArray,locations:nil)!
    c.drawRadialGradient(g,startCenter:p,startRadius:0,endCenter:p,endRadius:r,options:[])
}
func polygon(_ c:CGContext,_ pts:[(CGFloat,CGFloat)],_ col:Int,_ a:CGFloat=1) {
    c.beginPath();c.addLines(between:pts.map{P(x:$0.0,y:$0.1)})
    c.closePath();c.setFillColor(color(col,a));c.fillPath()
}
struct Noise {
    var value:UInt64=4911
    mutating func u()->CGFloat {
        value=value &* 6364136223846793005 &+ 1442695040888963407
        return CGFloat(value>>32)/4294967296.0
    }
}
func tree(_ c:CGContext,_ x:CGFloat,_ y:CGFloat,_ h:CGFloat,_ col:Int) {
    let w=h*0.18
    c.setFillColor(color(col));c.fill(CGRect(x:x-w*0.07,y:y-h,width:w*0.14,height:h+1))
    for j in 0..<4 {
        let t=CGFloat(j)*0.165,k=w*(0.44+t)
        let top=y-h*(1-t),bottom=top+h*0.355
        polygon(c,[(x,top),(x+k*0.58,bottom-h*0.095),(x+k,bottom),(x,bottom-h*0.03),(x-k,bottom),(x-k*0.58,bottom-h*0.095)],col)
    }
}
func skyline(_ c:CGContext,_ r:CGRect,_ heights:[CGFloat],_ col:Int,_ serration:CGFloat,_ pines:CGFloat=0) {
    var rng=Noise(value:UInt64(col))
    var pts:[(CGFloat,CGFloat)]=[(r.minX,r.maxY)]
    let count=Int(r.width/3)
    for i in 0...count {
        let u=CGFloat(i)/CGFloat(count),pos=u*CGFloat(heights.count-1)
        let j=min(Int(pos),heights.count-2)
        let x=r.minX+r.width*u
        let y=r.minY+r.height*(heights[j]+(heights[j+1]-heights[j])*(pos-CGFloat(j)))+serration*(rng.u()-0.5)
        pts.append((x,y))
        if pines>0 && rng.u()>0.45 { tree(c,x,y+4,(0.14+rng.u()*0.86)*pines,col) }
    }
    pts.append((r.maxX,r.maxY));polygon(c,pts,col)
}
func star(_ c:CGContext,_ x:CGFloat,_ y:CGFloat,_ r:CGFloat) {
    polygon(c,[(x,y-r),(x+r*0.2,y-r*0.2),(x+r*0.75,y),(x+r*0.2,y+r*0.2),(x,y+r),(x-r*0.2,y+r*0.2),(x-r*0.75,y),(x-r*0.2,y-r*0.2)],0xFFF7CA,0.98)
}
func wallpaper(_ c:CGContext){
    fade(c,viewport,[0x243567,0x5969AD,0xAB9AD2,0xFEC6B7,0xFBE0C0],[0,0.3,0.54,0.735,1])
    var rng=Noise()
    for _ in 0..<275 {
        let x=rng.u()*1600,y=rng.u()*465
        disk(c,x,y,rng.u()*1.3+0.25,0xFFF8FA,(1-y/560)*(0.45+rng.u()*0.5))
    }
    for (x,y,r) in [(119,178,6),(480,90,5),(610,290,4),(877,132,7),(1109,221,4),(1359,83,5),(1510,284,6),(196,368,4),(395,254,3)] {
        star(c,CGFloat(x),CGFloat(y),CGFloat(r))
    }
    let x:CGFloat=311,y:CGFloat=145
    glow(c,x,y,155,0xFADEE9,0.20)
    glow(c,x,y,68,0xFFF2DD,0.14)
    c.saveGState()
    c.beginPath();c.addArc(center:P(x:x,y:y),radius:42,startAngle:-1.66,endAngle:0.36,clockwise:true)
    c.addQuadCurve(to:P(x:x-3.74,y:y-41.83),control:P(x:x-20,y:y+26))
    c.closePath();c.setFillColor(color(0xFFF0C8));c.fillPath()
    c.restoreGState()
    for (u,v,wide) in [(45,426,315),(386,381,164),(1240,365,285),(790,440,255),(1224,478,226),(29,484,148)] {
        for _ in 0..<13 {
            let len=CGFloat(wide)*(0.18+rng.u()*0.8)
            let xx=CGFloat(u)+rng.u()*(CGFloat(wide)-len)
            let yy=CGFloat(v)+rng.u()*23
            line(c,0xFFE0D7,0.6+rng.u()*3,xx,yy,xx+len,yy,0.14)
        }
    }
    skyline(c,viewport,[0.57,0.627,0.595,0.65,0.582,0.621,0.56,0.594,0.563,0.515,0.54,0.46,0.55,0.59,0.54,0.59,0.53],0xA492C8,3)
    skyline(c,viewport,[0.605,0.65,0.67,0.647,0.69,0.645,0.685,0.6,0.628,0.58,0.599,0.565,0.53,0.58,0.612,0.56],0x807FC0,4)
    skyline(c,viewport,[0.648,0.703,0.732,0.75,0.711,0.699,0.64,0.695,0.64,0.693,0.66,0.61,0.627],0x666AA4,3,12)
    skyline(c,viewport,[0.678,0.748,0.777,0.801,0.78,0.755,0.70,0.76,0.77,0.71,0.68],0x50588E,2,34)
    skyline(c,viewport,[0.764,0.827,0.864,0.93,0.88,0.864,0.825,0.832,0.783,0.748],0x384473,2,60)
    skyline(c,viewport,[0.872,0.916,0.939,0.936,0.925,0.95,0.919,0.890,0.88,0.824],0x283762,0,87)
    fade(c,CGRect(x:0,y:830,width:1600,height:70),[0x546291,0x3B4973])
    line(c,0xE2E5FF,2,0,831,1600,831,0.64)
    line(c,0x2C3460,2,0,834,1600,834,0.62)
}
func photo(_ c:CGContext,_ r:CGRect,_ alternate:Bool){
    c.saveGState();c.clip(to:r)
    let w=r.width,h=r.height
    c.translateBy(x:r.minX,y:r.minY)
    let page=CGRect(x:0,y:0,width:w,height:h)
    var rng=Noise(value:alternate ? 2911:1275)
    if alternate {
        fade(c,page,[0x68BDD6,0xF8F4C2])
        disk(c,w*0.67,h*0.33,h*0.165,0xFFFEDE)
        for i in 0..<8 {
            let px=rng.u()*w,py=(0.02+rng.u()*0.35)*h
            for d in 0...3 {disk(c,px+CGFloat(d)*12,py+CGFloat(i),6+rng.u()*13,0xFFFEF1,0.5)}
        }
        skyline(c,page,[0.33,0.53,0.44,0.59,0.50,0.33,0.485,0.6,0.56,0.36,0.5,0.38],0x6AA5AD,2)
        skyline(c,page,[0.73,0.77,0.65,0.59,0.72,0.6,0.53,0.6,0.51],0x4D8A8E,1.5,8)
        skyline(c,page,[0.82,0.74,0.74,0.76,0.8,0.75,0.69,0.616,0.62],0x97C991,1.0)
        skyline(c,page,[0.72,0.77,0.80,0.855,0.875,0.85,0.80,0.71],0x69AB83,1.5)
        for k in 0..<160 {
            let u=rng.u(),v=(0.75+0.13*sin(.pi*u)+0.25*rng.u())*h
            disk(c,u*w,v,rng.u()*1.8+0.5,k%3==0 ? 0xFFE48C:0xFFFFFF,0.75)
        }
        for _ in 0..<13 {tree(c,rng.u()*w*0.21,h*0.76,h*(0.12+rng.u()*0.37),0x356777)}
        c.restoreGState();return
    }
    let water=h*0.608,sx=w*0.58,sy=h*0.414,radius=min(h*0.20,w*0.113)
    fade(c,page,[0xE18890,0xFFB384,0xFFD795,0xFFE4AD],[0,0.32,0.53,1])
    glow(c,sx,sy,radius*2.5,0xFFF4BA,0.44)
    disk(c,sx,sy,radius,0xFFF3C5)
    for _ in 0..<16 {
        let y=h*(0.12+rng.u()*0.30),x=w*rng.u()
        line(c,0xFFEECE,0.5+rng.u()*2.3,x,y,x+w*0.155*rng.u(),y,0.36)
    }
    skyline(c,page,[0.27,0.38,0.34,0.42,0.40,0.49,0.436,0.52,0.46,0.326,0.41,0.26,0.302],0xE59178,2)
    skyline(c,page,[0.375,0.412,0.49,0.43,0.53,0.488,0.561,0.488,0.44,0.365,0.416,0.38],0xC37472,2)
    skyline(c,page,[0.46,0.487,0.525,0.58,0.568,0.604,0.65,0.55,0.514,0.456,0.425],0x905D7B,1.5,6)
    fade(c,CGRect(x:0,y:water,width:w,height:h-water),[0xFFD496,0xE89483,0xAB6E86,0x60537C])
    for _ in 0..<223 {
        let x=rng.u()*w,y=water+rng.u()*(h-water)
        line(c,0xFFDEAD,rng.u()*1.6+0.35,x,y,x+rng.u()*39,y,0.32)
    }
    for _ in 0..<116 {
        let u=rng.u(),x=sx+(rng.u()-0.5)*radius*(1+u*1.64)
        let y=water+u*h*0.32,d=2+rng.u()*13
        line(c,0xFFF6BE,0.72+rng.u()*2.2,x-d,y,x+d,y,0.81-0.61*u)
    }
    for (x,y,s) in [(0.337,0.255,1.0),(0.363,0.217,0.62),(0.402,0.218,0.85),(0.375,0.29,0.59)] {
        c.saveGState();c.translateBy(x:w*x,y:h*y);c.scaleBy(x:s,y:s)
        c.beginPath();c.move(to:P(x:-10,y:-4));c.addQuadCurve(to:P(x:0,y:1),control:P(x:-2,y:-4))
        c.addQuadCurve(to:P(x:10,y:-5),control:P(x:1,y:-4));c.setStrokeColor(color(0x623F63))
        c.setLineWidth(2.5);c.strokePath();c.restoreGState()
    }
    let bx=w*0.446,by=h*0.756
    polygon(c,[(bx-20,by),(bx+20,by),(bx+14,by+6),(bx-14,by+6)],0x534068)
    line(c,0x584665,1.7,bx,by,bx,by-42)
    polygon(c,[(bx-2,by-40),(bx-2,by-4),(bx-17,by-5)],0xFFF2D3)
    polygon(c,[(bx+3,by-32),(bx+3,by-5),(bx+15,by-6)],0xFFE2A6)
    line(c,0x60385E,1.5,bx-18,by+8,bx+14,by+8,0.6)
    for j in 0..<2 {
        c.saveGState()
        if j==1 {c.translateBy(x:w,y:0);c.scaleBy(x:-1,y:1)}
        let ll=j==0 ? w*0.35:w*0.267
        polygon(c,[(0,h*0.54),(ll*0.53,h*0.638),(ll,h*0.707),(0,h*0.714)],0x5B4B72)
        for _ in 0..<85 {
            let p=rng.u()
            tree(c,p*ll,h*(0.545+p*0.167),h*(0.035+rng.u()*0.186)*(1-p),0x5B4B72)
        }
        polygon(c,[(0,h*0.74),(ll*0.4,h*0.88),(ll*1.17,h),(0,h)],0x413B60)
        for _ in 0..<66 {
            let p=rng.u()
            tree(c,p*ll*1.15,h*(0.772+p*0.27),h*(0.04+rng.u()*0.43)*(1-p),0x413B60)
        }
        c.restoreGState()
    }
    c.restoreGState()
}
final class Painted:NSView {
    override var isFlipped:Bool {true}
    var sky=false, alternate=false
    var quietScene=false
    override func didAddSubview(_ subview:NSView) {
        super.didAddSubview(subview)
        if quietScene && subview is Portrait {subview.isHidden=true}
    }
    var legend=[String]()
    private func drawLegend() {
        guard legend.count==4 else{return}
        func label(_ text:String,_ x:CGFloat,_ y:CGFloat,_ size:CGFloat,_ ink:NSColor,_ weight:NSFont.Weight) {
            let attrs:[NSAttributedString.Key:Any]=[.font:NSFont.systemFont(ofSize:size,weight:weight),.foregroundColor:ink]
            let s=text as NSString
            s.draw(at:CGPoint(x:x-s.size(withAttributes:attrs).width/2,y:y),withAttributes:attrs)
        }
        let center=bounds.midX
        let mint=NSColor(srgbRed:0.56,green:1,blue:0.89,alpha:1)
        let lilac=NSColor(srgbRed:0.89,green:0.82,blue:1,alpha:1)
        let intro=legend[1].isEmpty && legend[2].isEmpty && subviews.isEmpty
        let header=intro ? "메이플 파트너    /    macOS 시험판    /    " : "메이플 파트너    /    macOS  "+ControlRoom.version+"    /    "
        label(header+legend[3],center,27,17,.white.withAlphaComponent(0.9),.medium)
        label(legend[0],center,57,34,.white,.bold)
        if !subviews.isEmpty || intro {return}
        for i in 0..<2 {
            let x=center+(i==0 ? -212.0:212.0)
            NSColor(srgbRed:0.075,green:0.106,blue:0.24,alpha:0.8).setFill()
            NSBezierPath(roundedRect:CGRect(x:x-203,y:118,width:406,height:50),xRadius:25,yRadius:25).fill()
            label(legend[1+i],x,130,20,i==0 ? lilac:mint,.semibold)
        }
    }
    override func draw(_ dirtyRect:NSRect) {
        guard let c=NSGraphicsContext.current?.cgContext else{return}
        c.saveGState()
        if sky {c.scaleBy(x:bounds.width/1600,y:bounds.height/833);wallpaper(c)}
        else {photo(c,bounds,alternate)}
        c.restoreGState()
        if sky && !quietScene {drawLegend()}
    }
}
#endif

#if QA
// Live crop from the overlay texture. These views are confined to the demo
// wallpaper. No state is sent back to movement, frame selection or the clock.
final class Portrait:NSView {
    override var isFlipped:Bool {true}
    var lane=0
    var key=0.0, next=0.0
    var image:CGImage?
    var title:String?
    var ledgeCaption:String? {didSet {if oldValue != ledgeCaption {needsDisplay=true}}}
    var caption="",mood="",cadence=""
    var facing=false, dreaming=false
    func update(_ sprite:SpriteView,_ d:[Double],_ i:Int){
        let k=64+5*i,b=24*i
        let t=CACurrentMediaTime()
        let flip=d[b+4] != 0
        if key==sprite.key && facing==flip && t<next{return}
        key=sprite.key;facing=flip
        image=sprite.texture?.image
        let art=Int(d[k]),face=Int(d[k+1]),dream=Int(d[k+2])
        let feeling=[1:"윙크",2:"미소",3:"울음",4:"째려보기",5:"깜짝",6:"눈 깜빡임",9:"환호",19:"아야"]
        let poses=["멍하니 쉬기","두리번거리기","미소","윙크","앉아서 쉬기","꼼지락거리기","가볍게 휘두르기","창가를 톡톡","연속 점프","엎드려 쉬기","기지개","살펴보기","꾸벅꾸벅"]
        let kind=Int(d[b+20])
        dreaming=dream>=0
        if dream>=0 {caption="꿈꾸는 중"}
        else if let expression=feeling[face] {caption=expression}
        else if d[b+17]>0 {caption="마주치기"}
        else if art==8 || art==9 {caption=art==8 ? "사다리 타기":"줄 타기"}
        else if art==6 {caption=kind==8 ? "연속 점프":"점프"}
        else if art==2 || art==3 {caption=art==2 ? "산책":"경쾌한 걸음"}
        else if (13...23).contains(art) {caption="팔 휘두르기"}
        else if art==7 {caption="앉아서 쉬기"}
        else if poses.indices.contains(kind) {caption=poses[kind]}
        else {caption="잠시 멈춤"}
        if art==2 || art==3 {
            if t>=next || cadence.isEmpty {cadence=String(format:"%.1f FPS",d[74+i])}
        }else{cadence=""}
        if t>=next {
            mood="호기심 \(Int(d[k+3]*100))    피로 \(Int(d[k+4]*100))"
            next=t+0.30
        }
        needsDisplay=true
    }
    override func draw(_ rect:NSRect) {
        guard let c=NSGraphicsContext.current?.cgContext else{return}
        let tint=lane==0 ? NSColor(srgbRed:0.55,green:1,blue:0.89,alpha:1) :
                           NSColor(srgbRed:0.9,green:0.82,blue:1,alpha:1)
        NSColor(srgbRed:0.07,green:0.095,blue:0.23,alpha:0.89).setFill()
        NSBezierPath(roundedRect:bounds,xRadius:26,yRadius:26).fill()
        func label(_ text:String,_ x:Double,_ y:Double,_ size:Double,_ color:NSColor,_ weight:NSFont.Weight) {
            (text as NSString).draw(at:CGPoint(x:x,y:y),withAttributes:[.font:NSFont.systemFont(ofSize:size,weight:weight),.foregroundColor:color])
        }
        label(title ?? (lane==0 ? "민트   /   활발":"보라   /   조용"),135,14,16,tint,.semibold)
        label(ledgeCaption ?? caption,135,39,25,.white,.bold)
        if ledgeCaption==nil && !cadence.isEmpty {label(cadence,292,43,20,tint,.bold)}
        label(mood,135,80,16,.white.withAlphaComponent(0.86),.medium)
        if let image {
            c.saveGState(); c.clip(to:CGRect(x:5,y:3,width:123,height:112));c.interpolationQuality = .none
            let z:CGFloat=dreaming ? 0.59:0.97
            c.translateBy(x:69,y:104);c.scaleBy(x:facing ? -z:z,y:-z)
            c.draw(image,in:CGRect(x:-150,y:-100,width:300,height:300));c.restoreGState()
        }
    }
}
#endif
