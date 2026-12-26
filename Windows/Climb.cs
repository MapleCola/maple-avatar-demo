using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

// Check all live lanes, including a reservation made on another support.
// A walker's current conversation partner is not its only neighbour.
internal static class Passage
{
    // Called from the drawing loop. Do not allocate a collection per step.
    internal struct Neighbours(Walker actor)
    {
        private int index;
        public readonly Neighbours GetEnumerator()=>this;
        public Walker Current { get; private set; }=null!;
        public bool MoveNext()
        {
            while(index<MeetingSpace.MaxPets)
                if(actor.Space.At(index++) is { Ready:true } peer && peer!=actor)
                {
                    Current=peer;
                    return true;
                }
            return false;
        }
    }

    // A stationary neighbour has no departure path of its own. Approach just
    // close enough to greet, then turn back instead of walking through it.
    public static double StopAtPeer(Walker actor, double target)
    {
        if (actor.WalkThrough) return target;
        foreach(var peer in new Neighbours(actor))
        {
            if (peer.InTransit || actor.Space.IsHeld(peer) || !actor.Route.Aligned(peer.Route) ||
                peer.CanWalk && (!peer.Corner.Waiting || actor.Space.Registered<=2)) continue;
            double gap=MeetingSpace.Threshold(actor,peer);
            if (actor.X<peer.X || actor.X==peer.X && actor.Lane>peer.Lane)
                target=Math.Min(target,Math.Max(actor.X,peer.X-gap));
            else target=Math.Max(target,Math.Min(actor.X,peer.X+gap));
        }
        return target;
    }

    public static bool CanUse(Walker actor, Ground goal, double x, double radius)
    {
        if (goal.Id==0 || actor.ManualActive) return true;
        double width=goal.Right-goal.Left, used=0;
        foreach(var peer in new Neighbours(actor))
        {
            if (peer.Booking is { } booking && booking.Id==goal.Id &&
                booking.Left<=goal.Right && booking.Right>=goal.Left) return false;
            if (peer.Route.Platform.Window!=goal.Id) continue;
            var occupied=Ground.Of(peer.Route);
            if (occupied.Left>goal.Right || occupied.Right<goal.Left) continue;
            double room=radius+peer.Route.Radius;
            if (width<room*1.5 || Math.Abs(x-peer.X)<room) return false;
            used+=2*peer.Route.Radius;
        }
        // The usable interval already excludes this walker's own radius.
        return actor.Space.Registered<=2 || used<=width;
    }

    // When a window shrinks, give the earlier lane priority. A walker on
    // another exposed fragment of the same window does not occupy this one.
    public static bool CanStay(Walker actor,Ground safe)
    {
        if(actor.ManualActive)return true;
        double width=safe.Right-safe.Left,used=0;
        foreach(var peer in new Neighbours(actor))
        {
            if (peer.Lane>=actor.Lane || peer.Route.Platform.Window!=safe.Id ||
                !safe.Supports(peer.X)) continue;
            if (width<(actor.Route.Radius+peer.Route.Radius)*1.5) return false;
            used+=2*peer.Route.Radius;
        }
        return actor.Space.Registered<=2 || used<=width;
    }

    public static bool ClearBelow(Walker actor,double x,double y)
    {
        foreach(var peer in new Neighbours(actor))
            if (peer.Route.Platform.Work==actor.Route.Platform.Work &&
                peer.Route.Platform.Floor>=y-2*actor.Route.Radius &&
                Math.Abs(peer.X-x)<actor.Route.Radius+peer.Route.Radius) return false;
        return true;
    }

    public readonly record struct Clearance(double Left,double Right)
    {
        public double Clamp(double x)=>Math.Clamp(x,Left,Right);
    }

    // Multiple arrivals may bound both sides of the same walker. If their
    // envelopes close the gap, wait in place rather than crossing either one.
    public static Clearance? KeepClear(Walker actor)
    {
        double left=double.NegativeInfinity,right=double.PositiveInfinity;
        foreach(var peer in new Neighbours(actor))
        {
            if (!peer.InTransit || peer.ManualActive || actor.Route.Platform.Work!=peer.Route.Platform.Work ||
                actor.Space.IsHeld(peer)) continue;
            // Preparation still reports the launch surface. Protect only
            // the booked destination and the full vertical path of a rail.
            if (actor.WalkThrough && peer.Rail==null && peer.Booking?.Id!=actor.Route.Platform.Window) continue;
            if (peer.Rail is { } rail)
            {
                if (actor.Route.Platform.Floor<rail.Top-actor.Route.Radius) continue;
            }
            else if (peer.Route.Platform!=actor.Route.Platform) continue;
            double gap=actor.Route.Radius+peer.Route.Radius;
            double limit=actor.Route.Clamp(peer.X+(actor.X<peer.X?-gap:gap));
            if (Math.Abs(limit-peer.X)<=1) continue;
            if (limit<peer.X) right=Math.Min(right,limit);
            else left=Math.Max(left,limit);
        }
        if (double.IsInfinity(left) && double.IsInfinity(right)) return null;
        // Giving way to an arrival must not force us through a stationary
        // walker on the other side. Keep the intersection, or wait here.
        if (actor.Space.Registered>2)
        {
            left=Math.Max(left,StopAtPeer(actor,actor.Route.Clamp(actor.Route.Left)));
            right=Math.Min(right,StopAtPeer(actor,actor.Route.Clamp(actor.Route.Right)));
        }
        if (left>right) return new(actor.X,actor.X);
        return new(left,right);
    }

    public static bool Free(Walker actor,FrameRoute route)
    {
        if (actor.Space.Avoids(route.Area.Target)) return false;
        foreach(var peer in new Neighbours(actor))
            if (peer.Rail is { } other && other.Area.Work==route.Area.Work &&
                route.Conflicts(other,actor.Route.Radius+peer.Route.Radius)) return false;
        return route.Exit is not { } exit || CanUse(actor,exit,route.LandX,actor.Route.Radius);
    }
}

internal sealed class ClimbPlanner(Rect bounds,int lane,Random? random=null)
{
    private readonly Random rng=random ?? Random.Shared;
    private int streak;
    private FrameRoute? last, older;
    internal void ChangeBounds(Rect value)=>bounds=value;
    public void Finish(FrameRoute route)
    {
        streak=last?.Rope==route.Rope ? Math.Min(streak+1,4) : 1;
        (last,older)=(route,last);
    }

    public FrameRoute? Pick(Scene scene,DesktopArea home,Walker actor,Ground from,int size,nint repeat=0,bool sideOnly=false)
    {
        // Decide at the survey, never halfway up a rail. A streak adds a soft
        // preference for the other motion. Missing artwork still falls back.
        double chance=.49+.16*(actor.Life.Needs.Exploration-.5);
        if(last.HasValue)chance+=(last.Value.Rope?-1:1)*(.04+.062*(streak-1));
        bool rope=rng.NextDouble()<chance;
        if (!actor.Rails.Enabled(rope)) rope=!rope;
        if (!actor.Rails.Enabled(rope)) return null;
        double score=double.PositiveInfinity;
        FrameRoute? chosen=null;
        var body=WalkTrack.Place(home.Floor,bounds,lane,out _,actor.Space.Registered==1,size);
        foreach(var route in FrameRoute.Routes(scene,home,bounds,lane,size,from,rope,repeat,sideOnly))
        {
            if (!actor.CanWalk && Math.Abs(route.X-actor.X)>.001 ||
                Passage.StopAtPeer(actor,route.X)!=route.X) continue;
            if (route.Exit is {} exit && (actor.SkipsLedge(exit) || actor.Space.ReservesLedge(exit)) ||
                !Passage.Free(actor,route)) continue;
            if (!actor.Rails.FitsKnown(route,body.Scale)) continue;
            double cost=Math.Abs(route.X-actor.X)/home.Work.Width +
                (last?.X==route.X ? .58 : older?.X==route.X ? .14 : 0) + rng.NextDouble()*.91 +
                (last?.Area.Target==route.Area.Target ? .65 : 0);
            if (cost<score) { chosen=route; score=cost; }
        }
        return chosen;
    }

    public bool Safe(Scene scene,Walker actor,FrameRoute route,Ground from,int size)
    {
        var area=route.Area;
        if (route.Exit is not {} exit || !Passage.Free(actor,route) || scene.Follow(area.Target)!=area) return false;
        var covers=new List<Rect>();
        foreach(var w in scene.Through(area))
        {
            if (w.Target!=area.Target)
            {
                if ((w.Target!=0 || w.CoverOnly) && w.Work==area.Work && w.Dpi==area.Dpi) covers.Add(w.Frame);
                continue;
            }
            if (w!=area) return false;
            var fit=WalkTrack.Place(area,bounds,lane,out bool ok,true,size);
            var c=Corridor.For(area,fit,true);
            if (!ok || !WalkPolicy.Open(Ground.Of(c),c.Radius,fit.AnchorY,fit.TravelScale,
                VisibleEdges.Covers(scene,area,covers)).Contains(exit))
                return false;
            var body=WalkTrack.Place(area.Floor,bounds,lane,out _,false,size);
            int side=route.X<area.Frame.Left+area.Frame.Width*.5?-1:1;
            return FrameRoute.Make(area,from,body,covers,side,route.Rope,route.Exit)==route;
        }
        return false;
    }
}

internal readonly record struct ClimbDrawing(FrameRoute Route, RailPose Pose);

// During the vertical trip the original ground remains the recovery surface.
// Avoid polling the entire desktop in the render loop.
internal sealed class ClimbRun(FrameRoute route,FrameRoute surveyed,Ground ground,WalkTrack track)
{
    public FrameRoute Route => route;
    public Point? DrawnFoot { get; set; }
    public WalkTrack Track => track;
    public RailPose Pose { get; private set; }=route.At(0);
    private double elapsed,check,handPhase;
    public bool Tick(Scene scene,ClimbPlanner planner,Walker actor,int size,double now,double dt)
    {
        double next=elapsed+MotionV4.Delta(dt);
        if(now>=check || next>=route.Duration || elapsed<route.Summit && next>=route.Summit)
        {
            if(!planner.Safe(scene,actor,surveyed,ground,size)) return false;
            check=now+.16;
        }
        elapsed=next;
        var pose=route.At(elapsed);
        // Accumulate hand travel without modifying the route, summit or landing.
        handPhase+=Math.Abs(pose.Y-Pose.Y)*actor.Tempo.Scale/(16*route.Scale);
        Pose=pose.Phase is RailPhase.Rope or RailPhase.Ladder or RailPhase.Edge
            ? pose with {Frame=(int)handPhase & 1} : pose;
        return true;
    }
    public WalkResult Draw(Walker actor)
    {
        bool jump=Pose.Phase is RailPhase.Catch or RailPhase.Crest;
        var routeFloor=Corridor.For(route.Area.Floor,track,false);
        actor.Place(routeFloor,Pose.X,true,Pose.Y<ground.Y ? route.Area.Target : ground.Id);
        var action=new Performance(Pose.X,0,new Pose(0,jump && route.LandX>route.X,0),
            jump ? actor.Rails.Jump : actor.Rails.Frame(Pose.Frame));
        return new(track,action,new TransitPoint(ground,Pose.X,Pose.Y,TravelMode.Climb,elapsed*1000),
            jump,false,new ClimbDrawing(route,Pose));
    }
}
