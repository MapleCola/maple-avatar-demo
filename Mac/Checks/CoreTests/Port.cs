using System.Windows;
namespace Avatar;
internal static partial class Checks {
    private static bool CloseTo(double a, double b) => Math.Abs(a - b) < 1e-7;
    private sealed class World : IEnvironmentSource, IDropSource, ILedgeProbe, IGallerySource
    {
        // This fixture supplies a route under test, not a census of the
        // desktop. An empty route exercises uninterrupted floor walking.
        public bool HasWindowInventory => false;
        public static DesktopArea Home=>new(new Rect(0,0,1920,1032),1,Monitor:new Rect(0,0,1920,1080));
        public DesktopArea Floor=Home;
        public DesktopArea[] Windows=[];
        public nint Gallery;
        public bool IsGallery(nint handle) => handle!=0 && handle==Gallery;
        public ScreenBlock Block=default;
        public int Scans, Probes, CoverReads;
        public bool Moving;
        public bool IsMoving(nint handle)=>Moving;
        public uint? IdleMs=0;
        public Reading Read()=>new(Windows.Length>0 ? Windows[0] : Floor,IdleMs,Block);
        public DesktopArea? At(Point cursor)=>Floor;
        public DesktopArea? Follow(nint handle)=>Windows.FirstOrDefault(w=>w.Target==handle) is {Target:not 0} area?area:null;
        public bool Available(nint handle)=>Follow(handle)!=null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor) { Scans++; return Windows; }
        public IEnumerable<DesktopArea> Through(DesktopArea target)
        {
            Probes++;
            int slot = Array.IndexOf(Windows,target);
            if (slot < 0 || slot >= 64) yield break;
            for (int i=slot-1; i>=0; i--) { CoverReads++; yield return Windows[i]; }
            yield return Windows[slot];
        }
        public DesktopArea Edge(int id,double left,double y,double width=600,double height=100)=>
            Floor with {Target=id,Frame=new Rect(left,y,width,height)};
    }
    private static readonly Rect body71=new(79,105,142,95);
    private sealed class Tour
    {
        public readonly World World;
        public readonly Scene Scene;
        public readonly Walker Actor;
        public readonly WalkMotion Motion;
        public readonly MeetingSpace Space;
        public double Time;
        public WalkResult At;
        public Tour(World w,int seed,double time=0,MeetingSpace? space=null,int lane=0,Scene? scene=null)
        {
            World=w;
            Time=time;
            Space=space??new MeetingSpace(new Random(seed+303));
            Scene=scene??new Scene(w);
            Motion=new WalkMotion(body71,lane,new Random(seed+431));
            Actor=new Walker(lane,Space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(seed));
            // Preserve the stage 8 low-jump reference for regression checks.
            Actor.Options = new(false);
            Space.Attach(Actor);
            Actor.Interactive+=on=>{ if(!on) Motion.Release(); };
        }
        public WalkResult Tick(double dt=.05,bool idle=false)
        {
            Time+=dt;
            Scene.Update(Time);
            At=Motion.Advance(Scene,Scene.Area!.Value,Actor,default,idle,false,dt,Time);
            Motion.RecordDrawing(At.Foot.X,At.Foot.Y);
            return At;
        }
        public void Drop(double x, double y,Frame image)
        {
            var draw=SpriteLayout.Plan(Motion.DisplayArea,At,image,null);
            Space.SetMove(true,Time);
            if(!Space.Grab(Actor,draw.Center,Time)) throw new Exception("cannot grab on walk");
            Motion.Grab(new Point(draw.Center,draw.ContactY),draw,At.Path.Scale,At.Action.Pose);
            Motion.Move(new Point(x,y));
            Tick();
            Space.SetMove(false,Time);
            Tick();
        }
        public void WaitFor(Func<bool> condition,int limit=1200)
        {
            for(int i=0;i<limit;i++) { Tick(); if(condition()) return; }
            throw new Exception($"route timed out {At.Foot.Mode} {At.Foot.Ground.Id} {At.Foot.X} {At.Foot.Y}");
        }
    }

    private static void CheckWander()
    {
        var image=Sample.Make(new Library().Groups[0][0]);
        int trips=0,shorts=0,longs=0,returns=0,scans=0;
        double minRange=1;
        var first=new List<double>();
        foreach(int speed in new[]{75,100,120,125})
        foreach(int x in new[]{205,550,930,1380,1690})
        {
            var w=new World();
            var t=new Tour(w,speed+x,x*3600.5);
            t.Actor.SpeedPercent=speed;
            for(int i=0;i<18;i++)t.Tick();
            double origin=t.Actor.X;
            t.Drop(x,1032,image);
            if (t.At.Foot.Mode!=TravelMode.Land || t.Actor.X!=x) throw new Exception("drop warped");
            double min=x,max=x;
            var g=t.At.Foot.Ground;
            double width=g.Right-g.Left;
            var stops=new List<double>{x};
            bool moving=false;
            for(int i=0;i<12000;i++)
            {
                double prev=t.Actor.X;
                t.Tick();
                double here=t.Actor.X;
                if(Math.Abs(here-prev)>15.626 || !g.Supports(here)) throw new Exception("impossible post-drop stride");
                min=Math.Min(min,here);
                max=Math.Max(max,here);
                if (here!=prev) moving=true;
                else if(moving)
                {
                    moving=false;
                    double length=Math.Abs(stops[^1]-here)/width;
                    if(stops.Count==1) first.Add(here);
                    if(length<.3) shorts++;
                    if(length>.48) longs++;
                    if(stops.Count>1 && Math.Abs(stops[^2]-here)<.055*width) returns++;
                    trips++;
                    stops.Add(here);
                }
            }
            minRange=Math.Min(minRange,(max-min)/width);
            scans+=w.Scans;
            if(stops.Count<60 || stops.Select(x=>(int)(x/80)).Distinct().Count()<12 ||
                Math.Abs(stops[1]-origin)<60 || w.Scans>160)
                throw new Exception($"insufficient variety {speed} {x} {stops.Count} {w.Scans}");
        }
        Console.WriteLine($"WANDER 20x600s stops={trips} short={shorts} long={longs} nearReturn={returns} coverageMin={minRange:P1} scans={scans}");
        Check(first.Distinct().Count()>=18 && minRange>.86,"20 drops from 5 positions and 4 speeds cover the usable span without warping to the old goal");
        Check(shorts>trips*.25 && longs>trips*.15 && returns<trips*.05,"short and long legs with few immediate returns");
        Check(scans<2400,"bounded empty-desktop scans over 240000 ticks");
    }

    private static bool SafeFloor(WalkResult r) => r.Foot.Ground.Id==0 &&
        r.Foot.Ground.Y==1032 && r.Foot.Ground.Supports(r.Foot.X) &&
        (r.Foot.Mode==TravelMode.Walking && r.Foot.Y==1032 ||
         r.Foot.Mode==TravelMode.Skip && r.AirFrame &&
            r.Foot.Y>=1032-2*69.901653375 && r.Foot.Y<=1032 ||
         r.Foot.Mode==TravelMode.Land && r.Foot.Y==1032);

    private static void CheckBoarding()
    {
        var world=new World();
        var ledge=world.Edge(1,610,855);
        var path=WalkTrack.Place(ledge,body71,0,out bool one,true);
        var pairPath=WalkTrack.Place(ledge,body71,0,out bool two);
        var edge=Ground.Of(Corridor.For(ledge,path,one));
        Check(one && two && pairPath.Scale==path.Scale && pairPath.Width==path.Width && path.Scale==2 && edge.Right-edge.Left>=300 && edge.Y==855,
            "radius 71 at 2x fits each actor on a 600px edge with body clearance");
        Check(Transit.Reachable(560,1032,800,832,2,280) && !Transit.Reachable(560,1032,800,831,2,280) &&
            !Transit.Reachable(20,1032,800,850,2,280),"200px rise and 520px horizontal jump limits enforced at 2x");

        int up=0, down=0, scans=0, probes=0, direct=0, walked=0, minTours=int.MaxValue;
        var image=Sample.Make(new Library().Groups[0][0]);
        foreach(int x in new[]{180,700,1100,1710})
        foreach(int speed in new[]{75,100,125})
        {
            var w=new World{Windows=[ledge]};
            var t=new Tour(w,x+speed,speed*211);
            t.Actor.SpeedPercent=speed;
            for(int i=0;i<14;i++) t.Tick();
            t.Drop(x,1032,image);
            bool above=false, approached=false;
            double? firstAim=null;
            int tours=0;
            double distance=0, takeoff=0;
            for(int i=0;i<12000;i++)
            {
                var prev=t.At.Foot;
                double before=t.Actor.Walked;
                var r=t.Tick();
                if(t.Actor.Approach is { } aim)
                {
                    firstAim ??= prev.X;
                    if(t.Actor.Walked>before) approached=true;
                    if(Math.Abs(r.Foot.X-aim)>Math.Abs(prev.X-aim)+1e-6)
                        throw new Exception("moved away from scheduled launch");
                }
                if(r.Foot.Mode==TravelMode.Prepare && prev.Mode!=TravelMode.Prepare)
                {
                    if(!approached)
                    {
                        if(firstAim!=r.Foot.X) throw new Exception("no approach to launch");
                        direct++;
                    }
                    firstAim=null;
                    takeoff=r.Foot.X;
                    approached=false;
                }
                if(r.Foot.Mode==TravelMode.Land && prev.Mode==TravelMode.Jump)
                {
                    if(!edge.Supports(r.Foot.X) || r.Foot.Y!=855 || Math.Abs(takeoff-r.Foot.X)<20)
                        throw new Exception("missed window");
                    above=true;
                    up++;
                    distance=t.Actor.Walked;
                }
                if(above && r.Foot.Mode==TravelMode.Falling)
                {
                    if(t.Actor.Walked-distance>50) walked++;
                    above=false;
                }
                if(r.Foot.Mode==TravelMode.Land && prev.Mode==TravelMode.Falling && r.Foot.Y==1032)
                {
                    tours++;
                    down++;
                }
                if(r.Foot.Flying && before!=t.Actor.Walked) throw new Exception("flight stride");
            }
            probes+=w.Probes;
            minTours=Math.Min(minTours,tours);
            scans+=w.Scans;
        }
        Console.WriteLine($"BOARD 12x600s up={up} walkingBeforeDescent={walked} down={down} minTours={minTours} direct={direct} scans={scans} probes={probes}");
        Check(probes<18000 && up>direct,"bounded target probes and real approaches on unchanged ledges");
        Check(minTours>=12 && up>=down && walked>=down && scans<2500,"unchanged window repeatedly approached, climbed, walked and left at all speeds");

        void RejectWindows(string label,params DesktopArea[] windows)
        {
            var w=new World{Windows=windows};
            var t=new Tour(w,479);
            for(int i=0;i<2400;i++)
                if (!SafeFloor(t.Tick()) || t.Actor.Approach!=null) throw new Exception(label);
            Check(t.Actor.Walked>1000,label);
        }
        var high=world.Edge(3,610,540);
        RejectWindows("middle-height edge 492px up rejected without intermediate platforms",high);
        RejectWindows("covered top excluded even if occluder itself is too narrow",world.Edge(4,720,720,220,190),ledge);
        RejectWindows("clipped, narrow, offscreen and too-high candidates skipped",
            world.Edge(4,0,25),world.Edge(5,1790,860),world.Edge(6,-780,855),world.Edge(7,220,835,145));
        var stairs=new World{Windows=[world.Edge(1,20,855),world.Edge(2,650,680),world.Edge(3,1280,540)]};
        var chain=new Tour(stairs,70);
        var levels=new HashSet<double>();
        int returns=0;
        for(int i=0;i<6000;i++)
        {
            var prev=chain.At.Foot;
            var pt=chain.Tick().Foot;
            if(pt.Mode==TravelMode.Land && prev.Mode==TravelMode.Jump) levels.Add(pt.Y);
            if(pt.Mode==TravelMode.Land && prev.Mode==TravelMode.Falling && pt.Y==1032) returns++;
        }
        Check(levels.SetEquals([855,680,540]) && returns>=3,"three safe steps reach a middle-height window and descend without a giant leap");
        var scaled=new World{Floor=new(new Rect(-2560,-120,2560,1400),1.5)};
        scaled.Windows=[scaled.Edge(8,-1720,1020,850)];
        var dpi=new Tour(scaled,3);
        dpi.WaitFor(()=>dpi.At.Foot.Mode==TravelMode.Land && dpi.At.Foot.Ground.Id==8);
        Check(dpi.At.Path.Scale==3 && dpi.Actor.X<0 && dpi.At.Foot.Y==1020,"negative-origin 150 percent screen scales jump and landing");
    }

    private static void CheckRouteInterruptions()
    {
        Tour Setup(int seed)
        {
            var w=new World();
            w.Windows=[w.Edge(1,620,855)];
            return new Tour(w,seed);
        }
        var move=Setup(81);
        move.WaitFor(()=>move.Actor.Approach.HasValue);
        move.World.Windows=[move.World.Edge(1,620,540)];
        for(int i=0;i<600;i++)move.Tick();
        Check(move.Actor.Approach==null && move.At.Foot.Ground.Id==0,"moving an approach target out of range cancels the trip");
        var block=Setup(82);
        block.World.Block=new ScreenBlock(true,null);
        for(int i=0;i<500;i++)block.Tick();
        Check(block.World.Scans==0 && block.At.Foot.Mode==TravelMode.Walking,"unknown menu blocks autonomous boarding");
        block.World.Block=default;
        block.WaitFor(()=>block.At.Foot.Mode==TravelMode.Prepare);
        block.World.Windows=[block.World.Edge(4,700,700,320,240),block.World.Windows[0]];
        for(int i=0;i<90;i++)block.Tick();
        Check(block.At.Foot.Ground.Id==0 && block.At.Foot.Mode==TravelMode.Walking,"new occluder during preparation cancels takeoff");
        var canceled=Setup(94);
        canceled.WaitFor(()=>canceled.At.Foot.Mode==TravelMode.Prepare);
        canceled.World.Windows=[];
        for(int i=0;i<50;i++) canceled.Tick();
        Check(canceled.At.Foot.Ground.Id==0 && !canceled.Actor.InTransit,"preparation aborts on disappearing target");
        var falling=Setup(47);
        falling.WaitFor(()=>falling.At.Foot.Mode==TravelMode.Jump && falling.At.Foot.Ms>=230);
        falling.World.Windows=[];
        falling.WaitFor(()=>falling.At.Foot.Mode==TravelMode.Falling);
        falling.WaitFor(()=>falling.At.Foot.Mode==TravelMode.Walking);
        Check(falling.At.Foot.Y==1032 && falling.At.Foot.Ground.Id==0,"lost airborne target continues to floor");
        var covered=Setup(82);
        covered.WaitFor(()=>covered.At.Foot.Mode==TravelMode.Jump && covered.At.Foot.Ms>330);
        covered.World.Windows=[covered.World.Edge(4,650,700,510,240),covered.World.Windows[0]];
        covered.WaitFor(()=>covered.At.Foot.Mode==TravelMode.Land);
        Check(covered.At.Foot.Ground.Id==0 && covered.At.Foot.Y==1032,"midair Z-order occlusion cannot cause landing on a hidden edge");
        var idle=Setup(54);
        idle.WaitFor(()=>idle.Actor.Approach.HasValue);
        double x=idle.Actor.X;
        for(int i=0;i<800;i++)idle.Tick(.05,true);
        Check(idle.Actor.Approach==null && idle.Actor.X==x && idle.At.Foot.Ground.Id==0,"rest takes priority over the approach");
        idle.WaitFor(()=>idle.At.Foot.Mode==TravelMode.Walking && idle.At.Foot.Ground.Id==1);
        idle.World.Windows=[];
        idle.WaitFor(()=>idle.At.Foot.Mode==TravelMode.Falling);
        idle.WaitFor(()=>idle.At.Foot.Mode==TravelMode.Walking);
        Check(idle.At.Foot.Y==1032,"rest resumes planning and lost support returns to taskbar");
        var manual=Setup(120);
        manual.WaitFor(()=>manual.Actor.Approach.HasValue);
        manual.Drop(186,1032,Sample.Make(new Library().Groups[0][0]));
        for(int i=0;i<60;i++) manual.Tick();
        Check(manual.Actor.Approach==null && manual.At.Foot.Ground.Id==0 && manual.Actor.X<930,
            "drag overrides an active launch goal and starts fresh at release");
    }

    private static void CheckPairRoam()
    {
        var w=new World();
        var space=new MeetingSpace(new Random(704));
        var a=new Tour(w,401,0,space);
        var b=new Tour(w,904,0,space,1,a.Scene);
        b.Actor.SpeedPercent=80;
        a.Actor.Trait=Temper.Lively;
        b.Actor.Trait=Temper.Calm;
        var stops=new HashSet<int>[] {[],[]};
        int[] interior=[0,0];
        bool[] moving=[false,false];
        foreach(int i in Enumerable.Range(0,12000))
        {
            void Step(Tour t,int lane)
            {
                double distance=t.Actor.Walked;
                t.Tick();
                if(space.Reacting) moving[lane]=false;
                else if(t.Actor.Walked>distance) moving[lane]=true;
                else if(moving[lane])
                {
                    moving[lane]=false;
                    stops[lane].Add((int)t.Actor.X/40);
                    double p=(t.Actor.X-t.At.Foot.Ground.Left)/(t.At.Foot.Ground.Right-t.At.Foot.Ground.Left);
                    if(i>1000 && p is >.2 and <.8) interior[lane]++;
                }
            }
            Step(a,0);
            Step(b,1);
        }
        Console.WriteLine($"PAIR-ROAM 600s meets={space.Count} stopBins={stops[0].Count},{stops[1].Count} inner={interior[0]},{interior[1]}");
        Check(space.Encounters>10 && space.Count>0 && space.Rolls>space.Count && stops.All(bins=>bins.Count>5) && interior.All(n=>n>1),
            "long paired patrol retains interior stops, route variety and spontaneous reunions");
        int meetings=space.Count;
        w.Windows=[w.Edge(1,360,855,1200)];
        bool aloneA=false,aloneB=false;
        for(int i=0;i<12000;i++)
        {
            a.Tick();
            b.Tick();
            aloneA |= a.At.Foot.Ground.Id!=0 && b.At.Foot.Ground.Id==0;
            aloneB |= b.At.Foot.Ground.Id!=0 && a.At.Foot.Ground.Id==0;
        }
        Check(aloneA && aloneB && space.Count>meetings,"independent departures and reunions on a stationary desktop");
    }    private static readonly Rect Profile12=new(79,116,142,84);
    private static World Layout12(bool behind=false)
    {
        var w=new World{Floor=new(new Rect(0,0,3439,1392),1,Monitor:new Rect(0,0,3439,1439)),Gallery=3};
        var viewer=w.Edge(3,807,1170,869,714);
        var web=w.Edge(1,9,69,1752,1084);
        var game=w.Edge(2,1761,116,1367,800);
        var chat=w.Edge(4,2943,773,474,598);
        var rear=w.Edge(5,2889,47,489,1208);
        w.Windows=behind ? [game,web,viewer,chat,rear] : [viewer,web,game,chat,rear];
        return w;
    }

    private sealed class Hiker
    {
        public readonly Walker Actor;
        public readonly WalkMotion Motion;
        public readonly Scene Scene;
        public readonly Library Library;
        public readonly MeetingSpace Space;
        public WalkResult At;
        public double Time;
        public Hiker(World world,int lane=0,Hiker? first=null,int seed=77,Library? images=null)
        {
            Library=images??new Library();
            Space=first?.Space??new MeetingSpace(new Random(seed+303));
            Scene=first?.Scene??new Scene(world);
            Motion=new WalkMotion(Profile12,lane,new Random(seed+7*lane));
            Actor=new Walker(lane,Space,new GreetingFrames(new RestFrames(Library)),Load,new Random(seed+11+lane));
            Actor.Trait=lane==0?Temper.Lively:Temper.Steady;
            Actor.Interactive+=on=>{if(!on) Motion.Release();};
            Space.Attach(Actor);
        }
        private void Load()
        {
            while(Actor.Rails.Next is { } extra) Library.Store(extra,Sample.Make(extra));
        }
        public WalkResult Tick(double dt=.05,bool idle=false)
        {
            Time+=dt;
            Scene.Update(Time);
            At=Motion.Advance(Scene,Scene.Area!.Value,Actor,default,idle,false,dt,Time);
            Motion.RecordDrawing(At.Foot.X,At.Foot.Y);
            return At;
        }
        public void Wait(Func<bool> condition,int steps=2400)
        {
            for(int i=0;i<steps;i++) { Tick(); if(condition()) return; }
            throw new Exception($"climb timeout at {At.Foot.Mode}/{At.Foot.Ground.Id} {Actor.X} {At.Foot.Y}");
        }
        public void Drop(Point destination)
        {
            var p=new Point(Actor.X,At.Foot.Y);
            var draw=SpriteLayout.Plan(Motion.DisplayArea,At,Sample.Make(Library.Groups[0][0]),null);
            Space.SetMove(true,Time);
            if(!Space.Grab(Actor,draw.Center,Time)) throw new Exception("grip");
            Motion.Grab(new Point(draw.Center,draw.ContactY),draw,At.Path.Scale,At.Action.Pose);
            Motion.Move(destination);
            Tick();
            Space.SetMove(false,Time);
            Tick();
        }
    }
    private static void CheckLayout12(bool behind,bool calm=false,bool high=true)
    {
        var w=Layout12(behind);
        var a=new Hiker(w);
        var b=new Hiker(w,1,a);
        if(calm) b.Actor.Trait=Temper.Calm;
        if(!high) a.Actor.Options=b.Actor.Options=new(false);
        var path=WalkTrack.Place(w.Floor,Profile12,0,out _);
        var floor=Ground.Of(Corridor.For(w.Floor,path,false));
        Check(!FrameRoute.Routes(a.Scene,w.Floor,Profile12,0,100,floor,true).Any(),
            "unreachable window tops leave no side-only ropes");
        LowerTops(w);
        var routes=FrameRoute.Routes(a.Scene,w.Floor,Profile12,0,100,floor,true).OrderBy(r=>r.X).ToArray();
        Check(routes.Select(r=>r.X).SequenceEqual([1758d,1764d,3125d]) && routes.All(r=>r.Top==350 && r.Exit?.Y==306),
            $"screen geometry exposes three genuine sides, behind={behind}");
        Check(routes[0].Conflicts(routes[1],298) && !routes[0].Conflicts(routes[2],298),
            "adjacent browser and game rails conflict");
        a.Tick();b.Tick();
        a.Drop(new Point(1592,1392));
        b.Drop(new Point(1950,1392));
        Check(a.Actor.X==1592 && b.Actor.X==1950,"actors start at the requested foot coordinates");
        int[] up=[0,0],rope=[0,0],ladder=[0,0],visits=[0,0],walk=[0,0],landings=[0,0],falls=[0,0],chat=[0,0];
        HashSet<double>[] borders=[[],[]];
        int parallel=0,conflict=0,overlap=0,groundCross=0,warp=0;
        var stand=Sample.Make(a.Library.Groups[0][0]);
        void Tick(Hiker h,bool revealed)
        {
            int i=h.Actor.Lane;
            var prev=h.At;
            var r=h.Tick();
            if(Math.Abs(r.Foot.X-prev.Foot.X)>30){
                warp++;
                if(!behind && !revealed) Console.WriteLine($"WARP {h.Time:F1} {i} {prev.Foot.Mode}->{r.Foot.Mode} {prev.Foot.X:F0}->{r.Foot.X:F0} other={h.Space.Other(h.Actor)?.X:F0} meet={h.Space.Reacting}");
            }
            if(r.Climbing is { } c)
            {
                if(prev.Climbing==null) up[i]++;
                if(c.Route.Area.Target!=1 && c.Route.Area.Target!=2 && !revealed) throw new Exception("false vertical target");
                if(c.Pose.Phase==RailPhase.Edge) borders[i].Add(c.Route.X);
                if(c.Pose.Phase==RailPhase.Rope && prev.Climbing?.Pose.Phase!=RailPhase.Rope) rope[i]++;
                if(c.Pose.Phase==RailPhase.Ladder && prev.Climbing?.Pose.Phase!=RailPhase.Ladder) ladder[i]++;
                // After the cover closes the newly reachable chat window can
                // be revisited by its real border. Only the crest shifts X.
                bool crest=c.Pose.Phase==RailPhase.Crest;
                if(crest)
                {
                    if(c.Route.Exit is not { } exit || exit.Id!=c.Route.Area.Target ||
                        exit.Y!=(exit.Id==4 && revealed ? 773:306) || !exit.Supports(c.Route.LandX) || r.Foot.Y<exit.Y-20 ||
                        r.Foot.Y>c.Route.Top || r.Foot.X<Math.Min(c.Route.X,c.Route.LandX) ||
                        r.Foot.X>Math.Max(c.Route.X,c.Route.LandX) ||
                        Math.Abs(r.Foot.X-prev.Foot.X)>30)
                        throw new Exception("unverified or discontinuous crest");
                }
                else if(r.Foot.Y<246 || r.Foot.Y>1392 || r.Foot.X!=c.Route.X)
                    throw new Exception("clipped or drifting rail");
                var picture=r.Picture(h.Actor.Rails.Jump);
                if(picture==null || !picture.Walkable || r.Foot.Mode!=TravelMode.Climb) throw new Exception("standing rail");
                var layout=SpriteLayout.Plan(w.Floor,r,stand,picture);
                var host=GuideLayout.View(c,layout.Box,w.Floor.Work,r.Path.Scale);
                if(layout.Image!=picture || Math.Abs(layout.ContactY-r.Foot.Y)>.51 ||
                    (GuideLayout.Plan(c,host,r.Path.Scale)==null)!=(crest || c.Route.Start<=c.Route.Join)) throw new Exception("lost guide, pose or contact");
            }
            else if(prev.Climbing is { Pose.Phase:RailPhase.Crest, Route.Exit:{} exit })
            {
                if(r.Foot.Mode==TravelMode.Land && (r.Foot.Ground.Id!=exit.Id || r.Foot.Y!=exit.Y))
                    throw new Exception("crest missed the selected ledge");
                if(r.Foot.Mode==TravelMode.Land) landings[i]++;
            }
            if(r.Foot.Mode==TravelMode.Land && prev.Foot.Mode==TravelMode.Jump)
            {
                if(r.Foot.Ground.Id==3) visits[i]++;
                if(r.Foot.Ground.Id==4) chat[i]++;
            }
            if(r.Foot.Ground.Id==3 && r.Foot.Mode==TravelMode.Walking && prev.Foot.X!=r.Foot.X) walk[i]++;
            if(r.Foot is {Ground.Id:3,Mode:TravelMode.Land} && prev.Foot.Mode==TravelMode.Falling)falls[i]++;
            if(!high && r.Foot.Mode==TravelMode.Jump) throw new Exception("high disabled but used a high jump");
            if(!revealed && r.Foot.Ground.Id==4) throw new Exception("boarded obscured chat");
        }
        void Pair(bool reveal)
        {
            Tick(a,reveal); Tick(b,reveal);
            if(a.Actor.Rail is { } ar && b.Actor.Rail is { } br)
            {
                parallel++;
                if(ar.Conflicts(br,298)) conflict++;
            }
            if((a.At.Climbing!=null || b.At.Climbing!=null) &&
                Math.Abs(a.Actor.X-b.Actor.X)<260 && Math.Abs(a.At.Foot.Y-b.At.Foot.Y)<160) {
                    if(!behind && !reveal && groundCross%6==0)Console.WriteLine($"CROSS {a.Time:F1} {a.At.Climbing?.Pose.Phase}/{a.At.Foot.Mode} {a.At.Foot.X:F0}/{a.At.Foot.Y:F0} {b.At.Climbing?.Pose.Phase}/{b.At.Foot.Mode} {b.At.Foot.X:F0}/{b.At.Foot.Y:F0}");
                    groundCross++;
                }
            if(a.At.Climbing!=null && b.At.Climbing!=null &&
                Math.Abs(a.Actor.X-b.Actor.X)<298 && Math.Abs(a.At.Foot.Y-b.At.Foot.Y)<172) overlap++;
        }
        for(int i=0;i<24000;i++) Pair(false);
        for(int i=0;i<2;i++)
        {
            Console.WriteLine($"LAYOUT behind={behind} calm={calm} high={high} lane={i} 1200s started={up[i]} rope={rope[i]} ladder={ladder[i]} borders={string.Join(",",borders[i].Order())} crests={landings[i]} viewer={visits[i]} viewerTicks={walk[i]} drops={falls[i]}");
            Check(rope[i]>=2 && ladder[i]>=2 && borders[i].Count>=2 && (high ? visits[i]>1 && walk[i]>100 : visits[i]==0 && (walk[i]==0 || falls[i]>0)) && landings[i]>2,
                "autonomous two-person climb, crest and actual viewer walks");
        }
        Console.WriteLine($"RESERVE behind={behind} simultaneousTicks={parallel} conflicts={conflict} overlap={overlap} cross={groundCross} warp={warp} scans={w.Scans} probes={w.Probes} meetings={a.Space.Count}");
        Check(parallel>0 && conflict==0 && overlap==0 && groundCross==0 && warp==0 && w.Scans<800 && w.Probes<9500,
            "distinct reservations, clear rails and bounded survey rate");
        if (calm) return;
        w.Windows=w.Windows.Where(x=>x.Target!=2).ToArray();
        for(int i=0;i<9000;i++)
        {
            Pair(true);
            if(a.At.Foot.Ground.Id==4 && b.At.Foot.Ground.Id==4) throw new Exception("shared single-person chat");
        }
        Console.WriteLine($"CHAT behind={behind} lane0={chat[0]} lane1={chat[1]}");
        Check(chat.Sum()>1,"474px chat becomes an individual platform after uncovering");
    }

    private static void CheckRailMath()
    {
        int combos=0,samples=0;
        foreach(double dpi in new[]{1d,1.25,1.5,1.75,2})
        foreach(int size in new[]{50,75,100,125,150})
        {
            var floor=new DesktopArea(new Rect(-3439*dpi,-226*dpi,3439*dpi,1392*dpi),dpi);
            var body=WalkTrack.Place(floor,Profile12,0,out _,false,size);
            var ground=Ground.Of(Corridor.For(floor,body,false));
            var blocked=floor with {Target=1,Frame=new Rect(-2600*dpi,-157*dpi,1100*dpi,825*dpi)};
            if(FrameRoute.Make(blocked,ground,body,Array.Empty<Rect>(),-1,true,null)!=null)
                throw new Exception("unreachable summit");
            var edge=floor with {Target=1,Frame=new Rect(-2600*dpi,175*dpi,1100*dpi,825*dpi)};
            var fit=WalkTrack.Place(edge,Profile12,0,out bool valid,false,size);
            if(!valid) throw new Exception("test window too high");
            Ground end=Ground.Of(Corridor.For(edge,fit,true));
            var r=FrameRoute.Make(edge,ground,body,Array.Empty<Rect>(),combos%4<2?-1:1,
                combos%3==0,end)!.Value;
            if (r.Exit!=end || !ground.Supports(r.X) || r.X>=0) throw new Exception("DPI support");
            var prev=r.At(0);
            for(int i=0;i<=480;i++)
            {
                var p=r.At(i==480?r.Duration:r.Duration*i/480);
                if(p.Y<floor.Work.Top+body.AnchorY || p.Y>floor.Work.Bottom+.001 ||
                    !ground.Supports(p.X) || Math.Abs(prev.X-p.X)>24*dpi || Math.Abs(prev.Y-p.Y)>24*dpi)
                    throw new Exception($"discontinuous rail {dpi} {size} {i}");
                if(p.Phase is RailPhase.Ladder or RailPhase.Rope or RailPhase.Edge)
                {
                    int expected=(int)Math.Floor(Math.Abs(ground.Y-p.Y)/16/body.TravelScale)%2;
                    if(p.Frame!=expected || p.X!=r.X) throw new Exception("distance pose");
                }
                prev=p;
                samples++;
            }
            if(prev.Phase!=RailPhase.Arrive || prev.Y!=end.Y || prev.X!=r.LandX)
                throw new Exception("terminal placement");
            combos++;
        }
        Check(combos==25 && samples==12025,"negative monitor origin, 25 DPI/size combinations and 12025 rail positions");
        Console.WriteLine($"RAIL math={samples} dpiSize={combos}");
    }

    private static void CheckRailRecovery()
    {
        var cache=new Library();
        foreach(int id in new[]{6,8,9})
            foreach(var slot in cache.Groups[id]) cache.Store(slot,Sample.Make(slot));
        int cases=0;
        var phases=new HashSet<RailPhase>();
        for(int sceneIndex=0;sceneIndex<3;sceneIndex++)
        for(int kind=0;kind<19;kind++)
        for(int percent=5;percent<=95;percent+=5)
        {
            var w=Layout12();
            double y=306+sceneIndex*30;
            var edge=w.Edge(6,840,y,1170,762);
            w.Windows=[edge];
            var t=new Hiker(w,lane:sceneIndex==1?1:0,seed:kind+1100,images:cache);
            t.Wait(()=>t.At.Climbing!=null);
            var route=t.At.Climbing!.Value.Route;
            while(t.At.Foot.Ms<route.Duration*10*percent) t.Tick(.025);
            phases.Add(t.At.Climbing!.Value.Pose.Phase);
            var f=edge.Frame;
            bool idle=false;
            switch(kind)
            {
                case 0: case 1: w.Windows=[]; break;
                case 2: case 3: case 4: case 5:
                    w.Windows=[w.Edge(6,f.X+kind*3,f.Y+kind*2,f.Width,f.Height)];break;
                case 6: case 7: case 8: case 9:
                    w.Windows=[w.Edge(6,f.X,f.Y,f.Width-kind,f.Height+kind*2)];break;
                case 10: case 11: case 12:
                    w.Windows=[w.Edge(7,route.X-5,250,10+kind,1100),edge];break;
                case 13: w.Block=new(true,null);break;
                case 14: w.Block=new(true,new Rect(route.X-200,500,400,700));break;
                case 15: idle=true;break;
                case 16: t.Space.SetMove(true,t.Time);break;
                case 17: t.Actor.SizePercent=105;break;
                case 18: t.Actor.Occluded=true;break;
            }
            bool fell=false;
            for(int i=0;i<12;i++)
            {
                var before=t.At.Foot;
                var after=t.Tick(.025,idle).Foot;
                if(after.Mode==TravelMode.Climb) continue;
                if(after.Mode!=TravelMode.Falling || !CloseTo(before.X,after.X) || !CloseTo(before.Y,after.Y))
                    throw new Exception($"lost climb contact {sceneIndex}/{kind}/{percent} {before} -> {after}");
                fell=true;
                break;
            }
            if(!fell || t.Actor.Rail!=null || t.Actor.Rails.Active || t.Actor.Booking!=null ||
                t.Motion.Visits!=(0,0)) throw new Exception("stale rail state");
            t.Space.SetMove(false,t.Time);
            t.Actor.Occluded=false;
            w.Block=default;
            w.Windows=[];
            double distance=t.Actor.Walked;
            t.Wait(()=>t.At.Foot.Mode==TravelMode.Walking && t.Actor.Walked>distance,90);
            if(t.At.Foot.Ground.Id!=0 || t.At.Foot.Y!=1392) throw new Exception("no floor recovery");
            cases++;
        }
        Check(cases==1083 && phases.Contains(RailPhase.Edge) && phases.Contains(RailPhase.Crest) &&
            phases.Contains(RailPhase.Ladder) && phases.Contains(RailPhase.Rope) && phases.Contains(RailPhase.Catch),
            "1083 climb interruptions fall from the last pose, release reservations and resume");
        Console.WriteLine($"RAIL recoveries={cases} phases={string.Join(",",phases.Order())}");

        var test=Layout12();
        test.Windows=[test.Edge(11,1200,306,850,847)];
        var pending=new Hiker(test,images:cache);
        pending.Wait(()=>pending.Actor.Rail!=null && pending.At.Climbing==null);
        test.Windows=[];
        pending.Wait(()=>pending.Actor.Rail==null,20);
        Check(!pending.Actor.Approach.HasValue && !pending.Actor.Rails.Active &&
            pending.At.Foot.Mode==TravelMode.Walking,"approach cancellation clears target, reservation and images");
        var peer=new Hiker(test,lane:1,images:cache);
        test.Windows=[test.Edge(11,1200,306,850,847)];
        peer.Wait(()=>peer.At.Climbing!=null);
        var still=peer.At;
        Check(peer.Tick(18).Foot==still.Foot,"long suspension preserves rail phase");
        peer.Space.Detach(peer.Actor);
        Check(peer.Actor.Rail==null && !peer.Actor.Rails.Active && peer.Actor.Booking==null,"detaching an active climber releases its lane");
    }

    private static void CheckGuideBridge()
    {
        var w=Layout12();
        LowerTops(w);
        var body=WalkTrack.Place(w.Floor,Profile12,0,out _);
        var ground=Ground.Of(Corridor.For(w.Floor,body,false));
        var library=new Library();
        var stand=Sample.Make(library.Groups[0][0]);
        foreach(int i in new[]{6,8,9})
            foreach(var s in library.Groups[i]) library.Store(s,Sample.Make(s));
        int frames=0,bridged=0;
        foreach(bool rope in new[]{true,false})
        foreach(var r in FrameRoute.Routes(new Scene(w),w.Floor,Profile12,0,100,ground,rope))
        {
            if(r.Start-r.Join is not (239 or 476)) throw new Exception("unexpected bridge");
            double? fixedTop=null;
            for(int i=0;i<=400;i++)
            {
                var p=r.At(i==400?r.Duration:r.Duration*i/400);
                var d=new ClimbDrawing(r,p);
                var picture=p.Phase is RailPhase.Catch or RailPhase.Crest?library.Groups[6][0].Frame:library.Groups[rope?9:8][p.Frame].Frame;
                var result=new WalkResult(body,new(p.X,0,default,picture),new(ground,p.X,p.Y,TravelMode.Climb,0),false,false,d);
                var sprite=SpriteLayout.Plan(w.Floor,result,stand,picture);
                var host=GuideLayout.View(d,sprite.Box,w.Floor.Work,body.Scale);
                var line=GuideLayout.Plan(d,host,body.Scale);
                var origin=sprite.Origin(host,body.Scale,1);
                if(!CloseTo(origin.Y+host.Top+200*body.Scale,sprite.ContactY) ||
                    !CloseTo(origin.X+host.Left+150*body.Scale,sprite.Center) || host.Width!=sprite.Box.Width)
                    throw new Exception("guide displaces grip");
                if(p.Phase is RailPhase.Arrive or RailPhase.Crest)
                {
                    if(line!=null || host!=sprite.Box) throw new Exception("guide outlived rail");
                }
                else if(line is { } g)
                {
                    double realTop=host.Top+g.First*body.Scale,realEnd=host.Top+g.Last*body.Scale;
                    if(p.Y>=r.Join)
                    {
                        fixedTop??=host.Top;
                        if(realTop>r.Join+1e-6 || !CloseTo(realEnd,r.Start) ||
                            host.Top!=fixedTop.Value || host.Bottom!=Math.Max(r.Start,sprite.Box.Bottom) ||
                            !CloseTo(host.X+g.X*body.Scale,r.X)) throw new Exception("floating bridge");
                        bridged++;
                    }
                    if(!CloseTo(realTop,r.Join) || !CloseTo(realEnd,r.Start) ||
                        p.Y>=r.Join && (realTop>p.Y+1 || realEnd<p.Y-1))
                        throw new Exception("guide disconnected from the lower window edge or the floor");
                }
                else throw new Exception("missing guide");
                frames++;
            }
        }
        Check(frames==2406 && bridged>400,"239px and 476px gaps stay connected during ascent and clear on release");
        var sample=w.Edge(12,1300,211,740,200);
        var previous=WalkTrack.Place(w.Floor,Profile12,0,out _,size:80);
        var previousFloor=Ground.Of(Corridor.For(w.Floor,previous,false));
        var small=WalkTrack.Place(sample,Profile12,0,out bool fits,true,80);
        var place=Ground.Of(Corridor.For(sample,small,true));
        Check(previous.Scale==2 && fits && FrameRoute.Make(sample,previousFloor,previous,
            Array.Empty<Rect>(),-1,true,place) is {Exit:not null},
            "80% on this monitor permits boarding the upper edge");
        Check(body.Scale==2.5 && FrameRoute.Make(sample,ground,body,Array.Empty<Rect>(),-1,true,place)==null,
            "a larger body rejects an insufficient upper rail margin");
        var high=w.Edge(12,1300,306,740,240);
        var summit=WalkTrack.Place(high,Profile12,0,out _,true);
        var longRail=FrameRoute.Make(high,ground,body,Array.Empty<Rect>(),-1,true,
            Ground.Of(Corridor.For(high,summit,true)))!.Value;
        var box=new Rect(1157,1220,292,172);
        var start=new ClimbDrawing(longRail,longRail.At(0));
        var expanded=GuideLayout.View(start,box,w.Floor.Work,body.Scale);
        Check(longRail.Start-longRail.Join>320*body.Scale && expanded.Top<=longRail.Join &&
            GuideLayout.Plan(start,expanded,body.Scale) is {} full &&
            CloseTo(expanded.Top+full.First*body.Scale,longRail.Join) &&
            CloseTo(expanded.Top+full.Last*body.Scale,longRail.Start) &&
            GuideLayout.View(null,box,w.Floor.Work,body.Scale)==box &&
            GuideLayout.Plan(new(longRail,new(1303,350,RailPhase.Crest,0)),expanded,body.Scale)==null,
            "long gaps stay connected from floor to window bottom and clear at the crest");
        Console.WriteLine($"RAIL guide={frames} spansGap={bridged} gapPx=239,476");
    }
    private static void CheckSingleWidth()
    {
        var w=Layout12();
        var chat=w.Edge(4,2943,773,474,598);
        w.Windows=[chat];
        var a=new Hiker(w);
        var b=new Hiker(w,1,a);
        a.Tick(); b.Tick();
        var p=WalkTrack.Place(chat,Profile12,0,out bool fits,false);
        WalkTrack.Place(chat,Profile12,1,out bool large,false,150);
        Check(fits && !large && p.Scale==2.5,"each size fits or rejects the 474px edge independently");
        a.Drop(new Point(3170,773));
        for(int i=0;i<8;i++) { a.Tick(); b.Tick(); }
        Check(a.At.Foot.Ground.Id==4 && a.At.Path.Scale==2.5,"first drop retains full size on a single-occupant edge");
        double before=a.Actor.X;
        b.Drop(new Point(3170,773));
        Check(b.At.Foot.Ground.Id==0 && b.At.Foot.Mode==TravelMode.Falling &&
            b.Actor.X==3170 && a.Actor.X==before,"second drop falls from original location without displacing occupant");
        for(int i=0;i<40;i++) { a.Tick(); b.Tick(); }
        Check(b.At.Foot.Ground.Id==0 && !b.Actor.InTransit && !b.Space.Moving,"dropped peer recovers below and restores click-through mode");
    }

    private static void CheckHighEdge()
    {
        var w=Layout12();
        w.Windows=[w.Edge(33,1000,306,1100,820)];
        var t=new Hiker(w);
        t.Actor.Options=new(false);
        var phases=new HashSet<RailPhase>();
        t.Wait(()=>{if(t.At.Climbing is { } c) phases.Add(c.Pose.Phase);return t.At.Foot is {Ground.Id:33,Mode:TravelMode.Land};});
        Check(phases.Contains(RailPhase.Crest) && phases.Contains(RailPhase.Edge) && t.At.Foot.Y==306 &&
            t.At.Foot.Ground.Supports(t.Actor.X),"climb crests and lands at 306 without enabling high jumps");
        double d=t.Actor.Walked;
        for(int i=0;i<70;i++)t.Tick();
        Check(t.At.Foot.Ground.Id==33 && t.Actor.Walked-d>30,"walk across actual top after crest");
    }    private sealed class LifeWalk
    {
        public readonly Walker Actor;
        private readonly WalkMotion motion;
        private readonly Frame[] steps;
        private readonly Library lib;
        private readonly WalkCycle cycle;
        private Frame? previous;
        public double First,Seconds;
        public int Seats,Swings,Taps,Fidgets,Turns,Bursts,Doubles,Triples;
        public readonly List<double> Lengths=[];
        private int hops;
        private bool seated,swung,tapped,fidget,turn;
        private TravelMode last;
        private double started;
        public LifeWalk(Walker actor,Library library,int seed)
        {
            Actor=actor;
            lib=library;
            steps=lib.ForWalk();
            cycle=new(actor.Lane);
            motion=new(Frame.Union(steps),actor.Lane,new Random(seed));
        }
        public WalkResult Step(Scene scene,int i)
        {
            double now=i*.025;
            scene.Update(now);
            var r=motion.Advance(scene,scene.Area!.Value,Actor,cycle.Advance(.025,false,null),false,false,.025,now);
            var picture=r.Picture(lib.Groups[6][0].Frame);
            var d=SpriteLayout.Plan(motion.DisplayArea,r,steps[r.Action.Pose.Index],picture);
            motion.RecordDrawing(d.Center,d.ContactY);
            if(d.Image!=previous){_=Actor.Images.Show(d.Image);previous=d.Image;}
            if(d.Seated)
            {
                if(d.Image!=lib.Groups[7][0].Frame || Math.Abs(d.ContactY-r.Foot.Y-r.Offset)>1)
                    throw new Exception("wrong seated sprite or contact");
                if(!seated){if(First==0) First=now; Seats++; started=now;}
                Seconds+=.025;
            }
            else if(seated)Lengths.Add(now-started);
            seated=d.Seated;
            bool swing=r.Action.Gesture && Array.Exists(lib.Groups[13],s=>s.Frame==d.Image);
            bool tap=r.Action.Gesture && Array.Exists(lib.Groups[24],s=>s.Frame==d.Image);
            bool wiggle=Actor.Life.Current==BreakPose.Fidget && d.Image==steps[2] && Actor.AtRest is >.35 and <1.15;
            bool look=Actor.Life.Current==BreakPose.Look && r.Action.Pose.Right!=Actor.FacingRight;
            if(swing && !swung)Swings++;
            if(tap && !tapped)Taps++;
            if(wiggle && !fidget)Fidgets++;
            if(look && !turn)Turns++;
            (swung,tapped,fidget,turn)=(swing,tap,wiggle,look);
            if(Actor.Life.Burst && r.Foot.Mode==TravelMode.Skip && last!=TravelMode.Skip)
            {
                if(d.Image!=lib.Groups[6][0].Frame || !Actor.CanJump)throw new Exception("invalid bounce image");
                if(++hops==1)Bursts++;
            }
            if(!Actor.Life.Burst && hops!=0)
            {
                if(hops==2)Doubles++;
                if(hops==3)Triples++;
                if(hops>3)throw new Exception("unbounded burst");
                hops=0;
            }
            last=r.Foot.Mode;
            return r;
        }
    }

    private static LifeWalk SequenceWalker(MeetingSpace space,int lane,int seed,Intensity jump=Intensity.Auto)
    {
        var lib=new Library();
        foreach(int id in new[]{0,2,6,7,13,24})
            foreach(var s in lib.Groups[id])lib.Store(s,Sample.Make(s,lane==1));
        var actor=new Walker(lane,space,new GreetingFrames(new RestFrames(lib)),()=>{},new Random(seed))
            {Trait=lane==0?Temper.Lively:Temper.Calm,Options=new WalkOptions(true,10,Intensity.Auto,jump)};
        space.Attach(actor);
        return new(actor,lib,seed+111);
    }

    private static void CheckWalkImages()
    {
        var space=new MeetingSpace();
        var first=SequenceWalker(space,0,4123);
        var next=SequenceWalker(space,1,4125);
        var desk=new World();
        var scene=new Scene(desk);
        first.Step(scene,1);
        next.Step(scene,1);
        var a=first.Actor;
        var b=next.Actor;
        var lib=new Library();
        var sprites=new[]{6,7,8,9,13,24}.SelectMany(i=>lib.Groups[i]).Select(s=>Sample.Make(s)).ToArray();
        var extra=Sample.Make(lib.Groups[7][0],true);
        var step=Sample.Make(lib.Groups[2][0]);
        for(int i=0;i<300;i++)_=a.Images.Show(sprites[0]);
        sprites[0].ReleaseImage();
        Check(a.Images.Count==0 && sprites[0].Resident==null,"one continuous pose does not occupy the reuse cache");
        foreach(var frame in sprites)
        {
            _=a.Images.Show(step);
            _=a.Images.Show(frame);
            _=a.Images.Show(step);
            var saved=a.Images.Show(frame);
            frame.ReleaseImage();
            if(a.Images.Show(frame)!=saved)throw new Exception("decoded bitmap not reused");
        }
        Check(a.Images.Count==6 && sprites.Count(f=>f.Resident!=null)==6 &&
            sprites.Take(sprites.Length-6).All(f=>f.Resident==null),"LRU retains at most six revisited compact bitmaps");
        _=b.Images.Show(extra);_=b.Images.Show(step);_=b.Images.Show(extra);
        extra.ReleaseImage();
        a.Advance(a.Route,WalkTrack.Place(desk.Floor,body71,0,out _),default,true,.025,.05);
        Check(a.Images.Count==0 && sprites.All(f=>f.Resident==null) && b.Images.Count==1 &&
            extra.Resident!=null,"idle releases the active cache without flushing the sibling");
        space.Detach(b);
        Check(b.Images.Count==0 && extra.Resident==null,"removal clears all cache references");
    }

    private static void CheckLifeSequences()
    {
        CheckWalkImages();
        foreach(int n in new[]{1,2})
        {
            var measures=new List<LifeWalk>();
            for(int k=0;k<8;k++)
            {
                var w=new World();
                if(k%2==1)w.Windows=[w.Edge(17,410,960,1060,72)];
                var scene=new Scene(w);
                var space=new MeetingSpace(new Random(401+k)){Relationship=Bond.Friend};
                var pets=Enumerable.Range(0,n).Select(l=>SequenceWalker(space,l,9000+k*5+l)).ToArray();
                for(int i=1;i<=24000;i++)foreach(var pet in pets)pet.Step(scene,i);
                measures.AddRange(pets);
            }
            var d=measures.SelectMany(p=>p.Lengths).Order().ToArray();
            Console.WriteLine($"LIFE sequences n={n} 8x600s firstMax={measures.Max(p=>p.First):F2} seats={measures.Sum(p=>p.Seats)} total={measures.Sum(p=>p.Seconds):F2} p10/50/90={d[d.Length/10]:F2}/{d[d.Length/2]:F2}/{d[9*d.Length/10]:F2} swing={measures.Sum(p=>p.Swings)} tap={measures.Sum(p=>p.Taps)} fidgets={measures.Sum(p=>p.Fidgets)} looks={measures.Sum(p=>p.Turns)} bursts={measures.Sum(p=>p.Bursts)} doubles={measures.Sum(p=>p.Doubles)} triples={measures.Sum(p=>p.Triples)}");
            Check(measures.All(p=>p.First>0 && p.Actor.Walked>1000) && d.Length>10 &&
                d[9*d.Length/10]-d[d.Length/10]>1,"varied durations reach sprite layout for each walker");
            Check(measures.Sum(p=>p.Swings)>0 && measures.Sum(p=>p.Taps)>0 && measures.Sum(p=>p.Fidgets)>0 &&
                measures.Sum(p=>p.Turns)>0,"cached A13 and A24 and ordinary fidgets and glances are visible");
            Check(measures.Sum(p=>p.Doubles)>0 && measures.Sum(p=>p.Triples)>0,"two and three jump groups complete");
        }
        foreach(var level in new[]{Intensity.Off,Intensity.Low,Intensity.Normal})
        {
            var w=new World();
            var scene=new Scene(w);
            var p=SequenceWalker(new(),0,411,level);
            for(int i=1;i<=10000;i++)
            {
                var r=p.Step(scene,i);
                if(p.Actor.Life.Burst || level==Intensity.Off && r.Foot.Flying)throw new Exception("frequency override");
            }
            Check(p.Seats>0 && p.Bursts==0,"quiet jump settings allow breaks without additional hops");
        }
        foreach(int mode in new[]{0,1,2,3,4,5,6})
        {
            var w=new World();
            if(mode<2 || mode==6)w.Windows=[w.Edge(17,410,960,1060,72)];
            var scene=new Scene(w);
            var space=new MeetingSpace();
            var p=SequenceWalker(space,0,mode<2 || mode==6?9005:9000);
            int seen=0;
            for(int i=1;i<=24000;i++)
            {
                var r=p.Step(scene,i);
                if(seen==0)
                {
                    if(mode<2 || mode==6)
                    {
                        if(p.Actor.Life.Current!=BreakPose.Tap || !r.Action.Gesture)continue;
                        w.Windows=mode==0 ? [] : mode==6 ? [w.Edge(17,480,960,1060,72)] :
                            [w.Edge(18,410,960,1060,72),w.Windows[0]];
                    }
                    else
                    {
                        if(!p.Actor.Life.Burst || r.Foot.Mode!=TravelMode.Skip)continue;
                        if(mode==2)w.Block=new ScreenBlock(true,null);
                        if(mode==3)p.Actor.Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Off);
                        if(mode==4)p.Actor.StartGrip();
                        if(mode==5)
                        {
                            var peer=SequenceWalker(space,1,541);
                            peer.Step(scene,i);
                            peer.Actor.X=p.Actor.X+100;
                        }
                    }
                    seen=i;
                }
                else
                {
                    if(i-seen>8 && p.Actor.Life.Current==BreakPose.Tap)throw new Exception("striking stale target");
                    if(i-seen==56)
                    {
                        Check(mode<2 || mode==6 ? p.Actor.Life.Current!=BreakPose.Tap : r.Foot.Mode!=TravelMode.Skip && p.Bursts==1 && p.Doubles+p.Triples==0 &&
                            !p.Actor.Life.Burst,"tap or burst safely interrupted "+mode);
                        break;
                    }
                }
            }
            Check(seen>0,"reached visible interrupt case "+mode);
        }
    }    private static void CheckLifeRelations()
    {
        var w=new World();
        var a=new Hiker(w);
        var b=new Hiker(w,1,a);
        a.Tick();b.Tick();
        var faces=new GreetingFrames(new RestFrames(a.Library));
        foreach(var slot in faces.Slots)
            slot.Frame=Sample.Make(slot);
        var life=a.Actor.Life;
        var friend=life.Hello(Greeting.Smile,faces,Bond.Friend);
        var varied=life.Hello(Greeting.Smile,faces,Bond.Friend);
        Check(friend==Greeting.Smile && varied==Greeting.Wink &&
            life.Hello(Greeting.Glare,faces,Bond.Rival)==Greeting.Glare &&
            life.Hello(Greeting.Flustered,faces,Bond.Shy)==Greeting.Flustered,
            "friendly variation never substitutes a contradictory rival or shy face");
        a.Actor.X=650;b.Actor.X=1000;
        a.Space.Relationship=Bond.Friend;
        life.Pause(a.Actor,faces,1.2,1);
        var friendly=life.Still(a.Actor.X,false,.33,.88);
        a.Space.Relationship=Bond.Shy;
        life.Pause(a.Actor,faces,1.2,1);
        var shy=life.Still(a.Actor.X,true,.33,.88);
        Check(friendly.Pose.Right && friendly.Extra!=null && !shy.Pose.Right && shy.Extra==null,
            "a friend gets a look and a smile, a shy neighbour looks away");
        life.Arrive(71);life.Arrive(71);
        Check(life.VisitsInRow==2 && b.Actor.Life.VisitsInRow==0,"revisit memory independent for two pets");
        a.Drop(new Point(640,1032));
        Check(life.VisitsInRow==0 && life.Current==null && a.Actor.Approach==null,
            "manual placement clears plan, recent destination and transient expression");
    }
    private static void CheckSkips()
    {
        // Start facing left and compare a vertical hop with both horizontal directions.
        foreach (bool vanish in new[]{false,true})
        foreach (int offset in new[]{-230,0,230})
        {
            var world=new World();
            var stillWalker=new Tour(world,61);
            stillWalker.Actor.Options=new(true,Walking:Intensity.Off,Jumping:Intensity.High,
                Lifestyle:Intensity.Off,Climbing:Intensity.Off);
            stillWalker.Tick();
            stillWalker.Drop(960,1032,Sample.Make(new Library().Groups[0][0]));
            stillWalker.WaitFor(()=>stillWalker.At.Foot.Mode==TravelMode.Walking);
            world.Windows=[world.Edge(1,690+offset,880,540)];
            stillWalker.WaitFor(()=>stillWalker.At.Foot.Mode==TravelMode.Prepare);
            bool prior=stillWalker.At.Action.Pose.Right;
            stillWalker.WaitFor(()=>stillWalker.At.Foot.Mode==TravelMode.Jump);
            bool expected=offset==0 ? prior : offset>0;
            bool faced=stillWalker.At.Action.Pose.Right==expected;
            if (vanish) world.Windows=[];
            stillWalker.WaitFor(()=>stillWalker.At.Foot.Mode==(vanish ? TravelMode.Falling : TravelMode.Land));
            faced &= stillWalker.At.Action.Pose.Right==expected;
            stillWalker.WaitFor(()=>stillWalker.At.Foot.Mode==TravelMode.Walking);
            Check(!prior && faced && stillWalker.At.Action.Pose.Right==expected &&
                Math.Sign(stillWalker.At.Foot.X-960)==Math.Sign(offset) &&
                stillWalker.At.Foot.Ground.Id==(vanish?0:1),
                $"jump holds direction through contact, offset={offset}, removed={vanish}");
        }
        // Fixed measurements are independent of the implementation's constants.
        // The 123% impulse sets vertical speed. Height does not scale linearly.
        foreach(double scale in new[]{.75,1.0,1.5,2.0})
        foreach(int energy in new[]{-1,0,1})
        {
            var ground=new Ground(0,0,3000,1500,1);
            const double time=.68265;
            double height=69.901653375*scale;
            var still=Activity.InPlace(ground,1000,scale,0,energy)!.Value;
            var run=WalkPolicy.TrySkip(ground,1000,true,scale,75*scale,0,energy,0,true)!.Value;
            var path=AirPath.Jump(1000,1500,run.Land,1500,run.Height,run.Seconds*1000);
            Check(MotionV4.DefaultJumpPowerPercent==123 && still.Land==1000 &&
                CloseTo(run.Seconds,time) && CloseTo(still.Seconds,time) &&
                CloseTo(still.Height,height) && CloseTo(run.Height,height) &&
                CloseTo(path.Vy,-.40959*scale) &&
                CloseTo(path.After(341.325).Y,1500-height) &&
                CloseTo(run.Land-1000,75*scale*time) &&
                Activity.InPlace(ground,1000,scale,1500-height+.01,energy)==null &&
                WalkPolicy.TrySkip(ground,1000,true,scale,75*scale,1500-height+.01,energy,0,true)==null,
                $"default 123% standing and running jumps, headroom, {scale}x energy={energy}");
        }
        Ground floor=new(0,149,1771,1032,1);
        Check(WalkPolicy.Delay(1,0)==8 && WalkPolicy.Delay(1,1)==14 &&
            WalkPolicy.Delay(0,0)==11 && WalkPolicy.Delay(-1,1)==20,"personality delays use walking seconds");
        Check(WalkPolicy.TrySkip(floor,1710,true,2,150,200,1,0,true)==null &&
            WalkPolicy.TrySkip(floor,208,false,2,150,200,1,0,true)==null &&
            WalkPolicy.TrySkip(floor,800,true,2,150,980,1,0,true)==null &&
            WalkPolicy.TrySkip(floor,800,true,2,150,200,1,0,false)==null &&
            WalkPolicy.TrySkip(floor,800,true,2,150,200,1,.01,true)==null &&
            WalkPolicy.TrySkip(floor with {Id=1},800,true,2,150,200,1,0,true)==null,
            "skip requires enough runway, headroom, elapsed walking, free state and floor");

        var air=Sample.Make(new Library().Groups[6][0]);
        List<int> counts=[];
        foreach(var (trait,energy) in new[]{(Temper.Lively,1),(Temper.Steady,0),(Temper.Calm,-1)})
        {
            var w=new World();
            var t=new Tour(w,220);
            t.Actor.Trait=trait;
            int hops=0,landings=0;
            double before=0,launch=0,firstX=0,firstEnd=0,peak=0,firstPeak=0,lastDx=0,velocity=0;
            bool right=false;
            for(int i=0;i<24000;i++)
            {
                var prev=t.At.Foot;
                double distance=t.Actor.Walked;
                var r=t.Tick(.025);
                if(r.Foot.Mode==TravelMode.Skip)
                {
                    if(prev.Mode!=TravelMode.Skip)
                    {
                        if((distance-before)/75<WalkPolicy.Delay(energy,0)-1e-6) throw new Exception("early hop");
                        before=distance;launch=prev.X;right=t.Actor.FacingRight;peak=0;
                        hops++;
                        velocity=lastDx/.025;
                        if((velocity>0)!=right || Math.Abs(velocity)>150+1e-6 || Math.Abs(velocity)<.01)
                            throw new Exception($"invalid launch after walking at {velocity}");
                        if(t.Actor.Remaining<Math.Abs(velocity)*.68265+24-1e-6)
                            throw new Exception("skipped past goal");
                    }
                    peak=Math.Max(peak,1032-r.Foot.Y);
                    if(!SafeFloor(r) || r.Picture(air)!=air || !r.Foot.Flying || t.Actor.Walked!=before ||
                        !CloseTo(r.Foot.X-prev.X,velocity*.025)) throw new Exception(
                            $"air pose or momentum {trait} frame {i} expected {velocity} got {(r.Foot.X-prev.X)/.025}");
                }
                else if(prev.Mode==TravelMode.Skip)
                {
                    var spec=WalkPolicy.TrySkip(floor,launch,right,2,Math.Abs(velocity),254,energy,0,true)!.Value;
                    if(!CloseTo(r.Foot.X,spec.Land) || Math.Abs(peak-spec.Height)>.25 ||
                        r.Foot.Mode!=TravelMode.Land || r.Foot.Y!=1032 || r.AirFrame || t.Actor.Walked!=before)
                        throw new Exception("skip touchdown");
                    if(landings++==0){firstX=launch;firstEnd=r.Foot.X;firstPeak=peak;}
                }
                else if(prev.Mode==TravelMode.Land && r.Foot.Mode!=TravelMode.Walking) throw new Exception("skip recovery");
                lastDx=r.Foot.X-prev.X;
            }
            counts.Add(hops);
            Console.WriteLine($"SKIP {trait} 600s hops={hops} landed={landings} first={firstX:F3}->{firstEnd:F3} peak={firstPeak:F2} scans={w.Scans}");
            Check(hops>=12 && hops-landings is 0 or 1 && w.Scans<160 && t.Motion.Visits==(0,0),
                $"{trait} visible A06 hops at walking speed, independent of walking frame distance");
        }
        Check(counts[0]>counts[1] && counts[1]>counts[2],"personality changes actual ground skip frequency");

        var blocked=new Tour(new World(),137);
        blocked.Actor.Trait=Temper.Steady;
        for(int i=0;i<3000;i++) if(blocked.Tick(.05,true).Foot.Mode!=TravelMode.Walking) throw new Exception("idle skip");
        blocked.World.Block=new ScreenBlock(true,null);
        for(int i=0;i<1500;i++) if(blocked.Tick().Foot.Mode!=TravelMode.Walking) throw new Exception("popup skip");
        blocked.World.Block=default;
        for(int i=0;i<6;i++)
        {
            blocked.Space.SetMove(true,blocked.Time);
            for(int j=0;j<350;j++) if(blocked.Tick().Foot.Mode!=TravelMode.Walking) throw new Exception("interactive skip");
            blocked.Space.SetMove(false,blocked.Time);
        }
        double start=blocked.Actor.Walked;
        blocked.WaitFor(()=>blocked.At.Foot.Mode==TravelMode.Skip);
        Check(blocked.Actor.Walked-start>=11*75,"idle, popup and armed drag accrue no skip credit");
        var frozen=blocked.At.Foot;
        Check(blocked.Tick(90).Foot==frozen,"suspension does not fast-forward a skip");
        blocked.Tick(.025,true);
        blocked.WaitFor(()=>blocked.At.Foot.Mode==TravelMode.Walking);
        Check(blocked.At.Foot.Ground.Id==0 && blocked.At.Foot.Y==1032,"idle interruption settles back on floor");

        var a=new Tour(new World(),401);
        var b=new Tour(a.World,405,0,a.Space,1,a.Scene);
        int skips=0;
        for(int i=0;i<24000;i++)
        {
            void One(Tour pet,Tour peer)
            {
                var prev=pet.At.Foot;
                var result=pet.Tick(.025);
                if(result.Foot.Mode!=TravelMode.Skip || prev.Mode==TravelMode.Skip) return;
                skips++;
                if(pet.Space.Reacting || Math.Abs(prev.X-peer.Actor.X)<=MeetingSpace.Threshold(pet.Actor,peer.Actor)+24)
                    throw new Exception("skip too near peer");
            }
            One(a,b);
            One(b,a);
        }
        Check(a.Space.Encounters>10 && a.Space.Count>0 && a.Space.Rolls>a.Space.Count && skips>3,"paired patrol mixes greetings with passes and only skips clear of the partner");
        Console.WriteLine($"SKIP pair 600s hops={skips} meets={a.Space.Count}");
    }    private static void CheckSwitches()
    {
        WalkOptions still=new(true,10,Intensity.Off,Intensity.Off);
        WalkOptions busy=new(true,10,Intensity.High,Intensity.High);
        Hiker Setup(World world,WalkOptions settings)
        {
            var t=new Hiker(world);
            t.Actor.Options=settings;
            t.Tick();
            return t;
        }
        var w=Layout12();
        var step=w.Edge(37,170,1210,720,170);
        w.Windows=[step];
        var goal=Setup(w,busy);
        goal.Wait(()=>goal.Actor.Approach.HasValue);
        var x=goal.Actor.X;
        goal.Actor.Options=still;
        for(int i=0;i<500;i++) goal.Tick();
        Check(goal.Actor.X==x && goal.Actor.Booking==null && goal.Actor.Approach==null &&
            goal.At.Foot.Ground.Id==0,"turning both off clears walking approach and target without moving");
        goal.Actor.Options=busy;
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Prepare);
        goal.Actor.Options=still;
        goal.Tick();
        Check(goal.At.Foot.Ground.Id==0 && !goal.At.AirFrame && goal.Actor.Booking==null,
            "pending takeoff cancelled before leaving surface");
        goal.Actor.Options=busy;
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Jump);
        var launch=goal.At.Foot;
        goal.Actor.Options=still;
        var next=goal.Tick().Foot;
        Check(next.Mode==TravelMode.Jump && Math.Abs(next.X-launch.X)<30,"airborne jump does not snap on activity change");
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        Check(goal.At.Foot.Ground.Id==37 && goal.Actor.Booking==null && !goal.At.AirFrame,
            "already flying finishes its safe landing");
        var before=goal.Actor.Walked;
        x=goal.Actor.X;
        w.Windows=[w.Edge(37,185,1220,720,170)];
        for(int i=0;i<15;i++) goal.Tick();
        Check(CloseTo(goal.Actor.X,x+15) && goal.At.Foot.Y==1220 && goal.Actor.Walked==before,
            "disabled actor follows a moving window without autonomous travel");
        w.Windows=[];
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Falling);
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        Check(goal.At.Foot.Y==1392 && goal.Actor.Walked==before,"both off still allows safety fall");
        goal.Drop(new Point(736,770));
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        for(int i=0;i<70;i++) goal.Tick();
        Check(goal.Actor.X==736 && !goal.Space.Moving && goal.At.Foot.Y==1392 && goal.Actor.Walked==before,
            "manual drag and gravity still available while both off");
        goal.Actor.Options=busy;
        goal.Wait(()=>goal.Actor.Walked>before+50);
        Check(goal.Actor.X!=736,"restart from placed location after enabling walking");
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Skip);
        goal.Actor.Options=still;
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        x=goal.Actor.X;
        for(int i=0;i<800;i++) goal.Tick();
        Check(goal.Actor.X==x && goal.At.Foot.Y==1392 && !goal.At.AirFrame,"turning off mid-skip completes one hop only");

        var high=Layout12();
        high.Windows=[high.Edge(3,800,1170,869,714)];
        var off=Setup(high,new(false,7,Intensity.High,Intensity.High));
        for(int i=0;i<1200;i++)
        {
            var r=off.Tick();
            if(r.Foot.Ground.Id!=0 || off.Actor.Approach.HasValue) throw new Exception("bypassed high setting");
        }
        // A step already in the air may finish. Require one bounded descent,
        // then keep the full 1,500-tick offered-window check on the ground.
        off.Actor.Options=busy with {Jumping=Intensity.Off};
        if(off.At.Foot.Mode is TravelMode.Skip or TravelMode.Land) {
            for(int frame=0;frame<32 && off.At.Foot.Mode!=TravelMode.Walking;frame++) {
                var previousMode=off.At.Foot.Mode;
                var foot=off.Tick().Foot;
                if(foot.Mode is not (TravelMode.Skip or TravelMode.Land or TravelMode.Walking) ||
                   (previousMode==TravelMode.Land && foot.Mode==TravelMode.Skip) || foot.Ground.Id!=0)
                    throw new Exception("unexpected trip after disabling jump");
            }
            Check(off.At.Foot.Mode==TravelMode.Walking && off.At.Foot.Y==1392,"a short skip in progress lands on the floor");
        }
        for(int i=0;i<1500;i++)
        {
            if(i%120==0) high.Windows=[high.Edge(3,700+i%360,1170,869,714)];
            var r=off.Tick();
            if(r.Foot.Mode!=TravelMode.Walking || r.AirFrame) throw new Exception($"offer overrode disabled jump i={i} {r.Foot.Mode} {r.Foot.Y}");
        }
        Check(off.Actor.Walked>1000 && off.Actor.Booking==null,
            "high permission and activity are independent, including offered windows");

        var railWorld=Layout12();
        railWorld.Windows=[railWorld.Edge(1,1100,306,1210,713)];
        var rail=Setup(railWorld,busy);
        rail.Wait(()=>rail.Actor.Rail!=null && !rail.At.Climbing.HasValue);
        rail.Actor.Options=busy with { Jumping=Intensity.Off };
        rail.Tick();
        Check(rail.Actor.Approach==null && rail.Actor.Rail==null && !rail.Actor.Rails.Active && rail.Actor.Booking==null,
            "cancelled climb approach drops all image and lane reservations");
        rail.Actor.Options=busy;
        rail.Wait(()=>rail.At.Climbing?.Pose.Phase==RailPhase.Edge);
        var last=rail.At.Foot;
        rail.Actor.Options=still;
        var lost=rail.Tick().Foot;
        Check(lost.Mode==TravelMode.Falling && CloseTo(last.X,lost.X) && CloseTo(last.Y,lost.Y) &&
            !rail.Actor.Rails.Active && rail.Actor.Rail==null && rail.Actor.Booking==null,
            "switch off on a side drops at the last contact with all holds released");
        rail.Wait(()=>rail.At.Foot.Mode==TravelMode.Walking);
        Check(rail.At.Foot.Y==1392 && !rail.Actor.InTransit,"climb cancellation settles on the floor");

        var quiet=Setup(railWorld,busy with{Walking=Intensity.Off});
        quiet.Drop(new Point(1750,1392));
        for(int i=0;i<1500;i++)
        {
            var r=quiet.Tick();
            if(r.Foot.X!=1750 || r.Climbing!=null || quiet.Actor.Approach.HasValue) throw new Exception("walked to distant rail");
        }
        Check(quiet.Actor.Walked==0,"no forced approach toward remote rails when walking disabled");

        var duo=Layout12();
        duo.Windows=[];
        var a=new Hiker(duo);
        var b=new Hiker(duo,1,a);
        a.Actor.Options=still;
        b.Actor.Options=busy;
        a.Tick(); b.Tick();
        double ax=a.Actor.X;
        double closest=double.MaxValue;
        for(int i=0;i<6000;i++)
        {
            a.Tick(.05,i>=1500 && i<2100);
            b.Tick();
            closest=Math.Min(closest,Math.Abs(a.Actor.X-b.Actor.X));
            if(a.Actor.X!=ax || a.At.Foot.Flying || a.Actor.Walked>0 || a.At.Action.Rise!=0)
                throw new Exception("stationary pet pushed or jumped");
        }
        Console.WriteLine($"FIXED closest={closest:F2} meetings={a.Space.Count} walk={b.Actor.Walked:F1}");
        Check(b.Actor.Walked>5000 && a.Space.Count>0 && closest>200 && !a.Actor.Idle,
            "stationary peer stays in place through greetings, idle and wake without overlap");

        var stress=Layout12();
        var multi=Setup(stress,busy);
        for(int i=0;i<4000;i++)
        {
            if(i%17==0) multi.Actor.Options=busy with {Walking=(Intensity)(i%5),Jumping=(Intensity)(i/5%5)};
            var at=multi.Tick(i%99==0?4:.05,i%91<6);
            if(!double.IsFinite(at.Foot.Y) || !double.IsFinite(at.Foot.X)) throw new Exception("nonfinite activity state");
        }
        multi.Actor.Options=still;
        for(int i=0;i<140;i++) multi.Tick();
        Check(multi.At.Foot.Mode==TravelMode.Walking && multi.Actor.Booking==null &&
            multi.Actor.Approach==null && multi.Actor.Rail==null && !multi.Actor.Rails.Active,
            "rapid activity edits interleaved with idle and suspended time leave no pending action");
    }    private static void CheckSizedWalk()
    {
        var image=Sample.Make(new Library().Groups[0][0]);
        var w=new World();
        var tour=new Tour(w,34);
        tour.Actor.SpeedPercent=80;
        tour.Tick();
        tour.Drop(925,1032,image);
        tour.WaitFor(()=>!tour.Actor.InTransit);
        double x=tour.Actor.X, distance=tour.Actor.Walked;
        foreach(var size in new[]{150,50,80,125,100})
        {
            tour.Actor.SizePercent=size;
            var at=tour.Tick(0);
            if (!CloseTo(at.Path.Scale,2*size/100d) || at.Foot.X!=x || at.Foot.Y!=1032 || tour.Actor.Walked!=distance)
                throw new Exception("resize moved contact");
            at=tour.Tick(.05);
            if(!CloseTo(Math.Abs(at.Foot.X-x),6) || !CloseTo(tour.Actor.Walked-distance,3))
                throw new Exception("size scaled user speed");
            x=tour.Actor.X;distance=tour.Actor.Walked;
        }
        Check(true,"live 50 to 150 percent resizing preserves feet, phase and 120 physical pixels/s at 80 percent");
        tour.Actor.SizePercent=50;
        tour.Tick();
        tour.Drop(100,1032,image);
        tour.WaitFor(()=>!tour.Actor.InTransit);
        tour.Actor.SizePercent=150;
        var clamped=tour.Tick(0);
        Check(clamped.Foot.Ground.Supports(clamped.Foot.X) && clamped.Foot.X==clamped.Foot.Ground.Left,
            "enlargement at left edge stays fully on screen");
        var narrow=w.Edge(42,200,710,400);
        WalkTrack.Place(narrow,body71,0,out bool small,true,50);
        WalkTrack.Place(narrow,body71,0,out bool large,true,150);
        Check(small && !large,"size applied to both ledge clearance and width");
        var seat=Sample.Make(new Library().Groups[7][0]);
        int tested=0;
        foreach(double dpi in new[]{1d,1.25,1.5,2})
        foreach(int size in Enumerable.Range(0,21).Select(i=>50+i*5))
        {
            var area=new DesktopArea(new Rect(-3840,-90,3840,2000),dpi,Monitor:new Rect(-3840,-90,3840,2100));
            var path=WalkTrack.Place(area,body71,0,out _,true,size);
            var g=Ground.Of(Corridor.For(area,path,false));
            var sit=new WalkResult(path,new Performance(-1800,0,default,seat),new(g,-1800,g.Y,TravelMode.Walking,0),false,true);
            var drawing=SpriteLayout.Plan(area,sit,image,seat);
            var grip=new Grip(new Point(-1800+5*path.Scale,1200-20*path.Scale),-1800,1200,path.Scale,default);
            grip.Move(new Point(-1200+5*path.Scale,960-20*path.Scale));
            var point=grip.Feet(area,path);
            if (!drawing.Seated || !CloseTo(drawing.ContactY-g.Y,MotionV4.Pixel(11*path.Scale)) ||
                !CloseTo(point.X,-1200) || !CloseTo(point.Y,960)) throw new Exception("scaled anchor drift");
            tested++;
        }
        Check(tested==84,"84 DPI and size combinations keep scaled seat and grip contacts");
        var space=new MeetingSpace(new Random(501));
        var a=new Tour(w,400,0,space);
        var b=new Tour(w,800,0,space,1,a.Scene);
        a.Actor.SizePercent=50;
        b.Actor.SizePercent=150;
        for(int i=0;i<12000;i++){a.Tick();b.Tick();}
        Check(space.Count>0 && a.At.Path.Scale==1 && b.At.Path.Scale==3,"different-sized actors can greet on incidental contact");
    }

    private static void CheckHighJump()
    {
        Tour Start(int seed,double top=540)
        {
            var w=new World();
            w.Windows=[w.Edge(1,550,top,920)];
            var tour=new Tour(w,seed);
            tour.Actor.Options=WalkOptions.Default;
            return tour;
        }
        var high=Start(61);
        high.WaitFor(()=>high.At.Foot.Mode==TravelMode.Jump);
        double nearest=1032, before=high.Actor.Walked;
        while(high.At.Foot.Mode==TravelMode.Jump)
        {
            high.Tick(.025);
            nearest=Math.Min(nearest,high.At.Foot.Y);
            if(high.At.Foot.Y<high.At.Path.AnchorY) throw new Exception("head above work area");
        }
        Check(high.At.Foot.Mode==TravelMode.Land && high.At.Foot.Y==540 && nearest<540 && high.Actor.Walked==before,
            "enabled high arc reaches 540 from 1032 with safe clearance and descending landing");
        high.WaitFor(()=>high.At.Foot.Ground.Id==0 && high.At.Foot.Mode==TravelMode.Walking);
        Check(high.At.Foot.Y==1032,"autonomous walk returns to the floor after a high jump");
        var steps=Start(52);
        steps.World.Windows=[steps.World.Edge(1,100,855),steps.World.Edge(2,920,540)];
        steps.WaitFor(()=>steps.At.Foot.Mode==TravelMode.Jump);
        Check(steps.At.Foot.Ground.Id==1,"normal step wins over a distant high window on a spontaneous trip");
        var unsafeTop=Start(29,160);
        for(int i=0;i<600;i++) if(!SafeFloor(unsafeTop.Tick()) || unsafeTop.Actor.Approach.HasValue) throw new Exception("unsafe ascent");
        Check(true,"insufficient upper space rejects a high jump");
        var lost=Start(73);
        lost.WaitFor(()=>lost.At.Foot.Mode==TravelMode.Jump && lost.At.Foot.Ms>400);
        lost.World.Windows=[];
        lost.WaitFor(()=>lost.At.Foot.Mode==TravelMode.Falling);
        lost.WaitFor(()=>lost.At.Foot.Mode==TravelMode.Walking);
        Check(lost.At.Foot.Y==1032 && lost.At.Foot.Ground.Id==0,"lost high target continues its arc safely to the floor");
        var cancel=Start(89);
        cancel.World.Windows=[];
        for(int i=0;i<10;i++)cancel.Tick();
        cancel.World.Windows=[cancel.World.Edge(2,800,530,1050)];
        cancel.WaitFor(()=>cancel.At.Foot.Mode==TravelMode.Prepare,34);
        cancel.World.Windows=[];
        for(int i=0;i<50;i++)cancel.Tick();
        Check(cancel.At.Foot.Ground.Id==0 && !cancel.Actor.InTransit,
            "newly offered ledge removed before takeoff cannot launch");
        var blocked=Start(108);
        blocked.World.Block=new ScreenBlock(true,null);
        for(int i=0;i<160;i++)blocked.Tick();
        Check(blocked.At.Foot.Mode==TravelMode.Walking && blocked.World.Scans==0,
            "high window cannot override an active menu");
        var present=Start(82);
        present.World.Windows=[];
        for(int i=0;i<10;i++)present.Tick();
        for(int i=0;i<12;i++)
        {
            present.World.Windows=[present.World.Edge(2,850-i*10,500+i*3,950)];
            for(int j=0;j<4;j++) if(present.Tick().Foot.Mode!=TravelMode.Walking) throw new Exception("jumped while window in motion");
        }
        Check(present.World.Scans==0,"bringing a foreground window closer does not trigger continuous enumeration");
        double stop=present.Time;
        present.WaitFor(()=>present.At.Foot.Mode==TravelMode.Prepare,35);
        double delay=present.Time-stop;
        Check(delay>=.3 && delay<1.5 && present.Time<6,"moving a foreground window into reach triggers a priority trip only after settling");
        Console.WriteLine($"OFFER prepareAfterStop={delay:F2}s");
        present.WaitFor(()=>present.At.Foot.Mode==TravelMode.Jump);
        present.Actor.SizePercent=150;
        var prior=present.At.Path.Scale;
        present.Tick();
        Check(prior==present.At.Path.Scale,"resizing during a jump waits for contact");
        present.WaitFor(()=>present.At.Foot.Mode==TravelMode.Walking && present.At.Path.Scale==3);
        Check(present.At.Foot.Y==533 && present.At.Foot.Ground.Id==2,"high offered window reached and resized on landing");
    }
}
