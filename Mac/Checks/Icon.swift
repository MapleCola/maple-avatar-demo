import AppKit
let src=NSBitmapImageRep(data:try Data(contentsOf:URL(fileURLWithPath:CommandLine.arguments[1])))!.cgImage!
let root=URL(fileURLWithPath:CommandLine.arguments[2])
try FileManager.default.createDirectory(at:root,withIntermediateDirectories:true)
let space=CGColorSpace(name:CGColorSpace.sRGB)!
for size in [16,32,128,256,512] {
    for scale in 1...2{
        let w=size*scale
        let c=CGContext(data:nil,width:w,height:w,bitsPerComponent:8,bytesPerRow:w*4,space:space,bitmapInfo:CGImageAlphaInfo.premultipliedLast.rawValue)!
        c.scaleBy(x:CGFloat(w)/1024,y:CGFloat(w)/1024)
        let rect=CGRect(x:87,y:87,width:850,height:850)
        let base=CGPath(roundedRect:rect,cornerWidth:193,cornerHeight:193,transform:nil)
        c.setShadow(offset:CGSize(width:0,height:-17),blur:20,color:CGColor(gray:0,alpha:0.28))
        c.addPath(base);c.setFillColor(CGColor(gray:0.25,alpha:1));c.fillPath()
        c.setShadow(offset:.zero,blur:0,color:nil)
        c.addPath(base);c.clip()
        let ramp=CGGradient(colorsSpace:space,colors:[CGColor(red:0.13,green:0.23,blue:0.43,alpha:1),CGColor(red:0.30,green:0.50,blue:0.67,alpha:1)] as CFArray,locations:[0,1])!
        c.drawLinearGradient(ramp,start:CGPoint(x:512,y:108),end:CGPoint(x:512,y:936),options:[.drawsBeforeStartLocation,.drawsAfterEndLocation])
        for (x,y,r):(CGFloat,CGFloat,CGFloat) in [(273,736,10),(747,803,9),(795,665,15),(186,478,7),(318,827,7)]{
            c.setFillColor(CGColor(gray:1,alpha:0.75));c.fillEllipse(in:CGRect(x:x-r,y:y-r,width:2*r,height:2*r))
        }
        c.interpolationQuality=w>=256 ? .none:.high
        let f=740/CGFloat(src.height)
        c.draw(src,in:CGRect(x:512-CGFloat(src.width)*f/2,y:142,width:CGFloat(src.width)*f,height:740))
        let n="icon_\(size)x\(size)"+(scale==2 ? "@2x":"")+".png"
        try NSBitmapImageRep(cgImage:c.makeImage()!).representation(using:.png,properties:[:])!.write(to:root.appendingPathComponent(n))
    }
}
