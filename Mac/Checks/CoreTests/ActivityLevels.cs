using System.Windows;

namespace Avatar;
internal static partial class Checks
{
    private static void CheckTap()
    {
        foreach(bool climbing in new[]{false,true}) {
            var w=Layout12();
            w.Windows=climbing ? [w.Edge(101,1100,306,1210,713)] : [w.Edge(102,0,1220,3439,150)];
            var h=new Hiker(w);
            h.Actor.Options=new(true,8,Intensity.High,climbing?Intensity.Off:Intensity.High,
                Intensity.Off,climbing?Intensity.High:Intensity.Off);
            h.Wait(()=>climbing ? h.At.Climbing?.Pose.Phase is RailPhase.Rope or RailPhase.Ladder :
                h.At.Foot.Mode==TravelMode.Jump);
            Check(DirectDrag.CanPress(h.Actor) && DirectDrag.Available(h.Actor),
                $"window ascent accepts both taps and drags, climbing={climbing}");
            var (press,p)=PressBody(h);
            press.Finish(h.Actor,h.Motion,h.Scene,new(p.X+2,p.Y+2),h.Time);
            h.Wait(()=>h.At.Action.Gesture,140);
            Check(h.At.Foot.Mode==TravelMode.Walking && !h.Actor.AwaitingLanding && !h.At.Climbing.HasValue &&
                !h.Actor.Rails.Active && !h.Actor.Booking.HasValue && !h.Space.Avoids(w.Windows[0].Target),
                $"airborne tap reacts after safe landing without blocking the window, climbing={climbing}");
            h.Wait(()=>!h.Actor.Touching,70);
        }
        var area=new DesktopArea(new Rect(0,0,1600,830),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route=Corridor.For(area,path,false);
        var group=new MeetingSpace();
        var library=new Library();
        var frames=new GreetingFrames(new RestFrames(library));
        int requests=0;
        var pet=new Walker(0,group,frames,()=>requests++,new Random(918)) {
            Trait=Temper.Lively,Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off)
        };
        group.Attach(pet);
        Performance At(double now)=>pet.Advance(route,path,default,false,.05,now);
        At(0);
        double origin=pet.X;
        for(int i=1;i<=80;i++) {
            var still=At(i*.05);
            if(still.Pose.Index!=0 || still.Extra!=null || still.Center!=origin)
                throw new Exception("idle frames advanced when all activity was off");
        }
        pet.Press(4.1);
        pet.ReleasePress();
        Check(!pet.Touching && requests==0,"cancelled press is silent");
        pet.Tap(origin,5);
        var first=frames.Next!;
        Check(first.Emotion is "E01.0" or "E02.0" or "E05.0" && At(5.7).Gesture && requests==1,
            "cold tap waits without repeated requests");
        frames.Store(first,Sample.Make(first));
        Check(At(5.8).Extra==first.Frame && At(6.35).Extra==first.Frame &&
            !At(7.5).Gesture && pet.X==origin,"late expression retains a visible beat with all activities off");
        pet.Tap(origin,8);
        var second=frames.Next!;
        Check(second!=first && requests==2 && At(8.2).Gesture,"only one new request for a different expression");
        pet.Trait=Temper.Calm;
        pet.Press(9);
        pet.ReleasePress();
        pet.Tap(origin,9);
        Check(frames.Next==second && requests==2,"repeated presses cannot change a pending tap");
        frames.Fail(second,new LoadError("offline",Problem.Connection));
        Check(frames.Next==null && !At(12).Gesture,"failed request cannot leave the character stuck");
        frames.Retry();
        pet.Tap(origin,13);
        Check(frames.RetryPending && At(13.5).Extra==first.Frame && !At(15.9).Gesture,
            "manual retry reopens a temporary failure while a cached picture can still play");
    }

    private static void CheckLevels()
    {
        var scene=Layout12();
        scene.Windows=[scene.Edge(101,1100,990,1210,380)];
        foreach(var jump in new[]{Intensity.Off,Intensity.High}) {
            var pet=new Hiker(scene,seed:437);
            pet.Actor.Options=new(false,8,Intensity.High,jump,Intensity.Off,Intensity.High);
            pet.Wait(()=>pet.At.Climbing.HasValue);
            Check(pet.At.Climbing?.Route.Exit?.Id==101,"reachable side with high jumps disabled, jump level "+Activity.Index(jump));
            pet.Actor.Options=pet.Actor.Options with {Climbing=Intensity.Off};
            pet.Tick();
            Check(!pet.At.Climbing.HasValue && pet.Actor.Rail==null,"switching climb off safely releases the guide");
        }
        var cache=new Library();
        var rest=new RestFrames(cache);
        rest.Store(rest.Seat,Sample.Make(rest.Seat));
        rest.Store(rest.Expressions[3],Sample.Make(rest.Expressions[3]));
        var seatedSmile=rest.SeatedSlot(Greeting.Smile)!;
        rest.Store(seatedSmile,Sample.Make(seatedSmile));
        int prior=-1;
        for(int level=0;level<=5;level++) {
            var cycle=new WalkCycle(0,new Random(72));
            int changes=0;
            Frame? previousPosture=null;
            for(int i=0;i<6000;i++) {
                var step=cycle.Advance(.1,true,rest,1,Activity.At(level));
                if(step.Extra!=previousPosture) changes++;
                previousPosture=step.Extra;
            }
            Check(level==0 ? changes==0 : changes>prior,$"idle expression frequency at level {level}");
            prior=changes;
        }
        foreach(int id in new[]{6,8,9})
            foreach(var slot in cache.Groups[id]) cache.Store(slot,Sample.Make(slot));
        // Hold every other activity at zero. Count entries into the visible mode,
        // not requests for a route, under identical geometry and random seeds.
        (double Walk,int Hop,int Window,int Rail) previous=default;
        for(int i=0;i<=5;i++) {
            var level=Activity.At(i);
            Check(Activity.Index(level)==i && new WalkOptions(true,Jumping:level).RailLevel==level,
                $"level {i} and legacy combined jump/rail mapping");
            double walk=0;
            int hop=0,window=0,rail=0;
            for(int layout=0;layout<4;layout++)
            for(int seed=415;seed<=417;seed++) {
                var w=Layout12();
                w.Windows=layout switch {
                    2=>[w.Edge(101,0,1220,3439,150)],
                    3=>[w.Edge(102,1100,306,1210,713)],
                    _=>[]
                };
                var h=new Hiker(w,seed:seed,images:cache);
                var off=Intensity.Off;
                h.Actor.Options=new(true,8,layout==0?level:off,layout is 1 or 2?level:off,off,layout==3?level:off);
                h.Tick();
                h.Drop(new Point(1103,1392));
                for(int frame=0;frame<12000;frame++) {
                    var before=h.At.Foot.Mode;
                    var r=h.Tick();
                    if(layout==3)RepeatVerticalTrip(w,r);
                    if(!h.Actor.CanWalk && h.Actor.Walked>0 ||
                       !h.Actor.CanJump && r.Foot.Mode is TravelMode.Skip or TravelMode.Prepare or TravelMode.Jump ||
                       !h.Actor.CanClimb && (r.Climbing.HasValue || h.Actor.Rail.HasValue) ||
                       h.Actor.Life.Decisions!=0)
                        throw new Exception($"disabled action at {layout}/{i} {r.Foot.Mode}");
                    if(r.Foot.Mode==before)continue;
                    if(r.Foot.Mode==TravelMode.Skip)hop++;
                    if(r.Foot.Mode==TravelMode.Jump)window++;
                    if(r.Foot.Mode==TravelMode.Climb)rail++;
                }
                walk+=h.Actor.Walked;
            }
            Console.WriteLine($"LEVEL {i} walk={walk:F1} hop={hop} window={window} rail={rail}");
            Check(i==0 ? walk+hop+window+rail==0 :
                walk>previous.Walk && hop>previous.Hop && window>previous.Window && rail>previous.Rail,
                $"independent walk, floor hop, ledge jump and climb rates at {i}");
            previous=(walk,hop,window,rail);
        }
    }
}
