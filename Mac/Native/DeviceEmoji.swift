import AppKit
import CoreText

// Only the shared engine chooses the symbols. Never substitute an unrelated
// font or ship a cached bitmap if this OS lacks the requested glyph.
enum DeviceEmoji {
    private static let side=40
    @discardableResult static func install(_ call:Call)->Int {
        guard let font=NSFont(name:"AppleColorEmoji",size:80),
              font.fontName=="AppleColorEmoji" else{return 0}
        var installed=0
        // 1...8 are feelings. 9...11 are the three hand signs, always
        // looked up in AppleColorEmoji, even with portrait emotes enabled.
        for index in 1...11 {
            var feeling=Double(index)
            let value=call(49,&feeling,1,nil,0)
            guard value>0,let scalar=Unicode.Scalar(UInt32(value)),
                  var pixels=tile(scalar,font:font) else{continue}
            let size=Int32(pixels.count)
            if call(49,&feeling,1,&pixels,size)==1 && index<=8 {installed+=1}
        }
        return installed
    }

    private static func canvas(_ length:Int)->CGContext? {
        let bitmap=CGContext(data:nil,width:length,height:length,bitsPerComponent:8,
                             bytesPerRow:length*4,space:rgba,bitmapInfo:bgra)
        bitmap?.clear(CGRect(x:0,y:0,width:length,height:length))
        return bitmap
    }

    private static func tile(_ scalar:Unicode.Scalar,font:NSFont)->[UInt8]? {
        let units=Array(String(scalar).utf16)
        var mapping=[CGGlyph](repeating:0,count:units.count)
        guard CTFontGetGlyphsForCharacters(font,units,&mapping,units.count),
              var glyph=mapping.first,glyph != 0 else{return nil}
        let size=144
        guard let source=canvas(size),let memory=source.data else{return nil}
        let bounds=CTFontGetBoundingRectsForGlyphs(font,.default,&glyph,nil,1)
        guard !bounds.isEmpty else{return nil}
        let half=CGFloat(size)/2
        var position=CGPoint(x:half-bounds.midX,y:half-bounds.midY)
        CTFontDrawGlyphs(font,&glyph,&position,1,source)

        // The actual color artwork can be smaller than the font's line box.
        // Measure the alpha, then fit both axes with one transparent pixel.
        let bytes=memory.assumingMemoryBound(to:UInt8.self)
        var left=size,right = -1,top=size,bottom = -1
        for y in 0..<size {
            for x in 0..<size where bytes[(y*size+x)*4+3]>0 {
                left=min(left,x);right=max(right,x);top=min(top,y);bottom=max(bottom,y)
            }
        }
        guard right>=left,bottom>=top,left>0,top>0,right<size-1,bottom<size-1 else{return nil}
        let ink=CGRect(x:left,y:top,width:right-left+1,height:bottom-top+1)
        guard let image=source.makeImage()?.cropping(to:ink),
              let output=canvas(side),let data=output.data else{return nil}
        let scale=CGFloat(side-2)/max(ink.width,ink.height)
        let w=(ink.width*scale).rounded(),h=(ink.height*scale).rounded()
        output.interpolationQuality = .high
        output.draw(image,in:CGRect(x:floor((CGFloat(side)-w)/2),y:floor((CGFloat(side)-h)/2),width:w,height:h))
        return Array(UnsafeBufferPointer(start:data.assumingMemoryBound(to:UInt8.self),count:side*side*4))
    }
}
