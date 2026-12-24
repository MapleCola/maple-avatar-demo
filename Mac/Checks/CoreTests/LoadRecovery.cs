using System.Diagnostics;

namespace Avatar;

internal static partial class Checks
{
    private sealed class RecoveryFeed(bool connected = false) : IPetFeed
    {
        public int DelayMs => 0;
        public bool PrepareSeat => connected;
        public bool PrepareExtras => connected;
        public readonly List<Slot> Reads = new();
        public Func<Slot, CancellationToken, Task<Frame>>? Respond;
        public Task<Frame> Read(Slot slot, CancellationToken ct)
        {
            Reads.Add(slot);
            return Respond?.Invoke(slot, ct) ?? Task.FromResult(Sample.Make(slot));
        }
        public void Dispose() {}
    }

    // Use the same session Retry command as the app's error strip. SetWalk(true)
    // is a different command and used to hide the cold-start regression.
    private static void CheckLoadRecovery()
    {
        var previous = SynchronizationContext.Current;
        var queue = new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var clock = new Clock();
            PetGroup Start(RecoveryFeed feed, bool walk = true)
            {
                var group = new PetGroup(feeds: _ => feed, windows: (_, _) => new HomeSurface(),
                    scheduleFactory: _ => new ScheduleStub(), time: clock);
                group.Configure(PetSpec.Samples(false), false, walk);
                return group;
            }
            void Drain(PetSession p)
            {
                var watch = Stopwatch.StartNew();
                while (p.Loading || p.Homework.Loading)
                {
                    if (watch.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("loader stalled");
                    queue.Pump();
                    Thread.Yield();
                }
            }
            // Match the connected feed's preload order with local artwork only.
            // An accidental automatic retry would succeed and fail the first assertion.
            static RecoveryFeed FailOnce(Func<Slot, bool> matches, Problem problem)
            {
                bool failed = false;
                return new RecoveryFeed(connected: true) { Respond = (s, _) =>
                {
                    if (failed || !matches(s)) return Task.FromResult(Sample.Make(s));
                    failed = true;
                    return Task.FromException<Frame>(new LoadError("offline", problem));
                }};
            }
            foreach (bool detail in new[] {false, true})
            foreach (var problem in new[] {Problem.Account, Problem.Connection, Problem.Limit, Problem.Invalid})
            {
                var feed = new RecoveryFeed();
                int failures = problem == Problem.Connection ? 3 : 1;
                feed.Respond = (s,_) => feed.Reads.Count <= failures
                    ? Task.FromException<Frame>(new LoadError("offline", problem)) : Task.FromResult(Sample.Make(s));
                using var group = Start(feed);
                var pet = group.Current;
                pet.Detail(detail);
                Drain(pet);
                Check(!pet.Walking && (pet.Failure ?? pet.WalkError) != null,
                    $"walk reports initial failure {problem}, details={detail}");
                pet.Retry();
                Drain(pet);
                Check(pet.Walking && pet.WantsWalk && pet.Failure == null && pet.WalkError == null &&
                    pet.Library.Loaded == 7 && feed.Reads.Count == 7 + failures,
                    $"retry restores walk, no extra reads {problem}, details={detail}");
            }

            var broken = new RecoveryFeed { Respond = (_,_) =>
                Task.FromException<Frame>(new LoadError("offline", Problem.Connection)) };
            using (var group = Start(broken, false))
            {
                var stopped = group.Current;
                stopped.Detail(true);
                Drain(stopped);
                broken.Respond = null;
                stopped.Retry();
                Drain(stopped);
                Check(!stopped.Walking && !stopped.WantsWalk && stopped.Portrait != null &&
                    stopped.Library.Loaded == 1, "portrait-only retry never starts a stopped walk");
            }

            foreach (var problem in new[] {Problem.Connection, Problem.Limit})
            foreach (int motion in new[] {7, 4})
            {
                var feed = FailOnce(s => s.Motion.Id == motion && s.Emotion == "E00", problem);
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                var target = pet.Library.Groups[motion][0];
                if (motion == 4) pet.Actor.Life.PrepareMore?.Invoke();
                Drain(pet);
                string label = $"{target.Code}, {problem}";
                Check(pet.Walking && pet.Library.Failed == 1 && target.Error != null &&
                    feed.Reads.Count(s => s == target) == 1, $"optional pose shows Retry, {label}");
                int reads = feed.Reads.Count;
                clock.Now = clock.Now.AddMinutes(2);
                pet.Actor.Life.PrepareMore?.Invoke();
                Drain(pet);
                Check(feed.Reads.Count == reads, $"optional pose waits for the button, {label}");
                pet.Retry();
                Drain(pet);
                Check(pet.Walking && pet.Library.Failed == 0 && pet.ExpressionError == null &&
                    pet.Rest.Sitting != null && target.Frame != null && feed.Reads.Count(s => s == target) == 2 &&
                    pet.Library.WalkSlots.All(w => feed.Reads.Count(s => s == w) == 1),
                    $"button restores the missing pose and keeps the walk cache, {label}");
            }
            {
                var feed = new RecoveryFeed(connected: true);
                var pending = new TaskCompletionSource<Frame>();
                CancellationToken token = default;
                feed.Respond = (s, ct) =>
                {
                    if (s.Motion.Id != 7 || s.Emotion != "E00") return Task.FromResult(Sample.Make(s));
                    token = ct;
                    return pending.Task;
                };
                using var group = Start(feed);
                var pet = group.Current;
                var seat = pet.Rest.Seat;
                queue.Pump();
                Check(pet.Walking && pet.Loading && feed.Reads[^1] == seat, "seat preload is in flight");
                pet.SetWalk(false);
                feed.Respond = null;
                queue.Pump();
                Check(token.IsCancellationRequested && !pet.Walking && !pet.Loading && seat.Pending &&
                    feed.Reads.Count(s => s == seat) == 1, "stopping cancels the seat without restarting");
                pet.SetWalk(true);
                Drain(pet);
                var seated = pet.Rest.Sitting;
                pending.SetResult(Sample.Make(seat, true));
                queue.Pump();
                Check(pet.Walking && seated != null && pet.Rest.Sitting == seated &&
                    feed.Reads.Count(s => s == seat) == 2 && pet.Library.Failed == 0,
                    "explicit restart restores the seat once and ignores its late cancelled result");
            }
            foreach (var problem in new[] {Problem.Connection, Problem.Limit, Problem.Account})
            foreach (string emotion in new[] {"E02.0", "E01.0", "E06.0"})
            foreach (bool rest in new[] {false, true})
            {
                var feed = FailOnce(s => s.Emotion == emotion, problem);
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                string label = $"{emotion}, {problem}, rest={rest}";
                Check(pet.Walking && pet.Rest.Blocked && pet.ExpressionError != null &&
                    feed.Reads.Count(s => s.Emotion == emotion) == 1, $"ambient expression pauses, {label}");
                var target = feed.Reads.Single(s => s.Emotion == emotion);
                void Demand()
                {
                    if (rest) pet.SetRest(true);
                    else pet.Actor.Life.PrepareMore?.Invoke();
                    Drain(pet);
                    if (rest) pet.SetRest(false);
                }
                int reads = feed.Reads.Count;
                clock.Now = clock.Now.AddSeconds(problem == Problem.Connection ? 4 : 59);
                Demand();
                clock.Now = clock.Now.AddSeconds(1);
                queue.Pump();
                Check(feed.Reads.Count == reads && pet.Rest.Blocked,
                    $"early demand and elapsed time alone do not retry, {label}");
                Demand();
                Demand();
                Check(pet.Walking && !pet.Rest.Blocked && pet.ExpressionError == null &&
                    target.Frame != null && feed.Reads.Count(s => s == target) == 2 &&
                    feed.Reads.Count(s => s == pet.Rest.Seat) == 1,
                    $"fresh demand restores and reuses the expression without a tap, {label}");
            }
            foreach (var problem in new[] {Problem.Connection, Problem.Limit})
            foreach (bool manual in new[] {false, true})
            {
                var feed = new RecoveryFeed();
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                pet.Actor.Trait = Temper.Lively;
                pet.Actor.Options = new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
                feed.Respond = (_,_) => Task.FromException<Frame>(new LoadError("offline", problem));
                pet.Actor.Tap(0,1);
                Drain(pet);
                var failedTap = feed.Reads[^1];
                pet.Greetings.Release();
                Check(pet.Walking && pet.Failure == null && pet.ExpressionError != null && feed.Reads.Count == 8,
                    $"failed expression pauses extra reads only, {problem}, manual={manual}");
                int wait = problem == Problem.Limit ? 60 : 5;
                clock.Now = clock.Now.AddSeconds(wait - 1);
                feed.Respond = null;
                for (int i = 0; i < 20; i++) pet.Actor.Tap(0, 2 + i * .1);
                Drain(pet);
                Check(feed.Reads.Count == 8 && pet.ExpressionError != null, "rapid taps respect face backoff");
                pet.Greetings.Release();
                if (manual) pet.Retry();
                else
                {
                    clock.Now = clock.Now.AddSeconds(1);
                    pet.Actor.Tap(0,6);
                }
                Drain(pet);
                pet.Actor.Tap(0,9);
                Drain(pet);
                Check(failedTap.Frame != null && pet.ExpressionError == null && pet.Walking &&
                    feed.Reads.Count == 9 && feed.Reads[^1] == failedTap && pet.Greetings.Current == failedTap.Frame,
                    $"one recovered face read, then cache hit, {problem}, manual={manual}");
            }
            {
                var feed = new RecoveryFeed(connected: true);
                feed.Respond = (s, _) => Task.FromResult(Sample.Make(
                    s.Emotion is "E01.0" or "E02.0" or "E05.0" ? new Slot(Motion.All[0], 0) : s));
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                var unchanged = feed.Reads.Where(s => s.Emotion is "E01.0" or "E02.0" or "E05.0").ToArray();
                pet.Actor.Trait = Temper.Lively;
                pet.Actor.Tap(0, 1);
                pet.Retry();
                pet.Actor.Life.PrepareMore?.Invoke();
                Drain(pet);
                Check(unchanged.Length == 3 && unchanged.All(s => s.Duplicate != null && !s.Pending &&
                    s.Error == null && s.Frame == null && feed.Reads.Count(t => t == s) == 1) &&
                    pet.ExpressionError == null && pet.Library.Failed == 0 && pet.Rest.Sitting != null,
                    "three separately decoded neutral faces are not re-requested or counted as errors");
            }
            {
                var feed = new RecoveryFeed();
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                pet.Actor.Trait = Temper.Steady;
                pet.Actor.Tap(0,1);
                Drain(pet);
                var cached = pet.Greetings.Current;
                var area = new DesktopArea(new System.Windows.Rect(0,0,1600,830),1);
                var path = WalkTrack.Place(area,new System.Windows.Rect(120,108,68,92),0,out _);
                var route = Corridor.For(area,path,false);
                pet.Actor.Advance(route,path,default,false,.05,1.1);
                Check(pet.Actor.Advance(route,path,default,false,.05,1.5).Extra==cached,
                    "record the expression actually played before another tap");
                pet.Actor.Trait = Temper.Lively;
                feed.Respond = (_,_) => Task.FromException<Frame>(new LoadError("offline", Problem.Connection));
                pet.Actor.Tap(0,4);
                Drain(pet);
                var failedTap = feed.Reads[^1];
                var pending = new TaskCompletionSource<Frame>();
                feed.Respond = (_,_) => pending.Task;
                clock.Now = clock.Now.AddSeconds(5);
                pet.Actor.Trait = Temper.Steady;
                pet.Actor.Tap(0,10);
                queue.Pump();
                Check(pet.Loading && cached != null && pet.Greetings.Current == cached &&
                    pet.Greetings.Next == null && feed.Reads[^1] == failedTap,
                    "cached face plays immediately during background recovery of a different one");
                for (int i = 0; i < 20; i++) pet.Retry();
                pending.SetResult(Sample.Make(failedTap));
                Drain(pet);
                Check(failedTap.Frame != null && pet.Greetings.Current == cached &&
                    pet.ExpressionError == null && feed.Reads.Count == 10,
                    "repeat presses during one in-flight retry never duplicate a read");
            }
            {
                var feed = new RecoveryFeed();
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                feed.Respond = (_,_) => Task.FromResult(pet.Portrait!);
                pet.Actor.Trait = Temper.Lively;
                pet.Actor.Tap(0,1);
                Drain(pet);
                var neutral = feed.Reads[^1];
                pet.Retry();
                Drain(pet);
                Check(pet.Walking && pet.ExpressionError == null && neutral.Frame == null && neutral.Error == null &&
                    !neutral.Pending && neutral.Duplicate != null && feed.Reads.Count == 8,
                    "a visually unchanged expression is neither a retryable failure nor a new picture");
                pet.Actor.Tap(0,6);
                Drain(pet);
                Check(feed.Reads.Count==9 && feed.Reads[^1]!=neutral && feed.Reads[^1].Duplicate!=null,
                    "a later tap can try another expression without re-requesting the neutral one");
            }
            {
                var feed = new RecoveryFeed();
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                feed.Respond = (slot,_) => slot.Emotion == "E06.0"
                    ? Task.FromException<Frame>(new LoadError("offline", Problem.Connection))
                    : Task.FromResult(Sample.Make(slot));
                pet.SetRest(true);
                Drain(pet);
                Check(pet.Rest.Blocked && pet.ExpressionError != null && pet.Rest.Sitting != null,
                    "seat remains usable after a temporary blink failure");
                feed.Respond = null;
                pet.Retry();
                Drain(pet);
                Check(!pet.Rest.Blocked && pet.ExpressionError == null &&
                    pet.Rest.Expressions.All(e => e.Frame != null) && feed.Reads.Count(s => s == pet.Rest.Seat) == 1,
                    "blink resumes without reloading the seated pose");
            }
            {
                var feed = new RecoveryFeed();
                using var group = Start(feed);
                var pet = group.Current;
                Drain(pet);
                pet.Actor.Trait = Temper.Lively;
                feed.Respond = (_,_) => Task.FromException<Frame>(new LoadError("offline", Problem.Connection));
                pet.Actor.Tap(0,1);
                Drain(pet);
                var interrupted = feed.Reads[^1];
                pet.SetWalk(false);
                feed.Respond = null;
                pet.Retry();
                Drain(pet);
                Check(!pet.Walking && !pet.WantsWalk && feed.Reads.Count == 8, "face retry respects explicit stop");
                var pending = new TaskCompletionSource<Frame>();
                CancellationToken token = default;
                feed.Respond = (_,ct) => { token = ct; return pending.Task; };
                pet.SetWalk(true);
                queue.Pump();
                var request = feed.Reads[^1];
                Check(request == interrupted && pet.Loading, "restarting resumes the one pending face");
                feed.Respond = null;
                group.Configure([new PetSpec(null, true)], false, true);
                pending.SetResult(Sample.Make(request));
                Drain(group.Current);
                queue.Pump();
                Check(token.IsCancellationRequested && request.Frame == null && group.Current.Walking &&
                    group.Current.ExpressionError == null && group.Current.Library.Loaded == 7,
                    "a late face retry cannot affect a replacement");
            }
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
}
