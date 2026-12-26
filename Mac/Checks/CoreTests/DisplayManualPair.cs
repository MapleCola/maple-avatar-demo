using System.Windows;
using static Avatar.ManualKeys;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckDisplayManualPair()
    {
        var high=east with {Work=new(0,-1180,3840,2046),Monitor=new(0,-1240,3840,2160),Dpi=2};
        foreach(var second in new[]{east,high})
        {
            var src=new SideBySide(west,second);
            var t=Controlled(-335,866,scene:new Scene(src));
            SendControl(t,Right);
            t.WaitFor(()=>t.Motion.CrossingDisplay && t.Actor.X>=-40,300);
            double x=t.Actor.X;
            SendControl(t,Left);
            t.Tick(.025);
            Check(t.Actor.X>x && !t.At.Action.Pose.Right,"user can turn at the seam without reversing the previous stride");
            SendControl(t,Right);
            t.Tick(.10);
            SendControl(t,None);
            x=t.Actor.X;
            t.Tick(.025);
            Check(t.Actor.X>x && t.Actor.X-x<6,"the seam respects the manual controller's easing");
            for(int n=0;n<20;n++)t.Tick(.025);
            x=t.Actor.X;
            t.Tick(.1);
            Check(t.Motion.CrossingDisplay && t.Actor.X==x,"a stopped walker stays exactly on its two-display contact");
            SendControl(t,Right);
            t.WaitFor(()=>t.Motion.DisplayArea==second && !t.Motion.CrossingDisplay && t.Actor.X>400,220);
            Check(t.Actor.ManualActive && t.Actor.Route.Platform.Work==second.Work && t.At.Foot.Y==866 &&
                t.Actor.Drive!.Velocity>0,"the active manual controller continues beyond the arrival edge");
            SendControl(t,Left);
            t.WaitFor(()=>t.Motion.DisplayArea==west && !t.Motion.CrossingDisplay && t.Actor.X< -160,360);
            Check(t.Actor.ManualActive && t.Actor.Route.Platform.Work==west.Work,"a held key can turn and walk all the way back");
            SendControl(t,Right);
            t.WaitFor(()=>t.Motion.DisplayArea==second && t.Motion.CrossingDisplay,220);
            t.Actor.EndManual();
            t.WaitFor(()=>!t.Motion.CrossingDisplay,130);
            x=t.Actor.X;
            for(int n=0;n<50;n++)t.Tick(.025);
            Check(!t.Actor.ManualActive && t.Actor.X==x && t.Motion.DisplayArea==second &&
                t.At.Foot.Ground.Supports(x),"focus loss settles the current foot without a stale return trip");
            Console.WriteLine($"PAIR actual controller dpi={second.Dpi} settled={x}");
        }
    }
}
