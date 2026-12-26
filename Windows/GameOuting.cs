using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Walker
{
    // Window geometry is only a preference for the next stop. The actual
    // support, mask, input tests and ability to pass behind a window stay intact.
#if WINDOWS
    // ObserveGame runs before Place, including on the very first tick and
    // after a screen rearrangement. Resolve against the actual foot support.
    private CoverWindow? gameWindow;
    private Rect? gameFront=>DesktopActivities.FrameForWork(gameWindow,Route.Platform.Work);
#else
    private Rect? gameFront;
#endif
    private double glanceRemaining, nextGlanceDistance;
    internal bool WatchingGame { get; private set; }
    internal bool QuietBoss=>space.Plan is {Automatic:true,Mode:DayMode.Boss};

    internal void ObserveGame(Scene scene,double now)
    {
        bool observe=space.Plan is {Automatic:true,Mode:DayMode.Game or DayMode.Boss or DayMode.Hunt};
#if WINDOWS
        gameWindow=observe ? DesktopActivities.ActiveCover(scene.CoverWindows(now).Windows) : null;
#else
        gameFront=observe ? scene.ForegroundFrame ?? scene.WorkFrame : null;
#endif
    }

    internal bool ClearOfFront=>gameFront is not {} front || front.Top>=Route.Platform.Floor ||
        front.Bottom<=Route.Platform.Floor-AboveFloor ||
        X+Route.Radius<=front.Left || X-Route.Radius>=front.Right;

    private void ForgetGame()
    {
        WatchingGame=false;
        nextGlanceDistance=glanceRemaining=0;
    }

    // Two protected rectangles split a horizontal walk into at most three
    // visible stretches. These are foot-centre ranges, local to one display.
    private int GameSpace(Span<Ground> open)
    {
        open[0]=Ground.Of(Route);
        int count=1;
        if(space.Plan.Target is {Target:not 0} chosen)
            count=Cut(open,count,chosen.Frame);
        if(gameFront is {} active && active!=space.Plan.Target?.Frame)
            count=Cut(open,count,active);
        return count;
    }

    private int Cut(Span<Ground> open,int count,Rect box)
    {
        if(!(box.Width>0 && box.Height>0) || box.Top>=Route.Platform.Floor ||
            box.Bottom<=Route.Platform.Floor-AboveFloor)return count;
        double left=box.Left-Route.Radius,rightEdge=box.Right+Route.Radius;
        for(int i=count-1;i>=0;i--)
        {
            var g=open[i];
            if(g.Right<=left || g.Left>=rightEdge)continue;
            open[i]=open[--count];
            if(g.Left<=left)open[count++]=g with {Right=left};
            if(g.Right>=rightEdge)open[count++]=g with {Left=rightEdge};
        }
        return count;
    }

    // Reuse the normal route history, including departures from a greeting.
    // A destination across a window still occasionally wins. Never turn
    // someone around mid-stride just because the foreground changed.
    internal double GameStop(Ground floor,double proposed,Random rng)
    {
        if(space.Plan is not {Automatic:true,Mode:DayMode.Game or DayMode.Hunt,Target.Target:not 0} ||
           floor.Id!=0 || space.Moving || Booking!=null || Rail!=null)return proposed;
        Span<Ground> open=stackalloc Ground[3];
        int count=GameSpace(open);
        for(int i=0;i<count;i++)
        {
            var here=open[i];
            if(!here.Supports(X))continue;
            if(here.Supports(proposed))return proposed;
            double length=here.Right-here.Left;
            if(length<32*Route.Dpi)return proposed;
            // Don't trap the whole party in a pocket for one. Keep the
            // ordinary through route if someone else is already there.
            if(length<2*Route.Radius)
                foreach(var peer in new Passage.Neighbours(this))
                    if(peer.VisibleOnPath && Route.Aligned(peer.Route) && here.Supports(peer.X))
                        return proposed;
            // More often cross to friends on the other side during a hunt.
            for(int j=0;j<count;j++)
                if(open[j].Supports(proposed) && rng.Next(space.Plan.Mode==DayMode.Hunt ? 2:4)==0)
                    return proposed;
            double f=rng.NextDouble();
            if(Math.Abs(here.Left+f*length-X)<.18*length)f=f<.5 ? f+.5:f-.5;
            return here.Left+f*length;
        }
        return proposed;
    }

    private bool GameEdge()
    {
        if(space.Plan.Target is not {Target:not 0,Frame.Width:>0,Frame.Height:>0} area)return false;
        var box=area.Frame;
        double edge=right ? box.Left:box.Right;
        double gap=(edge-X)*(right ? 1:-1)-Route.Radius;
        if(gap<0 || gap>56*Route.Dpi)return false;
        double y=Route.Platform.Floor-AboveFloor*.65;
        double width=Math.Min(box.Width,Route.Dpi);
        var rim=new Rect(right ? edge:edge-width,y,width,AboveFloor*.3);
        if(!Route.Platform.Work.Contains(rim) || space.Plan.TargetVisible(rim)!=true)return false;
        if(gameFront is {} front && front!=box && GameMask.Overlaps(front,
            new Rect(Math.Min(X,edge),y,Math.Abs(edge-X),rim.Height)))return false;
        foreach(var peer in new Passage.Neighbours(this))
            if(peer.VisibleOnPath && Route.Aligned(peer.Route) &&
               (peer.WatchingGame || Math.Abs(X-peer.X)<MeetingSpace.Threshold(this,peer)))return false;
        return true;
    }

    // One opportunity on an approach, not one lottery per frame. A near
    // encounter or a disappearing edge ends a glance without a return trip.
    private Performance? WatchGame(WalkTrack path,double dt,double now,bool continuing)
    {
        if(!CanWalk || options.Lifestyle==Intensity.Off || !VisibleOnPath || !ClearOfFront || Route.Platform.Window!=0 ||
           Life.Current!=null || Approach!=null || Booking!=null || Rail!=null || space.Moving ||
           PointerDown || FinishingDrop || AwaitingLanding || pause>0 ||
           !continuing && (Walked<nextGlanceDistance || now-lastStep>dt+.001) || !GameEdge())return null;
        if(!continuing)
        {
            nextGlanceDistance=Walked+4*Route.Radius/path.TravelScale;
            if((random ?? Random.Shared).NextDouble()>.52)return null;
            glanceRemaining=Math.Clamp(2*RestDelay,1.8,3.8);
        }
        glanceRemaining-=dt;
        if(glanceRemaining<=0)return null;
        WatchingGame=true;
        standing+=dt*Tempo.Scale;
        return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),null);
    }

    private double QuietSpot()
    {
        if(!CanWalk || space.Moving || PointerDown || AwaitingLanding || FinishingDrop ||
            space.Plan.Target is not {Target:not 0,Frame.Width:>0,Frame.Height:>0} target)return X;
        Span<Ground> open=stackalloc Ground[3];
        int count=GameSpace(open);
        if(count==0)return X;
        var best=open[0];
        for(int i=1;i<count;i++)
            if(Math.Abs(open[i].Clamp(X)-X)<Math.Abs(best.Clamp(X)-X))best=open[i];
        if(BossStop(best,target.Frame) is {} near)return near;
        // An occupied sliver should not keep a completely hidden watcher
        // behind the game forever. Only cross behind this game, only into
        // a real gap. Someone who can already be seen stays on their side.
        if(X-Route.Radius<target.Frame.Left || X+Route.Radius>target.Frame.Right)return X;
        for(int i=0;i<count;i++)
        {
            var other=open[i];
            if(other==best || other.Right!=target.Frame.Left-Route.Radius &&
               other.Left!=target.Frame.Right+Route.Radius)continue;
            if(BossStop(other,target.Frame,true) is {} far)return far;
        }
        return X;
    }

    private double? BossStop(Ground best,Rect frame,bool farSide=false)
    {
        // A visible walker whose clearance radius reaches the game's rim
        // should still share the near side with others already standing there.
        bool onThisSide=best.Supports(X) || !farSide && VisibleOnPath &&
            (best.Right==frame.Left-Route.Radius && X>best.Right && X<frame.Left ||
             best.Left==frame.Right+Route.Radius && X<best.Left && X>frame.Right);
        // Relax the extra margin here rather than crossing the whole
        // window when this side has only enough room for one body.
        if(best.Right==frame.Left-Route.Radius)
            best=best with {Right=Math.Max(best.Left,best.Right-Route.Radius*.5)};
        if(best.Left==frame.Right+Route.Radius)
            best=best with {Left=Math.Min(best.Right,best.Left+Route.Radius*.5)};
        double stop=best.Clamp(X);

        // Smaller outfits can stand closer to the window than this one.
        // Account for their bodies even when their centres are outside
        // our preferred interval. A short greeting also occupies a place.
        Span<(double X,double Gap)> neighbours=stackalloc (double,double)[MeetingSpace.MaxPets];
        int n=0;
        foreach(var peer in new Passage.Neighbours(this))
        {
            if(peer.InHome || peer.InTransit || !Route.Aligned(peer.Route) || space.IsHeld(peer))continue;
            double gap=MeetingSpace.Threshold(this,peer),centre=best.Clamp(peer.X);
            if(Math.Abs(centre-peer.X)>=gap ||
                !peer.VisibleOnPath && !best.Supports(peer.X) ||
                peer.Lane>Lane && peer.CanWalk && onThisSide && Math.Abs(X-peer.X)<.001 && !space.IsReacting(peer))continue;
            int j=n++;
            while(j>0 && neighbours[j-1].X>centre){neighbours[j]=neighbours[j-1];j--;}
            neighbours[j]=(centre,gap);
        }
        if(n==0)return stop;
        double chosen=stop,quality=-1;
        for(int i=0;i<=n;i++)
        {
            var (left,l)=i==0 ? (best.Left,0d):neighbours[i-1];
            var (rightEdge,r)=i==n ? (best.Right,0d):neighbours[i];
            double scale=l+r==0 ? 1:Math.Min(1,(rightEdge-left)/(l+r));
            double candidate=left+l<=rightEdge-r ? Math.Clamp(stop,left+l,rightEdge-r) : left+l*scale;
            if(scale>quality+.001 || Math.Abs(scale-quality)<.001 && Math.Abs(candidate-stop)<Math.Abs(chosen-stop))
            {
                quality=scale;
                chosen=candidate;
            }
        }
        // Never summon a hidden row to a sliver occupied by one friend.
        return quality<(farSide ? .8:.68) && !onThisSide ? null:chosen;
    }

    private Performance WatchBoss(WalkTrack path,double dt,double now)
    {
        double stop=QuietSpot();
        Remaining=Math.Abs(X-stop);
        if(Remaining>.001 && dt>0)
        {
            right=stop>X;
            X=stride.Walk(X,stop,path.TravelScale,dt,Tempo.Fps);
            Remaining=Math.Abs(X-stop);
            lastStep=now;
            return new(X,0,new Pose(3+stride.Index,right,0),null);
        }
        if(space.Plan.Target is {Target:not 0} area && GameMask.Overlaps(area.Frame,Route.Platform.Work))
        {
            if(X+Route.Radius<=area.Frame.Left)right=true;
            else if(X-Route.Radius>=area.Frame.Right)right=false;
        }
        if(options.Lifestyle!=Intensity.Off)standing+=dt*Tempo.Scale;
        return new(X,0,new Pose(MotionV4.Stand(standing*1000),right,0),null);
    }
}
