using System.Windows;
using Room=Avatar.GroupRestChecks.Room;

namespace Avatar;

internal static class HouseVisitChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"home visits "+label);
    public static void Run()
    {
        Destinations();
        Direct();
        Visits();
        Interruptions();
        Departures();
        Porch();
        VoluntaryRest();
    }

    private static Room Home(int count=1,int width=1840,int seed=74)
    {
        var g=new Room(count,width,seed:seed);
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.Automatic=true;
        return g;
    }

    private static void Destinations()
    {
        int seats=0,poses=0;
        for(int seed=70;seed<94;seed++)
        {
            var g=Home(seed:seed);
            var kit=g.Frames[0];
            kit.Store(kit.Prone,Sample.Make(kit.Prone));
            g.Plan.SetHome(-1,true);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.Settle();
            var w=g.Pets[0];
            int seat=w.IndoorSeat;
            var art=g.Results[0].Action.Extra;
            if(seat<0 || art is not {Art:4 or 7,Expression:0})
                throw new Exception("working pose is not awake");
            seats|=1<<seat;
            poses|=1<<art.Art;
            g.Plan.SetHome(1,true);
            g.Plan.SetHomeOffset(new Point(.51,.77));
            g.Plan.SetAppearance(seed%2==0 ? 65:180,false);
            g.For(1);
            if(w.IndoorSeat!=seat || g.Results[0].Action.Extra!=art || !w.GroupSeated)
                throw new Exception("moving the room changed the chosen position");
        }
        Check(seats==63 && poses==((1<<4)|(1<<7)),"all six positions and both awake poses across seeded work visits");
        var cold=Home();
        cold.Plan.Choose(DayMode.Work,null,cold.Now);
        cold.Settle();
        var frames=cold.Frames[0];
        frames.Store(frames.Prone,Sample.Make(frames.Prone));
        cold.For(1);
        Check(cold.Results[0].Action.Extra==frames.Sitting && frames.ProneEyes.All(e=>e.Pending),
            "late artwork never rerolls the work pose or requests sleeping eyes");
    }

    private static void Direct()
    {
        var g=Home(3);
        var house=HomeRoom.Bounds(g.Plan,g.Floor);
        Point At(int x,int y)=>new(house.Left+x,house.Top+y);
        g.Drag(0,At(62,192));
        g.Drag(1,At(130,192));
        g.For(2);
        Check(g.Pets[0].IndoorSeat==2 && g.Pets[1].IndoorSeat==3 && g.Separate(),
            "the wall picks a nearby seat and an occupied seat redirects without displacing anyone");
        g.Drag(0,At(232,88));
        g.For(2);
        Check(g.Pets[0].IndoorSeat==5 && g.Pets[0].GroupSeated && g.Pets[1].IndoorSeat==3,
            "an indoor pet can be reseated while a neighbour keeps its chair");
        g.Drag(2,At(130,192));
        g.For(2);
        Check(g.Pets[2].IndoorSeat==2 && g.Pets[2].GroupSeated,"a moved pet immediately releases its former seat");
        g.Drag(0,At(232,88),cancel:true);
        g.For(.5);
        Check(!g.Pets[0].InHome && !g.Space.Moving,"a cancelled drag over the room cannot claim a seat");
        var solo=Home();
        solo.Drag(0,At(1,1));
        Check(!solo.Pets[0].InHome,"a transparent roof corner is not a drop target");
        solo.For(2);
        solo.Obstacle=new Rect(At(60,190).X,At(60,190).Y,6,6);
        solo.Drag(0,At(62,192));
        Check(!solo.Pets[0].InHome,"a covered wall does not redirect to a visible chair");
        solo.For(2);
        solo.Obstacle=HomeRoom.Zone(house,2);
        solo.Drag(0,At(62,192));
        Check(solo.Pets[0].InHome && solo.Pets[0].IndoorSeat!=2,"a clear wall skips a covered neighbour");
        foreach(var mode in new[]{DayMode.Game,DayMode.Video,DayMode.Hunt,DayMode.Boss})
        {
            var busy=Home();
            busy.Plan.Choose(mode,busy.Video(200,900),busy.Now);
            busy.Drag(0,At(232,88));
            if(busy.Pets[0].InHome || busy.Plan.Mode!=mode)
                throw new Exception("drop replaced window activity "+mode);
        }
        Check(true,"game, video, boss and hunt take precedence over a house drop");
    }

    private static void Visits()
    {
        foreach(int count in new[]{1,6})
        {
            var g=Home(count);
            g.HasWindowInventory=count==6;
            g.For(32);
            Check(g.Pets.All(p=>!p.InHome && !p.HeadingHome) && g.Probes==0,
                "no reservation or coverage polling during the invitation delay "+count);
            int current=-1,seat=-1,visits=0,completed=0;
            double arrival=0;
            bool seated=false;
            for(int j=0;j<40*200;j++)
            {
                g.Tick();
                if(g.Pets.Count(p=>p.InHome || p.HeadingHome)>1)throw new Exception("concurrent automatic visits");
                if(current<0)
                {
                    var entrant=g.Pets.FirstOrDefault(p=>p.InHome);
                    if(entrant==null)continue;
                    if(g.Now<36 || visits>0 && g.Now-arrival<40)throw new Exception("repeated early visits");
                    current=entrant.Lane;
                    seat=entrant.IndoorSeat;
                    arrival=g.Now;
                    seated=false;
                    visits++;
                }
                var visitor=g.Pets[current];
                if(visitor.GroupSeated)
                {
                    if(visitor.IndoorSeat!=seat)throw new Exception("one visit changed chairs");
                    seated=true;
                }
                if(!visitor.InHome)
                {
                    if(!seated || visitor.IndoorSeat!=-1 || g.Now-arrival is <12 or >32)
                        throw new Exception("visit never settled or failed to release the chair");
                    current=-1;
                    completed++;
                }
            }
            Check(visits>=2 && completed>=1 && g.Probes<=72,
                "occasional individual visits end in a return to the floor "+count);
        }
    }

    private static void Interruptions()
    {
        foreach(int reason in new[]{0,1,2,3})
        {
            var g=Home();
            if(reason==0)g.Plan.HomeScreen=null;
            if(reason==1)g.Inventory=false;
            if(reason==2)g.Obstacle=g.Floor.Work;
            if(reason==3)g.Plan.SetHome(1,false);
            for(int t=0;t<40*90;t++)
            {
                g.Tick();
                if(g.Pets[0].InHome || g.Pets[0].HeadingHome)
                    throw new Exception("an unavailable room issued an invitation "+reason);
            }
        }
        Check(true,"unconfirmed, hidden and fully covered rooms never invite walkers");
        var h=Home();
        for(int t=0;t<40*116 && !h.Pets[0].HeadingHome;t++)h.Tick();
        Check(h.Pets[0].HeadingHome,"a visitor first walks toward the room");
        h.Obstacle=h.Floor.Work;
        h.For(18);
        Check(!h.Pets[0].HeadingHome && !h.Pets[0].InHome,"check visibility again on arrival");
        var busy=Home();
        for(int t=0;t<40*120 && !busy.Pets[0].InHome;t++)busy.Tick();
        Check(busy.Pets[0].InHome,"a visible house admits one automatic guest");
        busy.Plan.Choose(DayMode.Game,busy.Video(490,620),busy.Now);
        busy.For(3);
        Check(!busy.Pets[0].InHome && !busy.Pets[0].HeadingHome && busy.Pets[0].IndoorSeat==-1,
            "a window activity interrupts the visit without a stale seat");
    }

    private static void Porch()
    {
        foreach(int side in new[]{-1,1})
        {
            var g=Home(6,1920);
            g.HasWindowInventory=true;
            g.Plan.SetHome(side,true);
            foreach(var p in g.Pets)p.SizePercent=80;
            var house=HomeRoom.Bounds(g.Plan,g.Floor);
            int seated=-1,visitors=0;
            double x=0;
            bool linedUp=false,downstairs=false;
            for(int tick=0;tick<360*40;tick++)
            {
                g.Tick();
                if(g.Pets.All(p=>p.Corner.Waiting))linedUp=true;
                foreach(var p in g.Pets)
                {
                    if(!p.InHome && p.Corner.Waiting && g.Ink(p.Lane).IntersectsWith(house))
                        throw new Exception($"resting in front of the house at {side}/{p.Lane}");
                    if(p.InHome && p.GroupSeated)
                    {
                        seated=p.Lane;
                        if(!downstairs && p.IndoorSeat is 0 or 1 && g.Pets.Any(q=>q.Corner.Seated))
                            downstairs=true;
                    }
                    if(seated!=p.Lane)continue;
                    if(!p.GroupSeated && Math.Abs(p.X-x)>HomeRoom.Radius)
                        throw new Exception($"skipped the way out at {side}/{p.Lane}");
                    x=p.X;
                    if(p.InHome)continue;
                    visitors|=1<<seated;
                    seated=-1;
                }
            }
            if(!linedUp || !downstairs || (visitors&(visitors-1))==0)
                throw new Exception($"no turn at the door on side {side}, guests {visitors}");
        }
        Check(true,"six corner walkers leave both doorways clear and take turns visiting");

        var nap=Home(2,1920);
        nap.For(3);
        void LocateHouse()
        {
            var work=nap.Floor.Work;
            double ratio=(nap.Pets[0].X-work.Left-HomeRoom.Width*.5)/(work.Width-HomeRoom.Width);
            nap.Plan.SetHomeOffset(new Point(Math.Clamp(ratio,0,1),1));
        }
        LocateHouse();
        nap.Idle=61_000;
        nap.For(17);
        var room=HomeRoom.Bounds(nap.Plan,nap.Floor);
        Check(nap.Pets.All(p=>p.LastSitting && !nap.Ink(p.Lane).IntersectsWith(room)) && nap.Separate(),
            "new naps leave the front of a floor-level house free");
        nap.Idle=UserPace.DozeAfter;
        nap.For(4);
        var asleep=nap.Positions;
        LocateHouse();
        nap.For(3);
        Check(nap.Positions.SequenceEqual(asleep),"moving a house cannot drag someone already asleep");

        var pair=Home(2,1920);
        pair.HasWindowInventory=true;
        pair.Inventory=false;
        pair.Plan.SetHomeOffset(new Point(.5,1));
        pair.For(95);
        Check(pair.Space.CornerGreetings>0 && pair.Separate(),"a centered house still allows corner greetings");

        foreach(var location in new[]{"hidden","remote","raised"})
        {
            var g=Home(6,1920);
            var footprint=HomeRoom.Bounds(g.Plan,g.Floor);
            g.HasWindowInventory=true;
            if(location=="hidden")g.Plan.SetHome(1,false);
            if(location=="remote")g.Plan.HomeScreen=new Rect(0,0,1920,1080);
            if(location=="raised")g.Plan.SetHomeOffset(new Point(1,0));
            g.For(32);
            if(!g.Pets.All(p=>p.Corner.Waiting) || !g.Separate() ||
               !g.Pets.Any(p=>g.Ink(p.Lane).IntersectsWith(footprint)))
                throw new Exception($"blocked the right corner for a {location} house");
            if(location=="raised")continue;
            g.For(65);
            if(g.Probes>0 || g.Pets.Any(p=>p.HeadingHome || p.InHome))
                throw new Exception($"invited someone to a {location} house");
        }
        Check(true,"hidden, remote and raised houses leave the ordinary corner available");

        var narrow=Home(6,1280);
        narrow.HasWindowInventory=true;
        narrow.Plan.SetAppearance(180,false);
        foreach(var p in narrow.Pets)p.SizePercent=80;
        narrow.For(35);
        Check(narrow.Pets.All(p=>p.Corner.Waiting) && narrow.Separate(),
            "short floors preserve body spacing ahead of porch clearance");
    }

    // Simulate the full sample silhouettes and both host callback orders.
    private sealed class PorchFloor : IEnvironmentSource,IDropSource,IHomeSeatProbe
    {
        internal readonly DesktopArea Floor=new(new Rect(0,0,1920,990),1,Monitor:new Rect(0,0,1920,1080));
        public bool HasWindowInventory {get;set;}
        public bool HomeSeatClear(Rect seat,double now)=>true;
        public Reading Read()=>new(Floor,0,default);
        public DesktopArea? At(Point point)=>Floor;
        public DesktopArea? Follow(nint id)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
        public IEnumerable<DesktopArea> Through(DesktopArea window)=>[];
    }

    private static void Doorway(int seed,bool reverse)
    {
        var source=new PorchFloor();
        var scene=new Scene(source);
        var space=new MeetingSpace(new Random(153));
        var pets=Enumerable.Range(0,6).Select(i=>
        {
            var book=new Library();
            var ordinary=Sample.Make(book.Groups[0][0],i);
            var frames=new RestFrames(book);
            foreach(var slot in new[]{frames.Prone,frames.Seat}.Concat(frames.ProneEyes).Concat(frames.Expressions))
                frames.Store(slot,Sample.Make(slot,i));
            var p=new Walker(i,space,new GreetingFrames(frames),()=>{},new Random(seed+i))
                {SizePercent=80,SpeedPercent=125,Options=new(true)};
            space.Attach(p);
            var bounds=Frame.Union(book.Groups[0].Concat(book.Groups[2]).Select(s=>Sample.Make(s,i)).ToArray());
            return (p,ordinary,frames,driver:new WalkMotion(bounds,i,new Random(234+i)),cycle:new WalkCycle(i,new Random(825+i)));
        }).ToArray();
        if(reverse)Array.Reverse(pets);
        const double dt=.025;
        double now=0;
        bool settled=false,visited=false;
        for(int tick=-2;tick<40*100;tick++)
        {
            if(tick==-1)
            {
                source.HasWindowInventory=true;
                space.Plan.Automatic=true;
                space.Plan.HomeScreen=source.Floor.Work;
                space.Plan.SetHome(-1,true);
            }
            if(tick==0)space.SetDirectDrag(true);
            scene.Update(now+=dt);
            foreach(var (p,ordinary,frames,driver,cycle) in pets)
            {
                var pose=cycle.Advance(dt,false,frames,p.Tempo.Scale,p.Options.Lifestyle,false,p.LastSitting);
                var r=driver.Advance(scene,source.Floor,p,pose,false,false,dt,now);
                driver.RecordDrawing(r.Foot.X,r.Foot.Y);
                if(p.InHome) {visited|=p.GroupSeated;continue;}
                if(!r.Sitting && p.Life.Current is not (BreakPose.Sprawl or BreakPose.Nap))continue;
                var ink=SpriteLayout.Plan(source.Floor,r,ordinary,r.Action.Extra,false).Ink;
                if(ink.IntersectsWith(HomeRoom.Bounds(space.Plan,source.Floor)))
                    throw new Exception($"outdoor rest at the door, seed {seed}, lane {p.Lane}, t={now:F3}");
            }
            settled|=pets.All(t=>t.p.Corner.Waiting);
        }
        if(!settled || !visited)throw new Exception($"missing corner queue or invitation, seed {seed}");
    }

    private static void VoluntaryRest()
    {
        Doorway(1419,true);
        Check(true,"ordinary sitting before the corner wait leaves the doorway clear");
        Doorway(52,false);
        Check(true,"waiting neighbors leave room for the next walker and visitor");

        var g=Home(1,1920);
        var p=g.Pets[0];
        var faces=new GreetingFrames(g.Frames[0]);
        var route=p.Route;
        p.X=route.Center;
        g.Plan.SetHomeOffset(new Point(.5,1));
        foreach(int motion in new[]{4,5,13})
            foreach(var slot in faces.Cached(motion))faces.Store(slot,Sample.Make(slot));
        p.Trait=Temper.Calm;
        HashSet<BreakPose> Choices(bool visible)
        {
            g.Plan.SetHome(1,visible);
            var poses=new HashSet<BreakPose>();
            for(int i=0;i<512;i++)
            {
                var life=new LocalLife(new Random(i));
                life.Pause(p,faces,2,g.Now);
                if(life.Current is {} pose)poses.Add(pose);
            }
            return poses;
        }
        var old=Choices(false);
        var clear=Choices(true);
        BreakPose[] longRests=[BreakPose.Sit,BreakPose.Sprawl,BreakPose.Nap];
        Check(longRests.All(old.Contains) && !longRests.Any(clear.Contains) && clear.Contains(BreakPose.Swing),
            "a porch filters new long pauses but keeps gestures available");
        bool Start()=>p.Life.TryRestAtRefuge(p,faces,true);
        Check(!Start() && !p.Life.Busy,"a favorite stop at the door does not start a long rest");
        g.Plan.SetHome(1,false);
        if(!Start())throw new Exception("hidden house blocked the favorite seat");
        g.Plan.SetHome(1,true);
        var before=p.X;
        p.Life.Play(p,faces,true,.1,g.Now+.1,true,false);
        Check(p.Life.Current==BreakPose.Sit && p.X==before,"a newly visible house leaves an existing seat alone");
        p.Life.End();
        bool Allowed()
        {
            bool allowed=Start();
            p.Life.End();
            return allowed;
        }
        g.Plan.HomeScreen=new Rect(0,0,1920,1080);
        bool remote=Allowed();
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.SetHomeOffset(new Point(.5,0));
        bool high=Allowed();
        g.Plan.SetHomeOffset(new Point(.5,1));
        p.Place(route with {Platform=route.Platform with {Window=72,Floor=800}},before,false);
        bool ledge=Allowed();
        var tiny=Home(1,380);
        tiny.Pets[0].X=tiny.Pets[0].Route.Center;
        Check(remote && high && ledge && tiny.Pets[0].Life.TryRestAtRefuge(tiny.Pets[0],
            new GreetingFrames(tiny.Frames[0]),true),"remote, raised, ledge and tight-floor rests remain available");
    }

    private static void Departures()
    {
        foreach(int side in new[]{-1,1})
        foreach(int count in new[]{2,6})
        foreach(int width in new[]{1280,1840})
        {
            var g=Home(count,width);
            if(count==6)
            {
                foreach(var p in g.Pets)p.SizePercent=150;
                g.Tick();
                g.Plan.SetAppearance(65,false);
                g.Plan.SetHomeOffset(new Point(.43,.14));
            }
            g.Plan.SetHome(side,true);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.Settle();
            if(!g.Separate() || g.Pets.Select(p=>p.IndoorSeat).Distinct().Count()!=count)
                throw new Exception("crowded doorway failed to release its queue");
            g.Plan.Choose(DayMode.Free,null,g.Now);
            for(int t=0;t<120 && g.Pets.Any(p=>p.InHome);t++)g.Tick();
            if(g.Pets.Any(p=>p.InHome || p.IndoorSeat!=-1) || !g.Separate())
                throw new Exception($"stacked group landing at {count}/{side}");
        }
        Check(true,"simultaneous departures from low and suspended rooms spread out at landing");
    }
}
