using System;

namespace Avatar;

// One envelope per desktop. Retain only its level and the sample clock,
// never the input, idle reading, cursor location or a history of events.
internal sealed class UserPace
{
    public const double Neutral=.5;
    public const uint DozeAfter=120_000;
    private double sampled=double.NegativeInfinity;
    public double Value { get; private set; }=Neutral;
    public bool Dozing { get; private set; }

    public void Observe(double now,uint? idleMs)
    {
        double dt=now-sampled;
        bool continuous=dt is >=0 and <=1.5;
        if (!continuous)
        {
            Value=Neutral;
            Dozing=false;
        }
        if (!double.IsFinite(now) || idleMs is not { } ms) return;
        sampled=now;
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
    public static double StrideScale(double pace)=>1-.4*Math.Max(0,1-2*pace);
    public static double RestScale(double pace)=>pace<Neutral ? 1+1.5*(1-2*pace) : 1-.4*(2*pace-1);
    public static double Bout(Intensity walking,double pace)
    {
        double usual=Activity.Bout(walking);
        if (double.IsFinite(usual)) return usual*(.55+.9*pace);
        return pace>=Neutral ? usual : 3.6/(1-2*pace);
    }
}
