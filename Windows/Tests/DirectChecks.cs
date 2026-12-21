using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckDirect()
    {
        int before=passed;
        CheckNativeBudget();
        await CheckDirectPointer();
        await CheckShippedWalk();
        Console.WriteLine($"DIRECT {passed-before} checks");
    }

    private static async Task CheckShippedWalk()
    {
        // Run both the library loader used on first launch and the walking-only path.
        // Supply geometry instead of querying the user's desktop. No application windows.
        foreach(var trial in new[]{"clear","taskbar","otherScreen","menu","tall","covered","off","viewer","missingRope","prefix96","negative","invalid","legacyOff"})
        {
            var w=new World();
            if (trial=="negative") w.Floor=new(new Rect(-2400,-160,2400,1290),1.25,Monitor:new Rect(-2400,-160,2400,1350));
            var floor=w.Floor;
            var tall=trial is "tall" or "missingRope" or "invalid";
            w.Windows=[w.Edge(701,392,tall?70:345,1120,tall?800:540)];
            if(trial=="negative") w.Windows=[w.Edge(701,-1850,290,1400,700)];
            w.Block=trial switch {
                "taskbar"=>new(true,new Rect(0,1032,1920,48)),
                "otherScreen"=>new(true,new Rect(-1280,0,520,720)),
                "menu"=>new(true,null),
                "covered"=>new(true,new Rect(0,0,1920,1080)),
                _=>default
            };
            var scene=new Scene(trial=="prefix96"?new HiddenPrefix(w,96):w);
            var feed=new Feed();
            // Reuse an existing pose as a simulated invalid response for one family.
            if(trial=="missingRope") feed.Handler=(s,_)=>Task.FromResult(Sample.Make(
                s.Motion.Id==9?new Slot(Motion.All[0],0):s));
            if(trial=="invalid") feed.Handler=(s,_)=>s.Motion.Id==9 ?
                Task.FromException<Frame>(new LoadError("invalid pose",Problem.Invalid)) : Task.FromResult(Sample.Make(s));
            bool realSample=trial=="viewer";
            using var group=new PetGroup(realSample?null:_=>feed,(frames,i)=>new Surface(frames,i));
            group.Configure(PetSpec.Samples(false),realSample,true);
            var session=group.Current;
            await Until(()=>!session.Loading);
            var a=session.Actor;
            Check(a.Options==WalkOptions.Default && a.CanJump && a.Options.HighJump && a.CanWalk && session.Walking &&
                session.Library.Loaded==(realSample?113:7),"fresh launch uses auto and high jumps "+trial);
            a.Trait=Temper.Steady;
            if(trial=="off") a.Options=a.Options with {Jumping=Intensity.Off};
            if(trial=="legacyOff") a.Options=new(false);
            var frames=session.Library.ForWalk();
            var motion=new WalkMotion(Frame.Union(frames),0,new Random(876));
            var cycle=new WalkCycle(0);
            int jumps=0, rope=0, ladder=0, land=0, skip=0;
            var mode=TravelMode.Walking;
            for(int i=1;i<=12000;i++)
            {
                double now=i*.025;
                scene.Update(now);
                var result=motion.Advance(scene,scene.Area!.Value,a,cycle.Advance(.025,false,session.Rest),false,false,.025,now);
                session.SetAirborne(result.AirFrame);
                if(session.Loading) await Until(()=>!session.Loading);
                var image=result.Picture(session.Library.Groups[6][0].Frame);
                var drawing=SpriteLayout.Plan(motion.DisplayArea,result,frames[result.Action.Pose.Index],image);
                motion.RecordDrawing(drawing.Center,drawing.ContactY);
                var phase=result.Foot.Mode;
                if(mode!=phase)
                {
                    if(phase==TravelMode.Skip) skip++;
                    if(phase==TravelMode.Jump && result.Foot.Ground.Id!=0) jumps++;
                    if(phase==TravelMode.Land && result.Foot.Ground.Id!=0) land++;
                    if(phase==TravelMode.Climb && result.Climbing is {} climb)
                    {
                        if(climb.Route.Rope) rope++; else ladder++;
                    }
                }
                mode=phase;
            }
            if (trial is "off" or "menu" or "covered")
                Check(jumps+land+rope+ladder+skip==0 && w.Scans==0,"explicit off or covered area stays grounded "+trial);
            else if (trial=="legacyOff")
                Check(jumps+rope+ladder+land==0,"high opt-out not bypassed on repeat");
            else if(trial=="tall") Check(rope>1 && ladder>1 && jumps==0,"tall edge retains alternating climbs");
            else if(trial is "invalid" or "missingRope")
                Check(ladder>1 && rope==0 && feed.Calls.Distinct().Count()==feed.Calls.Count &&
                    feed.Calls.Count<=12,"unavailable rope does not disable healthy ladder "+trial);
            else Check(jumps>1 && rope>1 && ladder>1 && land>=jumps && w.Scans<120 &&
                (realSample || feed.Calls.Count==12 && feed.Calls.Distinct().Count()==12),
                "live motion and loader over five minutes with bounded scans "+trial);
            Console.WriteLine($"WALK14 {trial} jump={jumps} landed={land} rope={rope} ladder={ladder} skip={skip} scans={w.Scans} frames={session.Library.Loaded}");
        }
    }

    // Native calls stop at this seam. Selection and verification use the same
    // production budgets, direction, support identity and maximized-window rule.
    private sealed class HiddenPrefix(World scene,int hidden):IEnvironmentSource,IDropSource,ILedgeProbe
    {
        public int Probes;
        public bool Maximized;
        private nint Id=>hidden+1;
        private DesktopArea Target=>scene.Windows[0] with {Target=Id};
        public DesktopArea? Inspect(nint h)
        {
            Probes++;
            if (h==Id) return Target;
            return Maximized && h==1 ? scene.Floor : null;
        }
        public Reading Read()=>new(Target,0,scene.Block);
        public DesktopArea? At(Point point)=>scene.Floor;
        public DesktopArea? Follow(nint h)=>Inspect(h);
        public bool Available(nint h)=>h==Id;
        public IEnumerable<DesktopArea> Supports(DesktopArea home)
        {
            scene.Scans++;
            return WindowBand.Read(1,h=>h<Id?h+1:0,Inspect,h=>Maximized,home,null);
        }
        public IEnumerable<DesktopArea> Through(DesktopArea target)=>
            WindowBand.Read(Id-1,h=>h-1,Inspect,h=>Maximized,target.Floor,target);
    }

    private static void CheckNativeBudget()
    {
        var w=new World();
        w.Windows=[w.Edge(701,392,345,1120,540)];
        foreach(int n in new[]{0,63,64,96,180,255,256,800})
        {
            var source=new HiddenPrefix(w,n);
            var scene=new Scene(source);
            var target=source.Read().Area!.Value;
            bool found=VisibleEdges.All(scene,w.Floor,Profile12,0,true,100).Any(e=>e.Area==target);
            int pre=source.Probes;
            bool confirmed=VisibleEdges.At(scene,target,900,Profile12,0,true,100)!=null;
            Check(found==(n<256) && found==confirmed && pre<=256 && source.Probes-pre<=256,
                $"hidden prefix {n} bounded, survey and landing agree");
            if (n==96)
            {
                source.Maximized=true;
                Check(!scene.Supports(w.Floor).Any() && !scene.Through(target).Any(),
                    "opaque maximized foreground stops selection and revalidation");
            }
        }
        int probes=0;
        int many=WindowBand.Read(1,h=>h+1,h=>{probes++;return w.Windows[0] with {Target=h};},
            h=>false,w.Floor,null).Count();
        Check(many==64 && probes==64,"64 eligible surfaces short-circuit further enumeration");
        var b=new ScreenBlock(true,new Rect(-520,0,520,730));
        Check(!b.BlocksTravel(w.Floor.Work) && b.BlocksTravel(new Rect(-1920,0,1920,1032)) &&
            new ScreenBlock(true,new Rect(1,1031,10,5)).BlocksTravel(w.Floor.Work) &&
            new ScreenBlock(true,null).BlocksTravel(w.Floor.Work),"one-pixel and unknown menu cover still block");
        Console.WriteLine("REPRO hidden=0,63,64,96,180,255 OK; 256,800 safely capped; maximized blocked");
    }

    private static async Task CheckDirectPointer()
    {
        var first=new Feed();
        var second=new Feed();
        using var group=new PetGroup(s=>s.Violet?second:first,(frames,lane)=>new Surface(frames,lane));
        group.Configure(PetSpec.Samples(true),false,true);
        await Until(()=>group.Pets.All(p=>!p.Loading));
        var source=new DropSource();
        var scene=new Scene(source);
        var session=group.Current;
        var space=group.Space;
        var a=session.Actor;
        var b=group.Pets[1].Actor;
        var images=session.Library.ForWalk();
        var bounds=Frame.Union(images);
        var driver=new WalkMotion(bounds,0,new Random(224));
        var partner=new WalkMotion(bounds,1,new Random(225));
        var gesture=new DirectDrag();
        a.Interactive+=v=>{if (!v) {driver.Release();gesture.End(a,driver);}};
        var pixel=new int[1];
        var now=1d;
        WalkResult at=default;
        SpriteLayout draw=default;
        void Tick(bool idle=false)
        {
            now+=.025;
            scene.Update(now);
            at=driver.Advance(scene,scene.Area!.Value,a,default,idle,false,.025,now);
            session.SetAirborne(at.AirFrame);
            partner.Advance(scene,scene.Area.Value,b,default,false,false,.025,now);
            draw=SpriteLayout.Plan(driver.DisplayArea,at,images[at.Action.Pose.Index],
                at.Picture(session.Library.Groups[6][0].Frame));
            driver.RecordDrawing(draw.Center,draw.ContactY);
        }
        void Settle()
        {
            for(int i=0;i<80;i++){Tick();if(DirectDrag.Available(a)) return;}
            throw new Exception("no new grip after release");
        }
        // Sample from the actual alpha channel, including transparent holes.
        Point Find(bool solid)
        {
            for(double y=draw.Ink.Top+.5;y<draw.Ink.Bottom;y+=1)
                for(double x=draw.Ink.Left+.5;x<draw.Ink.Right;x+=1)
                {
                    var p=new Point(x,y);
                    if (Grip.Hit(draw,p,at.Path.Scale,at.Action.Pose.Right,pixel)==solid) return p;
                }
            throw new Exception("test pixel missing");
        }
        bool Press(Point p)=>gesture.Press(a,p,draw,at.Path.Scale,at.Action.Pose,driver.DisplayArea.Dpi,now,pixel);
        for(int i=0;i<24;i++) Tick();
        Check(space.DirectDrag && DirectDrag.Available(a) && DirectDrag.Available(b) && !space.Moving &&
            first.Calls.Count==7 && second.Calls.Count==7,"immediate drag available to each pet with no idle prefetch");
        var p=Find(true);
        Check(!Press(Find(false)) && !Press(draw.Box.TopLeft) && !gesture.Pressed,
            "transparent pixels, holes and padding pass through");
        a.Badge=new Rect(p.X-2,p.Y-2,5,5);
        Check(!Press(p),"badge excluded independently of sprite pixels");
        a.Badge=Rect.Empty;
        space.SetDirectDrag(false);
        Check(!Press(p) && !DirectDrag.Available(b) && !space.Moving,"one switch restores full click-through");
        space.SetDirectDrag(true);
        double previous=a.X;
        Check(Press(p) && gesture.Track(a,driver,p+new Vector(3,3),now) && !space.Moving,
            "small click jitter is below the drag threshold");
        gesture.End(a,driver);
        Check(a.X==previous && !gesture.Pressed && first.Calls.Count==7 && a.Faces.Selected==null,
            "a click neither drops nor requests a new pose");
        Check(Press(p) && gesture.Track(a,driver,p+new Vector(4,0),now) &&
            space.IsHeld(a) && !DirectDrag.Available(b) && !space.BeginDrag(b,b.X,now),
            "one physical threshold crossing claims only the pressed pet");
        var face=a.Faces.Selected;
        double walked=b.Walked;
        var offset=(p-new Point(draw.Center,draw.ContactY))/at.Path.Scale;
        var left=source.Left;
        var path=WalkTrack.Place(left,bounds,0,out _);
        var foot=new Point(-1370,550);
        var pointer=foot+offset*path.Scale;
        for(int i=0;i<20;i++)
        {
            if(!gesture.Track(a,driver,pointer,now)) throw new Exception("lost capture");
            Tick();
        }
        await Until(()=>!session.Loading);
        Check(at.Foot.Mode==TravelMode.Held && Math.Abs(at.Foot.X-foot.X)<.001 && Math.Abs(at.Foot.Y-foot.Y)<.001 &&
            at.Path.Scale==path.Scale && face!=null && a.Faces.Selected==face && b.Walked>walked &&
            first.Calls.Count==9 && second.Calls.Count==7,"grab offset retained across negative origin and 150% DPI while peer walks");
        var upper=left with {Target=61,Frame=new Rect(-1900,554,1250,360)};
        source.Windows=[upper];
        gesture.End(a,driver);
        Tick();
        Check(at.Foot.Mode==TravelMode.Land && at.Foot.Ground.Id==61 && at.Foot.Y==554 &&
            Math.Abs(at.Foot.X+1370)<.001 && !space.Moving && !gesture.Pressed && a.Faces.Selected==null,
            "release snaps below the pointer, with no trip to the initial destination");
        Settle();
        p=Find(true);
        Check(Press(p) && gesture.Track(a,driver,p+new Vector(5,0),now) && !space.Moving &&
            gesture.Track(a,driver,p+new Vector(6,0),now) && space.IsHeld(a),"DPI scales threshold on second grab without rearming");
        source.Windows=[];
        gesture.Track(a,driver,new Point(-1000,370),now);
        Tick();
        var last=at.Foot;
        space.SetDirectDrag(false);
        Tick();
        Check(!space.Moving && !gesture.Pressed && !space.Dragging && at.Foot.Mode==TravelMode.Falling &&
            CloseTo(at.Foot.X,last.X) && CloseTo(at.Foot.Y,last.Y),
            "cancel on a lost platform falls from the last held position");
        space.SetDirectDrag(true);
        Settle();
        Check(at.Foot.Y==left.Work.Bottom && at.Foot.Ground.Id==0 && a.Approach==null,"safe floor recovery");
        p=Find(true);
        Check(Press(p) && !gesture.Valid(a,now+21),"abandoned press expires without claiming the pair");
        gesture.End(a,driver);
        Check(Press(p) && gesture.Track(a,driver,p+new Vector(-36,-40),now),"capture can be reacquired");
        Tick();
        gesture.End(a,driver);
        gesture.End(a,driver);
        Settle();
        Check(space.DirectDrag && !space.Moving && a.Faces.Selected==null && !gesture.Pressed,
            "capture lost and repeated release are idempotent");
        p=Find(true);
        Check(Press(p) && gesture.Track(a,driver,p+new Vector(16,-70),now),"repeat grip before timeout");
        Tick();
        space.Expire(now+21);
        Settle();
        Check(!space.Dragging && !gesture.Pressed && a.Faces.Selected==null,"held timeout releases capture state");
        a.Occluded=true;
        Check(!DirectDrag.Available(a),"popup cover disables drag on this pet only");
        a.Occluded=false;
        Tick(true);
        Check(!DirectDrag.Available(a) && DirectDrag.Available(b),"idle is click-through while other pet remains available");
        Tick();
        Check(DirectDrag.Available(a),"input return restores ability to drag");
        const int flags=WalkWindow.NoActivate|WalkWindow.ToolWindow|0x80000;
        Check(WalkWindow.InputStyle(flags|WalkWindow.PassThrough,true)==flags &&
            WalkWindow.InputStyle(flags,false)==(flags|WalkWindow.PassThrough),"layered tool and activation flags survive both input states");
        Console.WriteLine($"DRAG14 click threshold 4/6px, grip at {foot.X:F0},{foot.Y:F0}, ledge=554, floor={left.Work.Bottom}, peer=independent");
    }
}
