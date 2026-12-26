using System.Windows;

namespace Avatar;

internal static class TeamOcclusion
{
    internal static void Run()
    {
        VideoMoved();
        BossOnNeighbour();
    }

    private static void VideoMoved()
    {
        var g=new GroupRestChecks.Room(6);
        var original=g.Video(200,2000,430);
        g.Plan.Automatic=true;
        g.Plan.Choose(DayMode.Video,original,g.Now);
        g.Plan.SetTargetCovers([]);
        for(int i=0;i<40*30 && g.Pets.Count(p=>p.WatchingVideo)<2;i++)g.Tick();
        var viewer=g.Pets.First(p=>p.WatchingVideo);
        var x=viewer.X;
        var other=original with { Work=new Rect(0,-60,2400,1020),Frame=new Rect(-.5,0,2000,430) };
        g.Plan.UpdateTarget(other);
        g.Tick();
        Checks.Check(viewer.GroupSeated && !viewer.WatchingVideo && viewer.X==x,
            "an unknown stack over a half-point bridge preserves the existing video seat");
        g.Plan.SetTargetCovers([]);
        g.Tick();
        Checks.Check(viewer.WatchingVideo && viewer.X==x,
            "a confirmed half-point fragment still reaches this viewer");
        var away=other with { Frame=new Rect(0,0,2000,430) };
        g.Plan.UpdateTarget(away);
        g.Tick();
        Checks.Check(!viewer.GroupSeated && !viewer.WatchingVideo && viewer.X==x &&
            g.Plan.Protects(original.Target) && g.Plan.TargetVisible(g.Floor.Work)==null,
            "a target touching only the display boundary releases its viewer even before inventory order returns");
        g.Plan.UpdateTarget(original);
        g.Plan.SetTargetCovers([]);
        g.Tick();
        Checks.Check(!viewer.WatchingVideo && viewer.X==x,
            "a returning video does not revive a seat already released on the previous display");
    }

    private sealed class Desk(DesktopArea area,Rect? active):IEnvironmentSource
    {
        public Reading Read()=>new(area,0);
        public Rect? ActiveWorkFrame(double now)=>active;
    }

    private static void BossOnNeighbour()
    {
        var left=new Rect(-1600,0,1600,900);
        var right=new Rect(0,0,1600,900);
        var floor=new DesktopArea(right,1,Monitor:new(0,0,1600,950));
        var active=new CoverWindow(81,4,new(-1600,0,2050,900),Active:true)
            .OnDisplay(left,new(-1600,0,1600,940),false).OnDisplay(right,floor.Monitor,false);
        var snapshot=DesktopActivities.ActiveCover([active]);
        var reversed=new CoverWindow(81,4,new(-450,0,2050,900),Active:true)
            .OnDisplay(right,floor.Monitor,false).OnDisplay(left,active.Monitor,false);
        Checks.Check(DesktopActivities.FrameForWork(snapshot,default)==active.Monitor &&
            DesktopActivities.FrameForWork(snapshot,right)==active.Bounds &&
            DesktopActivities.FrameForWork(snapshot,left)==active.Monitor &&
            DesktopActivities.FrameForWork(snapshot,right)==active.Bounds &&
            DesktopActivities.FrameForWork(reversed,left)==reversed.Bounds &&
            DesktopActivities.FrameForWork(reversed,right)==floor.Monitor,
            "the same observed foreground resolves on first placement and after either direction of a display change");
        var front=DesktopActivities.ActiveFrame([active],right);
        var scene=new Scene(new Desk(floor,front));
        var space=new MeetingSpace(new Random(17));
        space.Plan.Automatic=true;
        space.Plan.Choose(DayMode.Boss,floor with {Target=17,Frame=new Rect(1000,100,600,800)},1);
        var pet=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(33));
        space.Attach(pet);
        var path=WalkTrack.Place(floor,new Rect(120,110,60,90),0,out _);
        var route=Corridor.For(floor,path,false);
        pet.Advance(route,path,default,false,0,1);
        pet.Place(route,230,false);
        for(int i=1;i<=300;i++)
        {
            double now=1+i*.025;
            scene.Update(now);
            pet.ObserveGame(scene,now);
            pet.PassingBehind=pet.X-route.Radius<450;
            pet.Advance(route,path,default,false,.025,now);
        }
        Checks.Check(pet.X-route.Radius>=450 && pet.X+route.Radius<=1000 && pet.ClearOfFront,
            "a quiet boss observer leaves a neighbouring overhang and settles before the selected game");
        var spans=active with {Bounds=new Rect(-1600,0,3200,900)};
        spans=spans.OnDisplay(right,floor.Monitor,false);
        Checks.Check(front==active.Bounds && DesktopActivities.ActiveFrame([active])==active.Monitor &&
            DesktopActivities.ActiveFrame([active],left)==active.Monitor &&
            DesktopActivities.ActiveFrame([spans],right)==floor.Monitor &&
            DesktopActivities.ActiveFrame([active with {Active=false}],right)==null,
            "local planning preserves the owner's mask, a fully covered second screen and inactive-window rules");
    }
}
