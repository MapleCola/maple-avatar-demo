using System;
using System.Windows;

namespace Avatar;

// A single invitation belongs to the whole group. Only the current sample
// and this stop's anchor live in memory. No paths, clicks or window IDs.
internal sealed partial class MeetingSpace
{
    private Walker? visitor;
    private Point? cursor;
    private Point stop;
    private double pointerTick=double.NegativeInfinity,stillSince,quietUntil,checkAgain;
    private const double PointerPoll=.10;
    private bool answered;
    internal bool SurveyedPointer { get; private set; }
    private long pointerEvent;

    internal void ReleasePointer(Walker actor,double now)
    {
        if(visitor!=actor)return;
        visitor=null;
        quietUntil=now+1.3;
    }

    // A small adjustment belongs to the current visit, even if it raised
    // the target enough to turn a reach into a series of jumps.
    internal void RecordPointerStop(Point p,double now,bool accepted)
    {
        if(!accepted)
        {
            pointerEvent++;
            checkAgain=now;
            foreach(var actor in actors)actor?.PointerCue.Forget();
        }
        stop=p;
        stillSince=now;
        answered=accepted;
    }

    internal Point? WatchPointer(Scene scene,double now)
    {
        if(now==pointerTick)return cursor;
        double dt=now-pointerTick,rapidThrough=pointerTick+.12;
        pointerTick=now;
        SurveyedPointer=false;
        var prior=cursor;
        cursor=Plan.Automatic && Plan.Mode==DayMode.Free && !Moving ? scene.OpenPointer(now) : null;
        if(cursor is not {} p || prior is not {} before || dt<=0 || dt>.30)
        {
            if(dt<=0 || dt>.30 || visitor?.PointerState!=Walker.PointerPhase.Air)
                visitor?.EndPointer(now);
            if(prior.HasValue || cursor.HasValue)RecordPointerStop(cursor.GetValueOrDefault(),now,false);
            return cursor;
        }
        double dx=p.X-before.X,dy=p.Y-before.Y,travel=dx*dx+dy*dy;
        double x=p.X-stop.X,y=p.Y-stop.Y;
        // Slow motion can be just one pixel per sample. Use cumulative
        // displacement to distinguish it from a tiny stationary tremor.
        if(x*x+y*y>(answered ? 28*28:4*4))
            RecordPointerStop(p,now,false);
        if(visitor!=null || answered)return p;

        bool rapid=now<=rapidThrough && travel>Math.Max(16*16,850*850*dt*dt);
        if(!rapid && (now-stillSince<.42 || now<checkAgain))return p;
        checkAgain=now+PointerPoll;
        SurveyedPointer=true;
        // First give every observer this same event, including those in a
        // greeting or gesture. No lane has claimed the shared response yet.
        Span<double> distances=stackalloc double[MaxPets];
        foreach(var candidate in actors)
        {
            if(candidate==null)continue;
            distances[candidate.Lane]=candidate.NoticePointer(scene,p,before,rapid,dt,now,pointerEvent);
        }

        bool? yieldVisit=null;
        Walker? best=null;
        double bestScore=double.NegativeInfinity;
        foreach(var candidate in actors)
        {
            if(candidate==null || !double.IsFinite(distances[candidate.Lane]))continue;
            if(!candidate.ConsideringPointer(pointerEvent,now))continue;
            // Do not skip a release in the last fraction of a polling
            // interval. This does not extend the two-second decision window.
            if(candidate.PointerCue.Pending(pointerEvent,now))
                checkAgain=Math.Min(checkAgain,candidate.PointerCue.NoticedAt+AttentionCue.Lifetime-PointerPoll);
            // Share one work-context decision across this stop's candidates.
            // Waiting for input to subside never refreshes their memories.
            if(!rapid && (yieldVisit ??= WorkContext.YieldPointer(scene,p,now,stillSince)))
            {
                candidate.DeferPointer();
                continue;
            }
            if(now<quietUntil)continue;
            double score=candidate.PointerScore(distances[candidate.Lane],rapid,now);
            if(score>bestScore){best=candidate;bestScore=score;}
        }
        if(best!=null || rapid)
        {
            // The pass exists for just this pair of samples. A subsequent
            // stationary invitation gets a separate identity.
            foreach(var actor in actors)actor?.DismissPointerCue();
            if(best!=null)
            {
                visitor=best;
                RecordPointerStop(p,now,true);
                best.BeginPointer(p,rapid,now);
            }
            else pointerEvent++;
        }
        return p;
    }
}

internal sealed partial class Walker
{
    internal enum PointerPhase { None, Look, Flinch, Notice, Approach, Reach, Gather, Air, Finish }
    internal PointerPhase PointerState {get;private set;}
    internal bool PlayingPointer=>PointerState!=PointerPhase.None;
    // The drawing following the final arc belongs to the landing, even
    // when a lowered or vanished pointer changes the state on this tick.
    internal bool PointerJumping=>landedNow || PointerState is PointerPhase.Gather or PointerPhase.Air;
    private Point interest;
    private bool freeDuringCooldown;
    private double observedAt=double.NegativeInfinity;
    private double pointerUnit,availableAt=double.NegativeInfinity,playedAt=double.NegativeInfinity;
    private double phaseTime,approachX,handOffset,steadyX,reachAfter,riseLimit;
    private int reach,attempts,landed,rhythm;
    private bool answerReach;
    private bool lookingRight,leaving,landedNow;
    private Frame? jumpFrame,gatherFrame,ending;
    private int lastEnding=-1;
    private double endingTime;

    internal void ResetPointer()
    {
        EndPointer(lastNow);
        PointerCue.Forget();
        observedAt=availableAt=playedAt=double.NegativeInfinity;
        attempts=0;
        landedNow=false;
        lastEnding=-1;
    }

    // Waiting for work to finish is subject to the ordinary attention
    // deadline, even when a previous visit also imposes a cooldown.
    internal void DeferPointer() => freeDuringCooldown=false;

    internal void DismissPointerCue()
    {
        PointerCue.Dismiss();
        freeDuringCooldown=false;
    }

    internal void EndPointer(double now)
    {
        DismissPointerCue();
        if(!PlayingPointer)return;
        PointerState=PointerPhase.None;
        interest=default;
        jumpFrame=gatherFrame=ending=null;
        approachX=steadyX=handOffset=0;
        space.ReleasePointer(this,now);
    }

    private void LeavePointer(double now)
    {
        if(PointerState!=PointerPhase.Air){EndPointer(now);return;}
        leaving=true;
        interest=default;
    }

    private bool CanSeePointer => Ready && !Idle && !Dozing && Life.Current!=BreakPose.Nap &&
        !Occluded && !PassingBehind && PartialCover==0 && !InHome && !PointerDown && !Touching &&
        !AwaitingLanding && !FinishingDrop && !space.Moving && !space.IsHeld(this) &&
        !space.Avoids(Route.Platform.Window);

    private bool AvailableForPointer => CanSeePointer && !InTransit && !HeadingHome && !GroupSeated &&
        !Corner.Active && !LedgeEngaged && !space.IsReacting(this) && Rail==null && Booking==null &&
        !Approach.HasValue && !Life.Busy && Life.Current is null or BreakPose.Look or BreakPose.Stand;

    private bool SameDisplay(Point point)
    {
        var work=Route.Platform.Work;
        return point.X>=work.Left && point.X<work.Right && point.Y>=work.Top && point.Y<work.Bottom;
    }

    private bool ClearTo(Scene scene,double target,double rise)
    {
        var floor=Route.Platform.Floor;
        var envelope=new Rect(Math.Min(target,X)-Route.Radius,floor-AboveFloor-rise,
            Math.Abs(target-X)+2*Route.Radius,AboveFloor+rise);
        // Friends can pass in different drawing layers on the same floor.
        return !scene.PointerBlocked(envelope);
    }

    internal double NoticePointer(Scene scene,Point p,Point before,bool rapid,double dt,double now,long id)
    {
        // A lost or expired observation cannot be armed by this same stop.
        if(PointerCue.Id==id && !ConsideringPointer(id,now))return double.PositiveInfinity;
        double distance=PointerDistance(scene,p,before,rapid,dt,now);
        if(!double.IsFinite(distance))
        {
            DismissPointerCue();
            return distance;
        }
        // A new stop observed during the five-second visit cooldown is
        // still eligible once that interval ends. This exception is only
        // for uninterrupted free observation, never a postponed activity.
        if(PointerCue.Notice(id,now))freeDuringCooldown=!rapid && now-playedAt<5;
        return distance;
    }

    internal bool ConsideringPointer(long id,double now)
    {
        if(freeDuringCooldown && (!AvailableForPointer || now-availableAt>.25))freeDuringCooldown=false;
        return PointerCue.Pending(id,now) || freeDuringCooldown;
    }

    private double PointerDistance(Scene scene,Point p,Point before,bool rapid,double dt,double now)
    {
        const double no=double.PositiveInfinity;
        if(now-observedAt>.25 || options.Lifestyle==Intensity.Off ||
            !CanSeePointer || !SameDisplay(p) || scene.IsActive(Route.Platform.Window))return no;
        double u=pointerUnit;
        double dx=(p.X-X)/u,above=(Route.Platform.Floor-p.Y)/u;
        if(rapid)
        {
            // Detect a fast pass between consecutive samples, not a jump
            // between displays or an apparent leap after sleep.
            if(!SameDisplay(before))return no;
            double vx=(p.X-before.X)/u,vy=(p.Y-before.Y)/u,dist=vx*vx+vy*vy;
            if(dist>420*420 || dist<Math.Max(14*14,750*750*dt*dt))return no;
            double t=Math.Clamp((dx*vx+(66-above)*vy)/dist,0,1);
            double x=dx-t*vx,y=66-above-t*vy;
            if(x*x+y*y>53*53 || !ClearTo(scene,X,0) || scene.PointerBlocked(new Rect(Math.Min(p.X,before.X),Math.Min(p.Y,before.Y),
                Math.Abs(p.X-before.X)+1,Math.Abs(p.Y-before.Y)+1)))return no;
            return x*x+y*y;
        }
        if(above<0 || above>226 || Math.Abs(dx)>220 || p.X<Route.Left || p.X>Route.Right ||
           !ClearTo(scene,X,0))return no;
        return Math.Abs(dx)+.34*Math.Abs(above-68);
    }

    internal double PointerScore(double distance,bool rapid,double now)
    {
        if(now-availableAt>.25 || now-playedAt<5 || !AvailableForPointer)return double.NegativeInfinity;
        if(rapid)return -distance;
        double freedom=Life.Current==null && CanWalk ? 1:0;
        return 85*freedom-distance+26*Life.Needs.Alertness-Math.Max(0,20-(now-playedAt))*5;
    }

    internal void BeginPointer(Point point,bool fast,double now)
    {
        playedAt=now;
        interest=point;
        lookingRight=point.X>X;
        leaving=false;
        handOffset=Math.Clamp(X-point.X,-35*pointerUnit,35*pointerUnit);
        steadyX=approachX=Route.Clamp(point.X+handOffset);
        reachAfter=now;
        riseLimit=Math.Min(MotionV4.JumpHeight*pointerUnit,Math.Max(0,Route.Platform.Floor-Route.Platform.Work.Top-AboveFloor-2));
        bool watch=!CanWalk || Life.Current!=null || Life.Needs.Fatigue>.84 ||
            Math.Abs(approachX-point.X)>51*pointerUnit;
        StartBeat(fast ? PointerPhase.Flinch:watch ? PointerPhase.Look:PointerPhase.Notice);
    }

    internal bool ObservePointer(Scene scene,DesktopArea area,double now,bool clear)
    {
        landedNow=false;
        bool surfaceClear=clear && (PointerState==PointerPhase.Air || space.Plan.Automatic && space.Plan.Mode==DayMode.Free) &&
            area.Work==Route.Platform.Work && !scene.IsActive(Route.Platform.Window);
        bool ready=surfaceClear && AvailableForPointer;
        observedAt=area.Work==Route.Platform.Work ? now:double.NegativeInfinity;
        pointerUnit=Math.Max(.1,area.Dpi*area.DisplayScale*SizePercent/100);
        // All lanes bid using the last completed frame's clear surface.
        // A gesture ending together must not privilege the first draw call.
        var sample=space.WatchPointer(scene,now);
        availableAt=surfaceClear ? now:double.NegativeInfinity;
        if(!PlayingPointer)
        {
            // Group elections run at 10 Hz. Between them, a single covered
            // frame still invalidates this walker's pending observation.
            if(!space.SurveyedPointer && sample is {} pendingPoint && PointerCue.Id!=0 && ConsideringPointer(PointerCue.Id,now) &&
                !double.IsFinite(PointerDistance(scene,pendingPoint,pendingPoint,false,0,now)))
                DismissPointerCue();
            return false;
        }
        double bodyRise=PointerState==PointerPhase.Air ? riseLimit:0;
        if(!ready || !ClearTo(scene,X,bodyRise))
        {
            EndPointer(now);
            return false;
        }
        if(leaving || now-playedAt>9 || options.Lifestyle==Intensity.Off ||
            !CanWalk && PointerState is not (PointerPhase.Flinch or PointerPhase.Look) ||
            !CanJump && PointerJumping || sample is not {} p || !SameDisplay(p))
        {
            // On an unchanged, unprotected surface finish just this arc.
            LeavePointer(now);
            return PlayingPointer;
        }
        if(PointerState==PointerPhase.Flinch || PointerState==PointerPhase.Look)return true;
        double height=(Route.Platform.Floor-p.Y)/pointerUnit;
        // Test cumulative drift from the original stop. Re-aim the walk
        // without allowing a slowly moving pointer to lead us indefinitely.
        bool moved=Math.Abs(p.X-interest.X)>34*pointerUnit || height is <0 or >235 ||
            p.X<Route.Left || p.X>Route.Right;
        double target=Route.Clamp(p.X+handOffset);
        double targetRise=height>96 && CanJump ? riseLimit:0;
        // At the destination the current body's clearance can already
        // contain the entire reach. Never reuse it across different ticks.
        if(moved || (target!=X || targetRise>bodyRise) && !ClearTo(scene,target,targetRise))
        {
            if(moved)space.RecordPointerStop(p,now,false);
            if(!moved && PointerState==PointerPhase.Notice)StartBeat(PointerPhase.Look);
            else LeavePointer(now);
            return PlayingPointer;
        }
        interest=new Point(interest.X,p.Y);
        // A hand moving towards us can cross the reach distance before
        // it stops. Give it a moment to settle, ignoring tiny tremors.
        if(Math.Abs(target-steadyX)>2*pointerUnit)
        {
            steadyX=target;
            reachAfter=now+.26;
        }
        if(approachX!=X || now<reachAfter)approachX=target;
        space.RecordPointerStop(p,now,true);
        return true;
    }

    private void StartBeat(PointerPhase phase)
    {
        PointerState=phase;
        phaseTime=0;
    }

    // Only already decoded local art may participate. Never schedule a slot
    // or substitute another face if that exact jump is not yet available.
    private Frame? PointerArt(int id,int index=0) =>
        frames.Cached(id)[index] is {Duplicate:null,Frame:{Walkable:true,Expression:0} picture}
            && picture.Art==id ? picture:null;
    private Frame? PointerFace(Greeting expression) =>
        frames.Slots[(int)expression].Frame is {Walkable:true,Art:0} face ? face:null;
    private void ReachPointer()
    {
        if(Math.Abs(approachX-X)>.001){StartBeat(PointerPhase.Approach);return;}
        // React once to a reachable pointer. A pause is a valid response;
        // a second lean is an interested follow-up, never a skill cast.
        var rng=random??Random.Shared;
        double curiosity=Life.Needs.Exploration;
        bool inspect=Life.Needs.Fatigue<.72 && rng.NextDouble()<.53+.37*curiosity;
        bool repeat=inspect && rng.NextDouble()<(reach==1?.10:.17+.33*curiosity);
        reach=inspect ? repeat ? 1:0 : 2;
        answerReach=inspect && rng.NextDouble()<(repeat?.43:.20);
        StartBeat(PointerPhase.Reach);
    }
    private void TryJumpSeries()
    {
        landed=0;
        var rng=random??Random.Shared;
        double energy=1-Life.Needs.Fatigue;
        double bonus=attempts==3 ? -.16 : attempts==2 ? .13 : 0;
        attempts=rng.NextDouble()<.25+.33*energy+bonus ? 3:2;
        rhythm=rng.Next(3); // gather, hesitate before the last try, or tire
        jumpFrame=PointerArt(6);
        gatherFrame=PointerArt(11,1);
        StartBeat(PointerPhase.Gather);
    }

    // A missed reach can end quietly, with a smile, a wink or briefly
    // flustered. Only that last response reflects how many times we tried.
    // Resolve the exact cached picture once, after the last landing.
    private void FinishPointerJumps()
    {
        var rng=random??Random.Shared;
        double roll=rng.NextDouble();
        int next=roll<.49+.24*Life.Needs.Fatigue ? 0 :
            roll<.79 ? 1 : roll<.90 && Life.Needs.Curiosity>.42 ? 2 : 3;
        if(next!=0 && next==lastEnding && rng.NextDouble()<.76)next=0;
        lastEnding=next;
        ending=next switch {
            1=>PointerFace(Greeting.Smile),
            2=>PointerFace(Greeting.Wink),
            3=>PointerFace(attempts==3 ? Greeting.Glare:Greeting.Flustered),
            _=>null
        };
        endingTime=.86+.53*rng.NextDouble();
        StartBeat(PointerPhase.Finish);
    }

    internal Performance? PlayPointer(WalkTrack path,double dt,double now)
    {
        if(!PlayingPointer)return null;
        if(!AvailableForPointer || availableAt!=now)
        {
            EndPointer(now);
            return null;
        }
        phaseTime+=dt;
        double t=phaseTime,u=pointerUnit;
        bool high=Route.Platform.Floor-interest.Y>96*u;
        var pose=new Pose(MotionV4.Stand(t*1000),lookingRight,0);
        Performance Show(Frame? frame=null,double rise=0,double dx=0) =>
            new(Route.Clamp(X+dx*u),rise,pose,frame,Gesture:true);
        switch(PointerState)
        {
            case PointerPhase.Look:
            case PointerPhase.Flinch:
                bool quick=PointerState==PointerPhase.Flinch;
                if(t>=(quick?.88:.72))break;
                double away=quick && CanWalk && t<.38 ? Math.Sin(t*Math.PI/.38)*(lookingRight?-7:7):0;
                return Show(quick ? PointerFace(Greeting.Flustered):null,dx:away);
            case PointerPhase.Notice:
                if(t>=.27)StartBeat(PointerPhase.Approach);
                return Show();
            case PointerPhase.Approach:
                if(Math.Abs(approachX-X)>.001)
                {
                    right=approachX>X;
                    double prior=stride.Distance;
                    X=stride.Walk(X,approachX,path.TravelScale,dt,Tempo.Fps);
                    if(stride.Distance>prior)lastStep=now;
                    return new(X,0,new Pose(3+stride.Index,right,0),null,Gesture:true);
                }
                if(now<reachAfter)return Show();
                if(high && CanJump && riseLimit>=12*u)TryJumpSeries();
                else if(high)StartBeat(PointerPhase.Look);
                else ReachPointer();
                return Show();
            case PointerPhase.Gather:
                if(!high){ReachPointer();return Show();}
                if(!CanJump)break;
                double delay=landed==0 ? .22:rhythm==1 && landed+1==attempts ? .51:.21+.045*landed;
                if(t>=delay)StartBeat(PointerPhase.Air);
                return Show(gatherFrame);
            case PointerPhase.Air:
                double apex=riseLimit*(rhythm==2 ? 1-.15*landed : .71+.29*landed/(attempts-1));
                // A lower arc lands sooner under the same acceleration.
                double duration=MotionV4.FlightSeconds(apex,u);
                if(t<duration)
                    return Show(jumpFrame,-MotionV4.Arc(0,0,apex,t/duration));
                Life.Needs.Hop();
                landed++;
                landedNow=true;
                if(leaving){EndPointer(now);return Show();}
                if(!high)ReachPointer();
                else if(landed<attempts)StartBeat(PointerPhase.Gather);
                else FinishPointerJumps();
                return Show();
            case PointerPhase.Finish:
                if(t>=endingTime)break;
                return Show(ending);
            case PointerPhase.Reach:
                if(high && t<.28 && CanJump && riseLimit>=12*u)
                {
                    TryJumpSeries();
                    return Show();
                }
                if(Route.Platform.Floor-interest.Y<14*u && frames.Seat is {} seat)
                {
                    if(t>=1.36)break;
                    return new(X,0,pose,seat,Perched:true,Gesture:true);
                }
                if(reach==2)
                {
                    if(t>=.76)break;
                    return Show();
                }
                int taps=reach==1 ? 2:1;
                double beat=taps==2 ? .46:.66;
                if(t<beat*taps)
                {
                    double phase=t%beat/beat;
                    double lean=Math.Sin(phase*Math.PI)*(lookingRight?1:-1);
                    return Show(PointerArt(11,(int)(phase*3)),dx:lean*5);
                }
                if(t<beat*taps+(answerReach?.94:.23))
                    return Show(answerReach ? PointerFace(Greeting.Smile):null);
                break;
        }
        EndPointer(now);
        return null;
    }
}
