using System;

namespace Avatar;

// A plan is sampled once per decision. It has an optional cue, a main
// action and an optional response. Only a completed plan changes the next choice.
internal sealed partial class LocalLife
{
    public Action? PrepareMore { get; set; }
    public bool Restoring=>Current is BreakPose.Sit or BreakPose.Sprawl or BreakPose.Nap or BreakPose.Restore;
    private int dreamCooldown, lastDream=-1, priorDream=-1, lastAction=-1, priorAction=-1;
    private const int StarterDreams=3;
    private int dreamGoal=StarterDreams;
    private bool dreamShown;
    // Start with three visually different short clips, then expand as used.
    private static ReadOnlySpan<int> DreamMotions=>[41,5,30,35,36,40,32,38,33,39,34,37,31];
    // Take one sample per clip. A mid-swing change must not replay a frame
    // or truncate the last frame. The next clip adopts the new pace.
    private double animation=1;
    private double trailUntil, turnAt, span, leadEnd, replyLength;
    private bool changed, turnBack;
    private Frame? lead, reply;
    private (GreetingFrames Faces,Greeting Mood)? sittingReply;
    private Slot[]? detail, alternate;
    private BreakPose? completed;
    private Greeting? previousReply;
    private readonly DreamBubble dream=new();
    internal bool AtRefuge=>atRefuge;
    internal static bool ThoughtReady(Slot[] slots)=>Usable(slots);

    private void ResetScenes()
    {
        completed=null;
        previousReply=null;
        lastAction=priorAction=lastDream=priorDream=-1;
        dreamGoal=StarterDreams;
        trailUntil=dreamCooldown=0;
        changed=false;
        observed=null;
        Release(ref alternate);
    }

    private static void Release(ref Slot[]? slots)
    {
        if(slots!=null)foreach(var slot in slots)slot.Frame?.ReleaseImage();
        slots=null;
    }

    private void Finish(Walker actor,GreetingFrames faces)
    {
        completed=Current;
        Needs.Finished(Current!.Value);
        Release(ref alternate);
        if(actor.CanWalk && (Current is BreakPose.Inspect or BreakPose.Restore or BreakPose.Wink ||
            random.NextDouble()<.18*Needs.Exploration) && Usable(faces.Cached(3))) {
            alternate=faces.Cached(3);
            trailUntil=actor.Walked+125+random.NextDouble()*480;
        }
    }

    public Frame? WalkingFrame(int index,double distance,Intensity level)
    {
        if(alternate==null)return null;
        if(level==Intensity.Off || distance>trailUntil){ Release(ref alternate);return null; }
        return alternate[index].Frame;
    }

    // Reservoir selection among already available whole clips. Avoid the last
    // two variants without forcing a cycle or a fixed sequence of weapon poses.
    private Slot[]? Pick(GreetingFrames faces,int from,int to)
    {
        Slot[]? result=null;
        double total=0;
        for(int id=from;id<=to;id++) {
            var group=faces.Cached(id);
            if(!Usable(group))continue;
            double weight=id==lastAction?.015:id==priorAction?.26:1;
            total+=weight;
            if(random.NextDouble()*total<weight)result=group;
        }
        if(result!=null){ priorAction=lastAction; lastAction=result[0].Motion.Id; }
        return result;
    }

    internal Slot? NextDreamFrame(GreetingFrames faces)
    {
        var body=faces.Cached(4);
        if(!Usable(body) || !DreamBubble.Fits(body[0].Frame!))return null;
        Slot? candidate=null;
        int ready=0;
        foreach(int id in DreamMotions) {
            if(!Viable(faces.Cached(id),out var missing))continue;
            if(missing!=null)candidate??=missing;
            else if(++ready>=dreamGoal)return null;
        }
        return candidate;
    }

    private static bool HasDream(GreetingFrames faces)
    {
        foreach(int id in DreamMotions)if(Usable(faces.Cached(id)))return true;
        return false;
    }

    // The recent visible reaction has priority over an older completed break.
    // No pose requests or decisions about future encounters are made here.
    private ThoughtCue Recollection(Walker actor,double now)
    {
        var observed=actor.Thought.Recent(now);
        if(observed.Feeling!=ThoughtFeeling.None)return observed;
        var mode=Thought.Activity(actor.Space.Plan.Mode);
        if(mode.Feeling!=ThoughtFeeling.None)return mode;
        return completed switch {
            BreakPose.Swing or BreakPose.Tap=>new(ThoughtFeeling.Focus,13),
            BreakPose.Wink=>new(ThoughtFeeling.Wink,0),
            BreakPose.Smile or BreakPose.Restore=>new(ThoughtFeeling.Joy,10),
            BreakPose.Bounce=>new(ThoughtFeeling.Cheer,6),
            BreakPose.Inspect or BreakPose.Look=>new(ThoughtFeeling.Curious,11),
            _=>new(ThoughtFeeling.Sleepy,7)
        };
    }

    internal Slot[]? PickDream(GreetingFrames faces,DayMode mode,ThoughtCue memory)
    {
        Slot[]? choice=null;
        int best=int.MinValue, ties=0;
        foreach(int id in DreamMotions) {
            var group=faces.Cached(id);
            if(!Usable(group))continue;
            int score=DreamBubble.Relevance(id,mode,memory)-(id==lastDream?100:id==priorDream?1:0);
            if(score>best){best=score;ties=1;choice=group;}
            else if(score==best && random.Next(++ties)==0)choice=group;
        }
        return choice;
    }

    private void ChooseReply(GreetingFrames faces,Greeting mood,double chance)
    {
        if(random.NextDouble()>chance)return;
        if(previousReply==mood && random.NextDouble()<.72) {
            if(mood==Greeting.Flustered)return;
            mood=mood==Greeting.Wink?Greeting.Smile:Greeting.Wink;
        }
        if(Current==BreakPose.Sit)sittingReply=(faces,mood);
        else if(faces.Slots[(int)mood].Frame is {Walkable:true} f)reply=f;
        else return;
        previousReply=mood;
        replyLength=(mood==Greeting.Wink?.48:.64)+.42*random.NextDouble();
        duration+=replyLength;
    }

    private void Sequence(BreakPose chosen,GreetingFrames faces,bool lively,bool atEdge,Walker actor,double now)
    {
        double curiosity=Needs.Curiosity, fatigue=Needs.Fatigue;
        turnAt=.63+.74*random.NextDouble();
        turnBack=random.NextDouble()<.28+.34*curiosity;
        span=.48+.26*random.NextDouble()+.12*fatigue;
        bool playful=random.NextDouble()<.26+.33*Needs.Exploration;
        var content=playful?Greeting.Wink:Greeting.Smile;
        switch(chosen)
        {
            case BreakPose.Inspect:
                locked=true;
                if(nearFrame)lookRight=frameOnRight;
                if(atEdge)tapTarget=observed;
                detail=faces.Cached(11);
                span=.64+.6*random.NextDouble();
                duration=intro+span+.28+random.NextDouble()*.84;
                ChooseReply(faces,changed||curiosity>.69?Greeting.Flustered:content,.83);
                break;
            case BreakPose.Sprawl:
                locked=true;
                detail=faces.Cached(4);
                duration=intro+2.25+2.4*fatigue+random.NextDouble()*1.9;
                ChooseReply(faces,Greeting.Smile,.50);
                break;
            case BreakPose.Restore:
                locked=true;
                detail=faces.Cached(10);
                span=.87+.58*random.NextDouble();
                duration=intro+span+.27+random.NextDouble()*.5;
                ChooseReply(faces,content,.91);
                break;
            case BreakPose.Nap:
                locked=true;
                detail=faces.Rest.ProneEyes[1] is { Frame:{IsSample:true} } closed
                    ? [closed]:faces.Cached(4);
                dreamShown=false;
                var memory=Recollection(actor,now);
                if(PickDream(faces,actor.Space.Plan.Mode,memory) is {} story)
                    dream.Begin(detail[0].Frame!,story);
                duration=intro+3.35+random.NextDouble()*1.85+fatigue;
                dreamCooldown=6+random.Next(6);
                ChooseReply(faces,random.NextDouble()<.32?Greeting.Flustered:Greeting.Smile,.82);
                break;
            case BreakPose.Sit:
                if(!afterSwing)ChooseReply(faces,content,lively?.5:.3);
                break;
            case BreakPose.Tap:
                if(Usable(faces.Cached(11)) && random.NextDouble()<.38+.46*curiosity)
                    lead=faces.Cached(11)[0].Frame;
                ChooseReply(faces,random.NextDouble()<.42+.28*curiosity?Greeting.Flustered:content,.85);
                break;
            case BreakPose.Swing:
                ChooseReply(faces,content,lively?.74:.46);
                break;
            case BreakPose.Fidget:
                ChooseReply(faces,content,.41);
                break;
            case BreakPose.Look:
                if(nearFrame)lookRight=frameOnRight;
                ChooseReply(faces,changed||atEdge?Greeting.Flustered:content,changed?.74:.38);
                break;
            case BreakPose.Stand:
                if(Usable(faces.Cached(1)) && random.NextDouble()<.72)detail=faces.Cached(1);
                break;
        }
        if(lead!=null) {
            leadEnd=.38+.36*random.NextDouble();
            intro+=leadEnd;
            duration+=leadEnd;
        }
        if(chosen is BreakPose.Swing or BreakPose.Tap) {
            beat=span+.14+.2*random.NextDouble();
            duration=intro+tail+beat*(taps-1)+span+.14+.28*random.NextDouble()+replyLength;
        }
        changed=false;
    }

    // Retime the artwork inside its original real-time window. The pause,
    // chance of the next decision, jump physics and encounter clock do not move.
    private void FitClip(BreakPose kind,double scale)
    {
        animation=scale;
        double end=duration-replyLength;
        if(kind is BreakPose.Swing or BreakPose.Tap or BreakPose.Inspect or BreakPose.Restore) {
            int n=kind is BreakPose.Tap ? taps : 1;
            // Slow gestures can borrow some of the lead-in and settling time.
            double oldGap=n==2 ? beat-span : 0;
            double space=end-intro;
            double need=(span*n+oldGap)/scale;
            double take=Math.Min(Math.Max(0,need+.16-space),Math.Max(0,intro-leadEnd-.13));
            intro-=take;
            space+=take;
            double gap=n==2 ? Math.Clamp(oldGap/scale,.12,.36) : 0;
            span=Math.Min(span/scale,(space-gap-.16)/n);
            beat=span+gap;
            if(kind is BreakPose.Inspect or BreakPose.Restore)
                tail=Math.Min(tail,space-span);
        }
        if(kind==BreakPose.Sit && afterSwing)
            span=Math.Min(span/scale,tail-.35);
        if(replyLength>0) {
            double available=duration-intro-(kind switch {
                BreakPose.Swing or BreakPose.Tap=>span+beat*(taps-1)+.13,
                BreakPose.Inspect or BreakPose.Restore=>span+tail,
                BreakPose.Sit or BreakPose.Nap or BreakPose.Sprawl=>1.6+tail,
                BreakPose.Fidget=>.84,
                _=>.32
            });
            replyLength=Math.Clamp(replyLength/scale,.38,Math.Max(.38,available));
        }
        turnAt/=scale;
    }

    private Performance? Detail(double x,Pose pose,double t,double left)
    {
        if(detail==null || t<0 || left<tail)return null;
        var facing=pose with {Right=lookRight};
        if(Current==BreakPose.Nap) {
            var basePose=detail[0].Frame;
            var bubble=t>.50 && left>.66 ? dream.Picture((t-.50)*animation) : null;
            if(bubble!=null && !dreamShown) {
                // A nap interrupted before the bubble appears consumes no history or budget.
                dreamShown=true;
                priorDream=lastDream;
                lastDream=bubble.DreamArt;
                dreamGoal=Math.Min(DreamMotions.Length,dreamGoal+1);
            }
            return new(x,0,facing,bubble??basePose,false,true);
        }
        if(Current is BreakPose.Inspect or BreakPose.Restore && t>=span)return null;
        int index=Current==BreakPose.Stand ? MotionV4.Stand(t*animation*1000) :
            Math.Min(detail.Length-1,(int)(detail.Length*t/span));
        return new(x,0,facing,detail[index].Frame,false,true);
    }
}
