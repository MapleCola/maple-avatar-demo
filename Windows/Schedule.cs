using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

internal enum ProgressKind { Unknown, Pending, Done, None, Old }

// Only display fields are public. Target keys do not depend on the displayed
// progress, the order of the entries or how many fit in the detail panel.
internal sealed record ProgressItem(string Name, string Difficulty, string Tone,
    string Value = "", string Detail = "", int? Current = null, int? Maximum = null,
    bool UnscopedCount = false);

internal readonly record struct ProgressLine
{
    public string Title { get; }
    public string Label => Kind switch
    {
        ProgressKind.Done => "완료",
        ProgressKind.Pending => "진행 중",
        ProgressKind.None => "대상 없음",
        _ => "확인 불가"
    };
    public string Tone => Kind switch
    {
        ProgressKind.Done => "done",
        ProgressKind.Pending => "pending",
        ProgressKind.None => "none",
        ProgressKind.Old => "old",
        _ => "unknown"
    };
    public string Summary { get; }
    public string Detail { get; }
    private readonly ProgressItem[]? items;
    private readonly string? note;
    public ProgressItem[] Items => items ?? [];
    public string Note => note ?? "";
    internal ProgressKind Kind { get; }
    internal string Key { get; }
    internal bool LiveDaily { get; init; }

    internal ProgressLine(string title, ProgressKind kind, string summary, string detail, string key = "",
        ProgressItem[]? items = null, string? note = null)
    {
        Title = title;
        Kind = kind;
        Summary = summary;
        // The desktop snapshot has a bounded size. Keep a long list readable without
        // allowing a malformed response to crowd out the other character.
        Detail = detail.Length <= 640 ? detail : detail[..(char.IsHighSurrogate(detail[639]) ? 639 : 640)] + "…";
        Key = key;
        const int limit = 96;
        if (items != null && items.Length > limit)
        {
            note += (string.IsNullOrEmpty(note) ? "" : "\n") + $"전체 {items.Length}개 중 {limit}개를 표시합니다.";
            items = items.OrderBy(i => i.Tone == "done").Take(limit).ToArray();
        }
        this.items = items;
        this.note = note;
    }
}

internal readonly record struct ScheduleData(ProgressLine[]? Lines, DateOnly? ReportDay = null)
{
    internal object? ReplyOwner {get;init;}
}

internal static class KoreanCalendar
{
    private static readonly TimeSpan Offset = TimeSpan.FromHours(9);
    public static DateTimeOffset Local(DateTimeOffset instant) => instant.ToOffset(Offset);
    public static DateOnly Day(DateTimeOffset instant) => DateOnly.FromDateTime(Local(instant).DateTime);
    public static DateOnly Thursday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 3) % 7));
    public static DateTimeOffset MidnightAfter(DateTimeOffset instant) =>
        new(Local(instant).Date.AddDays(1), Offset);
}

// One /maplestory/v1/scheduler/character-state response per character. Only explicit
// registrations, completion evidence and display labels leave the parser.
internal static class SchedulerParser
{
    private const string Boss = "주간 보스", Daily = "일일 퀘스트", Park = "몬스터파크",
        Culvert = "수로", Epic = "에픽던전";
    private static readonly string[] Titles = [Boss, Daily, Park, Culvert, Epic];
    internal static ProgressLine[] Empty(string message, string summary = "기록 없음") =>
        Titles.Select(t => Unknown(t, message, summary)).ToArray();
    internal static bool Weekly(int index) => index is 0 or 3 or 4;

    private static ProgressLine Unknown(string title, string detail, string summary = "기록 없음") =>
        new(title, ProgressKind.Unknown, summary, detail);
    private static ProgressLine None(string title, string? detail = null) =>
        new(title, ProgressKind.None, "등록 없음", detail ?? "등록한 항목이 없습니다.");
    private static string Tone(bool? done) => done switch { true => "done", false => "pending", _ => "unknown" };
    private static int? Count(long? value) => value is >= 0 and <= int.MaxValue ? (int)value : null;

    // TryGetProperty silently accepts the last value of a repeated property.
    // An ambiguous flag, count or entire list must not certify completion.
    private static bool Field(JsonElement obj, string field, out JsonElement value)
    {
        value = default;
        if (obj.ValueKind != JsonValueKind.Object) return false;
        foreach (var property in obj.EnumerateObject())
        {
            if (!property.NameEquals(field)) continue;
            if (value.ValueKind != JsonValueKind.Undefined) return false;
            value = property.Value;
        }
        return value.ValueKind != JsonValueKind.Undefined;
    }
    private static string? Text(JsonElement obj, string field)
    {
        if (!Field(obj, field, out var v) ||
            v.ValueKind != JsonValueKind.String) return null;
        var s = v.GetString()?.Trim();
        return s is { Length: > 0 and <= 96 } && !s.Any(char.IsControl) ? s : null;
    }
    private static bool? Flag(JsonElement obj, string field)
    {
        if (!Field(obj, field, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String => v.GetString() switch { "true" => true, "false" => false, _ => null },
            _ => null
        };
    }
    private static long? Number(JsonElement obj, string key)
    {
        if (!Field(obj, key, out var v)) return null;
        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt64(out long n) && n >= 0) return n;
        return v.ValueKind == JsonValueKind.String &&
            long.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out n) ? n : null;
    }
    private static string? Tally(long? done, long? total) =>
        done != null && total is > 0 && done <= total ? $"{done}/{total}" : null;
    private static JsonElement[]? List(JsonElement root, string field)
    {
        if (!Field(root, field, out var values) || values.ValueKind != JsonValueKind.Array ||
            values.GetArrayLength() > 512) return null;
        return values.EnumerateArray().ToArray();
    }

    private static ProgressLine Registered(JsonElement[]? list, string? bossLimit = null)
    {
        bool weekly = bossLimit != null;
        var title = weekly ? Boss : Daily;
        var suffix = weekly ? "\n" + bossLimit : "";
        if (list == null) return new(title, ProgressKind.Unknown, "기록 없음",
            "등록 목록을 확인할 수 없습니다." + suffix, note: bossLimit ?? "");
        var entries = new Dictionary<string, ProgressItem>(StringComparer.Ordinal);
        bool missing = false;
        foreach (var row in list)
        {
            var registered = Flag(row, "registration_flag");
            if (registered == false) continue;
            var type = weekly ? Text(row, "cycle") : Text(row, "type");
            if (weekly ? type is "bossDaily" or "bossMonthly" or "daily" or "monthly" or "일일" or "월간"
                       : type == "contents") continue;
            if ((weekly ? type is not ("bossWeekly" or "주간" or "weekly" or "Weekly") : type != "quest") ||
                Text(row, "content_name") is not { } name)
            {
                missing = true;
                continue;
            }
            var difficulty = weekly ? Text(row, "difficulty") : null;
            // Resolve conflicts in the complete registration set, before the 96-item display limit.
            var key = weekly ? name.Normalize() + "\u001e" + Checklist.BossDifficulty(difficulty ?? "")
                : Checklist.QuestKey(name);
            if (key.Length == 0) { missing = true; continue; }
            var state = weekly ? null : Text(row, "quest_state");
            bool? completed = weekly ? Flag(row, "complete_flag")
                : state switch { "2" => true, "1" => false, _ => null };
            // A boss can have no difficulty. A malformed or repeated field is different.
            bool invalidDifficulty = weekly && difficulty == null && row.TryGetProperty("difficulty", out var raw) &&
                (!Field(row, "difficulty", out _) || raw.ValueKind != JsonValueKind.Null &&
                 (raw.ValueKind != JsonValueKind.String || !string.IsNullOrWhiteSpace(raw.GetString())));
            string warning = entries.ContainsKey(key) ? "같은 항목의 기록이 여러 개입니다." :
                registered == null ? "등록 미확인" : invalidDifficulty ? "난이도 미확인" :
                state == "0" ? "게임 기록상 기타" : completed == null ? "진행 상태 미확인" : "";
            entries[key] = new(name, difficulty ?? "", warning == "" ? Tone(completed) : "unknown", Detail: warning);
        }
        if (entries.Count == 0 && !missing) return new(title, ProgressKind.None, "등록 없음",
            $"등록한 {title}가 없습니다." + suffix, note: bossLimit ?? "");
        var parts = new List<string>();
        if (bossLimit != null) parts.Add(bossLimit);
        static string Label(ProgressItem item) => item.Difficulty.Length == 0 ? item.Name : $"{item.Name} ({item.Difficulty})";
        var pending = entries.Values.Where(item => item.Tone == "pending").Select(Label).ToArray();
        var uncertain = entries.Values.Where(item => item.Tone == "unknown").Select(Label).ToArray();
        var done = entries.Values.Where(item => item.Tone == "done").Select(Label).ToArray();
        bool ambiguous = missing || uncertain.Length > 0;
        if (ambiguous) parts.Add("등록 또는 진행 상태를 확인할 수 없는 항목이 있습니다.");
        string note = string.Join("\n", parts);
        if (pending.Length > 0) parts.Add("남음  " + string.Join(", ", pending));
        if (uncertain.Length > 0) parts.Add("미확인  " + string.Join(", ", uncertain));
        if (done.Length > 0) parts.Add("완료  " + string.Join(", ", done));
        var kind = ambiguous ? ProgressKind.Unknown : pending.Length > 0 ? ProgressKind.Pending : ProgressKind.Done;
        var summary = missing ? "일부 미확인" : ambiguous ? $"완료 {done.Length} · 미확인 {uncertain.Length}" :
            $"등록 {done.Length}/{entries.Count}";
        return new(title, kind, summary, string.Join("\n", parts),
            ambiguous ? "" : string.Join("\u001f", entries.Keys.OrderBy(k => k, StringComparer.Ordinal)),
            entries.Values.ToArray(), note);
    }

    // Preserve the scope explicitly attached to the item. A 7 or 14 limit and
    // the selected character's world name do not establish a personal/world total.
    private static string? Scope(string name) => name switch
    {
        "몬스터파크" or "일반몬스터파크" or "몬스터파크(일반)" => "범위 미확인",
        "몬스터파크(월드)" or "몬스터파크[월드]" or "[월드]몬스터파크" => "월드",
        "몬스터파크(캐릭터)" or "몬스터파크[캐릭터]" or "[캐릭터]몬스터파크" or
            "몬스터파크(개인)" or "몬스터파크[개인]" or "[개인]몬스터파크" => "개인",
        _ => null
    };

    private static string? EpicName(string name)
    {
        if (name == Epic) return Epic;
        if (name.StartsWith(Epic, StringComparison.Ordinal))
            name = name[Epic.Length..].Trim(':', '：', '-', '(', ')', '[', ']');
        return name switch
        {
            "하이마운틴" => "하이마운틴",
            "앵글러컴퍼니" => "앵글러 컴퍼니",
            "악몽선경" => "악몽선경",
            "아우룸레기스" => "아우룸 레기스",
            _ => null
        };
    }

    private readonly record struct Entry(string Name, JsonElement Row, string Issue);

    private static ProgressLine Parks(List<Entry> entries)
    {
        // Compare separate personal and world targets. If a scope repeats,
        // neither value for it is authoritative, even when the first was full.
        var duplicates = entries.GroupBy(e => e.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        var summaries = new List<string>();
        var details = new List<string>();
        var targets = new List<string>();
        var items = new List<ProgressItem>();
        const string scopeNote = "월드·캐릭터 구분 미제공";
        foreach (var (scope, entry, issue) in entries.OrderBy(e => e.Name == "월드" ? 0 : 1))
        {
            bool unknown = scope == "범위 미확인";
            var current = Number(entry, "now_count");
            var maximum = Number(entry, "max_count");
            string? tally = Tally(current, maximum);
            string value = tally ?? "횟수 미확인";
            string record = unknown ? $"{value} · {scope}" : $"{scope} {value}";
            summaries.Add(record);
            // A registered counter is useful even when the API doesn't say
            // whose limit it is. It cannot complete the group or trigger a cheer.
            bool countOnly = unknown && tally != null && issue == "" && !duplicates.Contains(scope);
            string warning = issue != "" ? issue : duplicates.Contains(scope) ? "같은 범위의 기록이 여러 개입니다." :
                tally == null ? "횟수 미확인" : unknown ? scopeNote : "";
            bool? complete = warning == "" ? current == maximum : null;
            var status = complete switch { true => "완료", false => "진행 중", _ => "확인 불가" };
            details.Add($"{record}{(tally != null && !unknown ? "회" : "")} · {status}");
            items.Add(new(scope, "", Tone(complete), tally == null ? value : value + "회", warning,
                Count(current > maximum ? null : current), Count(maximum > 0 ? maximum : null), countOnly));
            targets.Add($"{scope}/{maximum}");
        }
        string detail = string.Join("\n", details);
        string summary = summaries.Count > 2 ? "여러 기록" : string.Join(" · ", summaries);
        bool registration = entries.Any(e => e.Issue != "");
        string note = registration ? "등록 상태를 확인할 수 없습니다." :
            duplicates.Count != 0 ? "같은 범위의 기록이 여러 개라 합산하지 않았습니다." :
            items.Any(i => i.Tone == "unknown" && !i.UnscopedCount) ? "횟수나 적용 범위를 확인할 수 없습니다." :
            items.Any(i => i.UnscopedCount) ? scopeNote : "";
        if (note != "") return new(Park, ProgressKind.Unknown, registration ? "등록 미확인" : summary,
            detail + "\n" + note, items: items.ToArray(), note: note);
        return new(Park, items.Any(i => i.Tone == "pending") ? ProgressKind.Pending : ProgressKind.Done,
            summary, detail, string.Join("\u001f", targets), items.ToArray());
    }

    private static ProgressLine Content(JsonElement[]? list, string title)
    {
        if (list == null) return Unknown(title, "콘텐츠 목록이 없습니다.");
        var found = new List<Entry>();
        var skipped = false;
        foreach (var row in list)
        {
            if (Text(row, "type") != "contents" || Text(row, "content_name") is not { } label) continue;
            var name = label.Replace(" ", "");
            var item = title switch
            {
                Park => Scope(name),
                Culvert => name is "샤레니안의지하수로" or "샤레니안지하수로" or "길드지하수로" or "[길드]지하수로"
                        or "지하수로" or "길드수로" or "수로" ? Culvert : null,
                _ => EpicName(name)
            };
            if (item == null && !(title == Epic && name.StartsWith(Epic, StringComparison.Ordinal))) continue;
            var registered = Flag(row, "registration_flag");
            if (registered == false) { skipped = true; continue; }
            // Never infer registration from a full counter, but keep valid siblings.
            string issue = registered == null ? "등록 미확인" :
                item == null ? "등록한 던전의 종류를 확인할 수 없습니다." : "";
            found.Add(new(item ?? label, row, issue));
        }
        if (found.Count == 0)
            return skipped || list.Length == 0 ? None(title) : Unknown(title, "해당 항목을 찾을 수 없습니다.");
        if (title == Epic) return Dungeons(found);
        if (title == Park) return Parks(found);
        return GuildScore(found);
    }

    private static ProgressLine GuildScore(List<Entry> entries)
    {
        var items = new List<ProgressItem>();
        bool repeated = entries.Count > 1;
        foreach (var (_, entry, issue) in entries)
        {
            var count = Number(entry, "now_count");
            string score = count is long points ? points.ToString("N0", CultureInfo.InvariantCulture) + "점" : "점수 미확인";
            // Zero alone cannot establish non-participation. A positive score
            // is evidence only in the absence of a conflicting explicit flag.
            bool? participated = Flag(entry, "participation_flag");
            string warning = issue != "" ? "등록 상태를 확인할 수 없습니다." :
                repeated ? "기록이 여러 개라 합산하지 않았습니다." :
                participated == false && count > 0 ? "참여 여부와 점수가 일치하지 않습니다." :
                participated != false && count == null && entry.TryGetProperty("now_count", out _) ? "점수를 확인할 수 없습니다." :
                participated == null && entry.TryGetProperty("participation_flag", out _) ? "참여 여부를 확인할 수 없습니다." :
                participated == null && count is not > 0 ? "참여 여부를 확인할 수 없습니다." : "";
            bool? done = warning == "" ? participated ?? true : null;
            items.Add(new(Culvert, "", Tone(done), score,
                done == null ? warning : done == true ? "이번 주 참여" : "이번 주 미참여", Count(count)));
        }
        if (repeated)
        {
            const string note = "기록이 여러 개라 합산하지 않았습니다.";
            return new(Culvert, ProgressKind.Unknown, "여러 기록",
                string.Join(" · ", items.Select(i => i.Value)) + "\n" + note, items: items.ToArray(), note: note);
        }
        var item = items[0];
        if (item.Tone == "unknown")
            return new(Culvert, ProgressKind.Unknown, entries[0].Issue != "" ? "등록 미확인" : item.Value,
                $"이번 주 {item.Value} · {item.Detail}", items: [item], note: item.Detail);
        return new(Culvert, item.Tone == "done" ? ProgressKind.Done : ProgressKind.Pending,
            item.Value, $"{item.Detail} · {item.Value}", Culvert, [item]);
    }

    private static ProgressLine Dungeons(List<Entry> entries)
    {
        var rows = new List<string>();
        var items = new List<ProgressItem>();
        var keys = new SortedSet<string>(StringComparer.Ordinal);
        string? onlyActor = null;
        int cleared = 0;
        bool mixed = entries.Count > 1 && entries.Any(p => p.Name == Epic);
        var duplicates = entries.GroupBy(e => e.Name).Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet();
        foreach (var (name, row, issue) in entries)
        {
            var count = Number(row, "now_count");
            var max = Number(row, "max_count");
            // Score-style rows for named five-stage dungeons use a zero maximum.
            bool stages = name != Epic && EpicName(name.Replace(" ", "")) != null && max is 0 or 5;
            var goal = stages ? 5 : max;
            bool valid = goal is > 0 && count != null && count <= goal;
            string progress = !valid ? "기록 미확인" : stages ? $"{count}/5단계" : $"{count}/{goal}";
            string warning = issue != "" ? issue : mixed ? "전체 기록과 개별 기록이 함께 있습니다." :
                duplicates.Contains(name) ? "같은 던전의 기록이 여러 개입니다." : !valid ? "기록 미확인" : "";
            bool? done = warning == "" ? count == goal : null;
            keys.Add($"{name}/{goal}");
            if (done == true) cleared++;
            // Never infer a clearer from the selected character or an unfinished row.
            var actor = done == true ? Text(row, "clear_character_name") : null;
            if (entries.Count == 1) onlyActor = actor;
            string result = done switch
            {
                true => actor == null ? "완료 · 클리어 캐릭터 미확인" : $"완료 · {actor}",
                false => "진행 중",
                _ => "확인 불가"
            };
            rows.Add($"{name}  {progress} · {result}");
            items.Add(new(name, "", Tone(done), progress, done == true ? "클리어 캐릭터 " + (actor ?? "미확인") : warning,
                Count(count > goal ? null : count), Count(goal > 0 ? goal : null)));
        }
        var detail = string.Join("\n", rows);
        if (items.Any(i => i.Tone == "unknown"))
        {
            bool registration = entries.Any(e => e.Issue == "등록 미확인");
            string note = string.Join("\n", items.Where(i => i.Tone == "unknown").Select(i => i.Detail).Distinct());
            return new(Epic, ProgressKind.Unknown, registration ? "등록 미확인" : "기록 미확인", detail,
                items: items.ToArray(), note: note);
        }
        var summary = onlyActor == null ? $"등록 {cleared}/{items.Count}" : $"{onlyActor} · 1/1";
        return new(Epic, cleared == items.Count ? ProgressKind.Done : ProgressKind.Pending,
            summary, detail, string.Join("\u001f", keys), items.ToArray());
    }

    public static ScheduleData Parse(byte[] data, Selection? expected = null)
    {
        if (data.Length == 0) return default;
        using var json = JsonDocument.Parse(data);
        var root = json.RootElement;
        if (root.ValueKind == JsonValueKind.Null) return default;
        if (root.ValueKind != JsonValueKind.Object) throw new JsonException();
        if (expected != null &&
            (root.TryGetProperty("character_name", out _) && Text(root, "character_name") != expected.Name ||
             root.TryGetProperty("world_name", out _) && Text(root, "world_name") != expected.World)) throw new JsonException();
        DateOnly? day = null;
        if (root.TryGetProperty("date", out var date) && !Field(root, "date", out _)) throw new JsonException();
        if (date.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
        {
            var value = Text(root, "date");
            if (DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
                day = d;
            else if (value?.Contains('T') == true && date.TryGetDateTimeOffset(out var instant) &&
                (value.EndsWith('Z') || value.LastIndexOfAny(['+', '-']) > 10)) day = KoreanCalendar.Day(instant);
            else throw new JsonException();
        }
        var daily = List(root, "daily_contents");
        var weekly = List(root, "weekly_contents");
        return new([
            Registered(List(root, "boss_contents"),
                "주간 처치 " + (Tally(Number(root, "weekly_boss_clear_count"),
                    Number(root, "weekly_boss_clear_limit_count")) ?? "횟수 미확인")),
            Registered(daily) with { LiveDaily = expected != null },
            Content(daily, Park),
            Content(weekly, Culvert),
            Content(weekly, Epic)
        ], day) { ReplyOwner=expected?.ScheduleOwner };
    }
}

internal interface IScheduleSource : IDisposable
{
    Task<ScheduleData> Read(CancellationToken token);
}

internal sealed class SchedulerSource(PetSpec spec, Nexon? injected = null, Nexon.RequestPool? requests = null) : IScheduleSource
{
    private Nexon? client = injected;
    internal bool CompleteSample { get; set; }
    public Task<ScheduleData> Read(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (spec.Character is { } real) return (client ??= new Nexon(requests: requests)).ReadScheduler(real, token);
        return Task.FromResult(Sample(spec.SampleIndex % 2 != 0, CompleteSample));
    }

    // Offline pets use the same parser and state machine as a real account.
    // No credential, account identifier, or actual player's record is stored here.
    internal static ScheduleData Sample(bool violet, bool complete)
    {
        bool finished = violet || complete;
        string data = $$"""
        {
          "weekly_boss_clear_count":{{(finished ? 7 : 6)}},"weekly_boss_clear_limit_count":12,
          "boss_contents":[
            {"cycle":"bossWeekly","content_name":"스우","difficulty":"노멀","registration_flag":"true","complete_flag":"true"},
            {"cycle":"bossWeekly","content_name":"데미안","difficulty":"노멀","registration_flag":"true","complete_flag":"{{(finished ? "true" : "false")}}"}],
          "daily_contents":[
            {"type":"quest","content_name":"소멸의 여로","registration_flag":"true","quest_state":"2"},
            {"type":"quest","content_name":"츄츄 아일랜드","registration_flag":"true","quest_state":"{{(complete ? "2" : "1")}}"},
            {"type":"contents","content_name":"{{(violet ? "몬스터파크 (월드)" : "몬스터파크 (캐릭터)")}}","registration_flag":"true","now_count":{{(violet ? 14 : complete ? 7 : 3)}},"max_count":{{(violet ? 14 : 7)}}}],
          "weekly_contents":[
            {"type":"contents","content_name":"샤레니안의 지하 수로","registration_flag":"true","now_count":{{(violet ? 3180 : 5240)}},"max_count":0},
            {"type":"contents","content_name":"에픽 던전 : 하이마운틴","registration_flag":"true","now_count":5,"max_count":0,"clear_character_name":"민트 로봇"}]
        }
        """;
        return SchedulerParser.Parse(System.Text.Encoding.UTF8.GetBytes(data));
    }
    public void Dispose() => client?.Dispose();
}
