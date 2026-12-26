using System.Windows;

namespace Avatar;

internal static class SpacingChecks
{
    private static readonly Rect Body=new(111,116,78,84);
    private const double Dt=.025;
    private enum RouteCase { Steady, Tight, Brief, Resume, Slow, SlowLeft, Wall }

    private static Walker[] Group(MeetingSpace space,int count,bool automatic)
    {
        space.Plan.Automatic=automatic;
        space.Plan.SetHome(1,false);
        var pets=Enumerable.Range(0,count).Select(i=>new Walker(i,space,
            new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(13+i))
        {
            SizePercent=80, SpeedPercent=100,
            Options=new(true,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.Off)
        }).ToArray();
        foreach (var pet in pets) space.Attach(pet);
        return pets;
    }

    // Fix the destinations, not the steps. Run the real stride clock in
    // both callback orders, with the common speed first and mixed speeds
    // only as a stress case.
    private static void Follow(int count,bool reverse,RouteCase test)
    {
        var space=new MeetingSpace(new Random(104));
        // Manual line walking retains the old no-overtaking policy. The native
        // automatic policy is also exercised here and in PassingChecks.
        var pets=Group(space,count,automatic:false);
        var desk=new DesktopArea(new Rect(0,0,12500,1040),1,Monitor:new Rect(0,0,12500,1080));
        var track=WalkTrack.Place(desk,Body,0,out _,false,80);
        var route=Corridor.For(desk,track,false);
        foreach (var p in pets) p.Advance(route,track,default,false,0,0);
        double gap=MeetingSpace.Threshold(pets[0],pets[1]);
        double initial=gap*(test==RouteCase.Tight ? .78 : 1.15);
        int direction=test==RouteCase.SlowLeft ? -1 : 1;
        bool wall=test==RouteCase.Wall, slow=test is RouteCase.Slow or RouteCase.SlowLeft;
        double end=wall ? route.Clamp(route.Right) : direction==1 ? 11000 : 1100;
        foreach (var p in pets)
        {
            if (slow) p.SpeedPercent=p.Lane==0 ? 75 : 125;
            p.NewPath();
            p.Place(route,(wall ? 12100 : 6000)-p.Lane*initial*direction,false);
            p.Aim(end);
        }
        var order=reverse ? pets.Reverse().ToArray() : pets;
        var step=new double[count];
        var pose=new int[count];
        var switches=new int[count];
        var feet=new int[count];
        bool clear=true,smooth=true,cycle=true;
        for (int tick=0;tick<400;tick++)
        {
            if (tick==100 && test is RouteCase.Brief or RouteCase.Resume) pets[0].Aim(pets[0].X);
            if (tick==112 && test==RouteCase.Brief || tick==164 && test==RouteCase.Resume) pets[0].Aim(end);
            if (tick==164 && wall) pets[0].Aim(1000);
            foreach (var p in order)
            {
                int i=p.Lane;
                double before=p.X;
                var draw=p.Advance(route,track,default,false,Dt,(tick+1)*Dt,false);
                if (i==0) continue;
                int frame=draw.Pose.Index;
                double move=direction*(p.X-before);
                if (tick>0)
                {
                    if (frame<3 != (pose[i]<3)) switches[i]++;
                    if (frame>=3 && pose[i]>=3 && frame!=pose[i])
                    {
                        cycle &= (frame-pose[i]+4)%4==1;
                        feet[i]++;
                    }
                    if (!wall || tick<164) smooth &= Math.Abs(move-step[i])<1;
                }
                cycle &= move>=-1e-6 && (move<1e-6 || frame>=3);
                pose[i]=frame;
                step[i]=move;
            }
            for (int i=1;i<count;i++)
            {
                if (wall && tick>=164 && i==1) continue; // the leader turns and passes
                double separation=direction*(pets[i-1].X-pets[i].X);
                clear &= separation+1e-5>=Math.Min(initial,gap);
            }
        }
        string label=$"following {test} count={count} reverse={reverse}";
        if (wall) clear &= pets[0].X<pets[^1].X && Math.Abs(pets[1].X-end)<.001;
        else
        {
            int expected=test switch { RouteCase.Tight=>1,RouteCase.Resume=>2,_=>0 };
            double leadStep=MotionV4.Rate(pets[0].SpeedPercent)*track.TravelScale*Dt;
            for (int i=1;i<count;i++)
            {
                smooth &= switches[i]==expected && Math.Abs(step[i]-leadStep)<.001;
                clear &= direction*(pets[i-1].X-pets[i].X)>=gap-.001;
            }
        }
        Checks.Check(clear && smooth && cycle && feet.Skip(1).All(f=>f>6),label);
    }

    private sealed class Desk : IEnvironmentSource
    {
        public Reading Read()=>new(new DesktopArea(new Rect(0,0,1920,1040),1,
            Monitor:new Rect(0,0,1920,1080)),0);
    }

    // No forced route. A shared destination during a pass must not insert
    // a single standing image between two steps in the same direction.
    private static void Roam(int count,bool reverse,bool automatic)
    {
        var scene=new Scene(new Desk());
        var pets=Group(new MeetingSpace(new Random(104)),count,automatic);
        var motions=Enumerable.Range(0,count).Select(i=>new WalkMotion(Body,i,new Random(7+i))).ToArray();
        var order=reverse ? pets.Reverse().ToArray() : pets;
        var last=new (double step,bool walking)[count];
        var prior=new (double step,bool walking)[count];
        int flashes=0,steps=0;
        for (int tick=1;tick<=4800;tick++)
        {
            double now=tick*Dt;
            scene.Update(now);
            foreach (var p in order)
            {
                int i=p.Lane;
                double x=p.X;
                var r=motions[i].Advance(scene,scene.Area!.Value,p,default,false,false,Dt,now);
                motions[i].RecordDrawing(r.Foot.X,r.Foot.Y);
                bool walking=r.Action.Pose.Index>=3;
                if (walking && !last[i].walking && prior[i].walking && (p.X-x)*prior[i].step>1e-6) flashes++;
                if (Math.Abs(p.X-x)>1e-6) steps++;
                prior[i]=last[i];
                last[i]=(p.X-x,walking);
            }
        }
        Checks.Check(flashes==0 && steps>count*2400,$"unforced passing automatic={automatic} count={count} reverse={reverse} flashes={flashes}");
    }

    public static void Run()
    {
        foreach (int n in new[]{2,6})
        foreach (bool reverse in new[]{false,true})
        {
            foreach (var test in Enum.GetValues<RouteCase>()) Follow(n,reverse,test);
            Roam(n,reverse,false);
            Roam(n,reverse,true);
        }
    }
}
