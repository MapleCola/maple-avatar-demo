using System.Windows;

namespace Avatar;

internal static class FreeSpaceChecks
{
    private static readonly DesktopArea Floor=new(new Rect(-1600,0,1600,900),1);
    private static readonly Rect Body=new(127,95,46,105);
    private static readonly WalkTrack Path=WalkTrack.Place(Floor,Body,0,out _);
    private static readonly Corridor Route=Corridor.For(Floor,Path,false);
    private static readonly Ground Grounded=Ground.Of(Route);

    private sealed class Desk : IEnvironmentSource,IDropSource
    {
        internal int Left=240,Right=120,Reads;
        internal bool Empty;
        public int SurfaceRevision=>Empty ? 1:0;
        public bool HasWindowInventory {get;set;}=true;
        public Reading Read()=>new(Floor,0);
        public DesktopArea? At(Point p)=>Floor;
        public DesktopArea? Follow(nint handle)=>null;
        public nint ActiveWindow(double now)=>11;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)
        {
            Reads++;
            if(Empty)yield break;
            yield return Floor with {Target=11,Frame=new(-1600+Left,765,1600-Left-Right,135)};
            yield return Floor with {Target=12,Frame=new(-1000,720,400,45)};
        }
    }

    private sealed class Preference(double value):Random(23)
    {
        public override double NextDouble()=>value;
    }

    private sealed class Friends(bool greet) : Random(44)
    {
        private int calls;
        public override int Next(int bound)=>greet ? 0:bound-1;
        public override double NextDouble()=>++calls<=2 ? .01 : .99;
    }

    private sealed class Pair
    {
        internal readonly Desk Room=new();
        internal readonly Scene Scene;
        internal readonly MeetingSpace Space;
        internal readonly Walker[] Pets=new Walker[2];
        internal readonly Excursion[] Trips=[new(Body,0),new(Body,1)];
        internal double Now;
        internal Pair(double second=.01,bool greet=true)
        {
            Scene=new(Room);
            Space=new(new Friends(greet));
            Space.Plan.Automatic=true;
            Space.Plan.SetHome(1,false);
            for(int i=0;i<2;i++)
            {
                var rest=new RestFrames(new Library());
                rest.Store(rest.Seat,Sample.Make(rest.Seat,i));
                var w=Pets[i]=new(i,Space,new GreetingFrames(rest),()=>{},new Preference(i==0?.01:second));
                Space.Attach(w);
                w.PointerDown=true;
                w.Advance(Route,Path,default,false,0,0);
                w.NewPath();
                w.Place(Route,-1547+112*i,false);
            }
            foreach(var w in Pets)w.PointerDown=false;
            Scene.Update(0);
        }

        internal bool Offer(Walker w)=>w.Corner.Update(Trips[w.Lane],Scene,Floor,w,Grounded,false,true,false,.025,Now);
        internal void Tick()
        {
            Now+=.025;
            Scene.Update(Now);
            foreach(var w in Pets)
            {
                if(!Offer(w))continue;
                var step=w.Advance(Route,Path,default,false,.025,Now);
                w.LastSitting=step.Perched;
            }
        }
    }

    internal static void Run()
    {
        var p=new Pair();
        var a=p.Pets[0];
        Checks.Check(Route.Radius==53 && p.Trips[0].HasDestination(p.Scene,Floor,a,Grounded,false,false)==true,
            "free space fixture has a reachable ledge above the active cover");
        for(int t=0;t<320 && !p.Pets.All(w=>w.Corner.Seated);t++)p.Tick();
        Checks.Check(p.Pets.All(w=>w.Corner.Seated && w.X-w.Route.Radius>=-1600 && w.X+w.Route.Radius<=-1368) &&
            Math.Abs(a.X-p.Pets[1].X)>=112 && p.Room.Reads<=4,
            "free space seats two in one visible margin without an empty desktop or a frame-by-frame survey");
        for(int t=0;t<300 && p.Space.RoundFor(a)?.Answer!=FriendlyAnswer.Chat;t++)p.Tick();
        var round=p.Space.RoundFor(a);
        Checks.Check(round?.Answer==FriendlyAnswer.Chat && p.Space.CornerGreetings==1 &&
            p.Pets.All(w=>!w.Corner.LongWait),"free space neighbours can choose a chat on a natural pause");
        p.Room.Left=700;
        for(int t=0;t<75;t++)p.Tick();
        Checks.Check(round!=null && p.Space.RoundFor(a)==round && p.Pets.All(w=>w.Corner.Seated),
            "more walking space and a reachable ledge do not cancel an agreed chat");
        for(int t=0;t<900;t++)p.Tick();
        Checks.Check(p.Pets.All(w=>!w.Corner.Active) && p.Space.CornerGreetings==1,
            "a brief stop ends and leaves ordinary walking available");

        var quiet=new Pair(greet:false);
        for(int i=0;i<800;i++)quiet.Tick();
        Checks.Check(quiet.Space.Rolls==1 && quiet.Space.CornerGreetings==0,
            "declining a margin greeting spends the encounter even after multiple blinks and surveys");
        var solo=new Pair(.99,false);
        for(int i=0;i<165;i++)solo.Tick();
        Checks.Check(solo.Pets[0].Corner.Active && !solo.Pets[1].Corner.Active && !solo.Space.Reacting,
            "a companion may pass the same margin without joining");
        var split=new Pair();
        split.Room.Left=split.Room.Right=160;
        split.Pets[1].X=-53;
        for(int t=0;t<1600;t++)split.Tick();
        Checks.Check(split.Pets[0].X<-1440 && split.Pets[1].X>-160 && split.Space.CornerGreetings==0,
            "separate strips cannot form one gathering or order a crossing");
        var legacy=new Pair();
        legacy.Room.Empty=true;
        for(int t=0;t<620;t++)
        {
            legacy.Now+=.1;
            legacy.Scene.Update(legacy.Now);
            foreach(var w in legacy.Pets)
            {
                if(!w.Corner.Update(legacy.Trips[w.Lane],legacy.Scene,Floor,w,Grounded,false,true,false,.1,legacy.Now))
                    continue;
                w.X=w.Corner.Target;
                w.Corner.Arrive(legacy.Now,true);
                w.LastSitting=true;
            }
        }
        var host=legacy.Pets[0];
        for(int t=0;t<100 && legacy.Space.RoundFor(host)?.Answer!=FriendlyAnswer.Chat;t++)legacy.Tick();
        var promise=legacy.Space.RoundFor(host);
        legacy.Room.Empty=false;
        legacy.Room.Left=700;
        for(int t=0;t<75;t++)legacy.Tick();
        Checks.Check(promise?.Answer==FriendlyAnswer.Chat && promise==legacy.Space.RoundFor(host) &&
            legacy.Pets.All(w=>w.Corner.Seated && w.Corner.LongWait),
            "a newly open climb preserves both seats of a previously accepted long-wait chat");
        var wide=new Pair();
        wide.Room.Left=750;
        Checks.Check(!wide.Offer(wide.Pets[0]),"ordinary wide floor still leaves the route open");
        var unknown=new Pair();
        unknown.Room.HasWindowInventory=false;
        Checks.Check(!unknown.Offer(unknown.Pets[0]),"no new seat on a missing inventory");
        var reserved=new Pair();
        reserved.Pets[0].Aim(-500);
        Checks.Check(!reserved.Offer(reserved.Pets[0]) && reserved.Pets[0].Approach==-500,
            "a chosen route has priority over a nearby seat");
    }
}
