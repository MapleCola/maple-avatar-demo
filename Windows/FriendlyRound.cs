using System;
using System.Windows;

namespace Avatar;

internal enum FriendlyAnswer { Waiting, Later, Watch, Chat, Play, Interrupted }

// One encounter, one clock. A hand choice is private until the reveal.
// Nothing about a result, a previous partner or a skin survives the greeting.
internal sealed class FriendlyRound(int inviter,int guest,bool occupied,bool first)
{
    internal const double AnswerAt=1.0, TogetherAt=1.9, RevealAt=3.1, ResultAt=4.5;
    internal int Inviter=>inviter;
    internal int Guest=>guest;
    internal FriendlyAnswer Answer {get;private set;}
    internal double Duration=>Answer switch {
        FriendlyAnswer.Play=>ResultAt+1.55,
        FriendlyAnswer.Chat=>TogetherAt+2.25,
        FriendlyAnswer.Watch=>TogetherAt+.95,
        FriendlyAnswer.Later=>3.05,
        FriendlyAnswer.Interrupted=>0,
        _=>TogetherAt+.42
    };

    private ThoughtFeeling offered,returned;
    private double handTick=double.NaN, firstShown=double.NaN;
    private int seen;
    private double? coveredAt;
    private double inviterX, guestX;
    internal bool Paused=>coveredAt.HasValue;
    internal double PauseTime {get;private set;}
#if PET_QA
    internal int Choices=>(int)offered*100+(int)returned;
#endif
    private Rect inviterHand,guestHand;
    private int blockedHands;
    private Greeting opener=Greeting.Flustered,reply=Greeting.Wink;

    private static bool Shares(Rect x,Rect y)=>Rect.Intersect(x,y) is {Width:>0,Height:>0};

    // The held sprite is topmost. The native hosts paint in different
    // orders, so compare its visible bounds with this tick's signs only.
    private double dragTick=double.NaN;
    private Rect draggedInk;
    private int handLayouts;
    internal void CheckDragInk(int lane,double now,Rect ink)
    {
        if(lane==inviter){inviterHand=ink; handLayouts|=1;}
        else if(lane==guest){guestHand=ink; handLayouts|=2;}
        else {dragTick=now; draggedInk=ink;}
        if(handTick==now && dragTick==now && !Scored &&
           ((handLayouts&1)!=0 && Shares(draggedInk,inviterHand) ||
            (handLayouts&2)!=0 && Shares(draggedInk,guestHand)))
            Answer=FriendlyAnswer.Interrupted;
    }

    internal bool Crosses(FriendlyRound accepted)
    {
        return Shares(inviterHand,accepted.inviterHand) || Shares(inviterHand,accepted.guestHand) ||
               Shares(guestHand,accepted.inviterHand) || Shares(guestHand,accepted.guestHand);
    }
    internal Greeting ChatFace(bool opening)=>opening ? opener:reply;
    private double clearTick=double.NaN;
    internal bool HandSpaceBlocked=>blockedHands!=0;
    internal bool HeadroomLost(double now)=>BeforeReveal && (HandSpaceBlocked || now==clearTick);
    internal void ObserveHeadroom(int lane,double now,Rect hand,bool blocked)
    {
        if(Answer==FriendlyAnswer.Waiting)
        {
            if(lane==inviter)inviterHand=hand;
            else guestHand=hand;
        }
        int bit=1<<lane;
        if(blocked)
        {
            blockedHands|=bit;
            // Layout follows movement. Mark the exact last private tick
            // even if the next callback arrives after the original reveal.
            if(BeforeReveal)coveredAt??=now;
        }
        else if(BeforeReveal && (blockedHands&bit)!=0)
        {
            blockedHands&=~bit;
            // Resume both walkers together on the next tick, never midway
            // through the first unobstructed pair of layouts.
            if(blockedHands==0)clearTick=now;
        }
    }
    // Decide at the first frame of a reply, even if the optional portrait
    // is absent. A slow response must never switch faces during a turn.
    private bool? challenge, tears;
    internal Frame? ReactionArt(RestFrames rest,int code,Random rng)
    {
        var image=rest.ReactionFace(code);
        ref bool? use=ref (code==7 ? ref challenge : ref tears);
        use??=image!=null && rng.NextDouble()<.42;
        return use==true ? image:null;
    }
    internal bool Scored {get;private set;}
    internal Walker? Spectator;
    internal double LookUntil;

    internal void AnswerOffer(Walker other,Random rng,bool reserved=false)
    {
        if(Answer!=FriendlyAnswer.Waiting || other.Lane!=guest)return;
        var needs=other.Life.Needs;
        double fatigue=needs.Fatigue, interest=needs.Curiosity;
        // A glance is a complete response too. A tired or absorbed guest
        // need not abandon a rest just because a friend wants to play.
        double later=.065+.32*fatigue+(first?.075:0)+(occupied?.38:0);
        double watch=.09+.21*(1-interest)+(occupied?.14:0);
        double roll=rng.NextDouble();
        if(fatigue>=.8 || roll<later) Answer=FriendlyAnswer.Later;
        else if(roll<later+watch) Answer=FriendlyAnswer.Watch;
        else if(occupied || fatigue>.58 || HandSpaceBlocked || reserved || !DeviceEmoji.HandsReady ||
                rng.NextDouble()>=.40+.28*needs.Exploration)
        {
            Answer=FriendlyAnswer.Chat;
            // Reuse willingness from the answer. A hesitant exchange can
            // stay small, an eager one can end in surprise and a wink.
            double willingness=(roll-later-watch)/(1-later-watch);
            if(willingness<.38)(opener,reply)=(Greeting.Smile,Greeting.Wink);
            else if(willingness<.7)(opener,reply)=(Greeting.Wink,Greeting.Flustered);
        }
        else
        {
            if(other.Space.At(inviter) is {} host)(inviterX,guestX)=(host.X,other.X);
            Answer=FriendlyAnswer.Play;
            offered=DeviceEmoji.Rock+rng.Next(3);
            returned=DeviceEmoji.Rock+rng.Next(3);
        }
    }

    internal bool BeforeReveal=>Answer==FriendlyAnswer.Play && double.IsNaN(handTick);

    // Only a private choice can wait. The whole encounter gets at most
    // one wind-up of cover, even if a window flickers across the pair.
    internal bool KeepPlay(Walker a,Walker b,double now,ref double began,bool covered)
    {
        if(!BeforeReveal ||
           (coveredAt??now)-began>=RevealAt || !DeviceEmoji.HandsReady ||
           !a.FacingPartner(b) || !b.FacingPartner(a) ||
           (a.Lane==inviter ? a.X:b.X)!=inviterX || (a.Lane==guest ? a.X:b.X)!=guestX)return false;
        double gap=now-(coveredAt??now);
        if(gap<0 || PauseTime+gap>RevealAt-TogetherAt+1e-9)return false;
        if(covered)coveredAt??=now;
        else
        {
            coveredAt=null;
            PauseTime+=gap;
            began+=gap;
            a.WaitToReply(began);
            b.WaitToReply(began);
        }
        return true;
    }

    private bool RevealLost(double now) => !DeviceEmoji.HandsReady ||
        !double.IsNaN(handTick) && now!=handTick && (seen!=3 || now<handTick || now-handTick>.35+1e-9);

    // Native confirmation can follow all walkers' poses. Keep a wind-up
    // glance steady, but only start a new one after a complete earlier reveal.
    internal bool CanWatch(double now,double elapsed) =>
        !Paused && elapsed>=TogetherAt && elapsed<=ResultAt+.35 &&
        (elapsed<RevealAt || Scored || !RevealLost(now) && (Spectator!=null || firstShown<now));

    // Both hosts drive the pair with the very same timestamp. Never join
    // one visible sign from an old tick to a different, later sign. A lost
    // frame during the reveal ends the game without a victory expression.
    internal void Advance(double now,double elapsed)
    {
        if(Paused || Answer!=FriendlyAnswer.Play || Scored || elapsed<RevealAt || now==handTick)return;
        if(RevealLost(now))
        {
            Answer=FriendlyAnswer.Interrupted;
            return;
        }
        if(elapsed>=ResultAt)
        {
            Scored=seen==3 && handTick-firstShown>=.30-1e-9;
            if(!Scored)Answer=FriendlyAnswer.Interrupted;
            return;
        }
        handTick=now;
        seen=handLayouts=0;
    }

    internal ThoughtFeeling Sign(int lane,double now) =>
        Answer==FriendlyAnswer.Play && !Scored && now==handTick ?
            lane==inviter ? offered : lane==guest ? returned : ThoughtFeeling.None : ThoughtFeeling.None;

    internal void Confirm(int lane,double now,ThoughtFeeling sign)
    {
        if(!DeviceEmoji.IsHand(sign) || Sign(lane,now)!=sign)return;
        seen|=lane==inviter ? 1:2;
        if(seen==3 && double.IsNaN(firstShown))firstShown=now;
    }

    internal bool BothConfirmed(double now) =>
        Answer==FriendlyAnswer.Play && handTick==now && seen==3 && !Scored;

    internal int? Result(int lane)
    {
        if(!Scored || lane!=inviter && lane!=guest)return null;
        if(offered==returned)return 0;
        return ((offered-returned+3)%3==1)==(lane==inviter) ? 1:-1;
    }
}

internal sealed partial class MeetingSpace
{
    internal void CheckHeldInk(Walker held,double now,Rect ink)
    {
        if(!Reacting || !IsHeld(held))return;
        foreach(var player in actors)
            if(player!=null && RoundFor(player) is {Answer:FriendlyAnswer.Play,Scored:false} round &&
               round.Inviter==player.Lane)round.CheckDragInk(held.Lane,now,ink);
    }

    internal FriendlyRound? RoundFor(Walker actor) =>
        At(actor.Lane)==actor && partners[actor.Lane] is {} peer ? Pair(actor,peer).Friendly:null;

    private FriendlyRound? OfferRound(Walker a,Walker b,MapleMeeting? meeting,int greetings,double now,bool corner)
    {
        // An invitation is independent of the walkers' relationship. On a
        // bare desktop neighbours can spend most of the walk in one corner.
        // Leave room for their longer seated conversations too.
        if(meeting is not {Mode:DayMode.Free,Bond:Bond.Friend,OfferGame:true} || !Plan.Automatic ||
            corner && encounters.NextDouble()>=.60)return null;
        static double Will(Walker p)=>p.Life.Needs.Exploration-.45*p.Life.Needs.Fatigue-
            (p.SeatedResponse || p.Life.Current is BreakPose.Look or BreakPose.Fidget ? .36:0);
        double x=Will(a),y=Will(b);
        if(Math.Max(x,y)<-.20)return null;
        var from=Lead(a,b,.5+.35*(x-y));
        var to=from==a ? b:a;
        // Corner seats are already facing one another after a long wait.
        // An ordinary passing walker can instead interrupt a private rest.
        bool occupied=!corner && to.SeatedResponse || to.Life.Current is BreakPose.Look or BreakPose.Fidget or
            BreakPose.Sit or BreakPose.Inspect or BreakPose.Tap ||
            to.Thought.Recent(now).Feeling==ThoughtFeeling.Focus;
        return new(from.Lane,to.Lane,occupied,greetings==0 && Pair(a,b).CornerTurns==0);
    }

    internal void RespondToOffer(FriendlyRound round)
    {
        if(round.Answer==FriendlyAnswer.Waiting && At(round.Guest) is {} guest && RoundFor(guest)==round)
        {
            bool reserved=false;
            if(Registered>=4)
                foreach(var other in actors)
                    if(other!=null && RoundFor(other) is {Answer:FriendlyAnswer.Play,Scored:false} accepted &&
                        other.Lane==accepted.Inviter && round.Crosses(accepted))
                    {
                        reserved=true;
                        break;
                    }
            round.AnswerOffer(guest,encounters,reserved);
        }
    }

    internal bool? LookAtPair(Walker actor,double now)
    {
        static bool Visible(Walker player)=>player.Ready && player.VisibleOnPath &&
            !player.Touching && !player.Idle && !player.Dozing && player.Options.Lifestyle!=Intensity.Off;
        FriendlyRound? selected=null;
        bool right=false;
        foreach(var inviter in actors)
        {
            if(inviter==null || RoundFor(inviter) is not {Answer:FriendlyAnswer.Play} round ||
                inviter.Lane!=round.Inviter || At(round.Guest) is not {} guest ||
                round.Spectator!=null && round.Spectator!=actor)continue;
            // A second game can enter view before the first glance expires.
            // Keep the original focus even if its inviter has a higher lane.
            bool current=round.Spectator==actor;
            if(current ? now>=round.LookUntil : selected!=null)continue;
            ref var encounter=ref Pair(inviter,guest);
            if(!Visible(inviter) || !Visible(guest) ||
                !actor.Route.Aligned(inviter.Route) || !actor.Route.Aligned(guest.Route) ||
                !round.CanWatch(now,now-encounter.Began) ||
                !AllowsMeeting(inviter,guest,now,encounter.Meeting) ||
                Math.Abs(actor.X-inviter.X)>NoticeDistance(actor,inviter)*1.8 &&
                Math.Abs(actor.X-guest.X)>NoticeDistance(actor,guest)*1.8)
            {
                if(current)return null;
                continue;
            }
            selected=round;
            right=actor.X<(inviter.X+guest.X)/2;
            if(current)break;
        }
        if(selected==null)return null;
        if(selected.Spectator==null)
        {
            selected.Spectator=actor;
            selected.LookUntil=now+1.3;
        }
        actor.MarkGlance(selected,now);
        return right;
    }
}

internal sealed partial class Walker
{
    // Recheck at hand confirmation too. A direct question may have arrived
    // since the host laid out the observer's pose.
    private bool FreeToWatch=>Ready && space.At(Lane)==this && !space.IsReacting(this) &&
        Reaction==null && !Idle && !Dozing && !RestSleeping && !Touching && !PointerDown &&
        !PassiveMenu && !Thought.ShowingReply && VisibleOnPath &&
        !Booking.HasValue && !Approach.HasValue && !Rail.HasValue &&
        !PlayingPointer && !LedgeEngaged && !FinishingDrop && !AwaitingLanding && !Corner.Active &&
        Options.Lifestyle!=Intensity.Off && Life.Current is null or BreakPose.Stand or BreakPose.Sit;

    // An onlooker never joins a pair or steals a walker's stride. Only a
    // free, stationary pose can briefly look towards a nearby game.
    internal WalkResult FriendlyGlance(WalkResult result,double now)
    {
        if(!space.Reacting || space.Registered<3 || !space.Plan.Automatic || space.Moving ||
           result.Action.Pose.Index>=3 || result.Action.Gesture || result.Action.Rise!=0 ||
           result.AirFrame || result.OnPopup || result.Foot.Mode!=TravelMode.Walking ||
           !FreeToWatch || Life.Needs.Fatigue>.7 ||
           space.LookAtPair(this,now) is not bool turn)return result;
        return result with {Action=result.Action with {Pose=result.Action.Pose with {Right=turn}}};
    }

    internal ThoughtFeeling FriendlyMark {get;private set;}
    internal Frame? RevealPose(bool seated)=>seated ? frames.Seat:frames.Cached(0)[0].Frame;

    private void BeginFriendly(FriendlyRound round)
    {
        FriendlyMark=ThoughtFeeling.None;
        Thought.EndFriendly();
        listening=Lane!=round.Inviter;
        if(!seatedGreeting && cornerTurn<0 && !listening)Life.End();
        // Keep one active greeting for the normal pair lifecycle. Additional
        // expressions are selected from the local kit, never fetched for play.
        Reaction=listening ? Greeting.Smile:Greeting.Wink;
    }

    // BeginDrag ends the held walker's own encounter. Other pairs keep
    // their hands, subject to the usual coverage and native confirmations.
    internal bool KeepsHandDuringDrag=>space.Dragging && !space.IsHeld(this) &&
        DeviceEmoji.IsHand(FriendlyMark) && space.RoundFor(this) is {Answer:FriendlyAnswer.Play};

    internal void ConfirmFriendly(Frame image,double now)
    {
        if(image!=Thought.HandFrame || now!=lastNow || Occluded || PassingBehind || PartialCover!=0 ||
           PointerDown || Touching || InTransit || space.Moving && !KeepsHandDuringDrag)return;
        if(space.RoundFor(this) is not {} round)return;
        round.Confirm(Lane,now,image.Feeling);
        if(round.BothConfirmed(now))
        {
            RememberPlay(now);
            space.Other(this)?.RememberPlay(now);
            round.Spectator?.ConfirmGlance(round,now);
        }
    }

    internal bool FacingPartner(Walker peer)=>Reaction!=null && !FindingSpace &&
        X!=peer.X && facing==(X<peer.X);

    private Performance FriendlyReply(FriendlyRound round,double now,WalkTrack path)
    {
        if(round.Paused)
        {
            FriendlyMark=ThoughtFeeling.None;
            listening=true;
            bool sitting=seatedGreeting || cornerTurn>=0;
            return new(X,0,new Pose(0,facing,0),sitting ? frames.Seat:null,sitting);
        }
        double time=Math.Max(0,now-since);
        if(time>=FriendlyRound.AnswerAt && round.Answer==FriendlyAnswer.Waiting)space.RespondToOffer(round);
        round.Advance(now,time);
        var answer=round.Answer;
        bool ask=Lane==round.Inviter, look=facing, seated=seatedGreeting || cornerTurn>=0;
        int index=MotionV4.Stand(time*1000);
        Greeting? face=null;
        double peak=0, progress=0;
        FriendlyMark=round.Sign(Lane,now);
        if(time<FriendlyRound.AnswerAt)
        {
            if(ask && time is >=.10 and <.9)
            {
                face=Greeting.Wink;
                peak=5;
                progress=(time-.10)/.64;
            }
        }
        else if(answer==FriendlyAnswer.Later)
        {
            // Give each friend a full turn, with a short neutral pause before
            // the inviter smiles in acknowledgement. Turn away only afterwards.
            if(!ask && time<1.85)face=Greeting.Flustered;
            if(ask && time is >=2.0 and <2.85)face=Greeting.Smile;
            if(time>=2.85)look=ask ? !facing:right;
        }
        else if(answer==FriendlyAnswer.Watch)
        {
            if(ask && time is >=1.36 and <2.22)
            {
                face=Greeting.Smile;
                peak=9;
                progress=(time-1.36)/.7;
            }
            if(!ask && time is >=1.9 and <2.67)FriendlyMark=ThoughtFeeling.Curious;
        }
        else if(answer is FriendlyAnswer.Chat or FriendlyAnswer.Play)
        {
            if(time<FriendlyRound.TogetherAt)
            {
                if(!ask && time is >=1.08 and <1.82)face=Greeting.Smile;
            }
            else if(answer==FriendlyAnswer.Chat)
            {
                double t=time-FriendlyRound.TogetherAt;
                const double end=FriendlyRound.TogetherAt+1.10;
                if(ask ? t>=.06 && PromptVisible(0,time,end) : t<2.1 && CanAnswerPrompt(0,time,end,.46))
                {
                    showingTurn=ask ? 0:1;
                    face=round.ChatFace(ask);
                    bool small=round.ChatFace(true)==Greeting.Smile;
                    var local=seated ? frames.SeatedSlot(face.Value):frames.Slots[(int)face.Value];
                    if(!small || GreetingFrames.GreetingImage(local)==null)
                        FriendlyMark=face switch {
                            Greeting.Flustered=>ThoughtFeeling.Surprise,
                            Greeting.Wink=>ThoughtFeeling.Wink,
                            _=>ThoughtFeeling.Joy
                        };
                }
            }
            else if(time<FriendlyRound.RevealAt)
            {
                peak=4;
                progress=((time-FriendlyRound.TogetherAt)%.60)/.6;
            }
            else if(time<FriendlyRound.ResultAt)index=0;
            else if(round.Result(Lane) is int result)
            {
                double t=time-FriendlyRound.ResultAt;
                if(t is >=.06 and <1.35)
                {
                    face=result switch { 1=>Greeting.Cheer, -1=>Greeting.Flustered, _=>Greeting.Smile };
                    FriendlyMark=result switch { 1=>ThoughtFeeling.Cheer, -1=>ThoughtFeeling.Surprise, _=>ThoughtFeeling.Joy };
                    if(result>0) {peak=18;progress=(t-.08)/.69;}
                }
            }
        }
        bool jump=!seated && CanJump && progress is >0 and <1 && peak>0 &&
            Route.Platform.Floor-path.AnchorY-peak*Route.Dpi>=Route.Platform.Work.Top;
        if(face==Greeting.Cheer && !jump)face=Greeting.Smile;
        listening=face==null && FriendlyMark==ThoughtFeeling.None;
        if(face is {} mood)Reaction=mood;
        var image=face is not {} f ? null :
            GreetingFrames.GreetingImage(seated ? frames.SeatedSlot(f) : frames.Slots[(int)f]);
        if(!seated && space.Plan.UseFaceEmotes && answer==FriendlyAnswer.Play)
        {
            if(face==Greeting.Smile && !ask && time<FriendlyRound.TogetherAt &&
               round.ReactionArt(frames.Rest,7,random??Random.Shared) is {} challenge)
            {
                image=challenge;
                Reaction=Greeting.Glare;
            }
            else if(face==Greeting.Flustered && round.Result(Lane)==-1)
                image=round.ReactionArt(frames.Rest,3,random??Random.Shared) ?? image;
        }
        if(image is not {Walkable:true} || image.Expression==13 || seated && image.Art!=7)image=null;
        if(seated)image??=frames.Seat;
        double rise=jump ? 4*progress*(1-progress)*peak*Route.Dpi:0;
        return new(X,rise,new Pose(index,look,0),image,seated,Gesture:face==Greeting.Cheer);
    }
}
