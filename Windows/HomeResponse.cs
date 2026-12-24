using System;

namespace Avatar;

// One local input track per pet. A menu is a hold, not a drag or a social
// encounter. It never changes the other pet's timer or requests more pictures.
internal sealed class HomeResponse
{
    private enum Cue { None, Pending, Finished }
    private Cue cue;
    private double started = double.NaN, nextLook, speed;
    private Temper trait;
    private bool turn, hop;
    public bool Reading { get; private set; }
    public bool Busy => Reading || cue!=Cue.None;
    public bool Celebrating => cue==Cue.Finished;

    public void Begin()
    {
        // Do not lose a new completion awaiting its first frame, but never
        // restart a celebration that a click already interrupted.
        if (cue!=Cue.Finished || !double.IsNaN(started)) Cancel();
        Reading=true;
    }
    public void Close(bool remaining,double now)
    {
        if (!Reading) return;
        Reading=false;
        if (remaining && cue==Cue.None && now>=nextLook) cue=Cue.Pending;
    }
    public void Complete()
    {
        if (cue==Cue.Finished) return;
        cue=Cue.Finished;
        started=double.NaN;
    }
    public void Cancel()
    {
        cue=Cue.None;
        started=double.NaN;
    }
    public void Reset()
    {
        Cancel();
        Reading=false;
        nextLook=0;
    }
    public Performance? Show(Walker pet, WalkTrack track, bool right, GreetingFrames kit, Random rng, double now)
    {
        if (Reading) return new Performance(pet.X,0,new Pose(0,right,0),null);
        if (cue==Cue.None) return null;
        var route=pet.Route;
        bool room=track.Top-route.Platform.Work.Top>=26*route.Dpi &&
            route.Right-route.Left>=2*route.Radius+12*route.Dpi;
        if (double.IsNaN(started))
        {
            started=now;
            if (cue==Cue.Pending) nextLook=now+18;
            speed=Math.Clamp(pet.Tempo.Scale,.88,1.12)*(.93+.14*rng.NextDouble());
            turn=rng.Next(2)==0;
            trait=pet.Trait;
            hop=trait==Temper.Lively && room && pet.CanJump;
        }
        double t=(now-started)*speed;
        bool done=cue==Cue.Finished;
        double length=done ? trait==Temper.Steady ? 2.10 : 1.74 : trait==Temper.Steady ? 1.30 : 1.03;
        if (t>=length || t<0) { Cancel();return null; }
        var smile=kit.Slots[(int)Greeting.Smile].Frame;
        var wink=kit.Slots[(int)Greeting.Wink].Frame;
        Frame? face=null;
        double up=0;
        bool look=right;
        if (!done)
        {
            bool glance=trait switch {
                Temper.Lively => t is >.14 and <.43 or >.62 and <.86,
                Temper.Calm => t is >.32 and <.79,
                _ => turn && t is >.48 and <.94
            };
            look=right!=glance;
            if (trait!=Temper.Steady && t is >.18 and <.52)
                face=kit.Slots[(int)Greeting.Flustered].Frame;
        }
        else
        {
            if (t>.13 && t<length-.20) face=smile ?? wink;
            if (trait==Temper.Lively)
            {
                if (t is >=.20 and <.84) face=wink ?? smile;
                hop &= pet.CanJump && room;
                if (hop)
                {
                    double u=Math.Clamp((t-.17)/.56,0,1);
                    up=4*u*(1-u)*20*route.Dpi;
                }
            }
            else if (trait==Temper.Calm && t>(turn ? .75 : .95) && t<1.46) look=!right;
            else if (trait==Temper.Steady && t<.32) face=null;
        }
        return new Performance(pet.X,up,new Pose(MotionV4.Stand(t*1000),look,0),face,Gesture:true);
    }
}
