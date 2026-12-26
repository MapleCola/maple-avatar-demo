using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static bool CloseTo(double a, double b) => Math.Abs(a - b) < 1e-7;
    private static async Task CheckMotionV4()
    {
        int before = passed;
        CheckV4Speed();
        CheckV4Profiles();
        CheckInterruptions();
        CheckFlight();
        CheckSharedClock();
        await CheckWalkingAdapter();
        await CheckFlightStorage();
        Console.WriteLine($"MOTION {passed-before} checks");
    }

    private static void CheckV4Speed()
    {
        Check(MotionV4.Rate(75) == 56.25 && MotionV4.Rate(100) == 75 && MotionV4.Rate(120) == 90 &&
            MotionV4.Rate(125) == 93.75 && !MotionV4.ValidSpeed(82) && !MotionV4.ValidSpeed(130),
            "desktop rates are per source unit, independent of slot");
        int count = 0;
        void Transition(int from, int to, double prior, double dt, double scale, int sign)
        {
            var s = new Stride { Percent = from };
            double elapsed = prior / (from * .75);
            double x = 0;
            while (elapsed > .2) { x = s.Walk(x, sign * 10000, scale, .2); elapsed -= .2; }
            x = s.Walk(x, sign * 10000, scale, elapsed);
            int old = s.Index;
            s.Percent = to;
            if (!CloseTo(s.Distance, prior) || old != s.Index || s.Walk(x, 0, scale, 0) != x)
                throw new Exception("speed edit changed the foot anchor");
            x = s.Walk(x, sign * 10000, scale, dt);
            double distance = prior + (dt is >= 0 and <= .25 ? to * .75 * dt : 0);
            if (!CloseTo(s.Distance, distance) || !CloseTo(x, sign * scale * distance) ||
                s.Index != (int)Math.Floor((prior / (from * .75) + MotionV4.Delta(dt)) * 8 + 1e-9) % 4) throw new Exception("stride drift");
            count++;
        }
        double[] deltas = [0,.001,.016,.037,.111,.245,.25,.251,1.4,60];
        for (int from = 75; from <= 125; from += 5)
        for (int to = 75; to <= 125; to += 5)
        for (int k = 0; k < 40; k++)
            Transition(from, to, (k / 10 + 1) * 12 + (k % 3 - 1) * .001, deltas[k%10],
                k % 2 == 0 ? 1 : 2.5, k % 4 < 2 ? -1 : 1);
        for (int k = 0; k < 8; k++)
            Transition(k % 2 == 0 ? 75 : 125, k % 2 == 0 ? 125 : 75, k * 12, -.1, 1.5, -1);
        Check(count == 4848, "4848 Windows speed edits and frame boundaries including long stalls");
        var stride = new Stride();
        double end = stride.Walk(-100, -88, 2, .25);
        Check(end == -88 && stride.Distance == 6 && stride.Index == 0 &&
            stride.Walk(300, 700, 2, .08) == 312 && stride.Index == 1,
            "edge clipping, carried coordinate and direction do not add phantom steps");
        var jitter = new Stride();
        double pos = 0;
        foreach (var dt in new[] { .019,.181,.033,.217,.05,.145,.132,.223 })
            pos = jitter.Walk(pos, 999, 2, dt);
        Check(CloseTo(pos, 150) && jitter.Index == 0 && jitter.Walk(pos, 999, 2, 9) == pos &&
            jitter.Walk(pos,999,2,double.NaN) == pos && CloseTo(jitter.Walk(pos,999,2,.02),153),
            "elapsed time skips late poses and discards discontinuities without catch-up");
    }

    private static void CheckV4Profiles()
    {
        var folder = Directory.CreateTempSubdirectory("stride-test-");
        string path = Path.Combine(folder.FullName,"settings.json");
        try
        {
            var a = Demo("synthetic-speed-A");
            var b = Demo("synthetic-speed-B");
            using (var group = new PetGroup(_ => new Feed(),(f,i) => new Surface(f,i),new Preferences(path)))
            {
                group.Configure([a,b],false,false);
                var ui = new SocialDialog(group);
                try
                {
                    Check(!ui.IsVisible && ui.FirstSpeed.Items.Count == 11 && ui.SecondSpeed.Items.Count == 11 &&
                        ui.FirstSpeed.SelectedIndex == 5 && ui.SecondSpeed.SelectedIndex == 5, "speed UI defaults and range");
                    ui.FirstSpeed.SelectedIndex = 9;
                    ui.SecondSpeed.SelectedIndex = 0;
                    ui.SaveChoices();
                    Check(group.Pets[0].Actor.SpeedPercent == 120 && group.Pets[1].Actor.SpeedPercent == 75,
                        "apply per-character speed without restarting");
                }
                finally { ui.Close(); }
            }
            using var after = new PetGroup(_ => new Feed(),(f,i) => new Surface(f,i),new Preferences(path));
            after.Configure([b,a],false,false);
            Check(after.Pets[1].Actor.SpeedPercent == 120 && after.Pets[0].Actor.SpeedPercent == 75 &&
                !File.ReadAllText(path).Contains("synthetic-speed") && !File.ReadAllText(path).Contains("fixture-only"),
                "reverse order restores speed without plaintext identities");
            after.Configure([a],false,false);
            Check(after.Current.Actor.SpeedPercent == 120,"solo retains preferred rate after removing partner");
            after.Configure(PetSpec.Samples(false),false,false);
            Check(after.Current.Actor.SpeedPercent == 100,"sample speed isolated");
        }
        finally { File.Delete(path); folder.Delete(); }
    }

    private static void CheckInterruptions()
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "motion-v4.json")));
        var scenes = doc.RootElement.GetProperty("scenes").EnumerateArray().ToDictionary(
            scene => scene.GetProperty("id").GetString()!, ReadSteps);
        var bottom = new Ground(0,0,920,320,1);
        int count = 0;
        foreach (var (id,state) in new[] {("ladder","ladder"),("rope","rope"),("jump","jump"),("floor","carry"),("sit","sit")})
        {
            var seg = scenes[id].Single(s => s.State == state);
            for (int percent = 5; percent <= 95; percent += 5)
            {
                var run = new VirtualAction(seg,bottom);
                double u = percent / 100d;
                double ms = seg.Ms * u;
                for (int i = 0; i < 10; i++) run.Step(ms / 10000);
                var start = run.Step(0);
                var p = seg.At(ms);
                double expectedY = p.Y + (id == "sit" ? 11 : 0);
                var canceled = run.Step(0,false);
                if (canceled.Mode != TravelMode.Falling || !CloseTo(start.X,canceled.X) || !CloseTo(start.Y,canceled.Y) ||
                    !CloseTo(canceled.X,p.X) || !CloseTo(canceled.Y,expectedY))
                    throw new Exception($"{state} discontinuity at {percent}%");
                var next = run.Step(.008);
                if (id == "jump")
                {
                    double vx = 198d / 720, vy = (-44 - 260 + 520 * u)/720, g = 520d/(720*720);
                    if (!CloseTo(next.X,p.X + vx * 8) || !CloseTo(next.Y,p.Y + vy * 8 + 32 * g))
                        throw new Exception("jump momentum");
                }
                else if (!CloseTo(next.X,p.X) || next.Y < expectedY) throw new Exception("nonvertical drop");
                for (int i = 0; i < 160 && next.Mode != TravelMode.Walking; i++) next = run.Step(.016);
                if (next.Mode != TravelMode.Walking || next.Y != 320 || !bottom.Supports(next.X))
                    throw new Exception("missing safe landing");
                count++;
            }
        }
        Check(count == 95,"95 virtual support closures at 5% intervals preserve the drawn position, momentum and landing");
        var sit = scenes["sit"].Single(s => s.State == "sit");
        Check(new VirtualAction(sit,bottom,2.5).Step(.1,false).Y == 200.5 &&
            new VirtualAction(sit,bottom,2.5).Step(.1,false,false).Y == 173 &&
            new VirtualAction(sit,bottom,2.5).Step(.1,true,true,true).Y == 173,
            "sitting baseline uses actual image and scale, normal wake has no extra offset");
        Check(new VirtualAction(sit,bottom with { Y = 184 }).Step(.1,false).Mode == TravelMode.Land,
            "seat already at the floor lands without bouncing");
        var icon = scenes["icon"];
        string[] poses = icon.Skip(2).Take(8).Select(s => s.At(0)).Select(p => Motion.All[p.Pose].Action(p.Frame)).ToArray();
        Check(poses.SequenceEqual(new[] {"A04.0","A12.0","A12.1","A12.0","A12.1","A04.0","A00.0","A06.0"}) &&
            icon.Skip(2).Take(8).Select(s => s.Ms).SequenceEqual(new[] {50,135,180,135,180,80,145,790}) && icon[9].Height == 95,
            "virtual folder tap pair, stand and jump timings");
        Check(!VirtualAction.CanStart(null) && !VirtualAction.CanStart(Rect.Empty) &&
            !VirtualAction.CanStart(new Rect(2,2,0,10)) && VirtualAction.CanStart(new Rect(373,320,43,35)) &&
            icon.Where(s => s.State is "prone" or "poke").All(s => new VirtualAction(s,bottom).Step(.02,false).Mode == TravelMode.Walking),
            "unsupported object skipped, interrupted folder sequence stays grounded");
    }
    private static void CheckFlight()
    {
        Ground bottom = new(0,-140,1040,320,1), start = new(1,30,270,208,1), goal = new(2,465,710,164,1);
        var t = new Transit();
        TransitPoint Tick(Ground moving, double dt, bool alive = true, bool interrupt = false) =>
            t.Update(moving, bottom, 1, dt, alive, interrupt, 0);
        t.Reset(start,267);
        Check(Tick(goal,.02).Mode == TravelMode.Prepare && Tick(goal,.12).Mode == TravelMode.Prepare &&
            Tick(start,.01).Mode == TravelMode.Land && t.Point.X == 267 && t.Point.Y == 208,
            "destination vanishes before takeoff, keep valid launch support");
        t.Reset(start,267);
        Tick(goal,0);
        Tick(goal,.165);
        const double quarter=.68265/4;
        var p = Tick(goal,quarter,false);
        Check(p.Mode == TravelMode.Jump && CloseTo(p.X,316.5) && CloseTo(p.Y,197-.75*69.901653375),
            "airborne loss of source alone leaves destination valid");
        var unchanged = Tick(goal,3,false);
        Check(p == unchanged,"jump does not warp after a long blocked dispatcher");
        for (int i=0;i<3;i++) p = Tick(goal,quarter,false);
        Check(p.Mode == TravelMode.Land && p.Ground.Id == 2 && p.X == 465 && p.Y == 164 &&
            Tick(goal,.17).Mode == TravelMode.Walking,"683ms jump reaches live target, 170ms settle");
        foreach (var change in new[] {bottom, goal with {Left=620,Right=800}, goal with {Id=3,Left=750,Right=830}})
        {
            t.Reset(start,267);
            Tick(goal,0);
            Tick(goal,.165);
            var before = Tick(goal,.12);
            var a = Tick(change,.01);
            var b = Tick(change,.008);
            Check(a.Mode == TravelMode.Falling && CloseTo(a.X,before.X) && CloseTo(a.Y,before.Y) &&
                b.X > a.X && b.Y < a.Y && CloseTo(b.X,267+198*128d/682.65) &&
                CloseTo(b.Y,MotionV4.Arc(208,164,69.901653375,128d/682.65)), "lost or moving destination conserves motion");
        }
        t.Reset(start,230);
        t.RecordDrawing(229.5,230);
        p = Tick(bottom,.01,false);
        Check(p.X == 229.5 && p.Y == 230 && p.Mode == TravelMode.Falling, "rendered 2x seated contact starts drop");
        t.Reset(start,208);
        t.RecordDrawing(208,208);
        var lower = start with {Id=4,Y=263};
        p = Tick(lower,.01,false);
        for (int i=0;i<40 && p.Flying;i++) p=Tick(lower,.02);
        Check(p.Mode == TravelMode.Land && p.Y == 263 && p.Ground.Id == 4,"fall stops on an available lower surface");
        t.Reset(start,208);
        Tick(lower,.01,false);
        p=Tick(lower,.10);
        var lost = Tick(bottom,.01,false);
        Check(CloseTo(p.Y,lost.Y) && Tick(bottom,.01).Y > p.Y, "intermediate surface can disappear during descent");
        t.Reset(start,208);
        Tick(bottom,.01,false);
        var inAir = Tick(bottom,.1);
        p=Tick(lower,.01,false);
        Check(CloseTo(p.Y,inAir.Y) && p.Ground==lower && Tick(lower,.01).Y>p.Y,
            "a new ledge below the feet can catch a fall without resetting its velocity");
        var screen = new Rect(0,0,1180,820);
        var probe=new MotionSource { Value=new(new DesktopArea(screen,1,21,new Rect(10,215,900,200)),0) };
        var replacement=new Scene(probe);
        replacement.Update(0);
        probe.Value=new(new DesktopArea(screen,1,22,new Rect(10,350,900,240)),0);
        replacement.Update(.17);
        Check(replacement.Area?.Target==22,"lost old foreground immediately exposes valid underlying window");
        t.Reset(start,208);
        Tick(goal,.02);
        Check(Tick(goal,.02,true,true).Mode == TravelMode.Land,"rest or drag cancels preparation");
        t.Reset(start,208);
        Tick(goal,0);
        Tick(goal,.22);
        Check(Tick(goal,.02,true,true).Mode == TravelMode.Falling, "interrupted airborne actor cannot snap to the ground");
        t.Reset(start,206);
        bool valid = true;
        for (int i=0;i<900;i++)
        {
            p=Tick(i%4==0 ? start : i%4==1 ? bottom : i%4==2 ? lower : goal,.024,i%7!=0,i%11==0);
            valid &= double.IsFinite(p.X) && double.IsFinite(p.Y) && p.Y <= 320 && bottom.Supports(p.X);
        }
        for(int i=0;i<90;i++) p=Tick(bottom,.025,false);
        Check(valid && p.Mode == TravelMode.Walking && p.Y == 320, "900 rapid invalidations settle without a stuck transition");
    }

    private sealed class MotionSource : IEnvironmentSource, ILedgeProbe
    {
        public Reading Value;
        public bool Available(nint id) => Value.Area?.Target == id;
        public Reading Read() => Value;
    }

    private static void CheckSharedClock()
    {
        var clock = new DrawClock();
        void A(double t) { }
        void B(double t) { }
        clock.Add(A);
        clock.Add(B);
        clock.Throttle(true);
        clock.Remove(A);
        Check(clock.Running, "one clock survives removing the first overlay");
        clock.Throttle(false);
        clock.Remove(B);
        Check(!clock.Running, "shared rendering stops on last removal");
        var path = new Corridor(new Platform(0,new Rect(0,0,1200,700),700),0,1200,70,1);
        var menu = new ScreenBlock(true,new Rect(230,300,430,400));
        var narrow = menu.AvoidAtStart(path);
        Check(narrow.Left > 660 && narrow.Right == 1200 && !menu.Covers(new Rect(700,560,120,120)) &&
            menu.Covers(new Rect(550,605,200,100)), "reserve safe side at launch, suppress overlaps on popup");
        var unknown = new ScreenBlock(true,null);
        Check(unknown.Covers(new Rect(0,0,1,1)) && unknown.AvoidAtStart(path)==path && !default(ScreenBlock).Covers(path.Platform.Work),
            "unknown popup bounds cause suppression only, never a guessed ledge");
    }

    private static async Task CheckWalkingAdapter()
    {
        using var group = new PetGroup(_ => new Feed(),(f,i) => new Surface(f,i));
        group.Configure(PetSpec.Samples(true),false,true);
        await Until(()=>group.Pets.All(p=>p.Walking && !p.Loading));
        group.SetSocial(Temper.Lively,Temper.Calm,Bond.Friend,120,120);
        var a=group.Pets[0].Actor;
        var b=group.Pets[1].Actor;
        var work = new Rect(-2600,-100,2600,1450);
        var area = new DesktopArea(work,1.25,71,new Rect(-2420,490,2200,650));
        var src = new MotionSource { Value = new(area,0) };
        var scene = new Scene(src);
        var bounds = new Rect(127,140,46,61);
        var da = new WalkMotion(bounds,0);
        var db = new WalkMotion(bounds,1);
        double now=2;
        WalkStep ordinary = new(new Pose(0,true,0),null);
        WalkResult A(double dt, bool idle=false, bool back=false, WalkStep? pose=null, bool image=true)
        {
            now+=dt;
            scene.Update(now);
            var r=da.Advance(scene,scene.Area!.Value,a,pose??ordinary,idle,back,dt,now);
            da.RecordDrawing(r.Foot.X,MotionV4.Pixel(r.RenderY(work.Top,image))+r.Path.AnchorY);
            return r;
        }
        WalkResult B(double dt) => db.Advance(scene,scene.Area!.Value,b,ordinary,false,false,dt,now);
        var r=A(0);
        B(0);
        // Calm starts between .27 and .63 seconds. Compare the next full
        // stride only after both actors have completed their departure delays.
        for(int i=0;i<7 && b.Walked==0;i++) { r=A(.1); B(.1); }
        Check(a.Walked>b.Walked && b.Walked>0 && r.Foot.X<0 && r.Foot.Y==490, "different departures on a negative-origin monitor");
        double d=a.Walked, e=b.Walked;
        r=A(.1);
        B(.1);
        Check(CloseTo(a.Walked-d,9) && CloseTo(b.Walked-e,9) && CloseTo(r.Path.Scale,2.5),
            "both lanes travel 90 source units per second at 120% regardless of personality");
        double x=a.X;
        d=a.Walked;
        group.SetSocial(Temper.Calm,Temper.Lively,Bond.Rival,75,125);
        var same=A(0);
        Check(same.Action.Pose.Index==r.Action.Pose.Index && a.X==x && a.Walked==d && A(5).Foot.X==x,
            "live rate change and prolonged suspension leave the same foot and position");
        A(.08);
        Check(CloseTo(a.Walked-d,4.5),"next delta alone uses the new rate");
        x=a.X;
        d=a.Walked;
        e=b.Walked;
        area=area with { Frame=new Rect(-2400,505,2180,600) };
        src.Value=new(area,0);
        r=A(.2);
        B(.2);
        Check(r.Foot.Mode==TravelMode.Riding && CloseTo(a.X,x+20) && r.Foot.Y==505 && a.Walked==d && b.Walked==e,
            "support motion only carries the body, with no stride charge");
        A(.2);
        B(.2);
        group.Space.SetMove(true,now);
        d=a.Walked;
        Check(group.Space.Grab(a,a.X,now),"stationary supported actor can be moved explicitly");
        group.Space.Move(a,a.X-70);
        A(.03);
        group.Space.Drop(a,a.X,now);
        Check(a.Walked==d,"drag translation never counts as a stride");
        var pet=group.Pets[0];
        pet.SetRest(true);
        await Until(()=>!pet.Loading);
        var seated=new WalkStep(ordinary.Pose,pet.Rest.Seat.Frame,true);
        var seat=A(.05,true,false,seated);
        Check(seat.Sitting && seat.Offset==27.5 && seat.RenderY(work.Top)-seat.RenderY(work.Top,false)==27.5,
            "seat-only offset follows physical scale and is removed if fallback image is shown");
        e=b.Walked;
        A(.1,true,false,seated);
        B(.1);
        Check(a.Walked==d && b.Walked>e,"isolated resting pet does not stop a walking peer");
        var wake=A(.02,false,true,new WalkStep(ordinary.Pose,null,false,true));
        Check(wake.Offset==0 && a.Walked==d,"normal return from idle clears correction without a positional step");
        r=A(.02,true,false,seated);
        double last = MotionV4.Pixel(r.RenderY(work.Top))+r.Path.AnchorY;
        src.Value=new(area.Floor,60001);
        var drop=A(.2,true,false,seated);
        Check(drop.Foot.Mode==TravelMode.Falling && drop.Foot.Y==last && drop.Offset==0 &&
            drop.Foot.X==r.Foot.X && a.Walked==d,"closed seated ledge uses previous rounded painted baseline only once");
        pet.SetRest(false);
        for(int i=0;i<55;i++) r=A(.03,false,i==0);
        Check(r.Foot.Mode==TravelMode.Walking && r.Foot.Y==work.Bottom && a.Walked>d,
            "wake mid-drop and resume after taskbar touchdown");
        src.Value=new(new DesktopArea(new Rect(0,0,2600,1550),2),0);
        d=a.Walked;
        r=A(.2);
        Check(r.Foot.X>0 && r.Foot.Y==1550 && a.Walked==d && r.Foot.Ground.Supports(r.Foot.X),
            "different monitor origin and DPI preserve a valid support without fictitious steps");
    }

    private static async Task CheckFlightStorage()
    {
        var feed = new Feed();
        using var group = new PetGroup(_=>feed,(f,i)=>new Surface(f,i));
        group.Configure(PetSpec.Samples(false),false,true);
        var p=group.Current;
        await Until(()=>p.Walking && !p.Loading);
        var slot=p.Library.Groups[6][0];
        Check(slot.Pending && feed.Calls.Count==7,"no eager flight request");
        for(int i=0;i<30;i++)
        {
            p.SetAirborne(true);
            await Until(()=>!p.Loading);
            _=slot.Frame!.Image;
            p.SetAirborne(false);
        }
        Check(feed.Calls.Count==8 && p.Library.Loaded==8 && slot.Frame!.Resident==null && slot.Frame.StoredBytes>0,
            "30 jumps reuse a single packed viewer frame and evict its decoded image");
        group.SetViewer(true);
        await Until(()=>!p.Loading);
        Check(feed.Calls.Count==113 && p.Library.Loaded==113,"A06 flight and gallery never request a duplicate");
        group.SetViewer(false);
        var scene=new Scene(new MotionSource());
        for(int i=0;i<12;i++)
        {
            var walk=new WalkWindow(p.Library.ForWalk(),0,scene);
            walk.Bind(p.Actor);
            walk.Bind(p.Rest,p.SetRest);
            walk.BindFlight(slot,p.SetAirborne);
            walk.BindSession(p);
            walk.Close();
            if (!walk.Released || scene.Clock.Running) throw new Exception("closed overlay retained flight callback");
        }
        Check(true,"twelve unattached overlays release callbacks, actor and clock");
        var slow=new Feed();
        var fast=new Feed();
        using var group2=new PetGroup(s=>s.Violet?fast:slow,(f,i)=>new Surface(f,i));
        group2.Configure(PetSpec.Samples(true),false,true);
        await Until(()=>group2.Pets.All(pet=>pet.Walking && !pet.Loading));
        var wait=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        slow.Handler=(_,_)=>wait.Task;
        var old=group2.Pets[0];
        var late=old.Library.Groups[6][0];
        old.SetAirborne(true);
        group2.Pets[1].SetAirborne(true);
        await Until(()=>slow.Calls.Count==8 && group2.Pets[1].Library.Loaded==8);
        group2.Configure([new PetSpec(null,true)],false,true);
        wait.SetResult(Sample.Make(late));
        await Task.Delay(20);
        Check(slow.Token.IsCancellationRequested && slow.Disposed && late.Frame==null && group2.Current.Walking &&
            group2.Current.Actor.Ready==false && !group2.Current.Loading, "late flight result discarded after removal, peer unaffected");
    }
}
