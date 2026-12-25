using System.Windows;

namespace Avatar;

internal static class SixRouteChecks
{
    private static readonly Rect Body=new(111,116,78,84);
    private static readonly int[] Order=[5,2,4,0,3,1];
    private static void Check(bool ok,string reason)=>Checks.Check(ok,"group routes "+reason);

    private sealed class Desk : IEnvironmentSource, IDropSource, ILedgeProbe
    {
        public DesktopArea Floor=new(new Rect(0,0,1920,1032),1,Monitor:new Rect(0,0,1920,1080));
        public DesktopArea[] Windows=[];
        public nint Active;
        public nint ActiveWindow(double now)=>Active;
        public uint? WindowOwner(nint id)=>17;
        public Reading Read()=>new(Floor,0);
        public DesktopArea? At(Point point)=>Floor;
        public DesktopArea? Follow(nint id)=>Windows.FirstOrDefault(w=>w.Target==id) is {Target:not 0} w ? w : null;
        public bool Available(nint id)=>Follow(id).HasValue;
        public IEnumerable<DesktopArea> Supports(DesktopArea area)=>Windows;
        public DesktopArea Edge(nint id,double x,double y,double width,double height)=>
            Floor with { Target=id,Frame=new Rect(x,y,width,height) };
    }

    private sealed class Group
    {
        public readonly Desk Desk=new();
        public readonly MeetingSpace Space=new(new Random(391));
        public readonly Scene Scene;
        public readonly Walker[] Pets=new Walker[MeetingSpace.MaxPets];
        public readonly WalkMotion[] Motion=new WalkMotion[MeetingSpace.MaxPets];
        public readonly WalkResult[] Drawn=new WalkResult[MeetingSpace.MaxPets];
        public double Time;
        public Group()=>Scene=new(Desk);
        public void Add(int lane,bool roam=false)
        {
            var library=new Library();
            void Load()
            {
                while(Pets[lane].Rails.Next is {} slot)library.Store(slot,Sample.Make(slot));
            }
            var level=roam ? Intensity.High : Intensity.Off;
            var pet=Pets[lane]=new(lane,Space,new GreetingFrames(new RestFrames(library)),Load,new Random(98+lane)) {
                Options=new(true,8,level,level,Intensity.Off,level)
            };
            Motion[lane]=new(Body,lane,new Random(399+lane));
            Space.Attach(pet);
        }
        public void Tick(int[]? order=null)
        {
            Time+=.05;
            Scene.Update(Time);
            foreach(int i in order ?? Order)
            {
                if(Space.At(i)==null)continue;
                var r=Drawn[i]=Motion[i].Advance(Scene,Scene.Area!.Value,Pets[i],default,false,false,.05,Time);
                Motion[i].RecordDrawing(r.Foot.X,r.Foot.Y);
            }
        }
        public void Drop(int lane,double x,double y)
        {
            var p=Pets[lane];
            var r=Drawn[lane];
            var frames=new Library();
            var draw=SpriteLayout.Plan(Motion[lane].DisplayArea,r,Sample.Make(frames.Groups[0][0]),null);
            if(!Space.BeginDrag(p,draw.Center,Time))throw new Exception("test drag unavailable");
            Motion[lane].Grab(new Point(draw.Center,draw.ContactY),draw,r.Path.Scale,r.Action.Pose);
            Motion[lane].Move(new Point(x,y));
            Tick();
            Motion[lane].Drop(Scene,p,Time);
            Space.SetMove(false,Time);
            for(int i=0;i<28;i++)Tick();
        }
    }

    public static void Run()
    {
        Starts();
        Traffic();
        Availability();
        Landings();
        Tours();
    }

    private static void Starts()
    {
        foreach(int count in new[]{1,2,3,4,5,6})
        foreach(bool late in new[]{false,true})
        {
            var g=new Group();
            g.Desk.Floor=new(new Rect(-1920,-40,1920,1032),1,Monitor:new Rect(-1920,-40,1920,1080));
            int[] lanes=count<3 ? Enumerable.Range(0,count).ToArray() : Order[..count];
            foreach(int lane in lanes)
            {
                g.Add(lane);
                if(late)g.Tick();
            }
            g.Tick();
            var peers=lanes.Select(l=>g.Pets[l]).OrderBy(a=>a.X).ToArray();
            Check(peers.All(a=>a.X==a.Route.Clamp(a.X)) &&
                peers.Zip(peers.Skip(1),(a,b)=>b.X-a.X>=a.Route.Radius+b.Route.Radius).All(x=>x),
                $"distinct starts on a negative monitor, {count} pets, delayed={late}");
            if(!late && count<=2)
                foreach(var a in peers)
                {
                    var path=g.Drawn[a.Lane].Path;
                    Check(a.X==a.Route.Clamp(path.Left+path.Width/2+(a.Lane==0?path.Distance:0)),
                        "original one- and two-pet entries");
                }
        }
        foreach(var (width,late,order) in new (int,bool,int[])[]{
            (800,false,[0,5,4,3,2,1]),(800,true,[0,1,2,3,4,5]),(1020,false,Order),
            (1366,true,[0,1,2,3,4,5]),(1366,true,[2,1,0,3,4,5])})
        {
            var g=new Group();
            g.Desk.Floor=new(new Rect(0,0,width,900),1);
            foreach(int lane in order)
            {
                g.Add(lane);
                if(late)g.Tick(order);
            }
            g.Tick(order);
            var sorted=g.Pets.OrderBy(p=>p.X).ToArray();
            double spacing=sorted.Zip(sorted.Skip(1),(a,b)=>b.X-a.X).Min();
            Check(spacing>=(width<1020 ? 1 : 170),$"separate centres at {width}px, late={late}, order={string.Join("",order)}");
        }
    }

    private static void Availability()
    {
        var g=new Group();
        foreach(int lane in new[]{4,0,1})g.Add(lane);
        g.Tick();
        var me=g.Pets[4];
        var from=Ground.Of(me.Route);
        var edge=new Ground(81,300,1200,880,1);
        var ledge=new Corridor(new Platform(81,g.Desk.Floor.Work,880),215,1285,85,1);
        me.X=300;
        g.Pets[0].Place(ledge,404,false);
        g.Pets[1].X=1800;
        WalkPolicy.Step? Approach(Walker? actor)=>WalkPolicy.Approach(me.X,true,from,edge,2,
            260,g.Desk.Floor.Work.Height,true,0,0,false,actor,85);
        Check(Approach(null)?.Land==404 && Approach(me)?.Land==1152,
            "a crowded jump can use the unoccupied end of a wide ledge");
        g.Pets[1].Booking=edge;
        Check(Approach(me)==null,"another lane's booking blocks all three landing choices");
        g.Pets[1].Booking=null;
        g.Pets[1].Place(ledge,580,false);
        me.Place(ledge,630,false);
        var smaller=edge with { Left=350,Right=650 };
        Check(Passage.CanStay(g.Pets[0],smaller) && Passage.CanStay(g.Pets[1],smaller) &&
            !Passage.CanStay(me,smaller) && Passage.CanStay(me,edge),
            "a shrinking title keeps only as many earlier lanes as fit");
        me.Place(ledge,960,false);
        Check(Passage.CanStay(me,smaller with {Left=900,Right=1010}),
            "a different visible fragment of the same window stays available");
    }

    private static void Traffic()
    {
        var g=new Group();
        foreach(int lane in Order)g.Add(lane);
        g.Tick();
        var p=g.Pets;
        var me=p[2];
        var floor=me.Route;
        me.X=900;
        p[0].X=120;p[1].X=910;p[3].X=1720;p[4].X=600;p[5].X=1200;
        p[1].Options=p[1].Options with { Walking=Intensity.Auto };
        double gap=MeetingSpace.Threshold(me,p[4]);
        Check(Passage.StopAtPeer(me,150)==600+gap && Passage.StopAtPeer(me,1700)==1200-gap,
            "stationary neighbours constrain both sides despite a closer moving pet");
        Check(!Passage.ClearBelow(me,610,1032) && Passage.ClearBelow(me,1440,1032),
            "a farther lane protects the ground below a drop");
        p[4].Place(floor,600,true); p[5].Place(floor,1200,true);
        Check(Passage.KeepClear(me) is {} clear && clear.Clamp(0)==770 && clear.Clamp(1900)==1030,
            "simultaneous arrivals leave the safe gap between them");
        p[4].X=800; p[5].X=1000;
        Check(Passage.KeepClear(me) is {} closed && closed.Clamp(0)==900 && closed.Clamp(1900)==900,
            "no sideways jump when arrivals close both exits");
        p[4].Place(floor,735,false);
        Check(Passage.KeepClear(me) is {} trapped && trapped.Clamp(0)==900 && trapped.Clamp(1900)==900,
            "an arriving neighbour cannot push a walker through a stationary one");
        var edge=g.Desk.Edge(71,230,480,920,200);
        var route=new FrameRoute(edge,233,1032,480,2,680,true,null,233);
        p[5].Reserve(route);
        Check(!Passage.Free(me,route with {Rope=false}) &&
            Passage.Free(me,route with {X=1147,LandX=1147}),"another lane owns the rail, not the opposite border");
        g.Space.Detach(p[5]);
        Check(Passage.Free(me,route),"detaching a lane releases its rail");
    }

    private static void Landings()
    {
        var g=new Group();
        var first=g.Desk.Edge(72,260,300,620,140);
        var lower=g.Desk.Edge(73,260,720,620,140);
        g.Desk.Windows=[first,lower];
        foreach(int lane in Order)g.Add(lane);
        g.Tick();
        g.Drop(4,550,300);
        Check(g.Drawn[4].Foot.Ground.Id==72,"a later lane can be dragged onto a free title");
        g.Drop(5,550,300);
        Check(g.Drawn[5].Foot.Ground.Id==73 && g.Drawn[4].Foot.Ground.Id==72,
            "an occupied title redirects a manual drop to the lower support");
        g.Desk.Active=72;
        for(int i=0;i<30;i++)g.Tick();
        Check(g.Drawn[4].Foot.Ground.Id==0 && g.Drawn[5].Foot.Ground.Id==73,
            "focus releases the upper pet without landing it on the lower one");
        g.Desk.Active=0;
        g.Tick();
        var goal=new Ground(72,350,790,300,1);
        g.Pets[4].Booking=goal;
        Check(!Passage.CanUse(g.Pets[0],goal,610,85) &&
            Passage.CanUse(g.Pets[0],goal with { Left=960,Right=1400 },1190,85),
            "a reserved fragment stays exclusive while a disjoint one is free");
        g.Pets[2].Reserve(new FrameRoute(first,263,1032,300,2,440,false,null,263));
        g.Pets[1].Booking=goal with {Id=73,Y=720};
        g.Space.PulledDown(72,g.Time,g.Scene,17);
        Check(g.Pets.All(p=>p.Booking?.Id!=72 && p.Rail?.Area.Target!=72 && p.Space.Avoids(72)) &&
            g.Pets[1].Booking?.Id==73 && !g.Space.Avoids(73),
            "one release clears every affected lane and leaves other windows alone");
        g.Space.Expire(g.Time+59.99,g.Scene);
        Check(g.Space.Avoids(72),"the shared first minute cannot expire early");
        g.Space.Expire(g.Time+60,g.Scene);
        Check(!g.Space.Avoids(72),"a first pull releases the window at one minute");
        g.Space.PulledDown(72,g.Time+70,g.Scene,17);
        g.Space.Expire(g.Time+249.99,g.Scene);
        Check(g.Space.Avoids(72),"the second pull holds all lanes for three minutes");
        g.Space.Expire(g.Time+250,g.Scene);
        Check(!g.Space.Avoids(72),"a second pull releases the window at three minutes");
        g.Space.PulledDown(72,g.Time+260,g.Scene,17);
        g.Space.Expire(g.Time+559.99,g.Scene);
        Check(g.Space.Avoids(72),"the shared five-minute timer cannot expire early");
        g.Space.Expire(g.Time+560,g.Scene);
        Check(!g.Space.Avoids(72),"the released window is eligible after five minutes");
    }

    private static void Tours()
    {
        var g=new Group();
        g.Desk.Floor=new(new Rect(0,0,3500,1300),1,Monitor:new Rect(0,0,3500,1360));
        g.Desk.Windows=[g.Desk.Edge(31,225,1130,560,130),g.Desk.Edge(32,1120,306,800,839),
            g.Desk.Edge(33,2230,1100,580,140),g.Desk.Edge(34,2990,320,320,840)];
        foreach(int lane in Order)g.Add(lane,true);
        int jumps=0,rails=0,parallel=0;
        for(int tick=0;tick<2400;tick++)
        {
            g.Tick();
            int flying=0;
            foreach(var a in g.Pets)
            {
                var foot=g.Drawn[a.Lane].Foot;
                if(foot.Mode==TravelMode.Jump)jumps++;
                if(foot.Mode==TravelMode.Climb)rails++;
                if(foot.Mode is TravelMode.Climb or TravelMode.Jump)flying++;
                foreach(var b in g.Pets)
                {
                    if(a.Lane>=b.Lane)continue;
                    if(a.Booking is {} p && b.Booking is {} q && p.Id==q.Id &&
                        p.Left<=q.Right && q.Left<=p.Right)throw new Exception("duplicate booking");
                    if(a.Rail is {} x && b.Rail is {} y && x.Conflicts(y,a.Route.Radius+b.Route.Radius))
                        throw new Exception("conflicting rail reservations");
                }
            }
            if(flying>1)parallel++;
        }
        Check(g.Pets.All(a=>a.Walked>0) && jumps>0 && rails>0 && parallel>0,
            "six independent walks, jumps and simultaneous trips without duplicate bookings");
    }
}
