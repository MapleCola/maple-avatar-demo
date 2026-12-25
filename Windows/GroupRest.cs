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

    internal void ResetGroupRest()
    {
        visitDeadline=0;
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
        if(InHome)return Inside(dt,now);
        if(!plan.StayOnFloor && !HeadingHome)return null;
        groupScale=path.Scale;
        groupAbove=path.AnchorY;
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
        if(options.Lifestyle==Intensity.Off || frames.Seat is not {} seat || hold && !keptSeat)
        {
            WakeIndoor();
            groupAge=0;
            groupSeated=false;
            return new(X,0,new Pose(0,right,0),null);
        }
        groupSeated=true;
        if(InHome)indoorMode=plan.Mode;
        if(InHome && (plan.Mode==DayMode.Rest || automaticVisit))
        {
            var picture=IndoorSleep(dt) ?? seat;
            return new(X,0,new Pose(0,right,0),picture,Perched:picture.Art!=4);
        }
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
            if(lid>=0 && frames.Expressions[lid].Frame is {Walkable:true} eyes)seat=eyes;
        }
        return new(X,0,new Pose(0,right,0),seat,Perched:true);
    }

    // Choose a pair once per sleep, not per blink, frame, or room resize.
    // A short glance uses the same posture and returns to the same eyelids.
    private int sleepLid;
    private double dozeAt,peekAt,closeAt;
    private void WakeIndoor()
    {
        if(dozeAt==0)return;
        frames.Rest.EndSleep();
        groupAge=dozeAt=peekAt=closeAt=0;
    }
    private Frame? IndoorSleep(double dt)
    {
        var rng=random??Random.Shared;
        if(dozeAt==0)dozeAt=2.5+2*rng.NextDouble();
        groupAge+=dt;
        if(groupAge<dozeAt)return null;
        if(peekAt==0)
        {
            sleepLid=rng.Next(2);
            frames.Rest.BeginSleep(sleepLid,rng.Next(2)==1);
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
