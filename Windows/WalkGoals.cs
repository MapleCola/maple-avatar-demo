using System;

namespace Avatar;

// Goals are local fractions of the usable foot span. A moved window carries the goals
// along with the walker. Only the last four completed segments are remembered.
internal sealed class WalkGoals(Random random)
{
    private readonly (double Start, double Stop)[] history = new (double, double)[4];
    private int count, write;
    private double start, goal;
    private bool active, depart;
    private double? oldX;
    private nint? platform;
    public double? Approach { get; private set; }

    // Only a freely chosen walk *and* its following peaceful pause count.
    // This context lives for one leg. Relocation, a greeting or a forced
    // pause cancels it, and a visit to a favorite never teaches itself.
    private bool free, voluntary, visiting;
    private int leavingCorner;
    public bool Visiting => visiting;
    private double initialDistance, settling;
    private Corridor support;

    // An unseen passerby cannot crowd a walk or interrupt a visit. Keep
    // the place of someone already resting or committed to a landing.
    private static bool OccupiesPlace(Walker peer) =>
        !peer.WalkThrough || peer.VisibleOnPath || peer.Idle || peer.LastSitting ||
        peer.Corner.Waiting || peer.Booking.HasValue || peer.Rail.HasValue;

    private void CancelVisit()
    {
        if(visiting) active=false;
        voluntary=visiting=false;
        support=default;
        settling=0;
    }

    public void Observe(Walker actor,bool allowLife,double dt,double pause)
    {
        var route=actor.Route;
        free=allowLife && dt>0 && actor.CanWalk && actor.Options.Lifestyle!=Intensity.Off &&
            !actor.Corner.Active && !actor.InTransit && !actor.Idle && !actor.Dozing && !actor.Touching &&
            !actor.PointerDown && !actor.FinishingDrop && !actor.AwaitingLanding &&
            !actor.Occluded && !actor.PassingBehind && actor.PartialCover==0 &&
            !actor.Space.Moving && !actor.Space.IsReacting(actor) && !actor.Space.Avoids(route.Platform.Window) &&
            !actor.Booking.HasValue && !actor.Rail.HasValue && !Approach.HasValue &&
            route.Platform.Work.Width>0 && route.Right-route.Left-2*route.Radius>=100*route.Dpi;
        // Only the first leg away from a seated row may start in company.
        // Count walking from the first frame clear of every neighbour.
        if(leavingCorner!=0) initialDistance=actor.Walked;
        bool besideSeat=false;
        if(free)
        {
            foreach(var peer in new Passage.Neighbours(actor))
            {
                if(peer.Route.Platform!=route.Platform || !OccupiesPlace(peer)) continue;
                double gap=Math.Abs(actor.X-peer.X);
                bool near=gap<=actor.Space.NoticeDistance(actor,peer);
                // A close-range setting may put the adjacent seat just
                // outside notice distance. Still leave toward open space.
                if(leavingCorner!=0 && peer.Corner.Waiting && peer.Corner.Side==leavingCorner &&
                    (peer.X-actor.X)*leavingCorner>0 &&
                    (near || !active && gap<=route.Radius+peer.Route.Radius+24*route.Dpi))
                    besideSeat=true;
                else if(near) free=false;
            }
        }
        if(!besideSeat) leavingCorner=actor.Corner.Waiting ? actor.Corner.Side : 0;
        if(!free || route!=support) { CancelVisit(); return; }
        if(settling<=0) return;
        if(pause<=0 || actor.Life.Current is not (null or BreakPose.Stand) && !actor.Life.Restoring)
        {
            CancelVisit();
            return;
        }
        settling-=Math.Min(dt,pause);
        if(settling<=0)
        {
            actor.Refuge.Rested(route,actor.X);
            support=default;
        }
    }

    public void Reset(double? from = null)
    {
        CancelVisit();
        leavingCorner=0;
        count = write = 0;
        platform = null;
        oldX = from;
        active = depart = false;
        Approach = null;
    }

    public void Aim(double? x)
    {
        if (Approach == x) return;
        CancelVisit();
        active = depart = false;
        Approach = x;
    }

    public void Separate()
    {
        CancelVisit();
        Approach = null;
        active = false;
        depart = true;
    }

    // Bias only the end of a stroll. A nearby walker can still pass or
    // greet normally. Adjacent neighbours do not multiply the penalty.
    private static double Crowding(Walker actor,double x)
    {
        double cost=0;
        foreach(var peer in new Passage.Neighbours(actor))
        {
            if(peer.InTransit || peer.Route.Platform!=actor.Route.Platform || !OccupiesPlace(peer)) continue;
            double near=actor.Space.NoticeDistance(actor,peer);
            if(near>0) cost=Math.Max(cost,1-Math.Abs(x-peer.X)/near);
        }
        return .9*cost;
    }

    private double Pick(double origin, bool right, double? old, Temper trait, double exploration,
        Ground ground,Walker? actor)
    {
        // Use varied lengths. Reward continuing through a stop when there is room.
        // Sample distance once per destination. History biases the next choice
        // without dictating the parity of short and long journeys.
        double roll=random.NextDouble()+.24*(exploration-.5);
        double wanted=roll<.42 ? .105+.20*random.NextDouble() :
            roll<.61 ? .30+.19*random.NextDouble() : .50+.40*random.NextDouble();
        if(count>0)
        {
            // Keep short and long walks in the mix even for a quiet pet.
            wanted=Math.Clamp(wanted+(trait==Temper.Lively?.055:trait==Temper.Calm?-.045:0),.1,.9);
        }
        double best = double.NegativeInfinity, result = origin;
        for (int i = 0; i < 28; i++)
        {
            double end = (i + random.NextDouble()) / 28;
            double length = Math.Abs(end - origin);
            if (length < .09 || (end-origin)*leavingCorner>0) continue;
            double score = -Math.Abs(wanted - length) * 2.8;
            if ((end > origin) != right) score -= .68;
            if (old is double before)
            {
                if ((end - origin) * (before - origin) > 0) score -= 1.8;
                if (Math.Abs(end - before) < .12) score -= 3;
            }
            for (int j = 0; j < count; j++)
            {
                var previous = history[(write + 3 - j) % 4];
                double overlap = Math.Max(0, Math.Min(Math.Max(end,origin), Math.Max(previous.Stop,previous.Start))
                    - Math.Max(Math.Min(end,origin), Math.Min(previous.Stop,previous.Start)));
                double gap = Math.Min(Math.Abs(end - previous.Stop), Math.Abs(end - previous.Start));
                // Repeated visits to the same strip matter even when approached
                // in the opposite direction after a short interruption.
                if ((int)(end*8)==(int)(previous.Stop*8)) score-=.38/(1+j);
                score -= (Math.Max(0, .1 - gap) * 18 + .54 * overlap / length) / (1 + j);
            }
            if(score>best && actor is not null && actor.Space.Registered>2)
                score-=Crowding(actor,ground.Left+end*(ground.Right-ground.Left));
            if (score > best) { best = score; result = end; }
        }
        return result;
    }

    public double Destination(Ground ground, double x, bool right, Temper trait, double exploration=.5,Walker? actor=null)
    {
        if (Approach is double aim) return ground.Clamp(aim);
        if (platform != null && platform != ground.Id) Reset();
        platform = ground.Id;
        double span = ground.Right - ground.Left;
        if (span < 1) return ground.Clamp(x);
        if (!active)
        {
            start = (x - ground.Left) / span;
            voluntary=free && actor!=null && !depart && !oldX.HasValue;
            if(voluntary)
            {
                support=actor!.Route;
                initialDistance=actor.Walked;
            }
            // After a greeting, leave room, then return to independent goals.
            if (depart)
            {
                double room = right ? 1 - start : start;
                double distance = Math.Min(room, Math.Max(Math.Min(.2, 88 * ground.Dpi / span),
                    room * (.35 + random.NextDouble() * .65)));
                goal = start + (right ? distance : -distance);
            }
            else if(voluntary && leavingCorner==0 && !actor!.AutomaticVideo && actor.Refuge.Visit(actor,ground,random) is {} home)
            {
                visiting=true;
                goal=(home-ground.Left)/span;
            }
            else
                goal = Pick(start, right, oldX.HasValue ? (oldX.Value - ground.Left) / span : null,
                    trait,exploration,ground,actor);
            if(actor is { AutomaticVideo:true } && !visiting)
                goal=(actor.VideoStroll(ground,ground.Left+goal*span,random)-ground.Left)/span;
            if(actor!=null)
            {
                double chosen=ground.Left+goal*span;
                double adjusted=actor.GameStop(ground,chosen,random);
                if(adjusted!=chosen)
                {
                    goal=(adjusted-ground.Left)/span;
                    visiting=false;
                }
            }
            oldX = null;
            active = true;
            depart = false;
        }
        return ground.Clamp(ground.Left + goal * span);
    }

    public double Arrive(Walker actor,double pause,out bool returnedHome)
    {
        returnedHome=false;
        if (!active) return pause;
        history[write] = (start, goal);
        write = (write + 1) % history.Length;
        count = Math.Min(count + 1, history.Length);
        active = false;
        var ground=Ground.Of(actor.Route);
        if(voluntary && actor.Walked-initialDistance>=24 &&
            Math.Abs(ground.Left+goal*(ground.Right-ground.Left)-actor.X)<.001)
        {
            if(visiting)
            {
                // Only an uninterrupted trip to the chosen spot earns a seat.
                // A missing sit pose still gets the original standing pause.
                actor.Refuge.Arrived();
                returnedHome=true;
                pause+=Math.Min(1.1,pause*.65);
            }
            else settling=Math.Min(.65,pause*.75);
        }
        voluntary=visiting=false;
        leavingCorner=0;
        return pause;
    }
}
