#if PET_QA || PARTNER_TESTS
namespace Avatar;

// This probe arranges a longer meeting outside the game in the isolated
// two-robot app. Both speakers choose their own moves with the ordinary clock.
internal static class FriendGestureQA
{
    internal static int Apply(PetGroup group,ReadOnlySpan<double> d)
    {
        var space=group.Space;
        if(d.Length!=1 || !double.IsFinite(d[0]) || d[0]<0 ||
           group.Pets.Count!=2 || group.Pets.Any(p=>p.Spec.Character!=null) ||
           !space.Plan.Automatic || space.Plan.Mode!=DayMode.Hunt)return -1;
        if(space.At(0) is not {} a || space.At(1) is not {} b ||
           group.Pets.Any(p=>!p.Walking || p.Library.Groups[4][0].Pending ||
               !LocalLife.ThoughtReady(p.Library.Groups[13])))return 0;
        return space.StartGestureSample(a,b,d[0]);
    }
}

internal sealed partial class MeetingSpace
{
    internal int StartGestureSample(Walker a,Walker b,double now)
    {
        static bool Ready(Walker p)=>p.Ready && !p.Idle && !p.InHome && !p.InTransit &&
            !p.Touching && !p.PointerDown && !p.PlayingPointer && !p.LedgeEngaged &&
            p.Route.Platform.Window==0 && p.Options.Lifestyle!=Intensity.Off;
        if(Moving || !Ready(a) || !Ready(b) || !a.Route.Aligned(b.Route) ||
           Plan.Target is not {Target:not 0} target || target.Frame.Width<=0)return 0;
        double left=a.Route.Left,right=a.Route.Right;
        if(target.Frame.Left-left>=right-target.Frame.Right)right=Math.Min(right,target.Frame.Left);
        else left=Math.Max(left,target.Frame.Right);
        double x=(left+right)*.5,offset=Threshold(a,b)*.61;
        if(x-offset-a.Route.Radius<left || x+offset+b.Route.Radius>right)return -1;
        EndGreeting(a,now);
        static void Place(Walker actor,double x)
        {
            actor.Corner.Clear();
            actor.Unbook();
            actor.NewPath();
            actor.Thought.Reset();
            actor.LastSitting=false;
            actor.X=x;
        }
        Place(a,x-offset);
        Place(b,x+offset);
        // Allow the ordinary visibility callbacks to observe the new places.
        if(!a.VisibleOnPath || !b.VisibleOnPath || !AllowsMeeting(a,b,now,null))return 0;
        ref var pair=ref Pair(a,b);
        pair=default;
        pair.Entered=now;
        BeginGreeting(a,b,now,false);
        if(pair.Meeting is not {} line){EndGreeting(a,now);return -1;}
        pair.Meeting=line with {Turns=4};
        a.Greet(true,now,1,line.Bond);
        b.Greet(false,now,1,line.Bond);
        return 1;
    }
}
#endif
