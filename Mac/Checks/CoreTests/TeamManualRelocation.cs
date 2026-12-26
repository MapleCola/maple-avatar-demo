using System.Windows;
using static Avatar.ManualKeys;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamManualRelocation()
    {
        foreach(bool stop in new[]{false,true})
        foreach(int ratio in new[]{1,2})
        {
            var src=new SideBySide(east);
            var t=Controlled(695,866,scene:new Scene(src));
            SendControl(t,Jump|Right);
            t.Tick(0);
            for(int n=0;n<10;n++)t.Tick(.025);
            var before=t.At.Foot;
            if(before.Mode!=TravelMode.Jump || !t.Actor.ManualActive)
                throw new Exception("missing controlled air contact");
            var live=east with {Work=new Rect(-1440*ratio,-876*ratio,1440*ratio,842*ratio),
                Monitor=new Rect(-1440*ratio,-900*ratio,1440*ratio,900*ratio),Dpi=ratio};
            src.Live=[live];
            t.Scene.Update(t.Time,true);
            if(stop)t.Actor.EndManual();
            var after=t.Tick(.025).Foot;
            if(t.Motion.DisplayArea!=live || t.Actor.ManualActive || t.Space.Controlled!=null ||
               !after.Flying || !t.At.AirFrame || !CloseTo(after.X/ratio+1440,before.X) ||
               !CloseTo(after.Y/ratio+900,before.Y) || t.Actor.SetManual((int)Right))
                throw new Exception($"manual interruption lost its own display stop={stop}, dpi={ratio}, before={before}, after={after}");
            UntilGround(t);
            Check(!t.Actor.InTransit && t.Motion.DisplayArea==live && t.At.Foot.Ground.Supports(t.Actor.X) &&
                CloseTo(t.Actor.X,after.X) && t.At.Foot.Y==live.Work.Bottom && t.Actor.BeginManual(),
                $"a displaced manual jump releases input at its actual foot and allows re-entry, stop={stop}, dpi={ratio}");
            t.Actor.EndManual();
        }
    }
}
