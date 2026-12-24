using System;

namespace Avatar;

internal sealed partial class MeetingSpace
{
    // A long shared wait has its own clock. It never rolls the ordinary
    // encounter dice again or changes their ready-on-re-entry rule.
    internal bool CornerGreeting { get; private set; }
    internal int CornerGreetings { get; private set; }
    private double nextCornerGreeting;
    private Bond cornerBond;
    internal double CornerBeat => cornerBond switch { Bond.Rival=>1.2, Bond.Shy=>1.5, _=>1.35 };
    private double CornerPause => (cornerBond switch { Bond.Rival=>12, Bond.Shy=>17, _=>14 }) + CornerGreetings%3;
    private static bool Available(Walker w) =>
        w.SeatedForGreeting && w.Corner.LongWait && w.Route.Platform.Window==0 &&
        w.CanWalk && !w.PointerDown && !w.FinishingDrop && !w.AwaitingLanding &&
        !w.Life.Busy && !w.Approach.HasValue && !w.Booking.HasValue;

    private bool EvaluateCorner(Walker a,Walker b,double distance,double now)
    {
        if (Reacting && !CornerGreeting) return false;
        if (!CornerGreeting && !a.Corner.Active && !b.Corner.Active) return false;
        var clearance=a.Route.Radius+b.Route.Radius;
        var dpi=a.Route.Dpi;
        // The two resting positions allow a small gap even at Close range.
        // A wide notice setting must not trigger a conversation across a desk.
        if (!Available(a) || !Available(b) || a.Corner.Side==0 || a.Corner.Side!=b.Corner.Side ||
            distance<clearance-2*dpi || distance>Math.Clamp(NoticeDistance(a,b),clearance+12*dpi,clearance+54*dpi))
        {
            // While finding a corner the pair must not stop for an ordinary
            // greeting, even when one of them passes the other on the way.
            if (CornerGreeting) EndGreeting(now);
            return true;
        }
        if (CornerGreeting)
        {
            if (Relationship!=cornerBond || now-began>=6*CornerBeat) EndGreeting(now);
            return true;
        }
        // Respond to changes in input even halfway through a pause. Only
        // shift its end by up to two seconds, never the visible replies.
        double pace=(a.Pace+b.Pace)*.5;
        if (CornerGreetings!=0 && now<nextCornerGreeting+4*(UserPace.Neutral-pace)) return true;
        enteredAt??=now;
        began=now;
        cornerBond=Relationship;
        Reacting=CornerGreeting=true;
        int first=CornerGreetings++%2;
        a.GreetInCorner(a.X<b.X,now,cornerBond,a.Lane==first);
        b.GreetInCorner(b.X<a.X,now,cornerBond,b.Lane==first);
        return true;
    }
}

internal sealed partial class Walker
{
    internal bool SeatedForGreeting => Corner.Waiting && Corner.Seated && frames.Seat is { Walkable:true };
    private int cornerTurn=-1;
    private int preparedReply;

    internal void GreetInCorner(bool faceRight,double now,Bond bond,bool first)
    {
        facing=faceRight;
        since=now;
        encounter=bond;
        cornerTurn=first ? 0 : 1;
        retreat=adjustment=0;
        Corner.ResetExpression();
        PrepareReply(0);
    }

    // Prepare both partners' pictures together at the start of each pair of
    // beats. A listener can finish loading a face before answering.
    private void PrepareReply(int round)
    {
        preparedReply=round;
        bool second=cornerTurn==1;
        var face=encounter switch
        {
            Bond.Rival => round==1 && second ? Greeting.Flustered : Greeting.Glare,
            Bond.Shy => (round==1 && !second) || (round==2 && second) ? Greeting.Smile : Greeting.Flustered,
            _ => (round==1)!=second ? Greeting.Wink : Greeting.Smile
        };
        Reaction=face;
        frames.Request(face,seated:true);
        if (frames.Next!=null || frames.RetryPending) schedule();
    }

    private Performance CornerReply(double now)
    {
        double time=Math.Clamp((now-since)/space.CornerBeat,0,6);
        int beat=Math.Min(5,(int)time), round=beat/2;
        if (preparedReply!=round) PrepareReply(round);
        double phase=time-beat;
        // Keep the same seat and foot position when listening, between turns,
        // and when a seated expression is still loading or unavailable.
        bool answering=beat%2==cornerTurn && phase is >=.10 and <.88;
        var seated=answering ? frames.Current ?? frames.Seat : frames.Seat;
        return new(X,0,new Pose(0,facing,0),seated,Perched:true);
    }
}
