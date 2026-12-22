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
    public void NoticeChange() => Change(.12*attention,0);
    public void Hop() => Change(-.035,.034);
    public void Handled() => Change(.055,-.06);
    public double StartDelay(Temper trait) => trait switch {
        Temper.Lively=>.035+.105*rng.NextDouble(),
        Temper.Calm=>.27+.36*rng.NextDouble(), _=>.14+.25*rng.NextDouble()
    };
    public double StopAfter(Temper trait,bool first=false)
    {
        double scale=trait==Temper.Lively?1.14:trait==Temper.Calm?.86:1;
        return (first ? 145+730*rng.NextDouble() : 310+975*rng.NextDouble())*
               scale*(.78+.44*Exploration);
    }
}
