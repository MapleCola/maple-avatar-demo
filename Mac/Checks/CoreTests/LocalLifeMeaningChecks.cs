using System.Windows;
using Stage=Avatar.PointerPlayChecks.Stage;

namespace Avatar;

internal static class LocalLifeMeaningChecks
{
    internal static void Run()
    {
        var faces=new GreetingFrames(new RestFrames(new Library()));
        // Offer every attack, including shots, so a missing clip cannot make a
        // negative assertion pass. Only synthetic, local frames are used here.
        foreach(int id in Enumerable.Range(0,33))
            foreach(var slot in faces.Cached(id))slot.Frame=Sample.Make(slot);
        foreach(var slot in faces.Slots)faces.Store(slot,Sample.Make(slot));
        var s=new Stage();
        s.Pet.X=s.Pet.Route.Center;
        Solitary(s,faces);
        Window(s,faces);
        Sleeping(s,faces);
        Hops(faces);
    }

    private static void Solitary(Stage s,GreetingFrames faces)
    {
        int seats=0,breaths=0,expressions=0;
        var actor=s.Pet;
        for(int seed=0;seed<512;seed++)
        {
            var life=new LocalLife(new Random(seed));
            life.Needs.Prime(.66,.72);
            double length=life.Pause(actor,faces,1.6,s.Now);
            if(life.Current is BreakPose.Swing or BreakPose.Inspect or BreakPose.Tap or BreakPose.Nap)
                throw new Exception($"unexpected solo action {life.Current} at {seed}");
            bool face=false,breath=false;
            for(double t=.02;t<length;t+=.04)
            {
                var frame=life.Still(actor.X,true,t,length-t).Extra;
                if(frame?.Art is 1 or 10 or >=12 and <=32 || frame?.DreamArt>=0)
                    throw new Exception($"solo {life.Current}, frame {frame.Art}, seed {seed}");
                breath|=frame?.Art==11;
                face|=frame?.Expression is 1 or 2;
            }
            if(life.Current==BreakPose.Sit)seats++;
            if(face)expressions++;
            if(life.Current==BreakPose.Restore && breath)breaths++;
            life.End();
        }
        Checks.Check(seats>0 && breaths>0 && expressions is >0 and <52,
            $"512 solo pauses include {seats} seats, {breaths} A11 recoveries, {expressions} smiles or winks, no swings or open-eyed dreams");
    }

    private static void Window(Stage s,GreetingFrames faces)
    {
        var actor=s.Pet;
        var scale=s.Last[0].Path.Scale;
        DesktopArea Edge(double gap,double top,bool right=true)=>s.Area with {
            Target=92,Frame=new Rect(actor.X+(right?gap*scale:-gap*scale-450),
                actor.Route.Platform.Floor-top*scale,450,top*scale)
        };
        void Probe(DesktopArea area,int expected,bool right=true)
        {
            int clips=0,inspected=0,doubles=0;
            for(int i=0;i<128;i++)
            {
                var life=new LocalLife(new Random(i));
                life.Needs.Prime(.95,.06);
                life.Notice(area,actor);
                double length=life.Pause(actor,faces,1.6,s.Now);
                if(life.Current==BreakPose.Inspect)
                {
                    inspected++;
                    life.Notice(null,actor);
                    if(life.Current!=null)throw new Exception("kept looking at vanished edge");
                }
                if(life.Current!=BreakPose.Tap)continue;
                int strokes=0;
                bool touching=false,lowered=false,changedFace=false;
                for(double t=.02;t<length;t+=.02)
                {
                    var pose=life.Still(actor.X,!right,t,length-t);
                    var image=pose.Extra;
                    lowered|=image?.Art==4;
                    changedFace|=image?.Expression>0;
                    if(image?.Art is >=12 and <=32)
                    {
                        if(image.Art!=expected || pose.Pose.Right!=right ||
                            image.Art==12 && !lowered || changedFace)
                            throw new Exception($"wrong contact A{image.Art}, expected A{expected}");
                        if(!touching)strokes++;
                        touching=true;
                    }
                    else touching=false;
                }
                if(strokes is <1 or >2 || strokes==2 && (expected!=25 || changedFace))
                    throw new Exception($"invalid repeated contact A{expected}");
                clips++;
                if(strokes==2)doubles++;
                life.Notice(area with {Frame=new Rect(0,0,500,200)},actor);
                if(life.Current!=null)throw new Exception("kept tapping a moved window");
            }
            if(expected<0 && (clips>0 || inspected>0) ||
                expected==0 && (clips>0 || inspected==0) || expected>0 && clips==0 ||
                expected==25 && doubles==0)throw new Exception($"missing window outcome A{expected}");
        }
        Probe(Edge(40,15),12);
        Probe(Edge(41,90,false),24,false);
        Probe(Edge(51,90),25);
        Probe(Edge(57,90),0);
        Probe(Edge(42,6),0);
        var last=faces.Cached(25)[^1];
        var loaded=last.Frame;
        last.Frame=null;
        Probe(Edge(51,90),0);
        last.Frame=loaded;
        int original=actor.SizePercent;
        actor.SizePercent=50;
        Probe(Edge(41,90),0);
        Probe(Edge(20,45),24);
        actor.SizePercent=original;
        var frame=Edge(41,90);
        s.Space.Plan.Choose(DayMode.Game,frame,s.Now);
        Probe(frame,-1);
        s.Space.Plan.Choose(DayMode.Free,null,s.Now);
        actor.PartialCover=37;
        Probe(frame,-1);
        actor.PartialCover=0;
        Checks.Check(true,"window contact uses A04 then A12 low, A24 or A25 at hand height, and respects distance, missing art, size, motion and masks");
    }

    private static void Sleeping(Stage s,GreetingFrames faces)
    {
        var closed=faces.Rest.ProneEyes[1];
        faces.Store(closed,Sample.Make(closed));
        var expected=closed.Frame ?? throw new Exception("missing E06.1 fixture");
        for(int i=0;i<128;i++)
        {
            var life=new LocalLife(new Random(i));
            life.Needs.Prime(.32,.92);
            double length=life.Pause(s.Pet,faces,1.6,s.Now);
            if(life.Current!=BreakPose.Nap)continue;
            Frame? Body()=>life.Still(s.Pet.X,false,1.35,length-1.35).Extra;
            var asleep=Body();
            closed.Frame=null;
            var lost=Body();
            closed.Frame=expected;
            life.End();
            Checks.Check(asleep is {DreamArt:>=0,Art:4,Expression:6} && asleep.Body==expected && lost==null,
                "a dream uses the closed A04 E06.1 body and ends if that frame is lost");
            return;
        }
        throw new Exception("closed eyes were ready but no nap played");
    }

    private static void Hops(GreetingFrames faces)
    {
        var counts=new HashSet<int>();
        for(int seed=0;seed<32 && counts.Count<2;seed++)
        {
            var s=new GroupRestChecks.Room(1,seed:seed);
            s.Plan.Automatic=true;
            var actor=s.Pets[0];
            actor.X=actor.Route.Center;
            for(int i=0;i<100 && !actor.Life.Burst;i++)
                actor.Life.Pause(actor,faces,1.6,s.Now);
            int count=0;
            bool midair=false;
            double x=actor.X;
            for(int i=0;i<300 && actor.Life.Burst;i++)
            {
                s.Tick();
                if(!actor.Life.Burst)break;
                var result=s.Results[0];
                var body=result.Picture(faces.Cached(6)[0].Frame);
                if(body?.Expression>0 || actor.X!=x)throw new Exception("jump changed face or moved");
                bool up=result.Foot.Mode==TravelMode.Skip;
                if(up && !midair)count++;
                midair=up;
            }
            if(actor.Life.Burst || count is <2 or >3)throw new Exception($"burst length {count}");
            counts.Add(count);
        }
        Checks.Check(counts.SetEquals([2,3]),"two and three in-place jumps hold one expression through the final landing");
    }
}
