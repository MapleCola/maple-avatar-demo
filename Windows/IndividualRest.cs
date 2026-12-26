using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Walker
{
    // The next activity may interrupt a gesture. Keep only the visible
    // posture and the last piece of the step, never the partner or its plan.
    private double restStep,restLift,restDelay,recheckRest;
    private bool restProne,restNod,restAsleep;
    private int restEyes=-1;
    private Rect restDoor=Rect.Empty,restFloor;
    private double? restPlace,restSampleAt;
    private bool RestInterrupted=>Touching || PointerDown || FinishingDrop || AwaitingLanding ||
        options.Lifestyle==Intensity.Off || !InHome && Route.Platform.Window!=0;
    internal bool RestSleeping=>restAsleep && GroupSeated && !RestInterrupted &&
        (space.Plan.Mode==DayMode.Rest && (space.Plan.Automatic || InHome) ||
         space.Plan.Mode==DayMode.Free && InHome && automaticVisit);

    internal void RememberRestFinish(WalkResult result,double now)
    {
        if(RestInterrupted || result.Foot.Hold || result.OnPopup)
        {
            ClearRestFinish();
            WakeIndoor();
            return;
        }
        if(!space.Plan.Automatic)
        {
            // Switching to the manual outdoor row can leave the plan revision
            // unchanged. Its nodding cycle must not resume an old sleep.
            ClearRestFinish();
            if(!InHome && dozeAt>0)WakeIndoor();
            return;
        }
        if(space.Plan.Mode==DayMode.Rest)
        {
            if(InHome && (peekAt>0 || !GroupSeated))ClearRestFinish();
            return;
        }
        ClearRestFinish();
        var pose=result.Action;
        var body=pose.Extra?.Body;
        restProne=body?.Art==4;
        // An ordinary seated blink can use the same closed frame as a doze.
        // Carry the actual sleeping body, never a dream inset or a blink.
        if(body!=null && (Life.Current==BreakPose.Nap || Dozing && LastSitting && !GroupSeated && !InHome ||
           InHome && RestSleeping && peekAt>0 && closeAt==0))
            restEyes=SleepFaces.Identify(frames.Rest,body);
        if(InHome || restProne || LastSitting || restEyes>0)return;
        // Native transit and pointer jumps already own their landings.
        if(!PointerJumping)restLift=pose.Rise;
        if(lastStep!=now || pose.Pose.Index<3 || !CanWalk || Remaining<=0 || Reaction!=null)return;
        restStep=Remaining;
        if(space.Plan.HomeScreen==Route.Platform.Work)
            restDoor=HomeRoom.Bounds(space.Plan,Route.FloorArea);
    }

    private void ClearRestFinish()
    {
        restPlace=restSampleAt=null;
        restDoor=Rect.Empty;
        restDelay=restStep=restLift=recheckRest=0;
        restProne=restNod=false;
        restEyes=-1;
    }

    // A doorway is an opportunity on this stride, never a new destination.
    // Take at most one look at the stairs. A later reveal is not an invitation.
    private double RestStepEnd()
    {
        var end=Route.Clamp(X+(right ? restStep:-restStep));
        if(!restDoor.IsEmpty && restDoor.Bottom>=Route.Platform.Floor-.5 &&
           restDoor==HomeRoom.Bounds(space.Plan,Route.FloorArea) &&
           space.Plan.HomeScreen==Route.Platform.Work &&
           (right ? 1:-1)*(restDoor.Left+restDoor.Width*.5-X)>0)
        {
            var door=HomeRoom.Door(restDoor,X);
            if(door>=Math.Min(X,end) && door<=Math.Max(X,end))return door;
        }
        restDoor=Rect.Empty;
        return end;
    }

    private bool TryRestRoom(double now)
    {
        var room=restDoor;
        restDoor=Rect.Empty;
        if(room.IsEmpty || room!=HomeRoom.Bounds(space.Plan,Route.FloorArea) ||
           space.Plan.HomeScreen!=Route.Platform.Work || X!=HomeRoom.Door(room,X) || groupScene is not {} scene ||
           Occluded || PassingBehind || PartialCover!=0 || frames.Seat==null ||
           !scene.CachedClear(RestFootprint(X),now))return false;
        int seats=0;
        for(int i=0;i<HomeRoom.Seats;i++)
            if(!Occupied(Route.Platform.Work,i) && scene.CachedClear(HomeRoom.Zone(room,i),now))
                seats|=1<<i;
        if(seats!=0)EnterRoom(room,X,seats);
        return InHome;
    }

    private Rect RestFootprint(double x)
    {
        var spot=Spot();
        double radius=spot.Radius,above=spot.Above;
        if(frames.Rest.Prone is {Duplicate:null,Frame:{Walkable:true} prone})
        {
            var b=prone.Bounds;
            radius=Math.Max(radius,Math.Ceiling(Math.Max(150-b.X,b.X+b.Width-150)*groupScale)+Route.Dpi);
            above=Math.Max(above,Math.Ceiling((200-b.Y)*groupScale));
        }
        return new(x-radius,Route.Platform.Floor-above,2*radius,above);
    }

    // Reserve a resting footprint, not a stretch of the path. A passer can
    // cross a sleeper, then settle in the first free gap beyond that body.
    private double ChooseRestPlace(double now)
    {
        if(groupScene is not {} scene || !CanWalk || peekAt>0 || restEyes>0)return X;
        var body=RestFootprint(X);
        double radius=body.Width*.5;
        double left=Route.Left+radius,end=Route.Right-radius;
        if(left>end)return X;
        bool exposed=Route.Platform.Work.Contains(body) && scene.CachedClear(body,now);
        if(exposed && (LastSitting || restProne || GroupSeated))return X;

        Span<(double X,double Gap,bool Seeking)> neighbours=stackalloc (double,double,bool)[MeetingSpace.MaxPets];
        int count=0;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.InTransit || p.InHome || !Route.Aligned(p.Route))continue;
            double at=p.restPlace??p.X;
            var other=p.RestFootprint(at);
            bool seeking=!exposed && p.restPlace==null && p.CanWalk && !p.GroupSeated &&
                p.restEyes<=0 && !scene.CachedClear(new Rect(at,other.Top,1,other.Height),now);
            neighbours[count++]=(at,radius+other.Width*.5+2*Route.Dpi,seeking);
        }
        neighbours=neighbours[..count];
        double best=X,score=-1;
        void Consider(double x,ReadOnlySpan<(double X,double Gap,bool Seeking)> others)
        {
            if(x<left || x>end || score>=1 && Math.Abs(x-X)>=Math.Abs(best-X))return;
            double clearance=1;
            foreach(var other in others)
            {
                double distance=Math.Abs(x-other.X);
                // Let a nearer masked friend take a nearby opening instead
                // of crossing the whole screen to claim it a callback sooner.
                if(other.Seeking && distance+radius<Math.Abs(x-X))return;
                clearance=Math.Min(clearance,distance/other.Gap);
            }
            // A masked walker never crowds a friend into the only opening.
            // If already exposed, improve unavoidable overlap only locally.
            if(clearance<1 && (!exposed || Math.Abs(x-X)>3*radius) ||
               clearance<score || clearance==score && Math.Abs(x-X)>=Math.Abs(best-X))return;
            var patch=new Rect(x-radius,body.Top,body.Width,body.Height);
            if(x==X ? !exposed:!Route.Platform.Work.Contains(patch) || !scene.CachedClear(patch,now))return;
            score=clearance;
            best=x;
        }

        Consider(Math.Clamp(X,left,end),neighbours);
        if(score>=1)return best;
        // Test exact neighbours and screen edges. A fixed grid alone can
        // miss a gap only a few pixels wider than the seated silhouette.
        foreach(var other in neighbours)
        {
            Consider(other.X-other.Gap,neighbours);
            Consider(other.X+other.Gap,neighbours);
        }
        Consider(left,neighbours);
        Consider(end,neighbours);
        double step=Math.Max(12*Route.Dpi,(end-left)/96);
        for(int i=1;i<=96;i++)
        {
            double distance=i*step;
            if(score>=1 && distance>=Math.Abs(best-X) || X-distance<left && X+distance>end)break;
            double delta=right ? distance:-distance;
            Consider(X+delta,neighbours);
            Consider(X-delta,neighbours);
        }
        return best;
    }

    private Performance RestWalk(WalkTrack path,double goal,double dt,double now)
    {
        WakeIndoor();
        groupSeated=false;
        groupAge=0;
        restProne=false;
        restEyes=-1;
        right=goal>X;
        double old=X;
        X=stride.Walk(X,goal,path.TravelScale,dt,Tempo.Fps);
        if(old!=X)lastStep=now;
        Remaining=Math.Abs(goal-X);
        return new(X,0,new Pose(3+stride.Index,right,0),null);
    }

    private Performance IndividualRest(WalkTrack path,WalkStep step,double dt,double now)
    {
        var plan=space.Plan;
        pause=bout=Remaining=0;
        if(RestInterrupted)
        {
            ClearRestFinish();
            WakeIndoor();
            return GroupPose(plan,dt,true);
        }
        // Selecting rest can wake the idle clock on this very tick. A nap
        // already in progress keeps its footing and skips the settling walk.
        if(restEyes>0)
        {
            restPlace=X;
            restFloor=Route.Platform.Work;
            recheckRest=now+2.5;
            return GroupPose(plan,dt,false);
        }
        if(space.Moving || step.Waking)return GroupPose(plan,dt,true);
        if(restLift>0 && !Occluded && !PassingBehind)
        {
            restLift=Math.Max(0,restLift-dt*250*Route.Dpi);
            return new(X,restLift,new Pose(0,right,0),null);
        }
        restLift=0;
        if(restStep>0 && CanWalk)
        {
            double end=RestStepEnd();
            if(end!=X)
            {
                int frame=stride.Index;
                var walking=RestWalk(path,end,Math.Min(dt,1/Tempo.Fps),now);
                restStep=frame!=stride.Index ? 0:Remaining;
                return walking;
            }
            restStep=0;
        }
        if(!restDoor.IsEmpty && CanWalk && TryRestRoom(now))return Inside(dt,now);
        restStep=0;
        restDoor=Rect.Empty;
        // On launch the last few walkers may not even have a route yet.
        // Observe one drawing before choosing a new place. Never wait for
        // a slow load or move anybody who already has a place to sleep.
        if(!restPlace.HasValue && !GroupSeated && !LastSitting && !restProne &&
           space.Registered>1 && (restSampleAt??=now)==now)return new(X,0,new Pose(0,right,0),null);
        bool covered=Occluded || PassingBehind || PartialCover!=0;
        if(!restPlace.HasValue || restFloor!=Route.Platform.Work || !CanWalk && restPlace!=X ||
           now>=recheckRest && covered && restPlace==X)
        {
            restFloor=Route.Platform.Work;
            restPlace=ChooseRestPlace(now);
            recheckRest=now+2.5;
            if(!GroupSeated && !LastSitting && !restProne)
            {
                restDelay=.2+1.6*(random??Random.Shared).NextDouble();
                restNod=restDelay is >=.8 and <=1.5 && plan.UseFaceEmotes &&
                    frames.Rest.ReactionFace(8)!=null;
            }
        }
        double goal=Route.Clamp(restPlace.Value);
        restPlace=goal;
        if(goal!=X)return RestWalk(path,goal,dt,now);
        if(restDelay>0)
        {
            restDelay-=dt;
            var nod=restNod && plan.UseFaceEmotes && !covered ? frames.Rest.ReactionFace(8):null;
            return new(X,0,new Pose(0,right,0),nod);
        }
        return GroupPose(plan,dt,false);
    }
}
