using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Scene
{
    internal bool DisplayPassClear(Rect area,double now) =>
        !Block.BlocksTravel(area) && source.DisplayPassClear(area,now);

    // The cursor adapter may return the *nearest* display for points in a
    // gap. Its work area and physical edge must still meet the departure.
    internal DesktopArea ProbeFloor(double x,double y) => At(new Point(x,y),default);
}

internal sealed partial class Walker
{
    internal Performance DisplayStride(double goal,double scale,double dt,double now,bool manual,int look)
    {
        lastNow=now;
        if(look!=0)right=look>0;
        if(goal==X || dt<=0)return new(X,0,new Pose(0,right,0),null);
        if(look==0 && !manual)right=goal>X;
        if(!manual)dt*=UserPace.StrideScale(Pace,ActivityLift);
        X=stride.Walk(X,goal,scale,dt,Tempo.Fps);
        lastStep=now;
        Remaining=Math.Abs(goal-X);
        return new(X,0,new Pose(3+stride.Index,right,0),
            Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
    }
}

internal sealed partial class WalkMotion
{
    // Only the transient support spans both monitors. Persistent floor pins,
    // scale preferences and later visits always name one actual monitor.
    private sealed class DisplayPass(DesktopArea from,DesktopArea to,WalkTrack start,WalkTrack end,
        int sign,double seam,double leave,double enter,Rect swept,Rect clip,bool direct)
    {
        internal readonly DesktopArea From=from,To=to;
        internal readonly int Sign=sign;
        internal readonly double Seam=seam,Leave=leave,Enter=enter;
        internal readonly Rect Swept=swept,Clip=clip;
        internal bool Direct=direct;
        internal bool Clearing=>From==To;
        internal Corridor Support(Corridor floor)=>Clearing
            ? floor with {Left=floor.Left-floor.Radius,Right=floor.Right+floor.Radius}
            : floor with {Left=Clip.Left,Right=Clip.Right};
        internal int Settling;
        internal AirPath? Flight;
        internal double Age;
        internal double CheckAt;
        internal WalkTrack Track(double x)
        {
            // A change of DPI is not a change in world position. Keep the
            // foot fixed and grow its envelope continuously around the pivot.
            double u=Math.Clamp((x-Leave)/(Enter-Leave),0,1);
            if(u<=0)return start;
            if(u>=1)return end;
            double Mix(double a,double b)=>a+(b-a)*u;
            double anchor=Math.Ceiling(Mix(start.AnchorY,end.AnchorY));
            return start with { Width=Math.Ceiling(Mix(start.Width,end.Width)),
                Scale=Mix(start.Scale,end.Scale),BaseScale=Mix(start.TravelScale,end.TravelScale),
                Height=anchor+Math.Ceiling(Mix(start.Height-start.AnchorY,end.Height-end.AnchorY)),
                AnchorY=anchor,Top=From.Work.Bottom-anchor };
        }
    }
    private DisplayPass? crossing;
    internal bool CrossingDisplay=>crossing!=null;
    private double nextDisplayWalk,nextDirectProbe;
    private int directSide;

    // Called before ordinary direct floor movement, also on key-up. Reversing
    // a held key reverses the actual walk, never the global display origin.
    internal bool TryDisplayWalk(Scene scene,Walker actor,int direction,double dt,double now,out WalkResult result)
    {
        result=default;
        if(crossing==null && (direction is not (-1 or 1) ||
            !TryBeginDisplayWalk(scene,actor,direction,dt,now,true)))return false;
        result=ContinueDisplayWalk(scene,actor,Math.Sign(direction),dt,now,false);
        return true;
    }

    private bool TryBeginDisplayWalk(Scene scene,Walker actor,int sign,double dt,double now,bool direct)
    {
        if(direct ? directSide==sign && now<nextDirectProbe : now<nextDisplayWalk)return false;
        if(!started || MotionV4.Delta(dt)<=0 || scene.Resting || actor.Space.Plan.Mode!=DayMode.Free ||
            !direct && (!actor.Space.Plan.Automatic || actor.Life.Busy || actor.PassingBehind ||
                actor.PartialCover!=0 || actor.Approach.HasValue || actor.WatchingGame) ||
            actor.Occluded || actor.PointerDown || !direct && actor.Touching || actor.Space.Moving ||
            actor.Space.IsReacting(actor) || actor.FinishingDrop || actor.AwaitingLanding ||
            actor.Booking.HasValue || actor.Rail.HasValue || actor.InHome || actor.HeadingHome ||
            actor.Home.Busy || actor.PlayingPointer || actor.LedgeEngaged ||
            actor.SizePercent!=size || onPopup || grip!=null || ascentRun!=null || takeoff!=null ||
            transit.Point is not { Mode:TravelMode.Walking,Ground.Id:0 } ||
            pinned is not {Target:0} a || previous!=a || DisplayArea!=a || !Usable(a))return false;
        double seam=sign>0 ? a.Work.Right:a.Work.Left;
        if(seam!=(sign>0 ? a.Monitor.Right:a.Monitor.Left))return false;
        double edge=seam-sign*floor.Radius;
        double gap=(edge-actor.X)*sign;
        if(gap<-.001 || gap>(direct ? MotionV4.Rate(actor.SpeedPercent)*dt : 48)*bottom.TravelScale+.001)
            return false;
        if(direct){directSide=sign;nextDirectProbe=now+.20;}
        else nextDisplayWalk=now+2;
        // Probe inside the common strip, including a neighbour whose Dock
        // raises its work floor a little above this one.
        double y=a.Work.Bottom-1-MotionV4.JumpHeight*.55*bottom.TravelScale;
        if(scene.ProbeFloor(seam-sign,y)!=a)return false;
        var b=scene.ProbeFloor(seam+sign,y);
        if(!Usable(b) || a.DisplayId!=0 && b.DisplayId==a.DisplayId ||
            seam!=(sign>0 ? b.Monitor.Left:b.Monitor.Right) ||
            seam!=(sign>0 ? b.Work.Left:b.Work.Right))return false;
        var other=Pad(WalkTrack.Place(b,bounds,lane,out _,solo,size),b.Work);
        var there=Corridor.For(b,other,false);
        double top=Math.Max(a.Work.Top,b.Work.Top);
        double high=Math.Min(a.Work.Bottom,b.Work.Bottom);
        double ceiling=high-Math.Max(bottom.AnchorY,other.AnchorY);
        if(ceiling<top || b.Work.Width<2*there.Radius+32*other.TravelScale ||
            a.Work.Width<2*floor.Radius+32*bottom.TravelScale)return false;
        double enter=seam+sign*there.Radius;
        AirPath? flight=null;
        if(a.Work.Bottom!=b.Work.Bottom)
        {
            // A change of height cannot be walked as a ramp. Use only a
            // normal reachable jump between supports, never a boosted arc
            // or an unsolicited jump while the user is holding a direction.
            double scale=bottom.TravelScale;
            double height=MotionV4.JumpHeight*scale;
            double rise=a.Work.Bottom-b.Work.Bottom;
            if(direct || !actor.CanJump || Math.Abs(rise)>.55*height)return false;
            // For y(t)=y0-rise*t-4*h*t*(1-t), the foot clears the higher
            // edge at t=rise/(4*h). Keep the whole body on its own side
            // until that point, and symmetrically on the way down.
            double clearance=Math.Abs(rise)/(4*height-Math.Abs(rise));
            if(rise>0 && gap<2*there.Radius*clearance)return false;
            if(rise<0)enter+=sign*(gap+2*floor.Radius)*clearance;
            if(!Ground.Of(there).Supports(enter) || Math.Abs(enter-actor.X)>220*Math.Min(scale,other.TravelScale) ||
                JumpArc.Plan(actor.X,a.Work.Bottom,enter,b.Work.Bottom,scale,top+Math.Max(bottom.AnchorY,other.AnchorY),0)
                    is not {} arc)return false;
            ceiling-=arc.Height;
            edge=actor.X;
            flight=AirPath.Jump(edge,a.Work.Bottom,enter,b.Work.Bottom,arc.Height,arc.Duration);
        }
        double x0=actor.X-sign*floor.Radius,x1=enter+sign*there.Radius;
        double below=Math.Min(Math.Min(a.BottomSpace,b.BottomSpace),
            Math.Max(bottom.Height-bottom.AnchorY,other.Height-other.AnchorY));
        var swept=new Rect(Math.Min(x0,x1),ceiling,Math.Abs(x1-x0),Math.Max(a.Work.Bottom,b.Work.Bottom)+below-ceiling);
        if(!scene.DisplayPassClear(swept,now))return false;
        // Sample only once on an eligible approach. Keep the ordinary walk
        // and its random stream exactly as before on a single display.
        if(!direct)
        {
            nextDisplayWalk=now+12;
            if((random??Random.Shared).NextDouble()>.38)return false;
        }
        var clip=new Rect(Math.Min(a.Work.Left,b.Work.Left),top,a.Work.Width+b.Work.Width,
            high+below-top);
        crossing=new(a,b,bottom,other,sign,seam,edge,enter,swept,clip,direct) {CheckAt=now+.12,Flight=flight};
        if(flight.HasValue)actor.Life.Needs.Hop();
        excursion.Cancel(actor,true);
        actor.NewPath();
        walkedSeconds=lastStrideRate=0;
        return true;
    }

    private static bool Usable(DesktopArea a) =>
        a.Dpi>0 && double.IsFinite(a.Dpi) && a.Work.Width>=80 && a.Work.Height>=80 &&
        double.IsFinite(a.Work.Left) && double.IsFinite(a.Work.Top) &&
        double.IsFinite(a.Work.Right) && double.IsFinite(a.Work.Bottom) &&
        a.Monitor.Contains(a.Work);

    private void SetDisplayFloor(DesktopArea area)
    {
        pinned=previous=DisplayArea=area;
        pinnedPart=null;
        firstBlock=default;
        avoid=false;
        preferred=bottom=Pad(WalkTrack.Place(area,bounds,lane,out _,solo,size),area.Work);
        ledge=floor=Corridor.For(area,bottom,false);
        followAt=0;
    }

    private WalkResult ContinueDisplayWalk(Scene scene,Walker actor,int? key,double dt,double now,bool stop)
    {
        var pass=crossing!;
        dt=MotionV4.Delta(dt);
        int sign=pass.Sign;
        bool onNext=(actor.X-pass.Seam)*sign>=0;
        if(now>=pass.CheckAt || !key.HasValue && pass.Direct || pass.Flight.HasValue && pass.Age+dt*1000>=MotionV4.JumpSeconds*1000)
        {
            pass.CheckAt=now+.12;
            double y=Math.Min(pass.From.Work.Bottom,pass.To.Work.Bottom)-1;
            var a=pass.Clearing ? scene.SupportFloor(new Point(actor.X,y),pass.From) :
                scene.ProbeFloor(pass.Seam-sign,y);
            var b=pass.Clearing ? a:scene.ProbeFloor(pass.Seam+sign,y);
            if(a!=pass.From || b!=pass.To)
                return RecoverDisplay(scene,actor,pass,a,b,now);
        }
        if(pass.Flight is {} arc)
        {
            // Input changes cannot reverse a committed jump. Host masking
            // continues for the whole flight. A missing display was handled above.
            pass.Age+=dt*1000;
            if(pass.Age<MotionV4.JumpSeconds*1000)
            {
                var point=arc.After(pass.Age);
                if((point.X-pass.Seam)*sign>=0 && DisplayArea!=pass.To)SetDisplayFloor(pass.To);
                var support=pass.Support(floor);
                actor.Place(support,point.X,true);
                actor.FaceJump(sign);
                var foot=new TransitPoint(Ground.Of(support),point.X,point.Y,TravelMode.Skip,pass.Age);
                return new WalkResult(pass.Track(point.X),new(point.X,0,new(0,sign>0,0),null),foot,true,false)
                    {DisplayClip=pass.Clip};
            }
            SetDisplayFloor(pass.To);
            actor.Place(floor,pass.Enter,false);
            transit.Reset(Ground.Of(floor),pass.Enter);
            FinishDisplay(actor,now);
            return new(bottom,new(pass.Enter,0,new(0,sign>0,0),null),transit.Point,false,false);
        }
        if((pass.Clearing || pass.Settling!=0) && transit.Point.Mode!=TravelMode.Walking)
        {
            var ground=Ground.Of(pass.Support(floor));
            var landing=pass.Track(actor.X);
            var foot=transit.Update(ground,ground,landing.TravelScale,dt,true,false,pass.Clip.Top+landing.AnchorY);
            return new WalkResult(landing,new(foot.X,0,new(0,actor.FacingRight,0),null),foot,foot.Flying,false)
                {DisplayClip=pass.Clip};
        }
        // Changing modes or losing focus never restarts a trip. Finish
        // clearing the edge on the side already holding the feet.
        if(key.HasValue)pass.Direct=true;
        if(pass.Settling==0 && (stop || pass.Direct && !key.HasValue ||
            actor.Space.Plan.Mode!=DayMode.Free || !pass.Direct && !actor.CanWalk ||
            !scene.DisplayPassClear(pass.Swept,now)))
            pass.Settling=onNext ? sign:-sign;
        int direction=pass.Settling!=0 ? pass.Settling : key ?? sign;
        int look=direction;
        double scale=pass.Track(actor.X).TravelScale;
        double start=actor.X,stride=0;
        var drive=key.HasValue && pass.Settling==0 ? actor.Drive:null;
        double rate=MotionV4.Rate(actor.SpeedPercent)*scale;
        Performance action=default;
        if(drive!=null)
        {
            actor.FaceJump(look);
            actor.X=ManualDrive.MoveWithin(ref drive.Velocity,start,pass.Clip.Left,pass.Clip.Right,
                rate,direction,dt,false,out stride);
            direction=Math.Sign(actor.X-start);
        }
        else
        {
            double goal=direction==0 ? actor.X : direction==sign ? pass.Enter:pass.Leave;
            if(direction==-sign && (actor.X-pass.Leave)*sign<0)goal=actor.X;
            action=actor.DisplayStride(goal,scale,dt,now,pass.Direct,look);
        }
        var owner=(actor.X-pass.Seam)*sign>=0 ? pass.To:pass.From;
        if(owner!=DisplayArea)SetDisplayFloor(owner);
        bool done=direction!=0 && (actor.X-(direction==sign ? pass.Enter:pass.Leave))*direction>=0;
        if(drive!=null)
        {
            // The seam is not a wall. Spend the rest of this tick on
            // the new floor and keep the same gait and idle animation.
            if(done)actor.X=floor.Clamp(actor.X);
            int pose=drive.WalkPose(actor,stride,rate,dt);
            action=new(actor.X,0,new(pose,actor.FacingRight,0),null);
        }
        var path=done ? bottom:pass.Track(actor.X);
        var route=done ? floor:pass.Support(floor);
        actor.Place(route,actor.X,!done,0);
        transit.Reset(Ground.Of(route),actor.X);
        if(done)FinishDisplay(actor,now);
        return new WalkResult(path,action,transit.Point,false,false){DisplayClip=done ? null:pass.Clip};
    }

    private void FinishDisplay(Walker actor,double now)
    {
        crossing=null;
        nextDisplayWalk=now+65+50*(random??Random.Shared).NextDouble();
        nextDirectProbe=0;
        actor.NewPath();
    }

    private WalkResult RecoverDisplay(Scene scene,Walker actor,DisplayPass pass,DesktopArea a,DesktopArea b,double now)
    {
        // Prefer the still-present owner. If it vanished, choose the adjacent
        // live floor, not an unrelated foreground display or the old home.
        var area=scene.SupportFloor(new Point(actor.X,DisplayArea.Work.Bottom-1),DisplayArea);
        bool attached=area.DisplayId!=0 && area.DisplayId==DisplayArea.DisplayId && area!=DisplayArea;
        if(!attached && area!=a && area!=b)
            area=a==pass.From ? a:b==pass.To ? b:area;
        if(!Usable(area))area=Usable(a) ? a:Usable(b) ? b:DisplayArea;
        double x=actor.X;
        if(attached)
            x=area.Work.Left+(actor.X-DisplayArea.Work.Left)*area.Dpi/DisplayArea.Dpi;
        var prior=DisplayArea;
        SetDisplayFloor(area);
        crossing=null;
        nextDisplayWalk=nextDirectProbe=now+1;
        actor.NewPath();
        // Do not snap inward by half a body when the other monitor disappears.
        // If the foot itself was lost, expose it at the nearest live pixel.
        x=Math.Clamp(x,area.Work.Left+1,area.Work.Right-1);
        double end=floor.Clamp(x);
        var route=floor;
        if(x!=end)
        {
            int sign=Math.Sign(end-x);
            crossing=new(area,area,bottom,bottom,sign,x,x,end,area.Work,area.Work,pass.Direct)
                {Settling=sign,CheckAt=now+.12};
            route=crossing.Support(floor);
        }
        // A second screen notification may arrive while the first recovery
        // is still falling. Preserve its instantaneous vertical velocity.
        var pending=pass.Flight?.After(pass.Age);
        if(pass.Clearing && transit.Point.Flying)pending=transit.Ballistic;
        if(pending is {} air)
        {
            air=air with {X=x,Vx=0};
            if(attached)
            {
                // Local height follows a moved display. Insets alone do not
                // transport an airborne foot to a different screen position.
                double ratio=area.Dpi/prior.Dpi;
                air=air with {Y=area.Monitor.Top+(air.Y-prior.Monitor.Top)*ratio,
                    Vy=air.Vy*ratio,Gravity=air.Gravity*ratio};
            }
            transit.LoseSupport(x,air.Y,Ground.Of(route),bottom.TravelScale,air);
        }
        else transit.Reset(Ground.Of(route),x);
        actor.Place(route,x,CrossingDisplay || transit.Point.Hold,transit.Point.Flying ? null:0);
        return new WalkResult(bottom,new Performance(x,0,new Pose(0,actor.FacingRight,0),null),transit.Point,transit.Point.Flying,false)
            {DisplayClip=crossing?.Clip};
    }
}
