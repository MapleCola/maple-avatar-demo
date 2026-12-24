using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal enum RailPhase { Catch, Rope, Ladder, Edge, Hold, Crest, Arrive, Release }
internal readonly record struct RailPose(double X, double Y, RailPhase Phase, int Frame)
{
    public bool Finished => Phase is RailPhase.Arrive or RailPhase.Release;
}
internal readonly record struct FrameRoute(DesktopArea Area, double X, double Start, double Top,
    double Scale, double Join, bool Rope, Ground? Exit, double LandX)
{
    public bool Conflicts(FrameRoute other,double clearance) =>
        Math.Max(Math.Min(X,LandX),Math.Min(other.X,other.LandX)) <
        Math.Min(Math.Max(X,LandX),Math.Max(other.X,other.LandX))+clearance;
    public double Rise => Start - Top;
    public double Grab => Math.Min(42*Scale, Rise*.22);
    public double Speed => 106*Scale;
    public double Summit => .26 + (Rise-Grab)/Speed;
    private const double HoldSeconds = .53;
    public double Duration => Summit + (Exit.HasValue ? .46 : HoldSeconds);
    public RailPose At(double t)
    {
        t=Math.Clamp(t,0,Duration);
        if (t>=Duration)
        {
            if (Exit is {} g) return new(LandX,g.Y,RailPhase.Arrive,0);
            // Both grips release at the summit. Transit owns the fall from this contact.
            return new(X,Top,RailPhase.Release,0);
        }
        if (t<.26) return new(X, Start-Grab*(1-Math.Pow(1-t/.26,2)),RailPhase.Catch,0);
        double rest=t-Summit;
        if (rest>=0 && Exit is {} e)
        {
            double u=Math.Min(1,rest/.46), s=u*u*(3-2*u);
            return new(X+(LandX-X)*s,Top+(e.Y-Top)*s-4*u*(1-u)*10*Scale,RailPhase.Crest,0);
        }
        if (rest>=0) return new(X,Top,RailPhase.Hold,0);
        double y=Start-Grab-(t-.26)*Speed;
        var phase=y<=Join ? RailPhase.Edge : Rope ? RailPhase.Rope : RailPhase.Ladder;
        return new(X,y,phase,((int)((Start-y)/(16*Scale)))&1);
    }

    // Only the target's own two real borders. Foreground rectangles occlude the
    // rail on its inside, including when the covering window is too narrow to board.
    public static FrameRoute? Make(DesktopArea a, Ground from, WalkTrack body,
        IReadOnlyList<Rect> covers, int side, bool rope, Ground? exit)
    {
        var f=a.Frame; var w=a.Work;
        double s=body.TravelScale, pad=body.AnchorY+4*a.Dpi;
        if (a.Target==0 || from.Id!=0 || f.Width<140*a.Dpi || f.Height<80*a.Dpi ||
            f.Top<w.Top || f.Top>=from.Y || f.Bottom<=w.Top || !(s>0)) return null;
        double x=side<0?f.Left+3*a.Dpi:f.Right-3*a.Dpi;
        if (!from.Supports(x)) return null;
        double top=Math.Max(f.Top,w.Top+pad+14*s);
        if(from.Y-top<110*s || top+28*s>f.Bottom) return null;
        double land=x;
        if(exit is {} g)
        {
            if(g.Id!=a.Target || g.Y!=f.Top || g.Y<w.Top+pad+12*s) return null;
            land=g.Clamp(x-side*12*s);
            if(Math.Abs(land-x)>body.Width*.5+48*s) return null;
            top=f.Top+22*s;
        }
        for(int k=0;k<covers.Count;k++)
        {
            var b=covers[k];
            if (b.Left<=x && b.Right>x && b.Bottom>top && b.Top<from.Y) return null;
        }
        return new(a,x,from.Y,top,s,Math.Min(f.Bottom,from.Y),rope,exit,land);
    }

    // Try side travel for windows whose real top is unreachable or too close to the screen.
    public static IEnumerable<FrameRoute> Routes(Scene scene, DesktopArea home, Rect bounds,
        int lane,int size,Ground from,bool rope,nint repeat=0,bool sideOnly=false)
    {
        if(from.Id!=0) yield break;
        var body=WalkTrack.Place(home.Floor,bounds,lane,out _,false,size);
        var covers=new List<Rect>();
        foreach(var a in scene.Supports(home.Floor))
        {
            if(a.Work!=home.Work || a.Dpi!=home.Dpi)continue;
            if(a.CoverOnly) { covers.Add(a.Frame); continue; }
            if(a.Target==0) continue;
            var fit=WalkTrack.Place(a,bounds,lane,out bool ok,true,size);
            double s=body.TravelScale;
            double head=a.Frame.Top-a.Work.Top-body.AnchorY;
            // An independent climb survey does not require a jump plan or the high-jump switch.
            bool tall=head < 30*body.Scale+12*s+1 || from.Y-a.Frame.Top>Math.Min(520*s,.72*a.Work.Height);
            bool reachableSide=(sideOnly || a.Target==repeat) && from.Y-a.Frame.Top>=160*s && a.Frame.Height>=160*s;
            if (tall || reachableSide)
            {
                var c=Corridor.For(a,fit,true);
                var parts=ok ? WalkPolicy.Open(Ground.Of(c),c.Radius,fit.AnchorY,fit.TravelScale,covers):null;
                for(int side=-1;side<=1;side+=2)
                {
                    FrameRoute? route=null;
                    if(parts!=null)foreach(var p in parts)
                    {
                        route=Make(a,from,body,covers,side,rope,p);
                        if(route.HasValue)break;
                    }
                    if (tall) route??=Make(a,from,body,covers,side,rope,null);
                    if(route is {} r)yield return r;
                }
            }
            covers.Add(a.Frame);
        }
    }
}
