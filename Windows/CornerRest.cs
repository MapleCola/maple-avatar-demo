using System;

namespace Avatar;

// The absence clock advances only on a confirmed floor. A second clock
// counts actual time at a corner, excluding the walk to meet the other pet.
internal sealed partial class CornerRest
{
    internal const double Grace=12, TogetherAfter=30;
    public int Side { get; private set; }
    internal int PartnerLane { get; private set; }=-1;
    private CornerRest? partner;
    public bool Active => Side!=0;
    public bool Waiting { get; private set; }
    public bool Seated { get; private set; }
    public double Since { get; private set; }=double.NaN;
    public double Elapsed { get; private set; }
    public bool LongWait => Elapsed>=TogetherAfter;
    private double absent, nextProbe, lastProbe;
    private bool missing,queued;
    private double step,faceIn,faceAge;
    private double departure=double.PositiveInfinity;
    internal bool Departing { get; private set; }
    internal bool Queued=>queued;
    public double Target { get; private set; }
    internal double NextStep=>step;
    private bool showing,smiling;
    private int blinkCount; // elapsed cycles for the short stop in FreeSpace
    private DesktopArea? front;

    public void Clear()
    {
        margin=null;
        cycles=0;
        ConsumePause();
        Side=0;
        PairWith(null);
        Target=step=0;
        Waiting=Seated=missing=queued=showing=smiling=false;
        Since=double.NaN;
        Elapsed=absent=nextProbe=lastProbe=0;
        departure=double.PositiveInfinity;
        Departing=false;
        faceIn=faceAge=blinkCount=0;
        front=null;
    }

    // A moving panel, a real loss of support, or the user's own placement
    // takes priority. A seated tap and the idle cycle can keep the same seat.
    public bool Update(Excursion trips, Scene scene, DesktopArea area, Walker actor,
        Ground ground, bool solo, bool grounded, bool away, double dt, double now)
    {
        if(considered is {} last && (!grounded || last.Y!=ground.Y ||
           actor.X<last.Left-2*actor.Route.Radius || actor.X>last.Right+2*actor.Route.Radius))
            considered=null;
        if (!grounded || actor.Space.At(actor.Lane)!=actor || !actor.Ready || actor.InTransit ||
            !actor.CanWalk || !actor.CanJump && !actor.CanClimb ||
            actor.Options.Lifestyle==Intensity.Off ||
            (actor.Occluded || actor.PassingBehind) &&
                !(Waiting && Seated && (actor.Space.RoundFor(actor) is {BeforeReveal:true} ||
                    actor.Space.Talking(actor))) ||
            actor.Space.IsHeld(actor) || actor.FinishingDrop || actor.AwaitingLanding ||
            actor.Booking.HasValue || actor.Rail.HasValue || actor.Approach.HasValue ||
            !scene.CanSurveyWindows || (missing || margin!=null) && !scene.HasWindowInventory)
        {
            Clear();
            return false;
        }
        if (away || actor.Touching || actor.PointerDown || actor.Space.Moving)
        {
            if (Waiting)
            {
                ResetExpression();
                if (scene.Resting) {departure=double.PositiveInfinity;Departing=false;}
            }
            else Clear();
            return Waiting;
        }
        if (actor.Space.IsReacting(actor))
        {
            if(!Active)return false;
            if(Brief)ConsumePause();
            // Keep both occupied chairs through a conversation or accepted
            // round. The regular input, visibility and pair checks still run.
            if(actor.Space.Plan.Automatic && Waiting && Seated && scene.HasWindowInventory &&
               actor.Space.RoundFor(actor) is null or {Answer:FriendlyAnswer.Chat or FriendlyAnswer.Play})
                return true;
        }
        // Let a seated exchange finish. After sustained input resume the
        // ordinary walk, giving the next empty-window survey a fresh grace.
        var delta=MotionV4.Delta(dt);
        if (Waiting && !double.IsFinite(departure) && (Departing || scene.ActiveAfterRest(Since)))
            ReserveDepartures(actor,scene,now);
        if (Departing && !actor.Space.IsReacting(actor) && now>=departure)
        {
            // A gesture was already due when the walker reached its corner.
            // Let the first steps after waking use a fresh lifestyle clock.
            actor.Life.Reschedule();
            Clear();
            return false;
        }
        if (missing) absent+=delta;
        if (now>=nextProbe || front!=scene.Front && now-lastProbe>=.32 ||
            !Active && absent>=Grace && !actor.Life.Busy)
        {
            if(actor.Space.Plan is {Automatic:true,Mode:DayMode.Free})
            {
                using var survey=scene.Survey(area.Floor,missing || !scene.HasWindowInventory);
                margin=scene.LocalMargin(actor,ground,Brief);
            }
            if(margin is {} local)
            {
                if(Active && !Brief)Clear();
                margin=local;
                missing=false;
                absent=0;
                front=scene.Front;
                lastProbe=now;
                nextProbe=now+3;
                return RestByWindow(actor,local,delta);
            }
            considered=null;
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
        if(margin is {} gap)return RestByWindow(actor,gap,delta);
        if (!missing || absent<Grace) return false;
        if (Departing) return true;
        if (!Active && actor.Life.Busy) return false;
        if (!Active) actor.NewPath();
        if (Waiting) Elapsed+=delta;
        Plan(actor,ground);
        if ((queued || Math.Abs(Target-actor.X)>.001) && Waiting)
        {
            Waiting=Seated=false;
            ResetExpression();
        }
        return true;
    }

    // Latch the whole line before the first walker vacates it. Confirmation
    // may come near the end of the shared 15-second observation window.
    private static void ReserveDepartures(Walker actor,Scene scene,double now)
    {
        Span<int> line=stackalloc int[MeetingSpace.MaxPets];
        int count=0;
        bool replying=false;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            if(actor.Space.At(i) is not { Ready:true,CanWalk:true,Corner.Waiting:true } peer ||
               peer.Corner.Side!=actor.Corner.Side || !actor.Route.Aligned(peer.Route) ||
               double.IsFinite(peer.Corner.departure) ||
               !peer.Corner.Departing && !scene.ActiveAfterRest(peer.Corner.Since)) continue;
            replying|=actor.Space.IsReacting(peer);
            int j=count++;
            while(j>0 && (peer.X-actor.Space.At(line[j-1])!.X)*actor.Corner.Side<0)
            {
                line[j]=line[j-1];
                j--;
            }
            line[j]=i;
        }
        for(int i=0;i<count;i++)
        {
            var rest=actor.Space.At(line[i])!.Corner;
            rest.Departing=true;
            if (!replying)
            {
                rest.departure=now+3*i;
                rest.PairWith(null);
            }
        }
    }

    internal bool Approaching=>Active || missing && absent>=Grace-.25;

    // A detached seat can disappear while the other pet is asleep. Drop
    // both ends now, before a replacement is assigned the same lane.
    private void PairWith(Walker? peer)
    {
        if(partner==peer?.Corner) return;
        if(partner?.partner==this)
        {
            partner.partner=null;
            partner.PartnerLane=-1;
        }
        partner=peer?.Corner;
        PartnerLane=peer?.Lane ?? -1;
    }

    private void Plan(Walker actor,Ground ground)
    {
        Span<int> lanes=stackalloc int[MeetingSpace.MaxPets];
        var row=new RestRow(actor,lanes,false);
        var dpi=actor.Route.Dpi;
        int split=row.Split();
        if(row.RestSide!=0)split=row.RestSide<0 ? row.Count:0;
        else if(row.Count==1)
        {
            if(Side==0) Side=actor.Refuge.PreferredCorner;
            if(Side==0) Side=actor.X<actor.Route.Center ? -1:1;
            if(row.LeftBlocked && !row.RightBlocked) Side=1;
            if(row.RightBlocked && !row.LeftBlocked) Side=-1;
            split=Side<0 ? 1:0;
        }
        else if(row.Count==2 && LongWait && row.Space>=24*dpi)
        {
            var peer=row[1-row.Index];
            if(peer.Corner.LongWait)
            {
                var first=Since<peer.Corner.Since || Since==peer.Corner.Since && actor.Lane<peer.Lane ? actor:peer;
                var second=first==actor ? peer:actor;
                int preferred=first.Refuge.PreferredCorner;
                if(preferred==0) preferred=second.Refuge.PreferredCorner;
                if(preferred==0) preferred=first.Corner.Side;
                split=preferred<0 ? 2:0;
            }
        }
        Side=row.Index<split ? -1:1;
        // Count from the inside, so each pair has a free side for departure.
        int rank=Side<0 ? split-1-row.Index:row.Index-split;
        int mate=row.Index+(rank%2==0 ? Side:-Side);
        PairWith(row.Space>=0 && mate>=0 && mate<row.Count && (mate<split)==(Side<0)
            && row[mate].Corner.Active ? row[mate]:null);
        Target=ground.Clamp(row.Corner(Side));
        step=row.StepToward(Target);
        queued=Math.Abs(step-Target)>.001;
    }


    // An interrupted smile or blink must not resume after a long exchange.
    internal void ResetExpression()
    {
        finished=showing=smiling=false;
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
        finished=false;
        if (frames.Seat is not {} seat) return null;
        if (!showing)
        {
            if (faceIn<=0) faceIn=2.4+3.6*rng.NextDouble();
            faceIn-=dt*(.72+.53*actor.Pace);
            if (faceIn>0) return seat;
            showing=true;
            faceAge=0;
            blinkCount++;
            // A passing reply needs someone to receive it. Sample once per
            // pause, with at least one blink between smiles.
            bool company=actor.Space.At(PartnerLane) is {VisibleOnPath:true,Corner.Seated:true} peer &&
                peer.Corner.Side==Side && actor.Route.Aligned(peer.Route);
            smiling=!smiling && (!actor.Space.Plan.Automatic || company) &&
                frames.SeatedSlot(Greeting.Smile)?.Frame is {Walkable:true,Art:7,Expression:2} &&
                rng.NextDouble()<.25;
        }
        faceAge+=dt;
        if (smiling)
        {
            if (faceAge>=1.1) {showing=false;finished=ready=true;}
            return frames.SeatedSlot(Greeting.Smile)?.Frame ?? seat;
        }
        var eyes=frames.Expressions;
        int frame=(int)(faceAge*MotionTempo.BlinkRate(actor.Tempo.Scale));
        if (frame>=3) {showing=false;finished=ready=true;return seat;}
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
        if (Math.Abs(X-Corner.NextStep)>.001)
        {
            standing=0;
            right=Corner.NextStep>X;
            double before=stride.Distance;
            X=stride.Walk(X,Corner.NextStep,path.TravelScale,dt,Tempo.Fps);
            if (stride.Distance>before) lastStep=now;
            Remaining=Math.Abs(Corner.Target-X);
            return new(X,0,new Pose(3+stride.Index,right,0),
                Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
        }
        Remaining=0;
        if(Corner.Queued)
            return new(X,0,new Pose(0,right,0),null);
        var peer=Corner.Brief ? space.Other(this):space.At(Corner.PartnerLane);
        right=peer is {Corner.Waiting:true} && peer.Corner.Side==Corner.Side &&
            Route.Aligned(peer.Route) && (!Corner.Brief || Corner.SharesMargin(this,peer)) ? peer.X>X : Corner.Side<0;
        standing+=dt*Tempo.Scale;
        var seat=Corner.Pose(frames,this,random ?? Random.Shared,dt);
        Corner.Arrive(now,seat!=null);
        return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),seat,seat!=null);
    }
}
