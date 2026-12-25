using System;

namespace Avatar;

internal static partial class Checks
{
    // Preserve the real side coordinates and guide gaps. Lower just the
    // inaccessible tops to run the successful-crest and interruption cases.
    private static void LowerTops(World w)
    {
        for(int i=0;i<w.Windows.Length;i++)
        {
            var a=w.Windows[i];
            var f=a.Frame;
            if(a.Target is 1 or 2)
                w.Windows[i]=a with {Frame=new System.Windows.Rect(f.Left,306,f.Width,f.Bottom-306)};
        }
    }

    // For the frequency test with walking disabled, lose support during
    // ascent so the next trial can start at exactly the same floor X.
    private static void RepeatVerticalTrip(World w,WalkResult result)
    {
        if(result.Climbing?.Pose.Phase==RailPhase.Edge)w.Windows=[];
        else if(w.Windows.Length==0 && result.Foot.Mode==TravelMode.Walking)
            w.Windows=[w.Edge(102,1100,306,1210,713)];
    }

    private static void CheckRopeDrop()
    {
        CheckRailDrop(true);
        CheckRailDrop(false);
    }

    private static void CheckRailDrop(bool rope)
    {
        var w=Layout12();
        var accessible=w.Edge(6,840,306,1170,525);
        w.Windows=[accessible];
        string name=rope?"rope":"ladder";
        Hiker Start()
        {
            var library=new Library();
            // Exercise each real motion regardless of the planner's random preference.
            library.Groups[rope?8:9][0].Error="other family unavailable";
            var walker=new Hiker(w,images:library);
            walker.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
            return walker;
        }
        var h=Start();
        h.Wait(()=>h.At.Climbing is { Route.Exit:not null, Pose.Phase:RailPhase.Edge } rail &&
            rail.Pose.Y<rail.Route.Top+70);
        var top=h.At.Climbing!.Value.Route;
        Check(top.Rope==rope,$"{name} selected for a climb with an upper landing");
        w.Windows=[];
        var last=h.At.Foot;
        for(int i=0;i<6 && h.At.Climbing!=null;i++)
        {
            last=h.At.Foot;
            h.Tick();
        }
        var first=h.At;
        Check(first.Climbing==null && first.Foot.Mode==TravelMode.Falling &&
            first.Foot.X==last.X && first.Foot.Y==last.Y &&
            first.Picture(h.Actor.Rails.Jump)!=null && h.Actor.Rail==null && !h.Actor.Rails.Active &&
            h.Actor.Booking==null && h.Motion.Visits==(0,0),
            $"{name} lost its upper landing and drops from the last grip without a guide or reservation");
        int frames=0;
        double dy=0;
        while(h.At.Foot.Mode==TravelMode.Falling && frames<30)
        {
            var before=h.At.Foot;
            var next=h.Tick();
            var delta=next.Foot.Y-before.Y;
            if(next.Foot.X!=last.X || delta<=0 || next.Climbing!=null ||
                next.Foot.Mode==TravelMode.Falling && delta<=dy)
                throw new Exception($"{name} fall did not accelerate straight down");
            dy=delta;
            frames++;
        }
        Check(frames>=4 && h.At.Foot.Mode==TravelMode.Land && h.At.Foot.Ground.Id==0 &&
            h.At.Foot.Y==w.Floor.Work.Bottom,$"{name} falls continuously to the floor and lands");
        double walked=h.Actor.Walked;
        h.Wait(()=>h.At.Foot.Mode==TravelMode.Walking && h.Actor.Walked>walked,100);
        Console.WriteLine($"{name.ToUpperInvariant()} DROP y={last.Y}->{top.Start} fallTicks={frames} step=0.05");
        // A lower window behind the climbing window is visible in the gap below it.
        w.Windows=[accessible];
        var second=Start();
        second.Wait(()=>second.At.Climbing is { Route.Exit:not null, Pose.Phase:RailPhase.Edge } rail &&
            rail.Pose.Y<rail.Route.Top+70);
        double x=second.At.Foot.X;
        w.Windows=[w.Edge(7,x-360,1140,720,190)];
        second.Wait(()=>second.At.Foot.Mode==TravelMode.Land,50);
        Check(second.At.Foot.Ground.Id==7 && second.At.Foot.Y==1140 && second.At.Foot.X==x,
            $"{name} release lands on the visible lower window before reaching the floor");

        w.Windows=[w.Edge(6,840,306,1170,762)];
        var exit=Start();
        exit.Wait(()=>exit.At.Climbing?.Pose.Phase==RailPhase.Crest);
        var route=exit.At.Climbing!.Value.Route;
        exit.Wait(()=>exit.At.Foot.Mode==TravelMode.Land,20);
        Check(route.Rope==rope && exit.At.Foot is { Ground.Id:6,Y:306 } &&
            exit.At.Foot.X==route.LandX && exit.Actor.Booking==null,
            $"{name} crosses the crest onto the accessible upper window");
    }
}
