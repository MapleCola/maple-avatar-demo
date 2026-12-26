using static Avatar.ManualKeys;
namespace Avatar;
internal static partial class Checks
{
    private static void TeamSeam()
    {
        int center=0,pose=0,still=0;
        foreach(int sign in new[]{1,-1})
        foreach(int hz in new[]{20,40,60,120})
        {
            var screens=sign==1 ? new SideBySide(west,east):new SideBySide(east,west);
            var crossing=Controlled(-335*sign,866,scene:new Scene(screens));
            var control=Controlled(960,1032);
            SendControl(crossing,sign==1?Right:Left);
            SendControl(control,sign==1?Right:Left);
            bool passed=false;
            for(int i=1;i<=5*hz;i++)
            {
                var normal=control.Tick(1d/hz);
                var seam=crossing.Tick(1d/hz);
                passed|=crossing.Motion.CrossingDisplay;
                double actual=seam.Foot.X+335*sign, expected=normal.Foot.X-960;
                if(Math.Abs(actual-expected)>.000001 && center++==0)
                    Console.WriteLine($"SEAM-DISTANCE sign={sign} hz={hz} tick={i} expected={expected:F3} actual={actual:F3}");
                if(seam.Action.Pose.Index!=normal.Action.Pose.Index && pose++==0)
                    Console.WriteLine($"SEAM-POSE sign={sign} hz={hz} tick={i} expected={normal.Action.Pose.Index} actual={seam.Action.Pose.Index}");
            }
            if(!passed || crossing.Motion.CrossingDisplay || !crossing.Actor.ManualActive ||
               crossing.Motion.DisplayArea!=screens.Live[1])throw new Exception("flat seam crossing not completed");
            SendControl(crossing,sign==1?Left:Right);
            crossing.WaitFor(()=>crossing.Motion.CrossingDisplay && crossing.Actor.X*sign<25,140);
            SendControl(crossing,None);
            for(int n=0;n<60;n++)
                if(crossing.Tick(.025).Action.Pose.Index is 1 or 2)still++;
            if(!crossing.Motion.CrossingDisplay)throw new Exception("stopped inside the seam fixture failed");
        }
        Console.WriteLine($"SEAM differences position={center} gait={pose} idle-frames={still}");
        Check(center==0 && pose==0 && still>0,
            "an equally scaled desktop seam preserves manual travel, gait and breathing at 20–120 Hz");
    }
}
