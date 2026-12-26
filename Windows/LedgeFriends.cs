using System;
using System.Windows;

namespace Avatar;

// Input to the walk's existing route planner. A resize is a reason to look
// for a newly exposed place, not a dispensation to stand on the active window.
internal readonly record struct LedgeReveal(long Serial, Rect Work, Rect Before, Rect After, nint Front);

internal sealed partial class Scene
{
    private DesktopArea? lastGeometry;
    private Rect revealFrom;
    private double resizedAt;
    private long resizeSerial;
    private (double Tick,long Serial,bool Moving) revealMotion;

    // Called once for a shared environment sample, before focus is stripped
    // from the support list. No second window enumeration while resizing.
    private void ObserveFrameChange(DesktopArea? raw,double now)
    {
        var old=lastGeometry;
        lastGeometry=raw;
        if(raw is not {Target:not 0} live || old is not {} prior ||
            live.Target!=prior.Target || live.Floor!=prior.Floor || now<resizedAt ||
            live.Frame.Width<=0 || live.Frame.Height<=0)
        {
            revealFrom=default;
            return;
        }
        if(prior.Frame==live.Frame)return;
        // Follow a continuous drag from its first frame, not merely its
        // last two samples (which can be only a pixel apart).
        if(revealFrom.Width<=0 || now-resizedAt>.64)revealFrom=prior.Frame;
        resizedAt=now;
        resizeSerial++;
        Invalidate();
    }

    internal SurveyScope SurveyLedge(DesktopArea floor,bool returning)
    {
        // A newly covered ledge must not survive the speculative survey cache.
        if(returning)Invalidate();
        return Survey(floor);
    }

    internal bool RecentLedge(long serial,double now)=>
        serial==resizeSerial && revealFrom.Width>0 && now-resizedAt>=.36 && now-resizedAt<=2.1;

    internal LedgeReveal? NewLedge(double now,long consumed)
    {
        if(resizeSerial==consumed || !RecentLedge(resizeSerial,now) ||
            lastGeometry is not {} last ||
            !CanSurveyWindows || Resting || Block.BlocksTravel(last.Work))return null;
        double min=14*last.Dpi;
        if(revealFrom.Width-last.Frame.Width<min && revealFrom.Height-last.Frame.Height<min &&
            Math.Abs(revealFrom.X-last.Frame.X)<min && Math.Abs(revealFrom.Y-last.Frame.Y)<min)return null;
        // Share the native drag check across walkers for one draw only.
        // Release can precede the next desktop geometry sample.
        if(revealMotion.Tick!=now || revealMotion.Serial!=resizeSerial)
            revealMotion=(now,resizeSerial,source.IsMoving(last.Target));
        if(revealMotion.Moving)return null;
        return new(resizeSerial,last.Work,revealFrom,last.Frame,last.Target);
    }
}

internal enum LedgeBeat
{
    None, Notice, Approach, Jump, Invite, Follow, Yield, Watch, Show, Miss, Together, Cancel, Solo, Look
}

internal sealed partial class MeetingSpace
{
    private long takenReveal;
    private double nextDiscovery;
    private LedgeVisit? visit;

    // Only new automatic routes yield to an invitation. Existing bookings,
    // manual placement and the actual launch/landing checks stay independent.
    internal bool ReservesLedge(Ground part)=>visit?.Reserves(part)==true;

    internal void EndVisit(LedgeVisit current,double now)
    {
        if(visit!=current)return;
        visit=null;
        nextDiscovery=now+8;
    }
    internal void FindLedge(Walker actor,Scene scene,DesktopArea floor,double now)
    {
        bool returning=actor.RememberedLedge.Owner!=0 && !actor.Life.Busy;
        if(visit!=null || !Plan.Automatic || Plan.Mode!=DayMode.Free || Moving ||
            now<nextDiscovery || !actor.CouldNotice || scene.NewLedge(now,returning ? 0:takenReveal) is not {} reveal ||
            reveal.Work!=floor.Work)
        {
            if(returning)actor.DismissLedge();
            return;
        }
        // Only a walker finishing a busy pose can reopen a surveyed event.
        // Reconsider all ready peers together, without polling the window list.
        bool retry=reveal.Serial==takenReveal;
        takenReveal=reveal.Serial;
        nint lastTarget=0;
        uint? lastOwner=null;
        uint? Owner(nint target)
        {
            if(lastTarget!=target)
            {
                lastTarget=target;
                lastOwner=scene.WindowOwner(target);
            }
            return lastOwner;
        }
        Walker? finder=null;
        Ascent best=default;
        uint expectedOwner=0;
        double score=double.NegativeInfinity;
        using(var survey=scene.SurveyLedge(floor,retry))
        {
            if(!scene.HasWindowInventory)
            {
                foreach(var a in actors)a?.DismissLedge();
                return;
            }
            foreach(var a in actors)
            {
                if(!retry)a?.DismissLedge();
                if(a is not {CouldNotice:true} || a.Route.Platform.Work!=floor.Work)continue;
                var seen=a.RememberedLedge;
                if(retry)
                {
                    if(a.Life.Busy || !a.LedgeCue.Decide(reveal.Serial,now))continue;
                    a.RememberedLedge=default;
                    if(seen.Owner==0 || seen.Revision!=Plan.Revision || seen.Size!=a.SizePercent)continue;
                }
                var need=a.Life.Needs;
                foreach(var edge in VisibleEdges.All(scene,floor,a.LedgeBody,a.Lane,Registered==1,a.SizePercent))
                {
                    var target=edge.Area.Target;
                    if(target==reveal.Front || scene.IsActive(target) || Avoids(target) ||
                        Plan.Protects(target) || LedgeVisit.Exposed(edge,reveal) is not {} fresh)continue;
                    double dx=fresh.Clamp(a.X)-a.X;
                    if(Math.Abs(dx)>320*floor.Dpi)continue;
                    if(retry)
                    {
                        if(edge.Area!=seen.Area || !fresh.Supports(seen.X) || Owner(target)!=seen.Owner)continue;
                    }
                    else if(a.LedgeCue.Notice(reveal.Serial,now))
                    {
                        if(a.Life.Busy)
                        {
                            if(Owner(target) is uint pid && pid!=0)
                                a.RememberedLedge=(edge.Area,pid,a.X+dx,Plan.Revision,a.SizePercent);
                            else a.LedgeCue.Dismiss();
                            break;
                        }
                        a.LedgeCue.Decide(reveal.Serial,now);
                    }
                    if(!a.CanWalk || !a.CanJump || need.Fatigue>.77 || need.Curiosity<.19)break;
                    if(a.SkipsLedge(edge.Part))continue;
                    var candidate=WalkPolicy.Approach(a.X,a.FacingRight,Ground.Of(a.Route),fresh,
                        edge.Path.TravelScale,edge.Ceiling,floor.Work.Height,a.Options.HighJump,0,0,true,a,edge.Radius);
                    if(candidate is not {} step || !Passage.CanUse(a,edge.Part,step.Land,edge.Radius))continue;
                    bool looking=Math.Abs(dx)<32*floor.Dpi || a.FacingRight==(dx>0);
                    double weight=need.Exploration+(looking?.31:0)-Math.Abs(dx)/(440*floor.Dpi);
                    if(weight<=score || weight<.10)continue;
                    score=weight;
                    expectedOwner=seen.Owner;
                    finder=a;
                    best=new(edge.Area,edge.Part,step);
                }
            }
        }
        if(finder==null || Owner(best.Area.Target) is not uint owner || owner==0)return;
        if(retry && owner!=expectedOwner)return;
        foreach(var a in actors)a?.DismissLedge();
        visit=new LedgeVisit(finder,best,owner,now);
    }
}

internal sealed partial class Walker
{
    internal Rect LedgeBody { get; set; }
    internal LedgeVisit? Visit { get; set; }
    internal LedgeBeat LedgeBeat { get; private set; }
    internal bool LedgeEngaged=>Visit!=null;
    internal nint LedgeTarget=>Visit?.Target ?? 0;
    internal int LedgePeer=>Visit?.Other(this)?.Lane ?? -1;
    internal bool CanSeeInvite=>Ready && !Idle && !InTransit && !InHome && !HeadingHome &&
        !Occluded && PartialCover==0 && !PassingBehind && !Touching && !PointerDown && !FinishingDrop &&
        !AwaitingLanding && !Checking && !Dozing && !PlayingPointer && !Corner.Active &&
        !space.IsReacting(this) && Booking==null && Rail==null && Approach==null &&
        !LedgeEngaged && options.Lifestyle!=Intensity.Off && Route.Platform.Window==0 &&
        Life.Current is not (BreakPose.Nap or BreakPose.Sprawl or BreakPose.Restore);
    internal (DesktopArea Area,uint Owner,double X,int Revision,int Size) RememberedLedge;
    internal void DismissLedge()
    {
        if(RememberedLedge.Owner==0)return;
        RememberedLedge=default;
        LedgeCue.Dismiss();
    }
    internal bool CouldNotice=>CanSeeInvite &&
        LedgeBody.Width>0 && LedgeBody.Height>0;
    internal bool StillInPlay=>Ready && !Idle && !InHome && !HeadingHome && !Touching &&
        !PointerDown && !FinishingDrop && !AwaitingLanding && !Dozing && !Occluded &&
        !PassingBehind && PartialCover==0 && !space.IsReacting(this) && !Checking &&
        options.Lifestyle!=Intensity.Off && space.At(lane)==this;

#if PET_QA || PARTNER_TESTS
    internal uint LedgeHistory { get; private set; }
    private double stillUntil;
    public void PrimeLedge(double x,bool facingRight,double interest,double fatigue,double now)
    {
        if(!Ready || InTransit || Route.Platform.Window!=0 || !double.IsFinite(x))return;
        LeaveVisit(now);
        space.EndGreeting(this,now);
        NewPath();
        X=Route.Clamp(x);
        right=facingRight;
        Life.Needs.Prime(interest,fatigue);
        LedgeHistory=0;
        stillUntil=now+3.6;
    }
    internal bool ObservingStart(double now)=>now<stillUntil;
#else
    internal bool ObservingStart(double now)=>false;
#endif
    internal void SetBeat(LedgeBeat beat)
    {
        LedgeBeat=beat;
#if PET_QA || PARTNER_TESTS
        if(beat!=LedgeBeat.None)LedgeHistory|=1u<<(int)beat;
#endif
    }
    internal void LeaveVisit(double now)
    {
        Visit?.End(now,true);
#if PET_QA || PARTNER_TESTS
        stillUntil=0;
#endif
    }
    internal void FinishVisit(LedgeVisit visit,bool canceled)
    {
        if(Visit!=visit)return;
        Visit=null;
        if(canceled)SetBeat(LedgeBeat.Cancel);
        SetBeat(LedgeBeat.None);
        if(!InTransit)NewPath();
#if PET_QA || PARTNER_TESTS
        stillUntil=0;
#endif
    }

    private Performance? LedgeAction(WalkTrack path,double dt,double now)
    {
        if(Visit is not {} current)
            return ObservingStart(now) ? new(X,0,new Pose(MotionV4.Stand(now*1000),right,0),null) : null;
        if(current.WalkTo(this) is {} aim && Math.Abs(X-aim)>.001)
        {
            double prior=X;
            right=aim>prior;
            X=stride.Walk(X,Route.Clamp(aim),path.TravelScale,dt,Tempo.Fps);
            if(Math.Abs(X-prior)>.0001)lastStep=now;
            return new(X,0,new Pose(3+stride.Index,right,0),Life.WalkingFrame(stride.Index,stride.Distance,options.Lifestyle));
        }
        double t=now-current.Since;
        var face=current.LookAt(this);
        if(face!=X)right=face>X;
        else if(LedgeBeat==LedgeBeat.Watch && current.Other(this) is {} friend)right=!friend.FacingRight;
        var pose=new Pose(MotionV4.Stand(t*1000),right,0);
        // The observer sits down once. Landing, running back and leaping
        // again change the host's clock without restarting this pose.
        if(LedgeBeat==LedgeBeat.Watch && now-current.WatchingSince>.28 && frames.Seat is {Walkable:true} seat)
            return new(X,0,pose,seat,true);
        Frame? visible=null;
        if(LedgeBeat==LedgeBeat.Invite && t<.88)
        {
            // A11 is the game's alert stance. Turn toward the friend and
            // hold the landing spot until they actually answer.
            var alert=frames.Cached(11);
            if(alert.Length!=0)visible=alert[Math.Min((int)(Math.Max(0,t)*4),alert.Length-1)].Frame;
            if(visible is not {Walkable:true})visible=frames.Slots[(int)Greeting.Wink].Frame;
        }
        if(LedgeBeat is LedgeBeat.Together or LedgeBeat.Look)visible=frames.Slots[(int)Greeting.Smile].Frame;
        return new(X,0,pose,visible is { Walkable:true } ? visible : null);
    }
}

// This is an invitation, not a second physics engine. It may choose a
// destination and a partner. WalkMotion still owns take-off, fall, collision
// with actual windows, manual placement and the final ground contact.
internal sealed class LedgeVisit
{
    private readonly Walker host;
    private readonly Ascent first;
    private readonly uint owner;
    private readonly int hostSize,revision;
    private readonly double began;
    private Walker? invited,guest;
    private int guestSize;
    private Ascent next;
    private double makeRoom,checkAfter,ownerCheckAfter;
    private bool replay,descending,ended;
    internal nint Target=>first.Area.Target;
    internal bool LostTarget {get;private set;}
    internal double Since {get;private set;}
    internal double WatchingSince {get;private set;}
    internal Walker? Other(Walker a)=>a==host ? guest:host;
    internal bool Reserves(Ground part)=>part.Id==Target &&
        part.Left<=first.Part.Right && part.Right>=first.Part.Left &&
        host.LedgeBeat is not (LedgeBeat.Solo or LedgeBeat.Miss or LedgeBeat.Look or LedgeBeat.Together);

    internal static Ground? Exposed(OpenEdge edge,LedgeReveal reveal)
    {
        // Both spans are *foot centres*. Only the portion previously obscured
        // and now visible qualifies, even if the same window was partly open.
        var r=reveal.Before;
        var part=edge.Part;
        if(r.Bottom<=part.Y-edge.Body || r.Top>=part.Y+1 || edge.Area.Work!=reveal.Work)return null;
        double left=Math.Max(part.Left,r.Left-edge.Radius-1);
        double right=Math.Min(part.Right,r.Right+edge.Radius+1);
        if(right-left<32*edge.Path.TravelScale)return null;
        return part with { Left=left,Right=right };
    }

    public LedgeVisit(Walker host,Ascent plan,uint owner,double now)
    {
        this.host=host;
        first=plan;
        this.owner=owner;
        ownerCheckAfter=now+.18;
        revision=host.Space.Plan.Revision;
        hostSize=host.SizePercent;
        began=now;
        host.Visit=this;
        host.NewPath();
        Change(LedgeBeat.Notice,now);
    }

    private void Change(LedgeBeat beat,double now,LedgeBeat response=LedgeBeat.None)
    {
        Since=now;
        host.SetBeat(beat);
        if(guest!=null)guest.SetBeat(response);
    }

    internal void End(double now,bool canceled)
    {
        if(ended)return;
        ended=true;
        host.FinishVisit(this,canceled);
        guest?.FinishVisit(this,canceled);
        host.Space.EndVisit(this,now);
    }

    internal double? WalkTo(Walker a)=>a.LedgeBeat switch
    {
        LedgeBeat.Approach=>first.Launch,
        LedgeBeat.Follow=>next.Launch,
        LedgeBeat.Yield=>makeRoom,
        _=>null
    };

    internal double LookAt(Walker a)
    {
        if(a!=host)return host.X;
        if(a.LedgeBeat is LedgeBeat.Notice or LedgeBeat.Approach)return first.Landing;
        if(a.LedgeBeat==LedgeBeat.Solo)return first.Part.Right;
        return guest?.X ?? invited?.X ?? first.Launch;
    }

    private bool Qualifies(Walker a)=>a.CanSeeInvite && a.Route.Platform.Work==first.Area.Work &&
        Math.Abs(host.X-a.X)<=460*first.Area.Dpi && a.LedgeBody.Width>0;
    private Walker? Audience()
    {
        Walker? near=null;
        foreach(var p in new Passage.Neighbours(host))
            if(Qualifies(p) && (near==null || Math.Abs(host.X-p.X)<Math.Abs(host.X-near.X)))near=p;
        return near;
    }

    private Ground? Room(Scene scene,Walker a,double x)=>
        VisibleEdges.At(scene,first.Area,x,a.LedgeBody,a.Lane,a.Space.Registered==1,a.SizePercent);

    // Movement settings and desktop identity also apply while the ordinary
    // route planner is paused (preparation, flight, or both ways up disabled).
    internal bool CanContinue(Scene scene,double now,bool force=false)
    {
        if(ended)return false;
        if(!scene.HasWindowInventory || (force || now>=ownerCheckAfter) && scene.WindowOwner(Target)!=owner)
        {
            LostTarget=true;
            return false;
        }
        if(force || now>=ownerCheckAfter)ownerCheckAfter=now+.18;
        return host.CanWalk && host.CanJump && host.Options.Lifestyle!=Intensity.Off &&
            (guest==null || guest.Options.Lifestyle!=Intensity.Off &&
                (guest.LedgeBeat==LedgeBeat.Watch || guest.CanWalk && guest.CanJump));
    }

    private bool Valid(Scene scene,double now,bool force=false)
    {
        var space=host.Space;
        var plan=space.Plan;
        if(!CanContinue(scene,now,force) || now<began || now-began>13 || !host.StillInPlay ||
            host.Visit!=this || host.SizePercent!=hostSize || !plan.Automatic || revision!=plan.Revision ||
            plan.Mode!=DayMode.Free || plan.Protects(Target) || space.Moving || space.Avoids(Target) ||
            scene.Resting || scene.IsActive(Target) ||
            scene.Block.BlocksTravel(first.Area.Work))return false;
        if(guest is {} p && (p.Visit!=this || !p.StillInPlay || p.SizePercent!=guestSize ||
            p.Route.Platform.Work!=first.Area.Work ||
            p.LedgeBeat==LedgeBeat.Watch && (p.InTransit || p.Route.Platform.Window!=0) ||
            p.LedgeBeat==LedgeBeat.Together && p.Route.Platform.Window!=Target))return false;
        if(host.LedgeBeat is LedgeBeat.Together or LedgeBeat.Look && host.Route.Platform.Window!=Target)return false;
        if(!force && now<checkAfter)return true;
        checkAfter=now+.18;
        if(scene.Follow(Target)!=first.Area)return false;
        var open=Room(scene,host,first.Landing);
        if(open is not {} part || !part.Supports(first.Landing))return false;
        if(host.LedgeBeat==LedgeBeat.Yield && (!part.Supports(makeRoom) ||
            guest==null || Room(scene,guest,next.Landing) is not {} other || !Fits(guest,other)))return false;
        return true;
    }

    private bool Fits(Walker p,Ground span)=>
        span.Right-span.Left>=(host.Route.Radius+p.Route.Radius)*1.5;

    private bool PlanTogether(Scene scene,Walker p)
    {
        // There may be room to stand, but not room to land with a friend
        // present. Use the visitor's actual footprint and jump settings.
        var desk=first.Area;
        var path=WalkTrack.Place(desk,p.LedgeBody,p.Lane,out bool valid,false,p.SizePercent);
        if(!valid || p.SkipsLedge(first.Part) || Room(scene,host,host.X) is not {} upper)return false;
        double scale=path.TravelScale;
        double land=first.Landing;
        var corridor=Corridor.For(desk,path,true);
        var full=Ground.Of(corridor);
        land=full.Clamp(land);
        if(Room(scene,p,land) is not {} seat || !Fits(p,seat))return false;
        double gap=host.Route.Radius+corridor.Radius+8*desk.Dpi;
        double dir=p.X<=host.X ? 1:-1;
        double side=land+dir*gap;
        if(!upper.Supports(side))side=land-dir*gap;
        if(!upper.Supports(side) || !seat.Supports(land) || Math.Abs(side-host.X)<gap*.4)return false;
        var ground=Ground.Of(p.Route);
        double launch=ground.Clamp(Math.Clamp(p.X,land-120*scale,land+120*scale));
        bool high=ground.Y-seat.Y>100*scale;
        if(high && !p.Options.HighJump)return false;
        double limit=high ? Math.Min(520*scale,.72*desk.Work.Height):0;
        double ceiling=desk.Work.Top+path.AnchorY+30*path.Scale;
        if(JumpArc.Plan(launch,ground.Y,land,seat.Y,scale,ceiling,limit)==null)return false;
        foreach(var other in new Passage.Neighbours(host))
        {
            if(other==p)continue;
            if(other.Booking is {} booked && booked.Id==Target)return false;
            if(other.Route.Platform.Window==Target &&
                (Math.Abs(other.X-side)<other.Route.Radius+host.Route.Radius ||
                 Math.Abs(other.X-land)<other.Route.Radius+corridor.Radius))return false;
        }
        next=new(desk,seat,new(launch,land,limit,0));
        makeRoom=side;
        return true;
    }

    private void Answer(Scene scene,double now)
    {
        var p=invited;
        if(p==null || !Qualifies(p) || p.Space.At(p.Lane)!=p || now-Since>AttentionCue.Lifetime ||
            p.Life.Busy ||
            p.FacingRight!=(host.X>p.X) && Math.Abs(host.X-p.X)>80*first.Area.Dpi ||
            p.Life.Needs.Curiosity<.24)
        {
            Change(LedgeBeat.Miss,now);
            return;
        }
        bool follows=p.CanWalk && p.CanJump &&
            p.Life.Needs.Alertness>.17 && PlanTogether(scene,p);
        guest=p;
        guest.Visit=this;
        guestSize=p.SizePercent;
        guest.NewPath();
        if(follows)Change(LedgeBeat.Yield,now,LedgeBeat.Follow);
        else
        {
            WatchingSince=now;
            Change(LedgeBeat.Show,now,LedgeBeat.Watch);
        }
    }

    private Ascent? Launch(Walker a,Scene scene,Ascent trip,double now)
    {
        if(!Valid(scene,now,true) || a.Route.Platform.Window!=0 ||
            Room(scene,a,trip.Landing) is not {} open ||
            !Passage.CanUse(a,open,trip.Landing,a.Route.Radius))
        {
            End(now,true);
            return null;
        }
        a.SetBeat(LedgeBeat.Jump);
        return trip with { Part=open };
    }

    internal Ascent? Tick(Walker a,Scene scene,DesktopArea area,TransitPoint contact,
        double now,out bool descend)
    {
        descend=false;
        if(!Valid(scene,now) || area.Work!=first.Area.Work ||
            contact.Ground.Id!=0 && contact.Ground.Id!=Target)
        {
            End(now,true);
            return null;
        }
        double t=now-Since;
        switch(a.LedgeBeat)
        {
            case LedgeBeat.Notice:
                if(t>=.42)Change(LedgeBeat.Approach,now);
                break;
            case LedgeBeat.Approach:
                if(Math.Abs(a.X-first.Launch)<.1 && t>.10)return Launch(a,scene,first,now);
                break;
            case LedgeBeat.Jump:
                // Only WalkMotion reaching the requested support can turn
                // the jump into a greeting. A blocked landing never counts.
                if(contact.Ground.Id!=Target){End(now,true);break;}
                if(a==guest || replay)
                {
                    Change(LedgeBeat.Together,now,replay ? LedgeBeat.Watch:LedgeBeat.Together);
                    break;
                }
                invited=Audience();
                Change(invited==null ? LedgeBeat.Solo:LedgeBeat.Invite,now);
                break;
            case LedgeBeat.Invite:
                // NewPath would end the current pose. Wait for it to finish
                // naturally, without extending the original invitation.
                if(t>=.88 && (invited?.Life.Busy!=true || t>=AttentionCue.Lifetime))Answer(scene,now);
                break;
            case LedgeBeat.Yield:
                if(contact.Ground.Id!=Target)End(now,true);
                break;
            case LedgeBeat.Follow:
                if(Math.Abs(a.X-next.Launch)<.1 && Math.Abs(host.X-makeRoom)<.1 &&
                    host.Route.Platform.Window==Target && t>.32)
                    return Launch(a,scene,next,now);
                break;
            case LedgeBeat.Show:
                if(!descending && t>=.49)
                {
                    if(contact.Ground.Id!=Target || !Valid(scene,now,true))
                    {
                        End(now,true);
                        break;
                    }
                    // Watching from below is a complete interaction. Offer
                    // another leap only if the host still has the energy,
                    // a clear drop to the floor and room for a return.
                    if(a.Life.Needs.Alertness<=0 || !Passage.ClearBelow(a,a.X,contact.Y) ||
                        !Passage.CanUse(a,first.Part,first.Landing,a.Route.Radius) ||
                        DropPlacement.Choose(scene,area.Floor,new(a.X,contact.Y),
                            a.LedgeBody,a.Lane,false,Target,false,a.SizePercent,a).Area.Target!=0)
                    {
                        Change(LedgeBeat.Look,now,LedgeBeat.Watch);
                        break;
                    }
                    descending=descend=true;
                }
                else if(descending)
                {
                    if(contact.Ground.Id!=0){End(now,true);break;}
                    replay=true;
                    Change(LedgeBeat.Approach,now,LedgeBeat.Watch);
                }
                break;
            case LedgeBeat.Solo:
            case LedgeBeat.Miss:
                if(t>=.76)End(now,false);
                break;
            case LedgeBeat.Together:
            case LedgeBeat.Look:
                if(t>=1.15)End(now,!Valid(scene,now,true));
                break;
        }
        return null;
    }
}
