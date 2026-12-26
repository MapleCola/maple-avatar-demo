using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Avatar;

// One object per character. The app and the context menu share the last snapshot,
// a single request and one wake-up timer on the same UI dispatcher.
internal sealed partial class Homework : IDisposable
{
    private readonly IScheduleSource source;
    private readonly TimeProvider clock;
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private CancellationTokenSource? owner;
    private DateTimeOffset due, earliest, blockedUntil;
    private DateTimeOffset? received;
    private DateOnly period, reported, celebrated, weeklyCelebration;
    private bool editing, menu, disposed, failed, canRefresh;
    private ProgressLine[]? last, observed;
    private bool Active => !disposed && (editing || menu);

    public bool Loading => owner != null;
    public bool CanRefresh => Active && !Loading && clock.GetUtcNow() >= earliest;
    public bool Sample { get; }
    public bool HasRemaining { get; private set; }
    public bool AllDone { get; private set; }
    public bool CelebrationValid { get; private set; }

    // Reconfirming an account establishes a new observation baseline. Keep
    // cached rows, in-flight requests, rate limits and de-duplication history.
    internal void Reconnected()
    {
        observed = null;
        CelebrationValid = false;
    }
    public IReadOnlyList<ProgressLine> Rows { get; private set; } = SchedulerParser.Empty("아직 조회하지 않았습니다.", "조회 전");
    public string Status { get; private set; } = "조회 전";
    public bool Scheduled => timer.IsEnabled;
    public bool Released => disposed && !Loading && !Scheduled && Changed == null && Completed == null;
    public event Action? Changed;
    public event Action? Completed;

    public Homework(IScheduleSource source, bool sample, TimeProvider? time = null)
    {
        this.source = source;
        Sample = sample;
        clock = time ?? TimeProvider.System;
        timer.Tick += OnTick;
    }

    public void Edit(bool visible) => Watch(ref editing, visible);
    public void Menu(bool visible) => Watch(ref menu, visible);

    private void Watch(ref bool watcher, bool visible)
    {
        if (disposed || watcher == visible) return;
        watcher = visible;
        if (!Active)
        {
            timer.Stop();
            Cancel();
            Status = IdleStatus(clock.GetUtcNow());
            if (received == null && !failed) Rows = SchedulerParser.Empty("아직 조회하지 않았습니다.", "조회 전");
            Notify();
            return;
        }
        // Switching between surfaces with a fresh snapshot does not restart the TTL.
        Pulse();
    }

    private string LastRead => received == null ? "조회 전"
        : $"최근 조회 {KoreanCalendar.Local(received.Value):MM.dd HH:mm} KST";
    private string WithTime(string label) => received == null ? label : $"{label} · {LastRead}";
    private string IdleStatus(DateTimeOffset now)
    {
        if (failed) return WithTime(now < blockedUntil ? "호출 한도 도달" : "갱신 실패");
        if (received == null) return now < earliest ? $"재조회 대기 · {KoreanCalendar.Local(earliest):HH:mm:ss} KST" : "조회 전";
        if (last == null) return WithTime("기록 없음");
        return reported == KoreanCalendar.Day(now) && now - received < TimeSpan.FromMinutes(10)
            ? LastRead : WithTime("이전 기록");
    }

    private void Notify()
    {
        canRefresh = CanRefresh;
        Changed?.Invoke();
    }

    private void OnTick(object? sender, EventArgs e) => Pulse();

    public bool Pulse(bool manual = false)
    {
        if (!Active) return false;
        var now = clock.GetUtcNow();
        var today = KoreanCalendar.Day(now);
        bool reset = period != today;
        if (reset)
        {
            // A prior-day reply, including one sent shortly before KST midnight,
            // cannot count against a new period. API throttles survive a reset.
            period = today;
            Cancel();
            observed = null;
            due = earliest = blockedUntil > now ? blockedUntil : now;
            Describe(today);
            if (now < blockedUntil) Status = IdleStatus(now);
        }
        if (Loading || now < earliest || (!manual && now < due))
        {
            Arm(now);
            if (reset || canRefresh != CanRefresh) Notify();
            return false;
        }
        if (received == null) Rows = SchedulerParser.Empty("숙제를 조회하고 있습니다.", "조회 중");
        else if (now - received >= TimeSpan.FromMinutes(10))
            Describe(today, stale: true);
        var request = owner = new CancellationTokenSource();
        Status = WithTime("갱신 중");
        Arm(now);
        _ = Fetch(request, today);
        Notify();
        return true;
    }

    private void Arm(DateTimeOffset now)
    {
        if (!Active) return;
        var deadline = KoreanCalendar.MidnightAfter(now);
        if (!Loading)
        {
            var next = earliest > now ? earliest : due;
            if (next > now && next < deadline) deadline = next;
        }
        timer.Stop();
        timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp((deadline - now).TotalMilliseconds, 100, 60000));
        timer.Start();
    }

    private async Task Fetch(CancellationTokenSource request, DateOnly requestedDay)
    {
        var ct = request.Token;
        bool celebrate = false;
        try
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            var sentAt = clock.GetUtcNow();
            if (KoreanCalendar.Day(sentAt) != requestedDay) return;
            if (!Sample) earliest = sentAt.AddSeconds(30);
            var result = await source.Read(ct);
            if (request != owner || ct.IsCancellationRequested) return;
            var now = clock.GetUtcNow();
            if (KoreanCalendar.Day(now) != requestedDay) return;
            var day = result.ReportDay ?? requestedDay;
            if (day > requestedDay) throw new FormatException();
            last = result.Lines;
            ReplyRevision++;
            replyOwner = result.ReplyOwner;
            replyDate = result.ReportDay;
            received = now;
            reported = day;
            failed = false;
            due = now.AddMinutes(10);
            Describe(requestedDay);
            Status = IdleStatus(now);
            celebrate = Observe();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (request != owner || ct.IsCancellationRequested) return;
            var now = clock.GetUtcNow();
            failed = true;
            observed = null;
            bool limited = error is LoadError { Kind: Problem.Limit };
            due = now.AddMinutes(limited ? 10 : 2);
            if (limited) blockedUntil = earliest = due;
            Describe(KoreanCalendar.Day(now));
            Status = IdleStatus(now);
        }
        finally
        {
            request.Dispose();
            if (owner == request)
            {
                owner = null;
                var now = clock.GetUtcNow();
                if (KoreanCalendar.Day(now) != requestedDay) Pulse();
                else
                {
                    Arm(now);
                    Notify();
                    if (celebrate && Active && AllDone) Completed?.Invoke();
                }
            }
        }
    }

    private void Describe(DateOnly today, bool stale = false)
    {
        HasRemaining = AllDone = false;
        if (last == null)
        {
            CelebrationValid = false;
            Rows = failed ? SchedulerParser.Empty("조회하지 못했습니다.", "조회 실패")
                : SchedulerParser.Empty("확인 가능한 기록이 없습니다.");
            return;
        }
        if (reported == today && !failed && !stale)
        {
            Rows = last;
            HasRemaining = last.Any(x => x.Kind == ProgressKind.Pending);
            AllDone = last.Any(x => x.Kind == ProgressKind.Done) &&
                last.All(x => x.Kind is ProgressKind.None or ProgressKind.Done);
            return;
        }
        CelebrationValid = false;
        // Yesterday's value can be shown *as history* for a still-current week
        // only. Daily values and the previous week's counts never carry forward.
        Rows = last.Select((row, i) =>
        {
            bool retain = reported <= today && (reported == today || SchedulerParser.Weekly(i) &&
                reported >= KoreanCalendar.Thursday(today));
            if (!retain || row.Kind == ProgressKind.Unknown)
                return new ProgressLine(row.Title, ProgressKind.Unknown, "기록 없음",
                    retain ? "조회하지 못했습니다." : "새 기간의 기록이 없습니다.");
            return new ProgressLine(row.Title, ProgressKind.Old, "이전 · " + row.Summary,
                $"이전 기록 · {reported:yyyy-MM-dd}\n{row.Detail}");
        }).ToArray();
    }

    // Only a directly observed, complete transition for the *same registered set*
    // can celebrate. A changed roster, stale/unknown data or an intervening error
    // breaks the chain. Reopening a view never synthesizes a transition.
    private bool Observe()
    {
        var prior = observed;
        observed = (AllDone || HasRemaining) && last!.All(r => r.Kind != ProgressKind.Unknown) ? last : null;
        if (!AllDone || prior == null || prior.Length != Rows.Count ||
            !prior.Select(r => r.Key).SequenceEqual(Rows.Select(r => r.Key)))
            return CelebrationValid = false;
        if (!prior.Any(r => r.Kind == ProgressKind.Pending)) return false;
        if (celebrated == period) return false;
        if (Rows[1].Kind == ProgressKind.None && Rows[2].Kind == ProgressKind.None)
        {
            var week = KoreanCalendar.Thursday(period);
            if (weeklyCelebration == week) return false;
            weeklyCelebration = week;
        }
        celebrated = period;
        CelebrationValid = true;
        return true;
    }

    internal bool DemoComplete()
    {
        if (!Sample || !Active || Loading || source is not SchedulerSource samples) return false;
        samples.CompleteSample = true;
        return Pulse(true);
    }

    private void Cancel()
    {
        var prior = owner;
        owner = null;
        prior?.Cancel();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Changed = Completed = null;
        timer.Tick -= OnTick;
        timer.Stop();
        Cancel();
        last = observed = null;
        HasRemaining = AllDone = CelebrationValid = false;
        Rows = SchedulerParser.Empty("연결이 종료됐습니다.");
        Status = "";
        source.Dispose();
    }
}
