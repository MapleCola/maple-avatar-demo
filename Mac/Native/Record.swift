#if QA
import ScreenCaptureKit
import AVFoundation
import AppKit
@available(macOS 15.0,*)
final class Movie:NSObject,SCRecordingOutputDelegate,SCStreamDelegate {
    var stream:SCStream?
    var out:SCRecordingOutput?
    var started=false
    @MainActor func start(_ url:URL) async {
        do {
            let content=try await SCShareableContent.currentProcess
            guard let screen=content.displays.first(where:{$0.displayID==CGMainDisplayID()}),
                  let app=content.applications.first(where:{$0.processID==getpid()}),let main=NSScreen.screens.first else{fail("own display");return}
            let filter=SCContentFilter(display:screen,including:[app],exceptingWindows:[])
            filter.includeMenuBar=false
            let cfg=SCStreamConfiguration()
            let visible=flip(main.visibleFrame,main.frame.maxY).integral
            let ratio=min(2,2100/visible.width)
            cfg.sourceRect=visible
            cfg.width=Int(visible.width*ratio)/2*2
            cfg.height=Int(visible.height*ratio)/2*2
            cfg.minimumFrameInterval=CMTime(value:1,timescale:40)
            cfg.capturesAudio=false;cfg.showsCursor=false
            let stream=SCStream(filter:filter,configuration:cfg,delegate:self)
            self.stream=stream
            let c=SCRecordingOutputConfiguration()
            c.outputURL=url;c.outputFileType = .mp4;c.videoCodecType = .h264
            let output=SCRecordingOutput(configuration:c,delegate:self)
            out=output;try stream.addRecordingOutput(output)
            try await stream.startCapture()
        }catch{fail(error.localizedDescription)}
    }
    func fail(_ reason:String){print("record error",reason);DispatchQueue.main.async{NSApp.terminate(nil)}}
    func recordingOutputDidStartRecording(_ output:SCRecordingOutput) {
        DispatchQueue.main.async{self.started=true;print("recording own windows")}
    }
    func recordingOutput(_ output:SCRecordingOutput,didFailWithError error:Error){fail(error.localizedDescription)}
    func recordingOutputDidFinishRecording(_ output:SCRecordingOutput){
        DispatchQueue.main.async{print("finished");NSApp.terminate(nil)}
    }
    func stream(_ stream:SCStream,didStopWithError error:Error){fail(error.localizedDescription)}
    func end(){ Task{ do{try await stream?.stopCapture()} catch{fail(error.localizedDescription)}} }
}
#endif
