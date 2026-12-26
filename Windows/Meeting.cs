using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal enum Greeting { Smile, Wink, Cheer, Glare, Flustered }

internal sealed class GreetingFrames(RestFrames rest)
{
    internal RestFrames Rest=>rest;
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
    internal string? RequestedEmotion=>desired?.Emotion;

    // A cached picture can already be labelled for a different slot. In
    // particular, never present a seated eyelid as a conversational face.
    internal static Frame? GreetingImage(Slot? slot) =>
        slot is {Fallback:false,Frame:{Walkable:true,Expression:1 or 2 or 4 or 5 or 9} image} &&
        image.Art==slot.Motion.Id && image.Expression==(slot.Emotion[1]-'0')*10+slot.Emotion[2]-'0'
            ? image:null;
    internal Frame? CurrentGreeting=>desired?.Motion.Id==7 && Seat==null ? null : GreetingImage(desired);

    public void Request(Greeting value,bool seated=false)
    {
        var slot=seated ? SeatedSlot(value) : Slots[(int)value];
        if (seated && Seat==null) slot=null;
        if (slot!=null) rest.Retry(onDemand:true,seatedRequest:seated);
        Select(slot);
    }
    internal void SelectCached(Slot slot)
    {
        if(slot.Error==null && (GreetingImage(slot)!=null ||
           slot==rest.Expressions[1] && slot is {Fallback:false,Frame:{Walkable:true,Art:7,Expression:6}}))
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
    public Rect Monitor {get;init;}
    internal DesktopArea FloorArea=>new(Platform.Work,Dpi,Monitor:Monitor);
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
            Math.Min(path.Width / 2 + 3 * desktop.Dpi, (right - left) * .5), desktop.Dpi) {Monitor=desktop.Monitor};
    }
}

internal readonly record struct Performance(double Center, double Rise, Pose Pose, Frame? Extra,bool Perched=false,bool Gesture=false);

internal enum NoticeRange { Close, Normal, Wide }

internal sealed partial class MeetingSpace(Random? chance = null)
{
    internal const int MaxPets=6;
    private const double QuietSeconds=30;
    private readonly Random encounters = chance ?? new Random();
    private readonly Walker?[] actors = new Walker?[MaxPets];
    private readonly Walker?[] partners = new Walker?[MaxPets];

    // Slots can be sparse after a re-selection. Keep pair history separate
    // from the active partner so two unrelated greetings never block each other.
    private struct Encounter
    {
        public double? Entered;
        public double Began, Next, NextCorner;
        public int Greetings, CornerTurns, LastOpener;
        public bool LastExchange;
        public bool InCorner;
        public Bond CornerBond;
        public MapleMeeting? Meeting;
        public FriendlyRound? Friendly;
        public double? HiddenSince;
        public double Held;
        public readonly bool Talking=>Meeting is { Mode:DayMode.Free or DayMode.Game,Turns:0 } &&
            (Friendly==null || Friendly.Answer==FriendlyAnswer.Chat);
    }
    private readonly Encounter[] history=new Encounter[MaxPets*MaxPets];
    private readonly (Bond Bond, NoticeRange Range)?[] preferences=new (Bond,NoticeRange)?[MaxPets*MaxPets];
    private static int PairIndex(int a,int b) => a<b ? a*MaxPets+b : b*MaxPets+a;
    private ref Encounter Pair(Walker a,Walker b) => ref history[PairIndex(a.Lane,b.Lane)];
    public Walker? At(int lane) => (uint)lane<MaxPets ? actors[lane] : null;
    public void SetPair(int laneA,int laneB,Bond bond,NoticeRange range)
    {
        if ((uint)laneA>=MaxPets || (uint)laneB>=MaxPets || laneA==laneB)
            throw new ArgumentException("서로 다른 두 캐릭터를 선택하세요.");
        preferences[PairIndex(laneA,laneB)]=(bond,range);
    }
    internal Bond RelationFor(Walker a,Walker b) =>
        Plan.Automatic ? Pair(a,b).Meeting?.Bond ?? Bond.Friend :
            preferences[PairIndex(a.Lane,b.Lane)]?.Bond ?? Relationship;
    internal NoticeRange RangeFor(Walker a,Walker b) =>
        Plan.Automatic ? NoticeRange.Normal : preferences[PairIndex(a.Lane,b.Lane)]?.Range ?? Range;
    internal bool QuietEncounter(Walker a, Walker b, double now)
    {
        ref var pair=ref Pair(a,b);
        return (pair.Entered ?? now)<pair.Next;
    }
    public int MotionFps {get; internal set;}=MotionTempo.Default;
    public NoticeRange Range { get; set; } = NoticeRange.Normal;
    public int Encounters { get; private set; }
    public int Rolls { get; private set; }
    public double NoticeDistance(Walker a, Walker b) =>
        Threshold(a,b) * (RangeFor(a,b) switch { NoticeRange.Close => 1, NoticeRange.Wide => 2, _ => 1.5 });

    // Only the ten-minute histories expire in release order. A newer first
    // pull can unlock long before an older fourth pull on another window.
    private const int PullMemory=600;
    private readonly record struct WindowPull(nint Window,uint? Owner,double Released,int Count)
    {
        internal double Until=>Released+(Count switch {1=>60,2=>180,3=>300,_=>600});
    }
    private readonly List<WindowPull> pulls=new();
    private double pullClock,nextOwnerCheck;

    private void AdvancePullClock(double now)
    {
        pullClock=pulls.Count==0 ? now : Math.Max(now,pullClock);
        int expired=0;
        while (expired<pulls.Count && pullClock>=pulls[expired].Released+PullMemory)expired++;
        if(expired>0)pulls.RemoveRange(0,expired);
    }
    public bool Avoids(nint window)
    {
        if(Plan.Protects(window))return true;
        foreach(var entry in pulls)
            if(entry.Window==window)return pullClock<entry.Until;
        return false;
    }
    public void PulledDown(nint window,double now,Scene scene,uint? atGrip)
    {
        if(window==0 || atGrip==0 || !double.IsFinite(now))return;
        AdvancePullClock(now);
        var current=scene.WindowOwner(window);
        bool invalid=current==0 || current.HasValue && atGrip.HasValue && current!=atGrip;
        uint? owner=current??atGrip;
        int count=1;
        for(int i=0;i<pulls.Count;i++)
        {
            var last=pulls[i];
            if(last.Window!=window)continue;
            // Keep a known owner across a transient missing observation.
            // A confirmed replacement never inherits even a dormant history.
            bool replaced=owner.HasValue && last.Owner.HasValue && owner!=last.Owner;
            if(invalid && current!=0 && !replaced)return;
            if(!replaced)
            {
                count=Math.Min(4,last.Count+1);
                owner??=last.Owner;
            }
            pulls.RemoveAt(i);
            break;
        }
        if(invalid)return;
        if(pulls.Count==0)nextOwnerCheck=pullClock+1;
        pulls.Add(new(window,owner,pullClock,count));
        foreach (var pet in actors)
        {
            if (pet==null || (pet.Rail?.Area.Target!=window && pet.Booking?.Id!=window)) continue;
            pet.Unbook();
            pet.Aim(null);
        }
    }

    private double expires;
    private Walker? drag;
    private double grabOffset;
    public Bond Relationship { get; set; }
    // A session-wide safety switch. Enabling direct hit testing never arms a
    // gesture, schedules images, or suspends normal movement.
    public bool DirectDrag { get; private set; } = true;
    public void SetDirectDrag(bool enabled)
    {
        if (DirectDrag==enabled) return;
        if (!enabled) Controlled?.EndManual();
        DirectDrag=enabled;
        if (Moving) SetMove(false,0);
        else ModeChanged?.Invoke();
    }
    public bool BeginDrag(Walker actor,double x,double now)
    {
        if (!DirectDrag || Moving || actors[actor.Lane]!=actor ||
            actor is not { Ready:true, Idle:false, Occluded:false, DragWindow:not null }) return false;
        Controlled?.EndManual();
        EndGreeting(actor,now);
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
        if(pulls.Count>0)AdvancePullClock(now);
        // All walkers share the owner check, including the interval when
        // climbing is allowed again but a subsequent pull still counts.
        if (scene!=null && pulls.Count>0 && pullClock>=nextOwnerCheck)
        {
            nextOwnerCheck=pullClock+1;
            for (int i=pulls.Count-1;i>=0;i--)
            {
                var item=pulls[i];
                if (scene.WindowOwner(item.Window) is not { } owner) continue;
                if (owner==0 || item.Owner.HasValue && item.Owner!=owner) pulls.RemoveAt(i);
                else if (!item.Owner.HasValue) pulls[i]=item with {Owner=owner};
            }
        }
        if (Moving && now >= expires) SetMove(false, now);
    }
    private int activePairs;
    public bool Reacting => activePairs>0;
    public bool IsReacting(Walker actor) => At(actor.Lane)==actor && partners[actor.Lane]!=null;
    public int Count { get; private set; }
    public int Registered { get; private set; }
    public event Action? ModeChanged;
    public static double Clock => System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency;

    public void Attach(Walker actor)
    {
        if ((uint)actor.Lane>=MaxPets || actor.Space!=this) throw new ArgumentException(nameof(actor));
        if (actors[actor.Lane] is {} previous)
        {
            if (previous==actor) return;
            Detach(previous);
        }
        actors[actor.Lane]=actor;
        Registered++;
        actor.Reset();
    }
    public void Detach(Walker actor)
    {
        if (At(actor.Lane)!=actor) return;
        if (drag==null || drag==actor) SetMove(false,0);
        EndGreeting(actor,0);
        actors[actor.Lane]=null;
        Registered--;
        actor.Reset();
        for(int i=0;i<MaxPets;i++) history[PairIndex(actor.Lane,i)]=default;
        if(Registered<2) Count=Encounters=Rolls=CornerGreetings=0;
    }

    public void SetMove(bool value, double now)
    {
        value &= Registered > 0;
        if (Moving == value) return;
        if (value) Controlled?.EndManual();
        if (value) foreach(var pet in actors) if(pet!=null) EndGreeting(pet,now);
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
        foreach (var pet in actors) if(pet!=null && pet!=actor) pet.SetInteractive(false);
        grabOffset = x - actor.X;
        return true;
    }
    public void Move(Walker actor, double x)
    {
        if (drag != actor || !double.IsFinite(x)) return;
        actor.X = actor.Route.Clamp(x - grabOffset);
        foreach (var peer in actors)
            if (peer is {Ready:true} && peer!=actor && actor.Route.Aligned(peer.Route) &&
                Math.Abs(actor.X-peer.X)>ReleaseDistance(actor,peer)) Pair(actor,peer).Entered=null;
    }
    public void Drop(Walker actor, double x, double now)
    {
        if (actor != drag) return;
        Move(actor, x);
        SetMove(false, now);
        Evaluate(actor, now);
    }

    public Walker? Other(Walker actor)
    {
        if (IsReacting(actor)) return partners[actor.Lane];
        Walker? nearest=null;
        double best=double.PositiveInfinity;
        foreach(var peer in actors)
        {
            if (peer==null || peer==actor || peer.InHome) continue;
            if (Registered==2) return peer;
            if (!peer.Ready || !actor.Route.Aligned(peer.Route)) continue;
            double distance=Math.Abs(actor.X-peer.X);
            if(distance<best) { nearest=peer;best=distance; }
        }
        return nearest;
    }
    public static double Threshold(Walker a, Walker b) => (a.Route.Radius + b.Route.Radius) * .92;
    // A short recoil during a shy greeting is still part of the same encounter.
    private double ReleaseDistance(Walker a, Walker b)
    {
        double near = NoticeDistance(a, b);
        double span = a.Route.Right - a.Route.Left - a.Route.Radius - b.Route.Radius;
        return near + Math.Min(72 * a.Route.Dpi, Math.Max(0, span - near) * .65);
    }
    private void BeginGreeting(Walker a, Walker b, double now, bool corner)
    {
        a.PeerCue.Forget();
        b.PeerCue.Forget();
        partners[a.Lane]=b;
        partners[b.Lane]=a;
        activePairs++;
        ref var pair=ref Pair(a,b);
        pair.Began=now;
        pair.HiddenSince=null;
        pair.Held=0;
        pair.InCorner=corner;
        pair.Meeting=Plan.Automatic ? DrawMeeting(a,b,corner) : null;
        pair.Friendly=OfferRound(a,b,pair.Meeting,pair.Greetings,now,corner);
        if(!corner && pair.Friendly==null && pair.Meeting is {Mode:DayMode.Free or DayMode.Game} passing)
            pair.Meeting=PassingGreeting(a,b,passing);
        if (corner) cornerPairs++;
    }

    // A neighbour can displace both partners in the same direction. Keep
    // the pair together, but give them their full reply after the last step.
    internal void GreetingStep(Walker actor,double now)
    {
        if (!IsReacting(actor) || partners[actor.Lane] is not {} peer) return;
        Pair(actor,peer).Began=now;
        actor.WaitToReply(now);
        peer.WaitToReply(now);
    }

    internal void EndGreeting(Walker actor,double now)
    {
        if (At(actor.Lane)!=actor || partners[actor.Lane] is not {} peer) return;
        ref var pair=ref Pair(actor,peer);
        partners[actor.Lane]=partners[peer.Lane]=null;
        activePairs--;
        if (pair.InCorner)
        {
            cornerPairs--;
            pair.InCorner=false;
            pair.NextCorner=now+CornerPause(pair);
        }
        pair.Next=now+QuietSeconds;
        pair.CornerBond=default;
        if(pair.Friendly!=null){actor.Thought.EndFriendly();peer.Thought.EndFriendly();}
        pair.Friendly=null;
        pair.Meeting=null;
        actor.Leave();
        peer.Leave();
    }

    internal bool Talking(Walker actor)=>IsReacting(actor) && Pair(actor,partners[actor.Lane]!).Talking;

    // Freeze the shared age, not the random choice. The clock and both
    // poses resume together. A longer obstruction ends this encounter.
    private static bool KeepConversation(Walker a,Walker b,double now,bool covered,ref Encounter pair)
    {
        double gap=now-(pair.HiddenSince??now);
        if(gap<0 || pair.Held+gap>1.2+1e-9)return false;
        if(covered)pair.HiddenSince??=now;
        else
        {
            pair.HiddenSince=null;
            pair.Held+=gap;
            pair.Began+=gap;
            a.WaitToReply(pair.Began);
            b.WaitToReply(pair.Began);
        }
        a.PauseConversation(covered);
        b.PauseConversation(covered);
        return true;
    }

    public void Evaluate(Walker actor, double now)
    {
        Expire(now);
        if (drag==actor && actor.Idle) SetMove(false,now);
        if (!actor.Ready || At(actor.Lane)!=actor) return;
        // Finish an existing exchange with its original partner. A third
        // passerby can neither take the partner's place nor end the exchange.
        if (partners[actor.Lane] is {} partner)
        {
            EvaluatePair(actor,partner,now);
            return;
        }
        if (Registered<2 || Moving || actor.InHome || actor.PlayingPointer || actor.LedgeEngaged || actor.ObservingStart(now))
        {
            actor.PeerCue.Forget();
            return;
        }
        Walker? nearest=null;
        double best=double.PositiveInfinity;
        foreach (var peer in actors)
        {
            if (peer is not {Ready:true,InHome:false} || peer==actor) continue;
            ref var pair=ref Pair(actor,peer);
            if (peer.Route.Platform!=actor.Route.Platform)
            {
                if(!actor.InTransit && !peer.InTransit) pair.Entered=null;
                continue;
            }
            if (!actor.Route.Aligned(peer.Route)) continue;
            double distance=Math.Abs(actor.X-peer.X);
            if (pair.Entered.HasValue && distance>ReleaseDistance(actor,peer)) pair.Entered=null;
            // A hidden or airborne neighbour must not mask the next visible
            // partner. Keep the separation check above for their own cooldown.
            if (Plan.Automatic && !peer.VisibleOnPath) continue;
            if (peer.PlayingPointer || peer.LedgeEngaged || peer.ObservingStart(now) || partners[peer.Lane]!=null) continue;
            if (actor.Corner.PartnerLane>=0 && actor.Corner.PartnerLane!=peer.Lane) continue;
            if (distance<best) { nearest=peer; best=distance; }
        }
        // A cue belongs to just one neighbour. Both walkers must still
        // remember each other, even when their callbacks run in reverse.
        if (actor.PeerCue.Id!=0 && (nearest==null || actor.PeerCue.Id!=nearest.Lane+1))
            actor.PeerCue.Forget();
        if (nearest!=null) EvaluatePair(actor,nearest,now);
    }

    private void EvaluatePair(Walker actor, Walker peer, double now)
    {
        ref var pair=ref Pair(actor,peer);
        if (!peer.Ready || peer.Route.Platform!=actor.Route.Platform)
        {
            if (!actor.InTransit && !peer.InTransit && !Moving) pair.Entered=null;
            EndGreeting(actor,now);
            return;
        }
        // The two callbacks may see different revisions of one window for a tick.
        if (!actor.Route.Aligned(peer.Route))
        {
            if (pair.InCorner || pair.Meeting.HasValue) EndGreeting(actor,now);
            return;
        }
        double distance=Math.Abs(actor.X-peer.X);
        double near=Threshold(actor,peer);
        // A chat uses its own pause; never borrow the hand game's reveal clock.
        bool covered=actor.Occluded || peer.Occluded || actor.PassingBehind || peer.PassingBehind ||
            actor.PartialCover!=0 || peer.PartialCover!=0 || pair.Friendly?.HeadroomLost(now)==true;
        bool talking=pair.Talking;
        bool holdingPlay=!talking && (covered || pair.Friendly?.Paused==true);
        if ((Moving && (!Dragging || drag==actor || drag==peer)) || actor.Touching || peer.Touching ||
            actor.Options.Lifestyle==Intensity.Off || peer.Options.Lifestyle==Intensity.Off ||
            actor.Idle || peer.Idle || actor.InTransit || peer.InTransit ||
            actor.Dozing || peer.Dozing || !AllowsMeeting(actor,peer,now,pair.Meeting) ||
            (talking || pair.Friendly!=null) && !pair.InCorner && distance>NoticeDistance(actor,peer) ||
            pair.Friendly is {Answer:FriendlyAnswer.Play} && (!actor.FacingPartner(peer) || !peer.FacingPartner(actor)) ||
            talking && covered && Plan.Mode==DayMode.Game && Plan.Target is not {Target:not 0} ||
            talking && (covered || pair.HiddenSince.HasValue) && !KeepConversation(actor,peer,now,covered,ref pair) ||
            holdingPlay && (pair.Friendly==null || !pair.Friendly.KeepPlay(actor,peer,now,ref pair.Began,covered)))
        {
            actor.PeerCue.Forget();
            EndGreeting(actor,now);
            return;
        }
        if(talking && covered)return;
        if (EvaluateCorner(actor,peer,distance,now,ref pair))
        {
            actor.PeerCue.Forget();
            return;
        }
        if (IsReacting(actor))
        {
            if (now-pair.Began>=(pair.Friendly?.Duration ?? pair.Meeting?.Duration ?? 2.05)) EndGreeting(actor,now);
            return;
        }
        bool deferred=pair.Entered.HasValue;
        if (deferred && actor.PeerCue.Id==0) return;
        if (distance>NoticeDistance(actor,peer))
        {
            actor.PeerCue.Forget();
            return;
        }
        bool busy=actor.Life.Busy || peer.Life.Busy;
        bool blocked=actor.Approach.HasValue || peer.Approach.HasValue ||
            actor.Booking.HasValue || peer.Booking.HasValue;
        if (deferred)
        {
            if (blocked || !Plan.Automatic || !actor.PeerCue.Pending(peer.Lane+1,now) ||
                !peer.PeerCue.Pending(actor.Lane+1,now))
            {
                actor.PeerCue.Forget();
                return;
            }
            if (busy) return;
            // Spend the single opportunity before checking room and drawing.
            // A blocked path or a missed greeting never gets a second try.
            actor.PeerCue.Decide(peer.Lane+1,now);
            peer.PeerCue.Decide(actor.Lane+1,now);
        }
        var left = actor.X<peer.X || actor.X==peer.X && actor.Lane>peer.Lane ? actor : peer;
        var right = left==actor ? peer : actor;
        // Only restore minimum clearance after an overlap, leaving room for
        // stationary neighbours on either side of this pair.
        double lower=left.Route.Left+left.Route.Radius+near/2;
        double upper=right.Route.Right-right.Route.Radius-near/2;
        if (Plan.Automatic && Plan.Target is {Target:not 0} target)
        {
            BoundCentre(left,target,-near/2,ref lower,ref upper);
            BoundCentre(right,target,near/2,ref lower,ref upper);
        }
        if (Registered>2)
        {
            foreach(var other in actors)
            {
                if (other is not { Ready:true, InTransit:false } || other==left || other==right ||
                    Plan.Automatic && !other.VisibleOnPath || !left.Route.Aligned(other.Route)) continue;
                if (other.X<=left.X) lower=Math.Max(lower,other.X+Threshold(left,other)+near/2);
                else if (other.X>=right.X) upper=Math.Min(upper,other.X-Threshold(right,other)-near/2);
                else return;
            }
        }
        if (lower>upper) return;
        if (!deferred)
        {
            pair.Entered=now;
            Encounters++;
        }
        if (QuietEncounter(actor,peer,now) || blocked) return;
        if (busy)
        {
            if (Plan.Automatic)
            {
                // A real separation resets Entered. The other walker may
                // not have ticked while apart, so start both clocks afresh.
                actor.PeerCue.Forget();
                peer.PeerCue.Forget();
                actor.PeerCue.Notice(peer.Lane+1,now);
                peer.PeerCue.Notice(actor.Lane+1,now);
            }
            return;
        }
        Rolls++;
        if (encounters.Next(Plan.Automatic && Plan.Mode==DayMode.Hunt ? 2 : 3)!=0) return;
        if (distance<near)
        {
            double center=Math.Clamp((left.X+right.X)/2,lower,upper);
            left.MakeRoom(center-near/2);
            right.MakeRoom(center+near/2);
        }
        BeginGreeting(left,right,now,false);
        Count++;
        pair.Greetings++;
        var bond=RelationFor(left,right);
        left.Greet(true,now,pair.Greetings,bond);
        right.Greet(false,now,pair.Greetings,bond);
    }
}

internal sealed partial class Walker(int lane, MeetingSpace space, GreetingFrames frames, Action schedule, Random? random = null)
{
    internal Thought Thought { get; } = new(frames);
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
    private bool pressing, pressedDuringNap;
    private Performance? pressedHop;
    internal bool LastSitting { get; set; }
    internal bool SeatedResponse => (LastSitting || InHome && GroupSeated) && !InTransit && options.Lifestyle!=Intensity.Off &&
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
    private bool tapOnlyLooks;
    private double lastTouchAt=double.NegativeInfinity;
    private bool lookRight;
    private bool tapTurns;
    private double tapDelay,tapFaceEnd;
    internal HomeResponse Home { get; } = new();
    private bool DirectTouch => pressing || tapLength>0;
    public bool Touching => DirectTouch || Home.Busy || ManualActive;
    public bool Checking => Home.Reading;
    public void BeginMenu()
    {
        EndManual();
        InterruptForInput(lastNow);
        WakeIndoor();
        space.EndGreeting(this,lastNow);
        CancelTouch();
        if (!SeatedResponse) Life.End();
        Home.Begin();
    }
    public void EndMenu(bool pending) => Home.Close(pending && options.Lifestyle!=Intensity.Off,lastNow);
    public event Action? MenuLost;
    internal void LoseMenuSupport()
    {
        if (!Checking && !PassiveMenu) return;
        // Release the session interest before dropping the visual hold.
        MenuLost?.Invoke();
        Home.Reset();
    }
    public void CompleteSchedule()
    {
        if (!Ready || Idle || Occluded || space.Moving || ManualActive || DirectTouch || AwaitingLanding ||
            options.Lifestyle==Intensity.Off) return;
        // A result from an open details pane can arrive mid-action. Keep
        // that one confirmed result silent until the actor finishes. A
        // directly opened menu already owns the actor and takes priority.
        if(space.Plan.Automatic && !Home.Reading &&
            (Life.Busy || PlayingPointer || LedgeEngaged || space.IsReacting(this)))
        {
            Home.Complete(defer:true);
            return;
        }
        space.EndGreeting(this,lastNow);
        if (!SeatedResponse) Life.End();
        Home.Complete();
    }
    private double lastNow;
    internal bool TapBusy(double now) => AwaitingLanding ||
        tapLength>0 && now<tappedAt+tapLength+(waitingForFace?FaceWait:0);
    public void Press(double now,Performance? hop=null)
    {
        if(TapBusy(now))return;
        InterruptForInput(now);
        WakeIndoor();
        // Capture can end without a tap or a drag. Wake the free nap here
        // so losing capture cannot bring the old dream back on release.
        bool waking=Life.Current==BreakPose.Nap;
        if(waking)
        {
            Life.End();
            ClearRestFinish();
        }
        Home.Cancel();
        space.EndGreeting(this,now);
        CancelTouch();
        tapSeated=SeatedResponse;
        pressing=true;
        pressedDuringNap=waking;
        pressedHop=hop;
    }
    public bool ReleasePress()
    {
        pressing=false;
        bool airborne=pressedHop.HasValue;
        pressedHop=null;
        return airborne;
    }
    public void Tap(double x,double now)
    {
        if(TapBusy(now))return;
        bool interrupted=pressedDuringNap || Life.Restoring || Dozing || Idle;
        InterruptForInput(now);
        WakeIndoor();
        CancelTouch();
        Home.Cancel();
        if (InTransit) { tapOnLanding=x; return; }
        space.EndGreeting(this,now);
        tapSeated=SeatedResponse;
        if (!tapSeated) Life.End();
        tappedAt=now;
        lookRight=Math.Abs(x-X)<2*Route.Dpi ? right : x>X;
        var rng=random??Random.Shared;
        if(space.Plan.Automatic)
        {
            // Gaze, response time and face are separate decisions. A tired
            // walker can still reply promptly or take a second look.
            tapTurns=rng.NextDouble()<.20+.23*Life.Needs.Curiosity;
            tapDelay=(.13+.10*Life.Needs.Fatigue)*rng.NextDouble();
            tapLength=1.55+.60*rng.NextDouble();
            tapFaceEnd=tapDelay+.92+.46*rng.NextDouble();
            // The first tap can be acknowledged with a glance. A second
            // invitation can earn a wink, a startled face needs an interruption.
            bool familiar=now-lastTouchAt is >0 and <7;
            lastTouchAt=now;
            tapOnlyLooks=rng.NextDouble()<.25+.27*Life.Needs.Fatigue;
            if(!tapOnlyLooks){
                var kind=interrupted && !tapSeated && rng.NextDouble()<.46 ? Greeting.Flustered :
                    familiar && rng.NextDouble()<.53 ? Greeting.Wink : Greeting.Smile;
                frames.Request(kind,tapSeated);
            }
            else frames.Release();
        }
        else
        {
            tapTurns=Trait==Temper.Calm;
            tapDelay=Trait==Temper.Steady ? .23:0;
            tapFaceEnd=tapLength=Trait switch { Temper.Lively=>1.55, Temper.Calm=>1.90, _=>2.15 };
            frames.RequestTap(rng,lastTapPicture,tapSeated);
        }
        waitingForFace=frames.Next!=null;
        if(waitingForFace || frames.RetryPending) schedule();
    }
    private void CancelTouch()
    {
        directPat=pressing=pressedDuringNap=tapSeated=false;
        pressedHop=null;
        tapOnLanding=null;
        if(tapLength>0) frames.Release();
        tapPicture?.ReleaseImage();
        tapPicture=null;
        waitingForFace=faceResolved=tapOnlyLooks=false;
        tapLength=0;
    }
    private Performance Respond(double now)
    {
        var seat=tapSeated ? frames.Seat:null;
        if(pressing) return pressedHop ?? new(X,0,new Pose(0,right,0),seat,tapSeated);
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
        // Lock the chosen picture on its first visible beat. A late image
        // cannot replace it halfway through a turn.
        bool turn=tapTurns && t is >.53 and <1.12;
        if(!tapOnlyLooks && !faceResolved && t>=tapDelay) {
            tapPicture=space.Plan.Automatic
                ? frames.Current is {Walkable:true} f && f.Art==(tapSeated?7:0) ? f:null
                : frames.ResolveTap(random??Random.Shared,lastTapPicture,tapSeated);
            if(tapPicture!=null)lastTapPicture=tapPicture.Fingerprint;
            faceResolved=true;
        }
        // A later gallery load may invalidate a purported seated expression.
        // Never keep displaying those pixels after the cache rejects them.
        var picture=t>=tapFaceEnd || tapSeated && (t>=tapLength-.16 || frames.Current!=tapPicture)
            ? seat : tapPicture ?? seat;
        return new(X,0,new Pose(MotionV4.Stand(t*1000),lookRight!=turn,0),picture,tapSeated,Gesture:true);
    }
    public void StartGrip()
    {
        InterruptForInput(lastNow);
        ClearRoom();
        ClearRestFinish();
        Corner.Clear();
        LastSitting=false;
        Unbook();
        Aim(null);
        Home.Cancel();
        CancelTouch();
        Life.MovedByHand(Walked);
        Faces.Begin(space.Plan.Automatic, lastNow-lastTouchAt is >0 and <7);
        lastTouchAt=lastNow;
        schedule();
    }

    private readonly WalkGoals goals = new(random ?? Random.Shared);
    private int planRevision;
    internal void SyncActivity(double now)
    {
        if(planRevision==space.Plan.Revision)
        {
            // The host may confirm a replacement after the target went missing.
            if(space.Plan.Mode==DayMode.Game && space.MeetingFor(this) is {} current &&
               !space.OwnsMeeting(current))space.EndGreeting(this,now);
            return;
        }
        ForgetGame();
        ForgetAttention();
        planRevision=space.Plan.Revision;
        LeavePointer(now);
        LeaveVisit(now);
        // The other pet may already have opened a new exchange on this
        // same tick. Only retire a greeting belonging to the old plan.
        if(space.MeetingFor(this) is not {} active || !space.OwnsMeeting(active))space.EndGreeting(this,now);
        Corner.Clear();
        ResetGroupRest();
        Thought.Reset();
        NewPath();
        Remaining=bout=0;
        Life.Reschedule();
    }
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
        followRate = 1;
    }
    private bool right, facing;
    private double pause, standing, since, sway, retreat, bout, expressionScale;
    public bool CanWalk => options.Walking!=Intensity.Off;
    public bool ReuseImages => !Idle && !space.Moving && (CanWalk || options.Lifestyle!=Intensity.Off);
    public bool CanClimb => options.RailLevel!=Intensity.Off;
    public bool CanJump => options.Jumping!=Intensity.Off && !QuietBoss;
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
            if(next.Lifestyle!=options.Lifestyle) { ForgetAttention(); Life.Reschedule(); }
            if(next.Lifestyle==Intensity.Off)
            {
                // Two settings events can arrive before the next walk tick.
                // Re-enabling life must not revive the interrupted sleep.
                if(options.Lifestyle!=Intensity.Off)
                {
                    ClearRestFinish();
                    WakeIndoor();
                    Thought.EndSleep();
                }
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
    internal void FaceJump(double dx)
    {
        // Keep the heading through a fall or landing. Vertical jumps do not turn.
        if (Math.Abs(dx) > .001) right = dx > 0;
    }
    private Bond encounter;
    private bool seatedGreeting;
    public int Lane => lane;
    internal void ChangeDetachedLane(int target)
    {
        if((uint)target>=MeetingSpace.MaxPets || space.At(lane)==this || Ready)
            throw new InvalidOperationException("산책 중인 캐릭터의 자리를 바꿀 수 없습니다.");
        lane=target;
    }
    public MeetingSpace Space => space;
    // Movement intensity controls a stroll's duration, never the solidity of
    // a neighbouring sprite. The legacy coordinated walk has its own pacing.
    internal bool WalkThrough => space.Plan.Automatic;
    internal bool VisibleOnPath => !InHome && !InTransit && !Occluded && !PassingBehind && PartialCover==0;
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
        ResetOutfitSight();
        EndManual();
        ManualGrounded=false;
        ForgetAttention();
        LeaveVisit(lastNow);
        ResetPointer();
        ForgetGame();
#if PET_QA || PARTNER_TESTS
        LedgeHistory=0;
#endif
        planRevision=space.Plan.Revision;
        groupScene=null;
        ClearRoom();
        ClearRestFinish();
        ResetGroupRest();
        Thought.Reset();
        Home.Reset();
        CancelTouch();
        LastSitting=seatedGreeting=false;
        EndFriendGesture(reset:true);
        lastSign=Sign.None;
        ledAt=double.NegativeInfinity;
        lastTapPicture=null;
        lastTouchAt=double.NegativeInfinity;
        Unbook();
        Life.Reset();
        Tempo.Reset();
        Corner.Clear();
        Ledge=default;
        Images.Clear();
        Ready = Idle = false;
        right = (lane & 1) != 0;
        pause = standing = bout = adjustment = retreat = 0;
        lastStep = double.NegativeInfinity;
        followRate = 1;
        InTransit = Occluded = PassingBehind = false;
        Pace=UserPace.Neutral;
        ClearLift();
        Dozing=false;
        PartialCover = 0;
        PointerDown = FinishingDrop = false;
        goals.Reset();
        stride.Reset();
        cornerTurn=-1;
        nextTopic=0;
        lastPicture=null;
        Reaction = previousReply = null;
        ResetConversation();
        ForgetDirectMemory();
        frames.Release();
    }

    // Only a face that survived layout can prompt an answer. Store the
    // elapsed time in this encounter, so a pause never counts as watching.
    private double shownAt;
    private int showingTurn=-1,shownTurn=-1;
    private bool conversationPaused;

    private void ResetConversation()
    {
        CancelTopic();
        topicTurn=null;
        showingTurn=shownTurn=-1;
        conversationPaused=false;
    }

    internal void PauseConversation(bool hidden)
    {
        conversationPaused=hidden;
        if(!hidden)return;
        CancelTopic();
        showingTurn=-1;
        listening=true;
        FriendlyMark=ThoughtFeeling.None;
    }

    internal void ConfirmGreetingFace(Frame body,double now)
    {
        if(showingTurn<0 || shownTurn==showingTurn || now!=lastNow || body.Expression is not (1 or 2 or 4 or 5 or 9) ||
           !body.Walkable || !VisibleOnPath || conversationPaused || VisibleReaction==null ||
           space.Other(this) is not {} peer || !peer.VisibleOnPath)return;
        bool hunt=showingTurn is 0 or 1 && body==frames.CurrentGreeting &&
            space.MeetingFor(this) is {Mode:DayMode.Hunt,Turns:>1,ShowSwing:false};
        if(!hunt && !space.Talking(this) &&
           !(ExchangeSmile && body==signPicture && body is {Art:0,Expression:2}))return;
        shownTurn=showingTurn;
        shownAt=now-since;
        if(hunt)MarkCue(shownTurn);
        else RememberExchange(peer,now);
    }

    private double ReplyAfter(int turn,double delay)=>space.Other(this) is {} peer && peer.shownTurn==turn
        ? peer.shownAt+delay:double.PositiveInfinity;

    // A late first drawing still has time to be read. Keep the clock of the
    // pair unchanged, and do not start a new reply after the prompt is gone.
    private bool PromptVisible(int prompt,double age,double end) =>
        age<end || shownTurn==prompt && age<shownAt+.80;
    private bool CanAnswerPrompt(int prompt,double age,double end,double delay) =>
        space.Other(this) is {} peer && peer.shownTurn==prompt && age>=peer.shownAt+delay &&
        (shownTurn==prompt+1 || peer.PromptVisible(prompt,age+.10,end));

    private double responseDelay, responseSpeed, adjustment;
    private bool shortAdjustment;
    private double lastStep = double.NegativeInfinity;
    private double followRate=1, followTime=double.NegativeInfinity;
    private bool followRight;

    // A social neighbour may be behind us. Check every body ahead on this
    // support, including the one that just stopped, but allow head-on passes.
    private double Follow(double speed,double dt,double now)
    {
        if (WalkThrough || space.Registered<2 || space.Moving) return followRate=1;
        double room=double.PositiveInfinity;
        foreach (var other in new Passage.Neighbours(this))
        {
            if (other.InTransit || other.Idle || other.InHome ||
                other.Occluded || other.PassingBehind || !other.CanWalk ||
                !Route.Aligned(other.Route)) continue;
            // An explicit destination may have changed before this frame's
            // first callback. Do not depend on which slot gets to move first.
            bool heading=other.Approach is double end && Math.Abs(end-other.X)>.0001
                ? end>other.X : other.FacingRight;
            if (heading!=right) continue;
            double ahead=right ? other.X-X : X-other.X;
            if (ahead<0 || ahead==0 && lane<other.Lane) continue;
            room=Math.Min(room,ahead-MeetingSpace.Threshold(this,other));
        }
        // Braking distance scales with speed squared. Cap even a long tick at
        // the clear space, then ease back into step when the way opens.
        double limit=room<=.0001 ? 0 : Math.Min(1,Math.Sqrt(room/(speed*.125)));
        if (dt>0 && room>0) limit=Math.Min(limit,room/(speed*dt));
        if (followRight==right && now>=followTime && now-followTime<=dt+.001)
            limit=Math.Min(limit,followRate+dt/.20);
        followTime=now;
        followRight=right;
        return followRate=limit;
    }
    public void MakeRoom(double goal)
    {
        adjustment=CanWalk && !SeatedResponse ? Route.Clamp(goal)-X : 0;
        // A tiny half-step backwards should not turn the whole character
        // away and back in two ticks. Decide once, not on the last few pixels.
        shortAdjustment=Math.Abs(adjustment)<=MotionV4.Step*.5*Route.Dpi;
    }

    internal void WaitToReply(double now)=>since=now;
    private bool FindingSpace => adjustment!=0 ||
        space.IsReacting(this) && space.Other(this) is {} partner && partner.adjustment!=0;

    public void Greet(bool faceRight, double now, int count, Bond bond)
    {
        ResetConversation();
        seatedGreeting=SeatedResponse && lastStep<now;
        facing = faceRight;
        since = now;
        retreat = 0;
        pause = standing = 0;
        encounter = bond;
        listening=false;
        var meeting=space.MeetingFor(this);
        if(space.RoundFor(this) is {} round){BeginFriendly(round);return;}
        if(meeting is { Turns:>0 } outdoors)
        {
            if(!seatedGreeting) Life.End();
            if(outdoors.Mode is DayMode.Free or DayMode.Game)
            {
                Reaction=Greeting.Smile;
                listening=true;
                return;
            }
            BeginOutside(outdoors);
            return;
        }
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
            _ when meeting?.Mode==DayMode.Free && !seatedGreeting && CanJump &&
                rng.NextDouble()<.08+.3*Life.Needs.Exploration => Greeting.Cheer,
            _ when meeting?.Mode is not (DayMode.Game or DayMode.Free) && !seatedGreeting && CanJump && Trait == Temper.Lively &&
                (count==1 || rng.NextDouble()<.23+.55*Life.Needs.Exploration) => Greeting.Cheer,
            _ when count>1 && rng.NextDouble()<.45 => Greeting.Wink,
            _ => Greeting.Smile
        };
        if(meeting is {Mode:DayMode.Free or DayMode.Game,FirstLane:>=0} brief)
        {
            bool first=brief.FirstLane==Lane;
            listening=true;
            responseDelay=first ? .5*responseDelay:.3+1.1*responseDelay;
            kind=BriefFace(kind,first,rng);
        }
        kind=Life.Hello(kind,frames,bond,seatedGreeting);
        Reaction = kind;
        frames.Request(kind,seatedGreeting);
        schedule();
    }

    public void Leave()
    {
        ResetConversation();
        EndFriendGesture();
        FriendlyMark=ThoughtFeeling.None;
        if (Reaction == null) return;
        Reaction = null;
        listening=false;
        encounter=default;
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

    private Performance React(double now,double dt,WalkTrack path)
    {
        showingTurn=-1;
        if (cornerTurn>=0) return CornerReply(now,path);
        // A greeting can begin at the end of an ordinary step. Don't spend
        // that tick twice or switch to a standing face while feet still move.
        if (FindingSpace)
        {
            if (adjustment!=0 && lastStep!=now)
            {
                double start=X,goal=Route.Clamp(X+adjustment);
                X=stride.Walk(start,goal,path.TravelScale,dt,Tempo.Fps);
                adjustment=goal-X;
                if (X!=start)
                {
                    right=shortAdjustment ? facing : X>start;
                    lastStep=now;
                    space.GreetingStep(this,now);
                }
            }
            if (lastStep==now)
                return new(X,0,new Pose(3+stride.Index,right,0),
                    Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
            return new(X,0,new Pose(0,facing,0),seatedGreeting ? frames.Seat:null,seatedGreeting);
        }
        var meeting=space.MeetingFor(this);
        if(space.RoundFor(this) is {} round)return FriendlyReply(round,now,path);
        if(meeting is { Turns:>0 } outdoors) return outdoors.Mode is DayMode.Free or DayMode.Game
            ? ExchangeReply(outdoors,now,path) : OutsideReply(outdoors,now,path);
        bool brief=meeting is {Mode:DayMode.Free or DayMode.Game,FirstLane:>=0};
        bool answers=brief && meeting?.FirstLane!=Lane;
        double onset=answers ? ReplyAfter(0,responseDelay):responseDelay;
        double elapsed=now-since-onset;
        double t = Math.Clamp(elapsed*responseSpeed, 0, 2.05);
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
            double turn=brief ? .72:.42;
            if (t > turn) look = !facing;
            dx = -direction * 22 * sway * Math.Clamp((t - turn) / .65, 0, 1);
            retreat = dx * Route.Dpi;
        }
        var image = frames.CurrentGreeting;
        if (seatedGreeting || !CanWalk || meeting?.Mode is DayMode.Game or DayMode.Video) dx=retreat=0;
        if (seatedGreeting || !CanJump || meeting?.Mode==DayMode.Game) up=0;
        if (elapsed<0 || !brief && Reaction != Greeting.Cheer && t>1.84/expressionScale ||
            Reaction == Greeting.Cheer && (!CanJump || t < .26 || t > .89)) image = null;
        if(brief)
        {
            // A late local frame still deserves a readable overlap. Never
            // extend the meeting or replay an answer after the pair parts.
            double start=shownTurn>=0 ? shownAt:onset;
            if(now-since-start>=(answers ? 1.15:1.02))image=null;
            listening=image is not {Walkable:true,Expression:>0};
            if(!listening)
            {
                showingTurn=answers ? 1:0;
                previousReply=Reaction;
            }
        }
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
        // A real tap follows ReleasePress in the same input event. If the
        // next tick arrived first, the release cancelled that interaction.
        if(!pressing)pressedDuringNap=false;
        SyncActivity(now);
        bool continuing=WatchingGame;
        WatchingGame=false;
        AboveFloor=path.AnchorY;
        if(space.Plan.StayOnFloor && !AutomaticVideo || InHome)allowLife=false;
        dt = MotionV4.Delta(dt);
        if (!Ready)
        {
            X = path.Start(this,route);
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
        if(InHome)FollowRoom();
        if(idle && !Idle)
        {
            Images.Clear();
            // The idle rest replaces the remainder of a quiet walking break.
            // Keep the destination, and let the wake-up pose time the restart.
            pause=standing=bout=0;
        }
        Idle = idle || step.Waking;
        lastNow=now;
        // The menu may hold a real bench, but never an empty patch of
        // desktop left by a hidden or relocated room.
        if(InHome && Touching && RoomLost)
        {
            LoseMenuSupport();
            Home.Cancel();
            CancelTouch();
        }
        if (DirectTouch || AwaitingLanding)
        {
            if (Idle || Occluded || space.IsHeld(this) || !space.DirectDrag ||
                directPat && (PassingBehind || PartialCover!=0 || Dozing || space.Moving)) CancelTouch();
            else if (!InTransit && tapOnLanding is double tapX)
            {
                tapOnLanding=null;
                Tap(tapX,now);
            }
            else if (DirectTouch && (InTransit || !pressing && !TapBusy(now))) CancelTouch();
        }
        // Dragging a neighbour must not pull this walker out of a seat
        // or cut a gesture short. Only continue an existing grounded pose.
        bool keepPose=WalkThrough && space.Dragging && !space.IsHeld(this) && Life.Busy && !Life.Burst;
        if ((Idle || Occluded || PassingBehind && CanWalk && !InTransit || space.Moving && !keepPose) && Life.Current.HasValue) Life.End();
        if(Home.Deferred)
        {
            if(Idle || Occluded || PassingBehind || PartialCover!=0 || space.IsHeld(this))Home.Cancel();
            else if(!InTransit)CompleteSchedule();
        }
        if (AutomaticVideo && (!VisibleOnPath || space.IsHeld(this)))LeaveVideo(now,false);
        space.Evaluate(this, now);
        goals.Observe(this,allowLife,dt,pause);
        if (DirectTouch) return Respond(now);
        if (InTransit) return new(X, 0, new Pose(0, right, 0), null);
        if (RestOnLedge(now) is {} pauseOnLedge) return pauseOnLedge;
        if(Reaction!=null && conversationPaused)
        {
            bool seated=seatedGreeting || cornerTurn>=0;
            return new(X,0,new Pose(0,facing,0),seated ? frames.Seat:null,seated);
        }
        if (Reaction!=null && space.RoundFor(this) is {Paused:true} paused)
            return FriendlyReply(paused,now,path);
        if (!QuietBoss && (!space.Plan.StayOnFloor || AutomaticVideo) && !InHome && (PassingBehind || Occluded) && CanWalk && !Idle && !Home.Reading && !space.IsHeld(this))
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
        if (Reaction != null) return React(now,dt,path);
        if (space.IsHeld(this)) return new(X, 0, new Pose(0, right, 0), null);
        if (PointerState==PointerPhase.Air && PlayPointer(path,dt,now) is {} airborne) return airborne;
        if (GroupAct(path,step,idle,dt,now) is {} arranged) return arranged;
        var nap=step.Waking ? null : NapBoundary(idle,allowLife);
        if (nap is {} napEdge && SettleBeside(napEdge,path,dt,now) is {} settling) return settling;
        if (Idle)
        {
            if (Corner.Seated && !step.Seated && frames.Seat is {} seat)
                return new(X,0,step.Pose with {Right=right},seat,Perched:true);
            return new(X, 0, step.Pose with { Right = right }, step.Extra);
        }
        if (Corner.Active) return AtCorner(path,dt,now);
        if (PlayPointer(path,dt,now) is {} pointerAction) return pointerAction;
        if (LedgeAction(path,dt,now) is {} ledgeAction) return ledgeAction;
        if (QuietBoss)return WatchBoss(path,dt,now);
        if (space.Plan is {Automatic:true,Mode:DayMode.Game} && allowLife &&
            WatchGame(path,dt,now,continuing) is {} watch)return watch;

        var peer = space.Other(this);
        bool sharing = peer is { Ready:true, Idle:false, InTransit:false, Occluded:false, CanWalk:true } &&
            (!WalkThrough || peer.VisibleOnPath) && !space.Moving && route.Aligned(peer.Route);
        double clearance = sharing ? MeetingSpace.Threshold(this,peer!) : 0;
        double offset = sharing ? peer!.X - X : 0;
        var room = CanWalk ? Passage.KeepClear(this) : null;
        // Keep moving through a pass. Prefer the next natural halt when
        // we're already close to our destination.
        bool passing=sharing && Math.Abs(offset)<clearance;
        bool yielding=passing && !WalkThrough;
        // Keep the arrival tick for the chosen seat even when a gesture
        // came due on the way. Other walking stops retain their usual timing.
        bool finishing=CanWalk && pause<=0 && (Remaining>0 || goals.Visiting) &&
            Remaining < MotionV4.Rate(SpeedPercent)*path.TravelScale*2.6;
        // The motion engine sampled Touching at the start of the tick. A
        // reply can finish inside this tick. Resume the same seat immediately.
        bool resumingSeat=SeatedResponse && Life.Current==BreakPose.Sit;
        // Keep the gesture timer running through a free pass. Pausing it
        // before its first draw also changes the random walking destination.
        if((allowLife || resumingSeat) && (!space.Moving || keepPose) && !Occluded &&
            Life.Play(this,frames,right,dt,now,!room.HasValue && !Approach.HasValue &&
                Booking==null && Rail==null && !yielding,finishing || passing) is { } pose)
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
        if (room is {} spaceNeeded && spaceNeeded.Clamp(X)!=X) pause=0;
        if (pause > 0)
        {
            double part = Math.Min(pause, dt);
            pause -= part;
            standing += part*Tempo.Scale;
            dt -= part;
            if (pause > 0) return Life.Still(X,right,standing,pause);
        }
        double Destination()=>goals.Destination(Ground.Of(route), X, right, Trait, Life.Needs.Exploration,this);
        double Reach(double end)
        {
            double stop=Passage.StopAtPeer(this,end);
            return nap is {} boundary ? boundary.Stop(stop) : stop;
        }
        double target=Destination();
        double reachable=Reach(target);
        if (reachable!=target && Math.Abs(reachable-X)<.0001 && Approach==null)
        {
            right=target<X;
            goals.Separate();
            standing=bout=0;
            pause=RestDelay;
            return new(X,0,new Pose(0,right,0),null);
        }
        target=reachable;
        if (room is {} safeRoom)
        {
            target=safeRoom.Clamp(target);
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
                        bool previous=right;
                        right = leftRoom < clearance * .8 || rightRoom >= clearance * .8 &&
                            (offset < 0 || offset == 0 && lane < peer.Lane);
                        goals.Separate();
                        // A pass through our old destination needs no rest.
                        // Continue this stride when the way ahead stays clear.
                        if (right==previous && now-lastStep<=dt+.001 && !room.HasValue)
                            target=Reach(Destination());
                    }
                    else pause = RestDelay;
                }
                // The sit has its own clock. Do not make the pet wait through
                // the ordinary standing pause again after getting up.
                else pause = returnedHome && Life.TryRestAtRefuge(this,frames,right) ? 0 : rest;
            }
            standing = 0;
            if (Math.Abs(target-X)<.0001) return new(X,0,new Pose(0,right,0),null);
        }
        right = target > X;
        // Passing may defer a gesture, but an automatic stroll keeps the
        // same stride and rest budget on both sides of another walker.
        double pace=Approach.HasValue || room.HasValue || yielding || Booking!=null || Rail!=null
            ? UserPace.Neutral : Pace;
        double budget=UserPace.Bout(options.Walking,pace);
        double rate=UserPace.StrideScale(pace,ActivityLift);
        double flow=room.HasValue ? 1 : Follow(MotionV4.Rate(SpeedPercent)*path.TravelScale*rate,dt,now);
        // Preserve the last step for a single pose interval on a brief hold.
        if (flow==0 && now-lastStep>1d/Tempo.Fps+.0001)
        {
            standing+=dt*Tempo.Scale;
            return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),null);
        }
        double before=stride.Distance;
        X = stride.Walk(X, target, path.TravelScale, rate*flow*Math.Min(dt,Math.Max(0,budget-bout)),Tempo.Fps);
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
        // In video mode a newly opened greeting can follow the last
        // walking step. Do not paint a standing pose while feet still move.
        if (Reaction != null && !(AutomaticVideo && lastStep==now)) return React(now,dt,path);
        return new(X, 0, new Pose(3 + stride.Index, right, 0),
            Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
    }
}
