using System;

namespace Avatar;

// A walker owns one instance for its lifetime. No wall clock, screen contents,
// cross-pet state or per-frame collections. Distances are unscaled stride units.
internal sealed class Motivation
{
    private readonly Random rng;
    private double current, effort, calm, sinceSeat, sinceDiscovery, lastDistance;
    private bool seated;
    private double attention, stamina;
    public double Curiosity { get; private set; }
    public double Fatigue { get; private set; }
    public double Alertness => Curiosity - Fatigue;
    public double SeatUrge => Math.Min(4,Math.Max(0,sinceSeat-13)*.092);
    public double Exploration => Math.Clamp(.8*Curiosity-.45*Fatigue+.24,0,1);

    public Motivation(Random rng)
    {
        this.rng=rng;
        Reset();
    }
    public void Reset()
    {
        current=effort=calm=sinceSeat=sinceDiscovery=lastDistance=0;
        attention=.75+.55*rng.NextDouble();
        stamina=.78+.47*rng.NextDouble();
        Curiosity=.16+.74*rng.NextDouble();
        Fatigue=.03+.48*rng.NextDouble();
        seated=false;
    }
#if PET_QA || PARTNER_TESTS
    internal void Prime(double interest,double fatigue)
    {
        Curiosity=Math.Clamp(interest,0,1);
        Fatigue=Math.Clamp(fatigue,0,1);
    }
#endif
    private void Change(double interest,double fatigue)
    {
        Curiosity=Math.Clamp(Curiosity+interest,0,1);
        Fatigue=Math.Clamp(Fatigue+fatigue,0,1);
    }
    public void Advance(double dt,double distance,Temper trait,bool idle,bool sitting,bool held)
    {
        var delta=distance-lastDistance;
        lastDistance=distance;
        if(dt<=0 || dt>.25 || held) return;
        current+=dt;
        if(!idle)sinceDiscovery+=dt;
        if(sitting||idle) sinceSeat=0; else sinceSeat+=dt;
        if(!idle && delta>0) effort+=delta;
        else if(idle || sitting) calm+=dt;
        if(sitting && !seated)Change(-.09,0);
        seated=sitting;
        if(current<.22)return;
        double rate=trait==Temper.Lively?1.18:trait==Temper.Calm?.82:1;
        double recover=calm*.062+(current-calm)*(effort<.1?.017:.002);
        double rise=idle ? (.38-Curiosity)*current*.12 :
            (current*.013 + calm*.010 + (sinceDiscovery>20 ? .012*current:0))*attention*rate;
        Change(rise,effort/(2620*stamina*rate)-recover);
        current=calm=effort=0;
    }
    public void Arrived(int repeats,bool climb)
    {
        Change(-Math.Min(.65,.26+.11*repeats),climb?.115:.073);
        sinceDiscovery=0;
    }
    public void Finished(BreakPose pose)
    {
        if(pose==BreakPose.Tap){ Change(-.24,.012);sinceDiscovery=0; }
        else if(pose==BreakPose.Inspect)Change(.095,0);
        else if(pose==BreakPose.Restore)Change(.05,-.11);
        else if(pose==BreakPose.Swing)Change(-.05,.045);
    }
    public void NoticeChange() => Change(.12*attention,0);
    public void Hop() => Change(-.035,.034);
    public void Handled() => Change(.055,-.06);
    public double StartDelay(Temper trait) => trait switch {
        Temper.Lively=>.035+.105*rng.NextDouble(),
        Temper.Calm=>.27+.36*rng.NextDouble(), _=>.14+.25*rng.NextDouble()
    };
    // Seconds of available, grounded time. Pauses in the gait count too.
    public double LifeDelay(Intensity level,Temper trait,bool first)
    {
        double u=rng.NextDouble();
        return level switch {
            Intensity.Off => double.PositiveInfinity,
            Intensity.Low => first ? 9+15*u : 21+18*u,
            Intensity.Normal => first ? 4+7*u : 9+8*u,
            Intensity.Brisk => first ? 1.7+3.9*u : 4+5*u,
            Intensity.High => first ? 1.3+2.6*u : 2.8+3.2*u,
            _ => (first ? 2.2+5.4*u : 5.5+8*u) *
                 (trait==Temper.Calm?1.14:trait==Temper.Lively?.89:1) *
                 (1.14-.28*Exploration-.18*Fatigue)
        };
    }
}
