using System;

namespace Avatar;

internal sealed partial class Walker
{
    private readonly record struct NapEdge(bool Left,double Limit)
    {
        public double Stop(double x)=>Left ? Math.Min(x,Limit) : Math.Max(x,Limit);
    }

    // Use only the existing shared activity signal. Near the end of a quiet
    // minute, let a normal stroll end beside the other walker, not inside it.
    // A reservation, a gesture or a drag always takes priority.
    private bool CanSettle=>CanWalk && options.Lifestyle!=Intensity.Off && !Corner.Active;
    private bool PlacedForRest=>Ready && !InTransit && !Touching && !PointerDown &&
        !FinishingDrop && !AwaitingLanding && !Occluded && !Booking.HasValue &&
        !Rail.HasValue && !Approach.HasValue;

    private NapEdge? NapBoundary(bool idle,bool allowLife)
    {
        if(!idle && (!allowLife || Pace>.025 || Life.Current.HasValue || PassingBehind) ||
            !CanSettle || space.Moving || space.Reacting || !PlacedForRest ||
            space.Other(this) is not { PlacedForRest:true } peer || !Route.Aligned(peer.Route) ||
            !idle && peer.PassingBehind) return null;

        double gap=Route.Radius+peer.Route.Radius+4*Route.Dpi;
        bool left=X<peer.X || X==peer.X && Lane==1;
        if(X==peer.X && !peer.CanSettle)
            left=X>Route.Center;
        double sign=left?-1:1;
        // Leave an existing seat alone whenever the other walker can make
        // room. Never wake a sleeping pet or move an already settled corner.
        if(LastSitting && (!idle || Dozing ||
            peer.CanSettle && (!peer.LastSitting || Lane==0) &&
            Math.Abs(peer.Route.Clamp(X-sign*gap)-X)>=gap-.001)) return null;
        return new(left,Route.Clamp(peer.X+sign*gap));
    }

    // A cover can hide a crossing right up to the idle threshold. Take the
    // missing steps using the walk clock rather than sliding a seated sprite.
    // Each callback moves only its own walker and rechecks the live support.
    private Performance? SettleBeside(NapEdge edge,WalkTrack path,double dt,double now)
    {
        double target=edge.Stop(X);
        if(dt<=0 || Math.Abs(target-X)<.001) return null;
        goals.Separate();
        pause=standing=bout=0;
        right=target>X;
        X=stride.Walk(X,target,path.TravelScale,dt*UserPace.StrideScale(Pace),Tempo.Fps);
        lastStep=now;
        Remaining=Math.Abs(target-X);
        return new(X,0,new Pose(3+stride.Index,right,0),null);
    }
}
