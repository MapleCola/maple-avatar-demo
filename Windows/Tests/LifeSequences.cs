using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckEarlySeat()
    {
        var feeds=new[] {new Feed{PrepareSeat=true},new Feed{PrepareSeat=true}};
        var gate=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        feeds[0].Handler=(s,_)=>s.Motion.Id==7 ? gate.Task : Task.FromResult(Sample.Make(s));
        // This count isolates gallery and seat traffic. A random greeting can
        // legitimately add an unrelated A00 expression before the viewer opens.
        using var group=new PetGroup(s=>feeds[s.Name=="A"?0:1],(f,i)=>new Surface(f,i),encounters:new GreetingRoll(1));
        group.Configure([Demo("A"),Demo("B")],true,true);
        var a=group.Current;
        var b=group.Pets[1];
        await Until(()=>!b.Loading && feeds[0].Calls.Count==8);
        Check(a.Walking && b.Walking && a.Rest.Seat.Pending && b.Rest.Seat.Frame?.Walkable==true &&
            feeds.All(f=>f.Calls.Count==8 && f.Calls[7]=="A07.0"),
            "viewer and walk-only sibling open before the optional eighth image");
        group.SetViewer(false);
        Check(!feeds[0].Token.IsCancellationRequested,"hiding the viewer keeps one early shared seat in flight");
        gate.SetResult(Sample.Make(a.Rest.Seat));
        await Until(()=>!a.Loading);
        foreach(var p in group.Pets)p.Actor.Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Off);
        var scene=new Scene(new World());
        var pair=group.Pets.Select(p=>new LifeWalk(p.Actor,p.Library,913+p.Lane,WarmSeatedReplies(p))).ToArray();
        for(int i=1;i<=2400;i++)foreach(var walk in pair)walk.Step(scene,i);
        Console.WriteLine($"LIFE fresh pair first seat seconds {pair[0].First:F2} {pair[1].First:F2}");
        Check(group.Pets.All(p=>p.Walking && !p.Loading && p.Actor.Walked>0 && p.Rest.Sitting!=null) &&
            feeds.All(f=>f.Calls.Count==8), "first minute keeps both seats available without extra reads");

        // The live walkers use Random.Shared. A nearby peer can defer sitting,
        // so also exercise both actual seat images under a repeatable approach.
        var room=new MeetingSpace(new GreetingRoll(1));
        var seated=group.Pets.Select(p=>
        {
            int seed=913+p.Lane;
            var kit=new GreetingFrames(new RestFrames(p.Library,loadFace:()=>throw new Exception("unexpected seated read")));
            var replies=new[] {Greeting.Smile,Greeting.Wink}.Select(kind=>
            {
                var cached=p.Rest.SeatedSlot(kind)!.Frame!;
                kit.Store(kit.SeatedSlot(kind)!,cached);
                return cached;
            }).ToArray();
            var actor=new Walker(p.Lane,room,kit,()=>throw new Exception("unexpected gesture read"),new Random(seed))
                { Trait=p.Lane==0 ? Temper.Lively:Temper.Calm, Options=p.Actor.Options };
            room.Attach(actor);
            return new LifeWalk(actor,p.Library,seed,replies);
        }).ToArray();
        var fixedScene=new Scene(new World());
        for(int i=1;i<=2400;i++)foreach(var walk in seated)walk.Step(fixedScene,i);
        Console.WriteLine($"LIFE seeded pair first seat seconds {seated[0].First:F2} {seated[1].First:F2}");
        Check(seated.All(p=>p.First is >0 and <60) && feeds.All(f=>f.Calls.Count==8),
            "seeded first minute renders both early seats with no extra reads");
        foreach(var walk in seated)room.Detach(walk.Actor);
        group.SetViewer(true);
        await Until(()=>!a.Loading);
        group.Focus(b);
        await Until(()=>!b.Loading);
        group.SetViewer(false);
        group.SetViewer(true);
        Check(feeds.All(f=>f.Calls.Count==113 && f.Calls.Distinct().Count()==113 && f.Calls.Count(x=>x=="A07.0")==1),
            "viewer reuses early seated image exactly once per character");
        b.SetRest(true);
        await Until(()=>!b.Loading);
        Check(feeds[1].Calls.Count==117,"idle adds only the four original optional expressions");
        b.SetRest(false);

        foreach(bool missing in new[]{false,true})
        {
            var feed=new Feed{PrepareSeat=true};
            if(missing) feed.Handler=(s,_)=>s.Motion.Id==7?
                Task.FromException<Frame>(new LoadError("offline",Problem.Connection)):Task.FromResult(Sample.Make(s));
            using var solo=new PetGroup(_=>feed,(f,i)=>new Surface(f,i));
            solo.Configure([Demo("A")],false,true);
            var p=solo.Current;
            await Until(()=>!p.Loading);
            p.Actor.Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Off);
            var only=new LifeWalk(p.Actor,p.Library,421,missing ? [] : WarmSeatedReplies(p));
            var desk=new Scene(new World());
            for(int i=1;i<=4800;i++)only.Step(desk,i);
            Check(p.Walking && p.Failure==null && p.Actor.Walked>1500 && feed.Calls.Count==8 &&
                (missing ? only.First==0 : only.First is >0 and <60),
                "single walk-only character moves with or without an available first seat");
            Console.WriteLine($"LIFE fresh solo missing={missing} first={only.First:F2} seated={only.Seconds:F2}s calls={feed.Calls.Count}");
            p.SetWalk(false); p.SetWalk(true); p.SetRest(true);
            await Until(()=>!p.Loading);
            Check(feed.Calls.Take(8).Count(x=>x=="A07.0")==1 &&
                feed.Calls.Skip(8).All(x=>x!="A07.0" || !missing) && (missing || feed.Calls.Count==12),
                "restart and idle never force a second ordinary seat read");
        }
        foreach(bool duplicate in new[]{false,true})
        {
            var first=new Feed{PrepareSeat=true};
            if(duplicate) first.Handler=(s,_)=>Task.FromResult(Sample.Make(s.Motion.Id==7?new Slot(Motion.All[0],0):s));
            using var viewer=new PetGroup(_=>first,(f,i)=>new Surface(f,i));
            viewer.Configure([Demo("A")],true,false);
            var p=viewer.Current;
            await Until(()=>!p.Loading);
            int current=p.Library.Groups[p.Player.Current].Length;
            Check(first.Calls.Count==113 && first.Calls[0]=="A07.0" &&
                first.Calls.Skip(current+1).Take(5).SequenceEqual(new[]{"A13.0","A13.1","A13.2","A24.0","A24.1"}),
                "viewer-only prioritizes seat and cached arm sequences alongside selected motion");
            viewer.SetViewer(false);
            p.SetWalk(true);
            Check(!p.Loading && p.Walking && p.Library.Loaded==113 && first.Calls.Count==113 &&
                (p.Rest.Sitting==null)==duplicate, "previously viewed seat is reused and a standing duplicate stays in gallery only");
        }
        // Full viewer was dismissed. Simulate the flight demand callbacks used
        // by WalkWindow. Only pre-existing slots may supply the local sequences.
        var offline=new Feed{PrepareSeat=true};
        using(var group2=new PetGroup(_=>offline,(f,i)=>new Surface(f,i)))
        {
            group2.Configure([Demo("A")],true,true);
            var p=group2.Current;
            await Until(()=>!p.Loading);
            group2.SetViewer(false);
            offline.Handler=(_,_)=>throw new Exception("unexpected load");
            var desk=new World();
            var scene2=new Scene(desk);
            var replies=WarmSeatedReplies(p);
            var active=new LifeWalk(p.Actor,p.Library,425,replies);
            p.Actor.Trait=Temper.Lively;
            int peak=0,kept=0;
            // Full galleries can pick any cached arm clip from A12 through A32.
            var extras=p.Library.Groups.SelectMany(g=>g).Where(s=>s.Compact)
                .Select(s=>s.Frame!).Concat(replies).Distinct().ToArray();
            for(int i=1;i<=24000;i++)
            {
                var r=active.Step(scene2,i);
                p.SetAirborne(r.AirFrame);
                if(p.Loading || p.Failure!=null || offline.Calls.Count!=113)throw new Exception("new demand");
                int live=0;
                foreach(var frame in extras)if(frame.Resident!=null)live++;
                peak=Math.Max(peak,live);
                kept=Math.Max(kept,p.Actor.Images.Count);
            }
            Console.WriteLine($"LIFE cache armFrames={active.ArmFrames} peakResidentExtras={peak} kept={kept} noExtraReads={offline.Calls.Count==113}");
            // Six retained frames, a seated base and up to five frames of the active clip.
            Check(active.ArmFrames>0 && active.Seats>0 && peak is >=3 and <=12 && kept is >0 and <=6 && offline.Calls.Count==113,
                "hidden gallery, seat and arm sequences bound decoded extras with zero added reads");
            p.SetWalk(false);
            Check(extras.All(f=>f.Resident==null),"ending walk releases all decoded life sprites");
        }

        var removed=new Feed{PrepareSeat=true};
        var blocked=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        removed.Handler=(s,_)=>s.Motion.Id==7?blocked.Task:Task.FromResult(Sample.Make(s));
        using var closing=new PetGroup(_=>removed,(f,i)=>new Surface(f,i));
        closing.Configure([Demo("A")],false,true);
        await Until(()=>removed.Calls.Count==8);
        var old=closing.Current;
        closing.Dispose();
        blocked.SetResult(Sample.Make(old.Rest.Seat));
        await Task.Delay(15);
        Check(removed.Token.IsCancellationRequested && old.Library.Loaded==0 && !old.Walking,
            "disposing during seat preparation discards late images");
    }

    // A seated smile or wink has its own A07 image outside the 113 gallery
    // slots. Prime only these two for a walk that must make no further reads.
    private static Frame[] WarmSeatedReplies(PetSession pet)
    {
        return new[] {Greeting.Smile, Greeting.Wink}.Select(kind =>
        {
            var slot=pet.Rest.SeatedSlot(kind)!;
            if(!slot.Pending)throw new Exception("unexpected eager seated reply");
            pet.Rest.Store(slot, Sample.Make(slot));
            return slot.Frame is {Walkable:true, Art:7, Expression:1 or 2} face ? face :
                throw new Exception("unavailable seated reply");
        }).ToArray();
    }

    private sealed class LifeWalk
    {
        private readonly Frame[] sittingFaces;
        public readonly Walker Actor;
        private readonly WalkMotion motion;
        private readonly Frame[] steps;
        private readonly Library lib;
        private readonly WalkCycle cycle;
        private Frame? previous;
        public double First,Seconds;
        public int Seats,Swings,Taps,Fidgets,Turns,Bursts,Doubles,Triples,ArmFrames;
        public readonly List<double> Lengths=[];
        private int hops;
        private bool seated,swung,tapped,fidget,turn;
        private TravelMode last;
        private double started;
        public LifeWalk(Walker actor,Library library,int seed,params Frame[] sittingFaces)
        {
            this.sittingFaces=sittingFaces;
            Actor=actor;
            lib=library;
            steps=lib.ForWalk();
            cycle=new(actor.Lane);
            motion=new(Frame.Union(steps),actor.Lane,new Random(seed));
        }
        public WalkResult Step(Scene scene,int i)
        {
            double now=i*.025;
            scene.Update(now);
            var r=motion.Advance(scene,scene.Area!.Value,Actor,cycle.Advance(.025,false,null),false,false,.025,now);
            var picture=r.Picture(lib.Groups[6][0].Frame);
            var d=SpriteLayout.Plan(motion.DisplayArea,r,steps[r.Action.Pose.Index],picture);
            motion.RecordDrawing(d.Center,d.ContactY);
            if(d.Image!=previous){_=Actor.Images.Show(d.Image);previous=d.Image;}
            if(d.Seated)
            {
                if((d.Image!=lib.Groups[7][0].Frame && !sittingFaces.Contains(d.Image)) || Math.Abs(d.ContactY-r.Foot.Y-r.Offset)>1)
                    throw new Exception("wrong seated sprite or contact");
                if(!seated){if(First==0) First=now; Seats++; started=now;}
                Seconds+=.025;
            }
            else if(seated)Lengths.Add(now-started);
            seated=d.Seated;
            if(r.Action.Gesture && d.Image.Art is >=12 and <=32 &&
                Array.Exists(lib.Groups[d.Image.Art],s=>s.Frame==d.Image))ArmFrames++;
            bool swing=r.Action.Gesture && Array.Exists(lib.Groups[13],s=>s.Frame==d.Image);
            bool tap=r.Action.Gesture && Array.Exists(lib.Groups[24],s=>s.Frame==d.Image);
            bool wiggle=Actor.Life.Current==BreakPose.Fidget && d.Image==steps[2] && Actor.AtRest is >.35 and <1.15;
            bool look=Actor.Life.Current==BreakPose.Look && r.Action.Pose.Right!=Actor.FacingRight;
            if(swing && !swung)Swings++;
            if(tap && !tapped)Taps++;
            if(wiggle && !fidget)Fidgets++;
            if(look && !turn)Turns++;
            (swung,tapped,fidget,turn)=(swing,tap,wiggle,look);
            if(Actor.Life.Burst && r.Foot.Mode==TravelMode.Skip && last!=TravelMode.Skip)
            {
                if(d.Image!=lib.Groups[6][0].Frame || !Actor.CanJump)throw new Exception("invalid bounce image");
                if(++hops==1)Bursts++;
            }
            if(!Actor.Life.Burst && hops!=0)
            {
                if(hops==2)Doubles++;
                if(hops==3)Triples++;
                if(hops>3)throw new Exception("unbounded burst");
                hops=0;
            }
            last=r.Foot.Mode;
            return r;
        }
    }

    private static LifeWalk SequenceWalker(MeetingSpace space,int lane,int seed,Intensity jump=Intensity.Auto)
    {
        var lib=new Library();
        foreach(int id in new[]{0,2,6,7,13,24})
            foreach(var s in lib.Groups[id])lib.Store(s,Sample.Make(s,lane==1));
        var actor=new Walker(lane,space,new GreetingFrames(new RestFrames(lib)),()=>{},new Random(seed))
            {Trait=lane==0?Temper.Lively:Temper.Calm,Options=new WalkOptions(true,10,Intensity.Auto,jump)};
        space.Attach(actor);
        return new(actor,lib,seed+111);
    }

    private static void CheckWalkImages()
    {
        var space=new MeetingSpace();
        var first=SequenceWalker(space,0,4123);
        var next=SequenceWalker(space,1,4125);
        var desk=new World();
        var scene=new Scene(desk);
        first.Step(scene,1);
        next.Step(scene,1);
        var a=first.Actor;
        var b=next.Actor;
        var lib=new Library();
        var sprites=new[]{6,7,8,9,13,24}.SelectMany(i=>lib.Groups[i]).Select(s=>Sample.Make(s)).ToArray();
        var extra=Sample.Make(lib.Groups[7][0],true);
        var step=Sample.Make(lib.Groups[2][0]);
        for(int i=0;i<300;i++)_=a.Images.Show(sprites[0]);
        sprites[0].ReleaseImage();
        Check(a.Images.Count==0 && sprites[0].Resident==null,"one continuous pose does not occupy the reuse cache");
        foreach(var frame in sprites)
        {
            _=a.Images.Show(step);
            _=a.Images.Show(frame);
            _=a.Images.Show(step);
            var saved=a.Images.Show(frame);
            frame.ReleaseImage();
            if(a.Images.Show(frame)!=saved)throw new Exception("decoded bitmap not reused");
        }
        Check(a.Images.Count==6 && sprites.Count(f=>f.Resident!=null)==6 &&
            sprites.Take(sprites.Length-6).All(f=>f.Resident==null),"LRU retains at most six revisited compact bitmaps");
        _=b.Images.Show(extra);_=b.Images.Show(step);_=b.Images.Show(extra);
        extra.ReleaseImage();
        a.Advance(a.Route,WalkTrack.Place(desk.Floor,body71,0,out _),default,true,.025,.05);
        Check(a.Images.Count==0 && sprites.All(f=>f.Resident==null) && b.Images.Count==1 &&
            extra.Resident!=null,"idle releases the active cache without flushing the sibling");
        space.Detach(b);
        Check(b.Images.Count==0 && extra.Resident==null,"removal clears all cache references");
    }

    private static void CheckLifeSequences()
    {
        CheckWalkImages();
        foreach(int n in new[]{1,2})
        {
            var measures=new List<LifeWalk>();
            for(int k=0;k<8;k++)
            {
                var w=new World();
                if(k%2==1)w.Windows=[w.Edge(17,410,960,1060,72)];
                var scene=new Scene(w);
                var space=new MeetingSpace(new Random(401+k)){Relationship=Bond.Friend};
                var pets=Enumerable.Range(0,n).Select(l=>SequenceWalker(space,l,9000+k*5+l)).ToArray();
                for(int i=1;i<=24000;i++)foreach(var pet in pets)pet.Step(scene,i);
                measures.AddRange(pets);
            }
            var d=measures.SelectMany(p=>p.Lengths).Order().ToArray();
            Console.WriteLine($"LIFE sequences n={n} 8x600s firstMax={measures.Max(p=>p.First):F2} seats={measures.Sum(p=>p.Seats)} total={measures.Sum(p=>p.Seconds):F2} p10/50/90={d[d.Length/10]:F2}/{d[d.Length/2]:F2}/{d[9*d.Length/10]:F2} swing={measures.Sum(p=>p.Swings)} tap={measures.Sum(p=>p.Taps)} fidgets={measures.Sum(p=>p.Fidgets)} looks={measures.Sum(p=>p.Turns)} bursts={measures.Sum(p=>p.Bursts)} doubles={measures.Sum(p=>p.Doubles)} triples={measures.Sum(p=>p.Triples)}");
            Check(measures.All(p=>p.First>0 && p.Actor.Walked>1000) && d.Length>10 &&
                d[9*d.Length/10]-d[d.Length/10]>1,"varied durations reach sprite layout for each walker");
            Check(measures.Sum(p=>p.Swings)>0 && measures.Sum(p=>p.Taps)>0 && measures.Sum(p=>p.Fidgets)>0 &&
                measures.Sum(p=>p.Turns)>0,"cached A13 and A24 and ordinary fidgets and glances are visible");
            Check(measures.Sum(p=>p.Doubles)>0 && measures.Sum(p=>p.Triples)>0,"two and three jump groups complete");
        }
        foreach(var level in new[]{Intensity.Off,Intensity.Low,Intensity.Normal})
        {
            var w=new World();
            var scene=new Scene(w);
            var p=SequenceWalker(new(),0,411,level);
            for(int i=1;i<=10000;i++)
            {
                var r=p.Step(scene,i);
                if(p.Actor.Life.Burst || level==Intensity.Off && r.Foot.Flying)throw new Exception("frequency override");
            }
            Check(p.Seats>0 && p.Bursts==0,"quiet jump settings allow breaks without additional hops");
        }
        foreach(int mode in new[]{0,1,2,3,4,5,6})
        {
            var w=new World();
            if(mode<2 || mode==6)w.Windows=[w.Edge(17,410,960,1060,72)];
            var scene=new Scene(w);
            var space=new MeetingSpace();
            var p=SequenceWalker(space,0,mode<2 || mode==6?9005:9000);
            int seen=0;
            for(int i=1;i<=24000;i++)
            {
                var r=p.Step(scene,i);
                if(seen==0)
                {
                    if(mode<2 || mode==6)
                    {
                        if(p.Actor.Life.Current!=BreakPose.Tap || !r.Action.Gesture)continue;
                        w.Windows=mode==0 ? [] : mode==6 ? [w.Edge(17,480,960,1060,72)] :
                            [w.Edge(18,410,960,1060,72),w.Windows[0]];
                    }
                    else
                    {
                        if(!p.Actor.Life.Burst || r.Foot.Mode!=TravelMode.Skip)continue;
                        if(mode==2)w.Block=new ScreenBlock(true,null);
                        if(mode==3)p.Actor.Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Off);
                        if(mode==4)p.Actor.StartGrip();
                        if(mode==5)
                        {
                            var peer=SequenceWalker(space,1,541);
                            peer.Step(scene,i);
                            peer.Actor.X=p.Actor.X+100;
                        }
                    }
                    seen=i;
                }
                else
                {
                    if(i-seen>8 && p.Actor.Life.Current==BreakPose.Tap)throw new Exception("striking stale target");
                    if(i-seen==56)
                    {
                        Check(mode<2 || mode==6 ? p.Actor.Life.Current!=BreakPose.Tap : r.Foot.Mode!=TravelMode.Skip && p.Bursts==1 && p.Doubles+p.Triples==0 &&
                            !p.Actor.Life.Burst,"tap or burst safely interrupted "+mode);
                        break;
                    }
                }
            }
            Check(seen>0,"reached visible interrupt case "+mode);
        }
    }
}
