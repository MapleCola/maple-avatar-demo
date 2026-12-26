using System;

namespace Avatar;

// A picture belongs to the catalog that supplied it. A new look, an
// unpinned wish or an expired pet ends the whole turn, even on a cache hit.
internal readonly record struct ConversationPicture(
    PartnerStories Album,PartnerTopic Topic,int Generation)
{
    internal ConversationPicture(PartnerStories album,PartnerTopic topic)
        :this(album,topic,album.Generation) {}
    internal bool Current
    {
        get
        {
            var now=Album.Now;
            return Generation==Album.Generation && Album.Profile.Live(now) && Topic.Live(now);
        }
    }
}

internal sealed partial class Thought
{
    private readonly record struct Reply(ConversationPicture? Picture,ThoughtCue Cue,
        Frame? Face,Frame? Motion,int Generation,double Since,bool Direct);
    private Reply? reply;
    private double lastReply;
    private Frame? pendingTalk;
    private double talkAt;
    private bool speaking,acknowledged;
    internal bool ShowingReply=>speaking || reply.HasValue;
    internal Func<bool>? ReplyValid {get;set;}
    internal bool NeedsConfirmation(Frame frame)=>pendingTalk==frame;
    private Frame FirstDisplay(Frame body,Frame shown,double now)
    {
        if(!acknowledged && shown!=body)
        {
            pendingTalk=shown;
            talkAt=now;
        }
        return shown;
    }

    internal void CancelReply()
    {
        if(reply.HasValue)Clear();
    }

    // Looking at a cached face or motion never starts the artwork loader.
    // Do not turn an empty answer into a standing miniature or an OS emoji.
    private Frame? ReplyFace(ThoughtFeeling feeling)
    {
        if(feeling==ThoughtFeeling.None)return null;
        var basis=frames.Cached(0)[0].Frame ?? frames.Seat;
        return basis==null ? null:Portrait(basis,feeling);
    }
    private Frame? ReplyMotion(int id)
    {
        if(id is <=0 or 10 or >=30 and <=32 || Cached(id) is not {Length:>0} clip)return null;
        var slot=clip[clip.Length/2];
        return slot is {Error:null,Fallback:false,Frame:{Walkable:true,Expression:0} f} &&
            f.Art==id && f.Body==f ? f:null;
    }

    internal bool OfferReply(PartnerTopic? topic,ThoughtCue cue,double now,bool direct=true)
    {
        if(!double.IsFinite(now) || now<0 || HandFrame!=null || asleepSince>=0 || pendingDream!=null ||
           !direct && (speaking || reply is {Direct:true} activeReply && now-activeReply.Since<3.25))return false;
        CancelReply();
        var album=frames.Rest.Stories;
        Frame? face=null, motion=null;
        if(topic!=null)
        {
            if(!album.Has(topic))return false;
        }
        else
        {
            if(cue==default || DeviceEmoji.IsHand(cue.Feeling))return false;
            face=ReplyFace(cue.Feeling);
            if(face==null && (motion=ReplyMotion(cue.Motion))==null)return false;
        }
        Clear();
        reply=new(topic==null ? null:new ConversationPicture(album,topic),cue,face,motion,
            album.Generation,now,direct);
        lastReply=double.NegativeInfinity;
        return true;
    }

    private Frame ReplyImage(Reply answer,Walker actor,Frame body,double now,bool right,BubbleSite site)
    {
        bool initial=double.IsNegativeInfinity(lastReply);
        double age=now-answer.Since;
        bool expired=age<0 || age>=(answer.Direct && answer.Picture!=null ? 3.25:1.4) ||
            (initial ? age>.8:now<lastReply || now-lastReply>.8);
        if(expired || actor.InTransit || actor.RestSleeping || actor.Dozing || actor.PlayingPointer ||
           actor.AwaitingLanding || actor.Touching || actor.Reaction!=null || actor.Life.Burst ||
           actor.Life.Current is BreakPose.Tap or BreakPose.Restore ||
           !answer.Direct && actor.Space.Plan.Mode==DayMode.Boss ||
           frames.Rest.Stories.Generation!=answer.Generation ||
           answer.Direct && ReplyValid?.Invoke()==false ||
           answer.Picture is {} picture && (!picture.Current || initial && !picture.Album.Has(picture.Topic)) ||
           answer.Picture==null && (body.Expression!=0 ||
                answer.Face!=null && ReplyFace(answer.Cue.Feeling)!=answer.Face ||
                answer.Motion!=null && ReplyMotion(answer.Cue.Motion)!=answer.Motion))
        {
            Clear();
            return body;
        }
        if(initial)
        {
            active=answer.Cue;
            portrait=answer.Face;
            if(portrait!=null)emoji=IndoorPortrait.Tile(portrait);
            next=Math.Max(next,now+6);
            nextReaction=Math.Max(nextReaction,now+5);
        }
        lastReply=now;
        var art=answer.Picture?.Topic.Icon ?? answer.Motion;
        int id=answer.Picture!=null ? Frame.TopicMotion : art?.Art ?? -1;
        var shown=Render(body,art,id,false,right && (portrait!=null || answer.Picture!=null),site,
            awake:true,speech:answer.Direct);
        return FirstDisplay(body,shown,now);
    }

    // A friend must actually have seen the first bubble. The host supplies
    // the same final clipping/peer pass used for acknowledging a dream.
    private Frame Talk(Walker actor,Frame body,PartnerTopic topic,double now,bool right,BubbleSite site)
    {
        if(!speaking)
        {
            Clear();
            if(!frames.Rest.Stories.Has(topic))
            {
                actor.CancelTopic();
                return body;
            }
            speaking=true;
            next=Math.Max(next,now+5);
            nextReaction=Math.Max(nextReaction,now+4.6);
        }
        var image=Render(body,topic.Icon,Frame.TopicMotion,false,right,site,awake:true,speech:true);
        return FirstDisplay(body,image,now);
    }

    internal void WithdrawReply(Walker actor)
    {
        if(speaking)actor.CancelTopic();
        if(speaking || reply.HasValue)Clear();
    }
}

internal sealed partial class Walker
{
    // A single shared turn within an existing seated encounter. The
    // participants keep their seats, expression clocks and independent will.
    private sealed class TopicTurn(int round,ConversationPicture prompt,ConversationPicture? answer,
        bool interested,double delay)
    {
        internal readonly int Round=round;
        internal readonly ConversationPicture Prompt=prompt;
        internal readonly ConversationPicture? Answer=answer;
        internal readonly bool Interested=interested;
        internal readonly double Delay=delay;
        internal double SeenAt=double.PositiveInfinity;
        internal bool Closed;
    }
    private TopicTurn? topicTurn;
    private double nextTopic;
    private string? lastPicture;
    private int pictureGeneration;
    private double lastPictureAt;
    private Random TopicRandom=>random ?? Random.Shared;
    internal bool WaitingForSight=>cornerTurn==0 && topicTurn is {Closed:false} turn &&
        double.IsPositiveInfinity(turn.SeenAt);
    internal void CancelTopic()
    {
        if(topicTurn!=null)topicTurn.Closed=true;
    }

    private bool ListeningTo(Walker peer) =>
        VisibleOnPath && FacingPartner(peer) && !Touching && !conversationPaused &&
        !PointerDown && !PlayingPointer && !Checking && !Idle && !Dozing && !FinishingDrop &&
        !AwaitingLanding && !RestSleeping && !LedgeEngaged && options.Lifestyle!=Intensity.Off &&
        SeatedForGreeting && Route.Aligned(peer.Route);

    private ConversationPicture? PickSubject(Random rng,PartnerTopic? match=null)
    {
        var album=frames.Rest.Stories;
        var topics=album.Topics;
        var now=album.Now;
        // Pick a category before an item. A full equipment panel should
        // not drown out a single pet or a few learned skills.
        PartnerTopic? pet=null,skill=null,gear=null,repeat=null;
        bool recent=pictureGeneration==album.Generation && lastNow-lastPictureAt is >=0 and <150;
        int pets=0,skills=0,items=0;
        for(int i=0;i<topics.Count;i++)
        {
            var t=topics[i];
            if(!t.Live(now) || match!=null && (t.Kind!=match.Kind ||
               t.Icon.Fingerprint==match.Icon.Fingerprint ||
               t.Kind==TopicKind.Equipment && t.Slot!=match.Slot))continue;
            // Keep eligibility rules and category weights. If this is the
            // only valid picture, it is still a better answer than a guess.
            if(recent && t.Kind is TopicKind.Equipment or TopicKind.Pet or TopicKind.Skill &&
               t.Icon.Fingerprint==lastPicture)
            {
                repeat??=t;
                continue;
            }
            switch(t.Kind)
            {
                case TopicKind.Equipment:if(rng.Next(++items)==0)gear=t;break;
                case TopicKind.Pet:if(rng.Next(++pets)==0)pet=t;break;
                case TopicKind.Skill:if(rng.Next(++skills)==0)skill=t;break;
            }
        }
        var picked=gear;
        int count=gear==null ? 0:1;
        if(pet!=null && rng.Next(++count)==0)picked=pet;
        if(skill!=null && rng.Next(++count)==0)picked=skill;
        picked??=repeat;
        return picked!=null && album.Has(picked) ? new ConversationPicture(album,picked):null;
    }

    internal void ConsiderTopic(Walker peer,double now)
    {
        if(cornerTurn!=0 || peer.cornerTurn!=1 || !space.Plan.Automatic || space.Plan.Mode!=DayMode.Free ||
           encounter!=Bond.Friend || space.RoundFor(this)!=null || !space.Talking(this) ||
           now<nextTopic || now<peer.nextTopic || !frames.Rest.Stories.Present ||
           !ListeningTo(peer) || !peer.ListeningTo(this))return;
        var rng=random ?? Random.Shared;
        if(Life.Needs.Fatigue>.75 || rng.NextDouble()>=.28+.52*Life.Needs.Exploration ||
           PickSubject(rng) is not {} prompt)return;
        bool interested=peer.Life.Needs.Fatigue<.73 &&
            peer.Thought.Recent(now).Feeling!=ThoughtFeeling.Focus &&
            peer.TopicRandom.NextDouble()<.28+.70*peer.Life.Needs.Exploration;
        var answer=interested ? peer.PickSubject(peer.TopicRandom,prompt.Topic):null;
        topicTurn=peer.topicTurn=new TopicTurn(rng.Next(3),prompt,answer,interested,.42+.16*rng.NextDouble());
        nextTopic=now+37+42*rng.NextDouble();
        peer.nextTopic=now+34+44*peer.TopicRandom.NextDouble();
    }

    private bool TopicOpen(TopicTurn turn)
    {
        if(turn.Closed)return false;
        if(!turn.Prompt.Current || turn.Answer is {Current:false} || space.Moving ||
           !space.Talking(this) || space.RoundFor(this)!=null || space.Other(this) is not {} peer ||
           peer.topicTurn!=turn || !ListeningTo(peer) || !peer.ListeningTo(this))
        {
            turn.Closed=true;
            return false;
        }
        return true;
    }

    private bool TopicResponse(int round,double now,double end)
    {
        if(topicTurn is not {} turn || round!=turn.Round)return true;
        if(!TopicOpen(turn))return false;
        if(cornerTurn==0)return true;
        return turn.Interested && now-turn.SeenAt>=turn.Delay &&
            (shownTurn==2*round+1 || now-since+.10<end);
    }

    internal PartnerTopic? Speaking(Frame body,bool right)
    {
        if(topicTurn is not {} turn || showingTurn!=2*turn.Round+cornerTurn ||
           cornerTurn<0 || right!=facing || body.Art!=7 || body!=frames.CurrentGreeting && body!=frames.Seat ||
           !TopicOpen(turn))return null;
        return cornerTurn==0 ? turn.Prompt.Topic:turn.Answer?.Topic;
    }

    partial void RememberSharedTopic(PartnerTopic topic,Walker peer,double now);

    internal void SawTopic(Frame display,double now)
    {
        if(now!=lastNow || topicTurn is not {} turn || cornerTurn is not (0 or 1) ||
           showingTurn!=2*turn.Round+cornerTurn ||
           (cornerTurn==0 ? turn.Prompt.Topic:turn.Answer?.Topic) is not {} shown ||
           display.TopicPicture!=shown.Icon || !TopicOpen(turn))return;
        // Only the actual receipt updates either speaker's own picture history.
        lastPicture=shown.Icon.Fingerprint;
        lastPictureAt=now;
        pictureGeneration=frames.Rest.Stories.Generation;
        if(!WaitingForSight)return;
        turn.SeenAt=now;
        if(turn.Interested && space.Other(this) is {} listener)
            RememberSharedTopic(turn.Prompt.Topic,listener,now);
        if(shownTurn!=showingTurn && space.Other(this) is {} peer)
        {
            shownTurn=showingTurn;
            shownAt=now-since;
            RememberExchange(peer,now);
        }
    }
}
