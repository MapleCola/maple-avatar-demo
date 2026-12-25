using System;

namespace Avatar;

internal enum ThoughtFeeling { None, Joy, Wink, Cheer, Stern, Surprise, Focus, Sleepy, Curious }
internal readonly record struct ThoughtCue(ThoughtFeeling Feeling,int Motion);

// One short, local recollection. It contains only the motion and emotion,
// never an app, a window title, user input or the identity of a companion.
internal sealed class Thought(GreetingFrames frames)
{
    private readonly Frame?[] cells = new Frame?[6];
    private readonly Frame?[] pictures = new Frame?[6];
    private readonly bool[] reflected = new bool[6];
    private int cursor, revision = -1;
    private Slot[]? action;
    private byte[]? emoji;
    private Frame? portrait;
    private bool emotionTurn,emotionEpisode,useFaces;
    private ThoughtCue active, recent;
    private double began, until, next, nextReaction, rememberedUntil;
    internal ThoughtCue Recent(double now) => now<rememberedUntil ? recent : default;

    internal void Reset()
    {
        Clear();
        revision=-1;
        recent=default;
        began=until=rememberedUntil=next=nextReaction=0;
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
        action=null;
        emoji=null;
        portrait=null;
        emotionEpisode=false;
    }

    private static ThoughtFeeling Face(Frame body,Walker actor) => body.Expression switch {
        1=>ThoughtFeeling.Wink, 2=>ThoughtFeeling.Joy, 4=>ThoughtFeeling.Stern,
        5=>ThoughtFeeling.Surprise, 9=>ThoughtFeeling.Cheer,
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
            10 =>new(ThoughtFeeling.Joy,10),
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
        if(actor.Dozing || actor.Idle)return new(ThoughtFeeling.Sleepy,7);
        var cue=Activity(actor.Space.Plan.Mode);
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

    private Slot[]? Cached(int id)
    {
        if((uint)id>=Motion.All.Length)return null;
        var slots=frames.Cached(id);
        return LocalLife.ThoughtReady(slots) ? slots : null;
    }

    private Slot[]? Choose(ThoughtCue cue)
    {
        if(Cached(cue.Motion) is {} original)return original;
        // The seven standing/walking frames are already required for a walk.
        // Optional actions are never requested to fill an awake bubble.
        return cue.Feeling switch {
            ThoughtFeeling.Cheer => Cached(13) ?? Cached(6) ?? Cached(2),
            ThoughtFeeling.Joy or ThoughtFeeling.Wink => Cached(10) ?? Cached(2),
            ThoughtFeeling.Stern or ThoughtFeeling.Focus or ThoughtFeeling.Curious => Cached(11) ?? Cached(0),
            ThoughtFeeling.Sleepy => Cached(4) ?? Cached(7) ?? Cached(0),
            _=>Cached(0)
        };
    }

    // Only inspect this walker's existing slots. In particular SeatedFace
    // would request art, whereas SeatedSlot is a read-only lookup.
    private Frame? Portrait(Frame body,ThoughtFeeling feeling)
    {
        static Frame? Valid(Frame? candidate,int expression) =>
            candidate is {Walkable:true,Art:0 or 6 or 7} && candidate.Expression==expression &&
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
            ThoughtFeeling.Wink=>Pick(Greeting.Wink,1) ?? Pick(Greeting.Smile,2),
            ThoughtFeeling.Cheer=>Pick(Greeting.Cheer,9) ?? Pick(Greeting.Smile,2),
            ThoughtFeeling.Stern or ThoughtFeeling.Focus=>Pick(Greeting.Glare,4),
            ThoughtFeeling.Surprise or ThoughtFeeling.Curious=>Pick(Greeting.Flustered,5),
            ThoughtFeeling.Sleepy=>Valid(frames.Expressions[1].Frame,6) ??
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

    internal Frame Show(Walker actor,Frame body,double now,bool faceRight,BubbleSite? seat=null)
    {
        var plan=actor.Space.Plan;
        if(revision!=plan.Revision || now<began)
        {
            Reset();
            revision=plan.Revision;
            emotionTurn=(actor.Lane&1)!=0;
            next=now+(plan.Mode==DayMode.Work ? 14 : 1.7)+actor.Lane*2.31;
        }
        if(!body.Walkable || (actor.InHome ? !actor.GroupSeated || seat==null : !DreamBubble.Fits(body.Body)) ||
            actor.Options.Lifestyle==Intensity.Off || actor.Occluded || actor.PassingBehind ||
            actor.PartialCover!=0 || actor.PointerDown || actor.FinishingDrop || actor.Checking ||
            actor.Space.Moving || actor.Reaction!=null && actor.VisibleReaction==null)
        {
            Clear();
            return body.Body;
        }
        if(body!=body.Body || actor.Life.Current==BreakPose.Nap)
        {
            if(actor.InHome && body.DreamPicture is {} picture && seat is {} beside)
            {
                if(active.Feeling!=ThoughtFeeling.None)Clear();
                return Render(body.Body,picture,body.DreamArt,true,false,beside);
            }
            Clear();
            return actor.InHome ? body.Body:body;
        }
        var face=Face(body,actor);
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
        bool respond=face!=ThoughtFeeling.None && now>=nextReaction;
        if(respond || active.Feeling==ThoughtFeeling.None && now>=next)
        {
            var cue=respond || plan.Mode==DayMode.Free && observed.Feeling!=ThoughtFeeling.None ?
                observed : Ambient(actor,body);
            if(cue.Feeling!=ThoughtFeeling.None)
            {
                Clear();
                active=cue;
                // Freeze the content for this episode. A newly available
                // device glyph must not replace a motion halfway through it.
                emotionEpisode=respond || emotionTurn;
                Content(body,plan.UseFaceEmotes);
                if(!respond)emotionTurn=!emotionTurn;
                began=now;
                until=now+(plan.Mode is DayMode.Work or DayMode.Game or DayMode.Boss ? 1.45 : 2.1);
                // Keep the stagger between neighbours after the first round.
                // A different period per lane would bring their bubbles back
                // into sync and leave the last pet with fewer visible thoughts.
                next=now+Interval(plan.Mode);
                if(respond)nextReaction=now+(plan.Mode is DayMode.Work or DayMode.Game ? 13 : 4.6);
            }
        }
        if(active.Feeling==ThoughtFeeling.None)return body;
        // A fresh expression frame can carry a different outfit even
        // though the numeric emotion and the walker's lane did not change.
        if(emotionEpisode && (useFaces!=plan.UseFaceEmotes ||
           portrait!=null && portrait!=Portrait(body,active.Feeling)))Content(body,plan.UseFaceEmotes);
        var miniature=emoji!=null ? null : action==null ? body : action[(int)((now-began)/.32)%action.Length].Frame;
        if(emoji==null && miniature is not {Art:>=0}){Clear();return body;}
        return Render(body,miniature,miniature?.Art??-1,false,emoji!=null && faceRight,
            seat??BubbleSite.Above(body,false));
    }

    private Frame Render(Frame body,Frame? miniature,int motion,bool dream,bool flip,BubbleSite site)
    {
        for(int i=0;i<cells.Length;i++)
            if(cells[i] is {} cell && cell.Body==body && cell.Bubble==site &&
                pictures[i]==miniature && reflected[i]==flip)return cell;

        int index=cursor++%cells.Length;
        cells[index]?.ReleaseImage();
        pictures[index]=miniature;
        reflected[index]=flip;
        var result=emoji!=null
            ? DreamBubble.Emoji(body,active.Feeling,emoji,flip,site,portrait)
            : DreamBubble.Compose(body,miniature!,motion,dream,site);
        cells[index]=result==body ? null:result;
        return result;
    }
}
