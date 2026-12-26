using System;

namespace Avatar;

internal sealed partial class MeetingSpace
{
    // Long seated exchanges have a clock per pair, never a global pause.
    private int cornerPairs;
    internal bool CornerGreeting => cornerPairs>0;
    internal int CornerGreetings { get; private set; }
    internal static double Beat(Bond bond) => bond switch { Bond.Rival=>1.2, Bond.Shy=>1.5, _=>1.35 };
    private static double CornerPause(in Encounter pair) =>
        (pair.CornerBond switch { Bond.Rival=>12, Bond.Shy=>17, _=>14 }) + pair.CornerTurns%3;
    private static bool Available(Walker w) =>
        w.SeatedForGreeting && (w.Corner.Brief || w.Corner.LongWait) && w.Route.Platform.Window==0 &&
        w.CanWalk && !w.PointerDown && !w.FinishingDrop && !w.AwaitingLanding &&
        !w.Life.Busy && !w.Approach.HasValue && !w.Booking.HasValue;

    private bool EvaluateCorner(Walker a,Walker b,double distance,double now,ref Encounter pair)
    {
        if (IsReacting(a) && !pair.InCorner) return false;
        if (!pair.InCorner && !a.Corner.Active && !b.Corner.Active) return false;
        var clearance=a.Route.Radius+b.Route.Radius;
        // A walker pausing beside a seated friend can greet without pushing either
        // body aside. Two seated walkers use their own quiet beat below.
        if(!pair.InCorner && distance>=clearance &&
           (a.Corner.Brief && a.SeatedForGreeting && !b.Corner.Active && b.AtRest>0 && a.Corner.SharesMargin(a,b) ||
            b.Corner.Brief && b.SeatedForGreeting && !a.Corner.Active && a.AtRest>0 && b.Corner.SharesMargin(b,a)))
            return false;
        var dpi=a.Route.Dpi;
        bool assigned=a.Corner.PartnerLane>=0 || b.Corner.PartnerLane>=0;
        if (!Available(a) || !Available(b) || a.Corner.Side==0 || a.Corner.Side!=b.Corner.Side ||
            !pair.InCorner && assigned && (a.Corner.PartnerLane!=b.Lane || b.Corner.PartnerLane!=a.Lane) ||
            distance<clearance-2*dpi || distance>Math.Clamp(NoticeDistance(a,b),clearance+12*dpi,clearance+54*dpi))
        {
            if (pair.InCorner) EndGreeting(a,now);
            return true;
        }
        if (pair.InCorner)
        {
            if (RelationFor(a,b)!=pair.CornerBond ||
                now-pair.Began>=(pair.Friendly?.Duration ?? 6*Beat(pair.CornerBond))) EndGreeting(a,now);
            return true;
        }
        if (a.Corner.Departing || b.Corner.Departing) return true;
        double pace=(a.Pace+b.Pace)*.5;
        if (pair.CornerTurns!=0 && now<pair.NextCorner+4*(UserPace.Neutral-pace)) return true;
        if(a.Corner.Brief || b.Corner.Brief)
        {
            if(!a.Corner.Brief || !b.Corner.Brief || pair.Entered.HasValue ||
                !a.Corner.SharesMargin(a,b) || !b.Corner.SharesMargin(b,a) ||
                !a.Corner.OpenToCompany || !b.Corner.OpenToCompany ||
                !a.Corner.Finished && !b.Corner.Finished || distance>NoticeDistance(a,b))return true;
            a.Corner.ConsumePause();
            b.Corner.ConsumePause();
            pair.Entered=now;
            Encounters++;
            if(QuietEncounter(a,b,now))return true;
            Rolls++;
            if(encounters.Next(3)!=0)return true;
        }
        pair.Entered??=now;
        BeginGreeting(a,b,now,true);
        var bond=pair.CornerBond=RelationFor(a,b);
        bool opens=a.Corner.Brief ? encounters.Next(2)==0 : pair.CornerTurns%2==0;
        pair.CornerTurns++;
        int first=opens ? Math.Min(a.Lane,b.Lane) : Math.Max(a.Lane,b.Lane);
        CornerGreetings++;
        a.GreetInCorner(a.X<b.X,now,bond,a.Lane==first);
        b.GreetInCorner(b.X<a.X,now,bond,b.Lane==first);
        if(a.Lane==first)a.ConsiderTopic(b,now);
        else b.ConsiderTopic(a,now);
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
        ResetConversation();
        listening=true;
        facing=faceRight;
        since=now;
        encounter=bond;
        cornerTurn=first ? 0 : 1;
        retreat=adjustment=0;
        Corner.ResetExpression();
        if(space.RoundFor(this) is {} round){BeginFriendly(round);return;}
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

    private Performance CornerReply(double now,WalkTrack path)
    {
        if(space.RoundFor(this) is {} game)return FriendlyReply(game,now,path);
        double period=MeetingSpace.Beat(encounter);
        double time=Math.Clamp((now-since)/period,0,6);
        int beat=Math.Min(5,(int)time), round=beat/2;
        if (preparedReply!=round) PrepareReply(round);
        double phase=time-beat;
        // Keep the same seat and foot position when listening, between turns,
        // and when a seated expression is still loading or unavailable.
        bool answering=beat%2==cornerTurn && phase is >=.10 and <.88;
        if(space.Plan.Automatic)
        {
            int prompt=2*round;
            double within=time-prompt;
            double end=(prompt+1.03)*period;
            answering=cornerTurn==0 ? within>=.10 && PromptVisible(prompt,now-since,end) :
                within<1.73 && CanAnswerPrompt(prompt,now-since,end,.48);
            if(answering)answering=TopicResponse(round,now,end);
            if(answering)showingTurn=prompt+cornerTurn;
        }
        listening=!answering;
        var seated=answering ? frames.CurrentGreeting ?? frames.Seat : frames.Seat;
        return new(X,0,new Pose(0,facing,0),seated,Perched:true);
    }
}
