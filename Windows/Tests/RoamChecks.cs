using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckRoam()
    {
        int initial=passed;
        await CheckGripFaces();
        await CheckShortGrab();
        CheckWander();
        CheckBoarding();
        CheckRouteInterruptions();
        CheckPairRoam();
        Console.WriteLine($"ROAM {passed-initial} checks");
    }

    private static async Task CheckGripFaces()
    {
        var faces = new GripFaces(new Random(71));
        var map = faces.Slots.ToDictionary(s=>s.Emotion);
        Check(map.Keys.Order().SequenceEqual(new[]{"E01.0","E02.0","E03.0","E04.0","E19.0"}) &&
            map.Values.All(s=>s.Code=="A06.0" && s.Compact),"five supported emotions on one compact jump pose");
        var hits = new HashSet<string>();
        using var api = new Nexon(new Stub(req=>
        {
            var uri=req.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/basic"))
                return Json("""{"character_name":"A","world_name":"구름","character_image":"https://open.api.nexon.com/static/maplestory/character/look/example"}""");
            if (req.Headers.Contains("x-nxopen-api-key") || !uri.Query.StartsWith("?action=A06.0&emotion="))
                throw new Exception("invalid image request");
            var emotion=uri.Query.Split('=').Last();
            hits.Add(emotion);
            return new(HttpStatusCode.OK){Content=new ByteArrayContent(Encode(Sample.Make(map[emotion]).Image))};
        }));
        using var source = new CharacterFeed(Demo("A").Character!,api);
        string? last=null;
        for(int i=0;i<500;i++)
        {
            faces.Begin();
            var slot=faces.Selected!;
            if(last==slot.Emotion) throw new Exception("repeated expression");
            last=slot.Emotion;
            if(faces.Next!=null) faces.Complete(slot,faces.Version,await source.Read(slot,default));
            _=slot.Frame!.Image;
            faces.End();
        }
        Check(hits.Count==5 && map.Values.Select(s=>s.Frame!.Fingerprint).Distinct().Count()==5 &&
            map.Values.All(s=>s.Frame!.Resident==null),"500 grabs, no adjacent repeats, five keyless mock image variants released");

        var feed=new Feed();
        using var group=new PetGroup(_=>feed,(f,i)=>new Surface(f,i));
        group.Configure(PetSpec.Samples(false),false,true);
        await Until(()=>!group.Current.Loading);
        var pet=group.Current;
        var a=pet.Actor;
        var scene=new Scene(new World());
        var driver=new WalkMotion(Frame.Union(pet.Library.ForWalk()),0,new Random(28));
        var home=World.Home;
        double time=1;
        WalkResult Tick()
        {
            time+=.025;
            scene.Update(time);
            var r=driver.Advance(scene,home,a,default,false,false,.025,time);
            pet.SetAirborne(r.AirFrame);
            return r;
        }
        var at=Tick();
        var air=pet.Library.Groups[6][0];
        Check(feed.Calls.Count==7 && air.Pending,"ordinary walk has no eager face or jump traffic");
        group.Space.SetMove(true,time);
        await Until(()=>!pet.Loading);
        Check(feed.Calls.Count==8 && air.Frame?.Walkable==true && a.Faces.Slots.All(s=>s.Pending),
            "arming drag preloads just the ordinary jump for the offline robot");
        void Grab()
        {
            var drawing=SpriteLayout.Plan(home,at,pet.Library.ForWalk()[at.Action.Pose.Index],null);
            var pointer=new Point(drawing.Center+14,drawing.ContactY-54);
            if (!group.Space.Grab(a,pointer.X,time)) throw new Exception("grab unavailable");
            driver.Grab(pointer,drawing,at.Path.Scale,at.Action.Pose);
            driver.Move(new Point(634,546));
        }
        var delay=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.Handler=(s,ct)=>delay.Task;
        Grab();
        var late=a.Faces.Selected!;
        at=Tick();
        await Until(()=>feed.Calls.Count==9);
        Check(at.Foot.Mode==TravelMode.Held && at.Picture(air.Frame)==air.Frame && at.Foot.X==620 && at.Foot.Y==600,
            "first held tick uses preloaded jump during a slow face fetch, grip offset preserved");
        group.Space.SetMove(false,time);
        at=Tick();
        delay.SetResult(Sample.Make(late));
        await Until(()=>!pet.Loading);
        Check(late.Pending && at.Foot.Mode==TravelMode.Falling && at.Picture(air.Frame)==air.Frame &&
            a.Faces.Selected==null,"release invalidates non-cooperative late response and falls from held contact");
        for(int i=0;i<55;i++) at=Tick();
        Check(at.Foot.Mode==TravelMode.Walking && !at.AirFrame && at.Picture(air.Frame)==null,"normal frames resume after landing");

        feed.Handler=null;
        group.Space.SetMove(true,time);
        Grab();
        at=Tick();
        await Until(()=>!pet.Loading);
        var chosen=a.Faces.Selected!;
        bool same=chosen!=late && chosen.Frame!=null;
        double distance=a.Walked;
        for(int i=0;i<200;i++)
        {
            at=Tick();
            var drawing=SpriteLayout.Plan(home,at,pet.Library.ForWalk()[at.Action.Pose.Index],at.Picture(air.Frame));
            same &= drawing.Image==chosen.Frame && drawing.Center==620 && drawing.ContactY==600 &&
                drawing.Box.Contains(drawing.Ink) && a.Walked==distance;
        }
        Check(same && feed.Calls.Count==10,"one stable grip image for 200 ticks without drift, strides or repeat traffic");
        group.Space.SetMove(false,time);
        at=Tick();
        for(int i=0;i<55;i++) at=Tick();
        feed.Handler=(s,ct)=>Task.FromException<Frame>(new LoadError("fixture",Problem.Limit));
        group.Space.SetMove(true,time);
        Grab();
        at=Tick();
        await Until(()=>!pet.Loading);
        Check(pet.Failure==null && at.Picture(air.Frame)==air.Frame && feed.Calls.Count==11,"rate limit keeps the ordinary jump and walking session");
        for(int i=0;i<25;i++)
        {
            group.Space.SetMove(false,time);
            at=Tick();
            for(int j=0;j<55;j++) at=Tick();
            group.Space.SetMove(true,time);
            Grab();
            at=Tick();
        }
        Check(feed.Calls.Count==11 && pet.Walking,"short repeated grabs respect optional image backoff");
        group.Space.SetMove(false,time);
        group.Dispose();
        Check(a.Faces.Selected==null && a.Faces.Slots.All(s=>s.Frame==null) && a.Released,"removing pet clears faces and input event references");
    }

    private static async Task CheckShortGrab()
    {
        var jump=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        var response=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        var feed=new Feed();
        using var group=new PetGroup(_=>feed,(f,i)=>new Surface(f,i));
        group.Configure(PetSpec.Samples(false),false,true);
        await Until(()=>!group.Current.Loading);
        var pet=group.Current;
        var a=pet.Actor;
        var home=World.Home;
        var p=WalkTrack.Place(home,body71,0,out _,true);
        a.Advance(Corridor.For(home,p,false),p,default,false,0,0);
        var air=pet.Library.Groups[6][0];
        feed.Handler=(s,ct)=>s==air ? jump.Task : response.Task;
        group.Space.SetMove(true,0);
        await Until(()=>feed.Calls.Count==8);
        for(int i=0;i<10;i++)
        {
            if(!group.Space.Grab(a,a.X,i)) throw new Exception("no quick grab");
            group.Space.SetMove(false,i);
            if(i<9) group.Space.SetMove(true,i+1);
        }
        jump.SetResult(Sample.Make(air));
        await Until(()=>!pet.Loading);
        Check(air.Frame!=null && feed.Calls.Count==8 && a.Faces.Slots.All(s=>s.Pending),
            "ten grabs released during initial jump latency produce no stale face requests");
        group.Space.SetMove(true,11);
        group.Space.Grab(a,a.X,11);
        var stale=a.Faces.Selected!;
        await Until(()=>feed.Calls.Count==9);
        group.Space.SetMove(false,11);
        group.Space.SetMove(true,12);
        group.Space.Grab(a,a.X,12);
        var valid=a.Faces.Selected!;
        feed.Handler=null;
        response.SetResult(Sample.Make(stale));
        await Until(()=>!pet.Loading);
        Check(stale.Pending && valid!=stale && valid.Frame?.Fingerprint==Sample.Make(valid).Fingerprint &&
            feed.Calls.Count==10,"late face from the last grip cannot replace the current one");
        group.Space.Expire(33);
        Check(a.Faces.Selected==null && !group.Space.Moving,"timeout clears the selected face");
        var failed=new Feed();
        failed.Handler=(s,ct)=>s.Motion.Id==6 ? Task.FromException<Frame>(new LoadError("limit",Problem.Limit))
            : Task.FromResult(Sample.Make(s));
        using var limited=new PetGroup(_=>failed,(f,i)=>new Surface(f,i));
        limited.Configure(PetSpec.Samples(false),false,true);
        await Until(()=>!limited.Current.Loading);
        var b=limited.Current.Actor;
        b.Advance(Corridor.For(home,p,false),p,default,false,0,0);
        limited.Space.SetMove(true,0);
        limited.Space.Grab(b,b.X,0);
        await Until(()=>!limited.Current.Loading);
        Check(failed.Calls.Count==8 && limited.Current.Walking && b.Faces.Selected?.Frame==null &&
            limited.Current.Failure==null,"initial jump rate limit does not fan out into face requests");
    }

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
    }
}
