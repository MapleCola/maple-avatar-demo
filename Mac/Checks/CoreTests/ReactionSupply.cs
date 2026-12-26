using System.Diagnostics;

namespace Avatar;
internal static partial class Checks
{
    private static void CheckReactionSupply()
    {
        static bool Rare(Slot slot)=>slot.Code=="A00.0" && slot.Emotion is "E03.0" or "E07.0" or "E08.0";
        static bool Detail(Slot slot)=>Rare(slot) || slot.Motion.Id is 5 or >=30 and <=41;
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            foreach(var problem in new Problem?[]{null,Problem.Invalid,Problem.Limit,Problem.Connection})
            {
                var feed=new RecoveryFeed(connected:true);
                using var group=new PetGroup(feeds:_=>feed,windows:(_,_)=>new HomeSurface(),
                    scheduleFactory:_=>new ScheduleStub(),time:new Clock(),automatic:true);
                group.Configure(PetSpec.Samples(false),false,true);
                var pet=group.Current;
                void Drain()
                {
                    var watch=Stopwatch.StartNew();
                    while(pet.Loading || pet.Homework.Loading)
                    {
                        if(watch.Elapsed.TotalSeconds>5)throw new TimeoutException("reaction loader");
                        queue.Pump(); Thread.Yield();
                    }
                }
                void Step()
                {
                    int before=feed.Reads.Count(Detail);
                    pet.Actor.Life.PrepareMore!();
                    Drain();
                    if(feed.Reads.Count(Detail)>before+1)
                        throw new Exception("more than one dream or expression added to a life decision");
                }
                Drain();
                Check(feed.Reads.Count==16 && !feed.Reads.Any(Detail),
                    $"no new startup reads, optional case {problem?.ToString()??"available"}");
                var plan=group.Space.Plan;
                plan.SetAppearance(100,false);
                for(int i=0;i<6;i++)Step();
                plan.SetAppearance(100,true);
                pet.Actor.PassingBehind=true;
                for(int i=0;i<4;i++)Step();
                pet.Actor.PassingBehind=false;
                Check(!feed.Reads.Any(Rare),"device preference and cover prevent optional expression loads");
                if(problem is {} failure)
                    feed.Respond=(s,_)=>Rare(s) ? Task.FromException<Frame>(new LoadError("fixture",failure)) :
                        Task.FromResult(Sample.Make(s));
                for(int i=0;i<32;i++)Step();
                int expected=3;
                if(problem is Problem.Limit or Problem.Connection)
                {
                    Check(feed.Reads.Count(Rare)==1 && pet.Walking && pet.ExpressionError!=null,
                        $"one failed optional face pauses the queue without freezing the walk, {problem}");
                    feed.Respond=null;
                    plan.SetAppearance(100,false);
                    pet.Retry();Drain();
                    Check(feed.Reads.Count(Rare)==1,"an explicit retry respects a later device-emoji choice");
                    plan.SetAppearance(100,true);
                    for(int i=0;i<24;i++)Step();
                    expected++;
                }
                var variants=feed.Reads.Where(Rare).Select(s=>s.Emotion).ToArray();
                Check(variants.Length==expected && variants.Distinct().Count()==3 &&
                    pet.Rest.NextReaction()==null && pet.ExpressionError==null && pet.Walking &&
                    pet.Library.Groups[1].All(s=>s.Frame!=null) &&
                    new[]{5,30,41}.All(id=>pet.Library.Groups[id].All(s=>s.Frame!=null)),
                    $"three attempts maximum before explicit retry, A01 and starter dreams retained, {problem}");
            }

            CheckReactionCancellation(queue);
            var interrupted=new RecoveryFeed(connected:true);
            var delayed=new TaskCompletionSource<Frame>();
            Slot? late=null;
            interrupted.Respond=(slot,_)=>{
                if(slot.Emotion!="E03.0")return Task.FromResult(Sample.Make(slot));
                late=slot;
                return delayed.Task;
            };
            using var resumed=new PetGroup(feeds:_=>interrupted,windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>new ScheduleStub(),time:new Clock(),automatic:true);
            resumed.Configure(PetSpec.Samples(false),false,true);
            var current=resumed.Current;
            queue.Pump();
            for(int i=0;i<4 && late==null;i++){current.Actor.Life.PrepareMore!();queue.Pump();}
            if(late==null || !current.Loading)throw new Exception("expected a pending optional reaction");
            current.SetWalk(false);
            interrupted.Respond=null;
            current.SetWalk(true);
            queue.Pump();
            delayed.SetResult(Sample.Make(late));
            for(int i=0;i<20;i++){current.Actor.Life.PrepareMore!();queue.Pump();}
            Check(current.Walking && !current.Loading && current.Rest.ReactionFace(3)==null &&
                interrupted.Reads.Count(Rare)==3 && interrupted.Reads.Count(s=>s==late)==1,
                "a cancelled optional expression is never applied late or silently requested twice");
        }
        finally {SynchronizationContext.SetSynchronizationContext(previous);}
    }

    private static void CheckReactionCancellation(UIQueue queue)
    {
        foreach(string action in new[]{"queued","device","late-limit","viewer-stop","blocked"})
        {
            bool queued=action=="queued", stop=action=="viewer-stop", blocked=action=="blocked";
            var feed=new RecoveryFeed(connected:true);
            var late=new TaskCompletionSource<Frame>();
            Slot? pending=null;
            CancellationToken token=default;
            feed.Respond=(s,ct)=>{
                if(queued ? s.Code!="A11.0" : s.Emotion!="E03.0")return Task.FromResult(Sample.Make(s));
                pending=s;
                token=ct;
                return late.Task; // deliberately ignore cancellation
            };
            using var group=new PetGroup(feeds:_=>feed,windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>new ScheduleStub(),time:new Clock(),automatic:true);
            group.Configure(PetSpec.Samples(false),false,true);
            var pet=group.Current;
            queue.Pump();
            for(int i=0;i<4 && pending==null;i++){pet.Actor.Life.PrepareMore!();queue.Pump();}
            if(pending==null || !pet.Loading)throw new Exception("missing optional read fixture "+action);
            if(blocked)pet.Rest.Fail(pet.Rest.SeatedSlot(Greeting.Wink)!,new LoadError("fixture",Problem.Limit));
            if(stop)
            {
                pet.Player.Select(27);
                pet.View(true);
                pet.SetWalk(false);
            }
            else
            {
                group.SetGlobalAppearance(100,80,100,false);
                if(queued)group.SetGlobalAppearance(100,80,100,true);
                else pet.SetAirborne(true);
            }
            Check(token.IsCancellationRequested!=queued && pet.Walking!=stop &&
                group.Settings.UseFaceEmotes==(queued || stop),
                "cancel only the optional read, never its predecessor, "+action);
            if(!queued)
            {
                var requested=pet.Library.Groups[stop ? 27:6][0];
                var wait=Stopwatch.StartNew();
                while(requested.Pending && wait.Elapsed.TotalSeconds<3){queue.Pump();Thread.Yield();}
                Check(requested.Frame!=null && !late.Task.IsCompleted,
                    "a gallery or flight read proceeds before a cancelled reply arrives, "+action);
            }
            if(action is "late-limit" or "blocked")late.SetException(new LoadError("late",Problem.Limit));
            else late.SetResult(Sample.Make(pending));
            queue.Pump();
            Check(pet.Rest.ReactionFace(3)==null && pet.Rest.Blocked==blocked &&
                (pet.ExpressionError!=null)==blocked && pet.Failure==null &&
                feed.Reads.Count(s=>s.Emotion=="E03.0")==(queued ? 0:1) &&
                (!queued || pending.Frame!=null), "stale replies never alter the cache or retry state, "+action);
        }
    }

    private static void CheckRestDreams()
    {
        // Use an existing room visit, then sample the same settled posture
        // under automatic rest without allowing the sleep timer to advance.
        var room=new GroupRestChecks.Room(1);
        room.Plan.Choose(DayMode.Rest,null,room.Now);
        room.Plan.SetHome(1,true);
        room.Settle();
        room.For(7);
        var pet=room.Pets[0];
        var rest=room.Frames[0];
        var jump=rest.MotionFrames(6)[0];
        // Synthetic pixels stand in for a previously verified motion. This
        // exercises the cache contract without loading any personal artwork.
        jump.Frame=new Frame(Sample.Make(jump).Image,true){VerifiedBody=true};
        room.Plan.Automatic=true;
        room.Tick();
        var body=room.Results[0].Action.Extra!.Body;
        if(!pet.RestSleeping || !pet.InHome || body.Expression!=6)
            throw new Exception("rest fixture was not sleeping");
        var start=room.WithThought(0,0);
        var before=room.WithThought(0,.84);
        var asleep=room.WithThought(0,.9);
        var end=room.WithThought(0,3.06);
        Check(!start.Decorated && !before.Decorated && asleep.Image.DreamArt==6 &&
            asleep.Image.Body==body && !end.Decorated && asleep.Ink==start.Ink,
            "a settled sleeper recalls a cached scene for about 2.2 seconds without covering its body");
        pet.Thought.Reset();
        room.WithThought(0,4);
        var dream=room.WithThought(0,5);
        pet.PointerDown=true;
        Check(dream.Image.DreamArt==6 && !room.WithThought(0,5.01).Decorated,
            "touching a sleeping character ends the dream on that frame");
        pet.PointerDown=false;

        // The host can reject a candidate after layout. When no picture
        // reaches the display, allow a new attempt instead of spending the
        // entire 45–85 second interval. A late or foreign receipt is invalid.
        var other=new GroupRestChecks.Room(1).Pets[0];
        foreach(string receipt in new[]{"seen","withdrawn","other","wrong picture","late"})
        {
            pet.Thought.Reset();
            room.WithThought(0,0);
            var next=room.WithThought(0,.9,displayed:false);
            if(!next.Decorated || next.Image.DreamArt!=6)throw new Exception("no candidate to confirm");
            switch(receipt)
            {
                case "seen":pet.Thought.ConfirmDream(pet,next.Image,room.Now+.9);break;
                case "other":pet.Thought.ConfirmDream(other,next.Image,room.Now+.9);break;
                case "wrong picture":pet.Thought.ConfirmDream(pet,dream.Image,room.Now+.9);break;
                case "late":pet.Thought.ConfirmDream(pet,next.Image,room.Now+3.1);break;
            }
            if(room.WithThought(0,3.1).Decorated)
                throw new Exception("confirmation extended the visible clip");
            bool retry=room.WithThought(0,20,displayed:false).Image.DreamArt==6;
            if(retry==(receipt=="seen"))throw new Exception($"wrong retry after receipt {receipt}");
        }
        Check(true,"only the current owner's displayed dream consumes the longer quiet interval");
    }
}
