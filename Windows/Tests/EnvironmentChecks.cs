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
    private sealed class EnvironmentStub : IEnvironmentSource
    {
        public int Calls;
        public Reading Value;
        public Reading Read() { Calls++; return Value; }
    }

    private static async Task CheckEnvironment()
    {
        int start = passed;
        CheckGeometry();
        CheckReadings();
        await CheckRest();
        await CheckMissing();
        await CheckExpressions();
        await CheckRelease();
        await CheckLateIdle();
        Console.WriteLine($"SCENE {passed - start} checks");
    }

    private static void CheckGeometry()
    {
        var bounds = new Rect(105, 105, 90, 95);
        bool Fits(DesktopArea d)
        {
            var r = WalkTrack.Place(d, bounds, 0, out bool on);
            var l = WalkTrack.Place(d, bounds, 1, out bool leftOn);
            if (r.Top + r.AnchorY != (on ? d.Frame.Top : d.Work.Bottom) ||
                l.Top + l.AnchorY != r.Top + r.AnchorY || l.Top < d.Work.Top ||
                l.Left < d.Work.Left || r.Left + r.Distance + r.Width > d.Work.Right ||
                r.Left < l.Left + l.Distance + l.Width || leftOn != on ||
                on && (r.Left + r.Distance + r.Width > d.Frame.Right || l.Left < d.Frame.Left))
                throw new Exception("invalid foot, edge or lane");
            return on;
        }
        var area = new DesktopArea(new Rect(-1920, -240, 1820, 1040), 1.5, 123, new Rect(-1820, 190, 1450, 540));
        Check(Fits(area), "negative monitor origin and 150 percent DPI, two separated paths on visible top");
        Check(Fits(area with { Frame = new Rect(-2240, 295, 1560, 430) }), "partially offscreen top clipped to work area");
        Check(!Fits(area with { Frame = new Rect(-760, -60, 600, 500) }), "low headroom returns to taskbar");
        Check(!Fits(area with { Frame = new Rect(-760, 300, 290, 500) }), "narrow window returns to taskbar");
        Check(!Fits(area with { Frame = new Rect(5, 190, 1200, 500) }), "off-monitor window returns to taskbar");
        Check(!Fits(area.Floor with { Work = new Rect(75, 80, 1150, 630), Dpi = 1.25 }), "left and top reserved work margins");
        Check(!Fits(area.Floor with { Work = new Rect(1920, -1240, 2560, 1320), Dpi = 2 }), "secondary monitor 200 percent taskbar baseline");
        var before = WalkTrack.Place(area, bounds, 0, out _);
        var after = WalkTrack.Place(area with { Frame = new Rect(-1790, 250, 1230, 450) }, bounds, 0, out _);
        Check(after.Left != before.Left && after.Top - before.Top == 60, "move and resize follow native pixel delta");
        const int caption = 0x00C00000;
        static bool Accept(int style = caption, int ext = 0, bool own = false, bool owned = false,
            bool shell = false, bool visible = true, bool minimized = false, bool maximized = false, bool cloaked = false) =>
            WindowsSource.Eligible(style, ext, own, owned, shell, visible, minimized, maximized, cloaked);
        Check(Accept() && !Accept(own:true) && !Accept(owned:true) && !Accept(shell:true) &&
            !Accept(ext:0x80) && !Accept(ext:0x08000000) && !Accept(ext:1) && !Accept(style:0),
            "exclude own, owned settings, shell, tray, non-activating and frameless surfaces");
        Check(!Accept(visible:false) && !Accept(minimized:true) && !Accept(maximized:true) && !Accept(cloaked:true),
            "exclude hidden, minimized, maximized and cloaked windows");
    }

    private static void CheckReadings()
    {
        var a = new DesktopArea(new Rect(0, 0, 1920, 1030), 1, 24, new Rect(0, 400, 1500, 400));
        var b = a with { Target = 31 };
        var source = new EnvironmentStub();
        var scene = new Scene(source);
        void At(double t, DesktopArea? area, uint? ms)
        {
            source.Value = new(area, ms);
            scene.Update(t);
        }
        At(0, a, 59_999);
        At(.02, b, 61_000);
        Check(!scene.Resting && source.Calls == 1 && scene.Area == a, "two readers share one geometry poll before 60s");
        At(.2, null, 60_000);
        Check(scene.Resting && scene.Area == a, "exact idle boundary with transient focus loss");
        At(.4, b, null);
        Check(scene.Resting && scene.Area == a, "short source failure preserves scene");
        At(.6, a, 0);
        Check(!scene.Resting && scene.Area == a, "new input and transient window switch");
        At(.8, b, 80_000);
        At(1.2, b, 80_400);
        Check(scene.Area == b && scene.Resting, "stable new foreground selected");
        b = b with { Frame = new Rect(100, 410, 1380, 450) };
        At(1.4, b, 80_600);
        Check(scene.Area == b, "active window changes applied without another debounce");
        At(1.6, null, null);
        At(2.6, null, null);
        Check(scene.Area == b.Floor, "persistent focus failure falls back to same monitor");
        At(3.2, b.Floor with { Work = new Rect(0, 0, 1800, 980) }, null);
        Check(!scene.Resting && scene.Area?.Work.Bottom == 980, "input read failure recovers to walk and changed work area");
        Check(WindowsSource.Age(40, uint.MaxValue - 59_959) == 60_000 && WindowsSource.Age(40, 41) == null,
            "tick rollover and a future timestamp");
    }

    private static async Task CheckRest()
    {
        var windows = new List<Surface>();
        using var group = new PetGroup(windows: (frames, lane) =>
        {
            var surface = new Surface(frames, lane);
            windows.Add(surface);
            return surface;
        });
        group.Configure(PetSpec.Samples(true), false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        int[] initial = [0,1,2,3,4,5,6,7,8,9,10,11,13,24,35];
        Check(group.Pets.All(p => p.Library.Loaded == 37 && initial.All(i => p.Library.Groups[i].All(s => s.Frame != null)) &&
            p.Rest.Expressions.All(s => s.Frame?.Walkable == true)), "offline samples prepare local poses and idle expressions");
        var ready = group.Pets.SelectMany(p => p.Rest.Expressions).Select(s => s.Frame).ToArray();
        foreach (var surface in windows) surface.Idle!(true);
        await Until(() => group.Pets.All(p => !p.Loading));
        var first = group.Current;
        var other = group.Pets[1];
        var set = first.Rest;
        Check(group.Pets.All(p => p.Library.Loaded == 37 && p.Rest.Sitting != null) &&
            group.Pets.SelectMany(p => p.Rest.Expressions).Select(s => s.Frame).SequenceEqual(ready),
            "both samples reuse their prepared seat and four expressions on idle");
        Check(set.Seat.Code == "A07.0" && set.Seat == first.Library.Groups[7][0] &&
            first.Library.Groups[0].Select(s => s.Code).SequenceEqual(new[] {"A00.0","A00.1","A00.2"}) &&
            set.Expressions.Select(s => (s.Code,s.Emotion)).SequenceEqual(new[] {
                ("A07.0","E06.0"),("A07.0","E06.1"),("A07.0","E06.2"),("A00.0","E02.0") }),
            "sit, three blink steps and single smile match supplied motion table");
        Check(group.Pets.All(p => p.Library.WalkSlots.Append(p.Rest.Seat).Concat(p.Rest.Expressions)
            .All(s => s.Frame!.Bounds.Y + s.Frame.Bounds.Height == 200)),
            "all planted sample feet including seated and expressive frames end at pixel 200");
        foreach(var pet in group.Pets)
        {
            var slot=pet.Rest.SeatedSlot(Greeting.Smile)!;
            if(slot.Pending)pet.Rest.Store(slot,Sample.Make(slot));
        }
        var a = new WalkCycle(0,new Random(7));
        var b = new WalkCycle(1,new Random(17));
        var normal = a.Advance(3.15, false, null);
        Check(normal.Pose == Pose.At(3.15) && !a.Resting, "ordinary 1.2 second pause retains existing walk rhythm");
        var extras = new HashSet<Frame>();
        bool distinct = false, anchored = true;
        for (int i = 0; i < 690; i++)
        {
            var sa = a.Advance(.06, true, set);
            var sb = b.Advance(.06, true, other.Rest);
            if (sa.Extra != null) { extras.Add(sa.Extra); _ = sa.Extra.Image; }
            distinct |= (sa.Extra == null) != (sb.Extra == null);
            anchored &= sa.Pose.Progress == normal.Pose.Progress && sa.Pose.Right == normal.Pose.Right;
        }
        Check(anchored && distinct && extras.Count==5 && extras.Contains(set.SeatedSlot(Greeting.Smile)!.Frame!) &&
            !extras.Contains(set.Expressions[3].Frame!), "seated faces vary independently with stationary feet");
        var waking = a.Advance(.06, false, set);
        for (int i = 0; i < 12; i++) a.Advance(.06, false, set);
        Check(waking.Pose.Progress == normal.Pose.Progress && waking.Extra == null &&
            a.Advance(.06, false, set).Pose.Progress != normal.Pose.Progress, "resume smoothly at saved position");
        foreach (var surface in windows) surface.Idle!(false);
        Check(extras.All(f => f.Resident == null), "return to walk drops decoded optional images");
        first.SetWalk(false);
        Check(windows.Single(s => s.Lane == first.Lane).Idle == null && other.Walking, "detach rest callbacks on individual stop");
    }

    private static async Task CheckMissing()
    {
        var feed = new Feed();
        var gate = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.Handler = (s, _) => s.Code == "A07.0" && s.Emotion == "E00" ? gate.Task :
            s.Emotion == "E06.1" ? Task.FromException<Frame>(new LoadError("missing")) : Task.FromResult(Sample.Make(s));
        using var group = new PetGroup(s => s.Name == "A" ? feed : new Feed(), (f, i) => new Surface(f, i));
        group.Configure([Demo("A"), Demo("B")], false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        var a = group.Current;
        var b = group.Pets[1];
        a.SetRest(true);
        b.SetRest(true);
        await Until(() => !b.Loading && feed.Calls.Count == 8);
        var cycle = new WalkCycle(0);
        var fallback = cycle.Advance(.55, true, a.Rest);
        Check(fallback.Extra == null && fallback.Pose.Index < 3 && a.Walking && b.Walking, "late sit does not block either walk");
        gate.SetResult(Sample.Make(a.Rest.Seat));
        await Until(() => !a.Loading);
        var sample = cycle.Advance(3.1, true, a.Rest);
        Check(sample.Extra == a.Rest.Seat.Frame && a.Rest.Expressions[1].Error != null && a.Failure == null,
            "incomplete blink falls back to seated base");
        a.SetRest(false);
        a.SetRest(true);
        Check(feed.Calls.Count == 11 && a.Rest.Expressions[2].Pending && !a.Loading, "no repeat storm for a missing idle expression");
        a.SetRest(false);
        group.SetViewer(true);
        await Until(() => !a.Loading);
        Check(a.Library.Loaded == 113 && feed.Calls.Count == 116, "rest and full viewer share the same sit download");
        var old = a.Rest;
        group.Configure([Demo("C"), Demo("B")], false, true);
        Check(!old.Active && old.Expressions.All(s => s.Frame == null) && old.Seat.Frame == null &&
            b.Rest.Active && b.Walking, "replacement releases former idle library only");
    }

    private static async Task CheckExpressions()
    {
        var history = new List<string>();
        var lib = new Library();
        var rest = new RestFrames(lib);
        var all = rest.Expressions.Append(rest.Seat).ToDictionary(s => $"?action={s.Code}&emotion={s.Emotion}");
        var api = new Nexon(new Stub(req =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/basic"))
                return Json("""{"character_name":"A","world_name":"구름","character_image":"https://open.api.nexon.com/static/maplestory/character/look/example"}""");
            if (req.Headers.Contains("x-nxopen-api-key")) throw new Exception("unexpected header");
            history.Add(uri.Query);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encode(Sample.Make(all[uri.Query]).Image)) };
        }));
        using var source = new CharacterFeed(Demo("A").Character!, api);
        foreach (var slot in all.Values) rest.Store(slot, await source.Read(slot, default));
        Check(history.Count == 5 && history.Distinct().Count() == 5 && all.Values.All(s => s.Frame!.Walkable),
            "fake HTTP returns five distinct keyless requests and valid decoded frames");
        var limited = new Feed();
        limited.Handler = (slot, _) => slot.Motion.Id == 7 ? Task.FromException<Frame>(new LoadError("limit", Problem.Limit)) :
            Task.FromResult(Sample.Make(slot));
        using var group = new PetGroup(_ => limited, (f, i) => new Surface(f, i));
        group.Configure([Demo("A")], false, true);
        await Until(() => !group.Current.Loading);
        group.Current.SetRest(true);
        await Until(() => !group.Current.Loading);
        Check(limited.Calls.Count == 8 && group.Current.Walking && group.Current.Failure == null &&
            group.Current.Rest.Blocked, "optional rate limit suspends extras and keeps walk alive");
    }

    private static async Task CheckLateIdle()
    {
        var feed = new Feed();
        var pending = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.Handler = (s, _) => s.Emotion == "E06.0" ? pending.Task : Task.FromResult(Sample.Make(s));
        using var group = new PetGroup(s => s.Name == "A" ? feed : new Feed(), (f, i) => new Surface(f, i));
        group.Configure([Demo("A"), Demo("B")], false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        var old = group.Current;
        old.SetRest(true);
        await Until(() => feed.Calls.Count == 9);
        old.SetRest(false);
        Check(old.Walking && !old.Rest.Active && old.Rest.Next() == null, "new input ends pending rest immediately");
        group.Configure([Demo("C"), Demo("B")], false, true);
        pending.SetResult(Sample.Make(old.Rest.Expressions[0]));
        await Until(() => !group.Current.Loading);
        Check(feed.Token.IsCancellationRequested && old.Rest.Expressions.All(s => s.Frame == null) &&
            group.Pets.All(p => p.Walking), "late expression discarded after cancelled replacement");
        var set = group.Current.Rest;
        set.SetActive(true);
        var seat = Sample.Make(set.Seat);
        set.Store(set.Seat, seat);
        set.Store(set.Expressions[0], seat);
        Check(set.Expressions[0].Error != null && set.Next() == set.Expressions[3],
            "unchanged expression rejected and unused blink steps skipped");
    }

    private static async Task CheckRelease()
    {
        var feed = new Feed();
        using var group = new PetGroup(s => s.Character == null ? new Feed() : feed, (f, i) => new Surface(f, i));
        var gallery = new Gallery(group, (_, _) => new TrayProbe());
        Library library;
        try
        {
            gallery.Navigate(StudioPage.Motions);
            gallery.Configure([Demo("A")], false);
            await Until(() => !group.Current.Loading);
            group.Current.SetWalk(true);
            library = gallery.Library;
            var frames = library.Groups.SelectMany(g => g).Select(s => s.Frame!).ToArray();
            var buffer = new byte[360000];
            bool exact = true;
            foreach (var groupFrames in gallery.Library.Groups)
            {
                var motion = groupFrames[0].Motion;
                if (motion.IsSelectable) gallery.Select(motion.Id);
                foreach (var slot in groupFrames)
                {
                    var frame = slot.Frame!;
                    frame.Image.CopyPixels(buffer, 1200, 0);
                    exact &= Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(buffer)) == frame.Fingerprint;
                    // The viewer cannot select A10. Only this checksum probe decoded it.
                    if (!motion.IsSelectable) frame.ReleaseImage();
                }
            }
            Check(exact, "lossless reconstruction of all 113 original premultiplied pixel buffers");
            for (int i = 0; i < 8; i++)
            {
                gallery.ResumeViewer();
                gallery.Select(31);
                foreach (var slot in gallery.Library.Groups[31]) _ = slot.Frame!.Image;
                gallery.SuspendViewer();
            }
            Check(frames.Count(f => f.Resident != null) == 7 && feed.Calls.Count == 113 &&
                frames.Count(f => f.StoredBytes > 0) == 106, "eight viewer closures retain seven decoded images without refetches");
            Check(gallery.ReleasedViewer && !gallery.IsVisible && gallery.Walking && !group.Current.Loading && !feed.Disposed, "hidden viewer has no outstanding requests");
            gallery.SetAll(false);
        }
        finally { gallery.Close(); }
        Check(group.Pets.Count == 0 && library.Groups.SelectMany(g => g).All(s => s.Frame == null) && feed.Disposed,
            "closing releases slot references and feed");
    }
}
