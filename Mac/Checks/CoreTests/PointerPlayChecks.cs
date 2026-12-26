using System.Windows;
using Phase=Avatar.Walker.PointerPhase;

namespace Avatar;

internal static class PointerPlayChecks
{
    internal sealed class Desk(DesktopArea area):IEnvironmentSource
    {
        internal Point? Position;
        internal int Reads;
        internal uint Idle;
        internal Rect Mask=Rect.Empty;
        public Reading Read()=>new(area,Idle);
        public Point? OpenPointer(double now){Reads++;return Position;}
        public bool PointerBlocked(Rect area)=>Rect.Intersect(area,Mask) is {Width:>0,Height:>0};
    }

    // Run the ordinary walk adapter, not a separate simulation of the beats.
    // Positions are measured from the real foot and scale of the first frame.
    internal sealed class Stage
    {
        internal readonly MeetingSpace Space=new(new Random(91));
        internal readonly Walker[] Pets;
        internal readonly WalkMotion[] Drivers;
        internal readonly Desk Input;
        internal readonly WalkResult[] Last;
        internal readonly Scene Scene;
        internal readonly DesktopArea Area;
        internal double Now=1;
        internal Walker Pet=>Pets[0];
        internal int Loads;
        internal Stage(int count=1,int seed=60,bool warm=true,double dpi=1,bool automatic=true)
        {
            Area=new DesktopArea(new Rect(-2500*dpi,-240*dpi,2400*dpi,1080*dpi),dpi);
            Input=new Desk(Area);
            Scene=new Scene(Input);
            Space.Plan.Automatic=automatic;
            Space.Plan.SetHome(1,false);
            var frames=new GreetingFrames(new RestFrames(new Library()));
            if(warm)
            {
                foreach(var slot in frames.Slots)slot.Frame=Sample.Make(slot);
                foreach(int motion in new[]{6,10,11})
                    foreach(var slot in frames.Cached(motion))slot.Frame=Sample.Make(slot);
            }
            Last=new WalkResult[count];
            Pets=new Walker[count];
            Drivers=new WalkMotion[count];
            for(int i=0;i<count;i++)
            {
                Pets[i]=new Walker(i,Space,frames,()=>Loads++,new Random(seed+i));
                Space.Attach(Pets[i]);
                Drivers[i]=new WalkMotion(new Rect(116,108,68,92),i,new Random(seed+100+i));
            }
            Frame();
        }
        internal Point At(double dx,double above,int lane=0) =>
            new(Pets[lane].X+dx*Area.Dpi,Pets[lane].Route.Platform.Floor-above*Area.Dpi);
        internal void Frame(bool reverse=false,double dt=.025)
        {
            Now+=dt;
            Scene.Update(Now);
            for(int n=0;n<Pets.Length;n++)
            {
                int lane=reverse ? Pets.Length-n-1:n;
                Last[lane]=Drivers[lane].Advance(Scene,Area,Pets[lane],default,Scene.Resting,false,dt,Now);
            }
        }
        internal bool Until(Phase wanted,int steps=160)
        {
            for(int i=0;i<steps;i++)
            {
                Frame();
                if(Pet.PointerState==wanted)return true;
            }
            return false;
        }
    }

    private static bool WholeJump(int seed,double dpi,bool warm,out int jumps)
    {
        var s=new Stage(seed:seed,warm:warm,dpi:dpi);
        s.Input.Position=s.At(-165,157);
        bool approached=false,inAir=false,finished=false;
        jumps=0;
        int upFrames=0;
        double distance=0;
        for(int t=0;t<320;t++)
        {
            double prior=s.Pet.X;
            s.Frame(dt:t%3==0 ? .04:t%3==1 ? .025:.016);
            var a=s.Last[0].Action;
            if(s.Pet.PointerState==Phase.Approach && prior!=s.Pet.X)
            {
                double dx=prior-s.Pet.X;
                if(dx<=0 || dx>75*s.Last[0].Path.TravelScale*.04+.001 || a.Pose.Index<3)return false;
                distance+=dx;approached=true;
            }
            if(s.Pet.PointerJumping && (a.Extra?.Expression>0 || a.Pose.Index>=3))return false;
            if(s.Pet.PointerJumping && a.Rise>0)
            {
                if(warm && a.Extra?.Art!=6 || !warm && a.Extra!=null)return false;
                if(!inAir)jumps++;
                upFrames++;
                inAir=true;
            }
            else inAir=false;
            if(s.Pet.PointerState==Phase.Finish)finished=true;
            if(finished && !s.Pet.PlayingPointer)break;
        }
        return approached && distance>20*dpi && finished && !s.Pet.PlayingPointer &&
            jumps is 2 or 3 && upFrames>=26 && s.Loads==0 && !s.Pet.InTransit;
    }

    private static bool Election(bool reverse)
    {
        var s=new Stage(6,warm:false);
        s.Input.Position=s.At(45,54,3);
        int prior=s.Input.Reads;
        bool seen=false;
        for(int tick=0;tick<38;tick++)
        {
            s.Frame(reverse);
            if(s.Pets.Where(p=>p.PlayingPointer).Any(p=>p.Lane!=3))return false;
            seen|=s.Pets[3].PlayingPointer;
        }
        return seen && s.Input.Reads-prior==38;
    }

    // Keep movement and pose clocks still while the shared observation clock
    // runs. Real life poses make every lane busy without hiding the pointer.
    private static Stage Occupied(int count)
    {
        var s=new Stage(count);
        var faces=new GreetingFrames(new RestFrames(new Library()));
        foreach(var slot in faces.Slots)slot.Frame=Sample.Make(slot);
        double x=s.Pet.Route.Center;
        foreach(var pet in s.Pets)
        {
            for(int i=0;i<64;i++)
            {
                pet.Life.Pause(pet,faces,1.6,s.Now);
                if(pet.Life.Current is BreakPose.Smile or BreakPose.Wink or BreakPose.Fidget)break;
                if(i==63)throw new Exception("No busy pose for pointer check");
            }
        }
        foreach(var pet in s.Pets)pet.Place(s.Pet.Route,x+30*pet.Lane,false);
        s.Input.Position=s.At(9,65);
        return s;
    }

    private static void Observe(Stage s,int ticks,bool reverse=false)
    {
        for(int tick=0;tick<ticks;tick++)
        {
            s.Now+=.025;
            s.Scene.Update(s.Now);
            for(int i=0;i<s.Pets.Length;i++)
            {
                var pet=s.Pets[reverse ? s.Pets.Length-1-i:i];
                pet.ObservePointer(s.Scene,s.Area,s.Now,true);
            }
        }
    }

    private static bool BusyGroup(int count,bool reverse,bool immediate)
    {
        var s=Occupied(count);
        if(immediate)s.Pets[1].Life.End();
        Observe(s,25,reverse);
        long id=s.Pet.PointerCue.Id;
        if(id==0 || s.Pets.Any(p=>p.PointerCue.Id!=id ||
            p.PointerCue.Pending(id,s.Now)==immediate || p.PlayingPointer!=(immediate && p.Lane==1)))return false;
        s.Pets[1].Life.End();
        Observe(s,12,reverse);
        if(!s.Pets[1].PlayingPointer || s.Pets.Any(p=>p.PointerCue.Pending(id,s.Now)))return false;
        s.Pets[1].EndPointer(s.Now);
        foreach(var p in s.Pets)p.Life.End();
        Observe(s,240,reverse);
        return s.Pets.All(p=>!p.PlayingPointer);
    }

    private static bool SimultaneousRelease(bool reverse,int releaseTick)
    {
        var s=Occupied(2);
        s.Pets[1].X=s.Pet.X+165;
        Observe(s,releaseTick,reverse);
        long id=s.Pet.PointerCue.Id;
        if(id==0 || s.Pets.Any(p=>!p.PointerCue.Pending(id,s.Now)))return false;
        foreach(var p in s.Pets)p.Life.End();
        Observe(s,8,reverse);
        return s.Pet.PlayingPointer && !s.Pets[1].PlayingPointer;
    }

    private static bool Expired()
    {
        var s=Occupied(2);
        var peer=s.Pets[1];
        peer.X+=300;
        Observe(s,25);
        long id=s.Pet.PointerCue.Id;
        double first=s.Pet.PointerCue.NoticedAt;
        if(!s.Pet.PointerCue.Pending(id,s.Now) || peer.PointerCue.Id!=0)return false;
        Observe(s,90);
        s.Pet.Life.End();
        Observe(s,25);
        if(s.Pet.PlayingPointer || s.Pet.PointerCue.NoticedAt!=first || s.Pet.PointerCue.Pending(id,s.Now))return false;
        peer.X-=300;
        peer.Life.End();
        Observe(s,10);
        return peer.PlayingPointer && peer.PointerCue.Id==id;
    }

    private static bool LostInterest(Action<Stage> change)
    {
        var s=Occupied(1);
        Observe(s,25);
        long id=s.Pet.PointerCue.Id;
        if(!s.Pet.PointerCue.Pending(id,s.Now))return false;
        change(s);
        Observe(s,1);
        return !s.Pet.PointerCue.Pending(id,s.Now) && !s.Pet.PlayingPointer;
    }

    private static bool Rediscovery()
    {
        var s=Occupied(3);
        s.Pets[1].Dozing=true;
        s.Pets[2].Occluded=true;
        Observe(s,24);
        long id=s.Pet.PointerCue.Id;
        if(id==0 || s.Pets[1].PointerCue.Id!=0 || s.Pets[2].PointerCue.Id!=0)return false;
        s.Input.Mask=new Rect(s.Input.Position!.Value.X-1,s.Input.Position.Value.Y-1,3,3);
        Observe(s,1);
        if(s.Pet.PointerCue.Pending(id,s.Now))return false;
        s.Input.Mask=Rect.Empty;
        s.Pets[1].Dozing=s.Pets[2].Occluded=false;
        s.Pets[2].Life.End();
        Observe(s,12);
        if(s.Pets.Any(p=>p.PlayingPointer))return false;
        Observe(s,12);
        long next=s.Pet.PointerCue.Id;
        return next!=id && next!=0 && s.Pets.All(p=>p.PointerCue.Id==next) && s.Pets[2].PlayingPointer;
    }

    private static bool BusySwipe()
    {
        var s=Occupied(2);
        s.Input.Position=s.At(-140,65);
        Observe(s,1);
        s.Input.Position=s.At(85,65);
        Observe(s,1);
        long id=s.Pet.PointerCue.Id;
        if(id==0 || s.Pets.Any(p=>p.PointerCue.Id!=id || p.PointerCue.Pending(id,s.Now)))return false;
        foreach(var p in s.Pets)p.Life.End();
        Observe(s,12);
        if(s.Pets.Any(p=>p.PlayingPointer))return false;
        Observe(s,14);
        return s.Pets.Count(p=>p.PlayingPointer)==1 && s.Pets.Any(p=>p.PointerState==Phase.Notice && p.PointerCue.Id!=id);
    }

    private static bool Retarget(Phase phase)
    {
        var s=new Stage(seed:61);
        s.Input.Position=s.At(-115,phase is Phase.Gather or Phase.Air ? 135:60);
        if(!s.Until(phase))return false;
        s.Input.Position=s.Input.Position.Value with {Y=s.Pet.Route.Platform.Floor-178};
        bool finished=false,done=false;
        for(int i=0;i<500;i++)
        {
            s.Frame();
            if(done && s.Pet.PlayingPointer)return false;
            finished|=s.Pet.PointerState==Phase.Finish;
            done|=!s.Pet.PlayingPointer;
        }
        return finished && done;
    }

    private static bool FollowHand(double drift,double dpi,int ticks=24)
    {
        var s=new Stage(dpi:dpi);
        var origin=s.At(-150,65);
        s.Input.Position=origin;
        if(!s.Until(Phase.Approach))return false;
        for(int i=1;i<=ticks;i++)
        {
            s.Input.Position=origin with {X=origin.X+drift*dpi*i/ticks};
            s.Frame();
            if(s.Pet.PointerState==Phase.Reach)return false;
        }
        return s.Until(Phase.Reach) && !s.Last[0].Action.Pose.Right &&
            Math.Abs(s.Pet.X-s.Input.Position!.Value.X-35*dpi)<.001;
    }

    private static bool NewStop()
    {
        var s=new Stage(seed:61);
        s.Input.Position=s.At(-160,65);
        if(!s.Until(Phase.Notice))return false;
        double began=s.Now;
        if(!s.Until(Phase.Approach))return false;
        s.Input.Position=s.Input.Position.Value with {X=s.Input.Position.Value.X-36};
        s.Frame();
        if(s.Pet.PlayingPointer)return false;
        // Keep the walker in range while waiting for the visit cooldown.
        s.Pet.Options=s.Pet.Options with {Walking=Intensity.Off};
        return s.Until(Phase.Look,260) && s.Now-began>=5;
    }

    private static bool ProtectedLanding()
    {
        var s=new Stage();
        s.Input.Position=s.At(-172,170);
        if(!s.Until(Phase.Air))return false;
        for(int i=0;i<6;i++)s.Frame();
        // Only the airborne part of the sprite enters this region.
        s.Input.Mask=new Rect(s.Pet.X-5,s.Pet.Route.Platform.Floor-s.Pet.AboveFloor-29,10,20);
        s.Space.Plan.Choose(DayMode.Work,null,s.Now);
        s.Frame();
        return !s.Pet.PlayingPointer && s.Last[0].Action.Rise==0;
    }

    private static bool LandOnChange(Action<Stage> change)
    {
        var s=new Stage();
        s.Input.Position=s.At(-172,170);
        if(!s.Until(Phase.Air))return false;
        for(int i=0;i<6;i++)s.Frame();
        double x=s.Pet.X,rise=s.Last[0].Action.Rise;
        change(s);
        for(int i=0;i<26;i++)
        {
            s.Frame();
            var a=s.Last[0].Action;
            if(s.Pet.X!=x || i==0 && a.Rise<rise)return false;
            if(!s.Pet.PlayingPointer)return a.Rise==0 && i>4;
            if(s.Pet.PointerState!=Phase.Air || a.Rise<=0)return false;
        }
        return false;
    }

    private static bool PassPeer(bool covered,bool behind)
    {
        var s=new Stage(2);
        var peer=s.Pets[1];
        s.Input.Position=s.At(-172,62);
        if(!s.Until(Phase.Approach))return false;
        peer.Place(s.Pet.Route,s.Pet.X-40,false);
        peer.Occluded=covered;
        peer.PassingBehind=behind;
        // Keep the peer in place and sample only the approaching walker.
        for(int i=0;i<130;i++)
        {
            s.Now+=.025;
            s.Scene.Update(s.Now);
            s.Drivers[0].Advance(s.Scene,s.Area,s.Pet,default,false,false,.025,s.Now);
            if(s.Pet.PointerState==Phase.Reach)return s.Pet.X<peer.X;
        }
        return false;
    }

    private static bool Packet()
    {
        var src=new WindowsSource();
        double[] geometry=[0,0,1,0,0,0,0,0,-900,0,900,770,-900,0,900,800,0,4,0];
        if(!src.Sync(geometry) || !src.SyncPointer([12,-330,700]) || src.OpenPointer(12)!=new Point(-330,700) ||
            src.OpenPointer(11.9)!=null || src.OpenPointer(12.4)!=null)return false;
        if(!src.SyncPointer([13,-330,700,-350,600,70,120]) || src.OpenPointer(13)!=null)return false;
        if(!src.SyncPointer([14,-330,700,-200,600,120,150]) ||
            !src.PointerBlocked(new Rect(-210,660,40,65)) || src.OpenPointer(14)==null)return false;
        if(src.SyncPointer([15,double.NaN,10]) || src.OpenPointer(15)!=null ||
           src.SyncPointer([15,0,0,1]) || src.SyncPointer([15,0,0,0,0,-1,50]))return false;
        if(!src.SyncPointer([16,-330,700]) || !src.SyncPointer([]) || src.OpenPointer(16)!=null)return false;
        geometry[16]=1;
        return src.Sync(geometry) && src.SyncPointer([17,-330,700]) && src.OpenPointer(17)==null;
    }

    internal static void Run()
    {
        foreach(int count in new[]{2,3,6})
            Checks.Check(new[]{false,true}.All(reverse=>BusyGroup(count,reverse,true) && BusyGroup(count,reverse,false)),
                $"pointer · {count} awake observers, one response now or on release in either order");
        Checks.Check(new[]{19,20,21,22,23,24,25,95,96,97}.All(t=>SimultaneousRelease(false,t) && SimultaneousRelease(true,t)),
            "pointer · simultaneous release favors the closer observer regardless of draw order and polling phase");
        Checks.Check(Expired(),"pointer · no renewal after two seconds, a newcomer can still discover this stop");
        Checks.Check(Rediscovery(),"pointer · hidden and sleeping observers miss the first stop, protection clears before a new one");
        Checks.Check(BusySwipe(),"pointer · a missed fast pass expires immediately, a later stop is independent");
        Checks.Check(LostInterest(s=>s.Pet.PassingBehind=true) && LostInterest(s=>s.Pet.Dozing=true) &&
            LostInterest(s=>s.Pet.Options=s.Pet.Options with {Lifestyle=Intensity.Off}) &&
            LostInterest(s=>s.Input.Mask=new Rect(s.Pet.X-3,s.Pet.Route.Platform.Floor-18,6,15)) &&
            LostInterest(s=>s.Input.Position=s.At(18,65)) && LostInterest(s=>s.Input.Position=null) &&
            LostInterest(s=>s.Pet.Press(s.Now)) && LostInterest(s=>s.Space.Plan.Automatic=false),
            "pointer · hiding, sleep, protection, movement, direct touch and settings invalidate the pending response");
        Checks.Check(Packet(),"pointer · stale, protected, pressed and malformed host packets cannot invite");
        Checks.Check(Election(false) && Election(true),"pointer · six walkers share one sample and choose the same nearby visitor in both draw orders");
        Checks.Check(PassPeer(false,false) && PassPeer(true,false) && PassPeer(false,true),
            "pointer · an overlapping, hidden or covered friend does not block the approach");
        Checks.Check(new[]{Phase.Notice,Phase.Approach,Phase.Reach,Phase.Gather,Phase.Air}.All(Retarget),
            "pointer · lifting a target and holding it still completes one visit");
        Checks.Check(FollowHand(-34,1) && FollowHand(34,1) && FollowHand(-34,1.5) && FollowHand(34,1.5) &&
            FollowHand(-15,1,60) && FollowHand(15,1,60),
            "pointer · small sideways movements keep the hand within reach");
        Checks.Check(NewStop(),"pointer · leaving the visit radius allows a new stop after cooldown");
        var stopped=new Stage();
        stopped.Input.Position=stopped.At(-172,170);
        bool moving=stopped.Until(Phase.Approach);
        for(int i=0;i<6;i++)stopped.Frame();
        double x=stopped.Pet.X;
        stopped.Pet.Options=stopped.Pet.Options with {Walking=Intensity.Off};
        stopped.Frame();
        Checks.Check(moving && !stopped.Pet.PlayingPointer && stopped.Pet.X==x,
            "pointer · disabling walking ends the approach before the next stride");
        Checks.Check(LandOnChange(s=>s.Pet.Options=s.Pet.Options with {Walking=Intensity.Off}) &&
            LandOnChange(s=>s.Pet.Options=s.Pet.Options with {Jumping=Intensity.Off}) &&
            LandOnChange(s=>s.Pet.Options=s.Pet.Options with {Lifestyle=Intensity.Off}) &&
            LandOnChange(s=>s.Space.Plan.Automatic=false) &&
            new[]{DayMode.Work,DayMode.Game,DayMode.Video,DayMode.Rest}.All(mode=>
                LandOnChange(s=>s.Space.Plan.Choose(mode,null,s.Now))),
            "pointer · changing activities on an open floor finishes only the airborne arc");
        Checks.Check(ProtectedLanding(),"pointer · protection during an activity change takes priority over finishing a hop");
        var counts=new HashSet<int>();
        for(int seed=60;seed<68;seed++)
        {
            bool ok=WholeJump(seed,seed%2==0 ? 1:1.5,seed%3!=0,out int jumps);
            if(!ok)throw new Exception($"Pointer jump sequence failed for seed {seed}, observed {jumps}");
            counts.Add(jumps);
        }
        Checks.Check(counts.SetEquals([2,3]),"pointer · natural two and three hop series keep the original face, even without cached art");

        var low=new Stage();
        low.Input.Position=low.At(-150,70);
        bool reached=low.Until(Phase.Reach);
        var spot=low.Input.Position!.Value;
        int starts=0;
        bool playing=low.Pet.PlayingPointer;
        double before=low.Pet.Walked;
        for(int i=0;i<650;i++)
        {
            low.Input.Position=spot with {X=spot.X+i%2};
            low.Frame();
            if(!playing && low.Pet.PlayingPointer)starts++;
            playing=low.Pet.PlayingPointer;
        }
        Checks.Check(reached && starts==0 && !playing && low.Pet.Walked>before+15,
            "pointer · reach once, resume walking and ignore stationary jitter");

        var lower=new Stage();
        lower.Input.Position=lower.At(-120,175);
        bool airborne=lower.Until(Phase.Air);
        lower.Input.Position=lower.Input.Position.Value with {Y=lower.Pet.Route.Platform.Floor-62};
        Checks.Check(airborne && lower.Until(Phase.Reach,50) && lower.Last[0].Action.Rise==0,
            "pointer · lowering the target in midair yields a reach on landing");

        var drift=new Stage();
        var anchor=drift.At(-154,60);
        bool misread=false;
        for(int i=0;i<42;i++)
        {
            drift.Input.Position=anchor with {X=anchor.X+i*1.3};
            drift.Frame();
            misread|=drift.Pet.PlayingPointer;
        }
        var gone=new Stage();
        gone.Input.Position=gone.At(-120,175);
        bool inAir=gone.Until(Phase.Air);
        for(int i=0;i<5;i++)gone.Frame();
        double rise=gone.Last[0].Action.Rise;
        gone.Input.Position=null;
        gone.Frame();
        bool landed=inAir && rise>3 && gone.Last[0].Action.Rise>=rise && gone.Until(Phase.None,26) &&
            gone.Last[0].Action.Rise==0;
        Checks.Check(!misread && landed,$"pointer · no false stop while drifting, no airborne snap after loss (drift={misread}, land={landed})");

        foreach(double dpi in new[]{1d,1.5,2})
        foreach(double dt in new[]{.119999,.120,.120001})
        {
            var edge=new Stage(dpi:dpi);
            edge.Input.Position=edge.At(-90,67);
            edge.Frame(dt:dt);
            edge.Input.Position=edge.At(30,67);
            edge.Frame(dt:dt);
            Checks.Check(edge.Pet.PointerState==(dt<=.120 ? Phase.Flinch:Phase.None),
                $"pointer · fast pass includes the 120 ms deadline ({dt*1000} ms, scale {dpi})");
        }

        var swipe=new Stage();
        swipe.Input.Position=swipe.At(-137,65);
        swipe.Frame();
        swipe.Input.Position=swipe.At(20,65);
        swipe.Frame();
        Checks.Check(swipe.Pet.PointerState==Phase.Flinch && swipe.Last[0].Action.Gesture &&
            swipe.Until(Phase.None,50),"pointer · a fast pass between ticks gives one short recoil");

        var blocked=new Stage();
        blocked.Input.Position=blocked.At(-135,50);
        blocked.Input.Mask=new Rect(blocked.Input.Position.Value.X-2,blocked.Input.Position.Value.Y-2,80,70);
        bool hidden=!blocked.Until(Phase.Notice,30);
        blocked.Input.Mask=Rect.Empty;
        bool visible=blocked.Until(Phase.Approach,75);
        blocked.Pet.PassingBehind=true;
        blocked.Frame();
        Checks.Check(hidden && visible && !blocked.Pet.PlayingPointer,"pointer · protection and mid-approach occlusion win immediately");

        var drag=new Stage();
        drag.Input.Position=drag.At(-120,144);
        bool takeoff=drag.Until(Phase.Air);
        bool held=drag.Space.BeginDrag(drag.Pet,drag.Pet.X,drag.Now);
        Checks.Check(takeoff && held && drag.Space.IsHeld(drag.Pet) && !drag.Pet.PlayingPointer,
            "pointer · direct drag immediately takes ownership, including during a hop");

        var off=new Stage(automatic:false);
        off.Input.Position=off.At(-140,55);
        var other=new Stage();
        other.Input.Position=new Point(100,other.Pet.Route.Platform.Floor-52);
        var idle=new Stage();
        idle.Input.Idle=Scene.RestAfter;
        idle.Input.Position=idle.At(-130,66);
        Checks.Check(!off.Until(Phase.Notice,50) && off.Input.Reads==0 && !other.Until(Phase.Notice,50) &&
            !idle.Until(Phase.Notice,50) && idle.Pet.Idle,
            "pointer · manual mode, a different monitor and sleep do not start a visit");
    }
}
