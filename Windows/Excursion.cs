using System;
using System.Windows;

namespace Avatar;

internal readonly record struct Ascent(DesktopArea Area, Ground Part, WalkPolicy.Step Step)
{
    public double Launch => Step.Launch;
    public double Landing => Step.Land;
    public double HighLimit => Step.Limit;
}

// Time here advances only during active walking. Inspect the bounded Z-order list at
// decision points, then poll only the chosen handle during the approach.
internal sealed class Excursion(Rect bounds, int lane, Random? random = null)
{
    private readonly Random rng = random ?? Random.Shared;
    public int SizePercent { get; set; } = 100;
    private double wait = 6 + 2 * lane;
    private double check, lastSurvey = double.NegativeInfinity;
    private int hops;
    private Intensity walking=Intensity.Auto, jumping=Intensity.Auto;
    private double interval=1;
    public void Sync(Walker actor)
    {
        if(walking==actor.Options.Walking && jumping==actor.Options.Jumping) return;
        // Cancel only pending trips. The driver owns any in-flight contact.
        Cancel(actor);
        jumping=actor.Options.Jumping;
        walking=actor.Options.Walking;
        interval=Activity.Interval(jumping);
        wait=6+2*lane;
        clearFloor=watched=moved=false;
        lastFront=null;
        untilSkip=null;
        Departure=null;
    }
    private bool descending, clearFloor;
    private bool exploredFloor;
    private nint last, older;
    private readonly nint[] recent = new nint[6];
    private double? untilSkip;
    public (nint Last,nint Older) Visits => (last,older);
    public void Landed(nint id)
    {
        if (id == 0) return;
        RoutePicker.Record(recent,id);
        if (last != id) (last,older) = (id,last);
        exploredFloor=false;
        hops++;
        clearFloor = false;
        untilSkip = null;
    }
    private Ground origin;
    private Ascent? pending;
    private FrameRoute? climbing;
    private double loadDeadline;
    public ClimbPlanner Climber { get; } = new(bounds,lane);
    public FrameRoute? Departure { get; private set; }
    public void Recovered(FrameRoute route,bool arrived)
    {
        if (arrived)
        {
            Climber.Finish(route);
            if (route.Exit is { } exit) Landed(exit.Id);
        }
        wait=4+rng.NextDouble()*4;
        clearFloor=false;
        untilSkip=null;
        watched=moved=false;
    }
    private bool stable;
    private bool watched, moved;
    private DesktopArea? lastFront;
    private double quietUntil;

    // Observe the shared geometry sample only. A continuously moving window neither
    // triggers repeated scans nor pins a walker at its old edge.
    private DesktopArea? Settled(Scene scene, DesktopArea home, Walker actor, double now)
    {
        var front = scene.Area;
        if (!watched || front != lastFront)
        {
            clearFloor = false;
            moved = watched && front is { Target: not 0 } changed &&
                changed.Target != home.Target && changed.Work == home.Work;
            quietUntil = now + .48;
            lastFront = front;
            watched = true;
            return null;
        }
        if (!moved || now < quietUntil || front is not { } offered) return null;
        if(jumping!=Intensity.Auto && wait>0)
        {
            // A moving foreground must not freeze the frequency clock.
            moved=false;
            return null;
        }
        moved = false;
        if (offered.Work != home.Work || offered.Target == home.Target) return null;
        double gap = actor.FacingRight ? offered.Frame.Left - actor.X : actor.X - offered.Frame.Right;
        bool behind = actor.FacingRight ? offered.Frame.Right < actor.X : offered.Frame.Left > actor.X;
        return !behind && gap <= 420 * home.Dpi ? offered : null;
    }
    public void Cancel(Walker actor, bool reset = false)
    {
        if (reset || pending.HasValue || climbing.HasValue)
        {
            climbing = null;
            actor.Unbook();
            pending = null;
            actor.Aim(null);
            wait = 4 + rng.NextDouble() * 4;
        }
        if (reset) { clearFloor = false; untilSkip = null; hops = 0; descending = watched = moved = false; lastFront = null; }
    }

    private Ascent? Select(Scene scene, DesktopArea home, Walker actor, Ground from, bool solo, DesktopArea? offered = null)
    {
        RoutePicker picker = default;
        Ascent? initialLow = null;
        foreach (var edge in VisibleEdges.All(scene,home.Floor,bounds,lane,solo,SizePercent))
        {
            if (offered.HasValue && edge.Area != offered) continue;
            var candidate = !actor.CanWalk ? Activity.FromHere(actor,from,edge,last,older) :
                WalkPolicy.Approach(actor.X,actor.FacingRight,from,edge.Part,
                edge.Path.TravelScale,edge.Ceiling,home.Work.Height,actor.Options.HighJump,
                last,older,offered.HasValue);
            if (candidate is not { } step || Passage.StopAtPeer(actor,step.Launch)!=step.Launch ||
                !Passage.CanUse(actor,edge.Part,step.Land,edge.Radius)) continue;
            var choice = new Ascent(edge.Area,edge.Part,step);
            if (last == 0 && step.Limit == 0 && (initialLow == null || step.Score < initialLow.Value.Step.Score))
                initialLow = choice;
            picker.Consider(choice,last,older,offered.HasValue,rng,recent);
        }
        var chosen = initialLow ?? picker.Choose(rng);
        if (!offered.HasValue) clearFloor = from.Id == 0 && !chosen.HasValue;
        return chosen;
    }

    // Consume only actual steps, not elapsed wall time, transport, pauses or airtime.
    public WalkPolicy.Skip? Skip(Scene scene, DesktopArea home, Walker actor, Ground floor, WalkTrack path, bool solo, double now,
        double walkedSeconds, bool free)
    {
        if (!actor.CanJump || !free || !clearFloor || moved || floor.Id != 0 || pending.HasValue || climbing.HasValue ||
            actor.Approach.HasValue || actor.Space.Moving || actor.Space.Reacting ||
            actor.InTransit || actor.Idle || actor.Occluded || walkedSeconds <= 0) return null;
        double scale = path.TravelScale;
        int energy = actor.Trait switch { Temper.Lively => 1, Temper.Calm => -1, _ => 0 };
        untilSkip ??= WalkPolicy.Delay(energy,rng.NextDouble())*interval;
        untilSkip = Math.Max(0,untilSkip.Value - walkedSeconds);
        if (untilSkip > 0) return null;
        double speed = MotionV4.Rate(actor.SpeedPercent) * scale;
        double minFoot = home.Work.Top + path.AnchorY;
        var hop=actor.CanWalk
            ? WalkPolicy.TrySkip(floor,actor.X,actor.FacingRight,scale,speed,minFoot,energy,0,true)
            : Activity.InPlace(floor,actor.X,scale,minFoot,energy);
        if (hop is not { } skip || actor.CanWalk &&
            actor.Remaining < Math.Abs(skip.Land - actor.X) + 12 * scale) return null;
        if (actor.Space.Other(actor) is { Ready:true } peer && peer.Route.Platform == actor.Route.Platform)
        {
            // Leave room even if the other walker approaches us during the arc.
            double buffer = MeetingSpace.Threshold(actor,peer) + 12*scale +
                MotionV4.Rate(peer.SpeedPercent)*scale*skip.Seconds;
            if (Math.Min(Math.Abs(peer.X-actor.X),Math.Abs(peer.X-skip.Land)) <= buffer) return null;
        }
        // A newly reachable background ledge need not change the foreground sample.
        // Reuse a recent survey, otherwise bring forward the next normal decision.
        if (now-lastSurvey > .48 && Survey(scene,home,actor,floor,solo,now)) return null;
        untilSkip = null;
        return skip;
    }

    public Ascent? Advance(Scene scene, DesktopArea home, Walker actor, Ground ground, bool solo,
        double dt, double now, out bool descend)
    {
        Departure=null;
        descend = false;
        Sync(actor);
        if (!actor.CanJump) return null;
        if (ground.Id == 0) { descending = false; hops = 0; }
        if (Settled(scene,home,actor,now) is { } target && hops < 3 &&
            Select(scene,home,actor,ground,solo,target) is { } priority)
        {
            clearFloor = false;
            origin = ground;
            if (climbing.HasValue) { actor.Unbook(); climbing=null; }
            pending = priority;
            actor.Booking=priority.Part;
            stable = true;
            check = now;
            descending = false;
            actor.Aim(priority.Launch);
        }
        if (climbing is { } rail)
        {
            bool atEdge=Math.Abs(actor.X-rail.X)<.001;
            if (ground!=origin || Passage.StopAtPeer(actor,rail.X)!=rail.X || !Passage.Free(actor,rail) || !actor.Rails.Enabled(rail.Rope) ||
                !actor.Rails.Ready && now>=loadDeadline ||
                now>=check && scene.Follow(rail.Area.Target)!=rail.Area)
            {
                Cancel(actor);
                return null;
            }
            if (now>=check) { check=now+.32; stable=true; }
            if (!stable || !atEdge || !actor.Rails.Ready) return null;
            var body=WalkTrack.Place(home.Floor,bounds,lane,out _,solo,SizePercent);
            if (actor.Rails.Fit(rail,body.Scale) is not { } fitted)
            {
                // Geometry can fail on just this side. Do not poison other routes.
                Cancel(actor);
                return null;
            }
            if (!Passage.ClearBelow(actor,rail.X,ground.Y) || !Climber.Safe(scene,actor,rail,ground,SizePercent))
            {
                Cancel(actor);
                return null;
            }
            climbing=null;
            actor.Aim(null);
            Departure=fitted;
            return null;
        }
        if (pending is { } plan)
        {
            if (Passage.StopAtPeer(actor,plan.Launch)!=plan.Launch ||
                plan.HighLimit > 0 && !actor.Options.HighJump || ground != origin || now >= check && scene.Follow(plan.Area.Target) != plan.Area)
            {
                Cancel(actor);
                return null;
            }
            if (now >= check)
            {
                check = now + .32;
                stable = true;
                actor.Aim(plan.Launch);
            }
            if (!stable || Math.Abs(actor.X-plan.Launch) > .001) return null;
            var open = VisibleEdges.At(scene,plan.Area,plan.Landing,bounds,lane,solo,SizePercent);
            Cancel(actor);
            if (open is not { } part || !Passage.CanUse(actor,part,plan.Landing,actor.Route.Radius)) return null;
            Climber.Preferred=true;
            wait = 7 + rng.NextDouble() * 5;
            return plan with { Part = part };
        }
        if (moved || actor.Life.Busy) return null;
        wait -= MotionV4.Delta(dt)/interval;
        if (wait > 1e-9) return null;
        if (!Survey(scene,home,actor,ground,solo,now) && ground.Id != 0)
        {
            descending=true;
            descend=Passage.ClearBelow(actor,actor.X,home.Work.Bottom);
        }
        return null;
    }

    private bool Survey(Scene scene, DesktopArea home, Walker actor, Ground ground, bool solo, double now)
    {
        lastSurvey = now;
        wait = 4 + rng.NextDouble() * 4;
        if (descending || hops>=3) return false;
        using var survey=scene.Survey(home.Floor);
        if (scene.NoCandidates)
        {
            clearFloor=ground.Id==0;
            return false;
        }
        var normal=Select(scene,home,actor,ground,solo);
        // A repeated sole destination can wait for a short floor outing.
        // The offered-window path has already run and never incurs this pause.
        if(!exploredFloor && ground.Id==0 && actor.CanWalk && actor.CanJump &&
            actor.Options.Jumping==Intensity.Auto && actor.Life.VisitsInRow>=2 &&
            normal is { } same && same.Area.Target==last && !Climber.Preferred)
        {
            exploredFloor=true;
            wait=actor.Trait==Temper.Calm?5.5:actor.Trait==Temper.Lively?2.25:3.5;
            return false;
        }
        origin=ground;
        if (ground.Id==0 && (Climber.Preferred || normal==null) &&
            Climber.Pick(scene,home,actor,ground,SizePercent,
                normal is {HighLimit:>0} again && again.Area.Target==last ? last : 0) is { } rail)
        {
            clearFloor=false;
            climbing=rail;
            loadDeadline=now+5;
            actor.Reserve(rail);
            actor.Aim(rail.X);
        }
        else if(normal is { } choice)
        {
            pending=choice;
            actor.Booking=choice.Part;
            actor.Aim(choice.Launch);
        }
        else return false;
        stable = false;
        check = now + .5;
        return true;
    }
}
