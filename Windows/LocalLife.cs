using System;

namespace Avatar;

internal enum BreakPose { Stand, Look, Smile, Wink, Sit, Fidget, Swing, Tap, Bounce, Sprawl, Restore, Inspect, Nap }

// Nonzero four-bit codes, newest at the right. Test for two adjacent
// copies of a short phrase ending with a proposed pose. This is a soft cost,
// never a veto on resting or on the only pose the artwork can supply.
internal struct PoseHistory
{
    private ulong codes;
    private static ulong Code(BreakPose pose) => (ulong)pose+1;
    public readonly bool Recent(BreakPose pose) => (codes & 15)==Code(pose);
    public void Record(BreakPose pose) => codes=(codes<<4)|Code(pose);
    public readonly double Penalty(BreakPose pose)
    {
        if(Recent(pose))return 4.8;
        ulong next=(codes<<4)|Code(pose);
        double cost=((codes>>4)&15)==Code(pose) ? .98 : 0;
        for(int length=2;length<=6;length++)
        {
            int bits=length*4;
            if((next>>(2*bits-4))==0)break;
            ulong mask=(1UL<<bits)-1;
            if((next&mask)==((next>>bits)&mask))return cost+(length<=3 ? 3.4:3.95);
        }
        return cost;
    }
}

// Per-walker short-term memory, never serialized. No access to a feed, clock,
// HWNDs or the user's input. Draw a new delay only between behaviors.
internal sealed partial class LocalLife(Random? seed=null)
{
    private readonly Random random=seed ?? Random.Shared;
    private int cooldown,seatCooldown,bounceCooldown;
    private double wait=-1, duration, intro, tail, dueHop, blinkAt, secondBlink, beat, faceSpan;
    public Motivation Needs { get; }=new(seed ?? Random.Shared);
    private PoseHistory history;
    private int remaining, taps;
    private bool triedSeat,afterSwing,nearFrame,frameOnRight;
    private Slot[]? gestures;
    private Frame? landingSmile;
    private Slot[]? blink;
    private bool atRefuge;
    private Slot? refugeSmile;
    private bool locked;
    private DesktopArea? observed,tapTarget;
    public bool Burst=>Current==BreakPose.Bounce;
    public bool Busy=>locked && Current.HasValue;
    public double Elapsed { get; private set; }

    public void Reschedule()
    {
        End();
        wait=-1;
    }

    // Only filter the next voluntary long rest. Leave active poses,
    // the ordinary walk and the short gesture choices untouched.
    private static bool KeepDoorClear(Walker actor)
    {
        if(!RestRow.HasPorch(actor) || !actor.CanSettle || !actor.PlacedForRest ||
            actor.Space.At(actor.Lane)!=actor || actor.Space.IsHeld(actor))return false;
        var route=actor.Route;
        var house=HomeRoom.Bounds(actor.Space.Plan,route.FloorArea);
        if(house.IsEmpty || house.Bottom<route.Platform.Floor-.5 ||
            actor.X+route.Radius<=house.Left || actor.X-route.Radius>=house.Right)return false;
        Span<int> order=stackalloc int[MeetingSpace.MaxPets];
        return new RestRow(actor,order,true,includeCornerWalkers:true).BesideHouse;
    }

    // Only the walker that actually reached its chosen refuge enters here.
    // Keep the usual Sit clock, without rolling a second action or fetching art.
    public bool TryRestAtRefuge(Walker actor,GreetingFrames faces,bool right)
    {
        var level=actor.Options.Lifestyle;
        if(Current.HasValue || level==Intensity.Off || !actor.CanWalk ||
            faces.Seat is not {Walkable:true} seat || KeepDoorClear(actor))return false;
        Current=BreakPose.Sit;
        atRefuge=locked=triedSeat=true;
        history.Record(BreakPose.Sit);
        seatCooldown=Math.Max(seatCooldown,2);
        distanceAtStop=actor.Walked;
        recovering=false;
        // Leave room for walking even if a normal gesture was due on arrival.
        wait=Math.Max(wait,1.6);
        picture=seat;
        blink=faces.Expressions;
        lookRight=actor.X==actor.Route.Center ? right : actor.X<actor.Route.Center;
        animation=actor.Tempo.Scale;
        intro=.55+.25*random.NextDouble();
        tail=.28;
        double ease=actor.Trait switch {Temper.Lively=>0,Temper.Calm=>1.15,_=>.6};
        duration=intro+3.4+ease+1.45*(1-actor.Pace)+.10*(5-Activity.Index(level))+.6*random.NextDouble();
        if(random.NextDouble()<(actor.Space.Plan.Automatic?.10:.32) &&
            faces.SeatedSlot(Greeting.Smile) is {Frame:{Walkable:true,Art:7,Expression:2}} smile)
        {
            refugeSmile=smile;
            replyLength=.74;
        }
        blinkAt=.85+.4*random.NextDouble();
        secondBlink=blinkAt+2.2+random.NextDouble();
        if(secondBlink+.5>duration-intro-tail-replyLength)secondBlink=double.PositiveInfinity;
        return true;
    }

    // This clock does not borrow the length of a walking rest. A gesture may
    // occupy a rest, interrupt a walk, or start while walking is disabled.
    public Performance? Play(Walker actor,GreetingFrames faces,bool right,double dt,double now,bool canStart,bool finishing)
    {
        var level=actor.Options.Lifestyle;
        if(level==Intensity.Off)return null;
        if(Current.HasValue)
        {
            Elapsed+=dt;
            if(Elapsed<duration)return Still(actor.X,right,Elapsed,duration-Elapsed);
            Finish(actor,faces);
            End();
            return null;
        }
        if(!canStart || dt<=0)return null;
        // Sample the longer rhythm only when planning a new pause. A
        // short response may bring it forward, never truncate a live clip.
        double Delay(bool first)
        {
            double usual=Needs.LifeDelay(level,actor.Trait,first);
            if(level!=Intensity.Auto || actor.Space.Plan is not {Automatic:true, Mode:DayMode.Free})
                return usual;
            // Keep the early first response. Shortening every subsequent pause
            // interval during steady input leaves less time to actually walk.
            if(!first && actor.CanWalk && actor.Pace>UserPace.Neutral)return usual;
            return usual*(1.25-.5*actor.Pace);
        }
        if(wait<0)wait=Delay(true);
        wait=Math.Max(0,wait-dt*(1+2*actor.ActivityLift));
        if(wait>0 || finishing)return null;
        wait=Delay(false);
        Pause(actor,faces,1.6,now);
        PrepareMore?.Invoke();
        return Current.HasValue ? Still(actor.X,right,0,duration) : null;
    }

    public void Notice(DesktopArea? front,Walker actor)
    {
        if(tapTarget.HasValue && (tapTarget!=front ||
            actor.Route.Platform.Window!=0 && actor.Route.Platform.Window!=front?.Target)) End();
        if(front is {Target:not 0} && front!=observed)changed=true;
        observed=front;
        nearFrame=front is {Target:not 0} area && NearEdge(area,actor);
        if(tapTarget.HasValue && actor.Space.Plan.Automatic && (!nearFrame ||
            Current==BreakPose.Tap && !CanReach(actor,tapTarget.Value,gestures)))End();
    }

    private bool NearEdge(DesktopArea area,Walker actor)
    {
        var platform=actor.Route.Platform;
        if(area.Work!=platform.Work || platform.Floor<area.Frame.Top ||
            platform.Floor>area.Frame.Bottom+90*area.Dpi)return false;
        double left=area.Frame.Left-actor.X, right=area.Frame.Right-actor.X;
        double dx=Math.Abs(left)<Math.Abs(right)?left:right;
        frameOnRight=dx>0;
        double range=actor.Route.Radius+56*area.Dpi;
        if(!actor.Space.Plan.Automatic)return Math.Abs(dx)<=range;
        // A large walker can reach further than the ordinary glance distance.
        return Math.Abs(dx)<=Math.Max(range,1.7*actor.Route.Radius) &&
            area.Frame.Width>0 && area.Frame.Height>0 && (left>=0 || right<=0) &&
            actor.VisibleOnPath && !actor.Space.Avoids(area.Target);
    }

    // The sheet faces left with the foot at (150,200). Measure in source
    // pixels so a small walker cannot tap from a large walker's distance.
    // Accessories and weapons can extend beyond the hand, so cap the reach.
    private static bool CanReach(Walker actor,DesktopArea area,Slot[]? clip)
    {
        var route=actor.Route;
        if(clip==null || !Usable(clip) || route.Platform.Window!=0 ||
            route.Platform.Floor!=area.Work.Bottom || actor.Space.Plan.StayOnFloor ||
            actor.LedgeBody.Width<=0 || actor.LedgeBody.Height<=0)return false;
        double scale=WalkTrack.Place(route.FloorArea,actor.LedgeBody,actor.Lane,out _,
            actor.Space.Registered==1,actor.SizePercent).Scale;
        int id=clip[0].Motion.Id;
        double gap=Math.Max(area.Frame.Left-actor.X,actor.X-area.Frame.Right)/scale;
        double height=(route.Platform.Floor-area.Frame.Top)/scale;
        double hand=id==12 ? 10:23;
        if(height<hand || id==12 && height>=23 ||
            route.Platform.Floor-area.Frame.Bottom>scale*hand)return false;
        double reach=0;
        foreach(var slot in clip)reach=Math.Max(reach,150-slot.Frame!.Bounds.X);
        reach=Math.Min(reach,id==25 ? 53:48);
        return reach>0 && gap>=.68*reach && gap<=reach;
    }

    private Slot[]? WindowTap(Walker actor,GreetingFrames faces)
    {
        if(!nearFrame || observed is not {} area || !NearEdge(area,actor))return null;
        if(CanReach(actor,area,faces.Cached(24)))return faces.Cached(24);
        if(CanReach(actor,area,faces.Cached(25)))return faces.Cached(25);
        return Usable(faces.Cached(4)) && CanReach(actor,area,faces.Cached(12)) ? faces.Cached(12):null;
    }

    // Only a complete, already present sequence can replace the ordinary
    // standing fallback. No slot demand or bitmap decoding during planning.
    private static bool Usable(Slot[] slots) => Viable(slots,out var missing) && missing==null;

    // A clip that is still loading can be completed. A known missing frame,
    // wrong pose or repeated fallback cannot be fixed by reading its siblings.
    private static bool Viable(Slot[] slots,out Slot? missing)
    {
        missing=null;
        for(int i=0;i<slots.Length;i++) {
            var slot=slots[i];
            if(slot.Pending){missing??=slot;continue;}
            if(slot.Frame is not {Walkable:true} f || f.Art!=slot.Motion.Id ||
                i>0 && f.Fingerprint==slots[i-1].Frame?.Fingerprint && !(f.VerifiedBody && slots[i-1].Frame?.VerifiedBody==true))return false;
        }
        return slots.Length>0;
    }

    private static bool HopBlocked(Walker actor,DesktopArea home,double seconds,double scale)
    {
        foreach(var peer in new Passage.Neighbours(actor))
            if(peer.Route.Platform.Work==home.Work && Math.Abs(peer.X-actor.X)<peer.Route.Radius+actor.Route.Radius+
                    (MotionV4.Rate(peer.SpeedPercent)*seconds+32)*scale)
                return true;
        return false;
    }

    public WalkPolicy.Skip? Bounce(Walker actor,Ground floor,WalkTrack body,DesktopArea home,Scene scene)
    {
        if(!Burst || remaining==0 || actor.AtRest<dueHop) return null;
        double scale=body.TravelScale;
        double height=scale*(14+random.NextDouble()*(11+6*Needs.Exploration));
        double seconds=MotionV4.FlightSeconds(height,scale);
        if(!actor.CanJump || !actor.CanWalk || actor.Space.Moving || actor.Space.IsReacting(actor) ||
            actor.Approach.HasValue || actor.Booking.HasValue || actor.Rail!=null ||
            actor.Idle || actor.Occluded || scene.Block.BlocksTravel(home.Work) ||
            floor.Id!=0 || !floor.Supports(actor.X) || floor.Y!=home.Work.Bottom ||
            floor.Y-height<home.Work.Top+body.AnchorY || scene.At(new(actor.X,floor.Y-1),home)!=home.Floor ||
            HopBlocked(actor,home,seconds,scale))
        {
            End();
            return null;
        }
        remaining--;
        dueHop=actor.AtRest+.16+.24*random.NextDouble();
        return new(actor.X,height,seconds);
    }

    private Frame? picture;
    private bool lookRight;
    private double distanceAtStop;
    private Greeting? previousHello;
    private int friendlyGreetings;
    private bool recovering;
    public BreakPose? Current { get; private set; }
    public int Decisions { get; private set; }
    public int VisitsInRow { get; private set; }
    private nint lastVisit;

    public void Reset()
    {
        End();
        history=default;
        ResetScenes();
        Needs.Reset();
        distanceAtStop=0;
        previousHello=null;
        friendlyGreetings=0;
        recovering=false;
        Decisions=VisitsInRow=cooldown=seatCooldown=bounceCooldown=0;
        triedSeat=nearFrame=false;
        wait=-1;
        lastVisit=0;
    }

    public void Arrive(nint id,bool climb=false,bool sameWindow=true)
    {
        if(id==0)return;
        VisitsInRow=sameWindow && id==lastVisit?Math.Min(4,VisitsInRow+1):1;
        lastVisit=id;
        Needs.Arrived(VisitsInRow,climb);
        recovering=true;
    }
    public void Interrupted(double walked)
    {
        // The approach distance was spent getting onto the rail. Never arrive
        // at the recovery surface with an overdue voluntary rest.
        End();
        distanceAtStop=walked;
        wait=Math.Max(wait,1.6+random.NextDouble()*3.7);
    }
    public void MovedByHand(double walked)
    {
        End();
        lastVisit=0;
        VisitsInRow=0;
        recovering=false;
        distanceAtStop=walked;
        Needs.Handled();
        wait=Math.Max(wait,2.8+random.NextDouble()*5);
    }
    public void End()
    {
        Elapsed=0;
        if(Current==BreakPose.Nap)EndNap();
        else Release(ref detail);
        lead?.ReleaseImage();
        reply?.ReleaseImage();
        sittingReply?.Faces.ReleaseSeatedFace();
        sittingReply=null;
        refugeSmile?.Frame?.ReleaseImage();
        refugeSmile=null;
        atRefuge=false;
        lead=reply=null;
        leadEnd=replyLength=0;
        turnBack=false;
        picture?.ReleaseImage();
        picture=null;
        landingSmile?.ReleaseImage();
        landingSmile=null;
        if(gestures!=null)foreach(var slot in gestures)slot.Frame?.ReleaseImage();
        gestures=null;
        if(blink!=null)for(int i=0;i<3;i++)blink[i].Frame?.ReleaseImage();
        blink=null;
        tapTarget=null;
        remaining=0;
        afterSwing=locked=false;
        Current=null;
    }

    public Greeting Hello(Greeting proposed,GreetingFrames faces,Bond relation,bool seated=false)
    {
        if(!seated) End();
        // Only substitute an already loaded, compatible expression.
        if(relation==Bond.Friend && ++friendlyGreetings>1 && proposed==previousHello &&
            (friendlyGreetings==2 || random.NextDouble()<.47))
        {
            var alternative=proposed==Greeting.Wink?Greeting.Smile:Greeting.Wink;
            var candidate=seated ? faces.SeatedSlot(alternative):faces.Slots[(int)alternative];
            if(candidate?.Frame?.Walkable==true) proposed=alternative;
        }
        previousHello=proposed;
        return proposed;
    }

    private static Walker? Nearby(Walker actor)
    {
        if(!actor.CanWalk) return null;
        Walker? closest=null;
        double best=double.PositiveInfinity;
        foreach(var peer in new Passage.Neighbours(actor))
        {
            if(peer.Idle || peer.InTransit || peer.Occluded || actor.WalkThrough && !peer.VisibleOnPath ||
                !actor.Route.Aligned(peer.Route) || actor.Space.IsReacting(peer)) continue;
            double gap=Math.Abs(actor.X-peer.X);
            if(gap>=best || gap>actor.Space.NoticeDistance(actor,peer)) continue;
            best=gap;
            closest=peer;
        }
        return closest;
    }

    private static bool HasAttack(GreetingFrames faces)
    {
        for(int id=12;id<=32;id++)if(Usable(faces.Cached(id)))return true;
        return false;
    }

    public double Pause(Walker actor,GreetingFrames faces,double duration,double now)
    {
        End();
        double distance=actor.Walked-distanceAtStop;
        distanceAtStop=actor.Walked;
        if(actor.Options.Lifestyle==Intensity.Off || actor.Space.Moving || actor.Occluded || actor.Approach.HasValue)
            return duration;
        Decisions++;
        if(cooldown>0)cooldown--;
        if(dreamCooldown>0)dreamCooldown--;
        if(seatCooldown>0)seatCooldown--;
        if(bounceCooldown>0)bounceCooldown--;
        bool seatReady=faces.Seat?.Walkable==true;
        bool firstSeat=seatReady && !triedSeat;
        double tiredness=Needs.Fatigue, curiosity=Needs.Curiosity;
        double energy=Needs.Exploration;
        var peer=Nearby(actor);
        bool nearby=peer!=null;
        // A short ordinary pause can still happen, without turning to the peer.
        if(peer!=null && actor.Space.QuietEncounter(actor,peer,now)) return duration;
        var relation=peer!=null ? actor.Space.RelationFor(actor,peer) : (Bond?)null;
        bool friendly=relation==Bond.Friend;
        bool automatic=actor.Space.Plan.Automatic;
        bool calm=!automatic && actor.Trait==Temper.Calm;
        bool lively=!automatic && actor.Trait==Temper.Lively;
        bool elevated=actor.Route.Platform.Window!=0;
        bool tired=distance>360 || recovering;
        bool interest=changed || completed is BreakPose.Look or BreakPose.Inspect;
        bool rested=completed is BreakPose.Sprawl or BreakPose.Sit or BreakPose.Nap;
        bool edge=Math.Abs(actor.X-actor.Route.Center)>.33*(actor.Route.Right-actor.Route.Left);
        lookRight=nearby ? (peer!.X>actor.X) != (relation==Bond.Shy)
            : edge ? actor.X<actor.Route.Center : !actor.FacingRight;
        bool longPause=cooldown==0 && random.NextDouble()<(calm?.27:lively?.09:.17)+.21*tiredness;
        bool atEdge=!automatic && elevated ? edge && observed?.Target==actor.Route.Platform.Window : nearFrame;
        Slot[]? windowTap=null;
        bool? porch=null;
        double best=double.NegativeInfinity;
        BreakPose chosen=BreakPose.Stand;
        Frame? selected=null;
        void Offer(BreakPose kind,double score,Frame? image=null)
        {
            if(kind is (BreakPose.Sit or BreakPose.Smile or BreakPose.Wink) && image?.Walkable!=true) return;
            // Jitter only once per eligible choice. Long sequences and repeated
            // hops have independent refractory periods.
            if(!nearby || automatic)
            {
                if(actor.Options.Lifestyle==Intensity.Auto && actor.Space.Plan is {Automatic:true, Mode:DayMode.Free})
                {
                    double activity=actor.Pace-UserPace.Neutral;
                    if(kind is BreakPose.Fidget or BreakPose.Swing or BreakPose.Bounce or BreakPose.Tap)
                        score+=activity*(1-tiredness);
                    else if(kind is BreakPose.Sit or BreakPose.Sprawl or BreakPose.Nap)
                        score-=activity*(1-tiredness);
                }
                // Gumbel-max sampling: one draw per available option, never per tick.
                score-=history.Penalty(kind);
                score-=.80*Math.Log(-Math.Log(Math.Max(1e-12,random.NextDouble())));
            }
            else score-=history.Recent(kind)?1.35:0;
            if(score<=best)return;
            if(kind is (BreakPose.Sit or BreakPose.Sprawl or BreakPose.Nap) &&
                (porch??=KeepDoorClear(actor)))return;
            best=score;
            chosen=kind;
            selected=image;
        }
        Offer(BreakPose.Stand,1.38+.62*tiredness);
        Offer(BreakPose.Look,nearby ? 3.6 : (edge?2.65:1.67)+curiosity);
        if(!nearby || friendly)
        {
            Offer(BreakPose.Smile,friendly?4:lively?2.18:automatic?.38+.38*energy:1.7,faces.Slots[(int)Greeting.Smile].Frame);
            if(friendly || lively || automatic)
                Offer(BreakPose.Wink,friendly?3.7:lively?2.15:-.22+.64*energy,faces.Slots[(int)Greeting.Wink].Frame);
        }
        if(!nearby && seatCooldown==0)
            Offer(BreakPose.Sit,1.24+2.65*tiredness+(tired?.59:0)+(calm?.55:0)+
                (elevated?.42:0)+(firstSeat?.39:0)+Needs.SeatUrge,faces.Seat);
        if(!nearby)
        {
            Offer(BreakPose.Fidget,1.92+.32*energy);
            if((!automatic || atEdge) && Usable(faces.Cached(11)))
                Offer(BreakPose.Inspect,1.15+1.35*curiosity+(atEdge?.71:0)+(changed?.96:0));
            if((!automatic || tired || rested || tiredness>.45) && Usable(faces.Cached(automatic?11:10)))
                Offer(BreakPose.Restore,1.02+.84*tiredness+(rested?1.76:0)+(recovering?1.03:0));
            if(!edge && !rested && Usable(faces.Cached(4))) {
                Offer(BreakPose.Sprawl,.58+2.24*tiredness+(tired?.49:0));
                if(dreamCooldown==0 && (tiredness>.27 || tired || calm) &&
                    SleepFaces.CanNap(faces.Rest) &&
                    DreamBubble.Fits(faces.Cached(4)[0].Frame!) && HasDream(faces))
                    Offer(BreakPose.Nap,1.46+2.31*tiredness+(calm?.45:0));
            }
            if(!automatic && cooldown==0 && !tired && HasAttack(faces))
                Offer(BreakPose.Swing,(lively?2.35:1.98)+.72*energy);
            if(cooldown==0 && atEdge && (!automatic || (windowTap=WindowTap(actor,faces))!=null))
                Offer(BreakPose.Tap,2.36+1.96*curiosity+(interest?.95:0)-.52*tiredness);
            if(!elevated && !edge && !nearFrame && !tired && bounceCooldown==0 &&
                actor.CanWalk && actor.Options.Jumping is Intensity.Auto or Intensity.Brisk or Intensity.High &&
                Usable(faces.Cached(6)))
                Offer(BreakPose.Bounce,(lively?2.69:calm?1.20:2.07)+1.44*energy-.65*tiredness);
        }
        recovering=false;
        history.Record(chosen);
        Current=chosen;
        picture=selected;
        intro=.2+.38*random.NextDouble();
        tail=.22+.25*random.NextDouble();
        this.duration=Math.Max(1.6,duration*(.8+.5*random.NextDouble()+.3*tiredness));
        if(chosen==BreakPose.Sit)
        {
            triedSeat=true;
            seatCooldown=(calm?1:2)+random.Next(3);
            locked=true;
            this.duration=2.65+2.6*tiredness+(tired?.65:0)+random.NextDouble()*(calm?4.5:3.15);
            blinkAt=1.2+random.NextDouble()*2.7;
            secondBlink=blinkAt+2.25+3.1*random.NextDouble();
            blink=faces.Expressions;
            afterSwing=!automatic && !nearby && HasAttack(faces) && random.NextDouble()<(lively?.46:.22);
            if(afterSwing){gestures=Pick(faces,12,32);tail+=1.05;}
        }
        else if(chosen==BreakPose.Bounce)
        {
            remaining=random.NextDouble()<(lively?.37:calm?.045:.16)+.25*energy?3:2;
            dueHop=.20+.13*random.NextDouble();
            bounceCooldown=5+random.Next(4);
            locked=true;
            this.duration=2.4+random.NextDouble()*1.4;
            if(!automatic)landingSmile=faces.Slots[(int)Greeting.Smile].Frame;
        }
        else if(chosen is BreakPose.Tap or BreakPose.Swing)
        {
            if(chosen==BreakPose.Tap)tapTarget=observed;
            gestures=automatic ? windowTap : chosen==BreakPose.Tap ?
                (random.NextDouble()<.21 && Usable(faces.Cached(12)) ? faces.Cached(12) : Pick(faces,24,29))
                : Pick(faces,12,32);
            taps=chosen==BreakPose.Tap && (!automatic || gestures![0].Motion.Id==25) &&
                random.NextDouble()<.31+.41*curiosity?2:1;
            beat=.60+.31*random.NextDouble();
            if(nearFrame && chosen==BreakPose.Tap)lookRight=frameOnRight;
            locked=true;
            this.duration=intro+tail+beat*(taps-1)+.75+.56*random.NextDouble();
            cooldown=2+random.Next(3);
        }
        else if(longPause)
        {
            locked=true;
            this.duration=3+random.NextDouble()*(calm?5.5:3.5);
            cooldown=3+random.Next(3);
        }
        else if(nearby)this.duration+=.28;
        if(!nearby)Sequence(chosen,faces,lively,atEdge,actor,now);
        FitClip(chosen,actor.Tempo.Scale);
        if(chosen is BreakPose.Smile or BreakPose.Wink)
            faceSpan=automatic ? .84+.52*random.NextDouble() : (chosen==BreakPose.Wink?.50:1.10)/animation;
        return this.duration;
    }

    private Performance Gesture(double x,bool right,double time,Pose pose)
    {
        if(time<0 || time>=span)return new(x,0,pose with {Right=right},null);
        if(gestures==null)return new(x,0,new Pose(time<.16?1:time<.37?2:1,right,0),null);
        var f=gestures[Math.Min(gestures.Length-1,(int)(time*gestures.Length/span))].Frame;
        return new(x,0,pose with {Right=right},f,false,true);
    }

    public Performance Still(double x,bool right,double elapsed,double remaining)
    {
        var pose=new Pose(MotionV4.Stand(elapsed*(Current.HasValue?animation:1)*1000),right,0);
        if(!Current.HasValue || elapsed<.12) return new(x,0,pose,null);
        double t=elapsed-intro;
        if(Current==BreakPose.Sit)
        {
            if(atRefuge)
            {
                // Briefly glance back if already facing the open side.
                if(elapsed<intro*.5 && right==lookRight)return new(x,0,pose with {Right=!right},null);
                pose=pose with {Right=lookRight};
                if(remaining>=.14 && remaining<replyLength && refugeSmile?.Frame is {} cached)
                    return new(x,0,pose,cached,true,true);
            }
            if(t<0)return new(x,0,pose with {Right=lookRight},null);
            // Only an explicit swing stands up. Hold the seat through the
            // lead-out, the expression itself and its neutral recovery.
            if(afterSwing && remaining<tail)return Gesture(x,lookRight,tail-remaining-.18,pose);
            if(remaining>=.14 && remaining<replyLength && sittingReply is {} reaction)
                return new(x,0,pose with {Right=turnBack?right:lookRight},
                    reaction.Faces.SeatedFace(reaction.Mood) ?? picture,true,true);
            if(remaining<replyLength+tail)return new(x,0,pose,picture,true);
            var seat=picture;
            double phase=t-(t>=secondBlink?secondBlink:blinkAt);
            double blinkFrame=phase*MotionTempo.BlinkRate(animation);
            if(blinkFrame>=0 && blinkFrame<3 && blink!=null && blink[0].Frame!=null && blink[1].Frame!=null && blink[2].Frame!=null)
                seat=blink[(int)blinkFrame].Frame;
            return new(x,0,pose,seat,true);
        }
        if(remaining<.14) return new(x,0,pose,null);
        if(reply!=null && remaining<replyLength)
            return new(x,0,pose with {Right=turnBack?right:lookRight},reply,false,true);
        remaining-=replyLength;
        if(lead!=null && elapsed<leadEnd)return new(x,0,pose with {Right=lookRight},lead,false,true);
        if(Detail(x,pose,t,remaining) is {} part)return part;
        if(Current is BreakPose.Swing or BreakPose.Tap)
            return Gesture(x,lookRight,taps==2 && t>beat?t-beat:t,pose);
        if(Current==BreakPose.Bounce)
            return new(x,0,pose,this.remaining==0 && elapsed>dueHop && remaining>.3?landingSmile:null);
        if(Current==BreakPose.Fidget && t>=0) {
            double f=t*Math.Max(animation,.84/Math.Max(.1,duration-intro-replyLength-.14));
            if(f<.84)return new(x,0,new Pose(f<.16 || f>.60?1:2,f>.37?lookRight:right,0),null);
        }
        bool look=Current is BreakPose.Look or BreakPose.Smile or BreakPose.Wink;
        if(Current==BreakPose.Look && turnBack && t>turnAt)look=false;
        var show=elapsed-.12<=faceSpan;
        return new(x,0,pose with {Right=look?lookRight:right},show?picture:null);
    }
}
