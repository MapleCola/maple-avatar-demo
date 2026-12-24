using System;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static (DirectDrag Gesture,Point Pointer) PressBody(Hiker h)
    {
        var standing=Sample.Make(h.Library.Groups[0][0]);
        var draw=SpriteLayout.Plan(h.Motion.DisplayArea,h.At,standing,h.At.Picture(h.Actor.Rails.Jump));
        var p=new Point(draw.Center,draw.ContactY-32*h.At.Path.Scale);
        var drag=new DirectDrag();
        if (!drag.Press(h.Actor,p,draw,h.At.Path.Scale,h.At.Action.Pose,1,h.Time,new int[1]))
            throw new Exception($"missed visible sample in {h.At.Foot.Mode}");
        return (drag,p);
    }

    private static void CheckPullDown()
    {
        var w=Layout12();
        w.Windows=[w.Edge(6,840,306,1170,762)];
        var h=new Hiker(w);
        h.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
        h.Wait(()=>h.At.Climbing?.Pose.Phase==RailPhase.Edge && h.At.Foot.Y<900);
        var (drag,p)=PressBody(h);
        var lower=new Point(p.X,p.Y+130);
        Check(drag.Track(h.Actor,h.Motion,lower,h.Time) && h.Space.IsHeld(h.Actor),
            "drag grabs the visible body during a window ascent");
        var held=h.Tick();
        Check(held.Foot.Mode==TravelMode.Held && held.Climbing==null && h.Actor.Booking==null &&
            h.Actor.Rail==null && !h.Actor.Rails.Active,
            "taking hold clears the guide, climb frames and reservation");
        drag.Finish(h.Actor,h.Motion,h.Scene,lower,h.Time);
        h.Wait(()=>h.At.Foot.Mode==TravelMode.Walking,40);
        Check(h.At.Foot.Ground.Id==0 && h.At.Foot.Y==1392 && !h.Actor.Touching,
            "after being pulled off a window the pet lands below without a tap");
        Check(h.Space.Avoids(6) && !h.Space.Avoids(0),"the route's window is paused, not the launch floor");
        CheckWindowPause();
        CheckWindowOwnerPause();
        CheckRailGrab(true);
        CheckRailGrab(false);
        CheckJumpGrab();
        CheckPullOrigin();
        foreach (var state in new[]{"approach","prepare","jump","rail","standing"})
            CheckPeerPull(state);
    }

    private static void CheckPullOrigin()
    {
        foreach (var phase in new[]{"prepare","takeoff","catch","departing ledge"})
        {
            var w=Layout12();
            bool rail=phase=="catch", fromWindow=phase=="departing ledge";
            w.Windows=[rail?w.Edge(41,840,69,1170,762):w.Edge(41,0,1220,3439,150)];
            var h=new Hiker(w);
            h.Actor.Options=new(true,8,Intensity.High,rail?Intensity.Off:Intensity.High,
                Intensity.Off,rail?Intensity.High:Intensity.Off);
            if(fromWindow)
            {
                h.Tick();
                h.Drop(new Point(1450,1220));
                w.Windows=[w.Windows[0],w.Edge(42,0,1040,3439,125)];
            }
            h.Wait(()=>rail?h.At.Climbing.HasValue:h.At.Foot.Mode==TravelMode.Prepare);
            if(phase=="takeoff") h.Tick(.165);
            var (drag,p)=PressBody(h);
            var target=new Point(p.X-130,p.Y+400);
            drag.Finish(h.Actor,h.Motion,h.Scene,target,h.Time);
            h.Tick();
            Check(h.At.Foot is {Ground.Id:0, Mode:TravelMode.Land} &&
                h.Space.Avoids(41)==fromWindow && !h.Space.Avoids(42),
                $"before rising, only a real departure ledge can be paused, phase={phase}");
        }

        foreach (bool rail in new[]{false,true})
        {
            var w=Layout12();
            w.Windows=[rail?w.Edge(44,840,69,1170,762):w.Edge(44,0,1220,3439,150)];
            var h=new Hiker(w);
            h.Actor.Options=new(true,8,Intensity.High,rail?Intensity.Off:Intensity.High,
                Intensity.Off,rail?Intensity.High:Intensity.Off);
            h.Wait(()=>rail?h.At.Climbing.HasValue:h.At.Foot.Mode==TravelMode.Prepare);
            var (drag,p)=PressBody(h);
            h.Wait(()=>h.At.Foot.Y<1280,30);
            drag.Finish(h.Actor,h.Motion,h.Scene,new(p.X,p.Y+120),h.Time);
            Check(h.Space.Avoids(44) && h.Actor.Booking==null && h.Actor.Rail==null,
                $"a press just before lift can turn into a real grip once rising, rail={rail}");
        }
        var world=Layout12();
        world.Windows=[world.Edge(43,840,69,1170,762)];
        var climber=new Hiker(world);
        climber.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
        climber.Wait(()=>climber.At.Climbing?.Pose.Phase==RailPhase.Hold);
        var (press,where)=PressBody(climber);
        climber.Wait(()=>climber.At.Foot.Mode==TravelMode.Walking,60);
        double x=climber.Actor.X;
        press.Finish(climber.Actor,climber.Motion,climber.Scene,new(where.X+300,where.Y+1500),climber.Time);
        Check(!climber.Space.Avoids(43) && climber.Actor.X==x && !climber.Actor.Touching,
            "an expired press cannot grab a pet after a natural fall or pause the previous window");
    }

    private static void CheckWindowPause()
    {
        var w=Layout12();
        w.Windows=[w.Edge(6,840,306,1170,762)];
        var a=new Hiker(w);
        var b=new Hiker(w,1,a);
        a.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
        a.Wait(()=>a.At.Climbing?.Pose.Phase==RailPhase.Edge && a.At.Foot.Y<900);
        var (drag,p)=PressBody(a);
        var floor=new Point(p.X,1392-32*a.At.Path.Scale);
        drag.Track(a.Actor,a.Motion,floor,a.Time);
        for(int i=0;i<100;i++) a.Tick();
        Check(a.Space.IsHeld(a.Actor) && !a.Space.Avoids(6),"holding for five seconds does not start the window timer");
        drag.Finish(a.Actor,a.Motion,a.Scene,floor,a.Time);
        double release=a.Time;
        b.Time=release;
        a.Actor.Options=b.Actor.Options=new(true,8,Intensity.High,Intensity.High,Intensity.Off,Intensity.High);
        bool first=false,second=false;
        bool OnTarget(Hiker h,nint id)=>h.Actor.Booking?.Id==id || h.Actor.Rail?.Area.Target==id ||
            h.At.Foot.Ground.Id==id || h.At.Climbing?.Route.Area.Target==id;
        // Alternate callback order, move/resize the same window, then expose
        // an independent edge and try the original window with a low jump.
        for(int i=0;i<5998;i++)
        {
            if(i==400) w.Windows=[w.Edge(6,200,285,2200,860)];
            if(i==1000) w.Windows=[w.Edge(7,0,1210,3439,134),w.Windows[0]];
            if(i==3200) w.Windows=[w.Edge(6,0,1210,3439,134)];
            if(i==5000) w.Windows=[w.Edge(6,840,306,1170,762)];
            if((i&1)==0) { b.Tick(); a.Tick(); } else { a.Tick(); b.Tick(); }
            if(OnTarget(a,6) || OnTarget(b,6)) throw new Exception($"early return after {i*.05}s");
            first|=a.At.Foot is {Mode:TravelMode.Land,Ground.Id:7};
            second|=b.At.Foot is {Mode:TravelMode.Land,Ground.Id:7};
        }
        Check(first && second,"both pets still reach the other window while the first is paused");
        var planner=new ClimbPlanner(Profile12,0,new Random(9));
        FrameRoute? Route()=>planner.Pick(a.Scene,w.Floor,a.Actor,a.At.Foot.Ground,100,sideOnly:true);
        Check(a.Space.Avoids(6) && Route()==null && Math.Abs(a.Time-release-299.9)<.00001,
            "no approach, takeoff, climb or landing by either pet for 299.9 seconds");
        a.Time=release+300;
        a.Tick(0);
        Check(!a.Space.Avoids(6) && Route()?.Area.Target==6,"the same window is eligible exactly 300 seconds after mouse-up");
        a.Wait(()=>a.At.Climbing?.Route.Area.Target==6);
        Check(a.Actor.Rails.Active,"a normal climb resumes after the exclusion expires");
    }

    private sealed class OwnerProbe : IEnvironmentSource
    {
        public uint? Pid=91;
        public int Calls;
        public Reading Read()=>default;
        public uint? WindowOwner(nint handle)
        {
            if (handle!=6) throw new Exception("unexpected owner lookup");
            Calls++;
            return Pid;
        }
    }

    private static void CheckWindowOwnerPause()
    {
        var source=new OwnerProbe();
        var scene=new Scene(source);
        var space=new MeetingSpace();
        void Both(double t) {space.Expire(t,scene);space.Expire(t,scene);}
        Both(0);
        Check(source.Calls==0,"no window queries while the shared pause list is empty");
        space.PulledDown(6,10,scene,91);
        source.Pid=null;
        for (int i=0;i<3600;i++) Both(10+i/120.0);
        Check(space.Avoids(6) && source.Calls<=31,
            "unknown owner or missing surface preserves the pause with shared, throttled checks");
        source.Pid=92;
        Both(41);
        Check(!space.Avoids(6),"a new owner of the same number does not inherit a pull-down");
        space.PulledDown(6,42,scene,91);
        Check(!space.Avoids(6),"a different owner at mouse-up cannot acquire the previous owner's pause");
        space.PulledDown(6,50,scene,92);
        source.Pid=0;
        Both(51);
        Check(!space.Avoids(6),"a confirmed close ends the pause before the number is reused");
        source.Pid=92;
        space.PulledDown(6,52,scene,92);
        Both(351.999);
        Check(space.Avoids(6),"the same off-screen owner stays paused for 299.999 seconds");
        int calls=source.Calls;
        Both(352);Both(358);
        Check(!space.Avoids(6) && source.Calls==calls,"exact expiry stops owner queries immediately");
    }

    private static void CheckRailGrab(bool rope)
    {
        var w=Layout12();
        w.Windows=[w.Edge(11,840,69,1170,762)];
        var library=new Library();
        library.Groups[rope?8:9][0].Error="other family unavailable";
        var h=new Hiker(w,images:library);
        h.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
        void Start()=>h.Wait(()=>h.At.Climbing is {Route.Exit:null} c &&
            c.Pose.Phase==(rope?RailPhase.Rope:RailPhase.Ladder) && c.Pose.Y<1180);
        Start();
        var (drag,p)=PressBody(h);
        var lower=new Point(p.X,p.Y+55);
        drag.Track(h.Actor,h.Motion,lower,h.Time);
        h.Tick();
        drag.End(h.Actor,h.Motion);
        h.Tick();
        Check(!h.Space.Avoids(11) && h.At.Foot.Mode==TravelMode.Falling && !DirectDrag.Available(h.Actor),
            $"cancelled grab and subsequent fall never start a timer, rope={rope}");
        Start();
        (drag,p)=PressBody(h);
        var target=new Point(2730,1210-32*h.At.Path.Scale);
        w.Windows=[w.Edge(12,2360,1210,740,145),w.Windows[0]];
        drag.Track(h.Actor,h.Motion,target,h.Time);
        var frame=h.Tick();
        Check(frame.Foot is {Mode:TravelMode.Held,X:2730,Y:1210} && frame.Climbing==null,
            $"the held body keeps the clicked pixel without a rail, rope={rope}");
        drag.Finish(h.Actor,h.Motion,h.Scene,target,h.Time);
        h.Tick();
        Check(h.At.Foot is {Mode:TravelMode.Land,Ground.Id:12} && h.Space.Avoids(11) && !h.Space.Avoids(12),
            $"a climb with no top exit still identifies the source when dropped on a lower window, rope={rope}");
    }

    private static void CheckJumpGrab()
    {
        var w=Layout12();
        w.Windows=[w.Edge(21,0,1220,3439,150)];
        var h=new Hiker(w);
        h.Actor.Options=new(true,8,Intensity.High,Intensity.High,Intensity.Off,Intensity.Off);
        h.Wait(()=>h.At.Foot is {Mode:TravelMode.Jump,Y:<1300});
        var (drag,p)=PressBody(h);
        drag.Finish(h.Actor,h.Motion,h.Scene,new(p.X,p.Y+400),h.Time);
        double first=h.Time;
        h.Wait(()=>h.At.Foot.Mode==TravelMode.Walking,30);
        Check(h.Space.Avoids(21) && h.Actor.Booking==null && h.Motion.Visits==(0,0) &&
            h.At.Foot.Ground.Id==0 && !h.Actor.Touching,
            "press and mouse-up between jump ticks interrupt the flight and do not count a visit");
        h.Actor.Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        void PlaceAt(double x,double y)
        {
            var (g,_)=PressBody(h);
            g.Finish(h.Actor,h.Motion,h.Scene,new(x,y-32*h.At.Path.Scale),h.Time);
            h.Wait(()=>h.At.Foot.Mode==TravelMode.Walking,30);
        }
        PlaceAt(945,1392);
        PlaceAt(1480,1220);
        Check(h.At.Foot.Ground.Id==21 && h.Space.Avoids(21),"manual placement on a paused window remains available");
        h.Time=first+45;
        PlaceAt(1900,1392);
        w.Windows=[w.Edge(22,0,1220,3439,150)];
        h.Actor.Options=new(true,8,Intensity.High,Intensity.High,Intensity.Off,Intensity.Off);
        h.Wait(()=>h.At.Foot is {Mode:TravelMode.Walking,Ground.Id:22});
        Check(h.Space.Avoids(21) && !h.Space.Avoids(22),"a replacement window at identical coordinates has its own identity");
        PlaceAt(1650,1392);
        h.Time=first+300;
        h.Tick(0);
        Check(h.Space.Avoids(21) && h.Space.Avoids(22),"another pull from a standing ledge restarts only that window's interval");
        h.Time=first+345;
        h.Tick(0);
        Check(!h.Space.Avoids(21) && h.Space.Avoids(22),"two windows expire independently");
    }

    private static void CheckPeerPull(string state)
    {
        var w=Layout12();
        bool rail=state=="rail";
        w.Windows=[rail?w.Edge(31,700,306,2020,760):w.Edge(31,0,1220,3439,150)];
        var a=new Hiker(w);
        var b=new Hiker(w,1,a);
        a.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        a.Tick();
        a.Drop(new(rail?1710:2820,w.Windows[0].Frame.Top));
        a.Wait(()=>a.At.Foot.Mode==TravelMode.Walking);
        b.Time=a.Time;
        b.Actor.Options=new(true,8,Intensity.High,rail?Intensity.Off:Intensity.High,
            Intensity.Off,rail?Intensity.High:Intensity.Off);
        b.Wait(()=>state switch
        {
            "approach"=>b.Actor.Approach.HasValue && b.Actor.Booking?.Id==31,
            "prepare"=>b.At.Foot.Mode==TravelMode.Prepare,
            "jump"=>b.At.Foot is {Mode:TravelMode.Jump,Y:<1300},
            "rail"=>b.At.Climbing?.Pose.Phase==RailPhase.Edge,
            _=>b.At.Foot is {Mode:TravelMode.Walking,Ground.Id:31}
        });
        a.Time=b.Time;
        var (drag,p)=PressBody(a);
        drag.Finish(a.Actor,a.Motion,a.Scene,new(p.X,p.Y+1500),a.Time);
        Check(b.Actor.Booking==null && b.Actor.Rail==null && !b.Actor.Approach.HasValue,
            $"no stale reservation before the next peer tick, state={state}");
        for(int i=0;i<26;i++) { b.Tick(); a.Tick(); }
        Check(b.At.Foot.Mode==TravelMode.Walking && b.At.Foot.Ground.Id==(state=="standing"?31:0) &&
            b.At.Climbing==null && !b.Actor.Rails.Active && a.At.Foot.Ground.Id==0,
            $"interrupt a new approach without dislodging a settled neighbour, state={state}");
    }
}
