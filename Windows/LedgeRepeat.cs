using System;
using System.Windows;

namespace Avatar;

// Only compare actual travel on one uninterrupted, short, exposed ledge.
// Direction changes in the animation (e.g. a reply) are not steps.
internal struct LedgeRepeat
{
    private Ground segment, skipped;
    private nint placed;
    private int direction, turns;
    private double x, moved, turned, low, high, pauseUntil, retryAt;

    public void Placed(nint target)
    {
        placed=target;
        Clear();
    }

    private void Clear()
    {
        segment=default;
        direction=turns=0;
        pauseUntil=0;
    }

    public bool Paused(double now)=>now<pauseUntil;
    public bool Avoids(Ground part,double now)=>now<retryAt && skipped==part;
    public bool Manual=>placed!=0;

    public bool Observe(Ground ground,double current,double radius,bool walking,double now)
    {
        if (ground.Id!=placed) placed=0;
        double span=ground.Right-ground.Left;
        if (!walking || ground.Id==0 || span<=0 ||
            span>Math.Clamp(2*radius,128*ground.Dpi,240*ground.Dpi))
        {
            Clear();
            return false;
        }
        if (segment==ground && Paused(now)) return false;
        if (segment!=ground || now-moved>1.5)
        {
            Clear();
            segment=ground;
            x=current;
            moved=now;
            return false;
        }
        if (Math.Abs(current-x)<.001) return false;
        int next=Math.Sign(current-x);
        bool reversal=direction!=0 && next!=direction;
        double end=x;
        direction=next;
        x=current;
        moved=now;
        if (!reversal) return false;

        // Require A-B-A-B, with both repeated turns close to their own
        // earlier endpoint. A slow outing or variable goals starts afresh.
        double tolerance=Math.Min(8*ground.Dpi,span*.1);
        double same=next>0 ? low:high,other=next>0 ? high:low;
        if (now-turned>2.4 || turns>0 && Math.Abs(end-other)<span*.6 ||
            turns>=2 && Math.Abs(end-same)>tolerance)
            turns=0;
        if (next>0) low=end; else high=end;
        turned=now;
        return ++turns>=4;
    }

    public void Pause(double now)=>pauseUntil=now+2;

    public void Leave(Ground ground,double now)
    {
        Clear();
        // Per walker and fragment only. This never touches the shared
        // user pull-down list or prevents an explicit drop onto the window.
        skipped=ground;
        retryAt=now+20;
    }
}

internal sealed partial class Walker
{
    internal LedgeRepeat Ledge;
    internal bool SkipsLedge(Ground part)=>Ledge.Avoids(part,lastNow);

    private Performance? RestOnLedge(double now) =>
        Ledge.Paused(now) && !Idle && Reaction==null && !Home.Busy
            ? new(X,0,new Pose(MotionV4.Stand(now*1000),right,0),null) : null;
}

internal sealed partial class WalkMotion
{
    private bool BreakRepeat(Scene scene,Walker actor,ref DesktopArea area,
        bool interrupted,ref double dt,double now)
    {
        var foot=transit.Point;
        var ground=foot.Ground;
        bool walking=ground.Id!=0 && !interrupted && !onPopup && !carried &&
            area==previous && area.Target==ground.Id && takeoff==null &&
            foot.Mode==TravelMode.Walking && dt>0 && actor.Ready && actor.CanWalk &&
            !actor.InTransit && !actor.Idle && !actor.Life.Busy && !actor.Touching &&
            !actor.PointerDown && !actor.FinishingDrop && !actor.AwaitingLanding &&
            !actor.Home.Busy && !actor.Space.Moving && !actor.Space.IsReacting(actor) &&
            actor.Booking==null && actor.Approach==null && actor.Rail==null;
        if (!actor.Ledge.Observe(ground,actor.X,actor.Route.Radius,walking,now))
            return actor.Ledge.Paused(now);

        if (!actor.Ledge.Manual && (actor.CanJump || actor.CanClimb) &&
            scene.HasWindowInventory && scene.Follow(ground.Id)==area &&
            Passage.ClearBelow(actor,actor.X,foot.Y))
        {
            var point=new Point(actor.X,foot.Y);
            var next=DropPlacement.Choose(scene,area.Floor,point,bounds,lane,false,ground.Id,solo,size,actor);
            if (scene.HasWindowInventory && next.Ground.Supports(point.X) && next.Ground.Y>point.Y)
            {
                actor.Ledge.Leave(ground,now);
                excursion.Cancel(actor,true);
                Pin(next,point,now);
                actor.NewPath();
                area=next.Area;
                dt=0;
                return true;
            }
        }
        actor.Ledge.Pause(now);
        return true;
    }
}
