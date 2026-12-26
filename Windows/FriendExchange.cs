using System;

namespace Avatar;

internal sealed partial class MeetingSpace
{
    // A previous opener is still eligible. Keep only the lane for this
    // pair, not a personality or a roster-wide speaking order.
    private Walker Lead(Walker a,Walker b,double preference)
    {
        ref var pair=ref Pair(a,b);
        if(pair.LastOpener==a.Lane+1)preference-=.22;
        if(pair.LastOpener==b.Lane+1)preference+=.22;
        var first=encounters.NextDouble()<Math.Clamp(preference,.1,.9) ? a:b;
        pair.LastOpener=first.Lane+1;
        return first;
    }

    private MapleMeeting PassingGreeting(Walker a,Walker b,MapleMeeting meeting)
    {
        var x=a.Life.Needs;
        var y=b.Life.Needs;
        var leader=Lead(a,b,.5+.24*(x.Alertness-y.Alertness));
        ref var pair=ref Pair(a,b);
        bool enoughRoom=Math.Abs(a.X-b.X)>=Threshold(a,b) &&
            (meeting.Mode==DayMode.Free || Plan.Target is {Target:not 0,Frame.Width:>0,Frame.Height:>0});
        // Leave brief encounters in the mix, especially just after a long
        // exchange or when one friend is tired. Never move to stage a trick.
        double chance=.4+.32*Math.Min(x.Exploration,y.Exploration)-
            (pair.LastExchange ? .19:0)+(meeting.Familiar ? .08:0);
        pair.LastExchange=enoughRoom && !a.SeatedResponse && !b.SeatedResponse &&
            meeting.Bond==Bond.Friend && a.CanWalk && b.CanWalk &&
            leader.CanOpenExchange && (a.CanSignal || b.CanSignal) && encounters.NextDouble()<chance;
        return meeting with { Turns=pair.LastExchange ? 2:0, FirstLane=leader.Lane };
    }
}

internal sealed partial class Walker
{
    // Retain just the last person this walker actually answered. A removed
    // pet, a replacement in the same lane or an old greeting cannot qualify.
    private WeakReference<Walker>? recentPeer;
    private double answeredAt;
    internal void RememberExchange(Walker peer,double now)
    {
        // ShownSign proposes the pose before layout can reject or cover it.
        // For a standing smile, wait for ConfirmGreetingFace to record it.
        if(ExchangeSmile && shownTurn!=signTurn)return;
        if(recentPeer==null)recentPeer=new(peer);
        else recentPeer.SetTarget(peer);
        answeredAt=now;
    }
    internal bool AnsweredRecently(Walker peer,double now)=>
        now>=answeredAt && now-answeredAt<=150 && recentPeer!=null &&
        recentPeer.TryGetTarget(out var last) && last==peer;

    internal bool CanOpenExchange=>frames.Slots[(int)Greeting.Smile] is
        {Fallback:false,Frame:{Walkable:true,Art:0,Expression:2}} ||
        frames.Cached(4)[0] is {Fallback:false,Frame:{Walkable:true,Art:4,Expression:0}} ||
        CanJump && frames.Cached(6)[0] is {Fallback:false,Frame:{Walkable:true,Art:6,Expression:0}};
    internal bool CanSignal
    {
        get
        {
            if(frames.Cached(4)[0].Frame is {Walkable:true,Art:4} ||
                CanJump && frames.Cached(6)[0].Frame is {Walkable:true,Art:6})return true;
            foreach(int id in SmallDisplays)
                if(LocalLife.ThoughtReady(frames.Cached(id)))return true;
            return false;
        }
    }

    private Greeting? previousReply;

    // Vary short, automatic responses with art already available for this
    // posture. A missing face keeps its normal on-demand greeting request.
    private Greeting BriefFace(Greeting proposed,bool first,Random rng)
    {
        if(proposed==Greeting.Cheer)proposed=Greeting.Smile;
        var slot=seatedGreeting ? frames.SeatedSlot(proposed) : frames.Slots[(int)proposed];
        if(slot?.Frame is not {Walkable:true} current)return proposed;
        if(rng.NextDouble()<(previousReply==proposed ? .84 : first ? .32:.73))
        {
            var other=rng.NextDouble()<.65 ? Greeting.Smile:Greeting.Wink;
            var choice=seatedGreeting ? frames.SeatedSlot(other) : frames.Slots[(int)other];
            if(choice?.Frame is {Walkable:true} alternate && alternate.Fingerprint!=current.Fingerprint)
                return other;
        }
        return proposed;
    }

    private bool ExchangeSmile=>sign==Sign.Smile && signStart==since &&
        space.MeetingFor(this) is {Mode:DayMode.Free or DayMode.Game,Turns:2};

    // The ordinary reply owns beat two. Only a pair of standing smiles
    // can overlap, after the opener has actually reached the screen.
    private double ExchangeAnswerPhase(MapleMeeting meeting,double age,WalkTrack path)
    {
        if(space.Other(this) is not {VisibleOnPath:true,shownSign:true,signTurn:0} peer ||
           peer.signStart!=since)return -1;
        double ordinary=age/meeting.Beat-1;
        if(peer.sign!=Sign.Smile)return ordinary;
        if(peer.shownTurn!=0 || age<=peer.shownAt || !CanWalk ||
           seatedGreeting || !VisibleOnPath)return -1;
        if(signTurn!=1 || signStart!=since)
        {
            ChooseSign(meeting,1,path,peer);
            if(sign==Sign.Smile)responseDelay=.35+.20*(random ?? Random.Shared).NextDouble();
        }
        if(sign!=Sign.Smile || responseDelay==0)return ordinary;

        double elapsed=age-peer.shownAt;
        if(shownTurn!=1)
        {
            // Late artwork or a skipped tick can leave too little overlap.
            // Commit to the ordinary beat, or start a full smile this tick.
            double end=.5*(1+peer.signDuration)*meeting.Beat;
            if(age+.10>end){responseDelay=0;return ordinary;}
            if(elapsed<responseDelay)return -1;
            responseDelay=elapsed;
        }
        return (elapsed-responseDelay)/meeting.Beat+.5*(1-signDuration);
    }

    private Performance ExchangeReply(MapleMeeting meeting,double now,WalkTrack path)
    {
        double age=Math.Max(0,now-since);
        int turn=meeting.FirstLane==Lane ? 0:1;
        listening=true;
        var quiet=new Performance(X,0,new Pose(MotionV4.Stand(age*1000),facing,0),null);
        double phase=turn==0 ? age/meeting.Beat:ExchangeAnswerPhase(meeting,age,path);
        if(phase is <0 or >=1)return quiet;
        if(FriendGesture(meeting,turn,phase,path) is not {} action)return quiet;
        if(sign==Sign.Smile && action.Extra!=null)showingTurn=turn;
        MarkReply(action);
        return action;
    }

    private void MarkReply(Performance action)
    {
        Greeting? face=action.Extra?.Expression switch {
            1=>Greeting.Wink, 2=>Greeting.Smile, 4=>Greeting.Glare,
            5=>Greeting.Flustered, 9=>Greeting.Cheer, _=>null
        };
        listening=face==null;
        if(face is {} visible)
        {
            previousReply=Reaction=visible;
        }
    }
}
