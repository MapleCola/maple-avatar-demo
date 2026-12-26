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
    // Keep the wake-up reply outside the two 1.1 s dream cycles, even at
    // the slowest manual tempo. A real interruption still ends the nap.
    private const double DreamStart=.50, DreamEnd=2.70, WakeBuffer=.66;
    private const double NapMinimum=DreamEnd+WakeBuffer;
    private int dreamGoal=StarterDreams;
    private bool dreamShown;
    // Start with three visually different short clips, then expand as used.
    private static ReadOnlySpan<int> DreamMotions=>[41,5,30,35,36,40,32,38,33,39,34,37,31];
    // Take one sample per clip. A mid-swing change must not replay a frame
    // or truncate the last frame. The next clip adopts the new pace.
    private double animation=1;
    private double trailUntil, turnAt, span, leadEnd, replyLength;
    private bool changed, turnBack;
    private Frame? lead, reply, sleepingBody;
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
        lastAction=priorAction=-1;
        ClearDreamHistory();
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

    private void EndNap()
    {
        dream.End();
        plannedNap=-1;
        // The slot may already have changed. Release the original sleeper.
        sleepingBody?.ReleaseImage();
        sleepingBody=null;
        detail=null;
    }

    // Layout can hide the cloud or draw it again at a different site.
    // Count only the first surviving dream on the still-current sleeper.
    internal void ConfirmNapDream(Frame display,Walker? actor=null,double now=0)
    {
        if(Current!=BreakPose.Nap || dreamShown || display.DreamArt<0 ||
            display.DreamPicture==null || display.Body!=sleepingBody || !SleepFaces.IsSleeping(display.Body))return;
        dreamShown=true;
        RecordDream(display,actor,now);
        dreamGoal=Math.Min(DreamMotions.Length,dreamGoal+1);
    }

    private void Finish(Walker actor,GreetingFrames faces)
    {
        completed=Current;
        Needs.Finished(Current!.Value);
        Release(ref alternate);
        bool automatic=actor.Space.Plan.Automatic;
        if(actor.CanWalk && (automatic ? Current==BreakPose.Inspect :
            Current is BreakPose.Inspect or BreakPose.Restore or BreakPose.Wink ||
            random.NextDouble()<.18*Needs.Exploration) && Usable(faces.Cached(3))) {
            alternate=faces.Cached(3);
            trailUntil=actor.Walked+(automatic ? 55+random.NextDouble()*105 : 125+random.NextDouble()*480);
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
            BreakPose.Smile or BreakPose.Restore=>new(ThoughtFeeling.Joy,actor.Space.Plan.Automatic?0:10),
            BreakPose.Bounce=>new(ThoughtFeeling.Cheer,6),
            BreakPose.Inspect or BreakPose.Look=>new(ThoughtFeeling.Curious,11),
            _=>new(ThoughtFeeling.Sleepy,7)
        };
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
        bool automatic=actor.Space.Plan.Automatic;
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
                if(!automatic)ChooseReply(faces,changed||curiosity>.69?Greeting.Flustered:content,.83);
                else if(changed)ChooseReply(faces,Greeting.Flustered,.24);
                break;
            case BreakPose.Sprawl:
                locked=true;
                detail=faces.Cached(4);
                duration=intro+2.25+2.4*fatigue+random.NextDouble()*1.9;
                if(!automatic)ChooseReply(faces,Greeting.Smile,.50);
                break;
            case BreakPose.Restore:
                locked=true;
                detail=faces.Cached(automatic?11:10);
                if(automatic)lookRight=actor.FacingRight;
                span=.87+.58*random.NextDouble();
                duration=intro+span+.27+random.NextDouble()*.5;
                if(!automatic)ChooseReply(faces,content,.91);
                break;
            case BreakPose.Nap:
                // Choose once. Never paint a dream over the ordinary prone pose,
                // even in manual mode or when only one sleep face is available.
                if(faces.Rest.SleepFaces.PickNap(faces.Rest,random) is not
                    {Fallback:false,Frame:{Walkable:true,Art:4} sleeper} closed ||
                    !SleepFaces.IsSleeping(sleeper))break;
                locked=true;
                detail=[closed];
                sleepingBody=sleeper;
                dreamShown=false;
                var memory=Recollection(actor,now);
                if(PickDream(faces,actor.Space.Plan.Mode,memory,actor,now) is {} story)
                {
                    plannedNap=story[0].Motion.Id;
                    dream.Begin(sleeper,story);
                }
                duration=intro+Math.Max(NapMinimum,3.35+random.NextDouble()*1.85+fatigue);
                dreamCooldown=6+random.Next(6);
                if(!automatic)ChooseReply(faces,random.NextDouble()<.32?Greeting.Flustered:Greeting.Smile,.82);
                break;
            case BreakPose.Sit:
                if(!afterSwing)ChooseReply(faces,content,automatic?.10:lively?.5:.3);
                break;
            case BreakPose.Tap:
                if(automatic && gestures![0].Motion.Id==12)lead=faces.Cached(4)[0].Frame;
                else if(Usable(faces.Cached(11)) && random.NextDouble()<.38+.46*curiosity)
                    lead=faces.Cached(11)[0].Frame;
                if(!automatic)ChooseReply(faces,random.NextDouble()<.42+.28*curiosity?Greeting.Flustered:content,.85);
                else if(taps==1)ChooseReply(faces,Greeting.Flustered,.18);
                break;
            case BreakPose.Swing:
                ChooseReply(faces,content,lively?.74:.46);
                break;
            case BreakPose.Fidget:
                if(!automatic)ChooseReply(faces,content,.41);
                break;
            case BreakPose.Look:
                if(nearFrame)lookRight=frameOnRight;
                if(!automatic)ChooseReply(faces,changed||atEdge?Greeting.Flustered:content,changed?.74:.38);
                else if(atEdge) {
                    tapTarget=observed;
                    if(changed)ChooseReply(faces,Greeting.Flustered,.16);
                }
                break;
            case BreakPose.Stand:
                if((!automatic || atEdge) && Usable(faces.Cached(1)) && random.NextDouble()<.72) {
                    detail=faces.Cached(1);
                    if(automatic) {tapTarget=observed;lookRight=frameOnRight;}
                }
                break;
        }
        if(lead!=null) {
            leadEnd=.38+.36*random.NextDouble();
            intro+=leadEnd;
            duration+=leadEnd;
            // Remain prone going into the low reach, without a standing frame.
            if(automatic && lead.Art==4)leadEnd=intro;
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
                BreakPose.Nap=>NapMinimum,
                BreakPose.Sit or BreakPose.Sprawl=>1.6+tail,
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
            if(basePose==null || basePose!=sleepingBody || detail[0].Fallback || !SleepFaces.IsSleeping(basePose)) {
                EndNap();
                return null;
            }
            var bubble=t>DreamStart && left>WakeBuffer && t<DreamEnd ? dream.Picture(t-DreamStart,animation) : null;
            return new(x,0,facing,bubble??basePose,false,true);
        }
        if(Current is BreakPose.Inspect or BreakPose.Restore && t>=span)return null;
        int index=Current==BreakPose.Stand ? MotionV4.Stand(t*animation*1000) :
            Math.Min(detail.Length-1,(int)(detail.Length*t/span));
        return new(x,0,facing,detail[index].Frame,false,true);
    }
}
