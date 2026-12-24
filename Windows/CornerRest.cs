using System;

namespace Avatar;

// The absence clock advances only on a confirmed floor. A second clock
// counts actual time at a corner, excluding the walk to meet the other pet.
internal sealed class CornerRest
{
    internal const double Grace=12, TogetherAfter=30;
    public int Side { get; private set; }
    public bool Active => Side!=0;
    public bool Waiting { get; private set; }
    public bool Seated { get; private set; }
    public double Since { get; private set; }=double.NaN;
    public double Elapsed { get; private set; }
    public bool LongWait => Elapsed>=TogetherAfter;
    private double absent, nextProbe, lastProbe;
    private bool missing,joined;
    private double target,faceIn,faceAge;
    private bool showing,smiling;
    private int blinkCount;
    private DesktopArea? front;

    public void Clear()
    {
        Side=0;
        Waiting=Seated=missing=joined=showing=smiling=false;
        Since=double.NaN;
        Elapsed=absent=nextProbe=lastProbe=0;
        faceIn=faceAge=blinkCount=0;
        front=null;
    }

    // A moving panel, a real loss of support, or the user's own placement
    // takes priority. A seated tap and the idle cycle can keep the same seat.
    public bool Update(Excursion trips, Scene scene, DesktopArea area, Walker actor,
        Ground ground, bool solo, bool grounded, bool away, double dt, double now)
    {
        if (!grounded || !actor.CanWalk || !actor.CanJump && !actor.CanClimb ||
            actor.Options.Lifestyle==Intensity.Off || actor.Occluded || actor.PassingBehind ||
            actor.Space.IsHeld(actor) || actor.FinishingDrop || actor.AwaitingLanding ||
            actor.Booking.HasValue || actor.Rail.HasValue || actor.Approach.HasValue ||
            !scene.CanSurveyWindows || missing && !scene.HasWindowInventory)
        {
            Clear();
            return false;
        }
        if (away || actor.Touching || actor.PointerDown || actor.Space.Moving)
        {
            if (Waiting) ResetExpression();
            else Clear();
            return Waiting;
        }
        if (actor.Space.Reacting && !Active) return false;
        var delta=MotionV4.Delta(dt);
        if (missing) absent+=delta;
        if (now>=nextProbe || front!=scene.Front && now-lastProbe>=.32 ||
            !Active && absent>=Grace && !actor.Life.Busy)
        {
            bool? available=trips.HasDestination(scene,area,actor,ground,solo,missing);
            if (available!=false)
            {
                Clear();
                front=scene.Front;
                lastProbe=now;
                nextProbe=now+3;
                return false;
            }
            missing=true;
            front=scene.Front;
            lastProbe=now;
            nextProbe=now+(Active || absent>=Grace ? 1:3);
        }
        if (!missing || absent<Grace) return false;
        if (!Active && actor.Life.Busy) return false;
        var peer=actor.Space.Other(actor);
        if (peer is not {Ready:true,InTransit:false} || !actor.Route.Aligned(peer.Route)) peer=null;
        if (!Active)
        {
            actor.NewPath();
            Side=actor.Refuge.PreferredCorner;
            if (Side==0) Side=actor.X<actor.Route.Center ? -1:1;
            if (peer!=null)
            {
                // Keep their left-to-right order, never cross a sleeping or
                // stationary neighbour to get to a previously favoured side.
                Side=OnLeft(actor,peer) ? -1:1;
                if (peer.Corner.Active && peer.Corner.Side==Side) Side=-Side;
            }
        }
        if (Waiting) Elapsed+=delta;
        if (LongWait && peer is {Corner.LongWait:true} &&
            actor.Route.Right-actor.Route.Left>=2*(actor.Route.Radius+peer.Route.Radius)+24*actor.Route.Dpi)
        {
            // Both walkers independently choose the same anchor, even when
            // their callbacks are delivered in reverse order.
            var first=Since<peer.Corner.Since || Since==peer.Corner.Since && actor.Lane==0 ? actor : peer;
            var second=first==actor ? peer : actor;
            int preferred=first.Refuge.PreferredCorner;
            if (preferred==0) preferred=second.Refuge.PreferredCorner;
            Side=preferred!=0 ? preferred : first.Corner.Side;
            joined=true;
        }
        var gap=8*actor.Route.Dpi;
        // Ground already includes this walker's radius. The inner pet
        // leaves the outer pet's entire width plus a small clear gap.
        if (joined && peer is {Corner.LongWait:true} && OnLeft(actor,peer)!=(Side<0))
            gap+=2*peer.Route.Radius+6*actor.Route.Dpi;
        target=ground.Clamp(Side<0 ? ground.Left+gap : ground.Right-gap);
        target=Passage.StopAtPeer(actor,target);
        if (Math.Abs(target-actor.X)>.001 && Waiting)
        {
            Waiting=Seated=false;
            ResetExpression();
        }
        return true;
    }

    private static bool OnLeft(Walker a,Walker b) => a.X<b.X || a.X==b.X && a.Lane==1;
    public double Target=>target;

    // An interrupted smile or blink must not resume after a long exchange.
    internal void ResetExpression()
    {
        showing=smiling=false;
        faceIn=faceAge=0;
    }

    public void Arrive(double now,bool seated)
    {
        if (double.IsNaN(Since)) Since=now;
        Waiting=true;
        Seated=seated;
    }

    // Reuse only images already available to this seated pet. Slow input
    // spaces out expressions, but never changes the duration of an eyelid.
    public Frame? Pose(GreetingFrames frames,Walker actor,Random rng,double dt)
    {
        if (frames.Seat is not {} seat) return null;
        if (!showing)
        {
            if (faceIn<=0) faceIn=2.4+3.6*rng.NextDouble();
            faceIn-=dt*(.72+.53*actor.Pace);
            if (faceIn>0) return seat;
            showing=true;
            faceAge=0;
            smiling=++blinkCount%4==0 && frames.SeatedSlot(Greeting.Smile)?.Frame is {Walkable:true};
        }
        faceAge+=dt;
        if (smiling)
        {
            if (faceAge>=1.1) showing=false;
            return frames.SeatedSlot(Greeting.Smile)?.Frame ?? seat;
        }
        var eyes=frames.Expressions;
        int frame=(int)(faceAge*MotionTempo.BlinkRate(actor.Tempo.Scale));
        if (frame>=3) {showing=false;return seat;}
        return eyes[0].Frame!=null && eyes[1].Frame!=null && eyes[2].Frame!=null ?
            eyes[frame].Frame : seat;
    }
}

internal sealed partial class Walker
{
    public CornerRest Corner { get; }=new();

    private Performance AtCorner(WalkTrack path,double dt,double now)
    {
        pause=bout=0;
        if (Math.Abs(X-Corner.Target)>.001)
        {
            standing=0;
            right=Corner.Target>X;
            double before=stride.Distance;
            X=stride.Walk(X,Corner.Target,path.TravelScale,dt,Tempo.Fps);
            if (stride.Distance>before) lastStep=now;
            Remaining=Math.Abs(Corner.Target-X);
            return new(X,0,new Pose(3+stride.Index,right,0),
                Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
        }
        Remaining=0;
        var peer=space.Other(this);
        right=peer is {Corner.Waiting:true} && peer.Corner.Side==Corner.Side &&
            Route.Aligned(peer.Route) ? peer.X>X : Corner.Side<0;
        standing+=dt*Tempo.Scale;
        var seat=Corner.Pose(frames,this,random ?? Random.Shared,dt);
        Corner.Arrive(now,seat!=null);
        return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),seat,seat!=null);
    }
}
