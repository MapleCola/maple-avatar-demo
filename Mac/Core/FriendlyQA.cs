#if PET_QA
namespace Avatar;

// Isolated two-robot fixture for the native renderer. Choose the scenario
// (a willing pair), never either sign, the result or the host acknowledgments.
internal static class FriendlyQA
{
    internal static int Apply(PetGroup group,ReadOnlySpan<double> d)
    {
        var space=group.Space;
        if(group.Pets.Count!=2 || group.Pets.Any(p=>p.Spec.Character!=null || !p.Walking) ||
           !space.Plan.Automatic || space.Plan.Mode!=DayMode.Free ||
           space.At(0) is not {} a || space.At(1) is not {} b)return -1;
        if(d.Length==0)
        {
            var game=space.RoundFor(a);
            if(!space.SampleClean(a,b,game))return -1;
            if(game==null || game.Answer==FriendlyAnswer.Interrupted)return 0;
            int stage=game.Result(0) switch { 0=>2, 1=>3, -1=>4, _=>1 };
            if(a.Thought.FriendlyPortrait)stage|=8;
            if(b.Thought.FriendlyPortrait)stage|=16;
            // The seated rhythm inspector needs to separate a short offer
            // from the six-beat exchanges without choosing the next bond.
            return stage | ((int)game.Answer<<5);
        }
        if(d.Length is <1 or >2 || !double.IsFinite(d[0]) || d[0]<0 || !DeviceEmoji.HandsReady)return -1;
        if(d.Length==1)return space.StartFriendlySample(a,b,d[0],false);
        return d[1] switch {
            1=>space.StartFriendlySample(a,b,d[0],true),
            2=>space.StartFriendlySample(a,b,d[0],false,track:true),
            3=>space.ReunionChat(a,b,d[0]),
            4=>space.StartFriendlySample(a,b,d[0],false,brief:true),
            5=>space.BriefState(a,b),
            6=>a.Life.FreeForSampleReturn && b.Life.FreeForSampleReturn ? 1:0,
            _=>-1
        };
    }
}

internal sealed partial class LocalLife
{
    // The second out-and-back takes about 1.2 seconds. Observe a free
    // slot for both robots before the last two drags. Never change
    // their timers to force an immediate greeting roll.
    internal bool FreeForSampleReturn=>!Busy && wait>=1.5;
}

internal sealed partial class MeetingSpace
{
    private sealed class Accept(bool chat):Random
    {
        private bool accepted;
        public override double NextDouble()
        {
            if(accepted)return chat ? .999:0;
            accepted=true;
            return .99;
        }
        public override int Next(int bound)=>Random.Shared.Next(bound);
    }

    // Keep the original game only in this isolated probe. A detached game
    // scoring late would otherwise look just like an ordinary empty pair.
    private FriendlyRound? trackedGame;
    private static bool ClearOfHands(Walker p)=>p.Thought.HandFrame==null && p.FriendlyMark==ThoughtFeeling.None;
    internal bool SampleClean(Walker a,Walker b,FriendlyRound? current)
    {
        if(trackedGame==null)return true;
        return !trackedGame.Scored && (current!=null ||
            Pair(a,b).Friendly==null && ClearOfHands(a) && ClearOfHands(b));
    }

    // Read only. Both participants must still have the original round.
    // Bits 0-10 encode the two signs in lane order, bit 11 marks a pause.
    // The remaining bits hold completed pause time in milliseconds.
    private FriendlyRound? briefGame;
    internal int BriefState(Walker a,Walker b)
    {
        if(briefGame is not {Answer:FriendlyAnswer.Play} game ||
           RoundFor(a)!=game || RoundFor(b)!=game)return -1;
        int choices=game.Choices;
        if(game.Inviter!=a.Lane)choices=choices%100*100+choices/100;
        return choices | (game.Paused ? 2048:0) | ((int)Math.Round(game.PauseTime*1000)<<12);
    }

    internal int StartFriendlySample(Walker a,Walker b,double now,bool chat,bool track=false,bool brief=false)
    {
        static bool Clear(Walker p)=>p.Ready && !p.Idle && !p.InHome && !p.InTransit && !p.Occluded &&
            !p.PassingBehind && !p.Touching && !p.PointerDown && !p.PlayingPointer && !p.LedgeEngaged &&
            p.Route.Platform.Window==0 && p.Options.Lifestyle!=Intensity.Off;
        if(Moving || !Clear(a) || !Clear(b) || !a.Route.Aligned(b.Route))return 0;
        double x=a.Route.Center, offset=Threshold(a,b)*.62;
        if(a.Route.Clamp(x-offset)!=x-offset || b.Route.Clamp(x+offset)!=x+offset)return -1;
        EndGreeting(a,now);
        void Place(Walker p,double center)
        {
            p.Corner.Clear();
            p.Unbook();
            p.NewPath();
            p.Thought.Reset();
            p.LastSitting=false;
            p.Life.Needs.Reset();
            p.X=center;
        }
        Place(a,x-offset);Place(b,x+offset);
        ref var pair=ref Pair(a,b);
        pair=default;
        pair.Entered=now;
        BeginGreeting(a,b,now,false);
        int result=WillingPair(a,b,now,chat);
        trackedGame=track ? pair.Friendly:null;
        briefGame=brief ? pair.Friendly:null;
        return result;
    }

    internal int ReunionChat(Walker a,Walker b,double now)
    {
        // No placement, reset or clock adjustment. Require a real, new
        // encounter this tick, after the drag's quiet interval. The host
        // also checks both encounter counters before choosing this reply.
        ref var pair=ref Pair(a,b);
        if(trackedGame==null || trackedGame.Scored || pair.Friendly==trackedGame ||
           pair.Entered!=now || pair.Next<=0 || now<pair.Next || Moving ||
           !a.Route.Aligned(b.Route) || Math.Abs(a.X-b.X)>NoticeDistance(a,b) ||
           !ClearOfHands(a) || !ClearOfHands(b))return -1;
        if(!IsReacting(a))BeginGreeting(a,b,now,false);
        return WillingPair(a,b,now,true);
    }

    private int WillingPair(Walker a,Walker b,double now,bool chat)
    {
        ref var pair=ref Pair(a,b);
        pair.Meeting=new MapleMeeting(DayMode.Free,Plan.Revision,Bond.Friend,0,-1);
        pair.Friendly=OfferRound(a,b,pair.Meeting,0,now,false);
        if(pair.Friendly is not {} game)return -1;
        a.Greet(true,now,1,Bond.Friend);
        b.Greet(false,now,1,Bond.Friend);
        game.AnswerOffer(game.Guest==a.Lane ? a:b,new Accept(chat));
        return game.Answer==(chat ? FriendlyAnswer.Chat:FriendlyAnswer.Play) ? 1:-1;
    }
}
#endif
