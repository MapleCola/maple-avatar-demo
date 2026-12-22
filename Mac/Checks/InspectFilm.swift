import AppKit
import AVFoundation
let args=CommandLine.arguments
let u=URL(fileURLWithPath:args[1])
let asset=AVURLAsset(url:u)
let gen=AVAssetImageGenerator(asset:asset)
gen.appliesPreferredTrackTransform=true
gen.maximumSize=CGSize(width:Double(args[2])!,height:1280)
gen.requestedTimeToleranceAfter=CMTime(value:1,timescale:10)
gen.requestedTimeToleranceBefore=gen.requestedTimeToleranceAfter
print(asset.duration.seconds,asset.tracks.map{($0.mediaType.rawValue,$0.nominalFrameRate,$0.naturalSize)})
for t in args.dropFirst(3){
    let frame=try gen.copyCGImage(at:CMTime(seconds:Double(t)!,preferredTimescale:600),actualTime:nil)
    let image=NSBitmapImageRep(cgImage:frame)
    try image.representation(using:.png,properties:[:])!.write(to:u.deletingPathExtension().appendingPathExtension(t+".png"))
}
