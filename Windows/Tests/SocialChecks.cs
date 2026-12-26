using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckSocial()
    {
        int start = passed;
        CheckDistanceStorage();
        CheckPassing();
        CheckDistantWalk();
        CheckEncounters();
        CheckGreetingCooldown();
        CheckProfiles();
        await CheckPatrol();
        await CheckArrivalTimes();
        await CheckDrop();
        await CheckSocialFeeds();
        await CheckRepeatedChanges();
        Console.WriteLine($"SOCIAL {passed - start} checks");
    }

    private static void CheckProfiles()
    {
        var folder = Directory.CreateTempSubdirectory("pair-test-");
        var path = Path.Combine(folder.FullName, "preferences.json");
        try
        {
            var prefs = new Preferences(path);
            string a = prefs.Identity(Demo("fixture-person-A"));
            string b = prefs.Identity(Demo("fixture-person-B"));
            string c = prefs.Identity(Demo("fixture-person-C"));
            string sample = prefs.Identity(new PetSpec(null));
            Check(a != b && a != sample && sample != prefs.Identity(new PetSpec(null, true)) &&
                sample != prefs.Identity(Demo("demo/mint")), "separate live and sample namespaces");
            Check(a == prefs.Identity(new PetSpec(new Selection("changed-name","another-key","changed-world","fixture-person-A"))),
                "opaque lookup survives rename or new API key");
            var initial = prefs.Relation(a,b);
            prefs.Save();
            var loaded = new Preferences(path);
            Check(loaded.Relation(b,a) == initial && loaded.Saved, "unset pair randomly assigned once and restored in reverse order");
            using var group = new PetGroup(_ => new Feed(), (f,i) => new Surface(f,i), loaded);
            group.Configure([Demo("fixture-person-A"), Demo("fixture-person-B")], false, false);
            var ui = new SocialDialog(group);
            try
            {
                var content = (FrameworkElement)ui.Content;
                content.Measure(new Size(466, 480));
                content.Arrange(new Rect(0,0,466,480));
                content.UpdateLayout();
                Check(ui.FirstName.Text == "fixture-person-A" && ui.SecondName.Text == "fixture-person-B" &&
                    ui.First.ActualWidth > 80 && ui.Second.ActualWidth > 80 && !ui.IsVisible &&
                    PresentationSource.FromVisual(content) == null, "two labeled trait editors laid out without a visible window");
                ui.First.SelectedIndex = 0;
                ui.Second.SelectedIndex = 1;
                ui.Relation.SelectedIndex = 0;
                Check(ui.DistanceChoice.Items.Count==3 && ui.DistanceChoice.SelectedIndex==1 &&
                    ui.DistanceChoice.ActualWidth>160, "three usable choices default to normal");
                ui.DistanceChoice.SelectedIndex = 2;
                ui.SaveChoices();
                Check(ui.Relation.SelectedItem?.ToString() == "친함" && group.Pets[0].Actor.Trait == Temper.Lively &&
                    group.Pets[1].Actor.Trait == Temper.Calm && group.Space.Relationship == Bond.Friend, "apply explicit traits and selected relationship");
            }
            finally { ui.Close(); }
            group.Configure([Demo("fixture-person-C"), Demo("fixture-person-A")], false, false);
            group.SetSocial(Temper.Steady, Temper.Lively, Bond.Rival);
            var restored = new Preferences(path);
            Check(group.Space.Range==NoticeRange.Normal && restored.Distance(b,a)==NoticeRange.Wide &&
                restored.Distance(a,c)==NoticeRange.Normal, "range belongs to an unordered pair, not a pet");
            Check(restored.Relation(b,a) == Bond.Friend && restored.Relation(a,c) == Bond.Rival &&
                restored.Personality(b) == Temper.Calm && restored.Personality(c) == Temper.Steady && restored.Saved,
                "independent AB and AC settings persist across restarts");
            group.Configure([Demo("fixture-person-B"), Demo("fixture-person-A")], false, false);
            Check(group.Space.Relationship == Bond.Friend && group.Pets[0].Actor.Trait == Temper.Calm && group.Space.Range==NoticeRange.Wide,
                "reordered active pair keeps relationship and respective personalities");
            var text = File.ReadAllText(path);
            Check(!new[] {"fixture-person", "fixture-only", "changed-name", "another-key", "구름", "http", "character_image"}
                .Any(text.Contains) && text.Contains(a) && !text.Contains("E09.0"), "storage has no keys, names, plaintext IDs or image responses");
            group.Configure([Demo("fixture-person-B")], false, false);
            var solo = new SocialDialog(group);
            try
            {
                solo.First.SelectedIndex = 2;
                solo.SaveChoices();
                Check(new Preferences(path).Distance(a,b)==NoticeRange.Wide, "solo edit leaves distance alone");
                Check(solo.Pair.Visibility == Visibility.Collapsed && group.Current.Actor.Trait == Temper.Steady,
                    "solo trait editor does not change pair settings");
            }
            finally { solo.Close(); }
            File.WriteAllText(path, "{broken");
            var invalid = new Preferences(path);
            invalid.Personality(a);
            invalid.Save();
            Check(!invalid.Saved && File.ReadAllText(path) == "{broken", "corrupt preferences fallback preserves original file");
        }
        finally { File.Delete(path); folder.Delete(); }
    }

    // Same path fitting, gait, collision, gesture and time steps as WalkWindow.
    private sealed class Patrol
    {
        private readonly PetGroup group;
        private readonly WalkCycle[] cycles = [new(0), new(1)];
        private readonly Rect[] bounds;
        public double Time;
        public readonly Performance[] Poses = new Performance[2];
        public readonly DesktopArea[] Areas;
        public bool Idle;
        public Patrol(PetGroup group, bool ledge = false)
        {
            this.group = group;
            var area = new DesktopArea(new Rect(-1920, -100, 1920, 1020), 1.25, ledge ? 87 : 0,
                new Rect(-1700, 300, 1400, 550));
            Areas = [area, area];
            bounds = group.Pets.Select(p => Frame.Union(p.Library.ForWalk())).ToArray();
        }

        public void Tick(bool firstOnly = false)
        {
            const double dt = .04;
            Time += dt;
            for (int i = 0; i < (firstOnly ? 1 : 2); i++)
            {
                var p = group.Pets[i];
                var actor = p.Actor;
                var step = cycles[i].Advance(dt, Idle, p.Rest);
                var path = WalkTrack.Place(Areas[i], bounds[i], p.Lane, out bool edge);
                var route = Corridor.For(Areas[i], path, edge);
                Poses[i] = actor.Advance(route, path, step, Idle, dt, Time);
                if (Poses[i].Extra is { } f) _ = f.Image;
            }
        }
        // Gesture, memory and feed tests need a known eligible encounter.
        // A time limit on autonomous reunions no longer makes sense.
        public void Meet()
        {
            if (!group.Pets[0].Actor.Ready) Tick();
            var a=group.Pets[0].Actor;
            var b=group.Pets[1].Actor;
            Time+=30.1;
            a.X=a.Route.Right-a.Route.Radius;
            b.X=b.Route.Left+b.Route.Radius;
            group.Space.Evaluate(a,Time);
            double half=MeetingSpace.Threshold(a,b)/2;
            a.X=a.Route.Center+half;
            b.X=a.Route.Center-half;
            a.Life.End();
            b.Life.End();
            group.Space.Evaluate(a,Time);
            if (!group.Space.Reacting) throw new Exception("controlled contact did not greet");
        }
        public void Finish()
        {
            for (int i = 0; i < 80 && group.Space.Reacting; i++) Tick();
            if (group.Space.Reacting) throw new Exception("interaction stalled");
        }
    }

    private static async Task CheckPatrol()
    {
        using var group = new PetGroup(s => new SampleFeed(s.Violet), (f,i) => new Surface(f,i), encounters:new GreetingRoll(0));
        group.Configure(PetSpec.Samples(true), false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        group.SetSocial(Temper.Lively, Temper.Calm, Bond.Friend);
        var a = group.Current.Actor;
        var b = group.Pets[1].Actor;
        var stage = new Patrol(group);
        stage.Tick();
        double first = a.X, second = b.X;
        for (int i = 0; i < 15; i++) stage.Tick();
        Check(Math.Abs(first - a.X) > Math.Abs(second - b.X) && Math.Abs(a.X - b.X) < Math.Abs(first-second),
            "temperament changes departure time without overriding selected speed");
        stage.Meet();
        Check(a.Reaction == Greeting.Cheer && b.Reaction == Greeting.Smile,
            "first friendly reaction on taskbar");
        await Until(() => group.Pets.All(p => !p.Loading));
        for (int i = 0; i < 13; i++) stage.Tick();
        Check(!stage.Poses[0].Pose.Right && stage.Poses[1].Pose.Right && stage.Poses[0].Rise > stage.Poses[1].Rise &&
            stage.Poses.All(p => p.Extra != null), "lively jump and calm smile face one another");
        stage.Finish();
        for (int i = 0; i < 100; i++) group.Space.Evaluate(a, stage.Time + i * .01);
        Check(group.Space.Count == 1 && !group.Space.Reacting, "one greeting while still in contact");
        for (int i = 0; i < 25; i++) stage.Tick();
        Check(Math.Abs(a.X - b.X) > MeetingSpace.Threshold(a,b) + 26 * a.Route.Dpi, "walkers separate after greeting");
        stage.Meet();
        Check(group.Space.Count == 2 && b.Reaction == Greeting.Wink, "fresh approach unlocks a varied greeting");
        stage.Idle = true;
        stage.Tick();
        Check(!group.Space.Reacting && a.Reaction == null && b.Reaction == null, "rest interrupts both reactions");
        stage.Idle = false;
        stage.Tick();
        Check(group.Space.Count == 2, "resume while touching cannot retrigger");
        await Until(() => group.Pets.All(p => !p.Loading));
        group.Configure([new PetSpec(null), Demo("fake-C")], false, false);
        Check(group.Current.Actor == a && !b.Ready && group.Space.Registered == 1 && group.Space.Count == 0,
            "replacement unregisters former walker and resets pair state");
    }

    private static async Task CheckArrivalTimes()
    {
        using var group = new PetGroup(s => new SampleFeed(s.Violet), (f,i) => new Surface(f,i));
        group.Configure(PetSpec.Samples(true), false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        int trials = 0, entries = 0, greetings = 0, rolls = 0;
        foreach (var first in Enum.GetValues<Temper>())
        foreach (var second in Enum.GetValues<Temper>())
        foreach (var ledge in new[] {false, true})
        foreach (var delayed in new[] {false, true})
        {
            var a = group.Pets[0];
            var b = group.Pets[1];
            a.SetWalk(false);
            b.SetWalk(false);
            group.SetSocial(first, second, Bond.Friend);
            a.SetWalk(true);
            var patrol = new Patrol(group, ledge);
            if (delayed)
                for (int i = 0; i < 78; i++) patrol.Tick(firstOnly:true);
            b.SetWalk(true);
            for(int i=0;i<3000;i++) patrol.Tick();
            await Until(() => group.Pets.All(p=>!p.Loading));
            if(a.Actor.Walked<1000 || b.Actor.Walked<1000 ||
                group.Space.Count>group.Space.Rolls || group.Space.Rolls>group.Space.Encounters)
                throw new Exception("two independent patrols must keep moving and decide once per entry");
            entries+=group.Space.Encounters;
            greetings+=group.Space.Count;
            rolls+=group.Space.Rolls;
            trials++;
        }
        Console.WriteLine($"ARRIVAL {trials} routes in 120s each, noticed={entries} eligible={rolls} greeted={greetings}");
        Check(trials==36 && entries>36 && greetings>0 && greetings<rolls,
            "all temperament pairs roam without a compulsory meeting deadline");
    }

    private static async Task CheckDrop()
    {
        using var group = new PetGroup(_ => new Feed(), (f,i) => new Surface(f,i), encounters:new GreetingRoll(0));
        group.Configure([Demo("A"), Demo("C")], false, true);
        group.SetSocial(Temper.Steady, Temper.Lively, Bond.Rival);
        await Until(() => group.Pets.All(p => !p.Loading));
        var stage = new Patrol(group, true);
        var space = group.Space;
        var a = group.Current.Actor;
        var c = group.Pets[1].Actor;
        stage.Meet();
        Check(a.Route.Platform.Window == 87 && a.Reaction == Greeting.Glare &&
            c.Reaction == Greeting.Glare, "rivals react to a close encounter on one window");
        await Until(() => group.Pets.All(p => !p.Loading));
        stage.Finish();
        int baseStyle = WalkWindow.PassThrough | WalkWindow.NoActivate | WalkWindow.ToolWindow;
        int interactive = WalkWindow.InputStyle(baseStyle, true);
        Check(!space.Grab(a, a.X, stage.Time) && (interactive & WalkWindow.PassThrough) == 0 &&
            (interactive & WalkWindow.NoActivate) != 0 && WalkWindow.InputStyle(interactive, false) == baseStyle,
            "drag opt-in preserves no-activate and restores pass-through");
        bool on = false;
        a.Interactive += Enabled;
        void Enabled(bool value) => on = value;
        stage.Time += 30.1; // Wait before grabbing. The drag itself expires after 20 s.
        space.SetMove(true, stage.Time);
        double pointer = a.X + 13;
        Check(on && space.Grab(a, pointer, stage.Time) && !space.Grab(c, c.X, stage.Time),
            "one active drag with anchored offset");
        space.Move(a, -100000);
        Check(a.X == a.Route.Left + a.Route.Radius && a.X < 0, "negative desktop drag clamped to visible span");
        space.Move(a, c.X + 13);
        double contact = c.X, peerWalk = c.Walked;
        stage.Tick();
        Check(space.Count == 1 && space.Dragging && a.X == contact && c.Walked > peerWalk,
            "no meeting during drag at contact, free companion continues walking");
        group.SetSocial(Temper.Calm, Temper.Lively, Bond.Shy);
        space.Drop(a, c.X + 13, stage.Time);
        Check(!on && !space.Moving && !space.Dragging && space.Count == 2 && a.Reaction == Greeting.Flustered &&
            CloseTo(a.X, c.X), "dropping on a companion starts one shy greeting without snapping apart");
        await Until(() => group.Pets.All(p => !p.Loading));
        double target = MeetingSpace.Threshold(a, c), gap = 0;
        bool stepped = false;
        for (int i = 0; i < 27; i++)
        {
            stage.Tick();
            double next = Math.Abs(a.X - c.X);
            if (next < gap - 1e-7 || next > target + 1e-7 || space.Count != 2)
                throw new Exception($"drop adjustment {i}: {gap} -> {next}, target {target}");
            stepped |= next > 0 && next < target - 1e-7;
            gap = next;
        }
        Check(stepped && CloseTo(gap, target), "the pair walks into greeting range without overshoot");
        // The last spacing step resets the greeting clock. The two walkers
        // then use independent reaction delays and speeds.
        bool TurnedAway()
        {
            double sign = Math.Sign(a.X - c.X);
            return stage.Poses[0].Pose.Right == (sign > 0) && stage.Poses[1].Pose.Right == (sign < 0) &&
                (stage.Poses[0].Center - a.X) * sign > 0 && (stage.Poses[1].Center - c.X) * sign < 0;
        }
        for (int i = 0; i < 20 && space.Reacting && !TurnedAway(); i++) stage.Tick();
        Check(space.Reacting && space.Count == 2 && CloseTo(Math.Abs(a.X - c.X), target) && TurnedAway(),
            "both shy partners look and step away during the same greeting");
        stage.Finish();
        space.SetMove(true, stage.Time);
        space.Grab(a, a.X, stage.Time);
        space.Drop(a, c.X, stage.Time);
        Check(space.Count == 2, "repeat drop without separation remains latched");
        space.SetMove(true, stage.Time);
        space.Evaluate(a, stage.Time + 20.1);
        Check(!on && !space.Moving, "mode timeout restores click-through without a drop");
        stage.Areas[1] = stage.Areas[1] with { Target = 91 };
        stage.Tick();
        space.SetMove(true, stage.Time);
        space.Grab(a, a.X, stage.Time);
        space.Move(a, a.Route.Right);
        space.Drop(a, c.X, stage.Time);
        Check(space.Count == 2 && !space.Reacting && a.Route.Platform != c.Route.Platform,
            "same coordinates on different window handles cannot greet");
        space.SetMove(true, stage.Time);
        space.Grab(a, a.X, stage.Time);
        stage.Idle = true;
        stage.Tick();
        Check(!space.Dragging && !on && !space.Moving, "idle cancels drag and resets mode");
        stage.Idle = false;
        stage.Tick();
        space.SetMove(true, stage.Time);
        space.Grab(a, a.X, stage.Time);
        group.Pets[1].SetWalk(false);
        Check(space.Registered == 1 && !on && !space.Moving && !space.Dragging && a.Ready,
            "other pet stopping during drag cancels mode without stopping survivor");
        a.Interactive -= Enabled;
    }

    private static async Task CheckSocialFeeds()
    {
        var lib = new Library();
        var rest = new RestFrames(lib);
        var gestures = new GreetingFrames(rest);
        var lookup = gestures.Slots.ToDictionary(s => $"?action={s.Code}&emotion={s.Emotion}");
        var history = new List<string>();
        using var client = new Nexon(new Stub(req =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/basic"))
                return Json("""{"character_name":"A","world_name":"구름","character_image":"https://open.api.nexon.com/static/maplestory/character/look/demo"}""");
            if (req.Headers.Contains("x-nxopen-api-key")) throw new Exception("unexpected key");
            history.Add(uri.Query);
            return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Encode(Sample.Make(lookup[uri.Query]).Image)) };
        }));
        await client.Connect(Demo("A").Character!, default);
        foreach (var s in gestures.Slots) gestures.Store(s, await client.Load(s, default));
        Check(gestures.Slots[0] == rest.Expressions[3] &&
            history.SequenceEqual(new[] {"?action=A00.0&emotion=E02.0","?action=A00.0&emotion=E01.0",
            "?action=A06.0&emotion=E09.0","?action=A00.0&emotion=E04.0","?action=A00.0&emotion=E05.0"}),
            "fake HTTP uses supplied five motion combinations without API headers");
        Check(gestures.Slots.Select(s => s.Frame?.Fingerprint).Distinct().Count() == 5 &&
            gestures.Slots.All(s => s.Frame is { Walkable:true, StoredBytes: > 0, Resident:null }),
            "five distinct valid sample gestures held losslessly");
        var gate = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        var delayed = new Feed();
        delayed.Handler = (s,_) => s.Emotion == "E09.0" ? gate.Task : Task.FromResult(Sample.Make(s));
        var faulty = new Feed();
        faulty.Handler = (s,_) => s.Emotion != "E00" ? Task.FromException<Frame>(new LoadError("missing")) : Task.FromResult(Sample.Make(s));
        using var group = new PetGroup(s => s.Name == "A" ? delayed : faulty, (f,i) => new Surface(f,i), encounters:new GreetingRoll(0));
        group.Configure([Demo("A"), Demo("B")], false, true);
        group.SetSocial(Temper.Lively, Temper.Calm, Bond.Friend);
        await Until(() => group.Pets.All(p => !p.Loading));
        var stage = new Patrol(group);
        stage.Meet();
        await Until(() => delayed.Calls.Count == 8 && !group.Pets[1].Loading);
        stage.Finish();
        for (int i = 0; i < 20; i++) stage.Tick();
        Check(group.Pets.All(p => p.Walking && p.Failure == null) && group.Current.Loading &&
            group.Pets[1].Greetings.Slots[0].Error != null && !group.Space.Reacting,
            "slow and missing expressions do not stall movement");
        var old = group.Current;
        group.Configure([Demo("C"), Demo("B")], false, true);
        gate.SetResult(Sample.Make(old.Greetings.Slots[2]));
        await Until(() => group.Pets.All(p => !p.Loading));
        Check(old.Greetings.Slots.All(s => s.Frame == null) && delayed.Token.IsCancellationRequested &&
            group.Pets[1].Walking, "late greeting cannot revive a replaced pet");
    }

    private static async Task CheckRepeatedChanges()
    {
        int opened = 0, closed = 0;
        var profiles = new Preferences();
        using var group = new PetGroup(_ => new Feed(), (f,i) =>
        {
            var surface = new Surface(f,i);
            opened++;
            surface.Closed += (_,_) => closed++;
            return surface;
        }, profiles);
        var gallery = new Gallery(group, (_, _) => new TrayProbe());
        try
        {
            gallery.Configure([Demo("A"), Demo("B")], false);
            await Until(() => group.Pets.All(p => !p.Loading));
            group.SetSocial(Temper.Calm, Temper.Lively, Bond.Rival);
            gallery.Navigate(StudioPage.Walk);
            Check(gallery.SettingsPage.FindName("Relation") == null && gallery.SettingsPage.MoveButton.IsEnabled &&
                gallery.PetCards.Children.Count == 2, "two visible card models with drag command and no relationship editor");
            gallery.SuspendViewer();
            bool released = true;
            var main = group.Current;
            for (int i = 0; i < 24; i++)
            {
                var previous = group.Pets[1];
                var testWindow = new WalkWindow(previous.Library.ForWalk(), previous.Lane, new Scene(new EnvironmentStub()));
                testWindow.Bind(previous.Actor);
                testWindow.Close();
                group.Configure([Demo("A"), Demo(i % 2 == 0 ? "C" : "B")], false, true);
                await Until(() => group.Pets.All(p => !p.Loading));
                released &= previous.Actor.Released && !previous.Loading && !previous.Walking &&
                    previous.Library.Loaded == 0 && previous.Greetings.Slots.All(s => s.Frame == null) &&
                    group.Space.Registered == 2 && group.Current == main && main.Walking && testWindow.Released;
            }
            Check(released && opened == 26 && closed == 24, "24 swaps keep two walkers, no stale callback, timer or bitmap references");
            gallery.SetAll(false);
            Check(opened == closed && group.Space.Registered == 0 && gallery.ReleasedViewer,
                "stop all releases all 26 surfaces and viewer references");
        }
        finally { gallery.Close(); }
    }
}
