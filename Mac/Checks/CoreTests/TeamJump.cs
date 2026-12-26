using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckTeamJump()
    {
        var step=east with {Work=new Rect(0,24,1440,800)};
        foreach(int lift in new[]{0,900})
        {
            var src=new SideBySide(west,step);
            var t=new Tour(new World(),163,scene:new Scene(src));
            t.Space.Plan.Automatic=true;
            t.Actor.Options=new(false,8,Intensity.Brisk,Intensity.Normal,Intensity.Off,Intensity.Off);
            t.WaitFor(()=>t.Motion.CrossingDisplay && t.At.Foot.Flying && t.At.Foot.Ms>=300,18000);
            var keep=t.Motion.DisplayArea;
            var work=keep.Work;
            var monitor=keep.Monitor;
            var live=keep with {
                Work=new Rect(work.Left,work.Top-lift,work.Width,work.Height),
                Monitor=new Rect(monitor.Left,monitor.Top-lift,monitor.Width,monitor.Height)};
            src.Live=[live];
            double Step()
            {
                double before=t.At.Foot.Y-t.Motion.DisplayArea.Monitor.Top;
                var foot=t.Tick(.025).Foot;
                double y=foot.Y-t.Motion.DisplayArea.Monitor.Top;
                if(!double.IsFinite(y) || Math.Abs(y-before)>24 || foot.X!=t.Actor.X)
                    throw new Exception($"display hop lost local contact lift={lift} {before}->{y} mode={foot.Mode}");
                return y;
            }
            for(int i=0;i<8 && t.At.Foot.Mode==TravelMode.Skip;i++)Step();
            Check(t.Motion.DisplayArea==live && t.Motion.CrossingDisplay && t.At.Foot.Mode==TravelMode.Falling,
                $"display loss preserves the airborne foot and its local height, lift={lift}");
            // A second event changes only the top inset, leaving the floor fixed.
            var inset=live with {Work=new Rect(work.Left,work.Top-lift+1,work.Width,work.Height-1)};
            src.Live=[inset];
            for(int i=0;i<8 && t.Motion.DisplayArea!=inset;i++)Step();
            Check(t.Motion.DisplayArea==inset && t.At.Foot.Mode==TravelMode.Falling && t.At.AirFrame,
                $"a second geometry notification cannot end an interrupted display jump, lift={lift}");
            for(int i=0;i<200 && (t.Motion.CrossingDisplay || t.At.Foot.Hold);i++)Step();
            Check(!t.Motion.CrossingDisplay && !t.Actor.InTransit && t.Motion.DisplayArea==inset &&
                t.At.Foot.Mode==TravelMode.Walking && t.At.Foot.Y==inset.Work.Bottom &&
                t.At.Foot.Ground.Supports(t.Actor.X),
                $"interrupted display hop clears the edge and lands on the retained floor, lift={lift}");
        }
        CheckTeamLocalAir();
    }

    private static void CheckTeamLocalAir()
    {
        foreach(bool jump in new[]{false,true})
        {
            // The ordinary running-hop reference uses an open, uncatalogued floor.
            var world=new World {Floor=World.Home with {DisplayId=east.DisplayId}};
            var src=new SideBySide(east);
            var t=jump ? new Tour(world,220) : new Tour(world,220,scene:new Scene(src));
            if(jump)
            {
                t.Actor.Trait=Temper.Lively;
                for(int i=0;i<6000 && !(t.At.Foot.Mode==TravelMode.Skip && t.At.Foot.Ms>=250);i++)
                    t.Tick(.025);
            }
            else
            {
                t.Tick();
                t.Drop(665,350,Sample.Make(new Library().Groups[0][0]));
                t.Tick(.05);
            }
            var before=t.At.Foot;
            if(!before.Flying || t.Motion.CrossingDisplay || before.Ground.Id!=0)
                throw new Exception("bad local air fixture");
            var old=t.Motion.DisplayArea;
            double dx=old.Monitor.Width,dy=old.Monitor.Height;
            var live=old with {Work=new Rect(old.Work.Left-dx,old.Work.Top-dy,old.Work.Width,old.Work.Height),
                Monitor=new Rect(-dx,-dy,dx,dy)};
            if(jump)world.Floor=live;
            else src.Live=[live];
            t.Scene.Update(t.Time,true);
            var after=t.Tick(.025).Foot;
            Check(t.Motion.DisplayArea==live && after.Flying && t.At.AirFrame &&
                Math.Abs(after.X+dx-before.X)<5 && Math.Abs(after.Y+dy-before.Y)<24 &&
                after.X==t.Actor.X,
                $"an airborne pet follows its own translated display, jump={jump}, before={before}, after={after}");
            for(int i=0;i<110 && t.At.Foot.Hold;i++)t.Tick(.025);
            Check(!t.Actor.InTransit && t.Motion.DisplayArea==live &&
                t.At.Foot.Mode==TravelMode.Walking && t.At.Foot.Y==live.Work.Bottom &&
                t.At.Foot.Ground.Supports(t.Actor.X),
                $"a translated airborne pet lands on the retained monitor, jump={jump}");
        }
    }
}
