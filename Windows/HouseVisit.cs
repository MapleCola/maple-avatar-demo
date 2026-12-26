using System;
using System.Windows;

namespace Avatar;

internal sealed partial class MeetingSpace
{
    // A single invitation clock for the whole group. Never reserve a pet
    // or poll the desktop while waiting for the next opportunity.
    private double nextVisit;
    private int visitRevision;
    internal void ConsiderVisit(Scene scene,Rect work,double now)
    {
        if(nextVisit==0 || visitRevision!=Plan.Revision)
        {
            visitRevision=Plan.Revision;
            nextVisit=now+36+36*encounters.NextDouble();
            return;
        }
        if(now<nextVisit)return;
        nextVisit=now+6+6*encounters.NextDouble();
        Walker? guest=null;
        int count=0;
        foreach(var peer in actors)
        {
            if(peer==null)continue;
            if(peer.InHome || peer.HeadingHome)return;
            if(peer.Route.Platform.Work!=work || !peer.CanVisit)continue;
            var house=HomeRoom.Bounds(Plan,peer.Route.FloorArea);
            if(house.IsEmpty || !peer.CanReachDoor(house))continue;
            if(++count==1 || encounters.Next(count)==0)guest=peer;
        }
        if(guest!=null && guest.Invite(scene,now))
            nextVisit=now+60+40*encounters.NextDouble();
    }
}

internal sealed partial class Walker
{
    // Shared only for decisions in this walk cycle. Detach/Reset releases it.
    private Scene? groupScene;
    private const double VisitWindow=16;
    private double visitDeadline;
    internal bool HeadingHome=>visitDeadline>0;
    internal bool CanVisit=>Ready && !LedgeEngaged && !PlayingPointer && !Idle && !InTransit && !InHome && !Touching &&
        !PointerDown && !FinishingDrop && !AwaitingLanding && !Occluded && !PassingBehind &&
        CanWalk && options.Lifestyle!=Intensity.Off && frames.Seat!=null && !Life.Busy &&
        !space.IsReacting(this) && !Approach.HasValue && !Booking.HasValue && !Rail.HasValue &&
        Route.Platform.Window==0 && (!Corner.Active || Corner.Waiting);

    internal bool CanReachDoor(Rect house)
    {
        double door=Route.Clamp(HomeRoom.Door(house,X));
        if(AtDoor(house,door))return true;
        if(WalkThrough)
        {
            // In an automatic walk the first friend in a row is not the
            // only one who can reach the house. Keep the actual time limit.
            var path=WalkTrack.Place(Route.FloorArea,LedgeBody,Lane,out _,space.Registered==1,SizePercent);
            return Math.Abs(door-X)<VisitWindow*MotionV4.Rate(SpeedPercent)*path.TravelScale;
        }
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.InHome || p.InTransit || !Route.Aligned(p.Route))continue;
            if(door>X && p.X>X && p.X<door+p.Route.Radius+Route.Radius ||
               door<X && p.X<X && p.X>door-p.Route.Radius-Route.Radius)return false;
        }
        return true;
    }

    // Two large walkers on opposite sides of a narrow house can touch
    // before either centre reaches the inset. Let one take the last step
    // as part of crossing the threshold. EnterRoom serializes it.
    private bool AtDoor(Rect house,double goal)
    {
        double distance=Math.Abs(goal-X);
        if(distance<.001)return true;
        if(distance>Route.Radius)return false;
        double middle=house.Left+house.Width*.5;
        foreach(var p in new Passage.Neighbours(this))
            if(!p.InHome && !p.InTransit && Route.Aligned(p.Route) &&
               Math.Abs(X-p.X)<=Route.Radius+p.Route.Radius+.001 &&
               (goal>X && p.X>middle || goal<X && p.X<middle))return true;
        return false;
    }

    // Probe at invitation and again at the doorstep. Other ticks only
    // use the shared scene and local motion state.
    private int VisibleSeats(Scene scene,Rect house,double now)
    {
        int seats=0;
        for(int i=0;i<HomeRoom.Seats;i++)
            if(!Occupied(Route.Platform.Work,i) && scene.ClearBench(HomeRoom.Zone(house,i),now))
                seats|=1<<i;
        return seats;
    }
    internal bool Invite(Scene scene,double now)
    {
        var house=HomeRoom.Bounds(space.Plan,Route.FloorArea);
        if(VisibleSeats(scene,house,now)==0)return false;
        visitDeadline=now+VisitWindow;
        return true;
    }

    internal void UpdateHouseVisit(Scene scene,bool suspended,double now)
    {
        groupScene=scene;
        var plan=space.Plan;
        if(!plan.Automatic || plan.Mode!=DayMode.Free || !plan.HomeVisible ||
           plan.HomeScreen!=Route.Platform.Work || suspended || space.Moving ||
           scene.Block.BlocksTravel(Route.Platform.Work) || InHome)
        {
            visitDeadline=0;
            return;
        }
        if(!HeadingHome)space.ConsiderVisit(scene,Route.Platform.Work,now);
        if(!HeadingHome)return;
        var house=HomeRoom.Bounds(plan,Route.FloorArea);
        if(!CanVisit || now>=visitDeadline || house.IsEmpty)
        {
            visitDeadline=0;
            return;
        }
        double door=HomeRoom.Door(house,X);
        if(!AtDoor(house,Route.Clamp(door)))return;
        EnterRoom(house,door,VisibleSeats(scene,house,now));
        visitDeadline=0;
    }

    // A whole household can plan one row without depending on callback
    // order. The two sides fan out, higher tiers touching down further out.
    // Even if every body at maximum size cannot fit on this monitor, share
    // the missing clearance instead of assigning the last guests one spot.
    private double? SharedLanding(double door)
    {
        if(guestSeconds>0)return null;
        static int Order(int seat)=>(seat&1)==0 ? 2-seat/2:3+seat/2;
        int rank=0,others=0;
        double radius=Route.Radius;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.InTransit || p.Route.Platform.Work!=Route.Platform.Work || p.Route.Platform.Window!=0)continue;
            if(!p.InHome || p.IndoorSeat<0 || !p.CanWalk || p.guestSeconds>0)return null;
            if(Order(p.IndoorSeat)<Order(IndoorSeat))rank++;
            radius=Math.Max(radius,p.landingRadius);
            others++;
        }
        if(others==0)return null;
        double left=Route.Left+radius,right=Route.Right-radius;
        if(right<=left)return Route.Center;
        double step=Math.Min(2*radius+8*Route.Dpi,(right-left)/others);
        double origin=Math.Clamp(door-step*others*.5,left,Math.Max(left,right-step*others));
        return origin+rank*step;
    }

    // A single visitor also needs to avoid walkers already on the floor
    // and the full-sized landing footprints of earlier departures.
    private double FreeLanding(double door)
    {
        if(SharedLanding(door) is {} row)return row;
        Span<(double Left,double Right)> taken=stackalloc (double,double)[MeetingSpace.MaxPets];
        int count=0;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.InTransit || p.Route.Platform.Work!=Route.Platform.Work ||
               p.Route.Platform.Window!=0 || p.InHome && p.indoors!=IndoorPhase.Exit)continue;
            double x=p.InHome ? p.finishX:p.X;
            double gap=Route.Radius+(p.InHome ? p.landingRadius:p.Route.Radius)+8*Route.Dpi;
            if(automaticVisit && room.Bottom>=Route.Platform.Floor-.5 && p.Corner.Waiting && p.CanWalk)
            {
                int side=room.Left+room.Width*.5<Route.Center ? -1:1;
                if(p.Corner.Side==side && (x-door)*side<0)
                    door=x-side*gap;
            }
            int k=count++;
            while(k>0 && taken[k-1].Left>x-gap)
            {
                taken[k]=taken[k-1];
                k--;
            }
            taken[k]=(x-gap,x+gap);
        }
        double left=Route.Clamp(Route.Left),end=Route.Clamp(Route.Right);
        double landing=door,best=double.PositiveInfinity;
        for(int i=0;i<=count;i++)
        {
            double right=i==count ? end:Math.Min(end,taken[i].Left);
            if(left<=right)
            {
                double x=Math.Clamp(door,left,right);
                double distance=Math.Abs(x-door);
                if(distance<best){landing=x;best=distance;}
            }
            if(i<count)left=Math.Max(left,taken[i].Right);
        }
        return landing;
    }

    // The first arrivals would otherwise walk straight into a later
    // landing. Only synchronize a mode change. A visitor with a separate
    // clock can resume walking as soon as both feet touch the floor.
    private double landedAt=double.NaN;
    private bool ArrivingTogether(double now)
    {
        if(guestSeconds>0 || RoomLost || space.Plan.Mode!=DayMode.Free || elapsed>=period+1.8)return false;
        if(double.IsFinite(landedAt))return now<=landedAt;
        bool pair=false;
        foreach(var p in new Passage.Neighbours(this))
        {
            if(p.roomWork!=roomWork || p.guestSeconds>0)continue;
            if(p.indoors==IndoorPhase.Down)return true;
            if(p.indoors!=IndoorPhase.Exit)continue;
            if(p.elapsed<p.period)return true;
            pair=true;
        }
        if(!pair)return false;
        // All feet are down. Use the next tick for everyone so a pet drawn
        // early in this frame cannot steal the first step of a later one.
        landedAt=now;
        foreach(var p in new Passage.Neighbours(this))
            if(p.roomWork==roomWork && p.guestSeconds==0 && p.indoors==IndoorPhase.Exit)p.landedAt=now;
        return true;
    }
}
