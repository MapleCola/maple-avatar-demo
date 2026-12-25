using System;
using System.Windows;

namespace Avatar;

// The room sits below every normal application. A drop must check the
// complete paint mask, including surfaces too small to serve as ledges.
internal interface IHomeSeatProbe
{
    bool HomeSeatClear(Rect seat,double now);
    bool HomeHit(Rect house,Point p)=>HomeRoom.Hit(house,p);
}

internal sealed partial class Scene
{
    internal bool HomeHit(Rect house,Point p)=>source is IHomeSeatProbe probe && probe.HomeHit(house,p);
    internal bool ClearBench(Rect seat,double now) =>
        !Block.Covers(seat) && source is IHomeSeatProbe probe && probe.HomeSeatClear(seat,now);
}

internal sealed partial class Walker
{
    private enum IndoorPhase { Outside, Door, Up, Placed, Standing, Sitting, Down, Exit }
    private IndoorPhase indoors;
    private Rect room,roomWork;
    private double height,shrink,elapsed,period,startX,startHeight,startShrink,finishX,finishHeight;
    private int level;
    private double guestSeconds;
    private double landingRadius;
    private bool automaticVisit,placedByHand;
    private bool? workProne;
    internal bool InHome=>indoors!=IndoorPhase.Outside;
    internal int IndoorSeat { get; private set; }=-1;
    private bool RoomLost {get;set;}

    // Drive occupants from the same rectangle the native panel paints.
    // The first step starts in desktop coordinates. Both ends of each
    // subsequent step belong to the moving room, even during a resize.
    private void FollowRoom()
    {
        var next=HomeRoom.Bounds(space.Plan,Route.FloorArea);
        RoomLost=next.IsEmpty;
        if(RoomLost || indoors==IndoorPhase.Exit)return;
        var work=Route.Platform.Work;
        if(indoors is IndoorPhase.Standing or IndoorPhase.Sitting)
        {
            var contact=HomeRoom.Seat(next,IndoorSeat);
            X=contact.X;
            height=work.Bottom-contact.Y;
        }
        else if(next!=room || work!=roomWork)
        {
            double Shift(double x)=>next.Left+(x-room.Left)*next.Width/room.Width;
            double Lift(double h)=>work.Bottom-next.Top-(roomWork.Bottom-h-room.Top)*next.Height/room.Height;
            if(indoors is IndoorPhase.Up or IndoorPhase.Down)
            {
                startX=Shift(startX);
                startHeight=Lift(startHeight);
            }
            finishX=Shift(finishX);
            finishHeight=Lift(finishHeight);
        }
        room=next;
        roomWork=work;
    }

    private void ClearRoom()
    {
        WakeIndoor();
        indoors=IndoorPhase.Outside;
        room=roomWork=Rect.Empty;
        RoomLost=false;
        IndoorSeat=-1;
        height=shrink=elapsed=0;
        groupSeated=false;
        groupAge=0;
        guestSeconds=visitDeadline=0;
        landedAt=double.NaN;
        automaticVisit=placedByHand=false;
        workProne=null;
    }

    private bool Occupied(Rect work,int seat)
    {
        // A peer may not have received this frame's resize callback yet.
        for(int i=0;i<MeetingSpace.MaxPets;i++)
            if(space.At(i) is {} p && p!=this && p.roomWork==work && p.IndoorSeat==seat)return true;
        return false;
    }

    // One shared stairway. Reserve the actual seat before moving, including
    // the time spent climbing, so another arrival cannot choose it.
    private void EnterRoom(Rect area,double door,int available=-1)
    {
        var work=Route.Platform.Work;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
            if(space.At(i) is {} p && p.roomWork==work &&
               p.indoors is IndoorPhase.Door or IndoorPhase.Up or IndoorPhase.Down or IndoorPhase.Exit)return;
        Span<int> empty=stackalloc int[HomeRoom.Seats];
        int count=0;
        for(int seat=0;seat<HomeRoom.Seats;seat++)
            if((available&(1<<seat))!=0 && !Occupied(work,seat))empty[count++]=seat;
        if(count==0)return;
        room=area;
        roomWork=work;
        var rng=random??Random.Shared;
        IndoorSeat=empty[rng.Next(count)];
        automaticVisit=HeadingHome;
        visitDeadline=0;
        guestSeconds=automaticVisit ? 12+12*rng.NextDouble():0;
        level=-1;
        double lift=work.Bottom-area.Bottom;
        BeginIndoor(IndoorPhase.Door,door,lift,Math.Clamp(.33+lift/(780*Route.Dpi),.33,1.6));
    }

    // A directly indicated seat takes priority, even near its edge. A
    // covered target is not a request to move to a different room location.
    private int DropSeat(Scene scene,Rect area,Rect work,Point cursor,double now)
    {
        if(area.IsEmpty || !area.Contains(cursor) || !scene.HomeHit(area,cursor))return -1;
        int blocked=-1;
        for(int i=0;i<HomeRoom.Seats;i++)
        {
            var zone=HomeRoom.Zone(area,i);
            if(!zone.Contains(cursor))continue;
            if(!scene.ClearBench(zone,now))return -1;
            if(!Occupied(work,i))return i;
            blocked=i;
            break;
        }
        if(blocked<0 && !scene.ClearBench(new Rect(cursor.X,cursor.Y,1,1),now))return -1;
        double distance=double.PositiveInfinity;
        int nearest=-1;
        for(int i=0;i<HomeRoom.Seats;i++)
        {
            if(i==blocked || Occupied(work,i))continue;
            var zone=HomeRoom.Zone(area,i);
            double x=cursor.X-zone.Left-zone.Width/2,y=cursor.Y-zone.Top-zone.Height/2;
            double d=x*x+y*y;
            if(d>=distance || !scene.ClearBench(zone,now))continue;
            nearest=i;
            distance=d;
        }
        return nearest;
    }

    internal bool DropInRoom(Scene scene,DesktopArea floor,Point cursor,Point foot,double now)
    {
        var plan=space.Plan;
        // A room-shaped area is not evidence that a panel is displayed.
        // Only a confirmed native screen may accept a pointer release.
        if(plan.HomeScreen!=floor.Work || plan.Mode is not (DayMode.Work or DayMode.Rest or DayMode.Free))return false;
        var area=HomeRoom.Bounds(plan,floor);
        int chosen=DropSeat(scene,area,floor.Work,cursor,now);
        if(chosen<0)return false;
        var seat=HomeRoom.Seat(area,chosen);
        room=area;
        roomWork=floor.Work;
        IndoorSeat=chosen;
        level=chosen/2;
        placedByHand=true;
        workProne=null;
        automaticVisit=false;
        guestSeconds=plan.Mode==DayMode.Free ? 8+.8*Lane:0;
        X=foot.X;
        height=Math.Max(0,roomWork.Bottom-foot.Y);
        BeginIndoor(IndoorPhase.Placed,seat.X,roomWork.Bottom-seat.Y,.38);
        return true;
    }

    private void BeginIndoor(IndoorPhase motion,double x,double rise,double duration)
    {
        WakeIndoor();
        indoors=motion;
        elapsed=0;
        period=duration;
        startX=X;
        startHeight=height;
        startShrink=shrink;
        finishX=x;
        finishHeight=rise;
        groupSeated=false;
        groupAge=0;
        Remaining=0;
    }

    private void ClimbStep(int row,bool down)
    {
        level=row;
        int slot=2*row+(IndoorSeat&1);
        var contact=HomeRoom.Seat(room,slot);
        // A lower seat may already be occupied now that upper seats no
        // longer fill first. Use the side aisle for that stair contact.
        if(slot!=IndoorSeat && Occupied(roomWork,slot))
        {
            double inset=30*HomeRoom.Unit(room);
            contact=new Point((slot&1)==0 ? room.Left+inset:room.Right-inset,contact.Y);
        }
        double dx=Math.Abs(X-contact.X)/HomeRoom.Unit(room);
        BeginIndoor(down ? IndoorPhase.Down:IndoorPhase.Up,contact.X,roomWork.Bottom-contact.Y,
            down ? .34:Math.Max(.42,dx/310));
    }

    private void StartLeaving(bool lost)
    {
        if(!lost && CanWalk && level>0 && indoors is IndoorPhase.Sitting or IndoorPhase.Standing or IndoorPhase.Down)
        {
            ClimbStep(level-1,true);
            return;
        }
        // A hidden or disconnected room cannot support a second step. Drop
        // directly from the current pose, expanding toward a safe floor X.
        double edge=room.Left+room.Width*.5<Route.Center ? room.Right:room.Left;
        double landing=Route.Clamp(lost || !CanWalk ? X:edge);
        bool free=!lost && CanWalk && space.Plan.Mode==DayMode.Free;
        if(free)landing=FreeLanding(landing);
        double travel=free ? Math.Abs(landing-X)/850:0;
        BeginIndoor(IndoorPhase.Exit,landing,0,Math.Clamp(.36+Math.Max(height/620,travel)/Route.Dpi,.36,1.6));
    }

    private Performance Inside(double dt,double now)
    {
        // AtBench later narrows the route to the indoor portrait. Keep the
        // original footprint for the other walkers planning to come out.
        landingRadius=Route.Radius;
        var plan=space.Plan;
        bool lost=RoomLost;
        bool stay=plan.Mode is DayMode.Work or DayMode.Rest;
        if(stay)
        {
            automaticVisit=false;
            guestSeconds=0;
        }
        if(indoors!=IndoorPhase.Exit && (lost || indoors!=IndoorPhase.Down &&
           !stay && !(guestSeconds>0 && plan.Mode==DayMode.Free)))
            StartLeaving(lost);
        if(!space.Moving && !PointerDown || lost)elapsed+=dt;
        if(indoors is IndoorPhase.Standing or IndoorPhase.Sitting)
        {
            right=plan.HomeSide<0;
            if(guestSeconds>0 && elapsed>=guestSeconds)StartLeaving(false);
            else if(elapsed<.62+Lane*.08)return new(X,0,new Pose(0,right,0),null);
            else
            {
                indoors=IndoorPhase.Sitting;
                return GroupPose(plan,dt,false);
            }
        }
        double u=Math.Clamp(elapsed/period,0,1);
        bool exiting=indoors==IndoorPhase.Exit;
        bool entering=indoors is IndoorPhase.Placed or IndoorPhase.Door;
        double smooth=MotionV4.Ease(u);
        if(Math.Abs(finishX-startX)>.001)right=finishX>startX;
        X=startX+(finishX-startX)*(exiting || entering ? smooth:u);
        shrink=startShrink+((exiting ? 0:1)-startShrink)*smooth;
        if(exiting)height=startHeight*(1-u*u);
        else if(indoors==IndoorPhase.Down)height=startHeight+(finishHeight-startHeight)*u*u;
        else if(!CanJump || indoors==IndoorPhase.Door)height=startHeight+(finishHeight-startHeight)*smooth;
        else
        {
            double arc=.28*Math.Abs(finishHeight-startHeight)+4*HomeRoom.Unit(room);
            height=-MotionV4.Arc(-startHeight,-finishHeight,arc,u);
        }
        var pose=new Pose(indoors==IndoorPhase.Door && finishHeight==0 ? 0:3+(int)(elapsed*Tempo.Fps)%4,right,0);
        if(u>=1)
        {
            X=finishX;
            height=finishHeight;
            if(exiting)
            {
                bool waiting=ArrivingTogether(now);
                if(waiting || double.IsFinite(landedAt))right=room.Left+room.Width*.5<Route.Center;
                if(waiting)return new(X,0,new Pose(0,right,0),null);
                ClearRoom();
                NewPath();
                Life.Reschedule();
                lastStep=now;
            }
            else if(indoors==IndoorPhase.Down)StartLeaving(false);
            else if(level<IndoorSeat/2)ClimbStep(level+1,false);
            else BeginIndoor(IndoorPhase.Standing,X,height,0);
            if(!exiting || startX==finishX)pose=new Pose(0,right,0);
            else pose=pose with {Right=right};
        }
        return new(X,0,pose,null);
    }

    // Rendering, hit-testing and gripping must use the very same scaled
    // pivot. Keep ordinary floor physics separate from the three benches.
    internal WalkResult AtBench(WalkResult frame,Rect bounds)
    {
        if(!InHome)return frame;
        if(frame.Foot.Hold || Route.Platform.Window!=0)
        {
            ClearRoom();
            return frame;
        }
        var path=frame.Path;
        var original=frame.Action.Extra;
        bool resting=original?.Art is 4 or 7;
        bool seated=original?.Art==7;
        var picture=resting ? IndoorPortrait.Fit(original!.Body):original;
        // The walking size belongs to the outside world. Base the room
        // scale on one neutral portrait per posture, never the gallery
        // envelope or a different blink's weapon and visual effects.
        var neutral=(picture?.Art==4 ? frames.Rest.Prone.Frame:frames.Seat) ?? picture;
        double unit=HomeRoom.Unit(room);
        var reference=neutral==original ? picture:neutral==null ? null:IndoorPortrait.Fit(neutral);
        double fit=reference!=null ? IndoorPortrait.ChairScale(reference,unit):unit;
        double radius=Math.Max(150-bounds.Left,bounds.Right-150);
        double above=200-bounds.Top,below=Math.Max(0,bounds.Bottom-200);
        if(picture!=null)
        {
            var b=picture.Body.Bounds;
            radius=Math.Max(150-b.X,b.X+b.Width-150);
            above=Math.Max(0,200-b.Y);
            below=Math.Max(0,b.Y+b.Height-200);
            if(resting)
            {
                // Use the same envelope on both sides of a glance. At the
                // smallest room setting even a one-pixel hat can change
                // the limiting dimension and shift the pivot otherwise.
                var other=closeAt>0 && frames.Rest.Sleeping(sleepLid,false) is {} asleep
                    ? IndoorPortrait.Fit(asleep):reference;
                if(other!=null && other!=picture && other.Art==picture.Art)
                {
                    var twin=other.Bounds;
                    radius=Math.Max(radius,Math.Max(150-twin.X,twin.X+twin.Width-150));
                    above=Math.Max(above,200-twin.Y);
                    below=Math.Max(below,twin.Y+twin.Height-200);
                }
                double shift=seated ? MotionV4.Seat:0;
                fit=Math.Min(fit,Math.Min((HomeRoom.Radius*unit-1)/Math.Max(1,radius),
                    Math.Min((HomeRoom.Above*unit-1)/Math.Max(1,above-shift),
                             (HomeRoom.Below*unit-1)/Math.Max(1,below+shift))));
            }
        }
        double scale=shrink>=1 ? fit:path.Scale+(fit-path.Scale)*shrink;
        double width=2*Math.Ceiling(radius*scale)+8;
        double anchor=Math.Ceiling(above*scale)+4;
        double foot=Route.Platform.Work.Bottom-height;
        path=path with {Left=X-width*.5,Top=foot-anchor,Width=width,
            Height=anchor+Math.Ceiling(below*scale)+4,AnchorY=anchor,Scale=scale,BaseScale=path.TravelScale};
        // A floor walker can pass beneath a seated visitor. Restore the
        // physical floor corridor on the next normal Place before movement.
        Route=Route with {Platform=Route.Platform with {Floor=foot},
            Radius=Math.Min(Route.Radius,width*.5+3*unit)};
        var support=Ground.Of(Route);
        return frame with {Path=path,Action=frame.Action with {Extra=picture,Center=X},
            Sitting=seated,Foot=frame.Foot with {Ground=support,X=X,Y=foot}};
    }
}
