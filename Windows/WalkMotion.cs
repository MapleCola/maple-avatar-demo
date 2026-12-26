using System;
using System.Windows;

namespace Avatar;

internal readonly record struct WalkResult(WalkTrack Path, Performance Action, TransitPoint Foot,
    bool AirFrame, bool Sitting, ClimbDrawing? Climbing = null)
{
    public bool OnPopup { get; init; }
    public Rect? DisplayClip { get; init; }
    internal bool CachedAirOnly {get;init;}
    public Frame? Picture(Frame? air)
    {
        if(CachedAirOnly)return Action.Extra;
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
    private LedgeVisit? pinnedVisit;
    private Ground? pinnedPart, launchPart;
    private double inspectAt, walkedSeconds, lastStrideRate;
    private bool lostSupport, carried;
    private DesktopArea? seenFront;
    private long placement;
    private int seenSurfaceRevision;
    internal (nint Last,nint Older) Visits => excursion.Visits;
    private double fromX;
    private Grip? grip;
    private DisplayPass? gripPass;
    private DesktopArea? pinned;
    private double followAt;
    private DesktopArea? observedMonitor;
    private Rect? observedHome;
    private bool landingPointerHop;
    public DesktopArea DisplayArea { get; private set; }
    internal void LandPointerHop(Walker actor,double contact)
    {
        // No drag was committed. Return to this support, never snap to a
        // different nearby window. A real tap then waits for ordinary landing.
        var foot=transit.Point;
        if(foot.Mode!=TravelMode.Walking || contact>=foot.Y)return;
        transit.ReleaseAt(foot.Ground,Ground.Of(floor),foot.X,contact,bottom.TravelScale,false);
        landingPointerHop=true;
        actor.Place(actor.Route,foot.X,true);
        actor.FinishingDrop=true;
    }
    public void Grab(Point pointer, SpriteLayout drawing, double scale, Pose pose)
    {
        // The hand replaces flight immediately, even on a press/up between ticks.
        LeavePopup();
        gripPass=crossing is {Clearing:false,Flight:null} ? crossing:null;
        crossing=null;
        steering=null;
        manualDrop=false;
        ascentRun = null;
        takeoff = null;
        pinnedVisit = null;
        fromX = drawing.Center;
        grip = new Grip(pointer, drawing.Center, drawing.ContactY, scale, pose);
    }
    public void Move(Point pointer) => grip?.Move(pointer);
    public void Release() => grip?.Release();

    private (DesktopArea Monitor, WalkTrack Path, Point Feet) DragPosition(Scene scene, Grip held,double now,bool dropping=false)
    {
        var monitor = scene.At(held.Cursor, DisplayArea);
        // Preserve only an already established, level crossing while the
        // hand straddles it. A regular grip still uses one real monitor.
        if(gripPass is {} pass && (monitor==pass.From || monitor==pass.To))
        {
            if(dropping || now>=pass.CheckAt)
            {
                var other=monitor==pass.From ? pass.To:pass.From;
                var dx=monitor==pass.From ? pass.Sign:-pass.Sign;
                if(scene.ProbeFloor(pass.Seam+dx,other.Work.Bottom-1)!=other)gripPass=null;
                pass.CheckAt=now+.12;
            }
            // Scale is linear in the foot position. Solve for the foot
            // that places the original texture pixel under this cursor.
            var a=held.Desired(pass.Track(pass.Leave).Scale).X;
            var b=held.Desired(pass.Track(pass.Enter).Scale).X;
            var u=(a-pass.Leave)/(pass.Enter-pass.Leave+a-b);
            if(gripPass!=null && u is >=0 and <=1)
            {
                var track=pass.Track(pass.Leave+u*(pass.Enter-pass.Leave));
                var p=held.Desired(track.Scale);
                monitor=(p.X-pass.Seam)*pass.Sign>=0 ? pass.To:pass.From;
                return (monitor,track,new Point(p.X,Math.Clamp(p.Y,pass.Clip.Top+track.AnchorY,monitor.Work.Bottom)));
            }
        }
        var path = Pad(WalkTrack.Place(monitor, bounds, lane, out _,solo,size), monitor.Work);
        return (monitor,path,held.Feet(monitor,path));
    }

    public Ground Drop(Scene scene, Walker actor, double now)
    {
        // A popup may have opened since the last shared desktop sample.
        scene.Update(now,force:true);
        placement=scene.Placement;
        var (monitor,path,point)=DragPosition(scene,grip!,now,true);
        var pass=gripPass;
        gripPass=null;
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
        if(pass!=null && site.Area.Target==0 && !site.Ground.Supports(point.X))
        {
            // Land at the released foot, then walk clear on its own side.
            SetDisplayFloor(monitor);
            crossing=pass;
            pass.Settling=monitor==pass.To ? pass.Sign:-pass.Sign;
            var route=pass.Support(floor);
            var floorSpan=Ground.Of(route);
            actor.Place(route,point.X,true);
            transit.ReleaseAt(floorSpan,floorSpan,point.X,point.Y,path.TravelScale,site.Near);
        }
        else Pin(site,point,now);
        excursion.Cancel(actor,true);
        actor.NewPath(fromX);
        actor.X=point.X;
        grip=null;
        return site.Ground;
    }

    private void Pin(DropSite site, Point foot, double now)
    {
        pinnedVisit = null;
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
        if (actor.Visit is {} visit && !visit.CanContinue(scene,now,preparing || arriving))
            visit.End(now,true);
        // Either partner can retire the shared invitation first. The pin
        // remembers its origin until this walker's own physics catches up.
        bool revoked = false;
        if (pinnedVisit is {} original && actor.Visit!=original)
        {
            revoked = original.LostTarget || takeoff!=null;
            pinnedVisit = null;
        }
        // The native room can change on a background display while the
        // foreground stays put. Refresh once, before the guest loses its seat.
        if (attached.Target==0 && (observedMonitor!=scene.Area?.Floor ||
            actor.InHome && observedHome!=actor.Space.Plan.HomeScreen))
        {
            observedMonitor=scene.Area?.Floor;
            observedHome=actor.Space.Plan.HomeScreen;
            followAt=0;
        }
        bool releaseForActivity=attached.Target!=0 &&
            (revoked || actor.Space.Plan.StayOnFloor || actor.Space.Plan.Protects(attached.Target));
        if (!releaseForActivity && !arriving && !preparing && now < followAt && !scene.IsActive(attached.Target)) return attached;
        followAt = now + .16;
        var point = new Point(actor.X, transit.Point.Y);
        if (attached.Target == 0)
        {
            // Dragging and impact re-evaluate immediately. While standing on a
            // known floor the foot stays within this monitor by construction.
            followAt=now+(scene.Resting?1.2:.64);
            var live=scene.SupportFloor(point,attached);
            if (actor.InHome && actor.Space.Plan is {HomeFloorHint:not null} plan &&
                plan.HomeScreen==attached.Work && attached.Work!=live.Work &&
                attached.DisplayId==live.DisplayId && GameMask.Overlaps(attached.Monitor,live.Monitor))
            {
                // The WPF house has already painted this tick. Offer the new
                // floor to the next vote without publishing invisible seats.
                plan.HomeFloorHint=live;
                followAt=0;
                return attached;
            }
            return live;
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
        if (takeoff.HasValue || revoked && !scene.HasWindowInventory)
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
        if(manualDrop)
        {
            if(result.Foot.Mode==TravelMode.Falling)result=CachedFlight(actor,result);
            else manualDrop=false;
        }
        if(actor.InHome)result=actor.AtBench(result,bounds);
        actor.ManualGrounded=result.Foot.Mode==TravelMode.Walking && !result.OnPopup &&
            !actor.InHome && !actor.InTransit && !result.AirFrame && result.Action.Rise==0;
        actor.LastSitting=result.Sitting && result.Action.Extra is { Walkable:true };
        actor.RememberRestFinish(result,now);
        return actor.FriendlyGlance(result,now);
    }

    private WalkResult NextFrame(Scene scene, DesktopArea area, Walker actor, WalkStep step, bool idle, bool returned,
        double dt, double now)
    {
        actor.Space.Expire(now,scene);
        actor.SyncActivity(now);
        // A newly excluded ledge must not supply another step or jump.
        // One shared policy change reaches each walker's cached probes once.
        bool policyChanged=seenSurfaceRevision!=scene.SurfaceRevision;
        if(policyChanged)
        {
            seenSurfaceRevision=scene.SurfaceRevision;
            followAt=inspectAt=checkAt=0;
            if(actor.Drive is {Rail:not null} manual)manual.CheckRail=0;
            if(!actor.InTransit && actor.Booking is {} reserved && scene.Follow(reserved.Id)==null)
                excursion.Cancel(actor);
        }
        if ((steering!=null || actor.ManualActive) &&
            TryManualFrame(scene,actor,ref dt,now,idle || returned || step.Waking,out var direct))return direct;
        if(CrossingDisplay)
            return ContinueDisplayWalk(scene,actor,null,dt,now,idle || returned || step.Waking);
        actor.ObserveGame(scene,now);
        actor.LedgeBody=bounds;
        actor.UpdateHouseVisit(scene,actor.LedgeEngaged || actor.PlayingPointer || actor.ObservingStart(now) || !started || idle || step.Waking || returned || onPopup ||
            grip!=null || ascentRun!=null || takeoff!=null || transit.Point.Mode!=TravelMode.Walking,now);
        bool gathering=actor.Space.Plan.StayOnFloor || actor.InHome || actor.HeadingHome;
        actor.Pace=scene.Pace;
        actor.UpdateLift(scene.ActivityOnset(now),now,!idle && !returned && !step.Waking &&
            !onPopup && grip==null && ascentRun==null && takeoff==null &&
            transit.Point.Mode==TravelMode.Walking && !scene.Block.BlocksTravel(area.Work));
        actor.Dozing=idle && scene.Dozing && actor.Options.Lifestyle!=Intensity.Off;
        if (actor.Options.Lifestyle==Intensity.Off && idle)
            step=step with {Pose=step.Pose with {Index=0},Extra=null,Seated=false};
        actor.Life.Needs.Advance(MotionV4.Delta(dt),actor.Walked,actor.Trait,idle,
            actor.Life.Restoring || actor.GroupSeated,actor.Space.IsHeld(actor));
        actor.Tempo.Update(MotionV4.Delta(dt),actor.Life.Needs.Curiosity,actor.Life.Needs.Fatigue);
        excursion.Sync(actor);
        lostSupport = carried = false;
        double active = walkedSeconds, strideRate = lastStrideRate;
        walkedSeconds = lastStrideRate = 0;
        bool placed=placement!=scene.Placement;
        placement=scene.Placement;
        if (ascentRun is { } run)
        {
            bool blocked=scene.IsActive(run.Route.Area.Target) ||
                policyChanged && scene.Follow(run.Route.Area.Target)==null;
            bool activeTrip = !gathering && !blocked && !actor.Space.Avoids(run.Route.Area.Target) &&
                actor.CanClimb && !actor.Checking && !actor.AwaitingLanding && !idle && !returned && !step.Waking && !scene.Block.BlocksTravel(run.Route.Area.Work) &&
                !actor.Occluded && (!actor.Space.Moving || actor.Space.Dragging && !actor.Space.IsHeld(actor)) && !actor.Space.IsReacting(actor) && actor.Rails.Ready &&
                actor.SizePercent==size && run.Tick(scene,excursion.Climber,actor,size,now,dt);
            if (activeTrip && !run.Pose.Finished)
                return run.Draw(actor);

            // Only a verified crest can transfer directly onto a window. A
            // released grip or interruption falls from the last foot position.
            var foot=blocked && run.DrawnFoot is { } drawn ? drawn : new Point(run.Pose.X,run.Pose.Y);
            var site=activeTrip && run.Route.Exit is { } exit
                ? new DropSite(run.Route.Area,exit,true)
                : DropPlacement.Choose(scene,scene.SupportFloor(foot,run.Route.Area),foot,bounds,lane,
                    false,run.Route.Area.Target,solo,size,actor);
            actor.Unbook();
            Pin(site,foot,now);
            actor.X=foot.X;
            actor.NewPath();
            if(!activeTrip)actor.Life.Interrupted(actor.Walked);
            excursion.Recovered(run.Route,activeTrip,actor,scene);
            ascentRun=null;
            dt=0;
        }
        // Keep the same grip offset and ballistic path until the next safe contact.
        bool changedBody = actor.OutfitBounds is {} nextBody && nextBody!=bounds;
        bool resized = (size != actor.SizePercent || changedBody) && grip == null && !actor.Space.IsReacting(actor) &&
            (!started || transit.Point.Mode == TravelMode.Walking);
        if (resized && actor.OutfitBounds is {} bodyBounds && changedBody)
        {
            bounds=bodyBounds;
            excursion.ChangeBounds(bounds);
        }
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
                var (monitor,dragPath,point)=DragPosition(scene,held,now);
                DisplayArea = monitor;
                var dragRoute = Corridor.For(monitor,dragPath,false);
                if(gripPass is {} bridge && !Ground.Of(dragRoute).Supports(point.X))
                    dragRoute=bridge.Support(dragRoute);
                actor.Place(dragRoute,point.X,true);
                return new(dragPath, new Performance(point.X,0,held.Pose,actor.Faces.Selected?.Frame),
                    new TransitPoint(Ground.Of(dragRoute),point.X,point.Y,TravelMode.Held,0),true,false);
            }
            if (actor.Space.IsHeld(actor)) actor.Space.SetMove(false,now);
            Drop(scene,actor,now);
            if(CrossingDisplay)return ContinueDisplayWalk(scene,actor,null,0,now,true);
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
        var roomPin=actor.InHome ? pinned:null;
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
        bool busy = actor.Touching || actor.Space.IsReacting(actor) || actor.Space.Moving && !actor.Space.Dragging ||
            actor.PassingBehind && transit.Point.Mode==TravelMode.Walking;
        bool deferTrip=gathering || busy ||
            actor.QuietBoss && transit.Point.Mode is TravelMode.Walking or TravelMode.Prepare;
        bool stable=!interrupted && !busy && started && area==previous && !onPopup &&
            !lostSupport && !carried && takeoff==null && transit.Point.Mode==TravelMode.Walking;
        bool free=stable && !gathering;
        if(actor.LedgeEngaged && (interrupted || deferTrip || onPopup || lostSupport || carried ||
            resized || !scene.CanExplore || actor.Space.Moving))actor.LeaveVisit(now);
        bool canLand=stable && actor.PointerState==Walker.PointerPhase.Air;
        bool curious=actor.ObservePointer(scene,area,now,(free || canLand) && !actor.LedgeEngaged && !actor.ObservingStart(now));
        if(actor.RememberedLedge.Owner!=0 && (!free || curious || area.Target!=0 ||
            !scene.RecentLedge(actor.LedgeCue.Id,now) || !actor.LedgeCue.Pending(actor.LedgeCue.Id,now)))
            actor.DismissLedge();
        if(curious)deferTrip=true;
        else if(free && area.Target==0)actor.Space.FindLedge(actor,scene,area.Floor,now);
        bool visiting=actor.LedgeEngaged || actor.ObservingStart(now);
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
        bool onFloor=!visiting && !curious && !gathering && actor.Space.Plan.Mode==DayMode.Free &&
            started && area==previous && area.Target==0 && scene.CanExplore &&
            !onPopup && !block.BlocksTravel(area.Work) && transit.Point.Ground.Id==0;
        if(onFloor && free && active>0 && !actor.Corner.Active && actor.CanWalk &&
            TryBeginDisplayWalk(scene,actor,actor.FacingRight ? 1:-1,dt,now,false))
            return ContinueDisplayWalk(scene,actor,null,dt,now,false);
        bool corner=onFloor && !actor.Corner.Active && transit.Point.Mode is TravelMode.Skip or TravelMode.Land
            ? false
            : actor.Corner.Update(excursion,scene,area,actor,transit.Point.Ground,solo,
                onFloor && transit.Point.Mode==TravelMode.Walking,idle || step.Waking || returned,dt,now);
        double? plannedX = null;
        double highLimit = 0;
        if (BreakRepeat(scene,actor,ref area,interrupted || gathering || visiting || curious,ref dt,now))
            deferTrip=true;
        if(actor.WorkHopPending && actor.NextWorkHop(transit.Point,bottom,now,
            stable && !visiting && !curious && MotionV4.Delta(dt)>0) is {} workHop)
        {
            transit.Record(actor.X);
            transit.Skip(workHop);
        }
        // A personal hop takes off and lands on this same floor. Keep
        // ordinary launches, climbs and ledge bookings disabled for video.
        if(actor.AutomaticVideo && actor.Life.Burst && stable && !visiting && !curious &&
           !actor.Space.Moving && MotionV4.Delta(dt)>0 && transit.Point.Ground.Id==0 &&
           actor.Life.Bounce(actor,transit.Point.Ground,bottom,area,scene) is {} hop)
        {
            var body=new Rect(actor.X-bottom.Width/2,transit.Point.Y-bottom.AnchorY-hop.Height,
                bottom.Width,bottom.AnchorY+hop.Height);
            if(actor.Space.Plan.Target is {} video && GameMask.Overlaps(video.Frame,body))
                actor.Life.End();
            else
            {
                transit.Record(actor.X);
                actor.Life.Needs.Hop();
                transit.Skip(hop);
            }
        }
        if (corner || actor.WatchingGame || (!actor.CanJump && !actor.CanClimb) || interrupted || deferTrip || area != previous || transit.Point.Mode != TravelMode.Walking)
            excursion.Cancel(actor);
        else if (started && scene.CanExplore && area.Target == transit.Point.Ground.Id)
        {
            bool descend=false;
            var ascent=actor.Visit is {} visit ? visit.Tick(actor,scene,area,transit.Point,now,out descend) :
                visiting ? null : excursion.Advance(scene,area,actor,transit.Point.Ground,solo,dt,now,out descend);
            if (!visiting && excursion.Departure is { } climb)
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
                pinnedVisit = actor.Visit;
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
            else if (!visiting && MotionV4.Delta(dt)>0 && !actor.Space.Moving &&
                actor.Life.Bounce(actor,transit.Point.Ground,bottom,area,scene) is { } bounce)
            {
                transit.Record(actor.X);
                actor.Life.Needs.Hop();
                transit.Skip(bounce);
            }
            else if (!visiting && !actor.Life.Busy && MotionV4.Delta(dt) > 0 &&
                excursion.Skip(scene,area,actor,transit.Point.Ground,bottom,solo,now,
                    active,!interrupted && !deferTrip,strideRate) is { } skip)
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
            var prior = previous;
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
            // The walkable interval includes a margin that depends on sprite
            // zoom. Preserve the foot in work-area DIPs, then clamp it once.
            if (prior is {Target:0} origin && area.Target==0 && origin!=area &&
                origin.DisplayId==area.DisplayId && !actor.InHome && !onPopup && !release &&
                // Windows exposes geometry only. A disconnected screen is not a resize.
                (origin.DisplayId!=0 || GameMask.Overlaps(origin.Monitor,area.Monitor)) &&
                transit.Point.Ground!=Ground.Of(floor) &&
                transit.Point is {Ground.Id:0,Mode:TravelMode.Walking or TravelMode.Riding or TravelMode.Land})
            {
                actor.X=floor.Clamp(area.Work.Left+(actor.X-origin.Work.Left)*area.Dpi/origin.Dpi);
                transit.Reframe(Ground.Of(floor),actor.X,true);
                dt=0;
            }
        }
        Ground primary = Ground.Of(ledge), lower = Ground.Of(floor);
        // Relocating a connected display translates an ordinary floor hop or
        // drop too. A missing display or window must still take the loss path.
        if (oldArea is { Target:0, DisplayId:not 0 } sourceFloor && area.Target==0 &&
            area.DisplayId==sourceFloor.DisplayId && !onPopup &&
            transit.Point is { Flying:true, Ground.Id:0 } airContact && airContact.Ground!=lower &&
            (sourceFloor.Monitor.Left!=area.Monitor.Left || sourceFloor.Monitor.Top!=area.Monitor.Top ||
             sourceFloor.Dpi!=area.Dpi))
        {
            double ratio=area.Dpi/sourceFloor.Dpi;
            double x=lower.Clamp(area.Monitor.Left+(airContact.X-sourceFloor.Monitor.Left)*ratio);
            double y=area.Monitor.Top+(airContact.Y-sourceFloor.Monitor.Top)*ratio;
            var air=transit.Ballistic;
            transit.LoseSupport(x,y,lower,bottom.TravelScale,air with
                { X=x,Y=y,Vx=air.Vx*ratio,Vy=air.Vy*ratio,Gravity=air.Gravity*ratio });
        }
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
        // FollowRoom owns the guest's coordinates. A floor resize under a
        // live room is not a window ride, which would free the occupied seat.
        if (roomPin is {Target:0} from && from!=area && area.Target==0 &&
            actor.Space.Plan.HomeVisible && actor.Space.Plan.HomeScreen==area.Work &&
            from.DisplayId==area.DisplayId && (from.DisplayId!=0 || GameMask.Overlaps(from.Work,area.Work)) &&
            transit.Point is {Mode:TravelMode.Walking,Ground.Id:0})
            transit.Reset(primary,actor.X);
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
                excursion.JumpLanded(contact.Ground.Id,actor,scene);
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
        // Video keeps the floor restriction, but non-viewers can still
        // use local break poses without booking a ledge or an excursion.
        bool localLife=actor.AutomaticVideo && !busy && atBottom && !contact.Hold;
        var action = actor.Advance(route, track, step, idle, dt, now, !interrupted && (!deferTrip || localLife) && !visiting);
        if (!interrupted && !deferTrip && !visiting && !contact.Hold && !actor.Space.IsReacting(actor) &&
            !actor.Space.Moving && !actor.Approach.HasValue)
            walkedSeconds = actor.CanWalk ? (actor.Walked-before) / MotionV4.Rate(actor.SpeedPercent)
                : MotionV4.Delta(dt);
        // Distance excludes rides and transport. Carry the previous real
        // stride into a running jump even if input changes in mid-air.
        if(walkedSeconds>0 && MotionV4.Delta(dt)>0)
            lastStrideRate = Math.Min(1,walkedSeconds/dt);
        bool ridingIdle = contact.Mode == TravelMode.Riding && idle;
        if (ridingIdle) action = new(contact.X, 0, step.Pose with { Right = actor.FacingRight }, step.Extra);
        else if (contact.Hold)
        {
            if (contact.Mode == TravelMode.Jump) actor.FaceJump(transit.JumpDx);
            action = new(contact.X, 0, new Pose(MotionV4.Stand(contact.Ms), actor.FacingRight, 0), null);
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
        // Finish the same local-only hop. A tap or lost capture must not
        // ask the host to load a new flight image for these last few frames.
        if(contact.Mode!=TravelMode.Falling)landingPointerHop=false;
        return new(track, action, contact with { X = action.Center },
            contact.Mode == TravelMode.Prepare || contact.Flying && !landingPointerHop,
            (action.Perched || (!contact.Hold || ridingIdle) && step.Seated &&
                actor.Space.Plan is not {Automatic:true,Mode:DayMode.Rest}) && action.Extra != null);
    }
}
