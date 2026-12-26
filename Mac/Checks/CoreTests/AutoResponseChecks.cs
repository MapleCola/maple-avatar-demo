using System.Windows;
using Stage=Avatar.PointerPlayChecks.Stage;
using Phase=Avatar.Walker.PointerPhase;

namespace Avatar;

internal static partial class Checks
{
    // Same walker and same settings throughout. Exercise actual frames, not
    // just the existence of a candidate in a random draw.
    private static void CheckAutoResponses()
    {
        var area=World.Home;
        var path=WalkTrack.Place(area,body71,0,out _,true);
        var route=Corridor.For(area,path,false);
        var space=new MeetingSpace();
        space.Plan.Automatic=true;
        var faces=new GreetingFrames(new RestFrames(new Library()));
        foreach(var slot in faces.Slots)faces.Store(slot,Sample.Make(slot));
        var actor=new Walker(0,space,faces,()=>throw new Exception("unexpected face request"),new Random(39)) {
            Trait=Temper.Steady,Options=new(true,Walking:Intensity.Off)
        };
        space.Attach(actor);
        double now=0;
        Performance Tick()=>actor.Advance(route,path,default,false,.04,now+=.04);
        Tick();
        int turns=0,hops=0,winks=0,glances=0;
        const int n=48;
        for(int i=0;i<n;i++)
        {
            actor.Tap(actor.X+11,now);
            bool turned=false;
            for(int k=0;actor.Touching && k<60;k++)
            {
                var p=Tick();
                if(p.Gesture && !p.Pose.Right)turned=true;
            }
            if(actor.Touching)throw new Exception("tap did not finish");
            if(turned)turns++;

            actor.BeginMenu();actor.CompleteSchedule();actor.EndMenu(false);
            bool hop=false,wink=false;
            Frame? air=null;
            for(int k=0;actor.Touching && k<70;k++)
            {
                var p=Tick();
                if(p.Rise>0)
                {
                    if(hop && p.Extra!=air)throw new Exception("celebration changed face in the air");
                    hop=true;air=p.Extra;
                }
                if(p.Extra?.Expression==1)wink=true;
            }
            if(actor.Touching)throw new Exception("celebration did not finish");
            if(hop)hops++;
            if(wink)winks++;
            now+=20;
            actor.BeginMenu();actor.EndMenu(true);
            bool glanced=false;
            for(int k=0;actor.Touching && k<50;k++)glanced|=Tick().Extra?.Expression==5;
            if(glanced)glances++;
        }
        actor.Options=actor.Options with {Jumping=Intensity.Off};
        for(int i=0;i<24;i++)
        {
            actor.CompleteSchedule();
            for(int k=0;actor.Touching && k<70;k++)
                if(Tick().Rise>0)throw new Exception("jump setting ignored");
        }
        actor.Options=actor.Options with {Lifestyle=Intensity.Off};
        actor.CompleteSchedule();
        Check(!actor.Home.Busy,"automatic completion respects lifestyle and jumping controls");
        Check(hops is >0 and <n && turns is >0 and <n && winks is >0 and <n && glances is >0 and <n,
            $"automatic responses vary for one walker in {n} trials, jumps {hops}, turns {turns}, winks {winks}, glances {glances}");
    }

    private static void CheckAutoWink()
    {
        var s=new Stage();
        s.Pet.Trait=Temper.Steady;
        var faces=new GreetingFrames(new RestFrames(new Library()));
        foreach(var slot in faces.Slots)faces.Store(slot,Sample.Make(slot));
        int winks=0;
        for(int i=0;i<100;i++)
        {
            var life=s.Pet.Life;
            life.Pause(s.Pet,faces,1.6,s.Now);
            if(life.Current==BreakPose.Wink && life.Still(s.Pet.X,true,.28,1).Extra?.Expression==1)winks++;
        }
        Check(winks is >0 and <100,"automatic solo wink is available alongside other pauses");
    }

    private static void StartAutoSeat(Walker pet)
    {
        var rest=new RestFrames(new Library());
        rest.Store(rest.Seat,Sample.Make(rest.Seat));
        if(!pet.Life.TryRestAtRefuge(pet,new GreetingFrames(rest),true))
            throw new Exception("missing fixture seat");
    }

    private static void CheckAutoFocus()
    {
        foreach(int ticks in new[]{38,115})
        {
            var s=new Stage();
            StartAutoSeat(s.Pet);
            s.Input.Position=s.At(50,68);
            for(int i=0;i<ticks;i++)
            {
                s.Frame();
                if(s.Pet.PlayingPointer || !s.Pet.Life.Busy || s.Pet.Life.Elapsed<(i+.9)*.025)
                    throw new Exception("stopped pointer interrupted seat at "+s.Pet.Life.Elapsed);
            }
            if(s.Pet.PointerCue.Id==0)throw new Exception("seat prevented noticing a nearby stop");
            s.Pet.Life.End();
            bool answered=false;
            for(int i=0;i<15;i++){s.Frame();answered|=s.Pet.PlayingPointer;}
            Check(answered==(ticks==38),"a stopped pointer waits for the seat and expires after two seconds, ticks "+ticks);
        }
    }

    private static void CheckAutoBystander()
    {
        var s=new Stage(2);
        StartAutoSeat(s.Pet);
        var friend=s.Pets[1];
        if(!s.Space.BeginDrag(friend,friend.X,s.Now))throw new Exception("drag setup");
        for(int i=0;i<48;i++)s.Frame();
        s.Space.SetMove(false,s.Now);
        Check(s.Pet.Life.AtRefuge && s.Pet.Life.Elapsed>1.1 && s.Last[0].Sitting,
            "a friend's drag leaves a seated bystander's own clock running");
    }

    private static void CheckAutoWindow()
    {
        foreach(string state in new[]{"fresh","expired","gone"})
        {
            var w=new World();
            var t=new Tour(w,30);
            t.Space.Plan.Automatic=true;
            for(int i=0;i<3;i++)t.Tick();
            StartAutoSeat(t.Actor);
            w.Windows=[w.Edge(10,12,870,1896)];
            for(int i=0;i<(state=="expired"?68:24);i++)t.Tick();
            if(state=="gone")
            {
                w.Windows=[];
                for(int i=0;i<6;i++)t.Tick();
            }
            Check(t.Actor.Life.AtRefuge && t.Actor.Booking==null,
                "a newly settled window cannot preempt one automatic walker's rest, "+state);
            t.Actor.Life.End();
            t.Tick();
            Check((t.Actor.Booking?.Id==10)==(state=="fresh"),
                "only a fresh settled window is reconsidered when the walker is free, "+state);
        }
    }

    private static void CheckAutoLandings()
    {
        var outcomes=new HashSet<int>[] {new(),new()};
        for(int i=0;i<32;i++)
        {
            var s=new Stage(seed:60+i);
            s.Input.Position=s.At(-154,165);
            int count=0;
            bool up=false;
            for(int t=0;t<320 && s.Pet.PointerState!=Phase.Finish;t++)
            {
                s.Frame();
                var a=s.Last[0].Action;
                if(a.Rise>0 && !up)count++;
                up=a.Rise>0;
                if(a.Extra?.Expression>0)throw new Exception("pointer face changed before landing");
            }
            if(s.Pet.PointerState!=Phase.Finish || count is not (2 or 3))throw new Exception("series did not finish");
            if(!s.Pet.PointerJumping)throw new Exception("landing lost the jump's expression guard");
            s.Frame();
            var result=s.Last[0].Action.Extra;
            outcomes[count-2].Add(result?.Expression??0);
            for(int t=0;t<30;t++)
            {
                s.Frame();
                if(s.Last[0].Action.Extra!=result)throw new Exception("unstable landing face");
            }
        }
        Check(outcomes.All(set=>set.Count>=2 && set.Contains(0)),
            $"pointer endings vary independently of jump count, two [{string.Join(',',outcomes[0])}], three [{string.Join(',',outcomes[1])}]");
    }

    private static void CheckAutoCompletion()
    {
        var s=new Stage();
        s.Input.Position=s.At(-154,165);
        if(!s.Until(Phase.Air))throw new Exception("missing pointer hop");
        for(int i=0;i<6;i++)s.Frame();
        s.Pet.CompleteSchedule();
        s.Frame();
        Check(s.Pet.PointerState==Phase.Air && s.Last[0].Action.Rise>0 && !s.Pet.Home.Busy,
            "a background completion cannot snap a pointer jump down");
        Check(s.Until(Phase.Finish) && s.Until(Phase.None) && !s.Pet.Home.Busy,
            "the whole jump series and its landing finish first");
        s.Frame();
        Check(s.Pet.Home.Celebrating && s.Last[0].Action.Gesture,
            "the pending completion starts on the next free frame");
        for(int i=0;i<140;i++)s.Frame();
        Check(!s.Pet.Home.Celebrating,"only one celebration follows the landing");

        foreach(bool invalidated in new[]{false,true})
        {
            var seated=new Stage();
            StartAutoSeat(seated.Pet);
            seated.Pet.CompleteSchedule();
            if(invalidated)seated.Pet.Home.Cancel();
            for(int i=0;i<48;i++)seated.Frame();
            Check(seated.Pet.Life.AtRefuge && seated.Pet.Life.Elapsed>1.1 && !seated.Pet.Home.Busy,
                "a background result leaves the current rest intact");
            seated.Pet.Life.End();
            seated.Frame();
            Check(seated.Pet.Home.Celebrating!=invalidated,
                "a changed or cancelled result cannot play later, cancelled="+invalidated);
        }
    }
}
