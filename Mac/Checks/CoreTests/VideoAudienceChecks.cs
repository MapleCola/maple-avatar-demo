using System.Windows;
using Room=Avatar.GroupRestChecks.Room;

namespace Avatar;

internal static class VideoAudienceChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"video "+label);
    public static void Run()
    {
        View();
        OrderedWindows();
        Packets();
        Continuity();
        SideSeats();
        CrowdedMargin();
        OccupiedEdge();
        LocalHop();
    }

    private static void View()
    {
        var left=new Rect(-1600,-50,1600,900);
        var right=new Rect(0,-50,1600,900);
        var target=new DesktopArea(left,1.5,10,new(-300,0,620,300));
        var a=new Rect(-300,0,310,300);
        var b=new Rect(10,0,310,300);
        var plan=new ActivityPlan {Automatic=true};
        plan.Choose(DayMode.Video,target,1);
        int revision=plan.Revision;
        Check(plan.TargetVisible(left)==null,"selection alone does not establish Z order");
        plan.SetTargetCovers([a]);
        Check(plan.TargetVisible(left)==false && plan.TargetVisible(right)==true,
            "only the display with an exposed fragment can host observers");
        plan.SetTargetCovers([a,b]);
        Check(plan.TargetVisible(left)==false && plan.TargetVisible(right)==false &&
            plan.Protects(10) && plan.Revision==revision,"two nearer windows obscure the target without releasing it");
        plan.SetTargetCovers([a,new(9.5,0,310,300),new(319.5,0,.5,299.5)]);
        Check(plan.TargetVisible(right)==true && plan.TargetVisible(new(319.5,299.5,.5,.5))==true &&
            plan.TargetVisible(new(318.5,299.5,1,.5))==false,"overlapping cuts leave one backing pixel at 2x");
        plan.UpdateTarget(target with {Frame=new(-240,30,620,300)});
        Check(plan.TargetVisible(left)==null,"the previous cover sample cannot be reused after moving");
        plan.SetTargetCovers([]);
        Check(plan.TargetVisible(left)==true && plan.TargetVisible(right)==true,"known empty front stack is visible");
        plan.UpdateTarget(null);
        Check(plan.TargetVisible(left)==null && plan.Mode==DayMode.Video && !plan.Protects(10),
            "no stale geometry during a missing or minimized sample");
        plan.Choose(DayMode.Game,target,2);
        plan.SetTargetCovers([a]);
        Check(plan.TargetVisible(new(-300,60,1,50))==false && plan.TargetVisible(new(319,60,1,50))==true,
            "ordinary games can ask about a single real edge");
    }

    private sealed class VideoDesktop(CoverWindow selected):IActivityWindows
    {
        public ActivityKey CaptureForeground()=>new(selected.Id,selected.Owner);
        public ActivityWindow? Probe(ActivityKey key)=>new(selected,
            new(new Rect(0,0,1600,900),1,selected.Id,selected.Bounds));
        public IReadOnlyList<CoverWindow> Inventory(double now)=>throw new Exception("unexpected desktop scan");
    }

    private static void OrderedWindows()
    {
        var target=new CoverWindow(11,3,new(200,90,620,300));
        var rear=new CoverWindow(12,3,target.Bounds);
        var first=new CoverWindow(13,4,new(200,90,310,300),Maximized:true,Monitor:new(0,0,1600,900));
        var second=new CoverWindow(14,4,new(510,90,310,300));
        var plan=new ActivityPlan {Automatic=true};
        var group=new DesktopActivities();
        var source=new VideoDesktop(target);
        group.Remember(source);
        Check(group.Choose(plan,DayMode.Video,source,1,out _),"Windows binder selects the captured target");
        group.ObserveTarget(plan,[first,target,rear],true,2);
        Check(plan.TargetVisible(target.Bounds)==true && plan.TargetVisible(first.Bounds)==false,
            "a rear window and an expanded screen mask do not cover the target");
        group.ObserveTarget(plan,[first,second,target],true,3);
        Check(plan.TargetVisible(target.Bounds)==false && plan.Protects(11),
            "two actual front windows cover the target without releasing input protection");
        group.ObserveTarget(plan,[target],false,4);
        Check(plan.TargetVisible(target.Bounds)==null,"uncertain inventory cannot confirm a front target");
        group.ObserveTarget(plan,[rear],true,5);
        Check(group.WithTarget([rear],5).Count==2 && plan.TargetVisible(target.Bounds)==null,
            "a protective copy appended after observation cannot establish order");
        group.ObserveTarget(plan,[target with {Owner=30}],true,6);
        Check(plan.TargetVisible(target.Bounds)==null,"reused IDs are not new viewing opportunities");
        group.ObserveTarget(plan,[target with {Bounds=second.Bounds}],true,7);
        Check(plan.TargetVisible(target.Bounds)==null,"cached positions wait for a matching snapshot");
    }

    private static void Packets()
    {
        var plan=new ActivityPlan {Automatic=true};
        double[] select=[2,1,1,1,40,-300,0,620,300,-1600,-50,1600,900,1,1];
        double[] packet=[..select,2,-300,0,310,300,10,0,310,300];
        var target=new Rect(-300,0,620,300);
        Check(Mac.SetDay(plan,packet)==1 && plan.Protects(40) && plan.TargetVisible(target)==false,
            "AppKit packet distinguishes a selected but entirely covered target");
        int revision=plan.Revision;
        packet[14]=0;
        packet[^2]=309;
        Check(Mac.SetDay(plan,packet)==1 && plan.Revision==revision && plan.TargetVisible(target)==true,
            "a one-point opening needs no new mode selection");
        packet[1]=-1;
        packet[15]=1.5;
        Check(Mac.SetDay(plan,packet)==-1 && plan.HomeSide==1 && plan.TargetVisible(target)==true,
            "malformed front stack cannot mutate the live plan");
        Check(Mac.SetDay(plan,select[..14])==1 && plan.TargetVisible(target)==null,
            "legacy packets retain the target without asserting visibility");
    }

    private static Room Ready(int count,double x,double width,double height)
    {
        var g=new Room(count);
        g.Plan.Automatic=true;
        g.Plan.Choose(DayMode.Video,g.Video(x,width,height),g.Now);
        g.Plan.SetTargetCovers([]);
        return g;
    }

    private static void Continuity()
    {
        var g=Ready(6,200,2000,430);
        for(int i=0;i<40*30 && g.Pets.Count(p=>p.WatchingVideo)<2;i++)g.Tick();
        var viewers=g.Pets.Where(w=>w.WatchingVideo).ToArray();
        Check(viewers.Length>=2 && viewers.Length<6 && viewers.All(p=>g.Results[p.Lane].Sitting),
            "some walkers independently settle at their own positions");
        var first=viewers[0];var friend=viewers[1];
        double x=first.X,y=friend.X;
        var window=g.Plan.Target!.Value;
        var bounds=window.Frame;
        g.Plan.SetTargetCovers([new(bounds.X,bounds.Y,bounds.Width-1,bounds.Height)]);
        g.For(3);
        Check(first.WatchingVideo && first.X==x && friend.WatchingVideo && friend.X==y,
            "an exposed sliver preserves safe viewing positions");
        first.PassingBehind=true;
        g.Tick();
        Check(!first.WatchingVideo && friend.WatchingVideo && friend.X==y,
            "a body-only cover affects that walker alone");
        g.Plan.ClearTargetCovers();
        g.For(.5);
        Check(!friend.WatchingVideo && friend.GroupSeated && friend.X==y,
            "unknown order suspends reactions without borrowing a nearby window");
        g.Plan.SetTargetCovers([]);
        g.Tick();
        Check(friend.WatchingVideo && friend.X==y,"the same seat resumes without crossing the floor");
        int revision=g.Plan.Revision;
        g.Plan.SetTargetCovers([new(bounds.Left,0,1000,bounds.Height),new(bounds.Left+1000,0,1000,bounds.Height)]);
        g.Tick();
        Check(g.Pets.All(p=>!p.WatchingVideo) && friend.X==y && g.Plan.Protects(window.Target) && g.Plan.Revision==revision,
            "confirmed coverage releases viewing in place, retaining drawing and input protection");
        g.Plan.SetTargetCovers([]);
        g.Tick();
        Check(!friend.WatchingVideo && friend.X==y && g.Pets.Count(w=>w.WatchingVideo)<6,
            "reappearance does not send all former viewers back to the window");
        g.Plan.SetTargetCovers([bounds]);
        var before=g.Pets.Select(w=>w.Walked).ToArray();
        g.For(14);
        Check(g.Pets.All(w=>!w.WatchingVideo && !w.InHome) &&
              g.Pets.Any(w=>w.Walked>before[w.Lane]) && g.Pets.Any(w=>w.Life.Decisions>0),
            "non-viewers keep ordinary short walks and personal rest or play");
        g.Plan.UpdateTarget(null);
        g.For(2);
        Check(g.Pets.All(w=>!w.WatchingVideo) && g.Plan.Target==null,"absence cannot promote a new audience");
        g.Plan.UpdateTarget(window);
        g.For(2);
        Check(g.Pets.All(w=>!w.WatchingVideo),"geometry alone after restoration is not a new invitation");
        g.Plan.SetTargetCovers([]);
        g.For(18);
        Check(g.Pets.Any(w=>w.WatchingVideo) && g.Pets.Any(w=>!w.WatchingVideo),
            "some walkers can choose to look again after their own activity");
        g.Plan.Choose(DayMode.Free,null,g.Now);
        g.Tick();
        Check(g.Pets.All(w=>!w.WatchingVideo && !w.GroupSeated),"leaving video cancels all viewing seats");
    }

    private static void LocalHop()
    {
        var g=Ready(1,200,2000,410);
        g.Plan.SetTargetCovers([g.Plan.Target!.Value.Frame]);
        var w=g.Pets[0];
        foreach(var slot in g.Frames[0].MotionFrames(6))g.Frames[0].Store(slot,Sample.Make(slot));
        for(int t=0;t<40*60 && Math.Abs(w.X-w.Route.Center)>600;t++)g.Tick();
        // Exercise the regular local decision at a safe floor position.
        // The frequency of this choice is not part of the assertion.
        var faces=new GreetingFrames(g.Frames[0]);
        for(int n=0;n<50 && !w.Life.Burst;n++)w.Life.Pause(w,faces,1.6,g.Now);
        Check(w.Life.Burst,"cached jump can be chosen as an individual break");
        for(int t=0;t<40*3 && g.Results[0].Foot.Mode!=TravelMode.Skip;t++)g.Tick();
        Check(g.Results[0].Foot.Mode==TravelMode.Skip && !w.WatchingVideo && w.Booking==null,
            "an available local jump is played without launching toward a window");
        double x=w.X;
        g.Plan.SetTargetCovers([]);
        for(int t=0;t<40*2 && g.Results[0].Foot.Mode==TravelMode.Skip;t++)
        {
            g.Tick();
            if(w.WatchingVideo || w.X!=x || g.Results[0].Foot.Ground.Id!=0)
                throw new Exception("a returning video interrupted an in-place jump");
        }
        Check(g.Results[0].Foot.Mode!=TravelMode.Skip,"a jump finishes before looking again");
    }

    private static void CrowdedMargin()
    {
        var g=new Room(2);
        var w=g.Pets[0];var friend=g.Pets[1];
        var floor=Ground.Of(w.Route);var other=Ground.Of(friend.Route);
        var rng=new Random(66);
        double margin=2*Math.Max(w.Route.Radius,friend.Route.Radius)+24;
        g.Plan.Automatic=true;
        g.Plan.Choose(DayMode.Video,g.Video(margin,g.Floor.Work.Width-2*margin),g.Now);
        g.Plan.SetTargetCovers([]);
        foreach(bool left in new[]{true,false})
        {
            w.X=left ? floor.Left : floor.Right;
            friend.X=left ? other.Left+12 : other.Right-12;
            double here=w.X,there=left ? floor.Right : floor.Left;
            Check(w.VideoStroll(floor,there,rng)==there && w.X==here,
                "a crowded margin permits an ordinary through walk without moving anyone");
            double near=here+(left ? 14:-14);
            Check(w.VideoStroll(floor,near,rng)==near,
                "sharing a margin still allows a local stop");
            friend.PassingBehind=true;
            Check(Math.Abs(w.VideoStroll(floor,there,rng)-here)<margin,
                "a hidden passer does not send the remaining walker across the display");
            friend.PassingBehind=false;
        }
    }

    private static void OccupiedEdge()
    {
        var g=Ready(2,630,1140,960);
        for(int t=0;t<40*45 && !g.Pets.Any(p=>p.WatchingVideo);t++)g.Tick();
        var viewer=g.Pets.Single(p=>p.WatchingVideo);
        var walker=g.Pets.Single(p=>p!=viewer);
        var floor=Ground.Of(walker.Route);var seat=Ground.Of(viewer.Route);
        var window=g.Plan.Target!.Value.Frame;
        foreach(bool left in new[]{true,false})
        {
            double edge=left ? floor.Left:floor.Right;
            walker.X=edge+(left ? 200:-200);
            double held=viewer.X=left ? seat.Left:seat.Right;
            double to=walker.VideoStroll(floor,edge,new Random(1));
            Check(viewer.X==held && viewer.WatchingVideo && floor.Supports(to) &&
                Math.Abs(to-held)>.5*MeetingSpace.Threshold(walker,viewer) &&
                (left ? to+walker.Route.Radius<window.Left : to-walker.Route.Radius>window.Right),
                "a walk ending on a viewer at the wall may pause alongside without displacing the viewer");
        }
    }

    private static void SideSeats()
    {
        foreach(int count in new[]{1,2,6})
        {
            var g=Ready(count,630,1140,960);
            int maximum=0;
            bool protectedFeet=true;
            for(int t=0;t<40*45;t++)
            {
                g.Tick();
                int watching=0;
                foreach(var p in g.Pets)
                {
                    protectedFeet&=p.Route.Platform.Window==0;
                    if(!p.WatchingVideo)continue;
                    watching++;
                    protectedFeet&=g.Results[p.Lane].Sitting && !g.Ink(p.Lane).IntersectsWith(g.Plan.Target!.Value.Frame);
                }
                maximum=Math.Max(maximum,watching);
            }
            Check(maximum>=1 && (count==1 || maximum<count) && protectedFeet,
                $"no forced full audience, targets or seats under the window among {count} walkers, peak {maximum}");
        }
    }
}
