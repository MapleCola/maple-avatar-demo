using System;
using System.Windows;

namespace Avatar;

internal enum Greeting { Smile, Wink, Cheer, Glare, Flustered }

internal sealed class GreetingFrames(RestFrames rest)
{
    public ClimbFrames Rails => rest.Rails;
    public Frame? Seat=>rest.Sitting;
    public Slot[] Expressions=>rest.Expressions;
    public Slot[] Cached(int id)=>rest.MotionFrames(id);
    // Indexed by gesture, never by partner or interaction count. Smile is shared with idle.
    public Slot[] Slots { get; } =
    [
        rest.Expressions[3],
        new(Motion.All[0], 0, "E01.0"),
        new(Motion.All[6], 0, "E09.0"),
        new(Motion.All[0], 0, "E04.0"),
        new(Motion.All[0], 0, "E05.0")
    ];
    private Slot? desired;
    private bool blocked;
    public Slot? Next => !blocked && desired is { Pending: true } ? desired : null;
    public Frame? Current => desired?.Frame;

    public void Request(Greeting value)
    {
        var next = Slots[(int)value];
        if (next == desired) return;
        Release();
        desired = next;
    }
    public void Release()
    {
        desired?.Frame?.ReleaseImage();
        desired = null;
    }
    public void Store(Slot slot, Frame frame)
    {
        if (frame.Walkable) slot.Frame = frame;
        else slot.Error = "표정 이미지 오류";
    }
    public void Fail(Slot slot, LoadError error)
    {
        if (error.Kind is Problem.Connection or Problem.Limit) blocked = true;
        slot.Error = error.Message;
    }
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

internal sealed class MeetingSpace(Random? chance = null)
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
            actor is not { Ready:true, Idle:false, Occluded:false, InTransit:false }) return false;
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
    public void Expire(double now)
    {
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
        if (!Moving || drag != null || actors[actor.Lane] != actor || !actor.Ready || actor.Idle || actor.InTransit || actor.Occluded || now >= expires)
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
    private void EndGreeting(double now)
    {
        if (!Reacting) return;
        Reacting = false;
        nextGreeting = now + QuietSeconds;
        foreach (var actor in actors) actor?.Leave();
    }

    public void Evaluate(Walker actor, double now)
    {
        Expire(now);
        if (drag == actor && actor.Idle) SetMove(false, now);
        var peer = Other(actor);
        if (peer == null || !actor.Ready || !peer.Ready) return;
        if (peer.Route.Platform != actor.Route.Platform)
        {
            if (!actor.InTransit && !peer.InTransit && !Moving) enteredAt = null;
            EndGreeting(now);
            return;
        }
        // The two callbacks may see different revisions of one window for a tick.
        if (!actor.Route.Aligned(peer.Route)) return;
        double distance = Math.Abs(actor.X - peer.X);
        double near = Threshold(actor, peer);
        if (Moving || actor.Idle || peer.Idle || actor.InTransit || peer.InTransit || actor.Occluded || peer.Occluded)
        {
            EndGreeting(now);
            return;
        }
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

internal sealed class Walker(int lane, MeetingSpace space, GreetingFrames frames, Action schedule, Random? random = null)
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
    public void StartGrip()
    {
        Life.MovedByHand(Walked);
        Faces.Begin();
        schedule();
    }

    private readonly WalkGoals goals = new(random ?? Random.Shared);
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
            if(next.Jumping!=options.Jumping && Life.Burst) Life.End();
            if(next.Walking!=options.Walking || next.Jumping!=options.Jumping || next.Lifestyle!=options.Lifestyle) Images.Clear();
            if(next.Jumping==Intensity.Off) goals.Aim(null);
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
    public bool Occluded { get; set; }
    public bool FacingRight => right;
    private Bond encounter;
    public int Lane => lane;
    public MeetingSpace Space => space;
    public Temper Trait { get; set; }
    private double StartDelay => Life.Needs.StartDelay(Trait);
    private double RestDelay => Activity.Rest(options.Walking,
        Trait switch { Temper.Lively => .88, Temper.Calm => 1.45, _ => 1.2 });
    public double X { get; set; }
    public bool Ready { get; private set; }
    public bool Idle { get; private set; }
    public Corridor Route { get; private set; }
    public Rect Body { get; set; } = Rect.Empty;
    public Rect Badge { get; set; } = Rect.Empty;
    public Greeting? Reaction { get; private set; }
    public event Action<bool>? Interactive;
    internal bool Released => Interactive == null && !Ready && Reaction == null;
    public void SetInteractive(bool active) => Interactive?.Invoke(active);

    public void Reset()
    {
        Unbook();
        Life.Reset();
        Tempo.Reset();
        Images.Clear();
        Ready = Idle = false;
        Body = Badge = Rect.Empty;
        right = lane == 1;
        pause = standing = bout = 0;
        lastStep = double.NegativeInfinity;
        InTransit = Occluded = false;
        goals.Reset();
        stride.Reset();
        Reaction = null;
        frames.Release();
    }

    private double responseDelay, responseSpeed, adjustment;
    private double lastStep = double.NegativeInfinity;
    public void MakeRoom(double goal)
    {
        if(!CanWalk) { adjustment=0; return; }
        double delta = goal-X;
        double immediate = Math.Clamp(delta,-4*Route.Dpi,4*Route.Dpi);
        X+=immediate;
        adjustment=delta-immediate;
    }

    public void Greet(bool faceRight, double now, int count, Bond bond)
    {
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
            _ when CanJump && Trait == Temper.Lively &&
                (count==1 || rng.NextDouble()<.23+.55*Life.Needs.Exploration) => Greeting.Cheer,
            _ when count>1 && rng.NextDouble()<.45 => Greeting.Wink,
            _ => Greeting.Smile
        };
        kind=Life.Hello(kind,frames,bond);
        Reaction = kind;
        frames.Request(kind);
        schedule();
    }

    public void Leave()
    {
        if (Reaction == null) return;
        Reaction = null;
        adjustment = 0;
        if(CanWalk) X = Route.Clamp(X + retreat);
        right = !facing;
        goals.Separate();
        pause = 0;
        frames.Release();
    }

    private Performance React(double now,double dt)
    {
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
        if (!CanWalk) dx=retreat=0;
        if (!CanJump) up=0;
        if (now-since<responseDelay || Reaction != Greeting.Cheer && t>1.84/expressionScale || Reaction == Greeting.Cheer && (!CanJump || t < .26 || t > .89)) image = null;
        return new(Route.Clamp(X + dx * Route.Dpi), up * Route.Dpi,
            new Pose((int)(t * 4 * expressionScale) % 3, look, 0), image);
    }

    public void Place(Corridor route, double x, bool transit)
    {
        if (transit && Life.Current.HasValue && !Life.Burst) Life.End();
        Route = route;
        X = x;
        InTransit = transit;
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
        if(idle && !Idle)Images.Clear();
        Idle = idle || step.Waking;
        if ((Idle || Occluded || space.Moving) && Life.Current.HasValue) Life.End();
        space.Evaluate(this, now);
        if (InTransit) return new(X, 0, new Pose(0, right, 0), null);
        if (Reaction != null) return React(now,dt);
        if (space.IsHeld(this)) return new(X, 0, new Pose(0, right, 0), null);
        if (Idle) return new(X, 0, step.Pose with { Right = right }, step.Extra);

        var peer = space.Other(this);
        bool sharing = peer is { Ready:true, Idle:false, InTransit:false, Occluded:false, CanWalk:true } &&
            !space.Moving && route.Aligned(peer.Route);
        double clearance = sharing ? MeetingSpace.Threshold(this,peer!) : 0;
        double offset = sharing ? peer!.X - X : 0;
        var room = CanWalk ? Passage.KeepClear(this,peer) : null;
        // Keep moving through a pass. Prefer the next natural halt when
        // we're already close to our destination.
        bool passing=sharing && Math.Abs(offset)<clearance;
        bool finishing=CanWalk && pause<=0 && Remaining>0 &&
            Remaining < MotionV4.Rate(SpeedPercent)*path.TravelScale*2.6;
        if(allowLife && !space.Moving && !Occluded &&
            Life.Play(this,frames,right,dt,now,!room.HasValue && !Approach.HasValue &&
                Booking==null && Rail==null && !passing,finishing) is { } pose)
        {
            pause=Math.Max(0,pause-dt);
            return pose;
        }
        if (!CanWalk)
        {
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
        double target = goals.Destination(Ground.Of(route), X, right, Trait, Life.Needs.Exploration);
        double reachable=Passage.StopAtPeer(this,target);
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
                goals.Arrive();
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
                else pause = RestDelay;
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
        double budget=Activity.Bout(options.Walking);
        double before=stride.Distance;
        X = stride.Walk(X, target, path.TravelScale, Math.Min(dt,Math.Max(0,budget-bout)),Tempo.Fps);
        if (stride.Distance > before) lastStep = now;
        if(double.IsFinite(budget))
        {
            bout+=(stride.Distance-before)/MotionV4.Rate(SpeedPercent);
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
