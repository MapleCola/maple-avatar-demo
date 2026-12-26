using System;

namespace Avatar;

// One envelope per desktop. A short-lived timestamp distinguishes new
// input after a pointer stop. Never retain events or an input history.
internal sealed class UserPace
{
    public const double Neutral=.5;
    public const uint DozeAfter=120_000;
    private double sampled=double.NegativeInfinity;
    private double recentInput=double.NaN;
    private bool quiet;
    private double resuming=double.NegativeInfinity, liftAt=double.NegativeInfinity;
    public double Value { get; private set; }=Neutral;
    public bool Dozing { get; private set; }

    // Ignore the input that brought the pointer to rest, including a
    // small allowance for differences between host and engine clocks.
    internal bool HasRecentInput(double now,double since) =>
        double.IsFinite(since) && now>=sampled && recentInput>since+.10 && now<=recentInput+.60;

    // A single click can wake the group, but a brief response to work
    // requires continued activity after a lull. Use only the shared idle
    // reading. Neither key events nor a timer per walker are needed.
    internal double LiftAt(double now) => now>=sampled && now-sampled<=.6 && now-liftAt<AttentionCue.Lifetime
        ? liftAt : double.NegativeInfinity;

    public void Observe(double now,uint? idleMs)
    {
        double dt=now-sampled;
        bool continuous=dt is >=0 and <=1.5;
        if (!continuous)
        {
            Value=Neutral;
            Dozing=false;
        }
        recentInput=double.NaN;
        if(!continuous || dt>.6 || idleMs==null)
        {
            quiet=false;
            resuming=liftAt=double.NegativeInfinity;
        }
        if (!double.IsFinite(now) || idleMs is not { } ms) return;
        if(ms<=600)recentInput=now-ms*.001;
        sampled=now;
        if(now-liftAt>=AttentionCue.Lifetime || ms>=Scene.RestAfter)liftAt=double.NegativeInfinity;
        if(now-resuming>.85)resuming=double.NegativeInfinity;
        if(ms>=3000)
        {
            quiet=ms<Scene.RestAfter;
            resuming=double.NegativeInfinity;
        }
        else if(quiet && ms<=450 && dt>0)
        {
            quiet=false;
            resuming=now;
        }
        else if(now-resuming>=.16 && HasRecentInput(now,resuming))
        {
            liftAt=now;
            resuming=double.NegativeInfinity;
        }
        Dozing=ms>=DozeAfter;
        if (ms>=Scene.RestAfter) { Value=0; return; }

        // A short peak distinguishes steady use from occasional input. A
        // longer tail lets a quiet pet slow down before the one-minute rest.
        double age=Math.Max(0,ms*.001-.25);
        double target=.7*Math.Exp(-age/1.65)+.3*Math.Exp(-age/16);
        if (!continuous) Value=Math.Min(Neutral,target);
        else Value+=(target-Value)*(1-Math.Exp(-dt/(target>Value ? 4.5 : 7)));
    }

    // A lively walker spends more time walking, still at the user's speed
    // limit. A quiet one takes shorter walks with more time between them.
    // A short response uses only the unused fraction of the selected speed.
    public static double StrideScale(double pace,double lift=0)=>1-.4*Math.Max(0,1-2*pace)*(1-lift);
    public static double RestScale(double pace)=>pace<Neutral ? 1+1.5*(1-2*pace) : 1-.4*(2*pace-1);
    public static double Bout(Intensity walking,double pace)
    {
        double usual=Activity.Bout(walking);
        if (double.IsFinite(usual)) return usual*(.55+.9*pace);
        return pace>=Neutral ? usual : 3.6/(1-2*pace);
    }
}

internal sealed partial class MeetingSpace
{
    private double lastLift=double.NegativeInfinity;

    // Draw once from the actual visible walkers, independent of callback
    // order and holes in the roster. A larger group can have a later echo.
    internal void ShareActivity(double onset)
    {
        if(lastLift==onset)return;
        lastLift=onset;
        if(!double.IsFinite(onset) || !Plan.Automatic || Moving ||
            Plan.Mode is not (DayMode.Free or DayMode.Work) || onset<Plan.Since)return;
        Span<int> lanes=stackalloc int[MaxPets];
        int count=0;
        for(int i=0;i<MaxPets;i++)
            if(At(i) is {} actor && actor.CanLift)lanes[count++]=i;
        if(count==0)return;
        int lead=count==1 ? 0 : encounters.Next(count);
        At(lanes[lead])!.LiftAfter(onset,0);
        if(count>=4 && encounters.Next(2)==0)
        {
            lanes[lead]=lanes[--count];
            At(lanes[encounters.Next(count)])!.LiftAfter(onset,.45+.25*encounters.NextDouble());
        }
    }
}

internal sealed partial class Walker
{
    private double liftStart=double.NegativeInfinity;
    internal double ActivityLift { get; private set; }
    internal bool CanLift => Ready && VisibleOnPath && !Idle && !Touching &&
        !PointerDown && !FinishingDrop && !AwaitingLanding && !PlayingPointer &&
        !LedgeEngaged && !HeadingHome && !Corner.Active && !Life.Current.HasValue &&
        !Approach.HasValue && !Booking.HasValue && !Rail.HasValue && !Space.IsReacting(this) &&
        (CanWalk || Options.Lifestyle!=Intensity.Off);
    internal void LiftAfter(double onset,double delay)=>liftStart=onset+delay;
    private void ClearLift()
    {
        liftStart=double.NegativeInfinity;
        ActivityLift=0;
    }
    internal void UpdateLift(double onset,double now,bool available)
    {
        Space.ShareActivity(onset);
        if(!double.IsFinite(onset) || liftStart<onset || !available || !CanLift ||
            !Space.Plan.Automatic || Space.Moving || Space.Plan.Since>onset ||
            Space.Plan.Mode is not (DayMode.Free or DayMode.Work))
        {
            ClearLift();
            return;
        }
        double age=now-liftStart;
        ActivityLift=Math.Clamp(Math.Min(age/.12,(1.30-age)/.58),0,1);
    }
}
