using System;

namespace Avatar;

// One local input track per pet. A menu is a hold, not a drag or a social
// encounter. Only seated expressions can request an extra picture on demand.
internal sealed class HomeResponse
{
    private enum Cue { None, Pending, Deferred, Finished }
    private Cue cue;
    private double started = double.NaN, nextLook, speed;
    private bool turn, hop, animated, lookBack, automatic;
    private Frame? jump;
    internal void ForgetOutfit()=>jump=null;
    private GreetingFrames? seatedFaces;
    public bool Reading { get; private set; }
    public bool Busy => Reading || cue is Cue.Pending or Cue.Finished;
    public bool Celebrating => cue==Cue.Finished;
    internal bool Deferred => cue==Cue.Deferred;

    public void Begin()
    {
        if(Deferred)cue=Cue.Finished;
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
    public void Complete(bool defer=false)
    {
        if (cue==Cue.Finished || defer && Deferred) return;
        cue=defer ? Cue.Deferred : Cue.Finished;
        started=double.NaN;
    }
    public void Cancel()
    {
        seatedFaces?.ReleaseSeatedFace();
        seatedFaces=null;
        jump=null;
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
        var seat=pet.SeatedResponse ? kit.Seat:null;
        if (Reading) return new Performance(pet.X,0,new Pose(0,right,0),seat,seat!=null);
        if (cue==Cue.None || Deferred) return null;
        var route=pet.Route;
        bool room=track.Top-route.Platform.Work.Top>=26*route.Dpi &&
            route.Right-route.Left>=2*route.Radius+12*route.Dpi;
        if (double.IsNaN(started))
        {
            started=now;
            if (cue==Cue.Pending) nextLook=now+18;
            speed=Math.Clamp(pet.Tempo.Scale,.88,1.12)*(.93+.14*rng.NextDouble());
            turn=rng.Next(2)==0;
            automatic=pet.Space.Plan.Automatic;
            bool canHop=seat==null && room && pet.CanJump;
            if(automatic)
            {
                // A glance and an excited response are available to every
                // walker. Choose once, independently of a celebratory hop.
                double energy=.65*pet.Life.Needs.Exploration+.35*pet.Pace;
                animated=rng.NextDouble()<.22+.29*energy;
                lookBack=!animated && rng.NextDouble()<.53;
                hop=cue==Cue.Finished && canHop && rng.NextDouble()<.11+.41*energy;
                if(hop && kit.Cached(6)[0] is {Duplicate:null,Frame:{Walkable:true,Art:6,Expression:0} picture})
                    jump=picture;
            }
            else
            {
                animated=pet.Trait==Temper.Lively;
                lookBack=pet.Trait==Temper.Calm;
                hop=canHop && animated;
            }
        }
        double t=(now-started)*speed;
        bool done=cue==Cue.Finished;
        bool quiet=!animated && !lookBack;
        double length=done ? quiet ? 2.10 : 1.74 : quiet ? 1.30 : 1.03;
        if (t>=length || t<0) { Cancel();return null; }
        Greeting? mood=null;
        double up=0;
        bool look=right;
        if (!done)
        {
            bool glance=animated ? t is >.14 and <.43 or >.62 and <.86 :
                lookBack ? t is >.32 and <.79 : turn && t is >.48 and <.94;
            look=right!=glance;
            if (!quiet && t is >.18 and <.52)
                mood=Greeting.Flustered;
        }
        else
        {
            hop &= pet.CanJump && room && seat==null;
            if (hop && t is >.17 and <.73)
            {
                double u=(t-.17)/.56;
                up=4*u*(1-u)*20*route.Dpi;
                if(automatic)return new(pet.X,up,new Pose(0,right,0),jump,Gesture:true);
            }
            // Leave the default face in place through the landing. A new
            // face arriving from the gallery belongs to the grounded beat.
            double start=automatic && hop ? .77 : quiet ? .32 : .13;
            if(t>start && t<length-.20)mood=Greeting.Smile;
            if(animated && (automatic ? mood.HasValue : t is >=.20 and <.84))mood=Greeting.Wink;
            if(lookBack && t>(turn ? .75 : .95) && t<1.46)look=!right;
        }
        var pose=new Pose(MotionV4.Stand(t*1000),look,0);
        if (seat!=null)
        {
            if (mood is {} kind)
            {
                seatedFaces=kit;
                seat=kit.SeatedFace(kind) ?? seat;
            }
            return new Performance(pet.X,0,pose,seat,Perched:true,Gesture:true);
        }
        var face=mood is {} emotion ? kit.Slots[(int)emotion].Frame:null;
        if (face==null && mood is Greeting.Smile or Greeting.Wink)
            face=kit.Slots[(int)(mood==Greeting.Smile ? Greeting.Wink:Greeting.Smile)].Frame;
        return new Performance(pet.X,up,pose,face,Gesture:true);
    }
}
