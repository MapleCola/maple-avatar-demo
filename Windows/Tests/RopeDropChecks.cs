using System;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckRopeDrop()
    {
        CheckRailDrop(true);
        CheckRailDrop(false);
    }

    private static void CheckRailDrop(bool rope)
    {
        var w=Layout12();
        w.Windows=[w.Edge(6,840,69,1170,762)];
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
        h.Wait(()=>h.At.Climbing is { Route.Exit:null, Pose.Phase:RailPhase.Hold });
        var top=h.At.Climbing!.Value.Route;
        Check(top.Rope==rope,$"{name} selected for a climb without an upper landing");
        var last=h.At.Foot;
        for(int i=0;i<20 && h.At.Climbing!=null;i++)
        {
            var r=h.Tick();
            if(r.Climbing is { } c && c.Pose.Phase!=RailPhase.Hold)
                throw new Exception($"{name} descended by hand: {c.Pose.Phase}");
        }
        var first=h.At;
        Check(first.Climbing==null && first.Foot.Mode==TravelMode.Falling &&
            first.Foot.X==last.X && first.Foot.Y==top.Top && first.Foot.Y==last.Y &&
            first.Picture(h.Actor.Rails.Jump)!=null && h.Actor.Rail==null && !h.Actor.Rails.Active &&
            h.Actor.Booking==null && h.Motion.Visits==(0,0),
            $"{name} releases from the summit into an air pose without a retained guide or reservation");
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
        Console.WriteLine($"{name.ToUpperInvariant()} DROP y={top.Top}->{top.Start} fallTicks={frames} step=0.05");
        // A lower window behind the climbing window is visible in the gap below it.
        var second=Start();
        second.Wait(()=>second.At.Climbing is { Route.Exit:null, Pose.Phase:RailPhase.Hold });
        double x=second.At.Foot.X;
        w.Windows=[w.Windows[0], w.Edge(7,x-360,1140,720,190)];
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
