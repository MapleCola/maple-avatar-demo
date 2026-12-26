using System;

namespace Avatar;

internal enum ThoughtFeeling { None, Joy, Wink, Cheer, Stern, Surprise, Focus, Sleepy, Curious }
internal readonly record struct ThoughtCue(ThoughtFeeling Feeling,int Motion);

internal sealed partial class Walker
{
    // The tap owns its cold-cache wait. Do not pre-empt it or request art.
    internal bool MissingTapFace=>tapLength>0 && faceResolved && tapPicture==null;
}

// One short, local recollection. It contains only the motion and emotion,
// never an app, a window title, user input or the identity of a companion.
internal sealed partial class Thought(GreetingFrames frames)
{
    private readonly Frame?[] cells = new Frame?[6];
    private readonly Frame?[] pictures = new Frame?[6];
    private readonly bool[] reflected = new bool[6];
    private int cursor, revision = -1;
    private Slot[]? action;
    private byte[]? emoji;
    private Frame? portrait;
    private bool emotionTurn,emotionEpisode,useFaces,wasCovered;
    private ThoughtCue active, recent;
    private ThoughtFeeling previous, showing;
    private const double DreamDuration=2.2;
    private double nextSleep, asleepSince=-1, storyBegan;
    private Slot[]? sleepStory;
    private Frame? pendingDream;
    private int pendingDreamGeneration;
    private bool storyShown;
    internal int PlannedDream(double now)=>sleepStory is {Length:>0} &&
        now-storyBegan is >=0 and <DreamDuration ? sleepStory[0].Motion.Id:-1;
    internal Frame? HandFrame {get;private set;}
#if PET_QA
    internal bool FriendlyPortrait=>portrait!=null && HandFrame==null;
#endif
    internal void EndFriendly()=>Clear();
    internal void EndSleep()
    {
        if(asleepSince>=0 || pendingDream!=null)Clear();
    }
    private double began, until, next, nextReaction, rememberedUntil;
    internal ThoughtCue Recent(double now) => now<rememberedUntil ? recent : default;

    internal void Reset()
    {
        Clear();
        revision=-1;
        wasCovered=false;
        recent=default;
        previous=showing=ThoughtFeeling.None;
        began=until=rememberedUntil=next=nextReaction=nextSleep=0;
    }

    private void ReleaseCells()
    {
        if(cursor==0)return;
        foreach(var cell in cells) cell?.ReleaseImage();
        Array.Clear(cells);
        Array.Clear(pictures);
        cursor=0;
    }

    private void Clear()
    {
        ReleaseCells();
        active=default;
        reply=null;
        speaking=acknowledged=false;
        pendingTalk=null;
        HandFrame=null;
        action=null;
        emoji=null;
        portrait=null;
        emotionEpisode=false;
        asleepSince=-1;
        sleepStory=null;
        pendingDream=null;
        storyShown=false;
    }

    private ThoughtFeeling Face(Frame body,Walker actor) => body.Expression switch {
        0 when actor.Space.Plan.Automatic && actor.MissingTapFace=>frames.RequestedEmotion switch {
            "E01.0"=>ThoughtFeeling.Wink, "E02.0"=>ThoughtFeeling.Joy,
            "E05.0"=>ThoughtFeeling.Surprise, _=>ThoughtFeeling.None
        },
        1=>ThoughtFeeling.Wink, 2=>ThoughtFeeling.Joy, 4=>ThoughtFeeling.Stern,
        // Tears and a challenge have no matching glyph in the eight-emotion
        // set. Neither should inherit a different greeting from the actor.
        3 or 7=>ThoughtFeeling.None,
        5=>ThoughtFeeling.Surprise, 8 when body.Art==0=>ThoughtFeeling.Sleepy,
        9=>ThoughtFeeling.Cheer,
        _=>actor.VisibleReaction switch {
            Greeting.Smile=>ThoughtFeeling.Joy, Greeting.Wink=>ThoughtFeeling.Wink,
            Greeting.Glare=>ThoughtFeeling.Stern, Greeting.Flustered=>ThoughtFeeling.Surprise,
            Greeting.Cheer=>ThoughtFeeling.Cheer,
            _=>actor.Home.Celebrating ? ThoughtFeeling.Cheer : ThoughtFeeling.None
        }
    };

    // Every miniature has a reason to appear. Use the pose that actually
    // reached the renderer before relying on the planned activity.
    private static ThoughtCue Observe(Frame body,ThoughtFeeling face)
    {
        if(face!=ThoughtFeeling.None)return new(face,body.Art);
        return body.Art switch {
            5 or 6 =>new(ThoughtFeeling.Cheer,body.Art),
            8 or 9 =>new(ThoughtFeeling.Curious,body.Art),
            11 =>new(ThoughtFeeling.Curious,11),
            >=12 and <=32 =>new(ThoughtFeeling.Focus,body.Art),
            _=>default
        };
    }

    internal static ThoughtCue Activity(DayMode mode) => mode switch {
        DayMode.Game  =>new(ThoughtFeeling.Focus,11),
        DayMode.Video =>new(ThoughtFeeling.Focus,7),
        DayMode.Work  =>new(ThoughtFeeling.Focus,11),
        DayMode.Boss  =>new(ThoughtFeeling.Cheer,30),
        DayMode.Hunt  =>new(ThoughtFeeling.Joy,13),
        DayMode.Rest  =>new(ThoughtFeeling.Sleepy,7),
        _=>default
    };

    private static ThoughtCue Ambient(Walker actor,Frame body)
    {
        var plan=actor.Space.Plan;
        if(actor.Dozing || actor.Idle && !plan.Automatic)return new(ThoughtFeeling.Sleepy,7);
        if(plan.Automatic)
        {
            // A selected activity alone says nothing about a game outcome.
            // A passing walker has no reason to celebrate or greet the air.
            if(actor.Idle)return default;
            if(actor.WatchingVideo || actor.WatchingGame || plan.Mode==DayMode.Work)
                return new(ThoughtFeeling.Focus,actor.WatchingVideo ? 7:11);
            if(actor.Life.Current is BreakPose.Look or BreakPose.Inspect)
                return new(ThoughtFeeling.Curious,11);
            return default;
        }
        var cue=Activity(plan.Mode);
        if(cue.Feeling!=ThoughtFeeling.None)return cue;
        if(actor.InHome && actor.GroupSeated)return new(ThoughtFeeling.Curious,7);
        if(actor.Life.AtRefuge)return new(ThoughtFeeling.Joy,7);
        if(actor.Life.Current is BreakPose.Sit or BreakPose.Sprawl)return new(ThoughtFeeling.Sleepy,body.Art);
        if(actor.Life.Current is BreakPose.Look or BreakPose.Fidget || actor.Route.Platform.Window!=0)
            return new(ThoughtFeeling.Curious,11);
        return body.Art is 2 or 3 ? new(ThoughtFeeling.Joy,body.Art) : default;
    }

    private static double Interval(DayMode mode) => mode switch {
        DayMode.Work=>55, DayMode.Game=>36, DayMode.Boss=>29,
        DayMode.Hunt=>14, DayMode.Video=>23, DayMode.Rest=>31, _=>19
    };

    // Independent of movement and encounter draws. Vary the pause on each
    // occasion, rather than replaying the same six lanes around the clock.
    private static double Quiet(DayMode mode)=> (mode switch {
        DayMode.Boss=>112, DayMode.Work=>88, DayMode.Game=>72,
        DayMode.Video=>64, DayMode.Rest=>74, _=>48
    })*(.75+.65*Random.Shared.NextDouble());

    private Slot[]? Cached(int id)
    {
        if((uint)id>=Motion.All.Length)return null;
        var slots=frames.Cached(id);
        return LocalLife.ThoughtReady(slots) ? slots : null;
    }

    private Slot[]? Choose(ThoughtCue cue)
    {
        // Dream recollections can still refer to shots. While awake, a
        // combat skill or a shot isn't a substitute for a missing reaction.
        if(cue.Motion is not (10 or >=30 and <=32) && Cached(cue.Motion) is {} original)return original;
        // The seven standing/walking frames are already required for a walk.
        // Optional actions are never requested to fill an awake bubble.
        return cue.Feeling switch {
            ThoughtFeeling.Cheer => Cached(11) ?? Cached(6) ?? Cached(2),
            ThoughtFeeling.Joy or ThoughtFeeling.Wink => Cached(2),
            ThoughtFeeling.Stern or ThoughtFeeling.Focus or ThoughtFeeling.Curious => Cached(11) ?? Cached(0),
            ThoughtFeeling.Sleepy => Cached(4) ?? Cached(7) ?? Cached(0),
            _=>Cached(0)
        };
    }

    // Only inspect this walker's existing slots. In particular SeatedFace
    // would request art, whereas SeatedSlot is a read-only lookup.
    internal Frame? Portrait(Frame body,ThoughtFeeling feeling)
    {
        Frame? Valid(Frame? candidate,int expression) =>
            candidate is {Walkable:true,Art:0 or 6 or 7} && candidate.Expression==expression &&
            candidate.Fingerprint!=frames.Cached(candidate.Art)[0].Frame?.Fingerprint &&
            IndoorPortrait.Tile(candidate)!=null ? candidate:null;
        Frame? Pick(Greeting kind,int expression)
        {
            var sitting=frames.SeatedSlot(kind)?.Frame;
            var standing=frames.Slots[(int)kind].Frame;
            return Valid(body,expression) ??
                (body.Art is 4 or 7 ? Valid(sitting,expression) ?? Valid(standing,expression)
                                    : Valid(standing,expression) ?? Valid(sitting,expression));
        }
        return feeling switch {
            ThoughtFeeling.Joy=>Pick(Greeting.Smile,2),
            ThoughtFeeling.Wink=>Pick(Greeting.Wink,1),
            ThoughtFeeling.Cheer=>Pick(Greeting.Cheer,9) ?? Pick(Greeting.Smile,2),
            ThoughtFeeling.Stern=>Pick(Greeting.Glare,4),
            ThoughtFeeling.Surprise=>Pick(Greeting.Flustered,5),
            ThoughtFeeling.Sleepy=>(body.Art==0 ? Valid(body,8):null) ?? Valid(frames.Expressions[1].Frame,6) ??
                Valid(frames.Expressions[2].Frame,6) ?? Valid(frames.Expressions[0].Frame,6),
            _=>null
        };
    }

    private void Content(Frame body,bool faces)
    {
        ReleaseCells();
        useFaces=faces;
        portrait=emotionEpisode && faces ? Portrait(body,active.Feeling):null;
        emoji=portrait!=null ? IndoorPortrait.Tile(portrait) :
            emotionEpisode ? DeviceEmoji.Get(active.Feeling):null;
        action=emoji==null ? Choose(active):null;
    }

    // Each speaker has at most one short response. Never turn an absent
    // hand into an animation, a dream, a borrowed face or a text glyph.
    private Frame Friendly(Frame body,ThoughtFeeling cue,double now,bool right,bool faces)
    {
        next=Math.Max(next,now+5);
        nextReaction=Math.Max(nextReaction,now+4.6);
        if(cue==ThoughtFeeling.None){Clear();return body;}
        bool hand=DeviceEmoji.IsHand(cue);
        if(!hand)
        {
            recent=new(cue,body.Art);
            rememberedUntil=now+24;
        }
        if(active.Feeling!=cue || !hand && (useFaces!=faces ||
           portrait!=null && portrait!=Portrait(body,cue)))
        {
            Clear();
            active=new(cue,body.Art);
            useFaces=faces;
            portrait=!hand && faces ? Portrait(body,cue):null;
            emoji=portrait!=null ? IndoorPortrait.Tile(portrait) : DeviceEmoji.Get(cue);
        }
        if(emoji==null)return body;
        var cell=Render(body,null,-1,false,right,BubbleSite.Above(body,false),speech:!hand);
        HandFrame=hand && cell!=body ? cell:null;
        return cell;
    }

    // An uninterrupted sleep can have several short, well separated dreams.
    // A glance or press ends the clip without resetting its quiet interval.
    private Frame Sleeping(Walker actor,Frame body,double now,BubbleSite? seat,bool right)
    {
        if(asleepSince<0 || now<asleepSince)
        {
            Clear();
            asleepSince=now;
        }
        if(sleepStory!=null && now-storyBegan>=DreamDuration)
        {
            ReleaseCells();
            sleepStory=null;
            if(!storyShown)nextSleep=now+8+Random.Shared.NextDouble()*8;
        }
        if(sleepStory==null)
        {
            double ready=Math.Max(asleepSince+.85,nextSleep);
            if(now<ready)return body;
            // Friends settling together can keep sleeping quietly. Do not
            // light a row of dreams at once in the same small room.
            for(int i=0;i<MeetingSpace.MaxPets;i++)
                if(actor.Space.At(i) is {} peer && peer!=actor &&
                    peer.Route.Platform.Work==actor.Route.Platform.Work &&
                    peer.Thought.PlannedDream(now)>=0)
                {
                    bool close=Math.Abs(peer.X-actor.X)<4*(peer.Route.Radius+actor.Route.Radius);
                    if(!close && now-peer.Thought.storyBegan>=.95)continue;
                    nextSleep=now+(close ? 7+Random.Shared.NextDouble()*17:2.6+Random.Shared.NextDouble()*9);
                    return body;
                }
            sleepStory=actor.Life.PickDream(frames,DayMode.Rest,Recent(now),actor,now);
            storyShown=false;
            // Preserve the first pose even when the host skipped a few ticks.
            storyBegan=Math.Max(ready,now-.1);
        }
        var result=sleepStory!=null && DreamShot.At(sleepStory,now-storyBegan) is {} shot
            ? Render(body,shot.Picture,shot.Id,true,right && shot.Id==DreamLoot.MotionId,
                seat??BubbleSite.Above(body,true),shot:shot) : body;
        if(result==body)
        {
            ReleaseCells();
            sleepStory=null;
            if(!storyShown)nextSleep=now+8+Random.Shared.NextDouble()*8;
        }
        else if(!storyShown)pendingDream=result;
        return result;
    }

    // Called after all walkers have moved and any covered bubbles have
    // been withdrawn. Merely composing an image never consumes a memory.
    internal void ConfirmDream(Walker actor,Frame display,double now)
    {
        if(pendingTalk==display && actor.Thought==this && now==talkAt)
        {
            pendingTalk=null;
            acknowledged=true;
            if(speaking)actor.SawTopic(display,now);
            // Queue latency is bounded separately. Only a confirmed first
            // display starts the visible lifetime, never later animation cells.
            else if(reply is {} shown)reply=shown with {Since=now};
            return;
        }
        if(display!=pendingDream || display.DreamArt<0 || actor.Thought!=this ||
           display.DreamArt==DreamLoot.MotionId &&
               (pendingDreamGeneration!=frames.Rest.Stories.Generation || DreamLoot.ItemId(frames,display)<0) ||
           !SleepFaces.IsSleeping(display.Body) || SleepFaces.Identify(frames.Rest,display.Body)<=0)return;
        pendingDream=null;
        if(actor.Life.Current==BreakPose.Nap)
            actor.Life.ConfirmNapDream(display,actor,now);
        else if(sleepStory!=null && !storyShown && actor.RestSleeping &&
                now>=storyBegan && now-storyBegan<DreamDuration)
        {
            storyShown=true;
            actor.Life.RecordDream(display,actor,now);
            nextSleep=now+45+Random.Shared.NextDouble()*40;
        }
    }

    internal Frame Show(Walker actor,Frame body,double now,bool faceRight,BubbleSite? seat=null,
        bool allowDream=true)
    {
        pendingDream=null;
        // The same icon can be re-pinned or survive a catalog refresh before
        // the host acknowledges this drawing. Only this generation may count.
        pendingDreamGeneration=frames.Rest.Stories.Generation;
        pendingTalk=null;
        var plan=actor.Space.Plan;
        if(revision!=plan.Revision || now<began)
        {
            // A valid direct request can precede the very first painted tick.
            if(revision!=-1 || reply==null)Reset();
            revision=plan.Revision;
            emotionTurn=(actor.Lane&1)!=0;
            next=now+(plan.Automatic ? Quiet(plan.Mode)*.5 :
                (plan.Mode==DayMode.Work ? 14 : 1.7)+actor.Lane*2.31);
        }
        // Do not replay an overdue ambient thought when a window uncovers
        // several walkers at once. Each keeps its own clock and any future
        // deadline. A direct reply or gesture never waits on this timer.
        bool covered=actor.Occluded || actor.PassingBehind || actor.PartialCover!=0;
        if(plan.Automatic && wasCovered && !covered && now>=next)
            next=now+Quiet(plan.Mode)*.5;
        wasCovered=covered;
        if(body.Body.Expression is 3 or 7)
        {
            // Don't keep an old offer as the latest reaction just because
            // the new response has no matching symbol.
            recent=default;
            rememberedUntil=0;
        }
        bool sleeping=(actor.RestSleeping || actor.Life.Current==BreakPose.Nap) &&
            SleepFaces.IsSleeping(body.Body) && SleepFaces.Identify(frames.Rest,body.Body)>0;
        if(!body.Walkable || (actor.InHome ? !actor.GroupSeated || seat==null :
              seat==null && !DreamBubble.Fits(body.Body)) ||
            !allowDream && (sleeping || body.DreamArt>=0) ||
            actor.Options.Lifestyle==Intensity.Off || covered ||
            actor.PointerDown || actor.FinishingDrop || actor.Checking ||
           actor.Space.Moving && !actor.KeepsHandDuringDrag || actor.PointerJumping || actor.LedgeEngaged ||
           actor.Reaction!=null && actor.VisibleReaction==null ||
           plan.Automatic && (actor.AwaitingLanding || body.Expression==13 || body!=body.Body && body.DreamArt<0) ||
           // Only a short nap supplies an already decorated body. Longer
           // rest always composes from this tick's bare sleeping posture.
           body.DreamArt>=0 && (!sleeping || actor.InTransit || actor.Life.Current!=BreakPose.Nap ||
               body.DreamArt==DreamLoot.MotionId && DreamLoot.ItemId(frames,body)<0))
        {
            Clear();
            return body.Body;
        }
        if(reply!=null && (body!=body.Body || actor.Life.Current==BreakPose.Nap ||
            actor.RestSleeping || actor.Reaction!=null || DeviceEmoji.IsHand(actor.FriendlyMark)))CancelReply();
        if(actor.RestSleeping && body==body.Body && sleeping && !actor.InTransit)
            return Sleeping(actor,body,now,seat,faceRight);
        if(asleepSince>=0)
        {
            Clear();
            next=Math.Max(now+8,next);
        }
        if(body!=body.Body || actor.Life.Current==BreakPose.Nap)
        {
            bool flip=faceRight && body.DreamArt==DreamLoot.MotionId;
            if(body.DreamStage is {} shot && (flip || seat!=null && body.Bubble!=seat.Value))
            {
                if(active.Feeling!=ThoughtFeeling.None)Clear();
                var result=Render(body.Body,shot.Picture,shot.Id,true,flip,seat??body.Bubble,shot:shot);
                if(result.DreamArt>=0)pendingDream=result;
                return result;
            }
            Clear();
            if(body.DreamArt>=0)pendingDream=body;
            return actor.InHome && body.DreamArt<0 ? body.Body:body;
        }
        if(reply is {} offered)
            return ReplyImage(offered,actor,body,now,faceRight,seat??BubbleSite.Above(body,false));
        if(actor.Reaction!=null && actor.Speaking(body,faceRight) is {} topic)
            return Talk(actor,body,topic,now,faceRight,seat??BubbleSite.Above(body,false));
        if(speaking)Clear();
        var face=Face(body,actor);
        // A painted expression already answers the other walker. A missing
        // expression on a neutral body can still use that pet's own portrait.
        // Hands convey a separate piece of information and must stay visible.
        if(!DeviceEmoji.IsHand(actor.FriendlyMark) && (body.Expression==3 ||
            plan.Automatic && (body.Expression!=0 || actor.Life.Burst ||
                actor.Life.Current is BreakPose.Tap or BreakPose.Restore)))
        {
            if(face!=ThoughtFeeling.None && body.Expression!=0)
            {
                recent=new(face,body.Art);
                rememberedUntil=now+24;
            }
            showing=face;
            Clear();
            return body;
        }
        if(actor.Reaction!=null && actor.Space.RoundFor(actor)!=null)
        {
            // Offers and refusals can precede the first expression load
            // or get a duplicate neutral frame, standing as well as seated.
            var mark=actor.FriendlyMark;
            if(mark==ThoughtFeeling.None && body.Expression==0)mark=Face(body,actor);
            return Friendly(body,mark,now,faceRight,plan.UseFaceEmotes);
        }
        var observed=Observe(body,face);
        if(observed.Feeling!=ThoughtFeeling.None)
        {
            recent=observed;
            rememberedUntil=now+24;
        }
        if(actor.InTransit)
        {
            Clear();
            return body;
        }
        if(now>=until || face!=ThoughtFeeling.None && active.Feeling!=face)Clear();
        bool fresh=showing!=face;
        showing=face;
        // A continuous smile is one reaction. Keep the rare, already
        // distinctive body poses legible without a second symbol over them.
        bool respond=face!=ThoughtFeeling.None && (plan.Automatic ?
            fresh && (actor.MissingTapFace || now>=nextReaction && (face!=previous || now>=next)) :
            now>=nextReaction);
        bool idleTurn=active.Feeling==ThoughtFeeling.None && now>=next &&
            (!plan.Automatic || face==ThoughtFeeling.None && !actor.Touching);
        if(respond || idleTurn)
        {
            var cue=respond || !plan.Automatic && plan.Mode==DayMode.Free &&
                observed.Feeling!=ThoughtFeeling.None ? observed : Ambient(actor,body);
            if(plan.Automatic && !respond && (cue.Feeling==ThoughtFeeling.None ||
                cue.Feeling==previous && Random.Shared.NextDouble()<.55))
            {
                next=now+Quiet(plan.Mode)*.5;
                return body;
            }
            if(cue.Feeling!=ThoughtFeeling.None)
            {
                Clear();
                active=cue;
                // Freeze the content for this episode. A newly available
                // device glyph must not replace a motion halfway through it.
                emotionEpisode=plan.Automatic || respond || emotionTurn;
                Content(body,plan.UseFaceEmotes);
                if(!respond)emotionTurn=!emotionTurn;
                began=now;
                if(plan.Automatic)
                {
                    previous=cue.Feeling;
                    until=now+.86+Random.Shared.NextDouble()*.56;
                    next=now+Quiet(plan.Mode);
                    nextReaction=now+(plan.Mode is DayMode.Work or DayMode.Game or DayMode.Boss ? 20 : 11)
                        +Random.Shared.NextDouble()*8;
                }
                else
                {
                    until=now+(plan.Mode is DayMode.Work or DayMode.Game or DayMode.Boss ? 1.45 : 2.1);
                    // Keep the legacy manual sequence staggered across lanes.
                    next=now+Interval(plan.Mode);
                    if(respond)nextReaction=now+(plan.Mode is DayMode.Work or DayMode.Game ? 13 : 4.6);
                }
            }
        }
        if(active.Feeling==ThoughtFeeling.None)return body;
        // A fresh expression frame can carry a different outfit even
        // though the numeric emotion and the walker's lane did not change.
        if(emotionEpisode && (useFaces!=plan.UseFaceEmotes ||
           portrait!=null && portrait!=Portrait(body,active.Feeling)))Content(body,plan.UseFaceEmotes);
        var miniature=emoji!=null ? null : action!=null ? action[(int)((now-began)/.32)%action.Length].Frame :
            !plan.Automatic && body.Art is >=0 and <=9 or 11 ? body:null;
        if(emoji==null && (miniature is not {Art:>=0} || plan.Automatic && miniature.Art==body.Art))
        {
            Clear();
            return body;
        }
        return Render(body,miniature,miniature?.Art??-1,false,emoji!=null && faceRight,
            seat??BubbleSite.Above(body,false),awake:true);
    }

    private Frame Render(Frame body,Frame? miniature,int motion,bool dream,bool flip,BubbleSite site,
        bool awake=false,DreamShot? shot=null,bool speech=false)
    {
        for(int i=0;i<cells.Length;i++)
            if(cells[i] is {} cell && cell.Body==body && cell.Bubble==site &&
                cell.ThoughtArt==motion && cell.DreamStage==shot && (cell.DreamArt>=0)==dream &&
                cell.Speech==speech && pictures[i]==miniature && reflected[i]==flip)return cell;

        int index=cursor++%cells.Length;
        cells[index]?.ReleaseImage();
        pictures[index]=miniature;
        reflected[index]=flip;
        var result=emoji!=null
            ? DreamBubble.Emoji(body,active.Feeling,emoji,flip,site,portrait,speech)
            : DreamBubble.Compose(body,miniature!,motion,dream,site,awake,shot,flip,speech);
        cells[index]=result==body ? null:result;
        return result;
    }
}
