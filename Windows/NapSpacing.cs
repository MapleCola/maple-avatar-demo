using System;

namespace Avatar;

// Rebuild from the live physical order. All callers use the same ordering,
// including when several pets start at exactly the same point. Stationary
// neighbours divide a support into independent, reachable intervals.
internal readonly ref struct RestRow
{
    private readonly Walker actor;
    private readonly ReadOnlySpan<int> lanes;
    private readonly double left,right;
    public int Count=>lanes.Length;
    public int Index { get; }
    public double Space { get; }
    public bool LeftBlocked {get;}
    public bool RightBlocked {get;}
    public bool BesideHouse {get;}
    public int RestSide {get;}
    public Walker this[int index]=>actor.Space.At(lanes[index])!;
    private static bool Before(Walker a,Walker b,bool nap)
    {
        if(a.X!=b.X) return a.X<b.X;
        bool movable=nap ? a.CanSettle:a.CanWalk;
        if(movable!=(nap ? b.CanSettle:b.CanWalk)) return movable==(a.X>a.Route.Center);
        return a.Lane>b.Lane;
    }

    public RestRow(Walker pet,Span<int> order,bool nap,bool includeCornerWalkers=false)
    {
        actor=pet;
        int count=0;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            if(pet.Space.At(i) is not { Ready:true,InTransit:false } peer ||
               !pet.Route.Aligned(peer.Route) || pet.Space.IsHeld(peer)) continue;
            if(peer!=pet && (nap ? !peer.PlacedForRest || !pet.Idle && peer.PassingBehind :
               peer.CanWalk && (!peer.Corner.Approaching || peer.Corner.Departing))) continue;
            int slot=count++;
            while(slot>0 && Before(peer,pet.Space.At(order[slot-1])!,nap))
            {
                order[slot]=order[slot-1];
                slot--;
            }
            order[slot]=i;
        }
        int start=0,end=count,index=order[..count].IndexOf(pet.Lane);
        left=pet.Route.Left;right=pet.Route.Right;
        for(int i=0;i<count;i++)
        {
            var p=pet.Space.At(order[i])!;
            // For a new voluntary pause, allow for the whole upcoming row.
            // Waiting pets will make space when the last walker joins.
            if(i==index || (nap ? p.CanSettle:p.CanWalk) ||
                includeCornerWalkers && p.CanWalk && p.Corner.Active) continue;
            if(i<index) {start=i+1;left=Math.Max(left,p.X+p.Route.Radius);}
            else {end=i;right=Math.Min(right,p.X-p.Route.Radius);break;}
        }
        lanes=order[start..end];
        Index=index-start;
        double free=right-left;
        for(int i=0;i<lanes.Length;i++) free-=2*pet.Space.At(lanes[i])!.Route.Radius;
        LeftBlocked=left>pet.Route.Left;
        RightBlocked=right<pet.Route.Right;
        // Reserve only a place to sit. Never change the walking support,
        // the meaning of a fixed neighbour, or the order of either line.
        if(Count>0 && free>0 && HasPorch(pet))
        {
            var house=HomeRoom.Bounds(pet.Space.Plan,pet.Route.FloorArea);
            if(!house.IsEmpty && house.Bottom>=pet.Route.Platform.Floor-.5 &&
                house.Left<right && house.Right>left)
            {
                double lo=Math.Max(left,house.Left),hi=Math.Min(right,house.Right);
                int a=0,b=Count;
                while(a<Count && Width(a,Count)>right-hi)a++;
                while(b>0 && Width(0,b)>lo-left)b--;
                // If either corner can already hold the entire row, keep
                // the normal pair and preference logic on that stretch.
                if(a<=b && (nap || a!=0 || b!=Count))
                {
                    // Keep an outer corner open on each side when possible.
                    // A nap preserves the current side and gaps where it can.
                    int split=Split();
                    if(nap)
                    {
                        split=0;
                        while(split<Count && this[split].X<(lo+hi)*.5)split++;
                    }
                    else if(Count==2 && (a==0 || b==Count))split=a==0 ? 0:Count;
                    split=Math.Clamp(split,a,b);
                    if(split>0 && split<Count)RestSide=Index<split ? -1:1;
                    if(Index<split) {lanes=lanes[..split];right=lo;}
                    else {lanes=lanes[split..];Index-=split;left=hi;}
                    free=right-left-Width(0,Count);
                    BesideHouse=true;
                }
            }
        }
        Space=free;
    }

    internal static bool HasPorch(Walker pet)=>pet.Space.Plan.Mode==DayMode.Free &&
        pet.Route.Platform.Window==0 && pet.Space.Plan.HomeVisible &&
        pet.Space.Plan.HomeScreen==pet.Route.Platform.Work;

    private double Width(int from,int end)
    {
        double width=0;
        for(int i=from;i<end;i++) width+=2*this[i].Route.Radius;
        return width;
    }
    public int Split()
    {
        if(Count<=2) return 1;
        int a=2,b=Count-2;
        double dpi=actor.Route.Dpi;
        double first=Math.Max(Width(0,a)+(a-1)*6*dpi,Width(a,Count)+(b-1)*6*dpi);
        double second=Math.Max(Width(0,b)+(b-1)*6*dpi,Width(b,Count)+(a-1)*6*dpi);
        if(Count==6 && Math.Min(first,second)+8*dpi>(right-left)*.5) return 3;
        return first<=second ? a:b;
    }

    // If even touching silhouettes cannot fit, distribute the available
    // center-to-center span in proportion to each pair's true widths.
    private double Compact()
    {
        double first=this[0].Route.Radius,last=this[Count-1].Route.Radius;
        double span=right-left-first-last;
        if(span<=0 || Count<2) return actor.Route.Clamp((left+right)*.5);
        double share=(Width(0,Index)+actor.Route.Radius-first)/(span-Space);
        return actor.Route.Clamp(left+first+share*span);
    }

    public double Corner(int side)
    {
        if(Space<0) return Compact();
        double dpi=actor.Route.Dpi;
        double gap=Count>1 ? Math.Min(6*dpi,Space/(Count-1)):0;
        double margin=Math.Min(8*dpi,(Space-gap*(Count-1))*.5);
        return side<0 ? left+margin+Width(0,Index)+Index*gap+actor.Route.Radius :
            right-margin-Width(Index+1,Count)-(Count-1-Index)*gap-actor.Route.Radius;
    }

    public double StepToward(double goal)
    {
        if(goal<actor.X && Index>0)
        {
            var p=this[Index-1];
            double gap=Space<0 ? 0:p.Route.Radius+actor.Route.Radius;
            return Math.Max(goal,Math.Min(actor.X,p.X+gap));
        }
        if(goal>actor.X && Index+1<Count)
        {
            var p=this[Index+1];
            double gap=Space<0 ? 0:p.Route.Radius+actor.Route.Radius;
            return Math.Min(goal,Math.Max(actor.X,p.X-gap));
        }
        return goal;
    }

    // Preserve every existing gap that fits. Project overlapping positions
    // from left to right while reserving enough room for all later walkers.
    public (double Min,double Max) Nap()
    {
        if(Space<0)
        {
            double tight=StepToward(Compact());
            return (tight,tight);
        }
        double gap=Count>1 ? Math.Min(4*actor.Route.Dpi,Space/(Count-1)):0;
        double slack=Space-gap*(Count-1),start=left,offset=0;
        for(int i=0;i<=Index;i++)
        {
            var p=this[i];
            start+=p.Route.Radius;
            offset=Math.Max(offset,Math.Min(slack,p.X-start));
            if(i!=Index) start+=p.Route.Radius+gap;
        }
        if(Math.Abs(start+offset-actor.X)>.001)
        {
            double next=StepToward(start+offset);
            return (next,next);
        }
        double low=Index==0 ? left:this[Index-1].X+this[Index-1].Route.Radius+gap;
        double high=Index==Count-1 ? right:this[Index+1].X-this[Index+1].Route.Radius-gap;
        return (Math.Min(actor.X,low+actor.Route.Radius),Math.Max(actor.X,high-actor.Route.Radius));
    }
}

internal sealed partial class Walker
{
    private readonly record struct NapEdge(double Min,double Max)
    {
        public double Stop(double x)=>Math.Clamp(x,Min,Max);
    }

    // Use only the existing shared activity signal. Near the end of a quiet
    // minute, let a normal stroll end beside the other walker, not inside it.
    // A reservation, a gesture or a drag always takes priority.
    internal bool CanSettle=>CanWalk && options.Lifestyle!=Intensity.Off && !Corner.Active;
    internal bool PlacedForRest=>Ready && !InTransit && !Touching && !PointerDown &&
        !FinishingDrop && !AwaitingLanding && !Occluded && !Booking.HasValue &&
        !Rail.HasValue && !Approach.HasValue;

    private NapEdge? NapBoundary(bool idle,bool allowLife)
    {
        if(!idle && (!allowLife || Pace>.025 || Life.Current.HasValue || PassingBehind) ||
            !CanSettle || space.Moving || space.IsReacting(this) || !PlacedForRest || space.At(Lane)!=this) return null;
        Walker? peer;
        if(space.Registered>2 || RestRow.HasPorch(this))
        {
            Span<int> order=stackalloc int[MeetingSpace.MaxPets];
            var row=new RestRow(this,order,true);
            if(row.Count<2 && !row.LeftBlocked && !row.RightBlocked && !row.BesideHouse) return null;
            if(row.Count!=2 || row.LeftBlocked || row.RightBlocked || row.BesideHouse)
            {
                if(LastSitting && (!idle || Dozing || row.BesideHouse)) return null;
                var limits=row.Nap();
                return new(limits.Min,limits.Max);
            }
            peer=row[1-row.Index];
        }
        else peer=space.Other(this);
        if(peer is not { PlacedForRest:true } || !Route.Aligned(peer.Route) ||
            !idle && peer.PassingBehind) return null;

        double gap=Route.Radius+peer.Route.Radius+4*Route.Dpi;
        bool left=X<peer.X || X==peer.X && Lane>peer.Lane;
        if(X==peer.X && !peer.CanSettle)
            left=X>Route.Center;
        double sign=left?-1:1;
        // Leave an existing seat alone whenever the other walker can make
        // room. Never wake a sleeping pet or move an already settled corner.
        if(LastSitting && (!idle || Dozing ||
            peer.CanSettle && (!peer.LastSitting || Lane<peer.Lane) &&
            Math.Abs(peer.Route.Clamp(X-sign*gap)-X)>=gap-.001)) return null;
        double stop=Route.Clamp(peer.X+sign*gap);
        return left ? new(double.NegativeInfinity,stop):new(stop,double.PositiveInfinity);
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
