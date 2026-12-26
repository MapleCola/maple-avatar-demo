#if PET_QA
namespace Avatar;

// Op 207 is only reachable in an isolated, two-sample QA process. The
// optional seed is a test input; no actor, picture, response or clock is
// supplied by AppKit. Empty requests only inspect the current exchange.
internal static class ConversationQA
{
    internal static int Apply(PetGroup group,ReadOnlySpan<double> d,double now)
    {
        var space=group.Space;
        if(!double.IsFinite(now) || now<=0 || !space.Plan.Automatic || space.Plan.Mode!=DayMode.Free ||
           group.Pets.Count!=2 || group.Pets.Any(p=>p.Spec.Character!=null) ||
           space.At(0) is not {} a || space.At(1) is not {} b)return -1;
        if(d.IsEmpty)return a.StudyReceipt(b);
        if(d.Length!=1 || !(d[0]>=1 && d[0]<=1000000) || (int)d[0]!=d[0])return -1;
        static bool Clear(Walker p)=>p.Ready && p.CanWalk && (p.CanJump || p.CanClimb) &&
            p.VisibleOnPath && !p.Idle && !p.Dozing && !p.Touching && !p.PointerDown &&
            !p.FinishingDrop && !p.AwaitingLanding && !p.PlayingPointer && !p.LedgeEngaged &&
            p.Options.Lifestyle!=Intensity.Off && !p.Life.Busy && !p.Booking.HasValue &&
            !p.Approach.HasValue && !p.Rail.HasValue && p.Route.Platform.Window==0;
        if(space.Moving || space.Reacting || !Clear(a) || !Clear(b) || !a.Route.Aligned(b.Route) ||
           group.Pets.Any(p=>!p.Walking || p.Greetings.Seat==null || !p.Rest.Stories.Present))return 0;
        // A reply needs a different live picture in the same category and,
        // for gear, the same slot. This probe returns no picture or name.
        if(!a.StudyCompatible(b))return -2;
        double gap=a.Route.Radius+b.Route.Radius+8*a.Route.Dpi;
        double left=a.Route.Center-gap/2,right=left+gap;
        if(a.Route.Clamp(left)!=left || b.Route.Clamp(right)!=right)return -3;
        a.NewPath();b.NewPath();
        a.X=left;b.X=right;
        a.Corner.StudySeat(a,b,now);
        b.Corner.StudySeat(b,a,now);
        // Nothing calls Greet, ConsiderTopic, OfferReply or ConfirmDream.
        // The production encounter can still become a game or get no answer.
        a.StudyEncounter(b,now,(int)d[0]);
        if(space.RoundFor(a)!=null)return -4;
        return a.StudyReceipt(b);
    }
}

internal sealed partial class CornerRest
{
    // Initial conditions equivalent to an established seat on an empty floor.
    // The next tick must still satisfy normal floor, cover and support checks.
    internal void StudySeat(Walker owner,Walker other,double now)
    {
        Clear();
        Side=-1;
        PairWith(other);
        missing=true;
        absent=Grace+TogetherAfter;
        Elapsed=TogetherAfter;
        Target=step=owner.X;
        Arrive(now-TogetherAfter,true);
    }
}

internal sealed partial class Walker
{
    private PartnerStories StudyAlbum=>frames.Rest.Stories;

    internal bool StudyCompatible(Walker other)
    {
        var mine=frames.Rest.Stories;
        var theirs=other.StudyAlbum;
        foreach(var own in mine.Topics)
        {
            if(own.Kind is not (TopicKind.Equipment or TopicKind.Skill or TopicKind.Pet) || !mine.Has(own))continue;
            foreach(var candidate in theirs.Topics)
                if(candidate.Kind==own.Kind && (own.Kind!=TopicKind.Equipment || own.Slot==candidate.Slot) &&
                   theirs.Has(candidate) && own.Icon.Fingerprint!=candidate.Icon.Fingerprint)return true;
        }
        return false;
    }

    private Random? StudySwap(Random? replacement)
    {
        var original=random;
        random=replacement;
        return original;
    }

    internal void StudyEncounter(Walker peer,double now,int seed)
    {
        var first=StudySwap(new Random(seed));
        var second=peer.StudySwap(new Random(seed+15));
        try {space.Evaluate(this,now);}
        finally {StudySwap(first);peer.StudySwap(second);}
    }

    // Bit 0 is a compatible active turn; bit 1 identifies the opener.
    // Bits 2 and 3 require separate real renderer confirmations. Matching
    // the two album objects and the shared turn prevents a pair of unrelated
    // thoughts or a previous encounter from satisfying the test.
    internal int StudyReceipt(Walker other)
    {
        if(cornerTurn is not (0 or 1) || !space.Talking(this) || space.Other(this)!=other ||
           !SeatedForGreeting || !other.SeatedForGreeting || !FacingPartner(other) ||
           !other.FacingPartner(this) || topicTurn is not {Closed:false} turn || other.topicTurn!=turn)
            return -5;
        var opener=cornerTurn==0 ? this:other;
        var responder=opener==this ? other:this;
        if(!turn.Interested || turn.Answer is not {} answer)return -6;
        var prompt=turn.Prompt;
        if(!prompt.Current || !answer.Current || prompt.Album!=opener.StudyAlbum ||
           answer.Album!=responder.StudyAlbum || !prompt.Album.Has(prompt.Topic) ||
           !answer.Album.Has(answer.Topic) || prompt.Topic.Kind!=answer.Topic.Kind ||
           prompt.Topic.Kind==TopicKind.Equipment && prompt.Topic.Slot!=answer.Topic.Slot ||
           prompt.Topic.Icon.Fingerprint==answer.Topic.Icon.Fingerprint)return -7;
        int flags=1|(opener.Lane<<1);
        if(double.IsFinite(turn.SeenAt) && opener.lastPictureAt==turn.SeenAt &&
           opener.lastPicture==prompt.Topic.Icon.Fingerprint && opener.pictureGeneration==prompt.Generation)
        {
            flags|=4;
            if(responder.lastPictureAt-turn.SeenAt>=turn.Delay &&
               responder.lastPicture==answer.Topic.Icon.Fingerprint && responder.pictureGeneration==answer.Generation)
                flags|=8;
        }
        return flags;
    }
}
#endif
