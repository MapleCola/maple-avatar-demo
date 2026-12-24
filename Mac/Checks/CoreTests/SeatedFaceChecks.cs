using System.Diagnostics;

namespace Avatar;

internal static partial class Checks
{
    // Resource-level tests. Synthetic art also goes through the serial loader
    // used by a connected character, including failed and delayed requests.
    private static void CheckSeatedFaces()
    {
        var library=new Library();
        int requests=0;
        var rest=new RestFrames(library,loadFace:()=>requests++);
        var kit=new GreetingFrames(rest);
        kit.Request(Greeting.Smile,seated:true);
        Check(kit.Next==null && kit.SeatedFace(Greeting.Smile)==null && requests==0,
            "a missing seat cannot start a seated expression");
        rest.Store(rest.Seat,Sample.Make(rest.Seat));
        var neutral=rest.Sitting!;
        foreach (var kind in new[]{Greeting.Smile,Greeting.Wink,Greeting.Glare,Greeting.Flustered})
        {
            var slot=kit.SeatedSlot(kind)!;
            var upright=kit.Slots[(int)kind];
            kit.Store(upright,Sample.Make(upright));
            kit.Request(kind);
            int before=requests;
            Check(slot.Code=="A07.0" && slot.Emotion==upright.Emotion && slot.Compact &&
                kit.Current==upright.Frame && kit.SeatedFace(kind)==neutral && kit.SeatedFace(kind)==neutral &&
                requests==before+1 && rest.Next()==slot,"one seated request despite cached standing face "+kind);
            kit.Request(kind,seated:true);
            Check(kit.Current==null && kit.Next==slot && kit.ResolveTap(new Random(11),null,true)==null,
                "a pending seated expression never borrows a standing gesture "+kind);
            kit.Store(slot,Sample.Make(slot));
            Check(slot.Frame is {Art:7,StoredBytes:>0} face && face.Expression==upright.Frame!.Expression &&
                face.Fingerprint!=upright.Frame.Fingerprint && face.Fingerprint!=neutral.Fingerprint &&
                kit.Current==face && kit.SeatedFace(kind)==face && rest.Next()==null && kit.Next==null,
                "seat and gesture share only the matching compact seated expression "+kind);
            _=slot.Frame!.Image;
            kit.Release();
            kit.ReleaseSeatedFace();
            kit.Request(kind);
            Check(kit.Current==upright.Frame && slot.Frame.Resident==null && rest.Next()==null,
                "ending a seated gesture releases decoded art and keeps standing cache "+kind);
        }
        kit.Request(Greeting.Cheer,seated:true);
        Check(kit.SeatedSlot(Greeting.Cheer)==null && kit.SeatedFace(Greeting.Cheer)==neutral &&
            kit.Current==null && kit.Next==null && requests==4,"an unsupported cheer stays seated without a request");

        var bad=new RestFrames(new Library());
        bad.Store(bad.Seat,Sample.Make(bad.Seat));
        var duplicate=new GreetingFrames(bad);
        var standing=duplicate.Slots[(int)Greeting.Smile];
        var smile=duplicate.SeatedSlot(Greeting.Smile)!;
        duplicate.Store(standing,Sample.Make(standing));
        duplicate.Store(smile,Sample.Make(standing));
        Check(smile.Duplicate==standing.Code && !smile.Pending && duplicate.SeatedFace(Greeting.Smile)==bad.Sitting &&
              bad.Next()==null,"separately decoded standing pixels never count as a seated smile");
        var wink=duplicate.SeatedSlot(Greeting.Wink)!;
        duplicate.Store(wink,Sample.Make(bad.Seat));
        Check(!wink.Pending && wink.Frame==null && duplicate.SeatedFace(Greeting.Wink)==bad.Sitting,
            "a repeated neutral seat never loops or changes posture");
        var glare=duplicate.SeatedSlot(Greeting.Glare)!;
        var other=bad.MotionFrames(13)[0];
        duplicate.Store(glare,Sample.Make(other));
        duplicate.Request(Greeting.Glare,seated:true);
        other.Frame=Sample.Make(other);
        bad.CheckPose(other);
        Check(glare.Duplicate==other.Code && duplicate.Current==null &&
            duplicate.SeatedFace(Greeting.Glare)==bad.Sitting,"a later gallery frame invalidates duplicate seated art");

        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var clock=new Clock();
            PetGroup Start(IPetFeed feed)
            {
                var group=new PetGroup(_=>feed,(_,_)=>new HomeSurface(),
                    scheduleFactory:_=>new ScheduleStub(),time:clock);
                group.Configure(PetSpec.Samples(false),false,true);
                return group;
            }
            void Drain(PetSession pet)
            {
                var watch=Stopwatch.StartNew();
                while(pet.Loading || pet.Homework.Loading)
                {
                    if(watch.Elapsed>TimeSpan.FromSeconds(5))throw new TimeoutException("seated face loader");
                    queue.Pump();
                    Thread.Yield();
                }
            }
            using(var sample=Start(new SampleFeed(false)))
            {
                var pet=sample.Current;
                Drain(pet);
                var seat=pet.Rest.Sitting;
                Check(seat!=null && pet.Rest.SeatedFace(Greeting.Smile)==seat && pet.Loading,
                    "the local robot requests a seated smile only on demand");
                Drain(pet);
                Check(pet.Rest.SeatedFace(Greeting.Smile) is {Art:7,Expression:2,IsSample:true} && !pet.Loading,
                    "the sample robot uses its real seated smile");
            }
            foreach(var issue in new[]{Problem.Connection,Problem.Limit,Problem.Account,Problem.Invalid})
            {
                var feed=new RecoveryFeed(connected:true);
                using var group=Start(feed);
                var pet=group.Current;
                Drain(pet);
                var slot=pet.Rest.SeatedSlot(Greeting.Smile)!;
                var seat=pet.Rest.Sitting;
                int initial=feed.Reads.Count;
                Check(seat!=null && !feed.Reads.Contains(slot) && pet.Rest.Expressions.Take(3).All(s=>s.Frame!=null),
                    "the connected preload reuses blinks and skips new seated emotions "+issue);
                feed.Respond=(s,_)=>Task.FromException<Frame>(new LoadError("offline",issue));
                pet.Rest.SeatedFace(Greeting.Smile);
                Drain(pet);
                clock.Now=clock.Now.AddMinutes(2);
                for(int i=0;i<60;i++)pet.Rest.SeatedFace(Greeting.Smile);
                queue.Pump();
                Check(pet.Walking && pet.Failure==null && !pet.Loading && feed.Reads.Count==initial+1 &&
                    feed.Reads[^1]==slot && pet.Rest.SeatedFace(Greeting.Smile)==seat,
                    "failed seated expression stays neutral without periodic retry "+issue);
                feed.Respond=null;
                if(issue==Problem.Connection)
                {
                    pet.Retry();
                    Drain(pet);
                    Check(feed.Reads.Count==initial+2 && feed.Reads[^1]==slot && slot.Frame!=null,
                        "retry an active seat in its own slot");
                }
                pet.Rest.ReleaseSeatedFace();
                pet.Greetings.Request(Greeting.Smile);
                int before=feed.Reads.Count;
                pet.Retry();
                Drain(pet);
                Check(feed.Reads.Count==before && pet.Greetings.Current is {Art:0,Expression:2},
                    "standing and explicit retries ignore a released seat "+issue);
                pet.Rest.SeatedFace(Greeting.Smile);
                Drain(pet);
                Check(issue==Problem.Invalid ? feed.Reads.Count==initial+1 && slot.Frame==null :
                    feed.Reads.Count==initial+2 && slot.Frame is {Art:7,Expression:2} &&
                    pet.Rest.SeatedFace(Greeting.Smile)==slot.Frame,"only a supported expression retries on demand "+issue);
            }
            foreach(bool stop in new[]{false,true})
            {
                var feed=new RecoveryFeed(connected:true);
                using var group=Start(feed);
                var pet=group.Current;
                Drain(pet);
                var slot=pet.Rest.SeatedSlot(Greeting.Flustered)!;
                var late=new TaskCompletionSource<Frame>();
                feed.Respond=(_,_)=>late.Task;
                pet.Rest.SeatedFace(Greeting.Flustered);
                pet.Greetings.Request(Greeting.Flustered,seated:true);
                queue.Pump();
                pet.Greetings.Release();
                pet.Rest.ReleaseSeatedFace();
                if(stop)pet.SetWalk(false);
                else pet.Greetings.Request(Greeting.Wink);
                late.SetResult(Sample.Make(slot));
                queue.Pump();
                Drain(pet);
                Check(feed.Reads.Count(s=>s==slot)==1 && pet.Rest.Next()==null &&
                    (stop ? !pet.Walking && slot.Frame==null : pet.Greetings.Current is {Art:0,Expression:1}),
                    "late seated result cannot replace the next gesture or revive a stopped walker "+stop);
            }
        }
        finally {SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
