using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Walker
{
    private bool watching;
    private double videoCheckAt,lingerUntil;
    internal bool AutomaticVideo=>space.Plan.Automatic && space.Plan.Mode==DayMode.Video;
    internal bool WatchingVideo=>AutomaticVideo && watching && VisibleOnPath && GroupSeated &&
        !Touching && space.Plan.TargetVisible(Route.Platform.Work)==true;

    private void ResetVideo()
    {
        watching=false;
        videoCheckAt=lingerUntil=0;
    }

    private void LeaveVideo(double now,bool linger)
    {
        if(watching)
        {
            watching=groupSeated=false;
            Thought.Reset();
            var rng=random ?? Random.Shared;
            // A verified cover ends the viewing, not everyone's rest. Keep
            // this seat briefly, but let a passer-by greet the former viewer.
            lingerUntil=linger ? now+1.5+4*rng.NextDouble() : 0;
            videoCheckAt=Math.Max(now,lingerUntil)+1+4*rng.NextDouble();
        }
        if(!linger)lingerUntil=0;
    }

    private bool VideoRoom(SeatSpot self)
    {
        int viewers=0;
        foreach(var peer in new Passage.Neighbours(this))
        {
            if(peer.watching)viewers++;
            if(!peer.VisibleOnPath || !Route.Aligned(peer.Route))continue;
            // Passing through is still possible. Don't choose to stop on
            // top of somebody else's body or an already occupied seat.
            if(Math.Abs(peer.X-X)<self.Radius+peer.Spot().Radius)return false;
        }
        return viewers<(space.Registered+1)/2;
    }

    private Performance? VideoAudience(ActivityPlan plan,WalkStep step,double dt,double now)
    {
        if(!VisibleOnPath || Route.Platform.Window!=0 || InTransit || FinishingDrop ||
           options.Lifestyle==Intensity.Off || frames.Seat is not {Walkable:true} seat)
        {
            LeaveVideo(now,false);
            return null;
        }
        var spot=Spot();
        double floor=Route.Platform.Floor;
        var body=new Rect(X-spot.Radius,floor-spot.Above,2*spot.Radius,spot.Above);
        if(plan.Target is not {} target || GameMask.Overlaps(body,target.Frame))
        {
            LeaveVideo(now,false);
            return null;
        }
        // A missing Z sample can preserve a seat only while the target
        // still reaches this display. Touching its edge has zero area.
        var visible=GameMask.Overlaps(target.Frame,Route.Platform.Work)
            ? plan.TargetVisible(Route.Platform.Work) : false;
        if(visible==false)LeaveVideo(now,true);
        // An uncertain order holds the previous intention only. Do not
        // start a new look, walk to the old frame or face a guessed window.
        if(watching)
        {
            if(visible==true)right=X<target.Frame.Left+target.Frame.Width*.5;
            return GroupPose(plan,dt,false);
        }
        if(Idle || step.Waking || PointerDown || AwaitingLanding || space.Moving ||
           Life.Current.HasValue || Approach.HasValue || Booking.HasValue ||
           Rail.HasValue || dt<=0)return null;
        if(now<lingerUntil)return new(X,0,new Pose(0,right,0),seat,Perched:true);
        if(visible!=true || now<videoCheckAt)return null;
        var rng=random ?? Random.Shared;
        if(videoCheckAt==0)
        {
            videoCheckAt=now+.4+2.8*rng.NextDouble();
            return null;
        }
        // Decide during an ordinary pause or on the way past a near edge.
        // Nobody has a reserved position and a new arrival never shifts an
        // existing viewer, even after a resize or a change in window order.
        var frame=target.Frame;
        double gap=Math.Max(frame.Left-body.Right,body.Left-frame.Right);
        if(gap>122*Route.Dpi || CanWalk && pause<=0 &&
           (right ? X>frame.Right : X<frame.Left))return null;
        videoCheckAt=now+3+6*rng.NextDouble();
        if(!VideoRoom(spot) || rng.NextDouble()>.62)return null;
        watching=true;
        right=X<frame.Left+frame.Width*.5;
        pause=bout=standing=Remaining=0;
        goals.Separate();
        return GroupPose(plan,dt,false);
    }

    // Prefer a short stroll here. When the margin fills up, keep a
    // walk already headed through the window instead of turning it
    // into another stop on a friend. No collision or assigned places.
    internal double VideoStroll(Ground floor,double chosen,Random rng)
    {
        if(!floor.Supports(X))return floor.Clamp(X);
        double low=floor.Left,high=floor.Right;
        if(space.Plan.Target is {} target && floor.Y>target.Frame.Top &&
           floor.Y-AboveFloor<target.Frame.Bottom)
        {
            double gap=Route.Radius+4*Route.Dpi;
            if(X<=target.Frame.Left-Route.Radius)high=Math.Min(high,Math.Max(X,target.Frame.Left-gap));
            else if(X>=target.Frame.Right+Route.Radius)low=Math.Max(low,Math.Min(X,target.Frame.Right+gap));
            // The allowed centre span already omits our own width.
            double spare=high-low;
            foreach(var peer in new Passage.Neighbours(this))
            {
                if(!peer.VisibleOnPath || !Route.Aligned(peer.Route) || space.IsHeld(peer) ||
                   peer.X<low-Route.Radius || peer.X>high+Route.Radius)continue;
                spare-=2*peer.Spot().Radius;
                if(chosen<low || chosen>high)
                {
                    if(spare<0)return floor.Clamp(chosen);
                    continue;
                }
                // Don't plan the halt at the screen edge itself when a
                // viewer is there and we could stop just alongside.
                if(!peer.watching || Math.Abs(peer.X-chosen)>=MeetingSpace.Threshold(this,peer)*.5)continue;
                double beside=MeetingSpace.Threshold(this,peer)*.8;
                if(chosen==floor.Left && peer.X+beside<=target.Frame.Left-gap)
                    return floor.Clamp(peer.X+beside);
                if(chosen==floor.Right && peer.X-beside>=target.Frame.Right+gap)
                    return floor.Clamp(peer.X-beside);
            }
        }
        double room=(1.6+2.8*rng.NextDouble())*Math.Max(Route.Radius,44*Route.Dpi);
        double to=Math.Clamp(chosen,Math.Max(low,X-room),Math.Min(high,X+room));
        if(Math.Abs(to-X)<10*Route.Dpi)
            to=X+(chosen>X ? -Math.Min(room,X-low) : Math.Min(room,high-X));
        return floor.Clamp(to);
    }
}
