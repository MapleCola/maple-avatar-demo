using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private const BadgeChoice ShowBoth = BadgeChoice.On | BadgeChoice.Both;
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 1, 7, 12, 0, 0, TimeSpan.FromHours(9));
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private sealed class ScheduleStub : IScheduleSource
    {
        public int Calls;
        public bool Disposed;
        public CancellationToken LastToken;
        public Func<Task<ScheduleData>> Reply = () => Task.FromResult(ProgressSample());
        public Task<ScheduleData> Read(CancellationToken token)
        {
            Calls++;
            LastToken = token;
            return Reply();
        }
        public void Dispose() => Disposed = true;
    }

    private static ScheduleData ProgressSample(int count = 7, ProgressScope scope = ProgressScope.Character)
        => new(new(new(count, 12), ProgressScope.Character), new(new(0, 7), scope));

    private static Homework Tracker(ScheduleStub source, Clock clock)
    {
        var prefs = new Preferences();
        var state = new Homework(source, prefs, prefs.Identity(Demo("test")), false, clock);
        state.Configure(ShowBoth);
        state.Walk(true);
        return state;
    }

    private static async Task CheckHomework()
    {
        int start = passed;
        await CheckSchedulerFormat();
        await CheckDates();
        await CheckPipeline();
        await CheckSettings();
        await CheckRequestsInFlight();
        await CheckBadges();
        await CheckMovingRoutes();
        Console.WriteLine($"TASKS {passed - start} checks");
    }

    private static async Task CheckSchedulerFormat()
    {
        const string encoded = """
        {"weekly_boss_clear_count":7,"weekly_boss_clear_limit_count":12,
         "boss_contents":[{"registration_flag":"true","complete_flag":"false"},
                          {"registration_flag":"false","complete_flag":"true"}],
         "daily_contents":[{"type":"contents","content_name":"몬스터파크 익스트림","now_count":10,"max_count":20},
                           {"type":"quest","content_name":"몬스터파크","now_count":4,"max_count":7},
                           {"type":"contents","content_name":"몬스터파크","now_count":0,"max_count":14}]}
        """;
        int reads = 0;
        bool exact = false;
        using var nexon = new Nexon(new Stub(request =>
        {
            reads++;
            exact = request.Method.Method == "GET" &&
                request.RequestUri!.AbsoluteUri == "https://open.api.nexon.com/maplestory/v1/scheduler/character-state?ocid=sample-42" &&
                request.Headers.GetValues("x-nxopen-api-key").Single() == "fake-only";
            return Json(encoded);
        }));
        var data = await nexon.ReadScheduler(new Selection("test", "fake-only", "sample", "sample-42"), default);
        Check(exact && reads == 1, "scheduler GET has only OCID and auth header, no date");
        Check(data.Boss.Number == new Tally(7,12) && data.Boss.Note!.Contains("미완료와 완료"),
            "top-level weekly values independent from separate registration and completion flags");
        Check(data.Park.Number == new Tally(0,14) && data.Park.Scope == ProgressScope.Unconfirmed,
            "only normal contents row retained, not extreme or quest, no 14 inference");
        var missing = SchedulerParser.Parse(Encoding.UTF8.GetBytes("""
            {"boss_contents":[{"registration_flag":"true","complete_flag":"true"}],
             "daily_contents":[{"type":"contents","content_name":"익스트림 몬스터파크","now_count":1,"max_count":1}]}
            """));
        Check(missing.Boss.Number == null && missing.Park.Number == null, "no fallback to flags or extreme records");
        ScheduleData Parse(string text) => SchedulerParser.Parse(Encoding.UTF8.GetBytes(text));
        var zero = Parse("""{"weekly_boss_clear_count":"0","weekly_boss_clear_limit_count":17,"date":"2026-01-07"}""");
        Check(zero.Boss.Number == new Tally(0,17) && zero.ReportDay == new DateOnly(2026,1,7), "zero is valid, weekly limit is data-driven");
        Check(new[] {"-1","18","null","true","1.25","\"bad\""}.All(v =>
            Parse("{\"weekly_boss_clear_count\":"+v+",\"weekly_boss_clear_limit_count\":17}").Boss.Number == null),
            "invalid and impossible weekly numbers never become a zero");
        Check(Parse("""{"weekly_boss_clear_count":0,"weekly_boss_clear_limit_count":0}""").Boss.Number == null &&
            Parse("""{"daily_contents":[{"type":"contents","content_name":"몬스터파크","now_count":0,"max_count":-3}]}""").Park.Number == null,
            "reject missing or nonpositive limits for both indicators");
        var both = Parse("""{"daily_contents":[{"type":"contents","content_name":"몬스터파크","now_count":2,"max_count":7},{"type":"contents","content_name":"몬스터파크","now_count":4,"max_count":14}]}""");
        Check(both.Park.Number == null && both.Park.Note!.Contains("2/7, 4/14"), "ambiguous rows are never added");
        var raw = Parse("""{"daily_contents":[{"type":"contents","content_name":"몬스터파크","now_count":3,"max_count":7}]}""");
        Check(raw.Park.Scope == ProgressScope.Unconfirmed && raw.Park.Number == new Tally(3,7), "7 does not establish character scope");
        var world = Parse("""{"daily_contents":[{"type":"contents","content_name":"몬스터파크 (월드)","now_count":2,"max_count":8}]}""");
        Check(world.Park.Scope == ProgressScope.World && world.Park.Number == new Tally(2,8), "literal synthetic world label displayed independently of number");
        await Reject(() => nexon.ReadScheduler(new Selection("a", "fake-only", "w", "a&key=bad"), default), "invalid OCID blocked before transport");
        Check(reads == 1, "invalid identifier does not reach the scheduler");
    }

    private static async Task CheckDates()
    {
        var clock = new Clock();
        var source = new ScheduleStub { Reply = () => Task.FromResult(ProgressSample(0, ProgressScope.Unconfirmed)) };
        using var state = Tracker(source, clock);
        await Until(() => !state.Loading);
        Check(state.Boss.Badge == "0/12" && state.Park.Badge == "확인 전" && state.Park.Detail.Contains("범위 미확인 0/7"),
            "valid weekly zero, ambiguous daily zero preserved only in detail");
        Check(!state.Pulse(true) && !state.Pulse() && source.Calls == 1, "manual cooldown and auto refresh coalesced");
        clock.Now = clock.Now.AddMinutes(9);
        Check(!state.Pulse() && source.Calls == 1, "no early periodic fetch");
        clock.Now = clock.Now.AddMinutes(1);
        source.Reply = () => Task.FromResult(ProgressSample());
        Check(state.Pulse() && !state.Pulse(true), "automatic ten minute update joins in-flight request");
        await Until(() => !state.Loading);
        Check(state.Park.Badge == "개인 0/7" && state.Boss.Badge == "7/12", "confirmed daily zero is distinct from unknown");
        source.Reply = () => Task.FromException<ScheduleData>(new Exception("synthetic-secret"));
        clock.Now = clock.Now.AddSeconds(31);
        state.Pulse(true);
        await Until(() => !state.Loading);
        Check(state.Boss.Kind == ProgressKind.Old && state.Park.Kind == ProgressKind.Old &&
            state.Boss.Detail.Contains("7/12") && !state.Status.Contains("synthetic-secret"), "stale last valid values and sanitized errors");
        source.Reply = () => Task.FromResult(default(ScheduleData));
        clock.Now = clock.Now.AddMinutes(2);
        state.Pulse();
        await Until(() => !state.Loading);
        Check(state.Boss.Kind == ProgressKind.Unknown && state.Park.Kind == ProgressKind.Unknown &&
            state.Status.Contains("기록 없음"), "empty response or no login does not produce a zero");

        var gate = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        clock.Now = new(2026,1,7,23,59,52,TimeSpan.FromHours(9));
        source.Reply = () => Task.FromResult(ProgressSample());
        state.Pulse();
        await Until(() => !state.Loading);
        clock.Now = clock.Now.AddSeconds(8);
        source.Reply = () => gate.Task;
        state.Pulse();
        await Until(() => source.Calls == 6);
        Check(state.Loading && state.Boss.Badge == "확인 전" && state.Park.Badge == "확인 전" &&
            state.Boss.Detail.Contains("2026-01-07"), "KST Thursday midnight clears both live counters before next response");
        gate.SetResult(ProgressSample(0, ProgressScope.World));
        await Until(() => !state.Loading);
        Check(state.Boss.Badge == "0/12" && state.Park.Badge == "월드 0/7", "new period can confirm zero and explicit world scope");
        clock.Now = clock.Now.AddDays(1);
        source.Reply = () => Task.FromException<ScheduleData>(new LoadError("limited", Problem.Limit));
        state.Pulse();
        await Until(() => !state.Loading);
        Check(state.Boss.Kind == ProgressKind.Old && state.Park.Kind == ProgressKind.Unknown,
            "Friday resets daily, preserves same-week value only as stale on failure");
        clock.Now = clock.Now.AddMinutes(6);
        Check(!state.Pulse(true), "manual refresh honors rate-limit backoff");
        clock.Now = clock.Now.AddMinutes(4);
        source.Reply = () => Task.FromResult(ProgressSample() with { ReportDay = new DateOnly(2026,1,7) });
        state.Pulse();
        await Until(() => !state.Loading);
        Check(state.Boss.Kind == ProgressKind.Unknown && state.Park.Kind == ProgressKind.Unknown, "old dated responses never cross a reset");

        var limitedClock = new Clock { Now = new(2026,1,7,23,59,55,TimeSpan.FromHours(9)) };
        var limitedSource = new ScheduleStub { Reply = () => Task.FromException<ScheduleData>(new LoadError("rate", Problem.Limit)) };
        using var limited = Tracker(limitedSource, limitedClock);
        await Until(() => !limited.Loading);
        limitedClock.Now = limitedClock.Now.AddSeconds(5);
        Check(!limited.Pulse(true) && limitedSource.Calls == 1, "midnight does not bypass a rate-limit hold");

        var late = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var crossing = new ScheduleStub { Reply = () => late.Task };
        using var pending = Tracker(crossing, clock);
        await Until(() => crossing.Calls == 1);
        crossing.Reply = () => Task.FromResult(ProgressSample(2));
        clock.Now = clock.Now.AddDays(1);
        late.SetResult(ProgressSample(9));
        await Until(() => crossing.Calls == 2 && !pending.Loading);
        Check(pending.Boss.Badge == "2/12", "a request completing after midnight is replaced once");
    }

    private static async Task CheckPipeline()
    {
        int calls = 0;
        var clock = new Clock();
        var http = new Nexon(new Stub(request =>
        {
            calls++;
            if (request.RequestUri!.Query != "?ocid=mock-actor" || !request.Headers.Contains("x-nxopen-api-key"))
                throw new Exception("unexpected request");
            return calls == 1 ? Json("""
                {"weekly_boss_clear_count":4,"weekly_boss_clear_limit_count":11,
                 "daily_contents":[{"type":"contents","content_name":"몬스터파크","now_count":1,"max_count":14}]}
                """) : new(HttpStatusCode.ServiceUnavailable);
        }));
        using var group = new PetGroup(_ => new Feed(), (f,i) => new Surface(f,i),
            scheduleFactory:spec => new SchedulerSource(spec, http), time:clock);
        group.Configure([Demo("mock-actor")], false, true);
        await Until(() => group.Current.Walking);
        var state = group.Current.Homework;
        var badge = new TaskBadge();
        void Refresh() => badge.Update(state);
        state.Changed += Refresh;
        var settings = new HomeworkDialog(group);
        try
        {
            var card = settings.Cards[0];
            card.Master.IsChecked = true;
            card.Apply();
            await Until(() => !state.Loading);
            Check(calls == 1 && state.Boss.Badge == "4/11" && state.Park.Badge == "확인 전" &&
                card.ParkValue.Text.Contains("범위 미확인 1/14") && card.BossValue.Text.Contains("4/11") && badge.ContentSize.Width > 0,
                "mock transport through scheduler, selected character, badge and settings");
            clock.Now = clock.Now.AddSeconds(31);
            state.Pulse(true);
            await Until(() => !state.Loading);
            Check(calls == 2 && state.Boss.Badge == "오래됨" && card.BossValue.Text.Contains("4/11") &&
                !card.Status.Text.Contains("mock-actor") && group.Current.Walking,
                "HTTP 503 keeps the walk running and marks only previous details");
        }
        finally { state.Changed -= Refresh; settings.Close(); }
    }

    private static async Task CheckSettings()
    {
        var clock = new Clock();
        var folder = Directory.CreateTempSubdirectory("task-preferences-");
        var file = Path.Combine(folder.FullName, "prefs.json");
        try
        {
            var prefs = new Preferences(file);
            using var group = new PetGroup(windows: (f,i) => new Surface(f,i), preferences:prefs, time:clock);
            group.Configure(PetSpec.Samples(true), false, true);
            group.SetSocial(Temper.Calm, Temper.Lively, Bond.Rival);
            await Until(() => group.Pets.All(p => !p.Loading));
            var a = group.Pets[0];
            var b = group.Pets[1];
            Check(!a.Homework.Enabled && !a.Homework.Scheduled && !b.Homework.Enabled,
                "new characters default to off with no polling");
            var dialog = new HomeworkDialog(group);
            try
            {
                var first = dialog.Cards[0];
                var second = dialog.Cards[1];
                first.Master.IsChecked = second.Master.IsChecked = true;
                first.Apply();
                second.Apply();
                await Until(() => !a.Homework.Loading && !b.Homework.Loading);
                var root = (FrameworkElement)dialog.Content;
                root.Measure(new Size(540,650));
                root.Arrange(new Rect(0,0,540,650));
                root.UpdateLayout();
                Check(first.NameTag.Text.Contains(a.Spec.Name) && second.NameTag.Text.Contains(b.Spec.Name) &&
                    first.NameTag.Text.Contains("합성 예시") && !dialog.IsVisible && PresentationSource.FromVisual(root) == null,
                    "two distinct offline sample headings in unshown settings");
                Check(first.BossValue.Text.Contains("7/12") && second.ParkValue.Text.Contains("월드 3/14") &&
                    second.BossValue.Text.Contains("0/8") && first.ParkValue.ActualWidth > 100, "independent sample detail values and layout");
                first.Park.IsChecked = false;
                first.Apply();
                first.Master.IsChecked = false;
                first.Apply();
                Check(a.Homework.Choices == BadgeChoice.Boss && !a.Homework.Scheduled && b.Homework.Choices == ShowBoth,
                    "master off preserves boss-only choice and leaves other character enabled");
                first.Master.IsChecked = true;
                first.Apply();
                await Until(() => !a.Homework.Loading);
                Check(a.Homework.Choices == (BadgeChoice.On | BadgeChoice.Boss) && first.ParkValue.Text == "선택 안 함" &&
                    first.BossValue.Text.Contains("7/12"),
                    "reenabling restores chosen items only");
                second.Boss.IsChecked = false;
                second.Apply();
            }
            finally { dialog.Close(); }
            var restored = new Preferences(file);
            Check(restored.Choices(a.ProfileId) == (BadgeChoice.On | BadgeChoice.Boss) &&
                restored.Choices(b.ProfileId) == (BadgeChoice.On | BadgeChoice.Park) &&
                restored.Relation(a.ProfileId, b.ProfileId) == Bond.Rival && restored.Personality(a.ProfileId) == Temper.Calm,
                "badge selections, original relationship and personality reload independently");
            var who = new PetSpec(new Selection("example-name","mock-only-secret","example-world","test-person-id"));
            restored.SetChoices(restored.Identity(who), BadgeChoice.On | BadgeChoice.Park);
            var clean = new Preferences(file);
            Check(clean.Choices(clean.Identity(Demo("other-test-id"))) == BadgeChoice.Both &&
                clean.Choices(clean.Identity(who)) == (BadgeChoice.On | BadgeChoice.Park),
                "independent live character identity and account separation");
            string data = File.ReadAllText(file);
            Check(!new[] {a.Spec.Name,b.Spec.Name,"test-person-id","mock-only-secret","example-name","example-world",
                "7/12","3/14","weekly_boss","daily_contents","ocid","http","KST"}.Any(data.Contains),
                "no account data, raw IDs, API key, names, responses or counts in preferences");
            group.SetViewer(true);
            await Until(() => !a.Loading);
            group.SetViewer(false);
            a.SetWalk(false);
            Check(!a.Homework.Scheduled && a.Homework.Boss == ProgressLine.Empty && b.Homework.Scheduled,
                "stopping an individual walker stops polling and releases its data");
        }
        finally { File.Delete(file); folder.Delete(); }
    }

    private static async Task CheckRequestsInFlight()
    {
        var clock = new Clock();
        var first = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var slow = new ScheduleStub { Reply = () => first.Task };
        var other = new ScheduleStub();
        var next = new ScheduleStub { Reply = () => Task.FromResult(ProgressSample(3)) };
        using var group = new PetGroup(_ => new Feed(), (f,i) => new Surface(f,i),
            scheduleFactory:s => s.Name == "A" ? slow : s.Name == "B" ? other : next, time:clock, encounters:new GreetingRoll(0));
        group.Configure([Demo("A"), Demo("B")], false, true);
        var a = group.Pets[0];
        var b = group.Pets[1];
        await Until(() => a.Walking && b.Walking);
        a.Homework.Configure(ShowBoth);
        b.Homework.Configure(ShowBoth);
        await Until(() => slow.Calls == 1 && other.Calls == 1 && !b.Homework.Loading);
        var patrol = new Patrol(group);
        patrol.Meet();
        Check(a.Homework.Loading && b.Homework.Boss.Badge == "7/12" && group.Space.Count == 1,
            "scheduler delay does not block sibling or walking encounter");
        a.Homework.Configure(BadgeChoice.On | BadgeChoice.Park);
        a.Homework.Pulse(true);
        Check(slow.Calls == 1, "switching visible indicators reuses one pending request");
        var token = slow.LastToken;
        a.Homework.Configure(BadgeChoice.Park);
        Check(token.IsCancellationRequested && !a.Homework.Scheduled && !a.Homework.Loading,
            "master off cancels request and timer");
        slow.Reply = () => Task.FromResult(ProgressSample(1));
        clock.Now = clock.Now.AddMinutes(1);
        a.Homework.Configure(ShowBoth);
        await Until(() => !a.Homework.Loading);
        first.SetResult(ProgressSample(11));
        await Task.Delay(10);
        Check(a.Homework.Boss.Badge == "1/12" && slow.Calls == 2, "old disabled request cannot overwrite new result");

        var pending = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        slow.Reply = () => pending.Task;
        clock.Now = clock.Now.AddMinutes(1);
        a.Homework.Pulse(true);
        await Until(() => slow.Calls == 3);
        group.Configure([Demo("C"), Demo("B")], false, true);
        var c = group.Current;
        await Until(() => c.Walking);
        Check(!c.Homework.Enabled && next.Calls == 0 && a.Homework.Released && slow.Disposed &&
            slow.LastToken.IsCancellationRequested && b.Walking, "account replacement clears former resources and does not import enabled state");
        c.Homework.Configure(ShowBoth);
        await Until(() => !c.Homework.Loading);
        pending.SetResult(ProgressSample(9));
        await Task.Delay(10);
        Check(c.Homework.Boss.Badge == "3/12" && a.Homework.Boss == ProgressLine.Empty && b.Homework.Boss.Badge == "7/12",
            "removed account response ignored");
        next.Reply = () => Task.FromException<ScheduleData>(new FormatException());
        clock.Now = clock.Now.AddMinutes(1);
        c.Homework.Pulse(true);
        await Until(() => !c.Homework.Loading);
        Check(c.Homework.Boss.Kind == ProgressKind.Old && c.Walking && b.Walking && b.Homework.Boss.Kind == ProgressKind.Fresh,
            "scheduler failure isolated from both animations and other progress");
        var afterClose = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        next.Reply = () => afterClose.Task;
        clock.Now = clock.Now.AddMinutes(1);
        c.Homework.Pulse(true);
        await Until(() => next.Calls == 3);
        group.Dispose();
        afterClose.SetResult(ProgressSample(10));
        await Task.Delay(10);
        Check(next.LastToken.IsCancellationRequested && next.Disposed && c.Homework.Released && b.Homework.Released &&
            c.Homework.Boss == ProgressLine.Empty, "late reply after exit cannot restart polling");
    }

    private static async Task CheckBadges()
    {
        var clock = new Clock();
        var source = new ScheduleStub();
        using var state = Tracker(source, clock);
        await Until(() => !state.Loading);
        var badge = new TaskBadge();
        badge.Update(state);
        for (int i=0; i<5000; i++) badge.Update(state);
        var size = badge.ContentSize;
        Check(badge.Measures == 1 && size.Height > 0 && size.Width > 70 && !badge.IsHitTestVisible && !badge.Focusable,
            "5000 unchanged badge updates reuse one measured vector control");
        state.Configure(BadgeChoice.On | BadgeChoice.Park);
        badge.Update(state);
        Console.WriteLine($"LAYOUT count={badge.Measures} one={badge.ContentSize.Width} both={size.Width} calls={source.Calls}");
        Check(badge.Measures == 2 && badge.ContentSize.Width < size.Width && source.Calls == 1,
            "one icon selection needs no extra request");
        state.Configure(BadgeChoice.On);
        badge.Update(state);
        Check(!state.Enabled && !state.Scheduled && badge.ContentSize.Width == 0 && badge.Visibility == Visibility.Collapsed,
            "no selected indicators means no badge or poll");
        bool safe = true;
        foreach (double dpi in new[] {1,1.25,1.5,2})
        {
            var work = new Rect(-1920,-120,1920,1050);
            var a = new Rect(-1000,320,150,250);
            var b = new Rect(-876,320,150,250);
            var left = BadgePlan.Place(work,a,a,size,dpi,1,b,Rect.Empty);
            var right = BadgePlan.Place(work,b,b,size,dpi,0,a,left.Badge);
            safe &= !left.Badge.IsEmpty && !right.Badge.IsEmpty && !left.Badge.IntersectsWith(right.Badge) &&
                !left.Badge.IntersectsWith(a) && !right.Badge.IntersectsWith(b) &&
                left.Host.Contains(a) && right.Host.Contains(b) && left.Host.Bottom == a.Bottom && right.Host.Bottom == b.Bottom &&
                work.Contains(left.Badge) && work.Contains(right.Badge);
        }
        Check(safe, "close walkers at four DPIs have separate badges above weapon envelopes with unchanged feet");
        var edge = new Rect(0,0,800,600);
        var low = new Rect(10,2,110,148);
        var hidden = BadgePlan.Place(edge,low,low,size,1.5,0,Rect.Empty,Rect.Empty);
        Check(hidden.Host == low && hidden.Badge.IsEmpty, "insufficient space keeps the avatar unchanged and hides only the badge");
        var leftEdge = new Rect(1,170,110,148);
        var fit = BadgePlan.Place(edge,leftEdge,leftEdge,size,1.25,0,Rect.Empty,Rect.Empty);
        Check(!fit.Badge.IsEmpty && edge.Contains(fit.Badge), "badges stay on-screen at work-area margin");
        var frames = new Library().WalkSlots.Select(s => Sample.Make(s)).ToArray();
        var window = new WalkWindow(frames, 0, new Scene(new EnvironmentStub()));
        window.BindHomework(state);
        state.Configure(ShowBoth);
        window.Close();
        Check(window.Released, "unshown walk window detaches badge events and frames on close");
    }

    private static async Task CheckMovingRoutes()
    {
        using var group = new PetGroup(s => new SampleFeed(s.Violet), (f,i) => new Surface(f,i), encounters:new GreetingRoll(0));
        group.Configure(PetSpec.Samples(true), false, true);
        await Until(() => group.Pets.All(p => !p.Loading));
        var stage = new Patrol(group,true);
        var a = group.Pets[0].Actor;
        var b = group.Pets[1].Actor;
        stage.Tick();
        var first = a.Route;
        var platform = first.Platform;
        WalkStep step = new(Pose.At(3),null);
        void Place(Walker actor, Corridor route)
        {
            actor.Advance(route, default, step, false, 0, 1);
        }
        var moved = new Corridor(platform, -770,-90,100,1.25);
        var prior = new Corridor(platform, -1430,-760,100,1.25);
        Place(b,prior);
        Place(a,moved);
        // Deliberately inject close positions while timers straddle a move. These
        // incompatible spans used to produce an inverted Clamp range.
        a.X = -765;
        b.X = -762;
        group.Space.Evaluate(a, 1);
        group.Space.Evaluate(b, 1);
        Check(group.Space.Count == 0 && !group.Space.Reacting, "same HWND and top with stale horizontal bounds cannot accidentally greet or throw");
        Place(a,prior with { Right = prior.Right + 48 });
        a.X = b.X = -1050;
        group.Space.Evaluate(b, 2);
        Check(group.Space.Count == 0, "one-tick resize mismatch suppresses collision even on overlapping ranges");
        var narrow = new Corridor(platform, -1050,-1000,40,1.25);
        Place(a,narrow);
        Place(b,narrow);
        Check(narrow.Clamp(-1200) == narrow.Center && group.Space.Count == 0,
            "squeezed corridor never calls Clamp with inverted limits");
        Place(a,first);
        Place(b,first);
        a.X = b.X = first.Center;
        group.Space.Evaluate(a, 3);
        Check(group.Space.Count == 1, "meet once matching coordinates settle");
    }
}
