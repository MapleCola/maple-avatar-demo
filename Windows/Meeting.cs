using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal enum Greeting { Smile, Wink, Cheer, Glare, Flustered }

internal sealed class GreetingFrames(RestFrames rest)
{
    public ClimbFrames Rails => rest.Rails;
    public Frame? Seat=>rest.Sitting;
    public Slot? SeatedSlot(Greeting kind)=>rest.SeatedSlot(kind);
    public Frame? SeatedFace(Greeting kind)=>rest.SeatedFace(kind);
    public void ReleaseSeatedFace()=>rest.ReleaseSeatedFace();
    public Slot[] Expressions=>rest.Expressions;
    public Slot[] Cached(int id)=>rest.MotionFrames(id);
    public Slot[] Slots => rest.Gestures;
    private Slot? desired;
    public Slot? Next => !rest.Blocked && desired is { Pending: true } &&
        (desired.Motion.Id!=7 || Seat!=null) ? desired : null;
    public bool RetryPending => rest.RetryPending;
    public Frame? Current => desired?.Motion.Id==7 && Seat==null ? null : desired?.Frame;

    public void Request(Greeting value,bool seated=false)
    {
        var slot=seated ? SeatedSlot(value) : Slots[(int)value];
        if (seated && Seat==null) slot=null;
        if (slot!=null) rest.Retry(onDemand:true,seatedRequest:seated);
        Select(slot);
    }
    private void Select(Slot? next)
    {
        if (next == desired) return;
        Release();
        desired = next;
    }
    // Pick within the current posture. Never borrow a jump or a rival's glare.
    private static ReadOnlySpan<Greeting> TapChoices => [Greeting.Smile,Greeting.Wink,Greeting.Flustered];
    private Slot? PickTap(Random rng,string? previous,bool allowPending,bool seated)
    {
        if (seated && Seat==null) return null;
        Slot? picked=null, repeat=null;
        int count=0;
        foreach(var kind in TapChoices) {
            var slot=seated ? SeatedSlot(kind)! : Slots[(int)kind];
            if(slot.Frame is {Walkable:true} image) {
                if(image.Fingerprint==previous) { repeat=slot; continue; }
            }
            else if(!allowPending || !slot.Pending)continue;
            if(++count==1 || rng.Next(count)==0)picked=slot;
        }
        return picked??repeat;
    }
    public void RequestTap(Random rng,string? previous,bool seated=false)
    {
        if (seated && Seat==null) {Release();return;}
        rest.Retry(onDemand:true,seatedRequest:seated);
        var next=previous==null ? PickTap(rng,null,false,seated) : null;
        next??=PickTap(rng,previous,!rest.Blocked && !rest.RetryPending,seated);
        // A due retry still belongs to the failed slot, even if the user
        // clicked after the original gesture had already finished.
        if(next==null && rest.RetryPending && rest.Next() is {} retry)
            foreach(var kind in TapChoices)if((seated ? SeatedSlot(kind) : Slots[(int)kind])==retry)next=retry;
        Select(next);
    }
    public Frame? ResolveTap(Random rng,string? previous,bool seated=false)
    {
        if (seated) return Current is {Walkable:true,Art:7} face ? face : null;
        if(Current is {Walkable:true} image && image.Art!=7 && image.Fingerprint!=previous)return image;
        // Some outfits yield the same pixels for two different emotion codes.
        return PickTap(rng,previous,false,false)?.Frame;
    }
    public void Release()
    {
        desired?.Frame?.ReleaseImage();
        desired = null;
    }
    public void Store(Slot slot, Frame frame) => rest.Store(slot, frame);
    public void Fail(Slot slot, LoadError error) => rest.Fail(slot, error);
    public void Retry() => rest.Retry();
    public void Clear()
    {
        Release();
        foreach (var slot in Slots) slot.Frame = null;
    }
}

internal readonly record struct Platform(nint Window, Rect Work, double Floor)
{
    public bool Equals(Platform other)=>Window==other.Window && Floor==other.Floor && Work==other.Work;
    public override int GetHashCode()=>HashCode.Combine(Window,Work,Floor);
}
internal readonly record struct Corridor(Platform Platform, double Left, double Right, double Radius, double Dpi)
{
    public double Center => (Left + Right) * .5;
    public double Clamp(double x) => Right - Left >= 2 * Radius
        ? Math.Clamp(x, Left + Radius, Right - Radius) : Center;
    public bool Aligned(Corridor other) => Platform == other.Platform && Left == other.Left &&
        Right == other.Right && Dpi == other.Dpi;
    public static Corridor For(DesktopArea desktop, WalkTrack path, bool ledge)
    {
        Rect work = desktop.Work, frame = desktop.Frame;
        double left = ledge ? Math.Max(work.Left, frame.Left) : work.Left;
        double right = ledge ? Math.Min(work.Right, frame.Right) : work.Right;
        return new(new(ledge ? desktop.Target : 0, work, path.Top + path.AnchorY), left, right,
            Math.Min(path.Width / 2 + 3 * desktop.Dpi, (right - left) * .5), desktop.Dpi);
    }
}

internal readonly record struct Performance(double Center, double Rise, Pose Pose, Frame? Extra,bool Perched=false,bool Gesture=false);

internal enum NoticeRange { Close, Normal, Wide }

internal sealed partial class MeetingSpace(Random? chance = null)
{
    // One decision per entry, shared by both walkers and independent of drawing speed.
    private readonly Random encounters = chance ?? new Random();
    private double nextGreeting;
    private const double QuietSeconds = 30;
    // Freeze eligibility at entry. If the deadline passes while still together,
    // even a separate rest animation must wait for a fresh approach.
    private double? enteredAt;
    internal bool QuietEncounter(double now) => (enteredAt ?? now) < nextGreeting;
    public int MotionFps {get; internal set;}=MotionTempo.Default;
    public NoticeRange Range { get; set; } = NoticeRange.Normal;
    public int Encounters { get; private set; }
    public int Rolls { get; private set; }
    public double NoticeDistance(Walker a, Walker b) =>
        Threshold(a,b) * (Range switch { NoticeRange.Close => 1, NoticeRange.Wide => 2, _ => 1.5 });

    private readonly Walker?[] actors = new Walker?[2];
    // A pull-down belongs to the window, not to either walker, its frame or its app.
    // Releases share the motion clock and have equal duration, so expiry is FIFO.
    private readonly List<(nint Window,double Until,uint? Owner)> pausedWindows = new();
    private double nextOwnerCheck;
    public bool Avoids(nint window)
    {
        foreach (var entry in pausedWindows)
            if (entry.Window==window) return true;
        return false;
    }
    public void PulledDown(nint window,double now,Scene scene,uint? atGrip)
    {
        if (window==0 || atGrip==0) return;
        var current=scene.WindowOwner(window);
        if (current==0 || current.HasValue && atGrip.HasValue && current!=atGrip) return;
        for (int i=0;i<pausedWindows.Count;i++)
            if (pausedWindows[i].Window==window) { pausedWindows.RemoveAt(i); break; }
        if (pausedWindows.Count==0) nextOwnerCheck=now+1;
        pausedWindows.Add((window,now+300,atGrip??current));
        foreach (var pet in actors)
        {
            if (pet==null || (pet.Rail?.Area.Target!=window && pet.Booking?.Id!=window)) continue;
            pet.Unbook();
            pet.Aim(null);
        }
    }

    private double began, expires;
    private Walker? drag;
    private double grabOffset;
    public Bond Relationship { get; set; }
    // A session-wide safety switch. Enabling direct hit testing never arms a
    // gesture, schedules images, or suspends normal movement.
    public bool DirectDrag { get; private set; } = true;
    public void SetDirectDrag(bool enabled)
    {
        if (DirectDrag==enabled) return;
        DirectDrag=enabled;
        if (Moving) SetMove(false,0);
        else ModeChanged?.Invoke();
    }
    public bool BeginDrag(Walker actor,double x,double now)
    {
        if (!DirectDrag || Moving || actors[actor.Lane]!=actor ||
            actor is not { Ready:true, Idle:false, Occluded:false, DragWindow:not null }) return false;
        EndGreeting(now);
        Moving=true;
        expires=now+20;
        if (!Grab(actor,x,now)) { SetMove(false,now); return false; }
        ModeChanged?.Invoke();
        return true;
    }

    public bool Moving { get; private set; }
    public bool Dragging => drag != null;
    public bool IsHeld(Walker actor) => drag == actor;
    public void Expire(double now,Scene? scene=null)
    {
        while (pausedWindows.Count>0 && now>=pausedWindows[0].Until) pausedWindows.RemoveAt(0);
        // Both walkers share a single poll. Query just the selected handles,
        // independent of the on-screen list, frame geometry and z-order.
        if (scene!=null && pausedWindows.Count>0 && now>=nextOwnerCheck)
        {
            nextOwnerCheck=now+1;
            for (int i=pausedWindows.Count-1;i>=0;i--)
            {
                var item=pausedWindows[i];
                if (scene.WindowOwner(item.Window) is not { } owner) continue;
                if (owner==0 || item.Owner.HasValue && item.Owner!=owner) pausedWindows.RemoveAt(i);
                else if (!item.Owner.HasValue) pausedWindows[i]=(item.Window,item.Until,owner);
            }
        }
        if (Moving && now >= expires) SetMove(false, now);
    }
    public bool Reacting { get; private set; }
    public int Count { get; private set; }
    public int Registered => (actors[0] == null ? 0 : 1) + (actors[1] == null ? 0 : 1);
    public event Action? ModeChanged;
    public static double Clock => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    public void Attach(Walker actor)
    {
        actors[actor.Lane] = actor;
        actor.Reset();
    }
    public void Detach(Walker actor)
    {
        if (actors[actor.Lane] != actor) return;
        SetMove(false, 0);
        EndGreeting(0);
        actors[actor.Lane] = null;
        actor.Reset();
        enteredAt = null;
        Count = Encounters = Rolls = 0;
        nextGreeting = 0;
        CornerGreetings=0;
        nextCornerGreeting=0;
    }

    public void SetMove(bool value, double now)
    {
        value &= Registered > 0;
        if (Moving == value) return;
        if (value) EndGreeting(now);
        drag?.Faces.End();
        drag = null;
        Moving = value;
        expires = now + 20;
        foreach (var actor in actors) actor?.SetInteractive(value);
        ModeChanged?.Invoke();
    }

    public bool Grab(Walker actor, double x, double now)
    {
        if (!Moving || drag != null || actors[actor.Lane] != actor || !actor.Ready || actor.Idle || !actor.DragWindow.HasValue || actor.Occluded || now >= expires)
            return false;
        drag = actor;
        actor.StartGrip();
        Other(actor)?.SetInteractive(false);
        grabOffset = x - actor.X;
        return true;
    }
    public void Move(Walker actor, double x)
    {
        if (drag != actor || !double.IsFinite(x)) return;
        actor.X = actor.Route.Clamp(x - grabOffset);
        if (Other(actor) is { Ready: true } peer && actor.Route.Aligned(peer.Route) &&
            Math.Abs(actor.X - peer.X) > ReleaseDistance(actor, peer)) enteredAt = null;
    }
    public void Drop(Walker actor, double x, double now)
    {
        if (actor != drag) return;
        Move(actor, x);
        SetMove(false, now);
        Evaluate(actor, now);
    }

    public Walker? Other(Walker actor) => actors[1 - actor.Lane];
    public static double Threshold(Walker a, Walker b) => (a.Route.Radius + b.Route.Radius) * .92;
    // A short recoil during a shy greeting is still part of the same encounter.
    private double ReleaseDistance(Walker a, Walker b)
    {
        double near = NoticeDistance(a, b);
        double span = a.Route.Right - a.Route.Left - a.Route.Radius - b.Route.Radius;
        return near + Math.Min(72 * a.Route.Dpi, Math.Max(0, span - near) * .65);
    }
    internal void EndGreeting(double now)
    {
        if (!Reacting) return;
        Reacting = false;
        if (CornerGreeting)
        {
            CornerGreeting=false;
            nextCornerGreeting=now+CornerPause;
        }
        nextGreeting = now + QuietSeconds;
        foreach (var actor in actors) actor?.Leave();
    }

    public void Evaluate(Walker actor, double now)
    {
        Expire(now);
        if (drag == actor && actor.Idle) SetMove(false, now);
        var peer = Other(actor);
        if (peer == null || !actor.Ready || !peer.Ready)
        {
            if (CornerGreeting) EndGreeting(now);
            return;
        }
        if (peer.Route.Platform != actor.Route.Platform)
        {
            if (!actor.InTransit && !peer.InTransit && !Moving) enteredAt = null;
            EndGreeting(now);
            return;
        }
        // The two callbacks may see different revisions of one window for a tick.
        if (!actor.Route.Aligned(peer.Route))
        {
            if (CornerGreeting) EndGreeting(now);
            return;
        }
        double distance = Math.Abs(actor.X - peer.X);
        double near = Threshold(actor, peer);
        if (Moving || actor.Touching || peer.Touching || actor.Options.Lifestyle==Intensity.Off ||
            peer.Options.Lifestyle==Intensity.Off || actor.Idle || peer.Idle || actor.InTransit || peer.InTransit ||
            actor.Occluded || peer.Occluded || actor.PassingBehind || peer.PassingBehind ||
            actor.Dozing || peer.Dozing)
        {
            EndGreeting(now);
            return;
        }
        if (EvaluateCorner(actor,peer,distance,now)) return;
        if (Reacting)
        {
            if (now - began >= 2.05) EndGreeting(now);
            return;
        }
        if (enteredAt.HasValue)
        {
            if (distance > ReleaseDistance(actor, peer)) enteredAt = null;
            return;
        }
        if (distance > NoticeDistance(actor, peer)) return;
        var left = actor.X < peer.X || actor.X == peer.X && actor.Lane == 1 ? actor : peer;
        var right = left == actor ? peer : actor;
        // Do not pull them to a shared target. Only restore minimum clearance
        // when a landing or a manual drop has already put them too close.
        double lower = left.Route.Left + left.Route.Radius + near / 2;
        double upper = right.Route.Right - right.Route.Radius - near / 2;
        if (lower > upper) return;
        enteredAt = now;
        Encounters++;
        if (QuietEncounter(now) || left.Life.Busy || right.Life.Busy ||
            left.Approach.HasValue || right.Approach.HasValue ||
            left.Booking.HasValue || right.Booking.HasValue) return;
        Rolls++;
        if (encounters.Next(3) != 0) return;
        if (distance < near)
        {
            double center = Math.Clamp((left.X + right.X) / 2, lower, upper);
            left.MakeRoom(center - near / 2);
            right.MakeRoom(center + near / 2);
        }
        Reacting = true;
        began = now;
        Count++;
        left.Greet(true, now, Count, Relationship);
        right.Greet(false, now, Count, Relationship);
    }
}

internal sealed partial class Walker(int lane, MeetingSpace space, GreetingFrames frames, Action schedule, Random? random = null)
{
    public WalkImageCache Images {get;} = new();
    internal MotionTempo Tempo {get;}=new(space);
    public LocalLife Life { get; } = new(random);
    public ClimbFrames Rails => frames.Rails;
    public FrameRoute? Rail { get; private set; }
    public Ground? Booking { get; set; }
    public void Reserve(FrameRoute route)
    {
        Rail=route;
        Booking=route.Exit;
        Rails.Request(route.Rope);
        if (Rails.Next!=null) schedule();
    }
    public void Unbook()
    {
        Booking=null;
        Rail=null;
        Rails.Release();
    }
    public GripFaces Faces { get; } = new();
    // Pointer feedback belongs to just this walker. Never claim a pair encounter
    // or borrow its 30-second cooldown to time a user-initiated expression.
    private bool pressing;
    internal bool LastSitting { get; set; }
    internal bool SeatedResponse => LastSitting && !InTransit && options.Lifestyle!=Intensity.Off &&
        frames.Seat is {Walkable:true};
    private bool tapSeated;
    // A direct press can start in midair when normal tap feedback is inactive.
    // Keep the session alive through the final drop and its landing.
    internal bool PointerDown { get; set; }
    internal bool FinishingDrop { get; set; }
    private double tappedAt, tapLength;
    private double? tapOnLanding;
    public bool AwaitingLanding => tapOnLanding.HasValue;
    private const double FaceWait=.85;
    private bool waitingForFace, faceResolved;
    private Frame? tapPicture;
    private string? lastTapPicture;
    private bool lookRight;
    private Temper tappedTrait;
    internal HomeResponse Home { get; } = new();
    private bool DirectTouch => pressing || tapLength>0;
    public bool Touching => DirectTouch || Home.Busy;
    public bool Checking => Home.Reading;
    public void BeginMenu()
    {
        space.EndGreeting(lastNow);
        CancelTouch();
        if (!SeatedResponse) Life.End();
        Home.Begin();
    }
    public void EndMenu(bool pending) => Home.Close(pending && options.Lifestyle!=Intensity.Off,lastNow);
    public event Action? MenuLost;
    internal void LoseMenuSupport()
    {
        if (!Checking) return;
        // Release the session interest before dropping the visual hold.
        MenuLost?.Invoke();
        Home.Reset();
    }
    public void CompleteSchedule()
    {
        if (!Ready || Idle || Occluded || space.Moving || DirectTouch || AwaitingLanding ||
            options.Lifestyle==Intensity.Off) return;
        space.EndGreeting(lastNow);
        if (!SeatedResponse) Life.End();
        Home.Complete();
    }
    private double lastNow;
    internal bool TapBusy(double now) => AwaitingLanding ||
        tapLength>0 && now<tappedAt+tapLength+(waitingForFace?FaceWait:0);
    public void Press(double now)
    {
        if(TapBusy(now))return;
        Home.Cancel();
        space.EndGreeting(now);
        CancelTouch();
        tapSeated=SeatedResponse;
        pressing=true;
    }
    public void ReleasePress() => pressing=false;
    public void Tap(double x,double now)
    {
        if(TapBusy(now))return;
        CancelTouch();
        Home.Cancel();
        if (InTransit) { tapOnLanding=x; return; }
        space.EndGreeting(now);
        tapSeated=SeatedResponse;
        if (!tapSeated) Life.End();
        tappedAt=now;
        tappedTrait=Trait;
        lookRight=Math.Abs(x-X)<2*Route.Dpi ? right : x>X;
        tapLength=tappedTrait switch { Temper.Lively=>1.55, Temper.Calm=>1.90, _=>2.15 };
        frames.RequestTap(random??Random.Shared,lastTapPicture,tapSeated);
        waitingForFace=frames.Next!=null;
        if(waitingForFace || frames.RetryPending) schedule();
    }
    private void CancelTouch()
    {
        pressing=tapSeated=false;
        tapOnLanding=null;
        if(tapLength>0) frames.Release();
        tapPicture?.ReleaseImage();
        tapPicture=null;
        waitingForFace=faceResolved=false;
        tapLength=0;
    }
    private Performance Respond(double now)
    {
        var seat=tapSeated ? frames.Seat:null;
        if(pressing) return new(X,0,new Pose(0,right,0),seat,tapSeated);
        // Start the gesture when its image arrives. Bound a cold-cache pause
        // even if the connection is slow or the image never becomes available.
        if (waitingForFace)
        {
            if (frames.Next!=null && now-tappedAt<FaceWait)
                return new(X,0,new Pose(0,lookRight,0),seat,tapSeated,Gesture:true);
            tappedAt=Math.Min(now,tappedAt+FaceWait);
            waitingForFace=false;
        }
        double t=now-tappedAt;
        // Personality sets timing and gaze. Lock the chosen picture on its
        // first visible beat, so new arrivals cannot replace it mid-gesture.
        bool turn=tappedTrait==Temper.Calm && t is >.53 and <1.12;
        if(!faceResolved && (tappedTrait!=Temper.Steady || t>=.23)) {
            tapPicture=frames.ResolveTap(random??Random.Shared,lastTapPicture,tapSeated);
            if(tapPicture!=null)lastTapPicture=tapPicture.Fingerprint;
            faceResolved=true;
        }
        // A later gallery load may invalidate a purported seated expression.
        // Never keep displaying those pixels after the cache rejects them.
        var picture=tapSeated && (t>=tapLength-.16 || frames.Current!=tapPicture)
            ? seat : tapPicture ?? seat;
        return new(X,0,new Pose(MotionV4.Stand(t*1000),lookRight!=turn,0),picture,tapSeated,Gesture:true);
    }
    public void StartGrip()
    {
        Corner.Clear();
        LastSitting=false;
        Unbook();
        Aim(null);
        Home.Cancel();
        CancelTouch();
        Life.MovedByHand(Walked);
        Faces.Begin();
        schedule();
    }

    private readonly WalkGoals goals = new(random ?? Random.Shared);
    internal FavoritePlace Refuge { get; set; }=new();
    public double? Approach => goals.Approach;
    public void Aim(double? x)
    {
        if(x.HasValue && Life.Current.HasValue)
        {
            Life.End();
            pause=standing=0;
        }
        goals.Aim(CanWalk ? x : null);
    }
    public void NewPath(double? from = null)
    {
        Life.End();
        goals.Reset(from);
        pause = standing = 0;
    }
    private bool right, facing;
    private double pause, standing, since, sway, retreat, bout, expressionScale;
    public bool CanWalk => options.Walking!=Intensity.Off;
    public bool ReuseImages => !Idle && !space.Moving && (CanWalk || options.Lifestyle!=Intensity.Off);
    public bool CanClimb => options.RailLevel!=Intensity.Off;
    public bool CanJump => options.Jumping!=Intensity.Off;
    private readonly Stride stride = new();
    private WalkOptions options = WalkOptions.Default;
    public WalkOptions Options
    {
        get => options;
        set
        {
            var next=value.Validated();
            if (options.Walking!=next.Walking)
            {
                if(next.Walking==Intensity.Off && Life.Burst) Life.End();
                pause=bout=standing=adjustment=retreat=0;
                Remaining=0;
                goals.Reset();
            }
            if(next.Lifestyle!=options.Lifestyle) Life.Reschedule();
            if(next.Lifestyle==Intensity.Off)
            {
                Home.Cancel();
                if(tapSeated) CancelTouch();
                LastSitting=false;
            }
            if(next.Jumping!=options.Jumping && Life.Burst) Life.End();
            if(next.Walking!=options.Walking || next.Jumping!=options.Jumping || next.Lifestyle!=options.Lifestyle) Images.Clear();
            if(next.Jumping!=options.Jumping || next.RailLevel!=options.RailLevel) goals.Aim(null);
            options=next;
        }
    }
    private int size = 100;
    public int SizePercent
    {
        get => size;
        set => size = WalkTrack.ValidSize(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    public int SpeedPercent { get => stride.Percent; set => stride.Percent = value; }
    public double Walked => stride.Distance;
    internal double AtRest=>Life.Current.HasValue ? Life.Elapsed : standing;
    public double Remaining { get; private set; }
    public bool InTransit { get; private set; }
    // A floor grip is 0. A fall or a free skip only accepts a tap.
    private nint? transitWindow;
    public nint? DragWindow => InTransit ? transitWindow : Route.Platform.Window;
    public bool Occluded { get; set; }
    // A normal window masks only the covered pixels. Unlike a shell popup,
    // it must not cancel a drag or invalidate a flight already in progress.
    public bool PassingBehind { get; set; }
    public double Pace { get; set; }=UserPace.Neutral;
    public bool Dozing { get; set; }
    // A single ordinary window clipping only part of this body. Zero when
    // the owner is unknown, the body is hidden or another cover is involved.
    public nint PartialCover { get; set; }
    public bool FacingRight => right;
    private Bond encounter;
    private bool seatedGreeting;
    public int Lane => lane;
    public MeetingSpace Space => space;
    public Temper Trait { get; set; }
    private double StartDelay => Life.Needs.StartDelay(Trait);
    private double RestDelay => Activity.Rest(options.Walking,
        Trait switch { Temper.Lively => .88, Temper.Calm => 1.45, _ => 1.2 }) * UserPace.RestScale(Pace);
    public double X { get; set; }
    public bool Ready { get; private set; }
    public bool Idle { get; private set; }
    public Corridor Route { get; private set; }
    public Greeting? Reaction { get; private set; }
    public event Action<bool>? Interactive;
    internal bool Released => Interactive == null && !Ready && Reaction == null;
    public void SetInteractive(bool active) => Interactive?.Invoke(active);

    public void Reset()
    {
        Home.Reset();
        CancelTouch();
        LastSitting=seatedGreeting=false;
        lastTapPicture=null;
        Unbook();
        Life.Reset();
        Tempo.Reset();
        Corner.Clear();
        Images.Clear();
        Ready = Idle = false;
        right = lane == 1;
        pause = standing = bout = 0;
        lastStep = double.NegativeInfinity;
        InTransit = Occluded = PassingBehind = false;
        Pace=UserPace.Neutral;
        Dozing=false;
        PartialCover = 0;
        PointerDown = FinishingDrop = false;
        goals.Reset();
        stride.Reset();
        cornerTurn=-1;
        Reaction = null;
        frames.Release();
    }

    private double responseDelay, responseSpeed, adjustment;
    private double lastStep = double.NegativeInfinity;
    public void MakeRoom(double goal)
    {
        if(!CanWalk || SeatedResponse) { adjustment=0; return; }
        double delta = goal-X;
        double immediate = Math.Clamp(delta,-4*Route.Dpi,4*Route.Dpi);
        X+=immediate;
        adjustment=delta-immediate;
    }

    public void Greet(bool faceRight, double now, int count, Bond bond)
    {
        seatedGreeting=SeatedResponse && lastStep<now;
        facing = faceRight;
        since = now;
        retreat = 0;
        pause = standing = 0;
        encounter = bond;
        var rng = random ?? Random.Shared;
        expressionScale=Math.Clamp(Tempo.Scale,.65,1.55);
        responseDelay=.02+.185*rng.NextDouble();
        responseSpeed=.97+.22*rng.NextDouble();
        sway = (Trait == Temper.Lively ? 1.2 : Trait == Temper.Calm ? .65 : .88) *
            (.91 + rng.NextDouble()*.24) * (1-.15*Life.Needs.Fatigue);
        Greeting kind = bond switch
        {
            Bond.Rival => Greeting.Glare,
            Bond.Shy => Greeting.Flustered,
            _ when !seatedGreeting && CanJump && Trait == Temper.Lively &&
                (count==1 || rng.NextDouble()<.23+.55*Life.Needs.Exploration) => Greeting.Cheer,
            _ when count>1 && rng.NextDouble()<.45 => Greeting.Wink,
            _ => Greeting.Smile
        };
        kind=Life.Hello(kind,frames,bond,seatedGreeting);
        Reaction = kind;
        frames.Request(kind,seatedGreeting);
        schedule();
    }

    public void Leave()
    {
        if (Reaction == null) return;
        Reaction = null;
        adjustment = 0;
        if (cornerTurn>=0)
        {
            // Keep both feet at their resting spot, without the usual recoil.
            cornerTurn=-1;
            frames.Release();
            return;
        }
        seatedGreeting=false;
        if(CanWalk) X = Route.Clamp(X + retreat);
        right = !facing;
        goals.Separate();
        pause = 0;
        frames.Release();
    }

    private Performance React(double now,double dt)
    {
        if (cornerTurn>=0) return CornerReply(now);
        double step = Math.Clamp(adjustment,-220*Route.Dpi*dt,220*Route.Dpi*dt);
        X=Route.Clamp(X+step);
        adjustment-=step;
        double t = Math.Clamp((now - since - responseDelay)*responseSpeed, 0, 2.05);
        double direction = facing ? 1 : -1;
        bool look = facing;
        double dx = 0, up = 0;
        if (encounter == Bond.Friend)
        {
            double u = Math.Clamp((t - .26) / .63, 0, 1);
            up = 4 * u * (1 - u) * (Reaction == Greeting.Cheer ? 19 : 5) * sway;
        }
        else if (encounter == Bond.Rival)
        {
            dx = Math.Sin(4 * Math.PI * Math.Min(1, t / 1.55)) * 5 * sway * direction;
            if (t > 1.66) look = !facing;
        }
        else
        {
            if (t > .42) look = !facing;
            dx = -direction * 22 * sway * Math.Clamp((t - .42) / .65, 0, 1);
            retreat = dx * Route.Dpi;
        }
        var image = frames.Current;
        if (seatedGreeting || !CanWalk) dx=retreat=0;
        if (seatedGreeting || !CanJump) up=0;
        if (now-since<responseDelay || Reaction != Greeting.Cheer && t>1.84/expressionScale || Reaction == Greeting.Cheer && (!CanJump || t < .26 || t > .89)) image = null;
        if (seatedGreeting) image??=frames.Seat;
        return new(Route.Clamp(X + dx * Route.Dpi), up * Route.Dpi,
            new Pose((int)(t * 4 * expressionScale) % 3, look, 0), image,seatedGreeting);
    }

    public void Place(Corridor route, double x, bool transit, nint? window=null)
    {
        if (transit && Life.Current.HasValue && !Life.Burst) Life.End();
        Route = route;
        X = x;
        InTransit = transit;
        if (!transit) FinishingDrop = false;
        transitWindow = window;
    }

    public Performance Advance(Corridor route, WalkTrack path, WalkStep step, bool idle, double dt, double now, bool allowLife=true)
    {
        dt = MotionV4.Delta(dt);
        if (!Ready)
        {
            X = route.Clamp(path.Left + path.Width / 2 + path.Distance * (lane == 0 ? 1 : 0));
            right = X < route.Center;
            pause = StartDelay;
            Ready = true;
        }
        else if (Route != route)
        {
            // Preserve the local origin on the surface. Relocation does not contribute to a stride.
            X = route.Clamp(X + route.Left - Route.Left);
        }
        Route = route;
        if(idle && !Idle)
        {
            Images.Clear();
            // The idle rest replaces the remainder of a quiet walking break.
            // Keep the destination, and let the wake-up pose time the restart.
            pause=standing=bout=0;
        }
        Idle = idle || step.Waking;
        lastNow=now;
        if (DirectTouch || AwaitingLanding)
        {
            if (Idle || Occluded || space.IsHeld(this) || !space.DirectDrag) CancelTouch();
            else if (!InTransit && tapOnLanding is double tapX)
            {
                tapOnLanding=null;
                Tap(tapX,now);
            }
            else if (DirectTouch && (InTransit || !pressing && !TapBusy(now))) CancelTouch();
        }
        if ((Idle || Occluded || PassingBehind && CanWalk && !InTransit || space.Moving) && Life.Current.HasValue) Life.End();
        space.Evaluate(this, now);
        goals.Observe(this,allowLife,dt,pause);
        if (DirectTouch) return Respond(now);
        if (InTransit) return new(X, 0, new Pose(0, right, 0), null);
        if ((PassingBehind || Occluded) && CanWalk && !Idle && !Home.Reading && !space.IsHeld(this))
        {
            // Keep the current heading and normal step clock, even while no
            // pixels are visible. Reverse only at a real end of the support.
            double edge=route.Clamp(right ? route.Right : route.Left);
            if (Math.Abs(edge-X)<.0001)
            {
                right=!right;
                edge=route.Clamp(right ? route.Right : route.Left);
            }
            goals.Separate();
            pause=standing=bout=0;
            double prior=stride.Distance;
            X=stride.Walk(X,edge,path.TravelScale,dt,Tempo.Fps);
            if (stride.Distance>prior) lastStep=now;
            Remaining=Math.Abs(edge-X);
            return new(X,0,new Pose(3+stride.Index,right,0),
                Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
        }
        if (Home.Busy)
        {
            if (Idle || Occluded || space.IsHeld(this)) Home.Cancel();
            if (Home.Show(this,path,right,frames,random ?? Random.Shared,now) is {} feedback) return feedback;
        }
        if (Reaction != null) return React(now,dt);
        if (space.IsHeld(this)) return new(X, 0, new Pose(0, right, 0), null);
        var nap=step.Waking ? null : NapBoundary(idle,allowLife);
        if (nap is {} napEdge && SettleBeside(napEdge,path,dt,now) is {} settling) return settling;
        if (Idle)
        {
            if (Corner.Seated && !step.Seated && frames.Seat is {} seat)
                return new(X,0,step.Pose with {Right=right},seat,Perched:true);
            return new(X, 0, step.Pose with { Right = right }, step.Extra);
        }
        if (Corner.Active) return AtCorner(path,dt,now);

        var peer = space.Other(this);
        bool sharing = peer is { Ready:true, Idle:false, InTransit:false, Occluded:false, CanWalk:true } &&
            !space.Moving && route.Aligned(peer.Route);
        double clearance = sharing ? MeetingSpace.Threshold(this,peer!) : 0;
        double offset = sharing ? peer!.X - X : 0;
        var room = CanWalk ? Passage.KeepClear(this,peer) : null;
        // Keep moving through a pass. Prefer the next natural halt when
        // we're already close to our destination.
        bool passing=sharing && Math.Abs(offset)<clearance;
        // Keep the arrival tick for the chosen seat even when a gesture
        // came due on the way. Other walking stops retain their usual timing.
        bool finishing=CanWalk && pause<=0 && (Remaining>0 || goals.Visiting) &&
            Remaining < MotionV4.Rate(SpeedPercent)*path.TravelScale*2.6;
        // The motion engine sampled Touching at the start of the tick. A
        // reply can finish inside this tick. Resume the same seat immediately.
        bool resumingSeat=SeatedResponse && Life.Current==BreakPose.Sit;
        if((allowLife || resumingSeat) && !space.Moving && !Occluded &&
            Life.Play(this,frames,right,dt,now,!room.HasValue && !Approach.HasValue &&
                Booking==null && Rail==null && !passing,finishing) is { } pose)
        {
            pause=Math.Max(0,pause-dt);
            return pose;
        }
        if (!CanWalk)
        {
            if(options.Lifestyle==Intensity.Off) return new(X,0,new Pose(0,right,0),null);
            standing=(standing+dt*Tempo.Scale)%1.2;
            return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),null);
        }
        if (room.HasValue && peer!=null && Math.Abs(peer.X-X)<Math.Abs(peer.X-room.Value)) pause=0;
        if (pause > 0)
        {
            double part = Math.Min(pause, dt);
            pause -= part;
            standing += part*Tempo.Scale;
            dt -= part;
            if (pause > 0) return Life.Still(X,right,standing,pause);
        }
        double target = goals.Destination(Ground.Of(route), X, right, Trait, Life.Needs.Exploration,this);
        double reachable=Passage.StopAtPeer(this,target);
        if (nap is {} boundary) reachable=boundary.Stop(reachable);
        if (reachable!=target && Math.Abs(reachable-X)<.0001 && Approach==null)
        {
            right=peer!.X<X;
            goals.Separate();
            standing=bout=0;
            pause=RestDelay;
            return new(X,0,new Pose(0,right,0),null);
        }
        target=reachable;
        if (room is double limit && peer!=null)
        {
            target = limit<peer.X ? Math.Min(target,limit) : Math.Max(target,limit);
            if (Math.Abs(target-X)<.0001)
                return new(X,0,new Pose(0,right,0),null);
        }
        if (Math.Abs(target - X) < .0001)
        {
            if (Approach == null)
            {
                double rest=goals.Arrive(this,RestDelay,out bool returnedHome);
                bout=0;
                // Do not choose a long rest inside another sprite at a shared destination.
                if (sharing && Math.Abs(offset) < clearance * .8)
                {
                    double leftRoom = peer!.X - (route.Left + route.Radius);
                    double rightRoom = route.Right - route.Radius - peer.X;
                    // A dead end must not trap both pets at the same edge.
                    if (Math.Max(leftRoom,rightRoom) >= clearance * .8)
                    {
                        right = leftRoom < clearance * .8 || rightRoom >= clearance * .8 &&
                            (offset < 0 || offset == 0 && lane == 0);
                        goals.Separate();
                    }
                    else pause = RestDelay;
                }
                // The sit has its own clock. Do not make the pet wait through
                // the ordinary standing pause again after getting up.
                else pause = returnedHome && Life.TryRestAtRefuge(this,frames,right) ? 0 : rest;
            }
            standing = 0;
            return new(X, 0, new Pose(0, right, 0), null);
        }
        right = target > X;
        // A head-on pass must keep moving. Only the trailing walker yields
        // when it would otherwise hide behind one moving in the same direction.
        if (sharing && peer!.FacingRight == right && now-peer.lastStep is >=0 and <=.16 &&
            Math.Abs(offset)<clearance*.89 && (offset==0 ? lane==1 : (offset>0)==right))
        {
            standing += dt*Tempo.Scale;
            return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),null);
        }
        // Leave approach, take-off and peer clearance on the normal walking
        // clock. Only an uncommitted stroll follows the user's activity.
        double pace=Approach.HasValue || room.HasValue || passing || Booking!=null || Rail!=null
            ? UserPace.Neutral : Pace;
        double budget=UserPace.Bout(options.Walking,pace);
        double rate=UserPace.StrideScale(pace);
        double before=stride.Distance;
        X = stride.Walk(X, target, path.TravelScale, rate*Math.Min(dt,Math.Max(0,budget-bout)),Tempo.Fps);
        if (stride.Distance > before) lastStep = now;
        if(double.IsFinite(budget))
        {
            bout+=(stride.Distance-before)/(MotionV4.Rate(SpeedPercent)*rate);
            if(bout>=budget-1e-8)
            {
                bout=0;
                if(Math.Abs(X-target)>.0001) { pause=RestDelay; standing=0; }
            }
        }
        Remaining = Math.Abs(target-X);
        space.Evaluate(this, now);
        if (Reaction != null) return React(now,dt);
        return new(X, 0, new Pose(3 + stride.Index, right, 0),
            Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
    }
}
