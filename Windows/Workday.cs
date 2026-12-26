using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Walker
{
    // A workplace is a small neighbourhood of a safe foot position, not a
    // window or handle. Only a blocked position can move the neighbourhood.
    private struct WorkState
    {
        public double? Centre,Goal,Previous,Alternative;
        public double SeekingSince,OfferAt,InspectAt,BlockedAt,Wait,Started,Until,AnswerAt;
        public bool Clear,Relocating,LookRight,ConsideredHouse;
        public int Greeting,Answer,LastFriend,Hops;
        public double LaunchAt,Height,NextSeries,NextRise,RoomHeldUntil,LastOffer;
        public WorkPose Pose;
    }
    private enum WorkPose { Quiet, Stand, Stretch, Rise, Breathe, Bounce, Smile, Wink }
    private WorkState workday;

    private Rect WorkSpan(double x,double to)
    {
        var spot=Spot();
        double above=Math.Max(spot.Above,groupAbove);
        return new(Math.Min(x,to)-spot.Radius,Route.Platform.Floor-above,
            Math.Abs(to-x)+2*spot.Radius,above);
    }

    private bool WorkClear(Rect area,double now)=>
        Route.Platform.Work.Contains(area) && groupScene?.CachedClear(area,now)==true;

    private double WorkRadius()
    {
        // The walking box includes a rim outside the pixels. Keep the full
        // box against windows. Between friends keep both the walking
        // and sitting silhouettes with a small margin on either side.
        double radius=InHome && landingRadius>0 ? landingRadius:Route.Radius;
        if(groupScale==0 || options.Lifestyle==Intensity.Off || frames.Seat is not {} seat)return radius;
        var b=seat.Bounds;
        double seatRadius=Math.Ceiling(Math.Max(150-b.X,b.X+b.Width-150)*groupScale);
        return Math.Max(radius-6*Route.Dpi,seatRadius+Route.Dpi);
    }

    // A passing friend can cross the house. When choosing a place to stop,
    // allow for an occupied chair only if the silhouettes can overlap.
    private (double Centre,double Radius)? WorkObstacle(Walker p)
    {
        // An in-place hop returns to this exact patch of ground.
        if(p.InTransit && p.workday.Pose!=WorkPose.Bounce)return null;
        if(p.InHome)
        {
            if(p.roomWork!=Route.Platform.Work)return null;
            if(p.indoors is IndoorPhase.Sitting or IndoorPhase.Standing)
            {
                var zone=HomeRoom.Zone(p.room,p.IndoorSeat);
                if(zone.Bottom<=Route.Platform.Floor-Spot().Above || zone.Top>=Route.Platform.Floor)return null;
                return (zone.Left+zone.Width*.5,zone.Width*.5);
            }
            // During a descent only the chosen outdoor stopping point is taken.
            if(p.workday.Goal==null || p.indoors is not (IndoorPhase.Down or IndoorPhase.Exit))return null;
        }
        else if(!Route.Aligned(p.Route))return null;
        return (p.workday.Goal ?? p.X,p.WorkRadius());
    }

    // Friends crossing the path in between remain free to pass.
    private bool WorkSpace(double x,Walker? leaving=null)
    {
        double radius=WorkRadius();
        foreach(var p in new Passage.Neighbours(this))
            if(p!=leaving && WorkObstacle(p) is {} spot &&
               Math.Abs(x-spot.Centre)+.001<radius+spot.Radius)return false;
        return true;
    }

    // When every full space is taken, an outside edge can still reveal
    // most of a hidden walker. Leave all masks intact. This is not enough
    // room to offer a gesture, start a walk or invite a friend.
    private bool WorkEdge(double x,double now)
    {
        var body=WorkSpan(x,x);
        double width=body.Width*.75;
        if(Math.Abs(body.Left-Route.Left)<.001)return WorkClear(new(body.Left,body.Top,width,body.Height),now);
        return Math.Abs(body.Right-Route.Right)<.001 && WorkClear(new(body.Right-width,body.Top,width,body.Height),now);
    }

    // Free stopping interval between neighbours. Window masks are
    // checked independently over the full walk box, never relaxed here.
    private (double Left,double Right) WorkGap(double x)
    {
        double edge=Spot().Radius,radius=WorkRadius();
        double left=Route.Left+edge,right=Route.Right-edge;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(WorkObstacle(p) is not {} spot)continue;
            if(spot.Centre<x)left=Math.Max(left,spot.Centre+spot.Radius+radius);
            else right=Math.Min(right,spot.Centre-spot.Radius-radius);
        }
        return (left,right);
    }

    // If a wider friend is still behind a window, prefer a nearby gap
    // only the smaller walker can use. Stay in the same clear margin.
    private double WorkPocket(double x,double now)
    {
        if(InHome || workday.Clear)return x;
        double radius=WorkRadius(),wider=radius;
        foreach(var p in new Passage.Neighbours(this))
            if(!p.InHome && !p.InTransit && Route.Aligned(p.Route) && p.CanWalk &&
                p.workday.Goal==null && p.WorkRadius()>wider && !WorkClear(p.WorkSpan(p.X,p.X),now))
                wider=p.WorkRadius();
        if(wider<=radius)return x;
        double extra=2*(wider-radius);
        var gap=WorkGap(x);
        if(gap.Right-gap.Left<extra)return x;
        bool Small(double point)
        {
            var free=WorkGap(point);
            return point>=free.Left && point<=free.Right && free.Right-free.Left<extra &&
                WorkClear(WorkSpan(x,point),now);
        }
        double edge=x<Route.Center ? Route.Left+Spot().Radius:Route.Right-Spot().Radius;
        if(Small(edge))return edge;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(WorkObstacle(p) is not {} spot)continue;
            double space=radius+spot.Radius;
            double point=x<Route.Center ? spot.Centre+space:spot.Centre-space;
            if(Small(point))return point;
        }
        return x;
    }

    private double? WorkLanding(double now)
    {
        double radius=Spot().Radius;
        double left=Route.Left+radius,end=Route.Right-radius;
        if(left>end || groupScene==null)return null;
        // Scan only on entry or sustained cover. Include both outer edges,
        // even for a single narrow space next to a maximized window.
        double step=Math.Max(12*Route.Dpi,(end-left)/144);
        double? found=null;
        for(int n=0;n<=145;n++)
        {
            double a=Math.Max(left,X-n*step),b=Math.Min(end,X+n*step);
            if(a<=end && WorkClear(WorkSpan(a,a),now) && WorkSpace(a)){found=a;break;}
            if(b>=left && b!=a && WorkClear(WorkSpan(b,b),now) && WorkSpace(b)){found=b;break;}
            if(a<=left && b>=end)break;
        }
        // A narrow gap can fall between samples. Check the exact edges
        // of occupied spots too. When both fit in the same small space,
        // keep the larger opening toward the window for another friend.
        foreach(var p in new Passage.Neighbours(this))
        {
            if(WorkObstacle(p) is not {} spot)continue;
            double centre=spot.Centre;
            double gap=WorkRadius()+spot.Radius;
            for(int side=-1;side<=1;side+=2)
            {
                double edge=centre+side*gap;
                if(found is {} x && (Math.Abs(edge-x)>1.9*radius ||
                    Math.Abs(edge-Route.Center)<=Math.Abs(x-Route.Center)))continue;
                if(WorkSpace(edge) && WorkClear(WorkSpan(found ?? edge,edge),now))return WorkPocket(edge,now);
            }
        }
        if(found.HasValue)return WorkPocket(found.Value,now);
        if(InHome || workday.Clear || WorkEdge(X,now))return null;
        double near=X>Route.Center ? end:left;
        double far=X>Route.Center ? left:end;
        if(WorkSpace(near) && WorkEdge(near,now))return near;
        return WorkSpace(far) && WorkEdge(far,now) ? far:null;
    }

    private void LocateAtWork(double now)
    {
        bool first=!workday.Centre.HasValue;
        workday.Centre??=X;
        if(now<workday.InspectAt)return;
        workday.InspectAt=now+.32;
        double since=workday.SeekingSince;
        workday.SeekingSince=0;
        workday.Clear=WorkClear(InHome ? HomeRoom.Zone(room,IndoorSeat):WorkSpan(X,X),now);
        // When no space was available at arrival, a later opening can
        // relieve a stationary overlap even if this foot is now visible.
        if(workday.Clear && (InHome || WorkSpace(X)))
        {
            workday.Alternative=null;
            return;
        }
        if(!CanWalk || InHome && placedByHand)return;
        // A new cover masks immediately. Wait before leaving a settled
        // spot, and recheck the very same alternative after the wait.
        if(!first && workday.Alternative is {} candidate)
        {
            if(now-workday.BlockedAt<1.8)return;
            if(WorkSpace(candidate) && (WorkClear(WorkSpan(candidate,candidate),now) ||
                !InHome && WorkEdge(candidate,now)))
            {
                MoveWorkplace(candidate);
                if(InHome)StartLeaving(false);
                return;
            }
        }
        double? next=WorkLanding(now);
        if(first && !InHome && next is {} initial)MoveWorkplace(initial);
        else
        {
            workday.Alternative=next;
            workday.BlockedAt=now;
            if(next==null)
            {
                if(!InHome && !workday.Clear && !WorkEdge(X,now))workday.SeekingSince=since==0 ? now:since;
                workday.InspectAt=now+1.2;
            }
        }
    }

    private void MoveWorkplace(double x)
    {
        workday=new WorkState {Centre=x,Goal=x,Relocating=true};
    }

    // A walker can choose one small step inside its own clear patch if
    // that opens an entire place for a hidden friend. Never rearrange a
    // row, appoint a guest or move anyone else's feet.
    private void MakeRoomAtWork(double now)
    {
        if(!CanWalk || now<workday.OfferAt || now<workday.Until || workday.Answer!=0 ||
            workday.Centre is not {} home || !GroupSeated)return;
        workday.OfferAt=now+1.2;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.workday.SeekingSince==0 || now-p.workday.SeekingSince<1.8 ||
                p.InTransit || p.InHome || !Route.Aligned(p.Route) ||
                !p.CanWalk || p.WorkClear(p.WorkSpan(p.X,p.X),now) || OtherWorkBeat(now))continue;
            double guest=p.WorkRadius(),gap=WorkRadius()+guest;
            double radius=Spot().Radius;
            // The last useful sliver of a short step may be smaller
            // than a sample. Include the free distance to each neighbour.
            var room=WorkGap(X);
            for(int i=1;i<=10;i++)
            for(int side=-1;side<=1;side+=2)
            {
                double limit=side<0 ? X-room.Left:room.Right-X;
                if(limit<Route.Dpi || i>2 && radius*(i-1)/7>=limit)continue;
                // An opening can be just shy of the guest's width.
                // Check that exact shortfall before sampling larger steps.
                double distance=i==1 ? 2*guest-(side<0 ? room.Right-X:X-room.Left):
                    Math.Min(limit,radius*i/7);
                if(distance<Route.Dpi || distance>limit || distance>radius*10/7)continue;
                double to=X+side*distance;
                double freed=to-side*gap;
                if(Math.Abs(to-home)>1.9*radius || !WorkSpace(to) || !p.WorkSpace(freed,this) ||
                    !WorkClear(WorkSpan(X,to),now) || !p.WorkClear(p.WorkSpan(freed,freed),now))continue;
                workday.OfferAt=now+8;
                // Keep the offered opening through the neighbour's next
                // inspection and its sustained-cover check.
                workday.RoomHeldUntil=now+4;
                workday.LastOffer=now;
                workday.Previous=X;
                workday.Goal=to;
                workday.Started=now;
                return;
            }
        }
    }

    private const double MinimumWorkStep=.32;
    private bool WorkStroll(double now,Random rng)
    {
        if(!CanWalk || now<workday.RoomHeldUntil || workday.Centre is not {} origin)return false;
        var radius=Spot().Radius;
        double reach=Math.Max(115*Route.Dpi,1.9*radius);
        // A moved or disconnected display can rebase the walker without
        // changing the active mode. Do not aim at the old desktop.
        if(Math.Abs(X-origin)>reach+1)
        {
            workday.Centre=origin=X;
            workday.Previous=null;
        }
        // Measure both sides in the current clear patch. The mask can
        // cut through the geometric gap well before the next walker.
        var room=WorkGap(X);
        // A voluntary stroll can leave one wider opening. Do not keep
        // hugging the edge for the same wait, and leave a destination
        // alone during its brief cover check. No new walk is requested.
        bool waiting=false;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.InHome || p.InTransit || !p.CanWalk || p.workday.Goal!=null ||
               p.workday.Clear || !Route.Aligned(p.Route))continue;
            if(p.workday.SeekingSince>workday.LastOffer && now-p.workday.SeekingSince>=1.8 &&
                !p.WorkClear(p.WorkSpan(p.X,p.X),now))waiting=true;
            if(p.workday.Alternative is {} goal && now-p.workday.BlockedAt<2.3)
            {
                double gap=p.WorkRadius()+WorkRadius();
                if(goal<X)room.Left=Math.Max(room.Left,goal+gap);
                else room.Right=Math.Min(room.Right,goal-gap);
            }
        }
        double minimum=MinimumWorkStep*radius,limit=2.5*radius;
        double Open(double distance,int direction)
        {
            double hi=Math.Min(distance,limit);
            if(hi<minimum)return 0;
            if(WorkClear(WorkSpan(X,X+direction*hi),now))return hi;
            double lo=0;
            for(int i=0;i<5;i++)
            {
                double middle=(lo+hi)/2;
                if(WorkClear(WorkSpan(X,X+direction*middle),now))lo=middle;
                else hi=middle;
            }
            return lo<minimum ? 0:lo;
        }
        double left=Open(X-Math.Max(room.Left,origin-reach),-1);
        double right=Open(Math.Min(room.Right,origin+reach)-X,1);
        if(left+right==0)return false;
        double preferred=.48+.28*Math.Max(Pace,ActivityLift);
        bool goRight=rng.NextDouble()*(left+right)<right;
        for(int k=0;k<6;k++)
        {
            double roomToGo=goRight ? right:left;
            if(roomToGo>=minimum)
            {
                double low=k<2 ? Math.Max(minimum,preferred*roomToGo):minimum;
                double distance=low+(roomToGo-low)*rng.NextDouble();
                if(waiting && k<2)
                {
                    // Leave fewer scattered pixels when already walking
                    // toward a neighbour. Keep the usual room at a window
                    // or a screen edge, and never change the chosen side.
                    bool beside=goRight ? room.Right<Route.Right-radius && roomToGo==room.Right-X :
                        room.Left>Route.Left+radius && roomToGo==X-room.Left;
                    distance=roomToGo-(roomToGo-distance)*(beside ? .025:.12);
                }
                double x=X+(goRight ? distance:-distance);
                if((workday.Previous is not {} old || Math.Abs(x-old)>=.26*radius) &&
                    WorkSpace(x) && WorkClear(WorkSpan(X,x),now))
                {
                    workday.Previous=X;
                    workday.Goal=x;
                    if(waiting && k<2)workday.LastOffer=now;
                    return true;
                }
            }
            goRight=!goRight;
        }
        return false;
    }

    // A nearby open house is an option on a break. Never form a queue,
    // reserve a hidden chair or call the pointer-release survey.
    private bool WorkVisit(double now,Random rng)
    {
        if(workday.ConsideredHouse || !CanWalk || space.Plan.HomeScreen!=Route.Platform.Work ||
            frames.Seat==null)return false;
        var house=HomeRoom.Bounds(space.Plan,Route.FloorArea);
        if(house.IsEmpty)return false;
        double door=HomeRoom.Door(house,X);
        if(Math.Abs(X-door)>22*Route.Dpi || !WorkClear(WorkSpan(X,door),now))return false;
        int seats=0;
        for(int i=0;i<HomeRoom.Seats;i++)
            if(!Occupied(Route.Platform.Work,i) && WorkClear(HomeRoom.Zone(house,i),now))seats|=1<<i;
        if(seats==0)return false;
        // Do not turn a nearby house into a compulsory destination by
        // repeating the invitation after every short walk.
        workday.ConsideredHouse=true;
        if(rng.Next(3)!=0)return false;
        EnterRoom(house,door,seats);
        if(InHome)workday=default;
        return InHome;
    }

    private bool WorkAvailable => Ready && !Idle && !PointerDown && !Touching && !InTransit &&
        !FinishingDrop && !AwaitingLanding && !Occluded && !PassingBehind && PartialCover==0 &&
        options.Lifestyle!=Intensity.Off && !space.IsHeld(this) && !space.IsReacting(this);

    private bool WorkNeighbour(Walker p,double now)
    {
        if(!p.WorkAvailable || !p.GroupSeated && p.workday.Greeting!=Lane+1 ||
            InHome!=p.InHome || p.workday.Goal!=null ||
            Route.Platform.Work!=p.Route.Platform.Work)return false;
        if(InHome)
        {
            if(room!=p.room || IndoorSeat/2!=p.IndoorSeat/2 || p.IndoorSeat<0)return false;
            return WorkClear(HomeRoom.Zone(room,p.IndoorSeat),now);
        }
        double gap=Math.Abs(X-p.X)-WorkRadius()-p.WorkRadius();
        return Route.Aligned(p.Route) && gap>=-.5 && gap<=114*Route.Dpi &&
            WorkClear(WorkSpan(X,p.X),now) && p.WorkClear(p.WorkSpan(p.X,p.X),now);
    }

    private bool WorkHello(double now,Random rng)
    {
        Walker? friend=null;
        int choices=0;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            if(space.At(i) is not {} p || p==this || p.workday.Answer!=0 ||
                now<p.workday.Until || !WorkNeighbour(p,now))continue;
            // Prefer another available friend, never force a turn.
            if(i+1==workday.LastFriend)friend??=p;
            else if(rng.Next(++choices)==0)friend=p;
        }
        if(friend==null)return false;
        right=X<friend.X;
        workday.LastFriend=workday.Greeting=friend.Lane+1;
        // A glance does not oblige the other pet to answer. If it does,
        // its next callback still has to confirm both positions and poses.
        if(rng.Next(4)!=0)
        {
            friend.workday.Answer=Lane+1;
            friend.workday.AnswerAt=now+.38+.38*rng.NextDouble();
        }
        return true;
    }

    private bool OtherWorkBeat(double now)
    {
        for(int i=0;i<MeetingSpace.MaxPets;i++)
            if(space.At(i) is {} p && p!=this && p.workday.Started>0 &&
                now-p.workday.Started<.32)return true;
        return false;
    }

    // Full-size, cached body at this foot. The whole path to the apex
    // must remain in the same clear margin, including overhead chairs.
    private bool WorkFit(Frame picture,double now,double height=0)
    {
        var b=picture.Bounds;
        double radius=Math.Ceiling(Math.Max(150-b.X,b.X+b.Width-150)*groupScale)+1;
        double top=Math.Max(groupAbove,Math.Ceiling((200-b.Y)*groupScale)+1)+height;
        var box=new Rect(X-radius,Route.Platform.Floor-top,2*radius,top);
        if(!WorkClear(box,now))return false;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.InHome && p.roomWork==Route.Platform.Work && p.IndoorSeat>=0 &&
                HomeRoom.Zone(p.room,p.IndoorSeat).IntersectsWith(box))return false;
            if(WorkObstacle(p) is {} obstacle &&
               Math.Abs(X-obstacle.Centre)+.001<radius+obstacle.Radius)return false;
        }
        return true;
    }

    private bool WorkBreathFits(double now)
    {
        var clip=frames.Cached(11);
        if(!LocalLife.ThoughtReady(clip))return false;
        foreach(var slot in clip)
            if(slot is not {Fallback:false,Frame:{Art:11,Expression:0} picture} ||
                !WorkFit(picture,now))return false;
        return true;
    }

    // Preserve the same personal distance and mask as a stroll. Where
    // neither a short step nor lying down fits, a seated friend can stand
    // up and stretch in place as part of the break it already chose.
    private bool TightWorkStretch(double now)
    {
        if(InHome || !CanWalk || !GroupSeated || !LastSitting ||
            frames.Rest.Prone is not {Duplicate:null,Frame:{Walkable:true,Art:4,Expression:0} prone} ||
            WorkFit(prone,now))return false;
        var room=WorkGap(X);
        double step=MinimumWorkStep*Spot().Radius;
        if(X-step>=room.Left && WorkClear(WorkSpan(X,X-step),now) ||
           X+step<=room.Right && WorkClear(WorkSpan(X,X+step),now))return false;
        return WorkBreathFits(now);
    }

    private bool WorkCanHop(double height,double now)=>
        CanJump && frames.Cached(6)[0] is {Fallback:false,Frame:{Walkable:true,Art:6,Expression:0} air} &&
        WorkFit(air,now,height);

    private bool BeginWorkHops(double now,Random rng)
    {
        if(!CanJump || now<workday.NextSeries || !WorkSpace(X))return false;
        foreach(var p in new Passage.Neighbours(this))
            if(p.workday.Pose==WorkPose.Bounce && p.workday.Until>now)return false;
        double height=groupScale*(20+11*rng.NextDouble());
        if(!WorkCanHop(height,now))return false;
        workday.Pose=WorkPose.Bounce;
        workday.Hops=rng.NextDouble()<.38 ? 3:2;
        workday.Height=height;
        workday.LaunchAt=now+.14+.13*rng.NextDouble();
        workday.Started=now;
        workday.Until=now+3;
        workday.NextSeries=now+(24+20*rng.NextDouble())*Math.Max(.55,Activity.Interval(options.Jumping));
        workday.LookRight=right;
        return true;
    }

    // This only requests the next take-off. Transit owns flight, interruption
    // and landing. Cancelling a series cannot pull an airborne pet down.
    internal bool WorkHopPending=>workday.Hops>0;
    internal WalkPolicy.Skip? NextWorkHop(TransitPoint foot,WalkTrack path,double now,bool ready)
    {
        bool flying=foot.Mode is TravelMode.Skip or TravelMode.Land;
        if(space.Plan is not {Automatic:true,Mode:DayMode.Work} || !CanJump || Idle ||
           options.Lifestyle==Intensity.Off || space.Moving || PointerDown || Touching ||
           AwaitingLanding || Occluded || PassingBehind || PartialCover!=0 ||
           InHome || space.IsReacting(this) || foot.Ground.Id!=0 ||
           now>workday.LaunchAt+.45 || !flying && !ready)return Cancel();
        if(flying || now<workday.LaunchAt)return null;
        double height=workday.Height;
        if(!WorkAvailable || !foot.Ground.Supports(X) || !WorkSpace(X) ||
           !WorkClear(WorkSpan(X,X),now) || !WorkCanHop(height,now) ||
           foot.Y-height-path.AnchorY<Route.Platform.Work.Top)return Cancel();
        var rng=random??Random.Shared;
        double seconds=MotionV4.FlightSeconds(height,path.TravelScale);
        workday.Hops--;
        workday.LaunchAt=now+seconds+.13+.24*rng.NextDouble();
        workday.Height=groupScale*(18+16*rng.NextDouble());
        workday.Until=workday.Hops>0 ? workday.LaunchAt+.9:now+seconds+.69;
        groupSeated=false;
        Life.Needs.Hop();
        return new(X,height,seconds);

        WalkPolicy.Skip? Cancel()
        {
            workday.Hops=0;
            workday.Until=0;
            return null;
        }
    }

    private void WorkBreak(double dt,double now)
    {
        if(now<workday.Until)return;
        workday.Greeting=0;
        int answer=workday.Answer;
        if(answer!=0)
        {
            if(now<workday.AnswerAt)return;
            workday.Answer=0;
            if(space.At(answer-1) is not {} p || p.workday.Greeting!=Lane+1 ||
                now>=p.workday.Until || !WorkNeighbour(p,now))return;
            right=X<p.X;
            workday.LastFriend=answer;
        }
        else
        {
            if(workday.Wait<=0)workday.Wait=Life.Needs.LifeDelay(options.Lifestyle,Trait,true);
            double drive=.52+.94*Pace+(InHome ? 0:2.15*Pace*Pace);
            workday.Wait-=dt*(drive+4*ActivityLift);
            if(workday.Wait>0)return;
        }
        workday.Wait=Life.Needs.LifeDelay(options.Lifestyle,Trait,false);
        if(OtherWorkBeat(now) || !WorkClear(InHome ? HomeRoom.Zone(room,IndoorSeat):WorkSpan(X,X),now))return;
        var rng=random??Random.Shared;
        double energy=Math.Max(Pace,ActivityLift);
        double hello=!InHome && CanWalk ? .18-.09*energy:.38;
        bool talking=answer!=0 || GroupSeated && rng.NextDouble()<hello && WorkHello(now,rng);
        if(!talking && !InHome)
        {
            if(WorkVisit(now,rng))return;
            bool lively=energy>.4;
            bool bounce=lively && CanJump && now>=workday.NextSeries &&
                rng.NextDouble()<(.035+.23*energy*energy)/Math.Max(1,Activity.Interval(options.Jumping));
            if(bounce && rng.NextDouble()<.42 && BeginWorkHops(now,rng))return;
            double walks=(.43+.78*energy)/Math.Max(1,Math.Sqrt(Activity.Interval(options.Walking)));
            if(CanWalk && rng.NextDouble()<walks && WorkStroll(now,rng))
            {
                workday.Started=now;
                return;
            }
            if(bounce && BeginWorkHops(now,rng))return;
        }
        if(!talking && rng.NextDouble()<(InHome ? .25:.24-.16*energy))return;
        if(!talking && rng.Next(2)==0)right=!right;
        workday.LookRight=right;
        workday.Started=now;
        workday.Until=now+(talking && answer==0 ? 1.3:.9)+.36*rng.NextDouble();
        if(talking || rng.NextDouble()<(InHome ? .33:.14-.11*energy))
        {
            double wink=workday.Pose==WorkPose.Wink ? .25:workday.Pose==WorkPose.Smile ? .75:.5;
            workday.Pose=rng.NextDouble()<wink ? WorkPose.Wink:WorkPose.Smile;
        }
        else if(InHome || workday.Pose is not (WorkPose.Stretch or WorkPose.Rise) && rng.Next(3)!=0)
        {
            // With no room for a step, avoid replaying the same three frames
            // at every other break. Keep the next break on its own schedule.
            bool rise=now>=workday.NextRise && TightWorkStretch(now);
            workday.Pose=rise ? WorkPose.Rise:WorkPose.Stretch;
            if(rise)workday.NextRise=now+13*(workday.Until-now);
        }
        else workday.Pose=WorkPose.Stand;
    }

    private Performance WorkGesture(Performance pose,double now)
    {
        if(now>=workday.Until)return pose;
        right=workday.LookRight;
        var turn=pose with {Pose=pose.Pose with {Right=right}};
        if(!InHome && workday.Pose is WorkPose.Bounce or WorkPose.Breathe or WorkPose.Rise)
        {
            groupSeated=false;
            // Keep the little gaps between jumps upright. Only a full
            // landing can start the post-jump breath.
            if(workday.Pose==WorkPose.Bounce && workday.Hops==0)
            {
                workday.Pose=WorkBreathFits(now) ? WorkPose.Breathe:WorkPose.Stand;
                workday.Started=now;
            }
            Frame? attention=null;
            double age=now-workday.Started;
            bool rising=workday.Pose==WorkPose.Rise;
            // A tight rise uses the break's own varied pace. Stand first,
            // play the three frames once, and straighten before sitting.
            double phase=rising ? age/(workday.Until-workday.Started):0;
            if(workday.Pose==WorkPose.Breathe || rising && phase is >=.18 and <.68)
            {
                var clip=frames.Cached(11);
                int index=rising ? (int)((phase-.18)*2*clip.Length):(int)(Math.Max(0,age)/.22)%clip.Length;
                var picture=clip[Math.Min(index,clip.Length-1)];
                if(picture is {Fallback:false,Frame:{Art:11,Expression:0,Walkable:true} alert} &&
                    WorkFit(alert,now))attention=alert;
            }
            return new(X,0,new Pose(MotionV4.Stand((now-workday.Started)*1000),right,0),
                attention,Gesture:attention!=null);
        }
        if(workday.Pose==WorkPose.Stretch && frames.Rest.Prone is
            {Duplicate:null,Frame:{Walkable:true,Art:4,Expression:0} prone})
        {
            if(InHome && pose.Extra?.Art==4)return turn with {Extra=frames.Seat,Perched=true};
            if(InHome)return turn with {Extra=prone,Perched=false};
            if(WorkFit(prone,now))
            {
                groupSeated=false;
                return turn with {Extra=prone,Perched=false,Gesture=true};
            }
        }
        var kind=workday.Pose==WorkPose.Wink ? Greeting.Wink:Greeting.Smile;
        bool smiling=workday.Pose is WorkPose.Smile or WorkPose.Wink;
        if(smiling && frames.SeatedSlot(kind)?.Frame is {Walkable:true,Art:7} face && frames.Seat!=null)
            return turn with {Extra=face,Perched=true};
        if(InHome)return turn with {Extra=frames.Seat,Perched=true};
        groupSeated=false;
        var smile=!smiling ? null:frames.Slots[(int)kind].Frame ??
            frames.Slots[(int)Greeting.Smile].Frame;
        return new(X,0,new Pose(MotionV4.Stand((now-workday.Started)*1000),right,0),
            smile is {Walkable:true,Art:0} ? smile:null);
    }

    private Performance Workday(WalkTrack path,WalkStep step,bool idle,double dt,double now)
    {
        var plan=space.Plan;
        bool hold=step.Waking || idle || space.Moving || PointerDown || FinishingDrop ||
            AwaitingLanding || Route.Platform.Window!=0 || groupScene?.Block.BlocksTravel(Route.Platform.Work)==true;
        groupScale=path.Scale;
        groupAbove=Math.Min(path.AnchorY,Math.Ceiling((200-LedgeBody.Top)*path.Scale)+4);
        if(InHome)
        {
            if(!hold && !RoomLost && indoors==IndoorPhase.Sitting)LocateAtWork(now);
            // ClearRoom resets all indoor state. Retain only the chosen
            // destination through the last step and revalidate next tick.
            var landing=workday.Goal;
            var pose=Inside(dt,now);
            if(!InHome && landing is {} stop)MoveWorkplace(stop);
            if(hold || !workday.Clear || !GroupSeated || indoors!=IndoorPhase.Sitting || !WorkAvailable)return pose;
            WorkBreak(dt,now);
            return WorkGesture(pose,now);
        }
        pause=bout=Remaining=0;
        if(hold)return GroupPose(plan,dt,true);
        if(!CanWalk && workday.Goal!=null)workday=new WorkState {Centre=X};
        if(workday.Goal==null)LocateAtWork(now);
        if(workday.Goal==null && workday.Clear && WorkAvailable)MakeRoomAtWork(now);
        if(workday.Goal is {} x)
        {
            var span=WorkSpan(workday.Relocating ? x:X,x);
            bool clear=WorkClear(span,now) || workday.Relocating && WorkEdge(x,now);
            if(!clear || !WorkSpace(x) || Math.Abs(x-X)<.001)
            {
                if(clear && !workday.Relocating && Math.Abs(x-X)<.001 &&
                   now-lastStep<.18 && WorkAvailable && workday.Previous is {} start &&
                   Math.Abs(x-start)>Spot().Radius && (random??Random.Shared).Next(3)!=0 &&
                   WorkBreathFits(now))
                {
                    workday.Pose=WorkPose.Breathe;
                    workday.Started=now;
                    workday.Until=now+.68;
                    workday.LookRight=right;
                }
                workday.Goal=null;
                if(workday.Relocating)workday.Centre=X;
                workday.Relocating=false;
                workday.InspectAt=0;
                workday.Clear=clear && Math.Abs(x-X)<.001 && WorkClear(WorkSpan(X,X),now);
            }
            else
            {
                // Masks apply immediately. Keep everyone's first step out
                // of cover from firing on the same desktop sample.
                if(workday.Relocating && workday.Started==0)
                {
                    if(dt<=0 || OtherWorkBeat(now))return GroupPose(plan,dt,false);
                    workday.Started=now;
                }
                groupSeated=false;
                groupAge=standing=0;
                right=x>X;
                double before=stride.Distance;
                X=stride.Walk(X,x,path.TravelScale,dt*UserPace.StrideScale(Pace,ActivityLift),Tempo.Fps);
                if(stride.Distance>before)lastStep=now;
                Remaining=Math.Abs(x-X);
                return new(X,0,new Pose(3+stride.Index,right,0),null);
            }
        }
        var basis=GroupPose(plan,dt,false);
        if(!workday.Clear || !WorkAvailable || workday.Alternative!=null || !WorkSpace(X))return basis;
        WorkBreak(dt,now);
        if(InHome)return Inside(dt,now);
        return WorkGesture(basis,now);
    }
}
