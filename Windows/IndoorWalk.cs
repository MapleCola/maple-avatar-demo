using System;
using System.Windows;

namespace Avatar;

// The room sits below every normal application. A drop must check the
// complete paint mask, including surfaces too small to serve as ledges.
internal interface IHomeSeatProbe
{
    bool HomeSeatClear(Rect seat,double now);
    // Placement may force a refresh. Ambient choices use cached geometry only.
    bool WorkAreaClear(Rect area,double now)=>HomeSeatClear(area,now);
    bool HomeHit(Rect house,Point p)=>HomeRoom.Hit(house,p);
}

internal sealed partial class Scene
{
    internal bool HomeHit(Rect house,Point p)=>source is IHomeSeatProbe probe && probe.HomeHit(house,p);
    internal bool CachedClear(Rect area,double now) =>
        !PointerBlocked(area) && source is IHomeSeatProbe probe && probe.WorkAreaClear(area,now);
    internal bool ClearBench(Rect seat,double now) =>
        !Block.Covers(seat) && source is IHomeSeatProbe probe && probe.HomeSeatClear(seat,now);
}

internal sealed partial class Walker
{
    private enum IndoorPhase { Outside, Door, Up, Placed, Standing, Sitting, Down, Exit }
    private enum Descent { Walk, Ladder, Drop, Rope }
    private IndoorPhase indoors;
    private Descent descent;
    private bool OnRope=>indoors==IndoorPhase.Down && descent==Descent.Rope;
    private bool stepOff;
    private double exitArc;
    private Rect room,roomWork;
    private double height,elapsed,period,startX,startHeight,finishX,finishHeight;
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
        if(RoomLost)return;
        var work=Route.Platform.Work;
        // Door and placement start in desktop space. Once a guest steps
        // off the edge both endpoints belong to the floor, not the panel.
        if(work!=roomWork && (indoors is IndoorPhase.Door or IndoorPhase.Placed or IndoorPhase.Exit || OnRope))
        {
            double Project(double x)=>Route.Clamp(work.Left+(x-roomWork.Left)*work.Width/roomWork.Width);
            double scale=work.Height/roomWork.Height;
            X=Project(X);
            height*=scale;
            startX=Project(startX);
            startHeight*=scale;
            if(indoors==IndoorPhase.Exit)
            {
                finishX=Project(finishX);
                exitArc*=scale;
                roomWork=work;
            }
        }
        if(indoors==IndoorPhase.Exit)return;
        // The free end cannot follow the house through the walker.
        // Release the grip before reprojecting either end of the segment.
        if(OnRope && (next!=room || work!=roomWork || !CanWalk || !CanClimb ||
           space.Plan.Mode!=DayMode.Free || !Rails.Loaded(true) ||
           groupScene?.Block.BlocksTravel(roomWork)==true))
        {
            // Report the loss before a held menu or tap can pause this tick.
            // Inside will start the fall from the last actual contact.
            roomWork=work;
            RoomLost=true;
            return;
        }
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
                // Touch and menu responses can skip Inside for several ticks.
                // Move the displayed contact as well as the path endpoints.
                X=Shift(X);
                height=Lift(height);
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
        workday=default;
        WakeIndoor();
        indoors=IndoorPhase.Outside;
        room=roomWork=Rect.Empty;
        RoomLost=false;
        IndoorSeat=-1;
        height=elapsed=0;
        groupSeated=false;
        groupAge=0;
        stepOff=false;
        descent=default;
        guestSeconds=visitDeadline=0;
        landedAt=double.NaN;
        waitingAfterRest=automaticVisit=placedByHand=false;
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
        waitingAfterRest=false;
        indoors=motion;
        elapsed=0;
        period=duration;
        startX=X;
        startHeight=height;
        finishX=x;
        finishHeight=rise;
        groupSeated=false;
        groupAge=0;
        Remaining=0;
    }

    private void ClimbStep(int row)
    {
        level=row;
        int slot=2*row+(IndoorSeat&1);
        var contact=HomeRoom.Seat(room,slot);
        // A lower seat may already be occupied now that upper seats no
        // longer fill first. Use the side aisle for that stair contact.
        if(slot!=IndoorSeat && Occupied(roomWork,slot))
        {
            // Follow the ladder landings on the two branches. The lower
            // branch also supports the right-hand transfer below the rail.
            var rail=(slot&1)==0 ? HomeRoom.LadderEnd(room,1,row==0)
                                :HomeRoom.LadderEnd(room,2,true);
            contact=new Point(rail.X,contact.Y);
        }
        double dx=Math.Abs(X-contact.X)/HomeRoom.Unit(room);
        BeginIndoor(IndoorPhase.Up,contact.X,roomWork.Bottom-contact.Y,Math.Max(.42,dx/310));
    }

    private bool ExitRight=>room.Left+room.Width*.5<Route.Center;
    private double Sill=>ExitRight ? room.Right-32*HomeRoom.Unit(room):room.Left+32*HomeRoom.Unit(room);

    private bool CachedGrips(bool rope)
    {
        if(!CanClimb || !Rails.Loaded(rope) || !Rails.Enabled(rope))return false;
        // Identical ladder and rope frames share the first loaded Art label.
        // Accept either grip, but never substitute an unrelated pose.
        var pair=frames.Cached(rope ? 9:8);
        return pair[0].Frame is {Walkable:true,Art:8 or 9} &&
               pair[1].Frame is {Walkable:true,Art:8 or 9};
    }

    private bool CanLowerRope(double unit)
    {
        // Two clear storeys below the house, one line per room, no new
        // window booking or image request. Count the gap below the beam.
        if(roomWork.Bottom-room.Bottom<208*unit || !CachedGrips(true))return false;
        foreach(var peer in new Passage.Neighbours(this))
            if(peer.OnRope && peer.room==room)return false;
        return true;
    }

    private void StartLeaving(bool lost)
    {
        bool supported=!lost && CanWalk && (indoors is IndoorPhase.Sitting or IndoorPhase.Standing or IndoorPhase.Down);
        bool crossed=indoors==IndoorPhase.Down && descent==Descent.Walk &&
            (level>0 || Math.Abs(X-Sill)<.01);
        double unit=HomeRoom.Unit(room);
        // A guest has time to stroll. On a mode switch, clear the shared
        // staircase promptly so even a full room can resume the new activity.
        bool stroll=guestSeconds>0 && space.Plan.Mode==DayMode.Free;
        if(supported && !crossed && !OnRope)
        {
            double x=level>0 ? HomeRoom.LadderEnd(room,level,false).X:Sill;
            double dx=Math.Abs(x-X)/unit;
            double speed=stroll ? 158*SpeedPercent/100d:410;
            descent=Descent.Walk;
            BeginIndoor(IndoorPhase.Down,x,height,Math.Max(.06,dx/speed));
            return;
        }
        if(supported && level>0)
        {
            var foot=HomeRoom.LadderEnd(room,level,true);
            // Only use an already available pair. A missing pose must
            // neither hold the stairs nor cause a new image request.
            bool climb=CachedGrips(false);
            descent=climb ? Descent.Ladder:Descent.Drop;
            level--;
            BeginIndoor(IndoorPhase.Down,foot.X,roomWork.Bottom-foot.Y,
                stroll ? (climb ? .74:.39):.29);
            return;
        }
        if(supported && crossed && stroll && CanLowerRope(unit))
        {
            double release=48*unit;
            descent=Descent.Rope;
            BeginIndoor(IndoorPhase.Down,X,release,Math.Clamp((height-release)/(165*unit),.65,3.2));
            return;
        }
        // A lost room has no more footholds. Fall from the current point
        // without carrying a stale indoor target across displays.
        double edge=ExitRight ? room.Right:room.Left;
        double landing=Route.Clamp(lost || !CanWalk ? X:edge);
        bool free=!lost && CanWalk && space.Plan.Mode==DayMode.Free;
        if(free)landing=FreeLanding(landing);
        stepOff=supported && CanJump && Rails.Jump is {Walkable:true,Art:6};
        // A small lip above a real threshold. Take more time to fall
        // from an elevated room, keeping the same visible take-off.
        double lift=stepOff ? 12*unit:0;
        double sum=Math.Sqrt(lift)+Math.Sqrt(Math.Max(0,height+lift));
        exitArc=sum*sum/4;
        double flight=MotionV4.FlightSeconds(exitArc,2*Route.Dpi);
        double travel=Math.Abs(landing-X)/(850*Route.Dpi);
        BeginIndoor(IndoorPhase.Exit,landing,0,Math.Clamp(Math.Max(flight,travel),.32,1.6));
    }

    private Performance Inside(double dt,double now)
    {
        // AtBench later narrows the route to the indoor portrait. Keep the
        // original footprint for the other walkers planning to come out.
        landingRadius=Route.Radius;
        var plan=space.Plan;
        bool lost=RoomLost;
        bool stay=plan.Mode is DayMode.Work or DayMode.Rest;
        if(waitingAfterRest && (lost || !CanWalk || !plan.Automatic || plan.Mode!=DayMode.Free))
        {
            waitingAfterRest=false;
            guestSeconds=0;
        }
        if(stay)
        {
            automaticVisit=false;
            guestSeconds=0;
        }
        // Re-evaluate the threshold only if the house crossed the centre
        // during the last walk. Once airborne, keep the original landing.
        bool redirect=indoors==IndoorPhase.Down && (!CanWalk ||
            level==0 && descent==Descent.Walk && Math.Abs(finishX-Sill)>.01);
        if(indoors!=IndoorPhase.Exit && (lost || redirect || indoors!=IndoorPhase.Down &&
           !stay && !(guestSeconds>0 && plan.Mode==DayMode.Free)))
            StartLeaving(lost);
        bool alreadyLanded=indoors==IndoorPhase.Exit && elapsed>=period;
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
        bool stairs=indoors==IndoorPhase.Down && descent!=Descent.Walk;
        bool hop=exiting && stepOff && CanJump && !lost;
        if(exiting)height=-MotionV4.Arc(-startHeight,0,exitArc,u);
        else if(indoors==IndoorPhase.Down)
            height=startHeight+(finishHeight-startHeight)*(descent==Descent.Drop ? u*u:u);
        else if(!CanJump || indoors==IndoorPhase.Door)height=startHeight+(finishHeight-startHeight)*smooth;
        else
        {
            double arc=.28*Math.Abs(finishHeight-startHeight)+4*HomeRoom.Unit(room);
            height=-MotionV4.Arc(-startHeight,-finishHeight,arc,u);
        }
        Frame? picture=stairs ? IndoorGrip():null;
        if(picture==null && (hop || stairs && CanJump))picture=Rails.Jump;
        bool still=stairs || exiting || indoors==IndoorPhase.Door && finishHeight==0;
        var pose=new Pose(still ? 0:3+(int)(elapsed*Tempo.Fps)%4,right,0);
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
            else if(indoors==IndoorPhase.Down)
            {
                StartLeaving(false);
                // Render the next contact on this tick. A neutral pose at
                // either end of a rail reads as a one-frame flicker.
                if(Math.Abs(finishX-startX)>.001)right=finishX>startX;
                if(indoors==IndoorPhase.Exit && stepOff)
                    return new(X,0,new Pose(0,right,0),Rails.Jump);
                if(indoors==IndoorPhase.Down)
                {
                    if(descent==Descent.Walk)return new(X,0,new Pose(3,right,0),null);
                    var grip=IndoorGrip() ?? (CanJump ? Rails.Jump:null);
                    return new(X,0,new Pose(0,right,0),grip);
                }
            }
            else if(level<IndoorSeat/2)ClimbStep(level+1);
            else BeginIndoor(IndoorPhase.Standing,X,height,0);
            if(!exiting || alreadyLanded || startX==finishX)pose=new Pose(0,right,0);
            else pose=new Pose(3,right,0);
        }
        return new(X,0,pose,u<1 ? picture:null);
    }

    private Frame? IndoorGrip()
    {
        if(indoors!=IndoorPhase.Down || descent is not (Descent.Ladder or Descent.Rope) || !CanClimb)
            return null;
        int hand=(int)(Math.Abs(height-startHeight)/HomeRoom.Unit(room)/MotionV4.ClimbStep)&1;
        return frames.Cached(OnRope ? 9:8)[hand].Frame;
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
        // A menu or touch can pause the climb before Inside runs. Keep
        // both hands on the support for the entire pause.
        var original=(Touching ? IndoorGrip():null) ?? frame.Action.Extra;
        bool resting=original?.Art is 4 or 7;
        bool seated=original?.Art==7;
        var picture=resting ? IndoorPortrait.Fit(original!.Body):original;
        // The shared shelter is sized for this roster. Keep the walker's
        // actual display scale through placement, rest, descent and takeoff.
        // Only the panel bounds change to accommodate a different posture.
        var neutral=(picture?.Art==4 ? frames.Rest.Prone.Frame:frames.Seat) ?? picture;
        double unit=HomeRoom.Unit(room);
        var reference=neutral==original ? picture:neutral==null ? null:IndoorPortrait.Fit(neutral);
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
            }
        }
        double scale=path.Scale;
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
        // Use the existing painted guide without inventing a support window.
        // Its hit region remains the body. Indoor window masks cover both.
        ClimbDrawing? guide=null;
        if(OnRope && picture is {Art:8 or 9})
        {
            double beam=room.Bottom-16*unit;
            var line=new FrameRoute(Route.FloorArea,X,roomWork.Bottom-30*unit,beam,unit,beam,true,null,X);
            guide=new(line,new RailPose(X,foot,RailPhase.Rope,picture==frames.Cached(9)[0].Frame ? 0:1));
        }
        return frame with {Path=path,Action=frame.Action with {Extra=picture,Center=X},Climbing=guide,
            Sitting=seated,Foot=frame.Foot with {Ground=support,X=X,Y=foot}};
    }
}
