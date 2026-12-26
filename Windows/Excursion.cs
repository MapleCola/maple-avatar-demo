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
    private double wait, railWait;
    private bool initial=true;
    private int climbs, leaps;
    private double Delay(Walker actor,bool above=false)
    {
        if(jumping!=Intensity.Auto) return above ? 7+rng.NextDouble()*5 : 4+rng.NextDouble()*4;
        double interest=actor.Life.Needs.Exploration;
        return above ? 5.1+7*rng.NextDouble()+2.6*(1-interest) :
            2.9+4.7*rng.NextDouble()+2.4*(1-interest);
    }
    private bool ChooseRail(Walker actor)
    {
        double p=.40+.20*(actor.Life.Needs.Exploration-.5)
            +Math.Min(3,leaps)*.075-Math.Min(3,climbs)*.065;
        return rng.NextDouble()<p;
    }
    private double check, lastSurvey = double.NegativeInfinity;
    private int hops;
    private Intensity walking=Intensity.Auto, jumping=Intensity.Auto, railLevel=Intensity.Auto;
    private double interval=1;
    public void Sync(Walker actor)
    {
        if(!initial && walking==actor.Options.Walking && jumping==actor.Options.Jumping &&
            railLevel==actor.Options.RailLevel) return;
        initial=false;
        // Cancel only pending trips. The driver owns any in-flight contact.
        Cancel(actor);
        jumping=actor.Options.Jumping;
        walking=actor.Options.Walking;
        railLevel=actor.Options.RailLevel;
        interval=Activity.Interval(actor.CanJump ? jumping : railLevel);
        wait=jumping==Intensity.Auto?1.8+6.4*rng.NextDouble()+1.2*(1-actor.Life.Needs.Exploration):6+2*lane;
        railWait=railLevel==jumping ? wait : railLevel==Intensity.Auto ? 2+6*rng.NextDouble() : 6+2*lane;
        clearFloor=watched=moved=false;
        lastFront=null;
        untilSkip=null;
        Departure=null;
    }
    private bool descending, clearFloor;
    private bool exploredFloor;
    private nint last, older;
    private uint? lastOwner;
    private bool SameVisit(nint id,uint? owner)=>id==last && owner is >0 && owner==lastOwner;
    private readonly nint[] recent = new nint[6];
    private double? untilSkip;
    public (nint Last,nint Older) Visits => (last,older);
    public void JumpLanded(nint id,Walker actor,Scene scene)
    {
        leaps=Math.Min(4,leaps+1);climbs=0;
        Landed(id,actor,scene,false);
    }
    private void Landed(nint id,Walker actor,Scene scene,bool climb)
    {
        if (id == 0) return;
        // A reused handle must not inherit curiosity or a repeat delay.
        // Check only at real arrivals and before deferring another visit.
        var owner=scene.WindowOwner(id);
        actor.Life.Arrive(id,climb,SameVisit(id,owner));
        lastOwner=owner;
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
    public ClimbPlanner Climber { get; } = new(bounds,lane,random);
    internal void ChangeBounds(Rect value)
    {
        bounds=value;
        Climber.ChangeBounds(value);
    }
    public FrameRoute? Departure { get; private set; }
    public void Recovered(FrameRoute route,bool arrived,Walker actor,Scene scene)
    {
        if (arrived)
        {
            Climber.Finish(route);
            climbs=Math.Min(4,climbs+1);leaps=0;
            if (route.Exit is { } exit) Landed(exit.Id,actor,scene,true);
        }
        if (railLevel==jumping || !actor.CanJump || route.Exit.HasValue) wait=Delay(actor);
        if (railLevel!=jumping) railWait=4+4*rng.NextDouble();
        clearFloor=false;
        untilSkip=null;
        watched=moved=false;
    }
    private bool stable;
    private bool watched, moved;
    private DesktopArea? lastFront;
    private double quietUntil;
    private AttentionCue settledWindow;

    // Observe the shared geometry sample only. A continuously moving window neither
    // triggers repeated scans nor pins a walker at its old edge.
    private DesktopArea? Settled(Scene scene, DesktopArea home, Walker actor, double now)
    {
        var front = scene.Area;
        if (!watched || front != lastFront)
        {
            settledWindow.Forget();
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
        // This older foreground-window path runs before the ordinary
        // busy check, even for a lone walker. Do not let Aim end a rest.
        // The same geometry can be considered once, on release, with the
        // usual distance, visibility and route checks still below.
        if(actor.Space.Plan.Automatic)
        {
            if(actor.Life.Current==BreakPose.Nap || actor.Booking.HasValue || actor.Rail.HasValue)
            {
                moved=false;
                return null;
            }
            settledWindow.Notice(offered.Target,now);
            if(actor.Life.Busy && settledWindow.Pending(offered.Target,now))return null;
            if(!settledWindow.Decide(offered.Target,now))
            {
                moved=false;
                return null;
            }
        }
        moved = false;
        if (offered.Work != home.Work || offered.Target == home.Target) return null;
        double gap = actor.FacingRight ? offered.Frame.Left - actor.X : actor.X - offered.Frame.Right;
        bool behind = actor.FacingRight ? offered.Frame.Right < actor.X : offered.Frame.Left > actor.X;
        if(behind || gap>420*home.Dpi) return null;
        // First geometry often arrives a few ticks after the actors. It should
        // participate in the normal survey, not masquerade as a new invitation.
        // Actual path length excludes placement, window carriage and dragging.
        if(jumping==Intensity.Auto && actor.CanWalk && actor.Space.Registered>1 &&
           actor.Walked<MotionV4.Rate(actor.SpeedPercent)*1.55) return null;
        actor.Life.Needs.NoticeChange();
        actor.Tempo.Notice();
        // A new window is an opportunity, not a synchronised summons. Leave a
        // reserved destination or a deliberate break intact in paired auto mode.
        if(jumping==Intensity.Auto && actor.Space.Registered>1 &&
            (actor.Life.Busy || actor.Booking.HasValue || actor.Rail.HasValue ||
             rng.NextDouble()>.18+.48*actor.Life.Needs.Exploration)) return null;
        return offered;
    }
    public void Cancel(Walker actor, bool reset = false)
    {
        if(actor.Space.Plan.Automatic && moved)
        {
            moved=false;
            settledWindow.Forget();
        }
        if (reset || pending.HasValue || climbing.HasValue)
        {
            if (reset || pending.HasValue || railLevel==jumping) wait=Delay(actor);
            if (railLevel!=jumping && (reset || climbing.HasValue)) railWait=4+4*rng.NextDouble();
            climbing = null;
            actor.Unbook();
            pending = null;
            actor.Aim(null);
        }
        if (reset) { clearFloor = false; untilSkip = null; hops = 0; descending = watched = moved = false; lastFront = null; }
    }

    // Inspect the same visible edges and rail constraints as a real trip.
    // Do not spend a random choice, reserve a support or request poses.
    public bool? HasDestination(Scene scene, DesktopArea home, Walker actor, Ground from, bool solo, bool waiting)
    {
        using var survey=scene.Survey(home.Floor,waiting || !scene.HasWindowInventory);
        if (!scene.HasWindowInventory) return null;
        if (scene.NoCandidates) return false;
        if (actor.CanJump && Select(scene,home,actor,from,solo,inspect:true)!=null) return true;
        if (!actor.CanClimb) return false;
        var rails=actor.Rails;
        bool ladder=rails.Enabled(false),rope=rails.Enabled(true);
        if (!ladder && !rope) return false;
        var body=WalkTrack.Place(home.Floor,bounds,lane,out _,solo,SizePercent);
        foreach (var route in FrameRoute.Routes(scene,home,bounds,lane,SizePercent,from,false,sideOnly:true))
        {
            // A peer's temporary reservation blocks this launch, not the
            // return to ordinary walking. Pick still checks the live booking.
            if (actor.Space.Avoids(route.Area.Target) || Passage.StopAtPeer(actor,route.X)!=route.X) continue;
            if (ladder && rails.FitsKnown(route,body.Scale) ||
                rope && rails.FitsKnown(route with { Rope=true },body.Scale)) return true;
        }
        return false;
    }

    private Ascent? Select(Scene scene, DesktopArea home, Walker actor, Ground from, bool solo, DesktopArea? offered = null,
        bool inspect=false)
    {
        RoutePicker picker = default;
        Ascent? initialLow = null;
        bool crowded=!inspect && actor.Space.Registered>2;
        foreach (var edge in VisibleEdges.All(scene,home.Floor,bounds,lane,solo,SizePercent))
        {
            if (offered.HasValue && edge.Area != offered || actor.Space.Avoids(edge.Area.Target) ||
                !inspect && (actor.SkipsLedge(edge.Part) || actor.Space.ReservesLedge(edge.Part))) continue;
            var candidate = !actor.CanWalk ? Activity.FromHere(actor,from,edge,last,older) :
                WalkPolicy.Approach(actor.X,actor.FacingRight,from,edge.Part,
                edge.Path.TravelScale,edge.Ceiling,home.Work.Height,actor.Options.HighJump,
                last,older,offered.HasValue,crowded ? actor : null,edge.Radius);
            if (candidate is not { } step) continue;
            if ((!crowded || !actor.CanWalk) && (Passage.StopAtPeer(actor,step.Launch)!=step.Launch ||
                !inspect && !Passage.CanUse(actor,edge.Part,step.Land,edge.Radius))) continue;
            var choice = new Ascent(edge.Area,edge.Part,step);
            if (inspect) return choice;
            if (last == 0 && step.Limit == 0 && (initialLow == null || step.Score < initialLow.Value.Step.Score))
                initialLow = choice;
            picker.Consider(choice,last,older,offered.HasValue,rng,recent);
        }
        if (inspect) return null;
        var chosen = initialLow ?? picker.Choose(rng, jumping==Intensity.Auto ? actor.Life.Needs.Exploration : .5);
        if (!offered.HasValue) clearFloor = from.Id == 0 && !chosen.HasValue;
        return chosen;
    }

    // Consume only actual steps, not elapsed wall time, transport, pauses or airtime.
    public WalkPolicy.Skip? Skip(Scene scene, DesktopArea home, Walker actor, Ground floor, WalkTrack path, bool solo, double now,
        double walkedSeconds, bool free, double strideRate)
    {
        if (!actor.CanJump || !free || !clearFloor || moved || floor.Id != 0 || pending.HasValue || climbing.HasValue ||
            actor.Approach.HasValue || actor.Space.Moving || actor.Space.IsReacting(actor) ||
            actor.InTransit || actor.Idle || actor.Occluded || walkedSeconds <= 0) return null;
        double scale = path.TravelScale;
        int energy = actor.Trait switch { Temper.Lively => 1, Temper.Calm => -1, _ => 0 };
        if(!untilSkip.HasValue)
        {
            double roll=rng.NextDouble();
            // Shift the draw within the configured range, never bypass the minimum.
            if(jumping==Intensity.Auto)roll+=(.5-actor.Life.Needs.Exploration)*roll*(1-roll);
            untilSkip=WalkPolicy.Delay(energy,roll)*interval;
        }
        untilSkip = Math.Max(0,untilSkip.Value - walkedSeconds);
        if (untilSkip > 0) return null;
        double speed = MotionV4.Rate(actor.SpeedPercent) * scale * strideRate;
        double minFoot = home.Work.Top + path.AnchorY;
        var hop=actor.CanWalk
            ? WalkPolicy.TrySkip(floor,actor.X,actor.FacingRight,scale,speed,minFoot,energy,0,true)
            : Activity.InPlace(floor,actor.X,scale,minFoot,energy);
        if (hop is not { } skip || actor.CanWalk &&
            actor.Remaining < Math.Abs(skip.Land - actor.X) + 12 * scale) return null;
        foreach(var peer in new Passage.Neighbours(actor))
        {
            if (peer.Route.Platform!=actor.Route.Platform) continue;
            // Leave room even if the other walker approaches us during the arc.
            double buffer = MeetingSpace.Threshold(actor,peer) + 12*scale +
                MotionV4.Rate(peer.SpeedPercent)*scale*skip.Seconds;
            if (Math.Min(Math.Abs(peer.X-actor.X),Math.Abs(peer.X-skip.Land)) <= buffer) return null;
        }
        // A newly reachable background ledge need not change the foreground sample.
        // Reuse a recent survey, otherwise bring forward the next normal decision.
        if (now-lastSurvey > .48 && Survey(scene,home,actor,floor,solo,now,true,actor.CanClimb && railLevel==jumping)) return null;
        untilSkip = null;
        return skip;
    }

    public Ascent? Advance(Scene scene, DesktopArea home, Walker actor, Ground ground, bool solo,
        double dt, double now, out bool descend)
    {
        Departure=null;
        descend = false;
        Sync(actor);
        if (!actor.CanJump && !actor.CanClimb) return null;
        // A peer can be pulled down or the target can take focus while
        // approaching. Neither case permits a stale reservation to launch.
        if (pending is { } jump && (scene.IsActive(jump.Area.Target) || actor.Space.Avoids(jump.Area.Target)) ||
            climbing is { } climb && (scene.IsActive(climb.Area.Target) || actor.Space.Avoids(climb.Area.Target))) Cancel(actor);
        if (ground.Id == 0) { descending = false; hops = 0; }
        if (actor.CanJump && Settled(scene,home,actor,now) is { } target && hops < 3 &&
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
                now>=check && (scene.Follow(rail.Area.Target)!=rail.Area ||
                    !actor.Rails.FitsKnown(rail,WalkTrack.Place(home.Floor,bounds,lane,out _,solo,SizePercent).Scale)))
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
            wait = Delay(actor,true);
            return plan with { Part = part };
        }
        if (moved || actor.Life.Busy) return null;
        wait -= MotionV4.Delta(dt)/interval;
        // Only advance the rail clock on the floor, where a rail can actually start.
        // Equal levels share one survey and retain the natural route choice.
        bool separate=railLevel!=jumping;
        if (separate && ground.Id==0 && actor.CanClimb)
            railWait-=MotionV4.Delta(dt)/Activity.Interval(railLevel);
        bool jumpDue=actor.CanJump && wait<=1e-9;
        bool railDue=actor.CanClimb && ground.Id==0 && (separate ? railWait : wait)<=1e-9;
        if (!jumpDue && !railDue && (ground.Id==0 || wait>1e-9)) return null;
        if (!Survey(scene,home,actor,ground,solo,now,jumpDue,railDue) && ground.Id != 0)
        {
            descending=true;
            descend=Passage.ClearBelow(actor,actor.X,home.Work.Bottom);
        }
        return null;
    }

    private bool Survey(Scene scene, DesktopArea home, Walker actor, Ground ground, bool solo, double now,
        bool jumpDue=true, bool railDue=false)
    {
        if (jumpDue) { lastSurvey=now; wait=Delay(actor); }
        if (railDue && railLevel!=jumping) railWait=4+4*rng.NextDouble();
        if (!jumpDue && !railDue) return false;
        if (descending || hops>=3) return false;
        using var survey=scene.Survey(home.Floor);
        if (scene.NoCandidates)
        {
            if(jumpDue) clearFloor=ground.Id==0;
            return false;
        }
        var normal=jumpDue ? Select(scene,home,actor,ground,solo) : null;
        // A repeated sole destination can wait for a short floor outing.
        // The offered-window path has already run and never incurs this pause.
        if(!exploredFloor && ground.Id==0 && actor.CanWalk && actor.CanJump &&
            actor.Options.Jumping==Intensity.Auto && actor.Life.VisitsInRow>=2 &&
            normal is { } same && same.Area.Target==last && SameVisit(last,scene.WindowOwner(last)) &&
            rng.NextDouble()<.51-.32*actor.Life.Needs.Exploration)
        {
            exploredFloor=true;
            wait=(actor.Trait==Temper.Calm?4.9:actor.Trait==Temper.Lively?2.0:3.1)*(.58+rng.NextDouble());
            return false;
        }
        origin=ground;
        if (railDue && (!jumpDue || normal==null || ChooseRail(actor)) &&
            Climber.Pick(scene,home,actor,ground,SizePercent,
                normal is {HighLimit:>0} candidate ? candidate.Area.Target : 0,sideOnly:!normal.HasValue || !actor.Options.HighJump) is { } rail)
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
