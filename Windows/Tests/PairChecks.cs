using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // No HWND, notifications, input injection, network or screen capture.
    private sealed class Surface(Frame[] frames, int lane) : IWalkSurface, IRestSurface
    {
        public event EventHandler? Closed;
        public Action<bool>? Idle { get; private set; }
        public void Bind(RestFrames frames, Action<bool> callback) => Idle = callback;
        public bool Open { get; private set; }
        public int Lane => lane;
        public Frame[] Frames => frames;
        public int Starts { get; private set; }
        public void Show() { Starts++; Open = true; }
        public void Close() { Open = false; Idle = null; Closed?.Invoke(this, EventArgs.Empty); }
    }

    private sealed class Feed : IPetFeed
    {
        public int DelayMs => 0;
        public bool PrepareSeat {get;init;}
        public List<string> Calls { get; } = [];
        public bool Disposed { get; private set; }
        public CancellationToken Token { get; private set; }
        public Func<Slot, CancellationToken, Task<Frame>>? Handler;
        public async Task<Frame> Read(Slot slot, CancellationToken ct)
        {
            Calls.Add(slot.Code);
            Token = ct;
            return Handler != null ? await Handler(slot, ct) : Sample.Make(slot);
        }
        public void Dispose() => Disposed = true;
    }

    private static async Task Until(Func<bool> done)
    {
        using var guard = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done()) await Task.Delay(5, guard.Token);
    }

    private static PetSpec Demo(string name) => new(new Selection(name, "fixture-only", "구름", name));

    private static async Task CheckPairs()
    {
        int initial = passed;
        await CheckMultiPicker();
        CheckTracks();
        await CheckSamples();
        await CheckRetention();
        await CheckIsolation();
        await CheckRetry();
        await CheckCancellation();
        await CheckAccountFailure();
        await CheckSwitchInFlight();
        await CheckFaultBoundaries();
        await CheckGalleryBinding();
        Console.WriteLine($"PAIR  {passed - initial} checks");
    }

    private static async Task CheckMultiPicker()
    {
        using var mock = new Nexon(new Stub(_ => Json(RosterFixture())));
        var roster = await mock.ListCharacters("fixture", default);
        var picker = new ConnectionPanel(roster);
        try
        {
            var rows = picker.Members.SelectedItems;
            Check(picker.SelectedPets().Length == 0 && !picker.Confirm.IsEnabled, "picker requires explicit selection");
            rows.Add(roster.Members[2]);
            Check(picker.SelectedPets().Single().Character?.Id == roster.Members[2].Id, "one row remains valid");
            rows.Add(roster.Members[0]);
            var two = picker.SelectedPets();
            Check(two.Length == 2 && two.Select(p => p.Character!.Id).Distinct().Count() == 2, "two rows map to distinct characters");
            foreach (int index in new[] { 4, 5, 6, 7 })
            {
                rows.Add(roster.Members[index]);
                Check(picker.SelectedPets().Length == index - 1 && picker.Confirm.IsEnabled, $"accept {index - 1} selections");
            }
            var six = picker.SelectedPets().Select(s => s.Character!).ToArray();
            rows.Add(roster.Members[1]);
            Check(rows.Count == 6 && !rows.Contains(roster.Members[1]) && picker.Confirm.IsEnabled &&
                picker.SelectedPets().Select(p => p.Character!.Id).SequenceEqual(six.Select(s => s.Id)),
                "seventh row rejected without replacing any of six");
            var sixAgain = new ConnectionPanel(roster, selected: six);
            try
            {
                Check(sixAgain.Confirm.IsEnabled && sixAgain.SelectedPets().Length == 6 &&
                    sixAgain.SelectedPets().All(p => six.Any(s => s.Id == p.Character!.Id)), "reopen with six preserved");
            }
            finally { sixAgain.Close(); }
            foreach (int index in new[] { 4, 5, 6, 7 }) rows.Remove(roster.Members[index]);
            rows.Remove(roster.Members[0]);
            rows.Add(roster.Members[9]);
            var next = picker.SelectedPets();
            Check(next.Any(p => p.Character?.Id == roster.Members[9].Id) &&
                next.Any(p => p.Character?.Id == roster.Members[2].Id), "replace only one of two selected rows");
            var reopened = new ConnectionPanel(roster, selected: next.Select(s => s.Character!).ToArray());
            try
            {
                Check(reopened.SelectedPets().Length == 2 && reopened.Confirm.IsEnabled, "reopen with both selections preserved");
            }
            finally { reopened.Close(); }
        }
        finally { picker.Close(); }
    }

    private static void CheckTracks()
    {
        bool safe = true, unique = false, soloTiming = true;
        foreach (var area in new[] { new Rect(0, 0, 1920, 1040), new Rect(42, 20, 1240, 690), new Rect(0, 0, 640, 400) })
        foreach (double dpi in new[] { 1, 1.25, 2 })
        foreach (var bounds in new[] { new Rect(0, 0, 300, 300), new Rect(42, 38, 178, 172) })
        {
            var right = WalkTrack.Fit(area, bounds, dpi, 0);
            var left = WalkTrack.Fit(area, bounds, dpi, 1);
            for (int i = 0; i <= 1800; i++)
            {
                double seconds = i / 30.0;
                var a = WalkTrack.At(0, seconds);
                var b = WalkTrack.At(1, seconds);
                soloTiming &= a == Pose.At(seconds);
                unique |= a.Right != b.Right && (a.Index < 3) != (b.Index < 3);
                var x = new Rect(Math.Round(right.Left + right.Distance * a.Progress), right.Top, right.Width, right.Height);
                var y = new Rect(Math.Round(left.Left + left.Distance * b.Progress), left.Top, left.Width, left.Height);
                safe &= area.Contains(x) && area.Contains(y) && !x.IntersectsWith(y) && right.Distance > 0 && left.Distance > 0;
            }
        }
        Check(safe, "two nonoverlapping routes remain inside simulated work areas at three DPI scales");
        Check(unique, "independent travel, rest and facing");
        Check(soloTiming, "primary route retains single-character rhythm");
    }

    private static async Task CheckSamples()
    {
        var surfaces = new List<Surface>();
        using var group = new PetGroup(windows: (frames, lane) =>
        {
            var s = new Surface(frames, lane);
            surfaces.Add(s);
            return s;
        });
        group.Configure(PetSpec.Samples(true), false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        Check(surfaces.Count == 2 && surfaces.All(w => w.Open && w.Frames.Length == 7), "two independent sample overlays using real sample feeds");
        Check(!surfaces[0].Frames.Select(f => f.Fingerprint).Intersect(surfaces[1].Frames.Select(f => f.Fingerprint)).Any(),
            "sample palettes are distinguishable in all walk slots");
        var first = group.Current;
        var other = group.Pets[1];
        var background = other.Library.Groups.SelectMany(g => g).Select(s => s.Frame).ToArray();
        group.SetViewer(true);
        await Until(() => !first.Loading);
        Check(first.Library.Loaded == Motion.Total && other.Library.Loaded == 37 &&
            other.Library.Groups.SelectMany(g => g).Select(s => s.Frame).SequenceEqual(background) &&
            other.Library.WalkSlots.All(s => s.Frame != null), "viewer fills only the focused sample");
        first.Player.Select(31);
        first.Player.Freeze(3);
        group.Focus(other);
        await Until(() => !other.Loading);
        Check(other.Library.Loaded == 113 && other.Player.Current == 4 && other.Player.Playing, "second viewer starts with own player state");
        group.Focus(first);
        Check(!first.Player.Playing && first.Player.Showing == 3 && !first.Loading, "restore paused frame without reload");
        group.Dispose();
        Check(surfaces.All(w => !w.Open), "dispose closes every sample surface");
    }

    private static async Task CheckRetention()
    {
        var streams = new Dictionary<string, Feed>();
        var windows = new List<Surface>();
        using var group = new PetGroup(spec => streams[spec.Name] = new Feed(), (frames, lane) =>
        {
            var s = new Surface(frames, lane);
            windows.Add(s);
            return s;
        });
        group.Configure([Demo("A")], true, false);
        var original = group.Current;
        await Until(() => !original.Loading);
        Check(original.Library.Loaded == 113 && !original.Walking, "solo viewer requires no walk");
        original.SetWalk(true);
        Check(original.Walking && streams["A"].Calls.Count == 113, "solo walk uses cached viewer frames");
        var a = windows.Single();
        group.Configure([Demo("A"), Demo("B")], true, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        var b = windows[1];
        Check(a.Open && b.Open && a.Lane != b.Lane && group.Current == original, "adding a second pet keeps first window");
        Check(streams["B"].Calls.Count == 7, "background character fetches seven slots");
        group.Focus(group.Pets[1]);
        await Until(() => !group.Current.Loading);
        Check(streams["B"].Calls.Count == 113 && streams["B"].Calls.Distinct().Count() == 113, "no duplicate loads switching from walk to viewer");
        group.Configure([Demo("C"), Demo("A")], true, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        var c = windows[2];
        Check(streams["B"].Disposed && !b.Open && a.Open && a.Starts == 1 && c.Lane == b.Lane, "replacement retains survivor and reuses free lane");
        Check(group.Pets[1] == original && streams["A"].Calls.Count == 113, "same identity survives reordering");
        c.Close();
        Check(a.Open && !group.Pets[0].WantsWalk && original.Walking, "external close does not stop sibling");
        group.Pets[0].SetWalk(true);
        Check(streams["C"].Calls.Distinct().Count() == streams["C"].Calls.Count && a.Starts == 1, "restart only stopped pet from cache");
        group.Configure([Demo("A")], true, false);
        Check(group.Current == original && a.Open && !windows[^1].Open && streams["C"].Disposed, "two to one keeps surviving walk");
        try { group.Configure([Demo("A"), Demo("A")], true, true); throw new Exception("identity collision"); }
        catch (ArgumentException) { Check(group.Current == original && a.Open, "duplicate selection rejected without side effects"); }
    }

    private static async Task CheckIsolation()
    {
        var slow = new Feed();
        var gate = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        slow.Handler = (_, _) => gate.Task;
        using var group = new PetGroup(spec => spec.Name == "A" ? slow : new Feed(), (f, i) => new Surface(f, i));
        group.Configure([Demo("A"), Demo("B")], false, true);
        var a = group.Pets[0];
        var b = group.Pets[1];
        await Until(() => !b.Loading);
        Check(a.Loading && !a.Walking && b.Walking, "slow first request does not block second walk");
        var retained = b.Library;
        group.Configure([Demo("C"), Demo("B")], false, true);
        Check(slow.Token.IsCancellationRequested && slow.Disposed && b.Walking, "replacement cancels and disposes pending character");
        gate.SetResult(Sample.Make(a.Library.Groups[0][0]));
        await Until(() => !group.Current.Loading);
        Check(a.Library.Loaded == 0 && !a.Walking && group.Current.Walking && b.Library == retained,
            "late result from discarded character cannot change new sessions");
    }

    private static async Task CheckRetry()
    {
        var damaged = new Feed();
        damaged.Handler = (slot, _) => slot.Code == "A02.1" && damaged.Calls.Count(c => c == slot.Code) == 1
            ? Task.FromException<Frame>(new LoadError("missing")) : Task.FromResult(Sample.Make(slot));
        using var group = new PetGroup(s => s.Name == "A" ? damaged : new Feed(), (f, i) => new Surface(f, i));
        group.Configure([Demo("A"), Demo("B")], false, true);
        var a = group.Current;
        var b = group.Pets[1];
        await Until(() => group.Pets.All(p => !p.Loading));
        Check(a.WalkError != null && a.Library.Failed == 1 && !a.Walking && b.Walking, "bad walk frame isolated");
        a.SetWalk(true);
        await Until(() => !a.Loading);
        Check(a.Walking && b.Walking && damaged.Calls.Count == 8 && damaged.Calls.Last() == "A02.1", "retry fetches only missing walk slot");
        a.SetWalk(false);
        Check(!a.Walking && b.Walking, "per-character stop");
    }

    private static async Task CheckCancellation()
    {
        var feed = new Feed();
        var gate = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.Handler = (_, _) => gate.Task;
        using var group = new PetGroup(_ => feed, (f, i) => new Surface(f, i));
        group.Configure([Demo("A")], false, true);
        var pet = group.Current;
        await Until(() => feed.Calls.Count == 1);
        var token = feed.Token;
        pet.SetWalk(false);
        Check(!pet.WantsWalk && !pet.Loading && token.IsCancellationRequested, "pending walk cancelled independently");
        feed.Handler = null;
        pet.SetWalk(true);
        gate.SetException(new LoadError("obsolete", Problem.Limit));
        await Until(() => !pet.Loading);
        Check(pet.Walking && pet.Failure == null && pet.Library.Loaded == 7, "obsolete fault cannot stop restarted session");
    }

    private static async Task CheckSwitchInFlight()
    {
        var feed = new Feed();
        var gate = new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        Slot? waiting = null;
        feed.Handler = (slot, _) =>
        {
            if (feed.Calls.Count != 8) return Task.FromResult(Sample.Make(slot));
            waiting = slot;
            return gate.Task;
        };
        using var group = new PetGroup(s => s.Name == "A" ? feed : new Feed(), (f, i) => new Surface(f, i));
        group.Configure([Demo("A"), Demo("B")], true, true);
        await Until(() => waiting != null && group.Pets.All(p => p.Walking));
        var original = group.Current;
        group.Focus(group.Pets[1]);
        group.Focus(original);
        Check(!feed.Token.IsCancellationRequested && feed.Calls.Count == 8, "rapid viewer switches retain the in-flight frame");
        gate.SetResult(Sample.Make(waiting!));
        await Until(() => !original.Loading);
        Check(feed.Calls.Count == 113 && original.Library.Loaded == 113, "viewer resumes without downloading any slot twice");
    }

    private static async Task CheckFaultBoundaries()
    {
        var feed = new Feed();
        feed.Handler = (_, _) => Task.FromException<Frame>(new LoadError("network", Problem.Connection));
        var windows = new List<Surface>();
        using var group = new PetGroup(s => s.Name == "A" ? feed : new Feed(), (f, lane) =>
        {
            var window = new Surface(f, lane);
            windows.Add(window);
            return window;
        });
        group.Configure([Demo("A"), Demo("B")], false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        Check(feed.Calls.Count == 3 && group.Current.Failure != null && group.Pets[1].Walking, "stop after three consecutive network errors on one feed");
        var surviving = windows.Single();
        feed.Handler = (_, _) => Task.FromException<Frame>(new LoadError("limited", Problem.Limit));
        group.Current.SetWalk(true);
        await Until(() => !group.Current.Loading);
        Check(feed.Calls.Count == 4 && !group.Current.Walking && surviving.Open, "rate limit halts affected feed immediately");
        feed.Handler = null;
        group.Current.SetWalk(true);
        await Until(() => !group.Current.Loading);
        Check(surviving.Open && surviving.Starts == 1 && group.Current.Walking && group.Current.Library.Loaded == 7,
            "retry restores original walk without touching the other surface");
    }

    private sealed class TrayProbe : IDisposable
    {
        public bool Released { get; private set; }
        public void Dispose() => Released = true;
    }

    private static async Task CheckGalleryBinding()
    {
        // Exercise the real coordinator and view model against in-memory stand-ins.
        // Never attach a visual to a presentation source.
        var trays = new List<TrayProbe>();
        var windows = new List<Surface>();
        using var group = new PetGroup(windows: (f, i) =>
        {
            var surface = new Surface(f, i);
            windows.Add(surface);
            return surface;
        });
        var gallery = new Gallery(group, (_, _) =>
        {
            var tray = new TrayProbe();
            trays.Add(tray);
            return tray;
        });
        try
        {
            gallery.Navigate(StudioPage.Motions);
            gallery.Configure(PetSpec.Samples(true), false);
            await Until(() => group.Pets.All(p => !p.Loading));
            Check(trays.Count == 1 && windows.Count == 2 && gallery.Walking && gallery.WalkButton.Visibility == Visibility.Visible,
                "one shared tray for two gallery walkers");
            gallery.Select(2);
            gallery.Player.Freeze(2);
            gallery.Refresh();
            var content = (FrameworkElement)gallery.Content;
            content.Measure(new Size(730, 510));
            content.Arrange(new Rect(0, 0, 730, 510));
            content.UpdateLayout();
            Check(gallery.Stage.ActualHeight > 0 && gallery.PetCards.Children.Count == 2 &&
                !gallery.IsVisible && PresentationSource.FromVisual(content) == null, "pair controls and stage laid out without a window");
            gallery.FocusPet(1);
            await Until(() => !group.Current.Loading);
            Check(gallery.Player.Playing && gallery.Library.Loaded == 113 && gallery.Mode.Text == group.Current.Spec.Name,
                "gallery switches active frames and character label together");
            gallery.FocusPet(0);
            Check(!gallery.Player.Playing && gallery.Player.Showing == 2, "gallery restores frozen frame on return");
            group.Current.SetWalk(false);
            Check(!trays[0].Released && gallery.Walking && windows.Count(w => w.Open) == 1, "single stop preserves tray and other surface");
            gallery.SetAll(false);
            Check(trays[0].Released && !gallery.Walking && !windows.Any(w => w.Open), "global stop releases both surfaces and tray");
            gallery.SetAll(true);
            Check(trays.Count == 2 && windows.Count(w => w.Open) == 2, "global restart reuses loaded frames");
            gallery.Configure(PetSpec.Samples(false), false);
            Check(gallery.WalkButton.Visibility == Visibility.Collapsed && group.Pets.Count == 1 &&
                gallery.Walking && !gallery.Player.Playing && gallery.Player.Showing == 2, "return to solo without resetting survivor");
        }
        finally
        {
            gallery.SetAll(false);
            gallery.Close();
        }
    }

    private static async Task CheckAccountFailure()
    {
        int failedCalls = 0, basic = 0, images = 0;
        var lib=new Library();
        var rest = new RestFrames(lib);
        var slots = lib.WalkSlots.Append(rest.Seat).Concat(rest.Gestures).Concat(rest.Expressions.Take(3))
            .ToDictionary(s => $"?action={s.Code}&emotion={s.Emotion}");
        var expected = lib.WalkSlots.Append(rest.Seat).Select(s => $"?action={s.Code}&emotion=E00")
            .Concat(new[] { "?action=A00.0&emotion=E02.0", "?action=A00.0&emotion=E01.0", "?action=A00.0&emotion=E05.0",
                "?action=A07.0&emotion=E06.0", "?action=A07.0&emotion=E06.1", "?action=A07.0&emotion=E06.2",
                "?action=A00.0&emotion=E04.0", "?action=A06.0&emotion=E09.0" });
        var seen = new List<string>();
        var failing = new Nexon(new Stub(request =>
        {
            if (request.RequestUri!.PathAndQuery != "/maplestory/v1/character/basic?ocid=A" ||
                !request.Headers.Contains("x-nxopen-api-key")) throw new Exception("unexpected failed route");
            failedCalls++;
            return new(HttpStatusCode.Unauthorized);
        }));
        var success = new Nexon(new Stub(request =>
        {
            var uri = request.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/basic"))
            {
                if (uri.Query != "?ocid=B" || !request.Headers.Contains("x-nxopen-api-key"))
                    throw new Exception("unexpected successful route");
                basic++;
                return Json("""{"character_name":"B","world_name":"구름","character_image":"https://open.api.nexon.com/static/maplestory/character/look/fixture"}""");
            }
            if (request.Headers.Contains("x-nxopen-api-key")) throw new Exception("unexpected header");
            images++;
            seen.Add(uri.Query);
            return new(HttpStatusCode.OK) { Content = new System.Net.Http.ByteArrayContent(Encode(Sample.Make(slots[uri.Query]).Image)) };
        }));
        using var group = new PetGroup(s => new CharacterFeed(s.Character!, s.Name == "A" ? failing : success),
            (f, i) => new Surface(f, i));
        group.Configure([Demo("A"), Demo("B")], false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        Check(failedCalls == 1 && group.Current.Failure != null && !group.Current.Walking, "invalid credentials do not trigger repeated basic requests");
        var peer = group.Pets[1];
        Check(peer.Walking && basic == 1 && images == 16 && seen.SequenceEqual(expected) &&
            peer.Library.Loaded == 8 && peer.Rest.Sitting != null &&
            peer.Rest.Expressions.Concat(peer.Greetings.Slots).All(s => s.Frame?.Walkable == true),
            "one basic look, seven keyless walk frames, one seat and eight distinct optional faces");
    }
}
