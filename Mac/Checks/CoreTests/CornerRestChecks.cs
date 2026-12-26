using System.Windows;

namespace Avatar;

// Complete, offline window inventories. Older route-only fixtures deliberately
// don't assert that the rest of the user's desktop is empty.
internal static class CornerRestChecks
{
    private static void Check(bool ok,string reason) => Checks.Check(ok,"corner "+reason);

    private sealed class Desk : IEnvironmentSource,IDropSource,ILedgeProbe
    {
        public bool HasWindowInventory { get; set; }=true;
        public DesktopArea Floor=new(new Rect(-1800,0,1800,1000),1,Monitor:new Rect(-1800,0,1800,1060));
        public DesktopArea[] Windows=[];
        public nint Focus;
        public uint? Idle=0;
        public int Reads;
        public nint ActiveWindow(double now)=>Focus;
        // A newly exposed background ledge need not change the frontmost item.
        public Reading Read()=>new(Floor,Idle);
        public DesktopArea? At(Point p)=>Floor;
        public DesktopArea? Follow(nint id)=>Windows.FirstOrDefault(w=>w.Target==id) is {Target:not 0} a ? a : null;
        public bool Available(nint id)=>Follow(id).HasValue;
        public bool AvailableAfterRead;
        public bool OnDemand;
        public bool CanSurveyWindows=>HasWindowInventory || OnDemand;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor) {
            Reads++;
            if(AvailableAfterRead) HasWindowInventory=true;
            return Windows;
        }
        public IEnumerable<DesktopArea> Through(DesktopArea target)=>Windows;
        public DesktopArea Edge(nint id,double top=860)=>Floor with {Target=id,Frame=new Rect(-1350,top,900,960-top)};
    }

    private sealed class Pet
    {
        public readonly Walker Actor;
        public readonly WalkMotion Motion;
        public readonly Frame[] Steps;
        public readonly RestFrames Rest;
        public readonly WalkCycle Cycle;
        public WalkResult Frame;
        public int Requests;
        public Pet(MeetingSpace pair,int lane,int size,bool hasSeat)
        {
            var lib=new Library();
            foreach (var group in new[]{0,2,6,8,9})
                foreach (var s in lib.Groups[group]) lib.Store(s,Sample.Make(s,lane==1));
            Rest=new RestFrames(lib,loadFace:()=>Requests++);
            if (hasSeat) {
                Rest.Store(Rest.Seat,Sample.Make(Rest.Seat,lane==1));
                foreach (var s in Rest.Expressions.Take(3)) Rest.Store(s,Sample.Make(s,lane==1));
                foreach (var emotion in new[]{Greeting.Smile,Greeting.Wink}) {
                    var slot=Rest.SeatedSlot(emotion)!;
                    Rest.Store(slot,Sample.Make(slot,lane==1));
                }
            }
            Actor=new(lane,pair,new GreetingFrames(Rest),()=>Requests++,new Random(523+lane)) {
                Options=new(true,8,Intensity.High,Intensity.Auto,Intensity.Normal,Intensity.Auto),
                SizePercent=size,SpeedPercent=100
            };
            pair.Attach(Actor);
            Cycle=new(lane,new Random(741+lane));
            Steps=lib.ForWalk();
            Motion=new(Avatar.Frame.Union(Steps),lane,new Random(342+lane));
        }
        public void Tick(Scene scene,double now,double dt)
        {
            bool idle=scene.Resting,returned=Cycle.Resting && !idle;
            var step=Cycle.Advance(dt,idle,Rest,Actor.Tempo.Scale,Actor.Options.Lifestyle,scene.Dozing,Actor.LastSitting);
            Frame=Motion.Advance(scene,scene.Area!.Value,Actor,step,idle,returned,dt,now);
            var layout=SpriteLayout.Plan(Motion.DisplayArea,Frame,Steps[Frame.Action.Pose.Index],Frame.Action.Extra);
            Motion.RecordDrawing(layout.Center,layout.ContactY);
            if (Actor.Corner.Seated && (!layout.Seated || layout.Image.Art!=7))
                throw new Exception($"stood up while seated at {now:F2}, pose={layout.Image.Art}, idle={idle}, touch={Actor.Touching}");
        }
    }

    private sealed class Runway
    {
        public readonly Desk Desk=new();
        public readonly MeetingSpace Pair=new(new Random(301));
        public readonly Scene Scene;
        public readonly Pet One;
        public readonly Pet? Two;
        public double Now;
        public Runway(bool pair=false,bool seat=true,bool compact=false)
        {
            Scene=new(Desk);
            One=new(Pair,0,compact ? 70 : 55,seat);
            if(pair) Two=new(Pair,1,compact ? 70 : 95,seat);
        }
        public void Tick(double dt=.025)
        {
            Now+=dt;
            Scene.Update(Now);
            One.Tick(Scene,Now,dt);
            Two?.Tick(Scene,Now,dt);
        }
        public void For(double seconds)
        {
            for (int i=0;i<Math.Round(seconds*40);i++) Tick();
        }
        public void Until(Func<bool> ready,double seconds)
        {
            for (int i=0;i<seconds*40 && !ready();i++) Tick();
            if (!ready()) throw new Exception($"corner timeout {Now:F2} at {One.Actor.X}/{Two?.Actor.X}, side {One.Actor.Corner.Side}/{Two?.Actor.Corner.Side}");
        }
    }

    public static void Run()
    {
        EmptyAndFresh();
        SoloExpressions();
        Occupancy();
        PlacementAndCover();
        PairAndIdle();
        ColdStart();
        WakeWithLedge();
        ResumeAfterRest();
    }

    private static void SoloExpressions()
    {
        var t=new Runway();
        t.Pair.Plan.Automatic=true;
        var pet=t.One;
        var frames=new GreetingFrames(pet.Rest);
        var rng=new Random(219);
        pet.Actor.Corner.Arrive(0,true);
        int blinks=0,previous=0;
        for(int tick=0;tick<40*80;tick++)
        {
            var frame=pet.Actor.Corner.Pose(frames,pet.Actor,rng,.025);
            if(frame is not {Art:7,Expression:0 or 6})
                throw new Exception("a solitary corner blink became an unsolicited smile");
            if(previous==0 && frame.Expression==6)blinks++;
            previous=frame.Expression;
        }
        Check(blinks>=8 && pet.Requests==0,"automatic solo rest passes two former fourth-blink smile cycles in the same seat");
    }

    private static void ResumeAfterRest()
    {
        static Runway Waiting(uint idle,bool pair=false)
        {
            var t=new Runway(pair);
            t.Desk.Windows=[t.Desk.Edge(41)];
            t.Desk.Focus=41;
            t.Until(()=>t.One.Actor.Corner.Seated && (!pair || t.Two!.Actor.Corner.Seated),48);
            if(pair) t.Until(()=>t.Pair.CornerGreeting,70);
            t.Desk.Idle=idle;
            t.For(3);
            if(!t.Scene.Resting || !t.One.Actor.Corner.Waiting) throw new Exception("corner rest not established");
            return t;
        }

        var one=Waiting(Scene.RestAfter);
        var pet=one.One.Actor;
        var start=pet.X;
        one.Desk.Idle=0;
        one.For(3);
        Check(pet.Corner.Seated && pet.X==start,"a returning user does not instantly dislodge a resting pet");
        one.For(4);
        Check(!pet.Corner.Active && Math.Abs(pet.X-start)>5 && !pet.InTransit,
            "steady activity after a long rest restarts a floor walk even with only an active window");
        one.For(7);
        Check(!pet.Corner.Active,"the walk after rest receives a full new grace period");
        one.Until(()=>pet.Corner.Seated,46);
        var since=pet.Corner.Since;
        one.For(35);
        Check(pet.Corner.Seated && pet.Corner.Since==since,
            "one return offers just one walk even when activity stays high");

        var brief=Waiting(UserPace.DozeAfter);
        var quiet=brief.One.Actor;
        var before=quiet.Refuge.Snapshot;
        var position=quiet.X;
        for(int i=0;i<40*18;i++) {
            brief.Desk.Idle=(uint)(25*i);
            brief.Tick();
        }
        Check(!quiet.Dozing && !quiet.Idle && quiet.Corner.Seated && quiet.X==position &&
            quiet.Refuge.Snapshot==before,"a single input wakes the pet in place without teaching the corner");

        var missing=Waiting(UserPace.DozeAfter);
        var seat=missing.One.Actor.Corner.Since;
        missing.Desk.Idle=null;
        missing.For(4);
        missing.Desk.Idle=0;
        missing.For(18);
        Check(missing.One.Actor.Corner.Since==seat && missing.One.Actor.Corner.Waiting,
            "a lost idle reading followed by recovery cannot imitate a return");

        var duo=Waiting(UserPace.DozeAfter,true);
        var a=duo.One.Actor;var b=duo.Two!.Actor;
        double xa=a.X,xb=b.X;
        duo.Desk.Idle=0;
        duo.For(3);
        Check(a.Corner.Seated && b.Corner.Seated && a.X==xa && b.X==xb,
            "a waking pair keeps both seats while activity builds");
        bool aInside=(xa-xb)*a.Corner.Side<0;
        double startA=0,startB=0;
        bool movedA=false,movedB=false;
        for(int i=0;i<40*15;i++) {
            duo.Tick();
            if (startA==0 && !a.Corner.Active) startA=duo.Now;
            if (startB==0 && !b.Corner.Active) startB=duo.Now;
            movedA|=!a.Corner.Active && Math.Abs(a.X-xa)>5;
            movedB|=!b.Corner.Active && Math.Abs(b.X-xb)>5;
        }
        Check(movedA && movedB,"two neighbours each take a real walk after sustained input");
        var delay=aInside ? startB-startA : startA-startB;
        Check(startA>0 && startB>0 && Math.Abs(delay-3)<.051,
            "the neighbour closer to the open floor gets a three second head start");
        int greetings=duo.Pair.CornerGreetings;
        duo.Until(()=>duo.Pair.CornerGreetings>greetings,125);
        Check(a.Corner.Seated && b.Corner.Seated,"the pair can settle and greet again on an empty desktop");

        // Drive a second goal observer with the real departing walker's
        // stride clock. Vary only the distance beyond the partner's radius.
        bool LearnedAfter(int distance)
        {
            var t=Waiting(UserPace.DozeAfter,true);
            var first=t.One.Actor;var other=t.Two!.Actor;
            if((first.X-other.X)*first.Corner.Side>0) (first,other)=(other,first);
            var leg=new WalkGoals(new Random(42));
            leg.Observe(first,true,.025,0);
            t.Desk.Idle=0;
            t.Until(()=>!first.Corner.Active,15);
            bool Near()=>Math.Abs(first.X-other.X)<=t.Pair.NoticeDistance(first,other);
            if(!Near() || !other.Corner.Waiting) throw new Exception("expected shared starting point");
            leg.Observe(first,true,.025,0);
            var goal=leg.Destination(Ground.Of(first.Route),first.X,first.FacingRight,first.Trait,actor:first);
            for(int i=0;Near() && i<80;i++) {
                t.Tick();
                leg.Observe(first,true,.025,0);
            }
            if(Near() || !other.Corner.Waiting) throw new Exception("walker did not clear partner");
            var startDistance=first.Walked;
            for(int i=0;i<distance;i++) {
                t.Tick(1.0/MotionV4.Rate(first.SpeedPercent));
                leg.Observe(first,true,.01,0);
            }
            if(Math.Abs(first.Walked-startDistance-distance)>.001)
                throw new Exception("independent stride did not reach the test distance");
            // Present the same isolated, peaceful arrival in both cases.
            first.X=goal;
            var original=first.Refuge.Snapshot;
            leg.Arrive(first,1,out _);
            for(int i=0;i<30;i++) leg.Observe(first,true,.025,1);
            return first.Refuge.Snapshot!=original;
        }
        Check(!LearnedAfter(23),"the stride crossing a seated partner's radius cannot complete 24 solo units");
        Check(LearnedAfter(24),"a peaceful stop after 24 independent units can teach a refuge");
    }

    private static void ColdStart()
    {
        var t=new Runway();
        var p=t.One.Actor;
        var w=t.Desk.Edge(99);
        t.Desk.Windows=[w];
        t.Desk.Focus=w.Target;
        t.Desk.HasWindowInventory=false;
        t.Desk.OnDemand=t.Desk.AvailableAfterRead=true;
        p.Options=p.Options with {Jumping=Intensity.Low,Climbing=Intensity.Off};
        t.For(.25);
        Check(t.Desk.Reads>0 && t.Desk.HasWindowInventory,"the first survey can establish the inventory even with infrequent jumps");
        t.Until(()=>p.Corner.Active,14);
        Check(t.Now>=12,"the corner timer begins with the first confirmed survey");
        t.Desk.HasWindowInventory=t.Desk.AvailableAfterRead=false;
        t.Tick();
        Check(!p.Corner.Active,"loss of the inventory cancels a stale no-destination decision");
        var failed=new Runway();
        failed.Desk.HasWindowInventory=false;
        failed.Desk.OnDemand=true;
        failed.One.Actor.Options=p.Options;
        failed.For(27);
        Check(!failed.One.Actor.Corner.Active && failed.Desk.Reads is >0 and <25,
            "a failed on-demand enumeration is never a confirmed empty list");
        failed.Desk.AvailableAfterRead=true;
        failed.Until(()=>failed.Desk.HasWindowInventory,4);
        var ready=failed.Now;
        failed.Until(()=>failed.One.Actor.Corner.Active,19);
        Check(failed.Now-ready>=11.99,"time spent without a confirmed inventory does not count");
    }

    private static void WakeWithLedge()
    {
        var t=new Runway(pair:true,compact:true);
        var a=t.One.Actor;var b=t.Two!.Actor;
        t.Desk.Floor=new(new Rect(0,0,800,376),1,Monitor:new Rect(0,0,800,450));
        var w=t.Desk.Floor with {Target=21,Frame=new Rect(230,183,340,105)};
        t.Desk.Windows=[w];
        t.Desk.Focus=21;
        b.Trait=Temper.Calm;
        foreach (var actor in new[] {a,b}) {
            actor.Options=actor.Options with {Jumping=Intensity.Normal,Climbing=Intensity.Normal};
            actor.SpeedPercent=110;
        }
        t.Until(()=>a.Corner.Seated && b.Corner.Seated,38);
        t.Desk.Windows=[];
        t.Desk.Focus=0;
        t.Until(()=>t.Pair.CornerGreeting,56);
        for (int i=0;i<40*128;i++) {
            t.Desk.Idle=(uint)(i*25);
            t.Tick();
        }
        t.Desk.Idle=0;
        t.Desk.Windows=[w];
        var xa=a.X;var xb=b.X;
        t.For(3);
        Check(a.Corner.Seated && b.Corner.Seated && a.X==xa && b.X==xb,
            "an edge without headroom for a jump or a usable side cannot wake the walkers");
        t.Desk.Windows=[w with {Frame=new Rect(230,320,340,56)}];
        t.Until(()=>!a.Corner.Active && !b.Corner.Active,3);
        t.For(1.5);
        Check(Math.Abs(a.X-xa)>1 && Math.Abs(b.X-xb)>1,"the two pets walk again after waking to a new compact window");
    }

    private static void EmptyAndFresh()
    {
        var test=new Runway();
        var p=test.One;
        var a=p.Actor;
        test.Desk.HasWindowInventory=false;
        test.For(30);
        Check(!a.Corner.Active && a.Walked>0,"an unknown desktop never means no destinations");
        test.Desk.HasWindowInventory=true;
        test.For(11.8);
        Check(!a.Corner.Active,"a short gap does not send a walker to a corner");
        test.Until(()=>a.Corner.Active,7);
        double before=a.X;
        test.Tick();
        Check(Math.Abs(a.X-before)<=MotionV4.Rate(a.SpeedPercent)*p.Frame.Path.TravelScale*.025+.0001,
            "the corner is approached on foot");
        test.Until(()=>a.Corner.Seated,16);
        Check(Math.Abs(a.X-a.Corner.Target)<.01 && p.Frame.Sitting && p.Frame.Foot.Ground.Id==0,
            "a seated sample remains on the floor of its own negative-origin display");
        var at=a.X;
        int calls=p.Requests,scans=test.Desk.Reads,blinks=0,smiles=0;
        for (int i=0;i<40*65;i++) {
            test.Tick();
            if (!p.Frame.Sitting || a.X!=at) throw new Exception("lone waiting pet left its corner");
            if (p.Frame.Action.Extra?.Expression==6) blinks++;
            if (p.Frame.Action.Extra?.Expression==2) smiles++;
        }
        Check(blinks>0 && smiles>0 && p.Requests==calls && test.Desk.Reads-scans<=67,
            "cached seated blinks and smiles, no requests or per-frame window enumeration");
        a.Press(test.Now);
        test.Tick();
        a.ReleasePress();
        a.Tap(a.X,test.Now);
        test.For(4);
        Check(a.Corner.Seated && p.Frame.Sitting && a.X==at,"tap and response preserve the same seat");
        test.Desk.Windows=[test.Desk.Edge(21)];
        test.Until(()=>!a.Corner.Active,2.25);
        test.Until(()=>Math.Abs(a.X-at)>6,3);
        Check(!a.Corner.Active,"a new background ledge releases the wait without changing focus");
    }

    private static void Occupancy()
    {
        foreach (var mode in new[]{"jump","rail","no-headroom","focus","hidden","excluded","pulled","off","no-life","no-walk","missing-seat"}) {
            var t=new Runway(seat:mode!="missing-seat");
            var a=t.One.Actor;
            var item=t.Desk.Edge(31);
            var opt=a.Options;
            switch (mode) {
                case "jump": t.Desk.Windows=[item];a.Options=opt with {Climbing=Intensity.Off};break;
                case "rail": t.Desk.Windows=[t.Desk.Edge(31,306)];a.Options=opt with {Jumping=Intensity.Off};break;
                case "no-headroom": t.Desk.Windows=[t.Desk.Edge(31,60)];a.Options=opt with {Jumping=Intensity.Off};break;
                case "focus": t.Desk.Windows=[item];t.Desk.Focus=item.Target;break;
                case "hidden": t.Desk.Windows=[item with {Target=0},item];break;
                case "excluded": t.Desk.Windows=[item with {Target=0}];break;
                case "pulled": t.Desk.Windows=[item];t.Pair.PulledDown(item.Target,0,t.Scene,null);break;
                case "off": a.Options=opt with {Jumping=Intensity.Off,Climbing=Intensity.Off};break;
                case "no-life": a.Options=opt with {Lifestyle=Intensity.Off};break;
                case "no-walk": a.Options=opt with {Walking=Intensity.Off}; break;
            }
            if (mode is "jump" or "rail" or "off" or "no-life" or "no-walk") {
                for(int i=0;i<40*45;i++){
                    t.Tick();
                    if(a.Corner.Active)throw new Exception($"unexpected corner during {mode}");
                }
                Check(true,$"no forced corner with {mode}");
            } else {
                t.Until(()=>a.Corner.Waiting,38);
                Check(mode=="missing-seat" ? !t.One.Frame.Sitting : t.One.Frame.Sitting,
                    $"a confirmed unavailable route ({mode}) supports only a real seated picture");
                if(mode=="pulled") {
                    t.For(59.9-t.Now);
                    Check(t.Pair.Avoids(31) && a.Corner.Seated,"the first minute of exclusion is not forgotten while seated");
                    t.Until(()=>!a.Corner.Active,2.25);
                    Check(!t.Pair.Avoids(31),"the route is reconsidered after the shared exclusion expires");
                }
            }
        }
    }

    private static void PlacementAndCover()
    {
        var t=new Runway();var p=t.One;var a=p.Actor;
        t.Until(()=>a.Corner.Seated,38);
        var pose=p.Frame.Action;
        var picture=SpriteLayout.Plan(p.Motion.DisplayArea,p.Frame,p.Steps[pose.Pose.Index],pose.Extra);
        var point=new Point(picture.Center,picture.ContactY-32*p.Frame.Path.Scale);
        if(!t.Pair.BeginDrag(a,point.X,t.Now)) throw new Exception("could not grab the seated sample");
        p.Motion.Grab(point,picture,p.Frame.Path.Scale,pose.Pose);
        p.Motion.Move(new Point(-875,point.Y));
        t.Tick();
        t.Pair.SetMove(false,t.Now);
        t.Tick();
        t.For(8);
        Check(!a.Corner.Active && Math.Abs(a.X+875)>20,"manual placement restores ordinary walking");
        t.Until(()=>a.Corner.Seated,25);
        var start=a.X;
        a.PassingBehind=true;
        t.For(1.5);
        Check(!a.Corner.Active && Math.Abs(a.X-start)>45,"the pet walks through a new cover instead of staying hidden in a corner");
        a.PassingBehind=false;
        t.For(4);
        Check(!a.Corner.Active,"a fresh interval starts after clearing the cover");
    }

    private static void PairAndIdle()
    {
        var t=new Runway(pair:true);
        var a=t.One.Actor;var b=t.Two!.Actor;
        t.Until(()=>a.Corner.Seated && b.Corner.Seated,40);
        Check(a.Corner.Side!=b.Corner.Side,"two pets initially wait in separate corners");
        t.Until(()=>a.Corner.Seated && b.Corner.Seated && a.Corner.LongWait && b.Corner.LongWait &&
            a.Corner.Side==b.Corner.Side,54);
        var gap=Math.Abs(a.X-b.X);
        Check(Math.Abs(gap-a.Route.Radius-b.Route.Radius-6*a.Route.Dpi)<.01,
            "two different sizes share a corner without overlapping");
        t.Until(()=>t.Pair.CornerGreeting,2);
        t.Desk.Windows=[t.Desk.Edge(23)];
        t.Until(()=>!a.Corner.Active && !b.Corner.Active && !t.Pair.CornerGreeting,2.25);
        Check(!a.Corner.Active && !b.Corner.Active,"one new destination releases both walkers, despite a peer reservation");

        var quiet=new Runway(pair:true);
        var pet=quiet.One.Actor;
        for (int i=0;i<40*132;i++) {
            quiet.Desk.Idle=(uint)(i*25);
            quiet.Tick();
        }
        Check(quiet.Scene.Dozing && quiet.One.Frame.Sitting && quiet.Two!.Frame.Sitting && !quiet.Pair.CornerGreeting,
            "real inactivity takes priority over a long shared wait");
        quiet.Desk.Idle=0;
        quiet.For(2);
        Check(!pet.Dozing && !pet.Idle,"returning input releases the original sleep state");
    }
}
