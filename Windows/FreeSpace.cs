using System;

namespace Avatar;

internal sealed partial class Scene
{
    // Read the same bounded survey as a possible climb. Only the floor strip
    // at body height matters. A ledge can remain usable above a narrow strip.
    internal Ground? LocalMargin(Walker actor,Ground floor,bool settled)
    {
        if(!HasWindowInventory || snapshot==null || snapshot.Count==0 && !settled)return null;
        var route=actor.Route;
        double dpi=route.Dpi, radius=route.Radius;
        Span<(double Left,double Right)> cuts=stackalloc (double,double)[WindowBand.MaxSurfaces];
        int count=0;
        foreach(var w in snapshot)
        {
            var r=w.Frame;
            if(r.Width<=0 || r.Height<=0 || r.Bottom<=floor.Y-actor.AboveFloor || r.Top>=floor.Y ||
                r.Left>=route.Right || r.Right<=route.Left)continue;
            cuts[count++]=(r.Left-8*dpi,r.Right+8*dpi);
        }
        if(count==0 && !settled)return null;
        cuts[..count].Sort();
        double left=route.Left,widest=0;
        var here=floor with {Left=route.Right,Right=route.Left};
        for(int i=0;i<=count;i++)
        {
            double right=i==count ? route.Right:cuts[i].Left;
            widest=Math.Max(widest,right-left);
            if(actor.X>=left && actor.X<=right)here=floor with {Left=left+radius,Right=right-radius};
            if(i<count)left=Math.Max(left,cuts[i].Right);
        }
        // A gap for two with less than one ordinary walking leg to spare.
        // Never add the widths of gaps separated by a window.
        double companion=0;
        foreach(var peer in new Passage.Neighbours(actor))
            if(!peer.InHome && route.Aligned(peer.Route))
                companion=Math.Max(companion,peer.Route.Radius);
        double seats=2*radius+(companion>0 ? 2*companion+6*dpi : 0);
        return settled || widest<seats+100*dpi ? here:null;
    }
}

internal sealed partial class Walker
{
    internal bool HasRestSeat=>frames.Seat is {Walkable:true};
    internal bool ChoosingRest(double dt)=>dt>0 && pause<=dt && Remaining<=.001 && !goals.Visiting &&
        !Life.Current.HasValue && !LastSitting && !Idle && !InHome && !Dozing && VisibleOnPath && HasRestSeat;
    internal double RestChoice()=>(random??Random.Shared).NextDouble();
}

internal sealed partial class CornerRest
{
    private Ground? margin,considered;
    private int cycles;
    internal bool Brief=>cycles>0;
    private bool finished,ready;

    // Do not spend the same end of a blink on two neighbours, even if both
    // callbacks run before this walker draws its next pose.
    internal bool OpenToCompany=>ready && !showing;
    internal bool Finished=>finished;
    internal void ConsumePause()=>finished=ready=false;

    internal bool SharesMargin(Walker self,Walker other)=>margin is {} strip &&
        other.X-other.Route.Radius>=strip.Left-self.Route.Radius &&
        other.X+other.Route.Radius<=strip.Right+self.Route.Radius;

    private bool RestByWindow(Walker actor,Ground gap,double dt)
    {
        if(Active)
        {
            if(!actor.HasRestSeat || !gap.Supports(Target) || !showing && blinkCount>=cycles)
            {
                Clear();
                return false;
            }
            if(Waiting)Elapsed+=dt;
            return true;
        }
        if(considered!=null || gap.Left>gap.Right || !actor.ChoosingRest(dt) ||
           actor.X<gap.Left-actor.Route.Radius || actor.X>gap.Right+actor.Route.Radius)return false;
        var route=actor.Route;
        double lo=gap.Left,hi=gap.Right,r=route.Radius,dpi=route.Dpi;
        if(RestRow.HasPorch(actor))
        {
            var house=HomeRoom.Bounds(actor.Space.Plan,route.FloorArea);
            if(!house.IsEmpty && house.Bottom>gap.Y-actor.AboveFloor)
            {
                if(actor.X<house.Left+house.Width*.5)hi=Math.Min(hi,house.Left-r);
                else lo=Math.Max(lo,house.Right+r);
            }
        }
        bool company=false;
        foreach(var peer in new Passage.Neighbours(actor))
        {
            if(!route.Aligned(peer.Route) || peer.InTransit || peer.InHome ||
                !peer.Corner.Active && peer.CanWalk && !peer.Idle && !peer.LastSitting &&
                !peer.Space.IsReacting(peer) && !peer.Life.Busy)continue;
            double at=peer.Corner.Active ? peer.Corner.Target:peer.X;
            double clearance=r+peer.Route.Radius+6*dpi;
            if(at<lo-clearance || at>hi+clearance)continue;
            if(at<=(lo+hi)*.5)lo=Math.Max(lo,at+clearance);
            else hi=Math.Min(hi,at-clearance);
            company|=peer.Corner.Brief;
        }
        if(lo>hi)return false;
        // Only this walker opts in. A new survey of the same spot does not
        // ask again, and leaving it is always ordinary walk-through travel.
        considered=gap;
        double choice=actor.RestChoice();
        if(choice>(company ? .76:.51)+.14*actor.Life.Needs.Fatigue)return false;
        actor.NewPath();
        Side=gap.Left+gap.Right<=2*route.Center ? -1:1;
        // Leave room for a neighbour when possible. At an interior gap
        // inset the first seat away from *both* edges of the windows.
        double slack=Math.Max(0,hi-lo-(company ? 0:2*r+6*dpi));
        bool interior=gap.Left>route.Left+r && gap.Right<route.Right-r;
        double inset=interior && !company ? slack*.5 : Math.Floor(choice*Math.Min(16*dpi,slack));
        Target=step=Side<0 ? lo+inset:hi-inset;
        cycles=2+(int)(3*actor.RestChoice());
        ready=true;
        return true;
    }
}
