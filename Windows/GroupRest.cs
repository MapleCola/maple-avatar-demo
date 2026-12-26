using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Walker
{
    private readonly record struct SeatSpot(int Lane,double X,double Radius,double Above,bool Fixed);
    private double groupScale,groupAbove,groupAge;
    private bool groupSeated;
    private DayMode indoorMode;
    internal bool GroupSeated=>groupSeated && Ready && !InTransit && !FinishingDrop &&
        !space.IsHeld(this) && options.Lifestyle!=Intensity.Off && (space.Plan.StayOnFloor || InHome);

    private bool waitingAfterRest;
    private bool ReadyToLeaveRest=>indoors==IndoorPhase.Sitting && indoorMode==DayMode.Rest &&
        GroupSeated && CanWalk && guestSeconds==0;

    // The first walker to observe the change sets everyone's clock before
    // any seats are cleared. Use each bench's own elapsed time, since even
    // neighbours on the same deck may have arrived minutes apart.
    private void StaggerWake()
    {
        Span<int> lanes=stackalloc int[MeetingSpace.MaxPets];
        int count=0;
        for(int i=0;i<lanes.Length;i++)
            if(space.At(i) is {ReadyToLeaveRest:true} p && p.roomWork==roomWork)lanes[count++]=i;
        if(count<2)return;
        var rng=random??Random.Shared;
        rng.Shuffle(lanes[..count]);
        double delay=0;
        for(int i=0;i<count;i++)
        {
            var p=space.At(lanes[i])!;
            delay+=.18+.14*rng.NextDouble();
            p.guestSeconds=p.elapsed+delay;
            p.waitingAfterRest=true;
        }
    }

    internal void ResetGroupRest()
    {
        workday=default;
        ResetVideo();
        visitDeadline=0;
        if(space.Plan is {Automatic:true,Mode:DayMode.Free,HomeVisible:true} && ReadyToLeaveRest &&
           !HomeRoom.Bounds(space.Plan,Route.FloorArea).IsEmpty)StaggerWake();
        if(space.Plan is {Automatic:true,Mode:DayMode.Rest})
        {
            if(groupSeated && (!InHome || space.Plan.HomeVisible))return;
        }
        else ClearRestFinish();
        // Changing the chosen side also revises the plan. Moving an
        // occupied house alone is not a fresh invitation or wake-up.
        if(InHome && groupSeated && space.Plan.HomeVisible && indoorMode==space.Plan.Mode &&
           indoorMode is DayMode.Rest or DayMode.Work)return;
        WakeIndoor();
        workProne=null;
        groupSeated=false;
        groupAbove=groupScale=groupAge=0;
    }

    // Keep the full walking clearance, including a wider seated accessory.
    // The upper edge is measured from the foot, without the jump padding.
    private SeatSpot Spot()
    {
        double radius=Route.Radius,above=groupAbove>0 ? groupAbove:2*radius;
        if(groupScale>0 && options.Lifestyle!=Intensity.Off && frames.Seat is {} seat)
        {
            var b=seat.Bounds;
            radius=Math.Min((Route.Right-Route.Left)*.5,
                Math.Max(radius,Math.Ceiling(Math.Max(150-b.X,b.X+b.Width-150)*groupScale)+Route.Dpi));
            above=Math.Ceiling((200-b.Y)*groupScale);
        }
        return new(Lane,X,radius,above,!CanWalk);
    }

    // Every walker sees the same physical order, even with sparse lanes.
    // A stationary walker divides the floor into two reachable intervals.
    private double GroupGoal(ActivityPlan plan,bool strolling,out double reachable,out bool queue)
    {
        // Only the individual visitor is walking. It may pass friends
        // without moving their seats. UpdateHouseVisit checks the door.
        if(HeadingHome && WalkThrough)
        {
            var room=HomeRoom.Bounds(plan,Route.FloorArea);
            queue=true;
            return reachable=room.IsEmpty ? X:Route.Clamp(HomeRoom.Door(room,X));
        }
        queue=false;
        Span<SeatSpot> line=stackalloc SeatSpot[MeetingSpace.MaxPets];
        int count=0;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            if(space.At(i) is not {Ready:true,InTransit:false,InHome:false} peer || space.IsHeld(peer) ||
               !Route.Aligned(peer.Route)) continue;
            var spot=peer.Spot();
            int j=count++;
            while(j>0 && (line[j-1].X>spot.X || line[j-1].X==spot.X && line[j-1].Lane<spot.Lane))
            {
                line[j]=line[j-1];
                j--;
            }
            line[j]=spot;
        }
        int start=0,end=count,index=-1;
        double left=Route.Left,rightEdge=Route.Right;
        for(int i=0;i<count;i++)
        {
            var p=line[i];
            if(p.Lane==Lane) index=i;
            else if(p.Fixed)
            {
                if(index<0) {start=i+1;left=Math.Max(left,p.X+p.Radius);}
                else {end=i;rightEdge=Math.Min(rightEdge,p.X-p.Radius);break;}
            }
        }
        if(index<0 || left>=rightEdge) return reachable=X;
        line=line[start..end];
        index-=start;
        double radius=line[index].Radius,total=0;
        foreach(var p in line)total+=2*p.Radius;
        double free=rightEdge-left-total;
        double goal;
        bool home=HeadingHome || !strolling && plan.Mode is DayMode.Work or DayMode.Rest;
        var house=home ? HomeRoom.Bounds(plan,Route.FloorArea):Rect.Empty;
        // Once dragged away from the corner the room can be approached
        // from either end. Do not send a queue through a stationary pet.
        if(!house.IsEmpty && house.Left<rightEdge && house.Right>left)
        {
            queue=true;
            double door=HomeRoom.Door(house,X);
            goal=Route.Clamp(door);
            if(AtDoor(house,goal))
            {
                if(!HeadingHome)EnterRoom(house,door);
                return reachable=X;
            }
        }
        else if(free<0)
        {
            // Even touching bodies cannot fit. Preserve the centre order
            // and spread the unavoidable overlap across this interval.
            double span=rightEdge-left-line[0].Radius-line[^1].Radius;
            double offset=radius-line[0].Radius;
            for(int i=0;i<index;i++)offset+=2*line[i].Radius;
            goal=span<=0 || line.Length==1 ? (left+rightEdge)*.5 :
                left+line[0].Radius+span*offset/(span-free);
            // A large neighbour can have less room to approach an edge.
            // Preserve the order even where the individual clamps differ.
            double low=Route.Left,high=Route.Right;
            for(int i=0;i<=index;i++)low=Math.Max(low,Route.Left+line[i].Radius);
            for(int i=index;i<line.Length;i++)high=Math.Min(high,Route.Right-line[i].Radius);
            goal=Math.Clamp(goal,low,Math.Max(low,high));
        }
        else if(strolling)
        {
            double low=left+radius,high=rightEdge-radius;
            if(index>0)low=Math.Max(low,line[index-1].X+line[index-1].Radius+radius);
            if(index+1<line.Length)high=Math.Min(high,line[index+1].X-line[index+1].Radius-radius);
            // Two approaching walkers can turn back into free space instead
            // of standing nose to nose until their separate home times.
            double room=20*Route.Dpi;
            if(right && X>=high-.001 && X-low>room || !right && X<=low+.001 && high-X>room)right=!right;
            goal=right ? Math.Max(X,high):Math.Min(X,low);
        }
        else
        {
            double gap=Math.Min(6*Route.Dpi,free/Math.Max(1,line.Length-1));
            total+=gap*(line.Length-1);
            double offset=radius;
            for(int i=0;i<index;i++)offset+=2*line[i].Radius+gap;
            double margin=Math.Min(10*Route.Dpi,(rightEdge-left-total)*.5);
            if(plan.Mode==DayMode.Video && plan.Target is {} video)
                goal=VideoSeat(line,index,left,rightEdge,video.Frame,total,offset,gap);
            else goal=offset+(plan.HomeSide<0 ? left+margin:rightEdge-margin-total);
        }
        goal=Route.Clamp(goal);
        reachable=goal;
        // Never advance through a neighbour who is still making room.
        if(goal<X && index>0)
        {
            var p=line[index-1];
            reachable=Math.Max(goal,Math.Min(X,p.X+(free<0 ? 0:p.Radius+radius)));
        }
        if(goal>X && index+1<line.Length)
        {
            var p=line[index+1];
            reachable=Math.Min(goal,Math.Max(X,p.X-(free<0 ? 0:p.Radius+radius)));
        }
        return free<0 && reachable==X ? X:goal;
    }

    // Split the ordered row into left, below and right. When there isn't
    // enough visible room, wait under the window's existing clipping mask.
    private double VideoSeat(ReadOnlySpan<SeatSpot> line,int index,double left,double rightEdge,
        Rect frame,double total,double offset,double gap)
    {
        double middle=frame.Left+frame.Width*.5;
        double origin=Math.Clamp(middle-total*.5,left,Math.Max(left,rightEdge-total));
        if(frame.Right<=left || frame.Left>=rightEdge || frame.Top>=Route.Platform.Floor ||
           frame.Left<=left && frame.Right>=rightEdge)
            return origin+offset;
        Span<double> prefix=stackalloc double[MeetingSpace.MaxPets+1];
        Span<int> blocked=stackalloc int[MeetingSpace.MaxPets+1];
        prefix[0]=blocked[0]=0;
        int n=line.Length;
        double below=origin+offset,destination=below;
        int bestHidden=n+1;
        // There are at most 28 partitions for a group of six. This is
        // independent of callback order, speed and walking direction.
        // Try touching clearances only when that reveals another pet.
        for(int pass=0;pass<2 && bestHidden>0;pass++)
        {
            double clearance=pass==0 ? 4*Route.Dpi:0;
            if(pass==1)
            {
                offset-=index*gap;
                total-=(n-1)*gap;
                gap=0;
            }
            for(int i=0;i<n;i++)
            {
                prefix[i+1]=prefix[i]+line[i].Radius*2+gap;
                blocked[i+1]=blocked[i]+(frame.Bottom+clearance>Route.Platform.Floor-line[i].Above ? 1:0);
            }
            if(blocked[n]==0)return below;
            int bestBalance=int.MaxValue,previousHidden=bestHidden;
            for(int a=0;a<=n;a++)
            for(int b=a;b<=n;b++)
            {
                int hidden=blocked[b]-blocked[a];
                int balance=Math.Abs(a-(n-b));
                if(hidden>=previousHidden || hidden>bestHidden || hidden==bestHidden && balance>=bestBalance)continue;
                double baseMiddle=Math.Clamp(middle-(prefix[b]-prefix[a]-gap)*.5-prefix[a],
                    left,Math.Max(left,rightEdge-total));
                double baseLeft=frame.Left-clearance-prefix[a]+gap;
                double baseRight=frame.Right+clearance-prefix[b];
                if(a<b)
                {
                    baseLeft=Math.Min(baseLeft,baseMiddle);
                    baseRight=Math.Max(baseRight,baseMiddle);
                }
                if(a>0 && baseLeft<left || b<n && baseRight+total>rightEdge)continue;
                bestHidden=hidden;
                bestBalance=balance;
                destination=offset+(index<a ? baseLeft:index>=b ? baseRight:baseMiddle);
            }
        }
        return destination;
    }

    private Performance? GroupAct(WalkTrack path,WalkStep step,bool idle,double dt,double now)
    {
        var plan=space.Plan;
        if(plan.Automatic && plan.Mode==DayMode.Work)return Workday(path,step,idle,dt,now);
        if(InHome)return Inside(dt,now);
        if(!plan.StayOnFloor && !HeadingHome)return null;
        groupScale=path.Scale;
        groupAbove=path.AnchorY;
        if(plan.Automatic && plan.Mode==DayMode.Rest)return IndividualRest(path,step,dt,now);
        if(AutomaticVideo)return VideoAudience(plan,step,dt,now);
        bool video=plan.Mode==DayMode.Video;
        bool strolling=plan.Mode==DayMode.Rest && !plan.Gathering(now,Lane);
        bool hold=step.Waking || space.Moving || PointerDown || FinishingDrop || AwaitingLanding ||
            Route.Platform.Window!=0 || video && plan.Target is not {Frame.Width:>0,Frame.Height:>0};
        double goal=X,next=X;
        bool queue=false;
        if(CanWalk && !hold && !(strolling && idle))
            goal=GroupGoal(plan,strolling,out next,out queue);
        if(InHome)return Inside(dt,now);
        pause=bout=0;
        Remaining=Math.Abs(goal-X);
        if(Remaining>.001 || queue || strolling && !idle && CanWalk && !hold)
        {
            groupSeated=false;
            groupAge=standing=0;
            if(Math.Abs(next-X)<=.001)return new(X,0,new Pose(0,right,0),null);
            right=next>X;
            double before=stride.Distance;
            X=stride.Walk(X,next,path.TravelScale,strolling ? dt*.65:dt,Tempo.Fps);
            if(stride.Distance>before)lastStep=now;
            Remaining=Math.Abs(goal-X);
            return new(X,0,new Pose(3+stride.Index,right,0),null);
        }
        if(!hold)
        {
            if(video && plan.Target is {} area) right=X<area.Frame.Left+area.Frame.Width*.5;
            else right=plan.HomeSide<0;
        }
        return GroupPose(plan,dt,hold);
    }

    private Performance GroupPose(ActivityPlan plan,double dt,bool hold)
    {
        bool keptSeat=GroupSeated || plan.Mode==DayMode.Video && plan.Target==null && LastSitting;
        bool individual=plan.Automatic && plan.Mode==DayMode.Rest;
        bool bedtime=individual || InHome && (plan.Mode==DayMode.Rest || automaticVisit);
        var basis=bedtime && frames.Rest.Seat is not {Fallback:false,Error:null} ? null:frames.Seat;
        // A prone nap can continue while the unrelated seated image is
        // unavailable. Once asleep, keep the selected posture for glances.
        // While waiting to leave, open the eyes without sitting up in unison.
        bool keepProne=bedtime ? (peekAt>0 ? sleepProne:individual && restProne)
                               : waitingAfterRest && !LastSitting;
        if(keepProne &&
           frames.Rest.Prone is {Fallback:false,Error:null,Frame:{Walkable:true,Art:4,Expression:0} lying})
            basis=lying;
        if(options.Lifestyle==Intensity.Off || basis==null || hold && !keptSeat)
        {
            WakeIndoor();
            groupAge=0;
            groupSeated=false;
            return new(X,0,new Pose(0,right,0),null);
        }
        groupSeated=true;
        if(InHome)indoorMode=plan.Mode;
        if(bedtime)
        {
            var picture=IndoorSleep(dt,individual) ?? basis;
            sleepPicture=SleepPortrait(picture);
            restAsleep=SleepFaces.Identify(frames.Rest,sleepPicture) is 1 or 2;
            return new(X,0,new Pose(0,right,0),picture,Perched:picture.Art!=4);
        }
        restAsleep=false;
        sleepPicture=null;
        if(InHome && plan.Mode==DayMode.Work && !placedByHand)
        {
            // Working pets stay awake. Pick once, using only the existing
            // neutral portrait, never requesting a sleeping expression.
            var prone=frames.Rest.Prone;
            bool ready=prone is {Duplicate:null,Frame:{Walkable:true,Art:4,Expression:0}};
            workProne??=ready && (random??Random.Shared).Next(2)==0;
            if(workProne==true && ready)return new(X,0,new Pose(0,right,0),prone.Frame);
        }
        // Each pet nods at its own pace, using only cached seated eyes.
        if(plan.Mode==DayMode.Rest)
        {
            double period=5.8+Lane*.9;
            groupAge=(groupAge+dt)%period;
            int lid=groupAge<.5 ? 0:groupAge<period-1.2 ? 1:groupAge<period-.8 ? 2:-1;
            if(lid>=0 && frames.Expressions[lid].Frame is {Walkable:true} eyes)basis=eyes;
        }
        return new(X,0,new Pose(0,right,0),basis,Perched:basis.Art!=4);
    }

    // Choose a pair once per sleep, not per blink, frame, or room resize.
    // A short glance uses the same posture and returns to the same eyelids.
    private int sleepLid;
    private bool sleepProne;
    private Frame? sleepPicture;
    private double dozeAt,peekAt,closeAt;
    private void WakeIndoor()
    {
        restAsleep=false;
        sleepPicture=null;
        if(dozeAt==0)return;
        frames.Rest.EndSleep();
        sleepProne=false;
        groupAge=dozeAt=peekAt=closeAt=0;
    }

    private Frame? SleepPortrait(Frame picture)
    {
        if(peekAt==0 || closeAt>0 || picture.Expression==0)return null;
        if(!InHome)return picture;
        // AtBench draws the cached crop. A distant effect on either the
        // awake or sleeping image must not turn identical eyes into a dream.
        var neutral=picture.Art==4 ? frames.Rest.Prone:frames.Rest.Seat;
        if(neutral is not {Fallback:false,Error:null,Frame:{} awake})return null;
        var portrait=IndoorPortrait.Fit(picture);
        return portrait.Fingerprint==IndoorPortrait.Fit(awake).Fingerprint ? null:portrait;
    }

    // A missing face can fall back to different eyelids. Check the picture
    // already used, including the room's final crop, without advancing it.
    private int VisibleSleepLid()
    {
        if(!RestSleeping || Occluded || PassingBehind || PartialCover!=0 || Reaction!=null ||
           PointerJumping || LedgeEngaged ||
           InHome && (RoomLost || HomeRoom.Bounds(space.Plan,Route.FloorArea).IsEmpty))return -1;
        return SleepFaces.Identify(frames.Rest,sleepPicture);
    }

    // Sample only when a new sleep begins. Mixed faces need no preference.
    private int CommonSleepLid()
    {
        int count=0,common=-1;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            if(space.At(i) is not {} peer || peer==this ||
               peer.Route.Platform.Work!=Route.Platform.Work)continue;
            int lid=peer.VisibleSleepLid();
            if(lid<1)continue;
            if(count>0 && lid!=common)return -1;
            common=lid;
            count++;
        }
        return count>=2 ? common:-1;
    }

    private Frame? IndoorSleep(double dt,bool individual)
    {
        var rng=random??Random.Shared;
        if(dozeAt==0)
        {
            // Manual nods also use groupAge. Start a fresh clock here, or
            // keep a sleeping face even when the first resumed tick has dt=0.
            bool continuing=individual && restEyes>0;
            dozeAt=continuing ? .001:2.5+2*rng.NextDouble();
            groupAge=continuing ? dozeAt:0;
        }
        groupAge+=dt;
        if(groupAge<dozeAt)return null;
        if(peekAt==0)
        {
            (sleepLid,sleepProne)=frames.Rest.SleepFaces.Pick(frames.Rest,rng,
                individual ? restEyes:-1,individual && restProne,InHome,CommonSleepLid());
            frames.Rest.BeginSleep(sleepLid,sleepProne);
            restEyes=-1;
            peekAt=groupAge+60+120*rng.NextDouble();
        }
        if(groupAge>=peekAt)
        {
            if(closeAt==0)closeAt=groupAge+.45+.45*rng.NextDouble();
            else if(groupAge>=closeAt)
            {
                closeAt=0;
                peekAt=groupAge+60+120*rng.NextDouble();
            }
        }
        return frames.Rest.Sleeping(sleepLid,closeAt>0);
    }
}
