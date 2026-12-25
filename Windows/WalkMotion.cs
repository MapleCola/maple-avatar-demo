using System;
using System.Windows;

namespace Avatar;

internal readonly record struct WalkResult(WalkTrack Path, Performance Action, TransitPoint Foot,
    bool AirFrame, bool Sitting, ClimbDrawing? Climbing = null)
{
    public bool OnPopup { get; init; }
    public Frame? Picture(Frame? air)
    {
        var fallback = air?.Walkable == true ? air : null;
        if (Foot.Mode == TravelMode.Held) return Action.Extra ?? fallback;
        return Foot.Flying ? fallback : Action.Extra;
    }
    public double Offset => Sitting ? MotionV4.Seat * Path.Scale : 0;
    public double RenderY(double workTop, bool accepted = true) =>
        (Foot.Mode == TravelMode.Falling ? Foot.Y-Path.AnchorY : Math.Max(workTop, Foot.Y - Path.AnchorY - Action.Rise)) + (accepted ? Offset : 0);
}

// Position the original (150,200) contact in physical units. Both live and simulated walkers
// use this adapter. Scene reference coordinates are never consulted by desktop placement.
internal sealed partial class WalkMotion(Rect bounds, int lane, Random? random = null)
{
    private readonly Transit transit = new();
    private ClimbRun? ascentRun;
    private readonly Excursion excursion = new(bounds,lane,random);
    private bool solo;
    private int size = 100;
    private DesktopArea? takeoff;
    private Ground? pinnedPart, launchPart;
    private double inspectAt, walkedSeconds;
    private bool lostSupport, carried;
    private DesktopArea? seenFront;
    private long placement;
    internal (nint Last,nint Older) Visits => excursion.Visits;
    private double fromX;
    private Grip? grip;
    private DesktopArea? pinned;
    private double followAt;
    private DesktopArea? observedMonitor;
    public DesktopArea DisplayArea { get; private set; }
    public void Grab(Point pointer, SpriteLayout drawing, double scale, Pose pose)
    {
        // The hand replaces flight immediately, even on a press/up between ticks.
        LeavePopup();
        ascentRun = null;
        takeoff = null;
        fromX = drawing.Center;
        grip = new Grip(pointer, drawing.Center, drawing.ContactY, scale, pose);
    }
    public void Move(Point pointer) => grip?.Move(pointer);
    public void Release() => grip?.Release();

    private (DesktopArea Monitor, WalkTrack Path, Point Feet) DragPosition(Scene scene, Grip held)
    {
        var monitor = scene.At(held.Cursor, DisplayArea);
        var path = Pad(WalkTrack.Place(monitor, bounds, lane, out _,solo,size), monitor.Work);
        return (monitor,path,held.Feet(monitor,path));
    }

    public Ground Drop(Scene scene, Walker actor, double now)
    {
        // A popup may have opened since the last shared desktop sample.
        scene.Update(now,force:true);
        placement=scene.Placement;
        var (monitor,path,point)=DragPosition(scene,grip!);
        if(grip is {Released:false} hand && actor.Space.IsHeld(actor) &&
            actor.DropInRoom(scene,monitor,hand.Cursor,point,now))
        {
            var ground=Ground.Of(Corridor.For(monitor,path,false));
            pinned=monitor.Floor;
            Restrict(null);
            previous=null;
            firstBlock=default;
            avoid=false;
            transit.Reset(ground,point.X);
            excursion.Cancel(actor,true);
            actor.NewPath(fromX);
            grip=null;
            return ground;
        }
        var site=DropPlacement.Choose(scene,monitor,point,bounds,lane,solo:solo,size:size,actor:actor);
        actor.Ledge.Placed(site.Area.Target);
        Pin(site,point,now);
        excursion.Cancel(actor,true);
        actor.NewPath(fromX);
        actor.X=point.X;
        grip=null;
        return site.Ground;
    }

    private void Pin(DropSite site, Point foot, double now)
    {
        pinned = site.Area;
        pinnedPart = site.Area.Target == 0 ? null : site.Ground;
        inspectAt = now + .48;
        followAt = now + .16;
        previous = null;
        firstBlock = default;
        avoid = false;
        var path = WalkTrack.Place(site.Area.Floor, bounds, lane, out _,solo,size);
        var ground = Ground.Of(Corridor.For(site.Area.Floor, path, false));
        transit.ReleaseAt(site.Ground, ground, foot.X, foot.Y, path.TravelScale, site.Near);
    }

    private void Restrict(Ground? part)
    {
        if (part == pinnedPart) return;
        pinnedPart = part;
        previous = null;
    }

    private DesktopArea FollowPin(Scene scene, DesktopArea attached, Walker actor, double now, double dt)
    {
        bool arriving = transit.LandingWithin(dt);
        bool preparing = transit.Point.Mode == TravelMode.Prepare &&
            transit.Point.Ms + MotionV4.Delta(dt)*1000 >= 165;
        if (attached.Target==0 && observedMonitor!=scene.Area?.Floor)
        {
            observedMonitor=scene.Area?.Floor;
            followAt=0;
        }
        bool releaseForActivity=attached.Target!=0 &&
            (actor.Space.Plan.StayOnFloor || actor.Space.Plan.Protects(attached.Target));
        if (!releaseForActivity && !arriving && !preparing && now < followAt && !scene.IsActive(attached.Target)) return attached;
        followAt = now + .16;
        var point = new Point(actor.X, transit.Point.Y);
        if (attached.Target == 0)
        {
            // Dragging and impact re-evaluate immediately. While standing on a
            // known floor the foot stays within this monitor by construction.
            followAt=now+(scene.Resting?1.2:.64);
            return scene.SupportFloor(point,attached);
        }
        bool airborne = transit.Point.Flying || transit.Point.Mode == TravelMode.Prepare;
        if (!releaseForActivity && scene.Follow(attached.Target) is { } updated && (!airborne || updated == attached))
        {
            bool moved = updated != attached;
            bool inspect = arriving || preparing || moved || previous == null ||
                seenFront != scene.Area || now >= inspectAt;
            if (!inspect) return updated;
            seenFront = scene.Area;
            inspectAt = now + .48;
            // Keep a foot in true window coordinates, not relative to a moving occluder.
            double contact = airborne ? transit.LandingX : moved
                ? updated.Frame.Left + (actor.X-attached.Frame.Left)*updated.Dpi/attached.Dpi
                : actor.X;
            if (VisibleEdges.At(scene,updated,contact,bounds,lane,solo,size,manual:true) is { } safe &&
                (!airborne || Passage.CanUse(actor,safe,contact,actor.Route.Radius)) &&
                (airborne || Passage.CanStay(actor,safe)))
            {
                if (moved || safe != pinnedPart)
                {
                    Restrict(safe);
                    transit.Reframe(safe,contact,moved);
                    if (!airborne) actor.X = contact;
                    carried = moved;
                }
                return updated;
            }
        }
        // Lost support must not trigger a new jump to a different fragment.
        lostSupport = true;
        actor.LoseMenuSupport();
        if (takeoff.HasValue)
        {
            Restrict(null);
            return scene.SupportFloor(point,attached);
        }
        var lower = scene.SupportFloor(point,attached);
        var site = DropPlacement.Choose(scene,lower,point,bounds,lane,false,attached.Target,solo,size,actor);
        Restrict(site.Area.Target == 0 ? null : site.Ground);
        return site.Area;
    }
    public void ForgetDrawing()
    {
        transit.ForgetDrawing();
        if (ascentRun!=null) ascentRun.DrawnFoot=null;
    }
    public void RecordDrawing(double center, double baseline)
    {
        transit.RecordDrawing(center,baseline);
        if (ascentRun!=null) ascentRun.DrawnFoot=new(center,baseline);
        if (onPopup) popupContact=new(center,baseline);
    }
    private DesktopArea? previous;
    private Corridor heldRoute;
    private WalkTrack heldTrack;
    private WalkTrack preferred, bottom;
    private Corridor ledge, floor;
    private bool started, avoid;
    private ScreenBlock firstBlock;
    private double checkAt;
    private bool launchAlive, highFlight;
    private nint probeId;

    private static WalkTrack Pad(WalkTrack path, Rect work)
    {
        double pad = Math.Floor(Math.Max(0, Math.Min(path.Top - work.Top, 30 * path.Scale)));
        return path with { Top = path.Top - pad, Height = path.Height + pad, AnchorY = path.AnchorY + pad };
    }

    public WalkResult Advance(Scene scene, DesktopArea area, Walker actor, WalkStep step, bool idle, bool returned,
        double dt, double now)
    {
        // Input may arrive between ticks, including on the first blink or the
        // last frame before a swing. The pose actually chosen wins over a plan.
        var result=NextFrame(scene,area,actor,step,idle,returned,dt,now);
        if(actor.InHome)result=actor.AtBench(result,bounds);
        actor.LastSitting=result.Sitting && result.Action.Extra is { Walkable:true };
        return result;
    }

    private WalkResult NextFrame(Scene scene, DesktopArea area, Walker actor, WalkStep step, bool idle, bool returned,
        double dt, double now)
    {
        actor.Space.Expire(now,scene);
        actor.SyncActivity(now);
        actor.UpdateHouseVisit(scene,!started || idle || step.Waking || returned || onPopup ||
            grip!=null || ascentRun!=null || takeoff!=null || transit.Point.Mode!=TravelMode.Walking,now);
        bool gathering=actor.Space.Plan.StayOnFloor || actor.InHome || actor.HeadingHome;
        actor.Pace=scene.Pace;
        actor.Dozing=idle && scene.Dozing && actor.Options.Lifestyle!=Intensity.Off;
        if (actor.Options.Lifestyle==Intensity.Off && idle)
            step=step with {Pose=step.Pose with {Index=0},Extra=null,Seated=false};
        actor.Life.Needs.Advance(MotionV4.Delta(dt),actor.Walked,actor.Trait,idle,
            actor.Life.Restoring,actor.Space.IsHeld(actor));
        actor.Tempo.Update(MotionV4.Delta(dt),actor.Life.Needs.Curiosity,actor.Life.Needs.Fatigue);
        excursion.Sync(actor);
        lostSupport = carried = false;
        double active = walkedSeconds;
        walkedSeconds = 0;
        bool placed=placement!=scene.Placement;
        placement=scene.Placement;
        if (ascentRun is { } run)
        {
            bool focused=scene.IsActive(run.Route.Area.Target);
            bool activeTrip = !gathering && !focused && !actor.Space.Avoids(run.Route.Area.Target) &&
                actor.CanClimb && !actor.Checking && !actor.AwaitingLanding && !idle && !returned && !step.Waking && !scene.Block.BlocksTravel(run.Route.Area.Work) &&
                !actor.Occluded && (!actor.Space.Moving || actor.Space.Dragging && !actor.Space.IsHeld(actor)) && !actor.Space.IsReacting(actor) && actor.Rails.Ready &&
                actor.SizePercent==size && run.Tick(scene,excursion.Climber,actor,size,now,dt);
            if (activeTrip && !run.Pose.Finished)
                return run.Draw(actor);

            // Only a verified crest can transfer directly onto a window. A
            // released grip or interruption falls from the last foot position.
            var foot=focused && run.DrawnFoot is { } drawn ? drawn : new Point(run.Pose.X,run.Pose.Y);
            var site=activeTrip && run.Route.Exit is { } exit
                ? new DropSite(run.Route.Area,exit,true)
                : DropPlacement.Choose(scene,scene.SupportFloor(foot,run.Route.Area),foot,bounds,lane,
                    false,run.Route.Area.Target,solo,size,actor);
            actor.Unbook();
            Pin(site,foot,now);
            actor.X=foot.X;
            actor.NewPath();
            if(activeTrip && run.Route.Exit is { } reached)actor.Life.Arrive(reached.Id,true);
            if(!activeTrip)actor.Life.Interrupted(actor.Walked);
            excursion.Recovered(run.Route,activeTrip,actor);
            ascentRun=null;
            dt=0;
        }
        // Keep the same grip offset and ballistic path until the next safe contact.
        bool resized = size != actor.SizePercent && grip == null && !actor.Space.IsReacting(actor) &&
            (!started || transit.Point.Mode == TravelMode.Walking);
        if (resized) excursion.SizePercent = size = actor.SizePercent;
        var oldArea = previous;
        if (resized || solo != (actor.Space.Registered == 1))
        {
            solo = actor.Space.Registered == 1;
            previous = null;
            followAt = 0;
            excursion.Cancel(actor,true);
        }
        // Start from the taskbar and prove reachability before boarding a real window.
        if (!started && scene.CanExplore) pinned = area.Floor;
        if (grip is { } held)
        {
            excursion.Cancel(actor);
            if (!held.Released && actor.Space.IsHeld(actor) && !idle)
            {
                var (monitor,dragPath,point)=DragPosition(scene,held);
                DisplayArea = monitor;
                var dragRoute = Corridor.For(monitor,dragPath,false);
                actor.Place(dragRoute,point.X,true);
                return new(dragPath, new Performance(point.X,0,held.Pose,actor.Faces.Selected?.Frame),
                    new TransitPoint(Ground.Of(dragRoute),point.X,point.Y,TravelMode.Held,0),true,false);
            }
            if (actor.Space.IsHeld(actor)) actor.Space.SetMove(false,now);
            Drop(scene,actor,now);
            dt = 0;
        }
        else if (!gathering && !onPopup && placed && started && pinned is { } baseArea && scene.PlacedWindow is { } moved &&
            !scene.IsActive(moved.Target) && !scene.IsActive(baseArea.Target) && !actor.Space.Avoids(moved.Target) &&
            moved.Target!=baseArea.Target && moved.Floor==baseArea.Floor && !actor.Space.Moving &&
            !actor.Space.IsReacting(actor) && !actor.Occluded && (!actor.PassingBehind || actor.PartialCover==moved.Target) &&
            !idle && !returned && !step.Waking &&
            !resized && transit.Point.Mode==TravelMode.Walking && moved.Frame.Left<=actor.X &&
            actor.X<=moved.Frame.Right && moved.Frame.Top>=transit.Point.Y-DropPlacement.TitleDepth*moved.Dpi &&
            moved.Frame.Top<=transit.Point.Y+DropPlacement.SnapGap*moved.Dpi)
        {
            // Consume once per walker, even if blocked. Never carry a bystander
            // along just because a window is sliding past or has gained focus.
            var foot=new Point(actor.X,transit.Point.Y);
            var site=DropPlacement.Choose(scene,moved.Floor,foot,bounds,lane,solo:solo,size:size,actor:actor);
            // The same title strip can be the reason the feet were clipped.
            // Require a fresh, exposed contact on this exact moved window.
            if (site.Near && site.Area==moved && (!actor.PassingBehind ||
                VisibleEdges.At(scene,moved,foot.X,bounds,lane,solo,size,manual:true)==site.Ground))
            {
                excursion.Cancel(actor,true);
                actor.NewPath();
                Pin(site,foot,now);
                dt=0;
            }
        }
        if (pinned is { } attached)
        {
            area = FollowPin(scene, attached, actor, now, dt);
            if (carried) dt = 0;
            pinned = area;
        }
        UpdatePopup(scene,actor,ref area,ref dt,now,gathering || idle || step.Waking || returned);
        var block = scene.Block;
        bool interrupted = idle || step.Waking || returned || block.BlocksTravel(area.Work) || actor.Space.IsHeld(actor) || actor.Occluded;
        if(interrupted && actor.Life.Current.HasValue) actor.Life.End();
        actor.Life.Notice(scene.Front,actor);
        bool deferTrip = gathering || actor.Touching || actor.Space.IsReacting(actor) || actor.Space.Moving && !actor.Space.Dragging ||
            actor.PassingBehind && transit.Point.Mode==TravelMode.Walking;
        // A schedule result may defer the next launch, but must not turn a
        // jump already in flight into a fall. Recheck geometry as usual.
        bool cancelLaunch = deferTrip && !(actor.Home.Busy && transit.Point.Mode==TravelMode.Jump);
        if (takeoff != null && (actor.Space.Avoids(area.Target) || interrupted || cancelLaunch || !actor.Options.HighJump && highFlight ||
            !actor.CanJump && transit.Point.Mode==TravelMode.Prepare))
        {
            pinned = area = area.Floor;
            Restrict(null);
            interrupted = true;
        }
        // Only the actual floor is eligible. A voluntary skip between two
        // surveys is part of the same walk, not a new desktop or a placement.
        bool onFloor=!gathering && actor.Space.Plan.Mode==DayMode.Free &&
            started && area==previous && area.Target==0 && scene.CanExplore &&
            !onPopup && !block.BlocksTravel(area.Work) && transit.Point.Ground.Id==0;
        bool corner=onFloor && !actor.Corner.Active && transit.Point.Mode is TravelMode.Skip or TravelMode.Land
            ? false
            : actor.Corner.Update(excursion,scene,area,actor,transit.Point.Ground,solo,
                onFloor && transit.Point.Mode==TravelMode.Walking,idle || step.Waking || returned,dt,now);
        double? plannedX = null;
        double highLimit = 0;
        if (BreakRepeat(scene,actor,ref area,interrupted || gathering,ref dt,now))
            deferTrip=true;
        if (corner || (!actor.CanJump && !actor.CanClimb) || interrupted || deferTrip || area != previous || transit.Point.Mode != TravelMode.Walking)
            excursion.Cancel(actor);
        else if (started && scene.CanExplore && area.Target == transit.Point.Ground.Id)
        {
            var ascent = excursion.Advance(scene,area,actor,transit.Point.Ground,solo,dt,now,out bool descend);
            if (excursion.Departure is { } climb)
            {
                DisplayArea=area.Floor;
                actor.NewPath();
                var body=WalkTrack.Place(area.Floor,bounds,lane,out _,solo,size);
                ascentRun=new ClimbRun(climb,actor.Rail!.Value,transit.Point.Ground,body);
                return ascentRun.Draw(actor);
            }
            if (ascent is { } plan)
            {
                takeoff = area;
                actor.Booking = plan.Part;
                launchPart = pinnedPart;
                highFlight = plan.HighLimit > 0;
                Restrict(plan.Part);
                inspectAt = now + .48;
                seenFront = scene.Area;
                pinned = area = plan.Area;
                followAt = now + .16;
                plannedX = plan.Landing;
                highLimit = plan.HighLimit;
                actor.NewPath();
            }
            else if (descend)
            {
                var foot = new Point(actor.X,transit.Point.Y);
                var lowerSite = DropPlacement.Choose(scene,area.Floor,foot,bounds,lane,false,area.Target,solo,size,actor);
                Pin(lowerSite,foot,now);
                area = lowerSite.Area;
                actor.NewPath();
                dt = 0;
            }
            else if (MotionV4.Delta(dt)>0 && !actor.Space.Moving &&
                actor.Life.Bounce(actor,transit.Point.Ground,bottom,area,scene) is { } bounce)
            {
                transit.Record(actor.X);
                actor.Life.Needs.Hop();
                transit.Skip(bounce);
            }
            else if (!actor.Life.Busy && MotionV4.Delta(dt) > 0 &&
                excursion.Skip(scene,area,actor,transit.Point.Ground,bottom,solo,now,
                    active,!interrupted && !deferTrip) is { } skip)
            {
                transit.Record(actor.X);
                actor.Life.Needs.Hop();
                transit.Skip(skip);
            }
        }
        DisplayArea = area;
        if (!started) firstBlock = block.BlocksTravel(area.Work) ? block : default;
        bool release = avoid && firstBlock != block;
        if (release) { avoid = false; firstBlock = default; }
        if (area != previous || release)
        {
            previous = area;
            preferred = Pad(WalkTrack.Place(area, bounds, lane, out bool onWindow,solo,size,manual:pinnedPart.HasValue), area.Work);
            ledge = Corridor.For(area, preferred, onWindow);
            if (onWindow && pinnedPart is { } part && part.Id == area.Target)
                ledge = VisibleEdges.Restrict(ledge,part);
            bottom = onWindow ? Pad(WalkTrack.Place(area.Floor, bounds, lane, out _,solo,size), area.Work) : preferred;
            floor = Corridor.For(area.Floor, bottom, false);
            if (firstBlock.Present)
            {
                var safe = firstBlock.AvoidAtStart(ledge);
                avoid = safe != ledge;
                ledge = safe;
                if (!onWindow) floor = safe;
            }
        }
        Ground primary = Ground.Of(ledge), lower = Ground.Of(floor);
        if (!started)
        {
            started = true;
            actor.Advance(ledge, preferred, step, idle, 0, now);
            transit.Reset(primary, actor.X);
        }
        if ((release || resized && oldArea == area) && transit.Point.Mode == TravelMode.Walking && transit.Point.Ground.Id == primary.Id)
        {
            actor.X = primary.Clamp(actor.X);
            transit.Reset(primary, actor.X);
        }
        nint verify = transit.LaunchWindow;
        if (verify == 0 && transit.Point.Ground.Id != primary.Id) verify = transit.Point.Ground.Id;
        if (probeId != verify || now >= checkAt || scene.IsActive(verify))
        {
            launchAlive = verify == 0 || scene.Available(verify);
            probeId = verify;
            checkAt = now + .16;
        }

        // Check the departure separately: once airborne only the destination matters.
        if (takeoff is { Target: not 0 } source && transit.Point.Mode == TravelMode.Prepare &&
            transit.Point.Ms + MotionV4.Delta(dt)*1000 >= 165 &&
            VisibleEdges.At(scene,source,actor.X,bounds,lane,solo,size) == null)
        {
            launchAlive = false;
            interrupted = true;
        }

        // A drag may update the actor between render callbacks. Transport never counts as a step.
        transit.Record(actor.X);
        var contact = transit.Update(primary, lower, preferred.TravelScale, dt, launchAlive && !(lostSupport && takeoff == null),
            interrupted || lostSupport, area.Work.Top + preferred.AnchorY, plannedX, highLimit);
        if (takeoff is { } start && contact.Mode is not (TravelMode.Prepare or TravelMode.Jump))
        {
            if (contact.Ground.Id == start.Target && !contact.Flying)
            {
                pinned = start;
                Restrict(launchPart);
                followAt = 0;
                excursion.Cancel(actor,true);
            }
            else if (contact.Ground.Id == 0)
            {
                pinned = area.Floor;
                Restrict(null);
            }
            else if (contact.Mode == TravelMode.Land && !interrupted && !lostSupport)
            {
                excursion.JumpLanded(contact.Ground.Id);
                actor.Life.Arrive(contact.Ground.Id);
            }
            actor.Unbook();
            takeoff = null;
        }
        bool atBottom = contact.Ground.Id == 0;
        var route = atBottom ? floor : ledge;
        var track = atBottom ? bottom : preferred;
        if (!contact.Flying && contact.Ground.Id == primary.Id)
        {
            heldRoute = route;
            heldTrack = track;
        }
        else if (!atBottom && !contact.Flying && heldRoute.Platform.Window == contact.Ground.Id)
        {
            // The destination changed during preparation. Stay on the actual launch support.
            route = heldRoute;
            track = heldTrack;
        }
        if (onPopup) route=route with { Platform = route.Platform with { Window=observedPopup.Id, Floor=observedPopup.Bounds.Top } };
        actor.Place(route, contact.X, contact.Hold, contact.Mode switch
        {
            // Until the feet leave the launch surface, the booked window is
            // only a plan. A floor drag here must not pause that window.
            TravelMode.Jump when contact.Ms==0 => transit.LaunchWindow,
            TravelMode.Prepare or TravelMode.Jump or TravelMode.Land or TravelMode.Riding => contact.Ground.Id,
            _ => null
        });
        double before = actor.Walked;
        var action = actor.Advance(route, track, step, idle, dt, now, !interrupted && !deferTrip);
        if (!interrupted && !deferTrip && !contact.Hold && !actor.Space.IsReacting(actor) &&
            !actor.Space.Moving && !actor.Approach.HasValue)
            walkedSeconds = actor.CanWalk ? (actor.Walked-before) / MotionV4.Rate(actor.SpeedPercent)
                : MotionV4.Delta(dt);
        bool ridingIdle = contact.Mode == TravelMode.Riding && idle;
        if (ridingIdle) action = new(contact.X, 0, step.Pose with { Right = actor.FacingRight }, step.Extra);
        else if (contact.Hold)
        {
            bool right = contact.Mode==TravelMode.Jump || contact.Mode==TravelMode.Skip && actor.CanWalk && !actor.Life.Burst
                ? transit.JumpRight : actor.FacingRight;
            action = new(contact.X, 0, new Pose(MotionV4.Stand(contact.Ms), right, 0), null);
        }
        else transit.Record(actor.X);
        if (onPopup)
        {
            var top=observedPopup.Bounds.Top;
            var support=new Ground(observedPopup.Id,observedPopup.Bounds.Left,observedPopup.Bounds.Right,top,area.Dpi);
            popupContact=new(action.Center,top);
            if (!support.Supports(action.Center))
            {
                // Walking can cross the edge during this very frame.
                DisplayArea=DropFromPopup(scene,actor,now);
                actor.Place(floor,transit.Point.X,true);
                return new(track,new Performance(transit.Point.X,0,new Pose(0,actor.FacingRight,0),null),
                    transit.Point,true,false);
            }
            return new WalkResult(track, action with { Rise=0 },
                new TransitPoint(support,action.Center,top,TravelMode.Riding,0),false,false) { OnPopup=true };
        }
        if (contact.Mode==TravelMode.Walking && atBottom && actor.Walked>before) lastFloorStep=now;
        return new(track, action, contact with { X = action.Center },
            contact.Mode == TravelMode.Prepare || contact.Flying,
            (action.Perched || (!contact.Hold || ridingIdle) && step.Seated) && action.Extra != null);
    }
}
