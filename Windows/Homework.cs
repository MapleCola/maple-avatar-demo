using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Avatar;

internal readonly record struct ProgressLine(ProgressKind Kind, string Badge, string Detail)
{
    public static readonly ProgressLine Empty = new(ProgressKind.Unknown, "확인 전", "확인 전");
}

internal sealed class ProgressHistory(bool weekly)
{
    private ProgressItem item;
    private DateOnly day;
    private DateTimeOffset? received;
    private bool failed, missing;
    private string? note;

    public void Clear()
    {
        item = default;
        received = null;
        failed = missing = false;
        note = null;
    }

    public void Fail() => failed = true;

    public void Accept(ProgressItem value, DateOnly recordDay, DateTimeOffset time)
    {
        failed = false;
        note = value.Note;
        missing = value.Number == null;
        if (missing) return;
        item = value;
        day = recordDay;
        received = time;
    }

    public ProgressLine Describe(DateOnly today)
    {
        string extra = note == null ? "" : " · " + note;
        if (received == null || item.Number is not { } tally)
            return new(ProgressKind.Unknown, "확인 전", "확인 전" + extra);
        bool expired = day > today || (weekly ? KoreanCalendar.Thursday(day) != KoreanCalendar.Thursday(today) : day != today);
        string scope = weekly ? "" : item.Scope switch
        {
            ProgressScope.World => "월드 ",
            ProgressScope.Character => "개인 ",
            _ => "범위 미확인 "
        };
        string stamp = $"{day:yyyy-MM-dd} 기준 · {KoreanCalendar.Local(received.Value):MM-dd HH:mm} 조회";
        string detail = $"{scope}{tally} · {stamp}";
        if (expired || missing)
            return new(ProgressKind.Unknown, "확인 전", $"확인 전 · 이전 기록 {detail}" + extra);
        if (!weekly && item.Scope == ProgressScope.Unconfirmed)
            return new(ProgressKind.Ambiguous, "확인 전", $"확인 전 · {(failed ? "이전 기록 " : "")}{detail}" + extra);
        if (failed || day < today)
            return new(ProgressKind.Old, "오래됨", "오래된 값 · " + detail + extra);
        return new(ProgressKind.Fresh, scope + tally, detail + extra);
    }
}

// All mutable state belongs to a single character on its WPF dispatcher. No raw response cache.
internal sealed class Homework : IDisposable
{
    private readonly IScheduleSource source;
    private readonly Preferences preferences;
    private readonly string id;
    private readonly TimeProvider clock;
    private readonly ProgressHistory boss = new(true), park = new(false);
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private CancellationTokenSource? owner;
    private DateTimeOffset due, earliest, blockedUntil;
    private DateOnly period;
    private bool walking, editing, disposed, active;
    public BadgeChoice Choices { get; private set; }
    public bool Enabled => (Choices & BadgeChoice.On) != 0 && (Choices & BadgeChoice.Both) != 0;
    public bool Loading => owner != null;
    public bool Sample { get; }
    public ProgressLine Boss { get; private set; } = ProgressLine.Empty;
    public ProgressLine Park { get; private set; } = ProgressLine.Empty;
    public string Status { get; private set; } = "표시 꺼짐";
    public bool Scheduled => timer.IsEnabled;
    public bool Released => disposed && owner == null && !timer.IsEnabled && Changed == null;
    public event Action? Changed;

    public Homework(IScheduleSource source, Preferences preferences, string id, bool sample, TimeProvider? time = null)
    {
        this.source = source;
        this.preferences = preferences;
        this.id = id;
        Sample = sample;
        clock = time ?? TimeProvider.System;
        Choices = preferences.Choices(id);
        timer.Tick += OnTick;
    }

    public void Configure(BadgeChoice options)
    {
        if (disposed || Choices == options) return;
        preferences.SetChoices(id, options);
        Choices = options;
        Reconcile();
    }

    public void Walk(bool value) { walking = value; Reconcile(); }
    public void Edit(bool value) { editing = value; Reconcile(); }

    private void Reconcile()
    {
        if (disposed) return;
        if (!(Enabled && (walking || editing)))
        {
            active = false;
            Stop();
            Status = (Choices & BadgeChoice.On) == 0 ? "표시 꺼짐" : !Enabled ? "표시할 항목을 선택하세요." : "산책 대기 중";
            Changed?.Invoke();
            return;
        }
        if (!active)
        {
            active = true;
            period = KoreanCalendar.Day(clock.GetUtcNow());
            due = earliest;
            Status = "다음 조회 대기 중";
        }
        Pulse();
        Changed?.Invoke();
    }

    private void OnTick(object? sender, EventArgs e) => Pulse();

    public bool Pulse(bool manual = false)
    {
        if (disposed || !active) return false;
        var now = clock.GetUtcNow();
        var today = KoreanCalendar.Day(now);
        if (period != today)
        {
            period = today;
            // A pre-midnight request must not be mistaken for a post-reset sample.
            Cancel();
            due = earliest = blockedUntil > now ? blockedUntil : now;
            Notify(now);
        }
        if (owner != null || now < earliest || (!manual && now < due))
        {
            Arm(now);
            return false;
        }
        earliest = now.AddSeconds(30);
        owner = new CancellationTokenSource();
        Status = "갱신 중…";
        var request = owner;
        Arm(now);
        Changed?.Invoke();
        _ = Fetch(request, today);
        return true;
    }

    private void Arm(DateTimeOffset now)
    {
        if (!active || disposed) return;
        // Wake on a reset even if the regular ten-minute refresh is not due.
        var delay = KoreanCalendar.MidnightAfter(now) - now;
        if (owner == null && due > now && due - now < delay) delay = due - now;
        timer.Interval = TimeSpan.FromMilliseconds(Math.Clamp(delay.TotalMilliseconds, 100, 60000));
        timer.Start();
    }

    private async Task Fetch(CancellationTokenSource request, DateOnly requestedDay)
    {
        var ct = request.Token;
        try
        {
            await Task.Yield();
            ct.ThrowIfCancellationRequested();
            var result = await source.Read(ct);
            if (owner != request || ct.IsCancellationRequested) return;
            var now = clock.GetUtcNow();
            if (KoreanCalendar.Day(now) != requestedDay) return;
            var day = result.ReportDay ?? requestedDay;
            if (day > requestedDay) throw new FormatException();
            boss.Accept(result.Boss, day, now);
            park.Accept(result.Park, day, now);
            due = now.AddMinutes(10);
            Status = result.Boss.Number == null && result.Park.Number == null
                ? "확인 가능한 기록 없음 · 미접속일 수 있습니다."
                : day != requestedDay ? "지난 날짜의 기록입니다." : $"최근 조회 {KoreanCalendar.Local(now):HH:mm} KST";
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            if (owner != request || ct.IsCancellationRequested) return;
            boss.Fail();
            park.Fail();
            bool limited = error is LoadError { Kind: Problem.Limit };
            due = clock.GetUtcNow().AddMinutes(limited ? 10 : 2);
            if (limited) blockedUntil = earliest = due;
            Status = limited ? "호출 한도 도달 · 10분 뒤 재시도" : "갱신 실패 · 2분 뒤 재시도";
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
                    Notify(now);
                }
            }
        }
    }

    private void Notify(DateTimeOffset now)
    {
        var day = KoreanCalendar.Day(now);
        Boss = boss.Describe(day);
        Park = park.Describe(day);
        Changed?.Invoke();
    }

    private void Cancel()
    {
        var prior = owner;
        owner = null;
        prior?.Cancel();
    }

    private void Stop()
    {
        timer.Stop();
        if (Sample) earliest = default;
        Cancel();
        boss.Clear();
        park.Clear();
        Boss = Park = ProgressLine.Empty;
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Changed = null;
        timer.Tick -= OnTick;
        Stop();
        Status = "";
        source.Dispose();
    }
}
