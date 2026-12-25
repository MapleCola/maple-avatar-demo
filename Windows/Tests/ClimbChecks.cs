using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static readonly Rect Profile12=new(79,116,142,84);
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

    private static async Task CheckClimb()
    {
        int initial=passed;
        CheckViewerGeometry();
        CheckLayout12(false);
        CheckLayout12(true);
        CheckLayout12(false,true);
        CheckLayout12(true,true);
        CheckLayout12(false,true,false);
        CheckLayout12(true,true,false);
        CheckHighEdge();
        CheckGuideBridge();
        CheckRopeDrop();
        CheckPullDown();
        CheckRailMath();
        CheckRailRecovery();
        CheckSingleWidth();
        await CheckClimbFeed();
        Console.WriteLine($"CLIMB {passed-initial} checks");
    }

    private static void CheckViewerGeometry()
    {
        var win=new WindowsSource();
        Check(!win.PermittedOwner(3,true) && win.PermittedOwner(1,false),"no owned windows admitted before viewer registration");
        win.RegisterGallery(3);
        Check(win.PermittedOwner(3,true) && !win.PermittedOwner(4,true) && !win.PermittedOwner(0,true),
            "only registered viewer is exempt from the process filter");
        win.RegisterGallery(0);
        Check(!win.PermittedOwner(3,true) && !win.IsGallery(0),"viewer registration revoked");
        var w=Layout12(true);
        var sc=new Scene(w);
        var v=w.Windows[2];
        bool Fits() => VisibleEdges.All(sc,w.Floor,Profile12,0,false,100).Any(e=>e.Area==v) &&
            VisibleEdges.At(sc,v,1300,Profile12,0,false,100)!=null;
        w.Gallery=0;
        Check(!Fits(),"ordinary window still needs full head clearance");
        w.Gallery=3;
        Check(Fits(),"visible viewer through 17px vertical gap in both scan and recheck");
        w.Windows=[w.Edge(6,600,600,1500,566),v];
        Check(Fits(),"exact four-DIP viewer gap is clear");
        w.Windows=[w.Edge(6,600,600,1500,567),v];
        Check(!Fits(),"three-DIP viewer gap fails");
        w.Windows=[w.Edge(6,600,600,1500,650),v];
        Check(!Fits(),"a covered viewer top remains unavailable");
        w.Windows=[v];
        var solo=new Hiker(w);
        solo.Wait(()=>solo.At.Foot is {Ground.Id:3,Mode:TravelMode.Walking});
        w.Gallery=0;
        w.Windows=[];
        solo.Wait(()=>solo.At.Foot.Mode==TravelMode.Falling,10);
        solo.Wait(()=>solo.At.Foot.Mode==TravelMode.Walking);
        Check(solo.At.Foot.Ground.Id==0 && w.Windows.Length==0,"hiding viewer restores walking below without showing it");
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
        var guide=new ClimbGuide();
        var test=FrameRoute.Routes(new Scene(w),w.Floor,Profile12,0,100,ground,false).First();
        var drawing=new ClimbDrawing(test,test.At(0));
        var hostBox=GuideLayout.View(drawing,new Rect(test.X-146,1220,292,172),w.Floor.Work,2);
        guide.Update(drawing,hostBox,2,1.25);
        Check(!guide.IsHitTestVisible && !guide.Focusable && guide.Visibility==Visibility.Visible,
            "guide is non-interactive inside the existing overlay");
        guide.Update(null,hostBox,2,1.25);
        Check(guide.Visibility==Visibility.Collapsed,"guide hidden on recovery");
        Console.WriteLine($"RAIL guide={frames} spansGap={bridged} gapPx=239,476");
    }

    private static async Task CheckClimbFeed()
    {
        foreach(int mode in new[]{0,1,2})
        {
            var feed=new Feed();
            var gate=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
            using var group=new PetGroup(_=>feed,(frames,i)=>new Surface(frames,i));
            group.Configure(PetSpec.Samples(false),false,true);
            await Until(()=>!group.Current.Loading);
            var session=group.Current;
            var actor=session.Actor;
            var lib=session.Library;
            Check(feed.Calls.Count==7 && lib.Groups[8].Concat(lib.Groups[9]).All(s=>s.Pending),
                "ordinary walking does not preload a ladder or a rope");
            var w=Layout12();
            w.Windows=[w.Edge(5,800,306,1750,843)];
            var sc=new Scene(w);
            var driver=new WalkMotion(Frame.Union(lib.ForWalk()),0,new Random(40));
            double now=0;
            WalkResult Tick()
            {
                now+=.05;
                sc.Update(now);
                var r=driver.Advance(sc,w.Floor,actor,default,false,false,.05,now);
                session.SetAirborne(r.AirFrame);
                driver.RecordDrawing(r.Foot.X,r.Foot.Y);
                return r;
            }
            feed.Handler=(s,ct)=>mode==1 && s.Motion.Id==9
                ? Task.FromException<Frame>(new LoadError("offline",Problem.Connection))
                : mode==2 && s.Motion.Id==9 ? gate.Task : Task.FromResult(Sample.Make(s));
            for(int i=0;i<400 && !actor.Rails.Active;i++) Tick();
            Check(actor.Rails.Active && actor.Approach.HasValue,
                "reservation starts optional image work during the approach");
            if(mode==2)
            {
                await Until(()=>feed.Calls.Count==9);
                w.Windows=[];
                for(int i=0;i<180;i++)
                    if(Tick().Climbing!=null) throw new Exception("incomplete climbing images");
                gate.SetResult(Sample.Make(lib.Groups[9][0]));
                await Until(()=>!session.Loading);
                var at=Tick();
                Check(actor.Rail==null && !actor.Rails.Active && at.Foot.Mode==TravelMode.Walking &&
                    feed.Calls.Count==9 && lib.Groups[9][0].Frame?.Resident==null,
                    "cancelled image latency does not start a climb, decode or request its other pose");
                continue;
            }
            await Until(()=>!session.Loading);
            if(mode==1)
            {
                double before=actor.Walked;
                for(int i=0;i<1800;i++)
                {
                    if(Tick().Climbing!=null) throw new Exception("climbing after image failure");
                }
                Check(session.Walking && session.Failure==null && actor.Rail==null && actor.Walked>before+100 &&
                    feed.Calls.Count==9,"optional image failure returns to walking without repeated traffic");
                continue;
            }
            var drawn=new HashSet<string>();
            int finished=0;
            bool active=false;
            for(int i=0;i<7200 && finished<6;i++)
            {
                var r=Tick();
                if(session.Loading) await Until(()=>!session.Loading);
                if(r.Climbing is { } d)
                {
                    active=true;
                    var slot=d.Pose.Phase is RailPhase.Catch or RailPhase.Crest
                        ? lib.Groups[6][0] : lib.Groups[d.Route.Rope?9:8][d.Pose.Frame];
                    var img=r.Picture(lib.Groups[6][0].Frame);
                    if(img==null || img!=slot.Frame || r.Action.Pose.Right!=
                        ((d.Pose.Phase is RailPhase.Catch or RailPhase.Crest) && d.Route.LandX>d.Route.X))
                        throw new Exception("missing or incorrect live climbing picture");
                    _=img.Image;
                    drawn.Add(slot.Code);
                }
                else if(active)
                {
                    if(actor.Rails.Active || new[]{6,8,9}.Any(id=>lib.Groups[id].Any(s=>s.Frame?.Resident!=null)))
                        throw new Exception("retained climb bitmap");
                    active=false;
                    finished++;
                }
            }
            Check(finished==6 && drawn.SetEquals(["A06.0","A08.0","A08.1","A09.0","A09.1"]) &&
                feed.Calls.Count==12 && feed.Calls.Distinct().Count()==12,"six complete climbs reuse five extra library frames and release decoded images");
            group.SetViewer(true);
            await Until(()=>!session.Loading);
            Check(feed.Calls.Count==113 && feed.Calls.Distinct().Count()==113,"viewer reuses all five climbing and flight slots");
            group.SetViewer(false);
            session.SetWalk(false);
            Check(!actor.Ready && actor.Booking==null && actor.Rail==null && !actor.Rails.Active,"stop clears load demand and reservations");
            Console.WriteLine($"RAIL sixTrips={finished} codes={string.Join(",",drawn.Order())} viewerRequests={feed.Calls.Count}");
        }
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
    }
}
