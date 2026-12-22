using System;

namespace Avatar;

internal enum BreakPose { Stand, Look, Smile, Wink, Sit, Fidget, Swing, Tap, Bounce }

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
        if(Recent(pose))return 2.5;
        ulong next=(codes<<4)|Code(pose);
        double cost=((codes>>4)&15)==Code(pose) ? .64 : 0;
        for(int length=2;length<=6;length++)
        {
            int bits=length*4;
            if((next>>(2*bits-4))==0)break;
            ulong mask=(1UL<<bits)-1;
            if((next&mask)==((next>>bits)&mask))return cost+(length<=3 ? 1.8:2.3);
        }
        return cost;
    }
}

// Per-walker short-term memory, never serialized. No access to a feed, clock,
// HWNDs or the user's input. Decide at a destination, not on each draw.
internal sealed class LocalLife(Random? seed=null)
{
    private readonly Random random=seed ?? Random.Shared;
    private int cooldown,seatCooldown,bounceCooldown;
    private double nextStop, duration, intro, tail, dueHop, blinkAt, secondBlink, beat;
    public Motivation Needs { get; }=new(seed ?? Random.Shared);
    private PoseHistory history;
    private int remaining, taps;
    private bool triedSeat,afterSwing,nearFrame,frameOnRight;
    private Slot[]? gestures;
    private Frame? landingSmile;
    private Slot[]? blink;
    private bool locked;
    private DesktopArea? observed,tapTarget;
    public bool Burst=>Current==BreakPose.Bounce;
    public bool Busy=>locked && Current.HasValue;
    public bool Due(Walker actor)
    {
        if(nextStop<=0)nextStop=Needs.StopAfter(actor.Trait,true);
        return actor.Walked>=nextStop;
    }
    public void Notice(DesktopArea? front,Walker actor)
    {
        if(Current==BreakPose.Tap && (tapTarget!=front ||
            actor.Route.Platform.Window!=0 && actor.Route.Platform.Window!=front?.Target)) End();
        observed=front;
        nearFrame=false;
        if (front is not {Target:not 0} area || area.Work!=actor.Route.Platform.Work ||
            actor.Route.Platform.Floor<area.Frame.Top ||
            actor.Route.Platform.Floor>area.Frame.Bottom+90*area.Dpi) return;
        double left=area.Frame.Left-actor.X, right=area.Frame.Right-actor.X;
        double dx=Math.Abs(left)<Math.Abs(right)?left:right;
        nearFrame=Math.Abs(dx)<=actor.Route.Radius+56*area.Dpi;
        frameOnRight=dx>0;
    }

    // Only a complete, already present sequence can replace the ordinary
    // standing fallback. No slot demand or bitmap decoding during planning.
    private static bool Usable(Slot[] slots)
    {
        for(int i=0;i<slots.Length;i++)
            if(slots[i].Frame?.Walkable!=true || i>0 &&
                slots[i].Frame!.Fingerprint==slots[i-1].Frame!.Fingerprint)return false;
        return true;
    }

    public WalkPolicy.Skip? Bounce(Walker actor,Ground floor,WalkTrack body,DesktopArea home,Scene scene)
    {
        if(!Burst || remaining==0 || actor.AtRest<dueHop) return null;
        var peer=actor.Space.Other(actor);
        double scale=body.TravelScale;
        double height=scale*(14+random.NextDouble()*(11+6*Needs.Exploration));
        double seconds=.72*Math.Sqrt(height/(65*scale));
        if(!actor.CanJump || !actor.CanWalk || actor.Space.Moving || actor.Space.Reacting ||
            actor.Approach.HasValue || actor.Booking.HasValue || actor.Rail!=null ||
            actor.Idle || actor.Occluded || scene.Block.BlocksTravel(home.Work) ||
            floor.Id!=0 || !floor.Supports(actor.X) || floor.Y!=home.Work.Bottom ||
            floor.Y-height<home.Work.Top+body.AnchorY || scene.At(new(actor.X,floor.Y-1),home)!=home.Floor ||
            peer is {Ready:true} && peer.Route.Platform.Work==home.Work &&
                Math.Abs(peer.X-actor.X)<peer.Route.Radius+actor.Route.Radius+
                    (MotionV4.Rate(peer.SpeedPercent)*seconds+32)*scale)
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
        Needs.Reset();
        distanceAtStop=0;
        previousHello=null;
        friendlyGreetings=0;
        recovering=false;
        Decisions=VisitsInRow=cooldown=seatCooldown=bounceCooldown=0;
        triedSeat=nearFrame=false;
        nextStop=0;
        lastVisit=0;
    }

    public void Arrive(nint id,bool climb=false)
    {
        if(id==0)return;
        VisitsInRow=id==lastVisit?Math.Min(4,VisitsInRow+1):1;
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
        nextStop=walked+160+random.NextDouble()*370;
    }
    public void MovedByHand(double walked)
    {
        End();
        lastVisit=0;
        VisitsInRow=0;
        recovering=false;
        distanceAtStop=walked;
        Needs.Handled();
        nextStop=walked+285+random.NextDouble()*505;
    }
    public void End()
    {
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

    public Greeting Hello(Greeting proposed,GreetingFrames faces,Bond relation)
    {
        End();
        // Only substitute an already loaded, compatible expression.
        if(relation==Bond.Friend && ++friendlyGreetings>1 && proposed==previousHello &&
            (friendlyGreetings==2 || random.NextDouble()<.47))
        {
            var alternative=proposed==Greeting.Wink?Greeting.Smile:Greeting.Wink;
            if(faces.Slots[(int)alternative].Frame?.Walkable==true) proposed=alternative;
        }
        previousHello=proposed;
        return proposed;
    }

    public double Pause(Walker actor,GreetingFrames faces,double duration,double now)
    {
        End();
        double distance=actor.Walked-distanceAtStop;
        distanceAtStop=actor.Walked;
        if(duration<.5 || actor.Space.Moving || actor.Occluded || actor.Approach.HasValue)
            return duration;
        Decisions++;
        if(cooldown>0)cooldown--;
        if(seatCooldown>0)seatCooldown--;
        if(bounceCooldown>0)bounceCooldown--;
        bool auto=actor.Options.Walking==Intensity.Auto;
        bool seatReady=faces.Seat?.Walkable==true;
        bool firstSeat=auto && seatReady && !triedSeat;
        nextStop=actor.Walked+Needs.StopAfter(actor.Trait);
        double tiredness=Needs.Fatigue, curiosity=Needs.Curiosity;
        double energy=Needs.Exploration;
        var peer=actor.Space.Other(actor);
        bool nearby=peer is { Ready:true,Idle:false,InTransit:false,Occluded:false } &&
            actor.Route.Aligned(peer.Route) &&
            Math.Abs(peer.X-actor.X)<=actor.Space.NoticeDistance(actor,peer);
        // A short ordinary pause can still happen, without turning to the peer.
        if(nearby && actor.Space.QuietEncounter(now)) return duration;
        bool friendly=nearby && actor.Space.Relationship==Bond.Friend;
        bool calm=actor.Trait==Temper.Calm;
        bool lively=actor.Trait==Temper.Lively;
        bool elevated=actor.Route.Platform.Window!=0;
        bool tired=distance>360 || recovering;
        bool edge=Math.Abs(actor.X-actor.Route.Center)>.33*(actor.Route.Right-actor.Route.Left);
        lookRight=nearby ? (peer!.X>actor.X) != (actor.Space.Relationship==Bond.Shy)
            : edge ? actor.X<actor.Route.Center : !actor.FacingRight;
        bool longPause=auto && cooldown==0 && random.NextDouble()<(calm?.27:lively?.09:.17)+.21*tiredness;
        double best=double.NegativeInfinity;
        BreakPose chosen=BreakPose.Stand;
        Frame? selected=null;
        void Offer(BreakPose kind,double score,Frame? image=null)
        {
            if(kind is (BreakPose.Sit or BreakPose.Smile or BreakPose.Wink) && image?.Walkable!=true) return;
            // Jitter only once per eligible choice. Long sequences and repeated
            // hops have independent refractory periods.
            if(!nearby)
            {
                // Gumbel-max sampling: one draw per available option, never per tick.
                score-=history.Penalty(kind);
                score-=.80*Math.Log(-Math.Log(Math.Max(1e-12,random.NextDouble())));
            }
            else score-=history.Recent(kind)?1.35:0;
            if(score<=best)return;
            best=score;
            chosen=kind;
            selected=image;
        }
        Offer(BreakPose.Stand,1.38+.62*tiredness);
        Offer(BreakPose.Look,nearby ? 3.6 : (edge?2.65:1.67)+curiosity);
        if(!nearby || friendly)
        {
            Offer(BreakPose.Smile,friendly?4:lively?3:1.7,faces.Slots[(int)Greeting.Smile].Frame);
            if(friendly || lively)
                Offer(BreakPose.Wink,friendly?3.7:2.15,faces.Slots[(int)Greeting.Wink].Frame);
        }
        if(!nearby && seatCooldown==0 && (duration>=1.1 || auto))
            Offer(BreakPose.Sit,1.24+2.65*tiredness+(tired?.59:0)+(calm?.55:0)+
                (elevated?.42:0)+(firstSeat?.39:0)+Needs.SeatUrge,faces.Seat);
        if(auto && !nearby)
        {
            Offer(BreakPose.Fidget,1.92+.32*energy);
            if(cooldown==0 && !tired && Usable(faces.Cached(13)))
                Offer(BreakPose.Swing,(lively?2.35:1.98)+.72*energy);
            if(cooldown==0 && (elevated ? edge && observed?.Target==actor.Route.Platform.Window : nearFrame))
                Offer(BreakPose.Tap,2.36+1.96*curiosity-.52*tiredness);
            if(!elevated && !edge && !nearFrame && !tired && bounceCooldown==0 &&
                actor.CanWalk && actor.Options.Jumping is Intensity.Auto or Intensity.High &&
                Usable(faces.Cached(6)))
                Offer(BreakPose.Bounce,(lively?2.69:calm?1.20:2.07)+1.44*energy-.65*tiredness);
        }
        recovering=false;
        history.Record(chosen);
        Current=chosen;
        picture=selected;
        intro=.2+.38*random.NextDouble();
        tail=.22+.25*random.NextDouble();
        this.duration=duration;
        if(auto)
        {
            this.duration*=.74+.48*random.NextDouble()+.3*tiredness;
            if(chosen==BreakPose.Sit)
            {
                triedSeat=true;
                seatCooldown=(calm?1:2)+random.Next(3);
                locked=true;
                this.duration=2.65+2.6*tiredness+(tired?.65:0)+random.NextDouble()*(calm?4.5:3.15);
                blinkAt=1.2+random.NextDouble()*2.7;
                secondBlink=blinkAt+2.25+3.1*random.NextDouble();
                blink=faces.Expressions;
                afterSwing=!nearby && Usable(faces.Cached(13)) && random.NextDouble()<(lively?.46:.22);
                if(afterSwing){gestures=faces.Cached(13);tail+=.88;}
            }
            else if(chosen==BreakPose.Bounce)
            {
                remaining=random.NextDouble()<(lively?.37:calm?.045:.16)+.25*energy?3:2;
                dueHop=.20+.13*random.NextDouble();
                bounceCooldown=5+random.Next(4);
                locked=true;
                this.duration=2.4+random.NextDouble()*1.4;
                landingSmile=faces.Slots[(int)Greeting.Smile].Frame;
            }
            else if(chosen is BreakPose.Tap or BreakPose.Swing)
            {
                if(chosen==BreakPose.Tap)tapTarget=observed;
                var sequence=faces.Cached(chosen==BreakPose.Tap?24:13);
                gestures=Usable(sequence)?sequence:null;
                taps=chosen==BreakPose.Tap && random.NextDouble()<.31+.41*curiosity?2:1;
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
        }
        return this.duration;
    }

    private Performance Gesture(double x,bool right,double time,Pose pose)
    {
        if(time<0 || time>=.54)return new(x,0,pose with {Right=right},null);
        if(gestures==null)return new(x,0,new Pose(time<.16?1:time<.37?2:1,right,0),null);
        var f=gestures[Math.Min(gestures.Length-1,(int)(time*gestures.Length/.54))].Frame;
        return new(x,0,pose with {Right=right},f,false,true);
    }

    public Performance Still(double x,bool right,double elapsed,double remaining)
    {
        var pose=new Pose(MotionV4.Stand(elapsed*1000),right,0);
        if(!Current.HasValue || elapsed<.12 || remaining<.14) return new(x,0,pose,null);
        double t=elapsed-intro;
        if(Current==BreakPose.Sit)
        {
            if(t<0)return new(x,0,pose with {Right=lookRight},null);
            if(remaining<tail)
                return afterSwing?Gesture(x,lookRight,tail-remaining-.18,pose):new(x,0,pose,null);
            var seat=picture;
            double phase=t-(t>=secondBlink?secondBlink:blinkAt);
            if(phase>=0 && phase<.3 && blink!=null && blink[0].Frame!=null && blink[1].Frame!=null && blink[2].Frame!=null)
                seat=blink[Math.Min(2,(int)(phase*10))].Frame;
            return new(x,0,pose,seat,true);
        }
        if(Current is BreakPose.Swing or BreakPose.Tap)
            return Gesture(x,lookRight,taps==2 && t>beat?t-beat:t,pose);
        if(Current==BreakPose.Bounce)
            return new(x,0,pose,this.remaining==0 && elapsed>dueHop && remaining>.3?landingSmile:null);
        if(Current==BreakPose.Fidget && t>=0 && t<.84)
            return new(x,0,new Pose(t<.16 || t>.60?1:2,t>.37?lookRight:right,0),null);
        bool look=Current is BreakPose.Look or BreakPose.Smile or BreakPose.Wink;
        var show=elapsed<=(Current==BreakPose.Wink?.62:1.22);
        return new(x,0,pose with {Right=look?lookRight:right},show?picture:null);
    }
}
