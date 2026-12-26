using System.Windows;
using Room=Avatar.GroupRestChecks.Room;

namespace Avatar;

internal static class TeamSocialRevisitChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"revisit "+label);

    public static void Run()
    {
        // Keep the real visit policy and seat probe. Move the foot directly
        // to the doorway to test the exact deadline independently of speed.
        foreach(var outcome in new[]{"open","covered","lost","expired","busy"})
        {
            var g=new Room(1,1920);
            var p=g.Pets[0];
            g.Plan.HomeScreen=g.Floor.Work;
            g.Plan.Automatic=true;
            var house=HomeRoom.Bounds(g.Plan,g.Floor);
            p.X=-960;
            if(!p.CanVisit || !p.CanReachDoor(house) || !p.Invite(g.Scene,g.Now) ||
               !p.HeadingHome || p.InHome || p.IndoorSeat!=-1)
                throw new Exception("revisit invitation must not claim a chair");
            int probes=g.Probes;
            p.X=p.Route.Clamp(HomeRoom.Door(house,p.X));
            if(outcome=="covered")g.Obstacle=g.Floor.Work;
            if(outcome=="lost")g.Plan.HomeScreen=Rect.Empty;
            if(outcome=="busy")p.PointerDown=true;
            p.UpdateHouseVisit(g.Scene,false,g.Now+(outcome=="expired" ? 16:15.99));
            bool enters=outcome=="open";
            bool scan=enters || outcome=="covered";
            Check(p.InHome==enters && !p.HeadingHome && (p.IndoorSeat>=0)==enters &&
                (g.Probes>probes)==scan,"door and chair at the decision boundary "+outcome);
        }

        var pair=new Room(2);
        var a=pair.Pets[0];
        var b=pair.Pets[1];
        a.RememberExchange(b,20);
        b.RememberExchange(a,20);
        Check(a.AnsweredRecently(b,170) && b.AnsweredRecently(a,170) &&
            !a.AnsweredRecently(b,Math.BitIncrement(170d)) && !a.AnsweredRecently(b,19.9),
            "only the previous 150 seconds can establish familiarity");
        var substitute=new Walker(1,pair.Space,new GreetingFrames(new RestFrames(new Library())),()=>{});
        pair.Space.Attach(substitute);
        Check(!a.AnsweredRecently(substitute,21) && !substitute.AnsweredRecently(a,21) &&
            !b.AnsweredRecently(a,21),"a new friend in a reused lane cannot inherit the old exchange");
    }

    // Same handle, same rectangle, different process after the first
    // departure. Advance the ordinary walker all the way to real landings.
    private sealed class Desk : IEnvironmentSource,IDropSource,ILedgeProbe
    {
        internal readonly DesktopArea Floor=new(new Rect(0,0,1800,900),1);
        internal uint Owner=7;
        private DesktopArea Upper=>Floor with {Target=1,Frame=new Rect(500,500,760,350)};
        public bool HasWindowInventory=>true;
        public Reading Read()=>new(Floor,0);
        public DesktopArea? At(Point p)=>Floor;
        public DesktopArea? Follow(nint id)=>id==1 ? Upper:null;
        public bool Available(nint id)=>id==1;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[Upper];
        public uint? WindowOwner(nint id)=>id==1 ? Owner:0u;
    }

    public static void Owner()
    {
        var desk=new Desk();
        var scene=new Scene(desk);
        var space=new MeetingSpace(new Random(14));
        space.Plan.Automatic=true;
        var actor=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(334))
        {
            SizePercent=100,
            Options=new(true,8,Intensity.Auto,Intensity.Auto,Intensity.Off,Intensity.Off)
        };
        space.Attach(actor);
        var motion=new WalkMotion(new Rect(125,145,50,57),0,new Random(112));
        double now=201;
        void Reach(nint target)
        {
            for(int i=0;i<120*40;i++)
            {
                now+=.025;
                scene.Update(now);
                var result=motion.Advance(scene,desk.Floor,actor,default,false,false,.025,now);
                motion.RecordDrawing(result.Foot.X,result.Foot.Y);
                if(result.Foot.Mode==TravelMode.Walking && result.Foot.Ground.Id==target)return;
            }
            throw new Exception("revisit fixture could not reach "+target);
        }
        Reach(1);
        Check(actor.Life.VisitsInRow==1,"first window arrival starts a visit");
        Reach(0);
        desk.Owner=8;
        Reach(1);
        Check(actor.Life.VisitsInRow==1,"a reused window handle begins a fresh visit for a new owner");
        Reach(0);
        Reach(1);
        Check(actor.Life.VisitsInRow==2,"another landing on the same replacement is a genuine revisit");
    }
}
