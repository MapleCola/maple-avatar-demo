using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckLife()
    {
        int initial=passed;
        CheckInactiveSearch();
        CheckLifeScene();
        await CheckLifeImages(false);
        await CheckLifeImages(true);
        CheckLifeRelations();
        await CheckEarlySeat();
        CheckLifeSequences();
        Console.WriteLine($"LIFE {passed-initial} checks");
    }

    private static void CheckInactiveSearch()
    {
        foreach(bool idle in new[]{false,true})
        {
            var source=new ForegroundSearch();
            int scans=0,checks=0;
            nint live=0;
            var area=new World().Edge(183,290,650);
            nint Top(){scans++;return 1;}
            DesktopArea? Inspect(nint h,nint shell)
            {
                checks++;
                return h==live?area with {Target=h}:null;
            }
            DesktopArea? Locate(long ms,nint foreground=999,bool popup=false) =>
                source.Locate(foreground,popup,idle,ms,0,Top,h=>h+1,Inspect);
            // Feed the old 160ms cadence to both policies, even when idle.
            for(int i=0;i<3750;i++)
                if(Locate(i*160)!=null) throw new Exception("phantom window");
            Check(checks==scans*256 && scans<=(idle?165:310),
                "bounded foreground fallback after a long run of ineligible handles");
            Console.WriteLine($"LIFE fallback idle={idle} calls=3750 full={scans} handles={checks} baseline={3750*256}");
            live=183;
            Check(Locate(600001,998)==area,"new foreground immediately invalidates an empty cache");
            int previous=scans;
            area=area with { Frame=new Rect(295,480,900,500) };
            Check(Locate(600002,998)==area && scans==previous,
                "remembered fallback is remeasured without scanning when it moves");
            live=184;
            Check(Locate(600003,998)?.Target==184 && scans==previous+1,
                "lost candidate refreshes immediately");
            Check(Locate(600004,998,true)?.Target==184 && scans==previous+2,
                "popup transition cannot be hidden by the fallback throttle");
            source.Reset();
            Check(Locate(600005,998,true)?.Target==184 && scans==previous+3,
                "registration changes invalidate the fallback handle");
        }
    }

    private static void CheckLifeScene()
    {
        var world=new World();
        var scene=new Scene(world);
        bool Empty(double at)
        {
            scene.Update(at);
            using var lease=scene.Survey(world.Floor);
            return scene.NoCandidates;
        }
        Check(Empty(0) && Empty(.025) && Empty(1) && world.Scans==1,
            "two actors reuse a bounded empty survey");
        var ledge=world.Edge(6,240,520,1400,380);
        world.Windows=[ledge];
        Check(!Empty(1.2) && world.Scans==2,"new foreground ends empty backoff immediately");
        world.Windows=[];
        Check(VisibleEdges.At(scene,ledge,800,Profile12,0,true,100)==null &&
            DropPlacement.Choose(scene,world.Floor,new Point(800,520),Profile12,0).Area.Target==0,
            "drag release and final validation bypass a cached positive survey");
        var empty=new World();
        var h=new Hiker(empty);
        for(int i=0;i<1200;i++)h.Tick();
        empty.Windows=[empty.Edge(66,250,555,1400,390)];
        h.Wait(()=>h.At.Foot.Mode==TravelMode.Jump && h.At.Foot.Ground.Id==66,500);
        empty.Windows=[];
        h.Wait(()=>h.At.Foot.Mode==TravelMode.Falling,15);
        h.Wait(()=>h.At.Foot.Mode==TravelMode.Walking && h.At.Foot.Ground.Id==0,120);
        Check(h.Actor.Booking==null && h.Actor.Rail==null,"stale ascent becomes a fall and a clean floor walk");
        var background=new LifeProbe.Desk(false,true);
        var idleScene=new Scene(background);
        for(int k=0;k<10000;k++)idleScene.Update(k*.06);
        Check(idleScene.Resting && background.Reads<1750 && background.Scans==0,
            "idle shares fewer reads without searching for destinations");
    }

    private static async Task CheckLifeImages(bool warm)
    {
        var feed=new Feed();
        using var group=new PetGroup(_=>feed,(f,i)=>new Surface(f,i));
        group.Configure(PetSpec.Samples(false),false,true);
        var p=group.Current;
        await Until(()=>!p.Loading);
        var a=p.Actor;
        a.Trait=Temper.Calm;
        a.Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Off);
        if(warm)
        {
            p.SetRest(true);
            await Until(()=>!p.Loading);
            p.SetRest(false);
        }
        var sittingFaces=warm ? WarmSeatedReplies(p) : Array.Empty<Frame>();
        int reads=feed.Calls.Count;
        feed.Handler=(_,_)=>Task.FromException<Frame>(new LoadError("offline",Problem.Connection));
        var library=p.Library;
        var frames=library.ForWalk();
        var motion=new WalkMotion(Frame.Union(frames),0,new Random(859));
        var world=new World();
        var scene=new Scene(world);
        var kinds=new HashSet<BreakPose>();
        int sits=0,smiles=0,returns=0;
        bool seated=false;
        for(int i=1;i<=14400;i++)
        {
            double now=i*.025;
            scene.Update(now);
            var result=motion.Advance(scene,scene.Area!.Value,a,default,false,false,.025,now);
            if(a.Life.Current is {} kind)kinds.Add(kind);
            var frame=result.Picture(null);
            var drawing=SpriteLayout.Plan(motion.DisplayArea,result,frames[result.Action.Pose.Index],frame);
            if(frame!=null)
            {
                if(!warm || drawing.Image!=frame || result.Action.Pose.Index>=3)
                    throw new Exception("new art or moving expression");
                _=frame.Image;
                if(drawing.Seated && (frame==p.Rest.Seat.Frame || p.Rest.Expressions.Take(3).Any(s=>s.Frame==frame) ||
                    sittingFaces.Contains(frame)))sits++;
                else if(frame==p.Rest.Expressions[3].Frame && !drawing.Seated)smiles++;
                else throw new Exception("unrelated cached expression");
            }
            if(seated && !drawing.Seated && drawing.ContactY==world.Floor.Work.Bottom) returns++;
            seated=drawing.Seated;
            motion.RecordDrawing(drawing.Center,drawing.ContactY);
            if(p.Loading || feed.Calls.Count!=reads || result.AirFrame) throw new Exception("new feed demand");
        }
        Check(a.Walked>10000 && a.Life.Decisions is >20 and <180 && kinds.Count>=2,
            "new decisions happen at stops with no dependence on frame rate");
        Check(warm?sits>0 && smiles>0 && returns>0:sits+smiles==0,
            "cached seat and smile reach the actual sprite path, unavailable art uses standing");
        Check(feed.Calls.Count==reads && p.Failure==null && p.Walking,"offline decisions create no load demand");
        Console.WriteLine($"LIFE warm={warm} choices={a.Life.Decisions} poses={kinds.Count} seatedTicks={sits} smileTicks={smiles} standReturns={returns} extraReads={feed.Calls.Count-reads}");
        a.Options=new WalkOptions(false,4,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        double x=a.X;
        for(int i=1;i<=800;i++)motion.Advance(scene,world.Floor,a,default,false,false,.025,360+i*.025);
        Check(a.X==x && a.Life.Current==null && a.Booking==null,"off cancels optional poses and leaves the pet in place");
        p.SetWalk(false);
        Check(a.Life.Decisions==0 && p.Rest.Seat.Frame?.Resident==null &&
            p.Rest.Expressions.All(f=>f.Frame?.Resident==null) && sittingFaces.All(f=>f.Resident==null),
            "end releases compressed-frame decodes and short-term history");
    }

    private static void CheckLifeRelations()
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
}
