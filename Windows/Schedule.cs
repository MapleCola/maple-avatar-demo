using System;
using System.Globalization;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

[Flags]
internal enum BadgeChoice { None = 0, On = 1, Boss = 2, Park = 4, Both = Boss | Park }
internal enum ProgressScope { Unconfirmed, Character, World }
internal enum ProgressKind { Unknown, Fresh, Old, Ambiguous }
internal readonly record struct Tally(int Done, int Limit)
{
    public override string ToString() => $"{Done}/{Limit}";
}
internal readonly record struct ProgressItem(Tally? Number, ProgressScope Scope = ProgressScope.Unconfirmed,
    string? Note = null);
internal readonly record struct ScheduleData(ProgressItem Boss, ProgressItem Park, DateOnly? ReportDay = null);

internal static class KoreanCalendar
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(9);
    public static DateTimeOffset Local(DateTimeOffset instant) => instant.ToOffset(Offset);
    public static DateOnly Day(DateTimeOffset instant) => DateOnly.FromDateTime(Local(instant).DateTime);
    public static DateOnly Thursday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 3) % 7));
    public static DateTimeOffset MidnightAfter(DateTimeOffset instant) =>
        new(Local(instant).Date.AddDays(1), Offset);
}

internal static class SchedulerParser
{
    private static string? Text(JsonElement obj, string field) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(field, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;

    private static int? Number(JsonElement obj, string key)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(key, out var field)) return null;
        if (field.ValueKind == JsonValueKind.Number && field.TryGetInt32(out int n)) return n;
        if (field.ValueKind == JsonValueKind.String &&
            int.TryParse(field.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out n)) return n;
        return null;
    }

    private static Tally? Counts(JsonElement obj, string count, string max)
    {
        var number = Number(obj, count);
        var limit = Number(obj, max);
        return number is >= 0 && limit is > 0 && number <= limit ? new(number.Value, limit.Value) : null;
    }

    private static ProgressScope? NormalPark(string? name) => name?.Trim() switch
    {
        "몬스터파크" or "일반 몬스터파크" or "몬스터파크(일반)" or "몬스터파크 (일반)" => ProgressScope.Unconfirmed,
        // Only a literal, explicit label can attest a scope. No inference from a limit or a world name.
        "몬스터파크(월드)" or "몬스터파크 (월드)" => ProgressScope.World,
        "몬스터파크(캐릭터)" or "몬스터파크 (캐릭터)" => ProgressScope.Character,
        _ => null
    };

    public static ScheduleData Parse(byte[] data)
    {
        if (data.Length == 0) return default;
        using var json = JsonDocument.Parse(data);
        var root = json.RootElement;
        if (root.ValueKind == JsonValueKind.Null) return default;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
        DateOnly? day = null;
        if (root.TryGetProperty("date", out var date) && date.ValueKind != JsonValueKind.Null)
        {
            string? value = Text(root, "date");
            if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                day = d;
            else if (value?.Contains('T') == true && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal, out var instant)) day = KoreanCalendar.Day(instant);
            else throw new JsonException();
        }

        var total = Counts(root, "weekly_boss_clear_count", "weekly_boss_clear_limit_count");
        bool pending = false, complete = false;
        if (root.TryGetProperty("boss_contents", out var bosses) && bosses.ValueKind == JsonValueKind.Array)
            foreach (var boss in bosses.EnumerateArray())
            {
                string? done = Text(boss, "complete_flag");
                pending |= Text(boss, "registration_flag") == "true" && done == "false";
                complete |= done == "true";
            }
        string? note = (pending, complete) switch
        {
            (true, true) => "등록 후 미완료와 완료 항목이 모두 있습니다.",
            (true, false) => "등록했지만 아직 완료하지 않은 항목이 있습니다.",
            (false, true) => "완료된 항목이 있습니다.",
            _ => null
        };
        var weekly = new ProgressItem(total, ProgressScope.Character, note);
        ProgressItem park = default;
        int matches = 0;
        if (root.TryGetProperty("daily_contents", out var daily) && daily.ValueKind == JsonValueKind.Array)
            foreach (var content in daily.EnumerateArray())
            {
                if (Text(content, "type") != "contents" || NormalPark(Text(content, "content_name")) is not { } scope) continue;
                var counts = Counts(content, "now_count", "max_count");
                if (++matches == 1) park = new(counts, scope);
                else
                {
                    // Never add two rows or prefer a personal count over a world count.
                    string label = "여러 기록이 있어 합산하지 않았습니다.";
                    if (park.Number != null && counts != null) label += $" 원값 {park.Number}, {counts}";
                    park = new(null, ProgressScope.Unconfirmed, label);
                    break;
                }
            }
        return new(weekly, park, day);
    }
}

internal interface IScheduleSource : IDisposable
{
    Task<ScheduleData> Read(CancellationToken token);
}

internal sealed class SchedulerSource(PetSpec spec, Nexon? injected = null) : IScheduleSource
{
    private Nexon? client = injected;
    public Task<ScheduleData> Read(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (spec.Character is { } real) return (client ??= new Nexon()).ReadScheduler(real, token);
        // These are artificial examples, not account records.
        return Task.FromResult(spec.Violet
            ? new ScheduleData(new(new(0, 8), ProgressScope.Character), new(new(3, 14), ProgressScope.World))
            : new ScheduleData(new(new(7, 12), ProgressScope.Character), new(new(0, 7), ProgressScope.Character)));
    }
    public void Dispose() => client?.Dispose();
}
