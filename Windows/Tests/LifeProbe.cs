using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;

namespace Avatar;

// In a 1.12.1 comparison copy, use d.Image.Image for both branches below.
// The old viewer has no walker cache.
// Fixed step count, seeded walkers and the same cached sample images on both sides.
internal static class LifeProbe
{
    private static readonly bool Uncached=Environment.GetCommandLineArgs().Contains("--uncached");
    private static readonly bool Decode=Environment.GetCommandLineArgs().Contains("--decode");
    internal sealed class Desk(bool busy,bool idle):IEnvironmentSource,ILedgeProbe,IDropSource
    {
        public readonly DesktopArea Floor=new(new Rect(0,0,2560,1392),1,Monitor:new Rect(0,0,2560,1440));
        public DesktopArea[] Windows=[];
        public int Reads,Scans,AtCalls,Prefix,Followed,Inspected;
        public void Setup()
        {
            if(!busy)return;
            Windows=Enumerable.Range(0,36).Select(i=>Floor with { Target=i+1,Frame=i switch
            {
                0=>new Rect(340,1060,850,290),
                1=>new Rect(1280,66,780,1040),
                2=>new Rect(1540,1190,800,190),
                _=>new Rect((i*223)%1960,325+(i*257)%650,650,355)
            }}).ToArray();
        }
        public Reading Read(){Reads++;return new(Windows.Length>0?Windows[0]:Floor,idle?70000u:0);}
        public DesktopArea? At(Point cursor){AtCalls++;return Floor;}
        public DesktopArea? Follow(nint id){Followed++;return id>0 && id<=Windows.Length?Windows[(int)id-1]:null;}
        public bool Available(nint id)=>id>0 && id<=Windows.Length;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)
        {Scans++;Inspected+=Windows.Length;return Windows;}
        public IEnumerable<DesktopArea> Through(DesktopArea target)
        {
            Prefix++;
            for(int i=(int)target.Target-2;i>=0;--i){Inspected++;yield return Windows[i];}
            Inspected++;yield return Windows[(int)target.Target-1];
        }
    }

    private sealed class Pet
    {
        public readonly Walker Actor;
        private readonly WalkMotion motion;
        private readonly WalkCycle cycle;
        private readonly RestFrames rest;
        private readonly Library images=new();
        private readonly Frame[] ordinary;
        private TravelMode lastMode;
        private int lastStill=-1,style;
        private bool resting,hasFace,air;
        public int Trips,Hops,Rails,Pauses,Repeated,Faces,Steps;
        public Pet(int lane,int seed,MeetingSpace space)
        {
            cycle=new WalkCycle(lane);
            rest=new(images);
            var greetings=new GreetingFrames(rest);
            foreach(var i in new[]{0,2,6,7,8,9,13,24})
                foreach(var slot in images.Groups[i]) images.Store(slot,Sample.Make(slot,lane==1));
            foreach(var s in rest.Expressions.Concat(greetings.Slots))
                if(s.Pending)s.Frame=Sample.Make(s,lane==1);
            ordinary=images.ForWalk();
            Actor=new(lane,space,greetings,()=>{},new Random(seed+lane*11));
            Actor.Trait=lane==0?Temper.Lively:Temper.Calm;
            space.Attach(Actor);
            motion=new(Frame.Union(ordinary),lane,new Random(seed+82+lane));
        }
        public void Tick(Scene scene,double now,double dt)
        {
            scene.Update(now);
            bool idle=scene.Resting;
            var step=cycle.Advance(dt,idle,rest);
            double before=Actor.Walked;
            var r=motion.Advance(scene,scene.Area!.Value,Actor,step,idle,false,dt,now);
            var art=r.Picture(images.Groups[6][0].Frame);
            var d=SpriteLayout.Plan(motion.DisplayArea,r,ordinary[r.Action.Pose.Index],art);
            if(Decode)
            {
                if(air && !r.AirFrame)images.Groups[6][0].Frame?.ReleaseImage();
                air=r.AirFrame;
                _=Uncached || idle || Actor.Idle ? d.Image.Image : Actor.Images.Show(d.Image);
            }
            motion.RecordDrawing(d.Center,d.ContactY);
            if(!double.IsFinite(d.Center+d.ContactY) || !motion.DisplayArea.Work.Contains(new Point(d.Center,d.ContactY)) && !d.Seated)
                throw new Exception("contact out of bounds");
            if(r.Foot.Mode!=lastMode)
            {
                if(r.Foot.Mode==TravelMode.Jump)Trips++;
                if(r.Foot.Mode==TravelMode.Skip)Hops++;
                if(r.Foot.Mode==TravelMode.Climb)Rails++;
                lastMode=r.Foot.Mode;
            }
            bool still=!idle && Actor.Reaction==null && lastMode==TravelMode.Walking && before==Actor.Walked;
            bool face=still && art!=null && d.Image==art;
            if(face && !hasFace)Faces++;
            hasFace=face;
            if(before!=Actor.Walked)Steps++;
            if(still)
            {
                if(!resting)style=0;
                if(d.Seated)style=2;
                else if(face && style==0)style=1;
            }
            else if(resting)
            {
                Pauses++;
                if(style==lastStill)Repeated++;
                lastStill=style;
            }
            resting=still;
        }
    }

    private static void Measure(int n,bool busy,bool idle,int rounds)
    {
        int reads=0,monitors=0,scans=0,prefix=0,checks=0,follow=0,jumps=0,hops=0,climbs=0,meets=0,stops=0,repeat=0,faces=0,walk=0;
        long bytes=0;
        double cpu=0,elapsed=0;
        using var process=Process.GetCurrentProcess();
        for(int round=0;round<rounds;++round)
        {
            var desk=new Desk(busy,idle);
            desk.Setup();
            var scene=new Scene(desk);
            var space=new MeetingSpace(new Random(777+round)) {Relationship=Bond.Friend};
            var pets=Enumerable.Range(0,n).Select(i=>new Pet(i,300+round,space)).ToArray();
            int ticks=rounds==1?1000:idle?10000:24000;
            double dt=idle?.06:.025;
            process.Refresh();
            var start=process.TotalProcessorTime;
            var t=Stopwatch.GetTimestamp();
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            for(int j=1;j<=ticks;j++) foreach(var pet in pets)pet.Tick(scene,j*dt,dt);
            bytes+=GC.GetAllocatedBytesForCurrentThread()-allocated;
            elapsed+=Stopwatch.GetElapsedTime(t).TotalMilliseconds;
            process.Refresh();
            cpu+=(process.TotalProcessorTime-start).TotalMilliseconds;
            reads+=desk.Reads;monitors+=desk.AtCalls;scans+=desk.Scans;prefix+=desk.Prefix;
            checks+=desk.Inspected;follow+=desk.Followed;meets+=space.Count;
            foreach(var p in pets)
            {
                jumps+=p.Trips;hops+=p.Hops;climbs+=p.Rails;stops+=p.Pauses;repeat+=p.Repeated;faces+=p.Faces;walk+=p.Steps;
            }
        }
        if(rounds==1)return;
        if(idle && (walk+jumps+hops+climbs+scans+meets!=0) || !idle && walk<1000) throw new Exception("probe inactivity");
        Console.WriteLine(FormattableString.Invariant($"PROBE decode={Decode} n={n} busy={busy} idle={idle} rounds={rounds} cpuMs={cpu:F2} elapsedMs={elapsed:F2} alloc={bytes} private={process.PrivateMemorySize64} reads={reads} at={monitors} scans={scans} prefix={prefix} inspected={checks} follow={follow} jumps={jumps} hops={hops} rails={climbs} meets={meets} stops={stops} repeats={repeat} faces={faces} walkingTicks={walk}"));
    }
    public static void Run()
    {
        foreach(int rounds in new[]{1,8})
        foreach(bool idle in new[]{false,true})
        foreach(bool busy in new[]{false,true})
        foreach(int n in new[]{1,2})
            if(!idle || !busy)Measure(n,busy,idle,rounds);
    }
}
