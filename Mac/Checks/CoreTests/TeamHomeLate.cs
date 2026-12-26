using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    // Unlike AppKit, the WPF house votes with each driver's last complete
    // floor before the next movement tick. Use a geometry-only source.
    private static void CheckTeamHomeLate()
    {
        var source=new WindowsSource {DropPixel=true};
        DesktopArea Load(int height)
        {
            if(!source.Sync([0,0,1,0,0,0,0,0,0,24,1440,height,0,0,1440,900]))
                throw new Exception("work area packet rejected");
            return source.At(new Point(650,420))!.Value;
        }
        var first=Load(842);
        var t=new Tour(new World(),124,scene:new Scene(source));
        var plan=t.Space.Plan;
        t.Actor.SizePercent=70;
        var seat=t.Actor.ManualFrames(7)[0];
        seat.Frame=Sample.Make(seat);
        plan.Automatic=true;
        plan.Choose(DayMode.Rest,null,0);
        plan.SetHomeOffset(new Point(.5,.5));
        plan.HomeScreen=first.Work;
        plan.HomeFloorHint=first;
        t.Tick();
        var contact=HomeRoom.Seat(HomeRoom.Bounds(plan,first),4);
        if(!t.Actor.DropInRoom(t.Scene,first,contact,contact,t.Time))throw new Exception("seat not accepted");
        for(int i=0;i<32;i++)t.Tick();
        if(!t.Actor.GroupSeated)throw new Exception("late panel fixture did not settle");
        t.Actor.BeginMenu();
        var old=t.At.Foot;
        var next=Load(786);
        t.Scene.Update(t.Time,force:true);
        t.Tick();
        Check(plan.HomeScreen==first.Work && t.Actor.InHome && t.Actor.Checking &&
            t.At.Foot.X==old.X && t.At.Foot.Y==old.Y,"the guest stays with the last published house during a pending panel resize");
        var vote=plan.HomeVote(t.Motion.DisplayArea.Floor);
        if(vote!=next)throw new Exception("next native frame kept a stale floor");
        plan.HomeScreen=vote.Work;
        plan.HomeFloorHint=vote;
        t.Tick();
        Check(t.Actor.GroupSeated && t.Actor.Checking && t.Actor.IndoorSeat==4 &&
            t.At.Foot.X==old.X && Math.Abs(t.At.Foot.Y-old.Y+28)<.001,
            "the next native house vote and its upper seat advance together without a new monitor poll loop");
    }
}
