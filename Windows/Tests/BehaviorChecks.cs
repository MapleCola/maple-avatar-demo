using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckBehavior()
    {
        int initial = passed;
        CheckOpenPolicy();
        CheckLaunchHold();
        CheckOcclusion();
        CheckTrips();
        CheckDiscovery();
        CheckSkips();
        CheckSkipCadence();
        await CheckAirReuse();
        Console.WriteLine($"BEHAVIOR {passed-initial} checks");
    }

    private static void CheckOpenPolicy()
    {
        Ground floor = new(0,149,1771,1032,1);
        Ground edge = new(13,389,1531,730,1);
        var open = WalkPolicy.Open(edge,149,172,2,[new Rect(40,401,600,550)]);
        Check(open.Count==1 && open[0]==(edge with {Left=790}),"shared partial back edge centres 790..1531");
        var step = WalkPolicy.Approach(392,true,floor,open.Single(),2,232,1032,true,0,0,false);
        Check(step is {Launch:598,Land:838},"shared right-facing 392 -> 598 -> 838");
        var hop = WalkPolicy.TrySkip(floor,600,true,2,150,254,1,0,true)!.Value;
        Check(CloseTo(hop.Height,139.80330675) && CloseTo(hop.Seconds,.68265) &&
            CloseTo(hop.Land,702.3975),"shared running jump height, duration and landing");
        Console.WriteLine($"POLICY [{open[0].Left},{open[0].Right}] launch={step!.Value.Launch} land={step.Value.Land} skip={hop.Height}/{hop.Seconds:F10}/{hop.Land:F6}");

        var rng = new Random(32197);
        int points=0;
        for(int i=0;i<5000;i++)
        {
            int left=rng.Next(-900,301),right=left+rng.Next(30,1201);
            int radius=rng.Next(1,160),body=rng.Next(1,250),y=rng.Next(-200,1300);
            var raw=new Ground(7,left,right,y,1);
            int scale=rng.Next(1,4);
            var covers=new Rect[rng.Next(10)];
            for(int j=0;j<covers.Length;j++)
                covers[j]=new Rect(rng.Next(left-400,right+200),rng.Next(y-400,y+160),rng.Next(0,410),rng.Next(0,400));
            var expected=new List<Ground>();
            int first=left;
            for(int x=left;x<=right+1;x++)
            {
                bool safe=x<=right;
                foreach(var rect in covers)
                    if(rect.Width>0 && rect.Height>0 && rect.Top<y+1 && rect.Bottom>y-body &&
                        x+radius>=rect.Left && x-radius<=rect.Right) {safe=false;break;}
                if(!safe)
                {
                    if(x-1-first>=32*scale) expected.Add(raw with {Left=first,Right=x-1});
                    first=x+1;
                }
            }
            points+=right-left+1;
            if (!expected.SequenceEqual(WalkPolicy.Open(raw,radius,body,scale,covers)))
                throw new Exception($"occlusion case {i}");
        }
        Check(points>2500000,"5000 layouts vs exhaustive integer foot centres, including negative origins and edges");
        var low=edge with {Id=11,Y=855};
        int trials=0;
        for(int i=0;i<100;i++)
        {
            bool right=rng.Next(2)==1;
            int x=rng.Next(420,1480);
            foreach(var (last,older,expected) in new[]{(0,0,11),(11,0,13),(13,11,11)})
            {
                double Score(Ground g)=>WalkPolicy.Approach(x,right,floor,g,2,254,1032,true,last,older,false)!.Value.Score;
                if((Score(low)<Score(edge)?11:13)!=expected) throw new Exception("history score");
                trials++;
            }
        }
        Check(trials==300,"low then new high then older low for 100 positions and headings");
        Console.WriteLine($"POLICY seed=32197 layouts=5000 points={points} scores={trials}");
        Check(WalkPolicy.Approach(392,true,floor,open[0],2,254,1032,false,0,0,true)==null &&
              WalkPolicy.Approach(392,true,floor,low,2,254,1032,false,0,0,false)!=null,
              "offered high step obeys opt-out, normal step still available");
        Check(WalkPolicy.Open(edge,149,172,2,[new Rect(40,400,1600,400)]).Count==0 &&
            WalkPolicy.Open(edge,149,172,2,[new Rect(40,400,1278,400)]).Count==0 &&
            WalkPolicy.Open(edge,149,172,2,[new Rect(40,400,1277,400)]).Single().Left==1467,
            "full cover, 63px sliver and 64px inclusive boundary");
    }

    private static void CheckLaunchHold()
    {
        var world=new World();
        world.Windows=[world.Edge(14,240,730,1440)];
        var scene=new Scene(world);
        var space=new MeetingSpace();
        var actor=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(11));
        actor.Trait=Temper.Steady;
        space.Attach(actor);
        var planner=new Excursion(body71,0,new Random(11));
        var path=WalkTrack.Place(World.Home,body71,0,out _,true);
        var route=Corridor.For(World.Home,path,false);
        actor.Advance(route,path,default,false,0,0);
        actor.X=398;
        actor.Aim(1700);
        actor.Advance(route,path,default,false,.2,0);
        // The automatic survey follows curiosity and a random delay. The
        // half-second stability interval begins when the ledge is booked.
        double launch=0;
        Ascent? trip=null;
        int booked=0,frame=0;
        for(int i=1;i<=600;i++)
        {
            double now=i/60d;
            scene.Update(now);
            actor.Advance(route,path,default,false,1d/60,now);
            trip=planner.Advance(scene,World.Home,actor,Ground.Of(route),true,1d/60,now,out _);
            if(booked==0 && actor.Booking is { Id:14 })
            {
                booked=i;
                launch=actor.X;
                Check(actor.Approach==launch,"hold the current launch point immediately upon booking");
            }
            if(booked!=0 && actor.X!=launch) throw new Exception("moved during launch hold");
            if(trip!=null) {frame=i;break;}
        }
        Check(booked>0 && frame-booked==30 && trip is {} step && step.Area.Target==14 &&
            step.Launch==launch && CloseTo(step.Landing,launch+104) && actor.Approach==null,
            "half-second stability without overshoot, retreat or a lingering aim");
        Console.WriteLine($"LAUNCH 60Hz start=398 booked={booked} x={launch} frame={frame} land={trip!.Value.Landing}");
    }

    private static void CheckOcclusion()
    {
        Tour Partial(int seed)
        {
            var w=new World();
            w.Windows=[w.Edge(8,340,401,300,550),w.Edge(9,240,730,1440)];
            var t=new Tour(w,seed);
            t.Actor.Options=WalkOptions.Default;
            return t;
        }
        var walk=Partial(114);
        walk.WaitFor(()=>walk.At.Foot.Mode==TravelMode.Prepare);
        double launch=walk.Actor.X;
        walk.WaitFor(()=>walk.At.Foot.Mode==TravelMode.Land);
        var safe=walk.At.Foot.Ground;
        double landed=walk.Actor.X;
        Check(safe is {Id:9,Left:790,Right:1531,Y:730} && safe.Supports(landed) &&
            walk.Motion.Visits==(9,0),"real walk lands inside the exposed part behind a narrow foreground window");
        double lo=landed,hi=landed;
        for(int i=0;i<120;i++)
        {
            var r=walk.Tick();
            if (r.Foot.Ground!=safe || !safe.Supports(r.Foot.X) || Ground.Of(walk.Actor.Route)!=safe ||
                r.Path.Scale!=2) throw new Exception("walk outside exposed fragment or rescaled body");
            lo=Math.Min(lo,r.Foot.X); hi=Math.Max(hi,r.Foot.X);
        }
        Check(hi-lo>150,"six seconds walking after landing retain the fragment and original scale");
        Console.WriteLine($"FRAGMENT launch={launch:F2} land={landed:F2} walked=[{lo:F2},{hi:F2}] probes={walk.World.Probes}");
        var back=walk.World.Windows[1];
        walk.World.Windows=[walk.World.Edge(8,240,401,280,550),back];
        bool wider=false;
        for(int i=0;i<16;i++)
        {
            double before=walk.Actor.X;
            var r=walk.Tick();
            if (Math.Abs(before-r.Foot.X)>7.5001 || r.Foot.Ground.Id!=9) throw new Exception("boundary change transported body");
            wider |= r.Foot.Ground.Left==670;
        }
        Check(wider,"moving an occluder only changes usable bounds");
        double x=walk.Actor.X;
        walk.World.Windows=[walk.World.Edge(8,x-100,401,200,550),back];
        walk.WaitFor(()=>walk.At.Foot.Mode==TravelMode.Falling,16);
        Check(Math.Abs(walk.At.Foot.X-x)<100 && walk.At.Foot.Y==730 && walk.At.Foot.Ground.Id==0,
            "blocked occupied point falls in place even if another fragment remains");
        walk.WaitFor(()=>walk.At.Foot.Mode==TravelMode.Walking);
        Check(walk.At.Foot.Y==1032,"blocked occupied edge resumes on taskbar");

        foreach (var mode in new[]{TravelMode.Prepare,TravelMode.Jump})
        {
            var t=Partial(37);
            t.WaitFor(()=>t.At.Foot.Mode==mode && (mode==TravelMode.Prepare || t.At.Foot.Ms>=400));
            t.World.Windows=[t.World.Edge(8,640,401,1100,550),back];
            bool fall=false,recovered=false;
            for(int i=0;i<65;i++)
            {
                var r=t.Tick();
                fall |= r.Foot.Mode==TravelMode.Falling;
                if(!recovered && t.Motion.Visits!=(0,0)) throw new Exception("false visit before recovery");
                recovered |= r.Foot is { Mode:TravelMode.Walking,Ground.Id:0 };
                if (r.Foot is {Mode:TravelMode.Land,Ground.Id:9}) throw new Exception("covered landing");
            }
            Console.WriteLine($"BLOCK {mode} fall={fall} end={t.At.Foot.Mode}/{t.At.Foot.Ground.Id} visits={t.Motion.Visits}");
            Check(recovered && (mode==TravelMode.Prepare ? t.Motion.Visits==(0,0) && t.At.Foot.Ground.Id==0 :
                t.Motion.Visits==(8,0) && t.At.Foot.Ground.Id==8) && fall==(mode==TravelMode.Jump),$"{mode} loss with surviving left fragment never records a visit or warps");
        }
        var late=Partial(43);
        late.WaitFor(()=>late.At.Foot.Mode==TravelMode.Jump);
        late.World.Windows=[late.World.Edge(8,340,401,250,550),back];
        late.WaitFor(()=>late.At.Foot.Mode==TravelMode.Land);
        Check(late.At.Foot.Ground is {Id:9,Left:740} && late.Actor.X>=790,
            "widening the destination during flight preserves the original landing");
        var narrow=new World();
        narrow.Windows=[narrow.Edge(4,620,720,170,190),narrow.Edge(1,610,855)];
        var oldReject=new Tour(narrow,479);
        oldReject.WaitFor(()=>oldReject.At.Foot.Mode==TravelMode.Land);
        Check(oldReject.At.Foot.Ground is {Id:1,Left:940,Right:1061},
            "the former blanket rejection now accepts only its 121px exposed remnant");
        var split=new World();
        split.Windows=[split.Edge(1,850,510,220,480),split.Edge(2,0,855,1920)];
        var pair=VisibleEdges.All(new Scene(split),World.Home,body71,0,true,100).ToArray();
        Check(pair.Length==2 && pair[0].Part is {Left:149,Right:700} &&
            pair[1].Part is {Left:1220,Right:1771},"single HWND exposes two disjoint ledges");
        var splitWalk=new Tour(split,102);
        splitWalk.WaitFor(()=>splitWalk.At.Foot.Mode==TravelMode.Land);
        var selected=splitWalk.At.Foot.Ground;
        for(int i=0;i<100;i++)
            if(splitWalk.Tick().Foot.Ground!=selected || !selected.Supports(splitWalk.Actor.X))
                throw new Exception("crossed a forbidden gap");
        Check(pair.Any(p=>p.Part==selected),"post-landing route never crosses a covered hole");
    }

    private static void CheckTrips()
    {
        var w=new World();
        w.Windows=[w.Edge(21,60,855),w.Edge(22,1240,540)];
        var enabled=new Tour(w,47);
        enabled.Actor.Options=WalkOptions.Default;
        List<nint> ids=[];
        List<int> locations=[];
        for(int i=0;i<12000;i++)
        {
            var before=enabled.At.Foot.Mode;
            var at=enabled.Tick().Foot;
            if(at.Mode==TravelMode.Skip) throw new Exception("skip displaced available destination");
            if(before!=TravelMode.Jump || at.Mode!=TravelMode.Land) continue;
            ids.Add(at.Ground.Id);
            locations.Add((int)Math.Round(at.X));
            if(enabled.Motion.Visits!=(ids[^1],ids.Count>1?ids[^2]:0)) throw new Exception("wrong visit ring");
        }
        Console.WriteLine($"VISITS 600s low={ids.Count(i=>i==21)} high={ids.Count(i=>i==22)} first={string.Join(",",ids.Take(6))} x={string.Join(",",locations.Take(6))}");
        Check(ids.Count>=12 && ids[0]==21 && ids.Select((id,i)=>id==(i%2==0?21:22)).All(v=>v),
            "fresh high beats recent low, both revisited across a ten-minute real walk");
        var disabled=new Tour(w,47);
        int lowCount=0;
        for(int i=0;i<6000;i++)
        {
            var prior=disabled.At.Foot.Mode;
            var at=disabled.Tick().Foot;
            if(at.Ground.Id==22 || at.Mode==TravelMode.Skip) throw new Exception("high off or ledge priority");
            if(at.Mode==TravelMode.Land && prior==TravelMode.Jump) lowCount++;
        }
        Check(lowCount>=6 && disabled.Motion.Visits==(21,0) && enabled.Motion.Visits.Older!=0,
            "high disabled for five minutes and visit memory belongs to each actor");
        var change=new Tour(w,51);
        change.Actor.Options=WalkOptions.Default;
        change.WaitFor(()=>change.At.Foot.Mode==TravelMode.Land && change.At.Foot.Ground.Id==21);
        change.WaitFor(()=>change.At.Foot.Mode==TravelMode.Jump && change.At.Foot.Ground.Id==22,2000);
        change.Actor.Options=new(false);
        change.WaitFor(()=>change.At.Foot.Mode==TravelMode.Walking);
        Check(change.Motion.Visits==(21,0) && change.At.Foot.Ground.Id==0,"switching off high in flight cancels safely and keeps history");
    }

    private static void CheckDiscovery()
    {
        World Multi(int n)
        {
            var world = new World();
            world.Windows=Enumerable.Range(0,n).Select(i=>world.Edge(11+i,10+480*i,i<2?875:620,454,300)).ToArray();
            return world;
        }
        bool Cycle(List<nint> order) => order.Skip(3).SequenceEqual(order.Take(order.Count-3));
        int trials=0,misses=0,cycles=0;
        var floor=new Ground(0,149,1771,1032,1);
        foreach(int count in new[]{3,4})
        {
            var world=Multi(count);
            var edges=VisibleEdges.All(new Scene(world),World.Home,body71,0,true,100).ToArray();
            Check(edges.Length==count,$"all {count} reachable windows clear the body");
            foreach(int start in new[]{200,960,1700})
            for(int seed=0;seed<100;seed++)
            {
                double x=start;
                var rng=new Random(seed);
                nint last=0,older=0;
                var history=new nint[6];
                List<nint> visits=[];
                for(int i=0;i<36;i++)
                {
                    RoutePicker picker=default;
                    foreach(var edge in edges)
                    {
                        var step=WalkPolicy.Approach(x,true,floor,edge.Part,2,edge.Ceiling,1032,true,last,older,false)!.Value;
                        picker.Consider(new(edge.Area,edge.Part,step),last,older,false,rng,history);
                    }
                    var pick=picker.Choose(rng)!.Value;
                    if(i==0 && pick.HighLimit!=0 || pick.Area.Target==last) throw new Exception("first choice or direct repeat");
                    x=pick.Landing;
                    (last,older)=(pick.Area.Target,last);
                    RoutePicker.Record(history,last);
                    visits.Add(last);
                }
                if(visits.Distinct().Count()!=count) misses++;
                if(Cycle(visits)) cycles++;
                trials++;
            }
        }
        Console.WriteLine($"DISCOVERY {trials}x36 missed={misses} threeCycles={cycles}");
        Check(trials==600 && misses==0 && cycles==0,"3/4 windows, 3 starts and seeds 0..99 discover every ledge without a locked three-cycle");

        var image=Sample.Make(new Library().Groups[0][0]);
        foreach(int start in new[]{200,960,1700})
        {
            var w=Multi(4);
            var t=new Tour(w,32197+start);
            t.Actor.Options=WalkOptions.Default;
            t.Tick();
            t.Drop(start,1032,image);
            List<nint> visits=[];
            List<int> x=[];
            int descended=0;
            for(int i=0;i<24000;i++)
            {
                var before=t.At.Foot;
                var r=t.Tick().Foot;
                if(r.Mode==TravelMode.Land && before.Mode==TravelMode.Falling && r.Ground.Id==0) descended++;
                if(r.Mode!=TravelMode.Land || before.Mode!=TravelMode.Jump) continue;
                if(!r.Ground.Supports(r.X) || r.Ground.Id==0 || r.Ground.Id==visits.LastOrDefault())
                    throw new Exception("unexpected landing during discovery");
                visits.Add(r.Ground.Id);
                x.Add((int)Math.Round(r.X));
            }
            Console.WriteLine($"TOUR 1200s x={start} n={visits.Count} floor={descended} perWindow={string.Join(",",Enumerable.Range(11,4).Select(id=>visits.Count(v=>v==id)))} first={string.Join(",",visits.Take(8))} x={string.Join(",",x.Take(8))}");
            Check(visits.Count>=36 && descended>20 && visits.Take(36).Distinct().Count()==4 &&
                !Cycle(visits.Take(36).ToList()) && visits[0] is 11 or 12,
                $"four-window patrol departs from drop at {start}, discovers all four and returns");
        }
    }

    private static void CheckSkipCadence()
    {
        foreach(int speed in new[]{75,125})
        {
            var slow=new Tour(new World(),913);
            var fast=new Tour(new World(),913);
            slow.Actor.Options=new(false);slow.Actor.Space.MotionFps=4;
            fast.Actor.Options=new(false);fast.Actor.Space.MotionFps=12;
            slow.Actor.SpeedPercent=fast.Actor.SpeedPercent=speed;
            int airborne=0;
            double lastStep=0;
            for(int i=0;i<6000;i++)
            {
                var prior=slow.At.Foot;
                var a=slow.Tick(.025).Foot;
                var b=fast.Tick(.025).Foot;
                if(a!=b || slow.Actor.Walked!=fast.Actor.Walked) throw new Exception("fps altered patrol");
                // A shortened step carries its actual signed speed into the jump.
                if(a.Mode!=TravelMode.Skip) {lastStep=a.X-prior.X;continue;}
                if(Math.Abs(lastStep)<1e-7 || Math.Abs(lastStep)>MotionV4.Rate(speed)*2*.025+1e-7 ||
                    !CloseTo(a.X-prior.X,lastStep)) throw new Exception("air speed");
                airborne++;
            }
            Check(airborne>60,$"skip travel at {speed}% speed is identical at 4 and 12 walking fps");
        }

        // Insert a window behind the unchanged foreground shortly before the
        // reference hop. It must be found without relying on a focus event.
        var w=new World();
        var front=w.Edge(55,0,330,100,150);
        w.Windows=[front];
        var baseline=new Tour(w,220);
        var changed=new Tour(w,220);
        int ticks=0;
        do
        {
            baseline.Tick(.025);
            ticks++;
        } while(baseline.At.Foot.Mode!=TravelMode.Skip && ticks<2000);
        if(ticks>=2000) throw new Exception("reference skip missing");
        for(int i=1;i<ticks;i++) changed.Tick(.025);
        w.Windows=[front,w.Edge(77,700,855,1110)];
        var next=changed.Tick(.025);
        Check(next.Foot.Mode==TravelMode.Walking && changed.Actor.Approach.HasValue,
            "last survey catches new background window before starting a floor skip");
        changed.WaitFor(()=>changed.At.Foot.Mode==TravelMode.Land);
        Check(changed.Motion.Visits==(77,0),"late background window actually reached");
    }

    private static async Task CheckAirReuse()
    {
        var feed=new Feed();
        using var group=new PetGroup(_=>feed,(f,i)=>new Surface(f,i));
        group.Configure(PetSpec.Samples(false),false,true);
        var pet=group.Current;
        await Until(()=>!pet.Loading);
        var motion=new WalkMotion(Frame.Union(pet.Library.ForWalk()),0,new Random(239));
        var scene=new Scene(new World());
        var air=pet.Library.Groups[6][0];
        int landed=0;
        for(int i=1;i<=12000 && landed<10;i++)
        {
            double now=i*.025;
            scene.Update(now);
            var r=motion.Advance(scene,World.Home,pet.Actor,default,false,false,.025,now);
            pet.SetAirborne(r.AirFrame);
            if(r.Foot.Mode==TravelMode.Skip)
            {
                await Until(()=>!pet.Loading);
                var actual=r.Picture(air.Frame);
                if(actual==null || actual!=air.Frame) throw new Exception("missing jump image");
                _=actual.Image;
            }
            if(r.Foot.Mode==TravelMode.Land)
            {
                if(air.Frame?.Resident!=null) throw new Exception("air bitmap retained");
                landed++;
            }
        }
        Check(landed==10 && feed.Calls.Count==8 && feed.Calls.Count(c=>c=="A06.0")==1,
            "ten natural hops reuse one A06 request and release its decoded bitmap on every landing");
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
    }
}
