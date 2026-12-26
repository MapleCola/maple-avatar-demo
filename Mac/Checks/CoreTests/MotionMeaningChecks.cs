namespace Avatar;

internal static class MotionMeaningChecks
{
    private static bool Near(double a,double b)=>Math.Abs(a-b)<1e-6;
    internal static void Run()
    {
        const double seconds=.68265, apex=69.901653375;
        foreach(double scale in new[]{.75,1,1.5,2})
        {
            var floor=new Ground(0,0,3000,1500,1);
            foreach(bool right in new[]{false,true})
            foreach(double multiplier in new[]{.6,1})
            {
                double speed=75*multiplier*scale;
                var step=WalkPolicy.TrySkip(floor,1000,right,scale,speed,0,0,0,true)!.Value;
                var arc=AirPath.Jump(1000,floor.Y,step.Land,floor.Y,step.Height,step.Seconds*1000);
                var mid=arc.After(341.325);
                double dx=(right ? 1:-1)*speed*seconds;
                Checks.Check(Near(step.Land,1000+dx) && Near(step.Seconds,seconds) &&
                    Near(mid.Y,floor.Y-apex*scale) && Near(mid.X,1000+.5*dx) &&
                    Near(mid.Vy,0) && Near(arc.TimeTo(floor.Y),682.65) &&
                    Near(arc.Vx,mid.Vx) && Near(mid.Vx*1000,(right ? 1:-1)*speed),
                    $"floor jump keeps incoming speed {multiplier} and apex at {scale}x right={right}");
            }
            double ceiling=floor.Y-apex*scale+.01;
            Checks.Check(WalkPolicy.TrySkip(floor,1000,true,scale,75*scale,ceiling,0,0,true)==null &&
                Activity.InPlace(floor,1000,scale,ceiling,0)==null &&
                WalkPolicy.TrySkip(floor,2997,true,scale,75*scale,0,0,0,true)==null &&
                Activity.InPlace(floor,1000,scale,0,0) is {Land:1000} bounce &&
                Near(bounce.Seconds,seconds) && Near(bounce.Height,apex*scale) &&
                Near(MotionV4.FlightSeconds(24*scale,scale),.4),
                $"same acceleration for a smaller hop, ceiling and edge checked at {scale}x");
            double top=floor.Y-180*scale;
            var high=JumpArc.Plan(1000,floor.Y,1100,top,scale,top-48*scale,200*scale)!.Value;
            var ascent=AirPath.Jump(1000,floor.Y,1100,top,high.Height,high.Duration);
            var peak=ascent.After(-ascent.Vy/ascent.Gravity);
            var landing=ascent.After(high.Duration);
            Checks.Check(Near(peak.Y,top-44*scale) && Near(ascent.Gravity,.0012*scale) &&
                Near(landing.Y,top) && landing.Vy>0 && Near(landing.X,1100) &&
                JumpArc.Plan(1000,floor.Y,1100,top,scale,top-8*scale,200*scale)==null,
                $"high jump descends onto the ledge at the same gravity, clearance {scale}x");
        }
        int neutral=0,smiles=0,winks=0;
        var grip=new GripFaces(new Random(183));
        for(int i=0;i<120;i++)
        {
            grip.Begin(automatic:true);
            if(grip.Selected!=null || grip.Next!=null)throw new Exception("new grab requested an expression");
            grip.Begin(automatic:true,playing:true);
            switch(grip.Selected?.Emotion)
            {
                case null:neutral++;break;
                case "E02.0":smiles++;break;
                case "E01.0":winks++;break;
                default:throw new Exception("automatic grab selected an unrelated expression");
            }
        }
        Checks.Check(neutral>0 && smiles>0 && winks>0,"only repeated grabs can ask for a friendly reaction");
        var player=new Player();
        var shown=new HashSet<string>();
        for(int i=0;i<41;i++)
        {
            var m=player.Motion;
            for(int n=0;n<m.Count;n++)shown.Add(m.Action(n));
            player.Advance(m.Duration+.001);
        }
        Checks.Check(Motion.Total==113 && Motion.All.Count(m=>m.IsSelectable)==41 &&
            shown.Count==110 && !shown.Any(k=>k.StartsWith("A10.")) && player.Current==4,
            "manual gallery omits the skill cast and keeps the original data and identifiers");
    }
}
