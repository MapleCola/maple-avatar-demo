using System.Diagnostics;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Exercise the same press / move / release chain as AppKit and WPF.
    private static void CheckTapGate()
    {
        var h=new Hiker(new World());
        var a=h.Actor;
        a.Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        h.Tick();
        var picture=Sample.Make(h.Library.Groups[0][0]);
        var draw=SpriteLayout.Plan(h.Motion.DisplayArea,h.At,picture,null);
        var pointer=new DirectDrag();
        var p=new Point(draw.Center,draw.ContactY-32*h.At.Path.Scale);
        void Down()
        {
            if(!pointer.Press(a,p,draw,h.At.Path.Scale,h.At.Action.Pose,1,h.Time,new int[1]))
                throw new Exception("press did not hit the visible sample");
        }
        void Up()=>pointer.Finish(a,h.Motion,h.Scene,p,h.Time);
        Down();Up();
        double start=h.Time;
        // This actor has no face feed. Include the entire bounded cold wait.
        for(int i=0;i<44;i++) {
            h.Tick();
            Down();
            if(!h.Tick(.001).Action.Gesture)throw new Exception("repeat down interrupted the first gesture");
            Up();
        }
        Down();
        h.Wait(()=>!a.Touching,10);
        Up();
        Check(!a.Touching && h.Time-start<2.48,"no restart or queued release, even when held across the end");
        Down();Up();
        Check(h.Tick().Action.Gesture,"next down after completion responds immediately");
        Down();
        Check(pointer.Track(a,h.Motion,new Point(p.X+16,p.Y),h.Time) && h.Space.IsHeld(a),
            "real drag still interrupts tap feedback");
        pointer.End(a,h.Motion);
        Check(!a.Touching && !h.Space.Moving,"drag release cannot replay a suppressed tap");
    }

    private static void CheckTapVariety()
    {
        var area=new DesktopArea(new Rect(0,0,1600,830),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route=Corridor.For(area,path,false);
        var room=new MeetingSpace();
        foreach(var trait in Enum.GetValues<Temper>()) {
            var faces=new GreetingFrames(new RestFrames(new Library()));
            foreach(var s in faces.Slots)faces.Store(s,Sample.Make(s));
            int requests=0;
            var a=new Walker(0,room,faces,()=>requests++,new Random(510+(int)trait)) {
                Trait=trait, Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off)
            };
            room.Attach(a);
            Performance At(double now)=>a.Advance(route,path,default,false,.04,now);
            At(0);
            double length=trait==Temper.Lively?1.55:trait==Temper.Calm?1.90:2.15;
            string? last=null;
            var counts=new Dictionary<int,int>();
            for(int i=0;i<120;i++) {
                double start=1+i*3;
                a.Tap(a.X,start);
                var face=At(start+.33).Extra??throw new Exception("missing feedback");
                if(last==face.Fingerprint)throw new Exception("repeated previous tap image");
                last=face.Fingerprint;
                counts[face.Expression]=counts.GetValueOrDefault(face.Expression)+1;
                for(int j=0;j<11;j++) {
                    double now=start+.34+.10*j;
                    a.Press(now);a.ReleasePress();a.Tap(a.X-9,now);
                    if(At(now).Extra!=face)throw new Exception("tap restarted or replaced a visible face");
                }
                if(At(start+length-.001).Extra!=face || At(start+length).Gesture)
                    throw new Exception("tap deadline changed");
            }
            Console.WriteLine($"TAPS {trait} "+string.Join(" ",counts.OrderBy(p=>p.Key).Select(p=>$"E{p.Key:00}={p.Value}")));
            Check(counts.Count==3 && counts.Values.Min()>15 && requests==0,
                $"three different standing faces, no repeats or extra reads, {trait}");
            room.Detach(a);
        }

        // Distinct codes can render the same face with an accessory equipped.
        var left=new GreetingFrames(new RestFrames(new Library()));
        var right=new GreetingFrames(new RestFrames(new Library()));
        foreach(var f in new[]{left,right}) {
            foreach(var kind in new[]{Greeting.Smile,Greeting.Wink,Greeting.Flustered}) {
                var slot=f.Slots[(int)kind];
                f.Store(slot,Sample.Make(kind==Greeting.Wink ? f.Slots[(int)Greeting.Smile] : slot));
            }
        }
        var first=new Walker(0,room,left,()=>throw new Exception("uncached first"),new Random(550));
        var second=new Walker(1,room,right,()=>throw new Exception("uncached second"),new Random(551));
        room.Attach(first);room.Attach(second);
        first.Options=second.Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        Performance Step(Walker pet,double now)=>pet.Advance(route,path,default,false,.04,now);
        Step(first,0);Step(second,0);
        string? shown=null;
        var variants=new HashSet<string>();
        for(int i=0;i<20;i++) {
            double now=i*3+1;
            first.Tap(first.X,now);
            var image=Step(first,now+.2).Extra??throw new Exception("no first image");
            if(shown==image.Fingerprint)throw new Exception("two emotion codes repeated the same pixels");
            shown=image.Fingerprint;
            variants.Add(shown);
            second.Tap(second.X,now+.25);
            if(Step(second,now+.35).Extra==null || Step(first,now+.4).Extra!=image)
                throw new Exception("a tap on the other character disturbed the first response");
            if(i==0) {
                second.BeginMenu();
                Check(second.Checking && !Step(second,now+.5).Gesture && Step(first,now+.55).Extra==image,
                    "opening a menu during a tap affects only its owner");
                second.EndMenu(false);
            }
        }
        Check(variants.Count==2,"per-character cooldown and identical image suppression");
        room.Detach(first);room.Detach(second);
    }

    private static void FeedbackSession(Action<PetSession,RecoveryFeed,Action> check)
    {
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try {
            var feed=new RecoveryFeed(connected:true);
            using var group=new PetGroup(feeds:_=>feed,windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>new ScheduleStub(),time:new Clock());
            group.Configure(PetSpec.Samples(false),false,true);
            var pet=group.Current;
            void Drain()
            {
                var watch=Stopwatch.StartNew();
                while(pet.Loading || pet.Homework.Loading) {
                    if(watch.Elapsed.TotalSeconds>5)throw new TimeoutException("feedback loader");
                    queue.Pump();Thread.Yield();
                }
            }
            Drain();
            check(pet,feed,Drain);
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }

    private static void CheckDreamSupply()
    {
        static bool Dream(Slot s)=>s.Motion.Id is 5 or >=30 and <=41;
        foreach(int absent in new[]{-1,41,5,30})FeedbackSession((pet,feed,drain)=>{
            feed.Respond=(s,_)=>s.Motion.Id==absent && s.Index==0 ?
                Task.FromException<Frame>(new LoadError("absent")):Task.FromResult(Sample.Make(s));
            var life=pet.Actor.Life;
            if(feed.Reads.Any(Dream))throw new Exception("dream loaded at launch");
            for(int t=0;t<30;t++) {
                int before=feed.Reads.Count(Dream);
                life.PrepareMore!.Invoke();
                drain();
                if(feed.Reads.Count(Dream)>before+1)throw new Exception("prefetched more than one dream frame");
            }
            var clips=pet.Library.Groups.Where(g=>Dream(g[0]) && g.All(s=>s.Frame!=null))
                .Select(g=>g[0].Motion.Id).ToArray();
            Check(clips.Length==3 && !clips.Contains(absent) && (absent>=0 || clips.Order().SequenceEqual(new[]{5,30,41})) &&
                feed.Reads.Where(Dream).All(s=>feed.Reads.Count(x=>s==x)==1) &&
                feed.Reads.Count(s=>s.Motion.Id==absent)<=1,
                $"three complete starter dreams, no polling or broken siblings, absent={absent}");
        });
        FeedbackSession((pet,feed,drain)=>{
            var actor=pet.Actor;
            void More() { actor.Life.PrepareMore!.Invoke();drain(); }
            More();
            actor.Options=actor.Options with {Lifestyle=Intensity.Off};
            for(int i=0;i<10;i++)More();
            Check(!feed.Reads.Any(Dream),"turning life off stops all automatic dream requests");
            actor.Options=actor.Options with {Lifestyle=Intensity.Auto};
            feed.Respond=(s,_)=>Dream(s) ? Task.FromException<Frame>(new LoadError("limit",Problem.Limit))
                : Task.FromResult(Sample.Make(s));
            for(int i=0;i<10;i++)More();
            Check(feed.Reads.Count(Dream)==1 && pet.Walking && pet.ExpressionError!=null,
                "a rate limit suspends the entire optional queue, not just one dream");
            feed.Respond=null;
            pet.Retry();drain();
            for(int i=0;i<20;i++)More();
            Check(feed.Reads.Count(Dream)==7 && pet.ExpressionError==null && pet.Library.Failed==0,
                "one manual retry restores one failed dream frame and completes the starter set");
        });
        FeedbackSession((pet,feed,drain)=>{
            feed.Respond=(s,_)=>Task.FromResult(Sample.Make(s.Motion.Id==5 ? pet.Library.Groups[0][0]:s));
            for(int i=0;i<20;i++){pet.Actor.Life.PrepareMore!.Invoke();drain();}
            Check(feed.Reads.Count(s=>s.Motion.Id==5)==1 && pet.Library.Groups[35].All(s=>s.Frame!=null),
                "a standing fallback does not count as flying or force another missing sibling");
        });
    }

    private static void CheckDreamFallback()
    {
        var area=new DesktopArea(new Rect(0,0,1600,830),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route=Corridor.For(area,path,false);
        foreach(var ids in new[]{new[]{5},new[]{30,41}}) {
            var lib=new Library();
            foreach(int id in ids.Prepend(4))foreach(var s in lib.Groups[id])lib.Store(s,Sample.Make(s));
            lib.Fail(lib.Groups[35][1],"missing");
            var faces=new GreetingFrames(new RestFrames(lib));
            // A04 E00 is the prone pose, not a sleeping face. A missing
            // story may fall back to another clip only after the eyes close.
            var closed=faces.Rest.ProneEyes[1];
            faces.Store(closed,Sample.Make(closed));
            var space=new MeetingSpace();
            var pet=new Walker(0,space,faces,()=>{},new Random(745)) {
                Trait=Temper.Calm, Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.High,Intensity.Off)
            };
            space.Attach(pet);
            pet.Advance(route,path,default,false,.05,0);
            pet.X=route.Center;
            var shown=new List<int>();
            int previous=-1;
            for(int i=1;i<80000 && shown.Count<6;i++) {
                var action=pet.Advance(route,path,default,false,.05,i*.05);
                int id=action.Extra?.DreamArt??-1;
                if(id>=0)pet.Life.ConfirmNapDream(action.Extra!);
                if(id>=0 && previous<0)shown.Add(id);
                previous=id;
            }
            Check(shown.Count==6 && shown.Distinct().Order().SequenceEqual(ids) &&
                (ids.Length==1 || !shown.Zip(shown.Skip(1)).Any(p=>p.First==p.Second)),
                $"dreams survive missing A35, alternatives={ids.Length}");
            space.Detach(pet);
        }

        // With no gallery, just the starter clips are fetched. An interrupted
        // nap must not advance the target. Each actual bubble unlocks one clip.
        var source=new Library();
        var kit=new GreetingFrames(new RestFrames(source));
        var room=new MeetingSpace();
        var sleeper=new Walker(0,room,kit,()=>{},new Random(351)) {
            Trait=Temper.Calm, Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.High,Intensity.Off)
        };
        room.Attach(sleeper);
        var body=source.Groups[4][0];
        source.Store(body,Sample.Make(body));
        var eyelid=kit.Rest.ProneEyes[1];
        kit.Store(eyelid,Sample.Make(eyelid));
        int Complete()=>source.Groups.Count(g=>g[0].Motion.Id is 5 or >=30 and <=41 && g.All(s=>s.Frame!=null));
        void Fill() {
            int budget=33;
            while(sleeper.Life.NextDreamFrame(kit) is {} next) {
                if(--budget<0)throw new Exception("dream request loop");
                source.Store(next,Sample.Make(next));
            }
        }
        Fill();
        Check(Complete()==3,"demand stops at three before the first visible dream");
        sleeper.Advance(route,path,default,false,.05,0);
        sleeper.X=route.Center;
        bool cancelled=false, inDream=false;
        int episodes=0;
        for(int i=1;i<160000 && episodes<12;i++) {
            var act=sleeper.Advance(route,path,default,false,.05,i*.05);
            if(!cancelled && sleeper.Life.Current==BreakPose.Nap) {
                sleeper.Life.End();
                cancelled=true;
                if(sleeper.Life.NextDreamFrame(kit)!=null)throw new Exception("unseen dream consumed the budget");
            }
            bool visible=act.Extra?.DreamArt>=0;
            if(visible)sleeper.Life.ConfirmNapDream(act.Extra!);
            if(visible && !inDream) {
                episodes++;
                Fill();
                if(Complete()!=Math.Min(13,episodes+3))throw new Exception("incorrect dream growth");
            }
            if(visible && sleeper.Life.NextDreamFrame(kit)!=null)
                throw new Exception("each picture should not grow the target");
            inDream=visible;
        }
        Check(cancelled && episodes==12 && Complete()==13,"all 13 clips reachable without opening the gallery");
        room.Detach(sleeper);
    }
}
