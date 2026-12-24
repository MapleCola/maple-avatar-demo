using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

internal static partial class Checks
{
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

    private static ScheduleData ProgressSample(int count = 7) =>
        SchedulerParser.Parse(Encoding.UTF8.GetBytes($$"""
            {"weekly_boss_clear_count":{{count}},"weekly_boss_clear_limit_count":12,
             "boss_contents":[{"content_name":"루시드","cycle":"bossWeekly","registration_flag":"true","complete_flag":"false"}],
             "daily_contents":[],"weekly_contents":[]}
            """));

    private static async Task ScheduleUntil(Func<bool> ready)
    {
        var elapsed = Stopwatch.StartNew();
        while (!ready())
        {
            if (elapsed.Elapsed > TimeSpan.FromSeconds(5)) throw new TimeoutException("schedule task");
            await Task.Yield();
        }
    }

    private sealed class ScheduleHttp(string response) : HttpMessageHandler
    {
        public bool Exact;
        public int Count;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            Exact = request.Method == HttpMethod.Get &&
                request.RequestUri!.AbsoluteUri == "https://open.api.nexon.com/maplestory/v1/scheduler/character-state?ocid=sample-42" &&
                request.Headers.GetValues("x-nxopen-api-key").Single() == "fake-only";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response) });
        }
    }

    private static async Task CheckHomework()
    {
        int start = passed;
        await CheckSchedulerFormat();
        CheckSchedulerItems();
        await CheckScheduleDates();
        await CheckSchedulePipeline();
        await CheckScheduleEvents();
        await CheckScheduleSources();
#if !PET_MAC
        await CheckMovingRoutes();
#endif
        Console.WriteLine($"TASKS {passed - start} checks");
    }

    private static async Task CheckSchedulerFormat()
    {
        const string example = """
            {"character_name":"민트","world_name":"구름","date":"2026-01-07",
             "weekly_boss_clear_count":12,"weekly_boss_clear_limit_count":12,
             "boss_contents":[
                {"content_name":"스우","cycle":"bossWeekly","difficulty":"노멀","registration_flag":"true","complete_flag":"false"},
                {"content_name":"루시드","cycle":"bossWeekly","difficulty":"하드","registration_flag":"true","complete_flag":"true"},
                {"content_name":"자쿰","cycle":"bossDaily","registration_flag":"true","complete_flag":"true"},
                {"content_name":"검은 마법사","cycle":"bossMonthly","registration_flag":"true","complete_flag":"false"},
                {"content_name":"미등록","cycle":"bossWeekly","registration_flag":"false","complete_flag":"true"}],
             "daily_contents":[
                {"type":"quest","content_name":"여로","registration_flag":"true","quest_state":"1","now_count":99,"max_count":99},
                {"type":"quest","content_name":"츄츄","registration_flag":"true","quest_state":"2","now_count":0,"max_count":100},
                {"type":"quest","content_name":"미등록","registration_flag":"false","quest_state":"1"},
                {"type":"contents","content_name":"몬스터파크 익스트림","registration_flag":"true","now_count":10,"max_count":20},
                {"type":"contents","content_name":"몬스터파크 (월드)","registration_flag":"true","now_count":0,"max_count":14}],
             "weekly_contents":[
                {"type":"contents","content_name":"샤레니안의 지하 수로","registration_flag":"true","now_count":0,"max_count":0},
                {"type":"contents","content_name":"에픽 던전 : 하이마운틴","registration_flag":"true","now_count":5,"max_count":0,"clear_character_name":"보라"}]}
            """;
        var http = new ScheduleHttp(example);
        using var nexon = new Nexon(http);
        var who = new Selection("민트", "fake-only", "구름", "sample-42");
        var data = await nexon.ReadScheduler(who, default);
        Check(http.Exact && http.Count == 1 && data.Lines is { Length: 5 },
            "one GET supplies all five tasks, no date or credential in the URL");
        var r = data.Lines!;
        Check(r[0].Summary == "등록 1/2" && r[0].Kind == ProgressKind.Pending &&
            r[0].Detail.Contains("스우 (노멀)") && r[0].Detail.Contains("루시드 (하드)") &&
            r[0].Detail.Contains("12/12") && !r[0].Detail.Contains("미등록") && !r[0].Detail.Contains("자쿰"),
            "only registered weekly bosses count even when weekly limit is full");
        Check(r[1].Summary == "등록 1/2" && r[1].Detail.Contains("남음  여로") && !r[1].Detail.Contains("미등록"),
            "registered quest_state wins over contradictory progress tallies");
        Check(r[2].Summary == "월드 0/14" && r[2].Kind == ProgressKind.Pending, "world-labelled park zero survives and extreme park is excluded");
        Check(r[3].Summary == "0점" && r[3].Kind == ProgressKind.Unknown, "zero culvert score does not imply non-participation");
        Check(r[4].Kind == ProgressKind.Done && r[4].Summary.Contains("보라") && r[4].Detail.Contains("보라") && !r[4].Detail.Contains("민트"),
            "explicit epic clearer is distinct from the requested character");
        Check(r[0].Items is [{ Name: "스우", Difficulty: "노멀", Tone: "pending", Value: "", Current: null, Maximum: null },
                { Name: "루시드", Difficulty: "하드", Tone: "done", Value: "" }] && r[0].Note.Contains("12/12"),
            "weekly boss names, difficulties and statuses are independent of the weekly cap");
        Check(r[1].Items is [{ Name: "여로", Difficulty: "", Tone: "pending", Value: "" },
                { Name: "츄츄", Tone: "done", Value: "", Current: null, Maximum: null }],
            "only registered quests have detail rows and their state overrides unrelated counters");
        Check(r[2].Items is [{ Name: "월드", Tone: "pending", Value: "0/14회", Current: 0, Maximum: 14 }] &&
            r[3].Items is [{ Name: "수로", Tone: "unknown", Value: "0점", Current: 0, Maximum: null }] &&
            r[4].Items is [{ Name: "하이마운틴", Tone: "done", Value: "5/5단계", Current: 5, Maximum: 5 }] &&
            r[4].Items[0].Detail.Contains("보라"), "park, culvert and epic details keep scope, units and observed clearer");
        bool invalidBlocked = false;
        try { await nexon.ReadScheduler(new Selection("민트", "fake-only", "구름", "x&key=bad"), default); }
        catch (LoadError) { invalidBlocked = true; }
        Check(invalidBlocked && http.Count == 1, "wrong identifier blocked before transport");
        foreach (var mismatch in new[] { new Selection("민트", "fake-only", "별", "sample-42"),
                     new Selection("보라", "fake-only", "구름", "sample-42") })
        {
            bool blocked = false;
            try { await nexon.ReadScheduler(mismatch, default); } catch (JsonException) { blocked = true; }
            Check(blocked, "wrong character or world does not enter the scheduler");
        }
        ScheduleData Parse(string s) => SchedulerParser.Parse(Encoding.UTF8.GetBytes(s));
        ProgressLine Row(int i, string from, string to) => Parse(example.Replace(from, to)).Lines![i];
        var completedContents = example
            .Replace("\"now_count\":0,\"max_count\":14", "\"now_count\":14,\"max_count\":14")
            .Replace("\"now_count\":0,\"max_count\":0", "\"now_count\":3527,\"max_count\":0");
        const string registration = "\"registration_flag\":\"true\",";
        Check(Parse(completedContents).Lines!.Skip(2).All(x => x.Kind == ProgressKind.Done),
            "positive control for registered park, culvert and dungeon");
        foreach (string replacement in new[] { "", "\"registration_flag\":null,", "\"registration_flag\":\"?\",", "\"registration_flag\":0," })
        {
            var uncertain = Parse(completedContents.Replace(registration, replacement)).Lines!;
            Check(uncertain.Skip(2).All(x => x.Kind == ProgressKind.Unknown && x.Key.Length == 0),
                "missing or invalid registration blocks completion even at full counts");
            Check(uncertain.All(x => x.Items.All(i => i.Tone == "unknown") && x.Note.Length > 0),
                "no detail row can claim completion with uncertain registration");
        }
        Check(Parse(completedContents.Replace(registration, "\"registration_flag\":false,")).Lines!
            .Skip(2).All(x => x.Kind == ProgressKind.None), "unregistered content is excluded even at full counts");
        Check(Parse(completedContents.Replace("\"몬스터파크 익스트림\"," + registration,
            "\"몬스터파크 (캐릭터)\",")).Lines![2].Kind == ProgressKind.Unknown,
            "a registered world tally cannot certify a second tally with missing registration");
        Check(Parse("{}").Lines!.All(line => line.Kind == ProgressKind.Unknown) &&
              Parse("""{"boss_contents":[],"daily_contents":[],"weekly_contents":[]}""").Lines!.All(line => line.Kind == ProgressKind.None) &&
              Parse("null").Lines == null && Parse("").Lines == null, "missing arrays, empty registrations and empty bodies remain distinct");
        Check(Row(0, "bossWeekly", "not-a-cycle").Kind == ProgressKind.Unknown &&
              Row(0, "complete_flag", "x").Kind == ProgressKind.Unknown && Row(1, "quest_state", "x").Kind == ProgressKind.Unknown &&
              Row(1, "quest_state\":\"1", "quest_state\":\"0").Kind == ProgressKind.Unknown,
            "missing flags, unrecognized cycle and unspecified quest state block completion");
        Check(Row(0, "\"weekly_boss_clear_count\":12", "\"weekly_boss_clear_count\":0").Detail.Contains("0/12") &&
              new[] { "-1", "13", "0.5", "null", "true", "\"bad\"" }.All(v =>
                Row(0, "\"weekly_boss_clear_count\":12", "\"weekly_boss_clear_count\":" + v).Detail.Contains("횟수 미확인")),
            "weekly count is independent and invalid counts are never coerced to zero");
        var park = Row(2, "몬스터파크 (월드)", "몬스터파크");
        Check(park.Summary.Contains("0/14") && park.Kind == ProgressKind.Unknown && park.Detail.Contains("범위"),
            "neither the world name nor a limit of 14 determines park scope");
        Check(Row(2, "몬스터파크 (월드)", "몬스터파크 (캐릭터)").Summary == "개인 0/14" &&
              Row(2, "몬스터파크 (월드)", "익스트림 몬스터파크").Kind == ProgressKind.Unknown &&
              Row(2, "max_count\":14", "max_count\":0").Kind == ProgressKind.Unknown,
            "personal park scope, extreme-only records and invalid limits distinguished");
        var mixed = Row(2, "몬스터파크 익스트림", "몬스터파크(캐릭터)");
        Check(mixed.Kind == ProgressKind.Pending && mixed.Summary.Contains("개인 10/20") && mixed.Summary.Contains("월드 0/14") &&
              !mixed.Detail.Contains("10/34"), "two explicit park scopes shown separately and never added");
        ProgressLine Parks(string world, string personal) =>
            Parse($$"""
            {"daily_contents":[
                {"type":"contents","content_name":"몬스터파크 (월드)","registration_flag":"true","now_count":{{world}},"max_count":14},
                {"type":"contents","content_name":"몬스터파크 (캐릭터)","registration_flag":"true","now_count":{{personal}},"max_count":7}]}
            """).Lines![2];
        Check(Parks("14","7").Kind == ProgressKind.Done && Parks("14","6").Kind == ProgressKind.Pending &&
            Parks("13","7").Kind == ProgressKind.Pending && Parks("13","7").Detail.Contains("개인 7/7회 · 완료") &&
            Parks("14","6").Detail.Contains("월드 14/14회 · 완료"), "each park target is evaluated separately");
        Check(Parks("14","null").Kind == ProgressKind.Unknown && Parks("14","null").Detail.Contains("월드 14/14") &&
            Row(2, "몬스터파크 익스트림", "몬스터파크 (월드)").Kind == ProgressKind.Unknown &&
            Row(2, "몬스터파크 익스트림", "몬스터파크").Kind == ProgressKind.Unknown,
            "incomplete, conflicting and unscoped park records never make the group complete");
        Check(Parks("14", "null").Items is [{ Name: "월드", Tone: "done", Value: "14/14회" },
                { Name: "개인", Tone: "unknown", Current: null, Maximum: 7 }] &&
            park.Items is [{ Name: "범위 미확인", Tone: "unknown" }],
            "unknown park scope or missing count never forces a zero or changes a different scope");
        Check(Row(3, "수로\",", "수로\",\"participation_flag\":\"true\",").Kind == ProgressKind.Done &&
              Row(3, "수로\",", "수로\",\"participation_flag\":\"false\",").Kind == ProgressKind.Pending &&
              Row(3, "now_count\":0,\"max_count\":0", "now_count\":15600,\"max_count\":0").Summary == "15,600점",
            "explicit participation and measured positive score retained independently");
        Check(Row(3, "now_count\":0,\"max_count\":0", "now_count\":-1,\"max_count\":0").Kind == ProgressKind.Unknown &&
              Row(3, "now_count\":0,\"max_count\":0", "now_count\":15,\"participation_flag\":false").Kind == ProgressKind.Unknown &&
              Row(3, "now_count\":0,\"max_count\":0", "now_count\":15,\"participation_flag\":\"?\",\"max_count\":0").Kind == ProgressKind.Unknown,
            "invalid scores and contradictory participation records are not completed");
        var partial = Row(4, "now_count\":5", "now_count\":4");
        Check(partial.Kind == ProgressKind.Pending && partial.Detail.Contains("4/5") && !partial.Detail.Contains("보라") &&
              Row(4, "clear_character_name", "unknown").Detail.Contains("캐릭터 미확인") &&
              Row(4, "now_count\":5", "now_count\":6").Kind == ProgressKind.Unknown,
            "intermediate stages do not count as a clear or infer the current actor");
        Check(partial.Items is [{ Tone: "pending", Value: "4/5단계", Current: 4, Maximum: 5 }] &&
            !partial.Items[0].Detail.Contains("보라"), "an unfinished stage cannot inherit a stale clearer");
        Check(new[] { "하이마운틴", "앵글러 컴퍼니", "악몽선경", "아우룸 레기스" }.All(name =>
            Row(4, "하이마운틴", name).Kind == ProgressKind.Done), "all four named epic dungeons accept an explicitly observed final stage");
        var separate = Parse("""
            {"weekly_contents":[
               {"type":"contents","content_name":"에픽 던전 (악몽선경)","registration_flag":"true","now_count":3,"max_count":0},
               {"type":"contents","content_name":"앵글러 컴퍼니","registration_flag":"true","now_count":5,"max_count":5}]}
            """).Lines![4];
        Check(separate.Kind == ProgressKind.Pending && separate.Summary == "등록 1/2" &&
            separate.Detail.Contains("3/5단계") && separate.Detail.Contains("5/5단계"),
            "parallel dungeon progress does not conflate one clear with completing the entire set");
        Check(Parse(example.Replace("2026-01-07", "2026-01-07T15:00:00Z")).ReportDay == new DateOnly(2026, 1, 8),
            "an offset timestamp converts to the Korean calendar day");
        bool malformed = false;
        try { Parse("""{"date":"2026-02-30"}"""); } catch (JsonException) { malformed = true; }
        Check(malformed && !JsonSerializer.Serialize(r).Contains("Key"), "invalid day is rejected and private registration keys stay off screen");
        bool conflictingDay = false;
        try { Parse("""{"date":"2026-01-01","date":null}"""); } catch (JsonException) { conflictingDay = true; }
        Check(conflictingDay, "a repeated null date cannot make an old result look current");
    }

    private static void CheckSchedulerItems()
    {
        ProgressLine[] Parse(string s) => SchedulerParser.Parse(Encoding.UTF8.GetBytes(s)).Lines!;
        var sample = SchedulerSource.Sample(true, false).Lines!;
        Check(sample[3].Items is [{ Tone: "done", Value: "3,180점", Current: 3180, Maximum: null }] &&
            default(ProgressLine).Items.Length == 0 && default(ProgressLine).Note == "" &&
            SchedulerParser.Empty("조회 전").All(r => r.Items.Length == 0),
            "sample score has no invented maximum and blank snapshots always have safe item arrays");
        var skipped = Parse("""
            {"boss_contents":[{"registration_flag":false,"content_name":"스우"}],
             "daily_contents":[{"type":"contents","content_name":"몬스터파크 (개인)","registration_flag":false,"now_count":7,"max_count":7}],
             "weekly_contents":[{"type":"contents","content_name":"수로","registration_flag":false,"now_count":3},
                 {"type":"contents","content_name":"하이마운틴","registration_flag":false,"now_count":5,"max_count":0}]}
            """);
        Check(skipped.All(r => r.Kind == ProgressKind.None && r.Items.Length == 0),
            "explicitly unregistered content never appears in the checklist");
        var labels = Parse("""
            {"daily_contents":[
                {"type":"quest","content_name":"[일일 퀘스트] 호텔 아르크스 주변 청소","registration_flag":true,"quest_state":"1"},
                {"type":"contents","content_name":"몬스터파크 [월드]","registration_flag":true,"now_count":3,"max_count":14}],
             "weekly_contents":[
                {"type":"contents","content_name":"[길드] 주간 미션 포인트","registration_flag":true,"now_count":1000},
                {"type":"contents","content_name":"[길드] 지하 수로 보상","registration_flag":true,"now_count":9000},
                {"type":"contents","content_name":"[길드] 지하 수로","registration_flag":true,"now_count":3180},
                {"type":"contents","content_name":"에픽 던전 : 하이마운틴","registration_flag":true,"now_count":2,"max_count":0}]}
            """);
        Check(labels[1].Items is [{ Name: "[일일 퀘스트] 호텔 아르크스 주변 청소", Tone: "pending" }] &&
            labels[2].Items is [{ Name: "월드", Value: "3/14회" }] &&
            labels[3].Items is [{ Name: "수로", Tone: "done", Value: "3,180점" }] &&
            labels[4].Items is [{ Name: "하이마운틴", Tone: "pending", Value: "2/5단계" }],
            "exact bracketed guild culvert excludes guild mission points and similarly named rewards");
        var conflicts = Parse("""
            {"boss_contents":[
              {"cycle":"bossWeekly","content_name":"보스","difficulty":"하드","registration_flag":true,"complete_flag":true},
              {"cycle":"bossWeekly","content_name":"보스","difficulty":"하드","registration_flag":true,"complete_flag":false}],
             "daily_contents":[
              {"type":"quest","content_name":"퀘스트","registration_flag":true,"quest_state":"2"},
              {"type":"quest","content_name":"퀘스트","registration_flag":true,"quest_state":"2"},
              {"type":"contents","content_name":"몬스터파크(월드)","registration_flag":true,"now_count":14,"max_count":14},
              {"type":"contents","content_name":"몬스터파크[월드]","registration_flag":true,"now_count":0,"max_count":14}],
             "weekly_contents":[
              {"type":"contents","content_name":"수로","registration_flag":true,"now_count":3300,"participation_flag":false},
              {"type":"contents","content_name":"하이마운틴","registration_flag":true,"now_count":5,"max_count":0},
              {"type":"contents","content_name":"에픽던전:하이마운틴","registration_flag":true,"now_count":2,"max_count":5}]}
            """);
        Check(conflicts.All(r => r.Kind == ProgressKind.Unknown && r.Key == "" && r.Note.Length > 0 &&
            r.Items.Length > 0 && r.Items.All(item => item.Tone == "unknown") && !r.Detail.Contains("완료")),
            "duplicate, aliased and contradictory records never keep an earlier completion");
        var missing = Parse("""
            {"boss_contents":[{"cycle":"bossWeekly","content_name":"보스","registration_flag":true,"complete_flag":false,"complete_flag":true}],
             "daily_contents":[{"type":"quest","content_name":"퀘스트","registration_flag":true}],
             "weekly_contents":[{"type":"contents","content_name":"수로","registration_flag":true,"participation_flag":"false","now_count":0}]}
            """);
        Check(missing[0].Items is [{ Tone: "unknown" }] && missing[1].Items is [{ Tone: "unknown" }] &&
            missing[3].Items is [{ Tone: "pending", Value: "0점" }],
            "a repeated or missing status field is not the same as explicit non-participation");
        var absent = Parse("""
            {"weekly_contents":[{"type":"contents","content_name":"수로","registration_flag":true,
                "participation_flag":false,"now_count":null}]}
            """)[3];
        Check(absent.Kind == ProgressKind.Pending &&
            absent.Items is [{ Tone: "pending", Value: "점수 미확인", Current: null }],
            "explicit non-participation does not require an invented zero score");
        var mixed = Parse("""
            {"daily_contents":[
                {"type":"contents","content_name":"[월드] 몬스터파크","registration_flag":false,"now_count":14,"max_count":14},
                {"type":"contents","content_name":"몬스터파크[개인]","registration_flag":true,"now_count":3,"max_count":7}],
             "weekly_contents":[
                {"type":"contents","content_name":"수로","registration_flag":true,"participation_flag":true,"now_count":-1},
                {"type":"contents","content_name":"에픽 던전","registration_flag":true,"now_count":1,"max_count":1},
                {"type":"contents","content_name":"하이마운틴","registration_flag":true,"now_count":5,"max_count":0}]}
            """);
        Check(mixed[2].Items is [{ Name: "개인", Value: "3/7회", Current: 3, Maximum: 7 }] &&
            !mixed[2].Detail.Contains("월드") && mixed[3].Items is [{ Tone: "unknown", Current: null }] &&
            mixed[4].Items is [{ Tone: "unknown" }, { Tone: "unknown" }],
            "an unregistered scope is absent and a malformed score or overlapping epic total stays uncertain");
        ProgressLine[] LongLists(int size, bool lastComplete) =>
            SchedulerParser.Parse(JsonSerializer.SerializeToUtf8Bytes(new
            {
                boss_contents = Enumerable.Range(0, size).Select(n => new { cycle = "bossWeekly",
                    content_name = $"길게 이어지는 보스 이름 {n / 2}", difficulty = n % 2 == 0 ? "노멀" : "하드",
                    registration_flag = true, complete_flag = n + 1 != size || lastComplete }),
                daily_contents = Enumerable.Range(0, size).Select(n => new { type = "quest",
                    content_name = $"복잡한 (퀘스트), 번호 {n}", registration_flag = true,
                    quest_state = n + 1 != size || lastComplete ? "2" : "1" })
            })).Lines!;
        var longLists = LongLists(64, false);
        Check(longLists.Take(2).All(r => r.Items.Length == 64 && r.Summary == "등록 63/64" &&
            r.Items.Count(i => i.Tone == "pending") == 1 && r.Detail.EndsWith("…")) &&
            longLists[0].Items.Any(i => i is { Name: "길게 이어지는 보스 이름 31", Difficulty: "하드", Tone: "pending" }) &&
            longLists[1].Items.Any(i => i.Name == "복잡한 (퀘스트), 번호 63"),
            "both long checklists retain original names and separate difficulties beyond the short summary");
        var overflow = LongLists(120, false);
        var complete = LongLists(120, true);
        Check(Enumerable.Range(0, 2).All(i => overflow[i].Items.Length is >= 50 and < 120 &&
            overflow[i].Note.Contains("120") && overflow[i].Items.Any(item => item.Tone == "pending") &&
            overflow[i].Summary == "등록 119/120" &&
            overflow[i].Kind == ProgressKind.Pending && complete[i].Kind == ProgressKind.Done &&
            overflow[i].Key == complete[i].Key && overflow[i].Key.Split('\u001f').Length == 120),
            "bounded display discloses omitted rows without changing totals, keys or completion");
    }

    private static async Task CheckScheduleDates()
    {
        var clock = new Clock { Now = new(2026, 1, 7, 23, 59, 50, TimeSpan.FromHours(9)) };
        var source = new ScheduleStub { Reply = () => Task.FromResult(SchedulerSource.Sample(true, false)) };
        using var state = new Homework(source, false, clock);
        int events = 0;
        state.Completed += () => events++;
        state.Edit(true);
        await ScheduleUntil(() => !state.Loading);
        var gate = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        source.Reply = () => gate.Task;
        clock.Now = clock.Now.AddSeconds(10);
        state.Pulse();
        await ScheduleUntil(() => source.Calls == 2);
        Check(state.Loading && !state.HasRemaining && !state.AllDone &&
              state.Rows.All(r => r.Kind == ProgressKind.Unknown), "Thursday midnight expires daily and weekly records before the reply");
        gate.SetResult(SchedulerSource.Sample(true, true));
        await ScheduleUntil(() => !state.Loading);
        Check(state.AllDone && events == 0, "a first complete record after weekly reset never celebrates");
        clock.Now = clock.Now.AddDays(1);
        source.Reply = () => Task.FromException<ScheduleData>(new LoadError("rate", Problem.Limit));
        state.Pulse();
        await ScheduleUntil(() => !state.Loading);
        Check(!state.AllDone && state.Rows.Select(r => r.Tone).SequenceEqual(new[] { "old", "unknown", "unknown", "old", "old" }) &&
            state.Rows[3].Detail.Contains("2026-01-08"), "Friday failure retains only clearly marked weekly history");
        state.Edit(false);
        clock.Now = clock.Now.AddMinutes(9);
        state.Menu(true);
        Check(!state.Pulse(true) && source.Calls == 3, "reopening cannot bypass a ten-minute rate limit");
        clock.Now = clock.Now.AddMinutes(1);
        source.Reply = () => Task.FromResult(SchedulerSource.Sample(true, true) with { ReportDay = new DateOnly(2026, 1, 7) });
        state.Pulse();
        await ScheduleUntil(() => !state.Loading);
        Check(!state.AllDone && state.Rows.All(r => r.Kind == ProgressKind.Unknown), "stale data cannot cross a weekly reset");
        clock.Now = clock.Now.AddMinutes(1);
        source.Reply = () => Task.FromResult(SchedulerSource.Sample(true, true) with { ReportDay = new DateOnly(2026, 1, 10) });
        state.Pulse(true);
        await ScheduleUntil(() => !state.Loading);
        Check(state.Status.Contains("실패") && !state.AllDone && events == 0, "future-dated reply is invalid, not a new completion");

        var late = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var crossing = new ScheduleStub { Reply = () => late.Task };
        using var pending = new Homework(crossing, false, clock);
        pending.Menu(true);
        await ScheduleUntil(() => crossing.Calls == 1);
        crossing.Reply = () => Task.FromResult(ProgressSample(2));
        clock.Now = clock.Now.AddDays(1);
        late.SetResult(ProgressSample(9));
        await ScheduleUntil(() => crossing.Calls == 2 && !pending.Loading);
        Check(pending.Rows[0].Detail.Contains("2/12"), "a reply crossing local midnight is replaced once");
        clock.Now = new(2026, 1, 10, 23, 59, 53, TimeSpan.FromHours(9));
        crossing.Reply = () => Task.FromException<ScheduleData>(new LoadError("rate", Problem.Limit));
        pending.Pulse(true);
        await ScheduleUntil(() => !pending.Loading);
        clock.Now = clock.Now.AddSeconds(7);
        Check(!pending.Pulse(true) && crossing.Calls == 3 && !pending.CanRefresh, "midnight does not bypass the API backoff");
    }

    private static async Task CheckSchedulePipeline()
    {
        var clock = new Clock();
        var source = new ScheduleStub();
        using var state = new Homework(source, false, clock);
        Check(!state.Scheduled && !state.Pulse(true) && source.Calls == 0 && !state.DemoComplete(),
            "no visible consumer means no timer, manual call or demo side effect");
        state.Edit(true);
        state.Menu(true);
        await ScheduleUntil(() => !state.Loading);
        Check(source.Calls == 1 && state.Scheduled && !state.CanRefresh && !state.Pulse(true) && state.HasRemaining,
            "the character card and menu share the same request without an overhead indicator");
        var snapshot = state.Rows;
        state.Edit(false);
        Check(state.Scheduled && ReferenceEquals(state.Rows, snapshot), "the other surface keeps the snapshot and timer alive");
        state.Menu(false);
        Check(!state.Scheduled && !state.Pulse(true), "closing the final surface stops all refreshes");
        clock.Now = clock.Now.AddSeconds(29);
        for (int i = 0; i < 20; i++)
        {
            state.Edit(true);
            state.Pulse(true);
            state.Edit(false);
        }
        await Task.Yield();
        Check(!state.CanRefresh && !state.Scheduled && source.Calls == 1 && ReferenceEquals(snapshot, state.Rows),
            "reopening and manually refreshing a cached card twenty times at +29s does not refetch");
        clock.Now = clock.Now.AddSeconds(1);
        state.Menu(true);
        Check(state.CanRefresh && !state.Loading && source.Calls == 1 && ReferenceEquals(snapshot, state.Rows),
            "reopening after the manual cooldown still reuses the cached result");
        clock.Now = clock.Now.AddSeconds(569);
        Check(!state.Pulse(), "no automatic fetch before ten minutes");
        clock.Now = clock.Now.AddSeconds(1);
        Check(state.Pulse() && !state.Pulse(true), "a manual click coalesces with the automatic fetch");
        Check(state.Rows[0].Kind == ProgressKind.Old && !state.HasRemaining && !state.AllDone,
            "same-day cache past its ten-minute TTL is history while fetching");
        await ScheduleUntil(() => !state.Loading);
        source.Reply = () => Task.FromException<ScheduleData>(new Exception("synthetic-secret"));
        clock.Now = clock.Now.AddSeconds(30);
        state.Pulse(true);
        await ScheduleUntil(() => !state.Loading);
        Check(state.Rows[0].Kind == ProgressKind.Old && state.Rows[0].Detail.Contains("7/12") &&
              state.Status.Contains("실패") && !state.Status.Contains("synthetic-secret") && !state.HasRemaining,
            "stale values are labelled and the raw error is not displayed");
        state.Menu(false);
        clock.Now = clock.Now.AddSeconds(119);
        state.Edit(true);
        Check(!state.Loading && state.Status.Contains("실패") && source.Calls == 3,
            "a reopened card still respects the automatic error delay");
        source.Reply = () => Task.FromResult(default(ScheduleData));
        clock.Now = clock.Now.AddSeconds(1);
        Check(state.Pulse(), "two-minute automatic retry recovers while viewing");
        await ScheduleUntil(() => !state.Loading);
        Check(state.Rows.All(r => r.Kind == ProgressKind.Unknown) && !state.AllDone && !state.HasRemaining,
            "an empty response supplies no invented values");
    }

    private static async Task CheckScheduleEvents()
    {
        var clock = new Clock();
        var src = new ScheduleStub();
        using var state = new Homework(src, false, clock);
        var pending = SchedulerSource.Sample(true, false);
        var done = SchedulerSource.Sample(true, true);
        var other = SchedulerSource.Sample(false, true);
        var empty = SchedulerParser.Parse("""{"boss_contents":[],"daily_contents":[],"weekly_contents":[]}"""u8.ToArray());
        var partial = new ScheduleData([.. done.Lines!]);
        partial.Lines![2] = SchedulerParser.Empty("missing")[2];
        int cheers = 0;
        state.Completed += () => cheers++;
        src.Reply = () => Task.FromResult(done);
        state.Edit(true);
        await ScheduleUntil(() => !state.Loading);
        Check(state.AllDone && cheers == 0, "already complete on open is not a new completion");
        async Task Next(ScheduleData? value)
        {
            clock.Now = clock.Now.AddMinutes(2);
            src.Reply = () => value.HasValue ? Task.FromResult(value.Value) :
                Task.FromException<ScheduleData>(new Exception("synthetic"));
            if (!state.Pulse(true)) throw new Exception("expected schedule refresh");
            await ScheduleUntil(() => !state.Loading);
        }
        await Next(empty);
        Check(!state.AllDone && !state.HasRemaining, "no registered task cannot be all done");
        await Next(pending);
        await Next(partial);
        Check(!state.AllDone && !state.HasRemaining && cheers == 0, "unknown status blocks the all-done transition");
        await Next(done);
        await Next(pending);
        await Next(null);
        await Next(done);
        Check(cheers == 0, "recovery after a partial response or failed request never celebrates");
        await Next(pending);
        await Next(other);
        Check(state.AllDone && cheers == 0, "changing a target or scope does not complete the previous set");
        await Next(pending);
        await Next(done);
        Check(cheers == 1 && state.AllDone && !state.HasRemaining,
            "the last registered quest completes the same set once");
        state.Edit(false);
        state.Menu(true);
        await Next(done);
        await Next(pending);
        await Next(done);
        Check(cheers == 1, "reopen, repeated reply and regressed counter cannot duplicate a celebration");
        clock.Now = clock.Now.AddDays(1);
        await Next(pending);
        await Next(done);
        Check(cheers == 2, "freshly observed pending and complete states authorize a new daily celebration");
        var weeklyPending = ProgressSample(1);
        var weeklyDone = SchedulerParser.Parse("""
            {"weekly_boss_clear_count":2,"weekly_boss_clear_limit_count":12,
             "boss_contents":[{"content_name":"루시드","cycle":"bossWeekly","registration_flag":"true","complete_flag":"true"}],
             "daily_contents":[],"weekly_contents":[]}
            """u8.ToArray());
        clock.Now = clock.Now.AddDays(1);
        await Next(weeklyPending);
        await Next(weeklyDone);
        clock.Now = clock.Now.AddDays(1);
        await Next(weeklyPending);
        await Next(weeklyDone);
        Check(cheers == 3 && state.AllDone, "a weekly-only completion cannot repeat at the next daily reset");
        clock.Now = clock.Now.AddDays(7);
        await Next(weeklyPending);
        await Next(weeklyDone);
        Check(cheers == 4, "a new weekly cycle can celebrate its own verified completion");
    }

    private static async Task CheckScheduleSources()
    {
        var clock = new Clock();
        var initial = new ScheduleStub();
        using (var swapped = new Homework(initial, false, clock))
        {
            swapped.Edit(true);
            swapped.Edit(false);
            swapped.Menu(true);
            Check(swapped.Rows.All(r => r.Summary == "조회 중"), "a first fetch is not labelled as no record");
            await ScheduleUntil(() => !swapped.Loading);
            Check(initial.Calls == 1 && swapped.HasRemaining, "closing before dispatch does not throttle the first actual request");
        }
        var deferred = new ScheduleStub();
        using (var resume = new Homework(deferred, false, clock))
        {
            resume.Menu(true);
            clock.Now = clock.Now.AddDays(1);
            await ScheduleUntil(() => !resume.Loading);
            Check(deferred.Calls == 1 && resume.HasRemaining, "a queue resumed after midnight sends only the current request");
        }
        var one = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var two = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var a = new ScheduleStub { Reply = () => one.Task };
        var b = new ScheduleStub { Reply = () => two.Task };
        using var first = new Homework(a, false, clock);
        using var second = new Homework(b, false, clock);
        first.Edit(true);
        second.Menu(true);
        await ScheduleUntil(() => a.Calls == 1 && b.Calls == 1);
        two.SetResult(ProgressSample(3));
        await ScheduleUntil(() => !second.Loading);
        Check(first.Loading && second.Rows[0].Detail.Contains("3/12"), "B finishes first while A is open");
        one.SetResult(ProgressSample(5));
        await ScheduleUntil(() => !first.Loading);
        Check(first.Rows[0].Detail.Contains("5/12") && second.Rows[0].Detail.Contains("3/12"),
            "reverse-order responses stay with the right actor");
        var delayed = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        a.Reply = () => delayed.Task;
        clock.Now = clock.Now.AddMinutes(1);
        first.Pulse(true);
        await ScheduleUntil(() => a.Calls == 2);
        var token = a.LastToken;
        first.Edit(false);
        Check(token.IsCancellationRequested && !first.Scheduled && !first.Loading,
            "last consumer closing cancels only its own in-flight request");
        clock.Now = clock.Now.AddSeconds(29);
        first.Menu(true);
        Check(!first.Pulse(true) && !first.Loading && a.Calls == 2, "reopening after cancellation still honors the 30 second cooldown");
        first.Menu(false);
        clock.Now = clock.Now.AddSeconds(31);
        a.Reply = () => Task.FromResult(ProgressSample(1));
        first.Edit(true);
        first.Pulse(true);
        await ScheduleUntil(() => !first.Loading);
        delayed.SetResult(ProgressSample(11));
        await Task.Yield();
        Check(first.Rows[0].Detail.Contains("1/12") && a.Calls == 3, "late reply cannot overwrite the new request");
        var after = new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        a.Reply = () => after.Task;
        clock.Now = clock.Now.AddMinutes(1);
        first.Pulse(true);
        await ScheduleUntil(() => a.Calls == 4);
        first.Dispose();
        after.SetResult(ProgressSample(9));
        await Task.Yield();
        Check(a.Disposed && a.LastToken.IsCancellationRequested && first.Released && !first.HasRemaining &&
            first.Rows.All(r => r.Kind == ProgressKind.Unknown) && second.Scheduled,
            "dispose clears subscription and data without stopping the other actor");

        using var demo = new Homework(new SchedulerSource(new PetSpec(null, true)), true, clock);
        int completed = 0;
        demo.Completed += () => completed++;
        demo.Menu(true);
        await ScheduleUntil(() => !demo.Loading);
        Check(demo.Rows.Single(r => r.Kind == ProgressKind.Pending).Title == "일일 퀘스트" && demo.DemoComplete(),
            "violet sample has one pending quest");
        await ScheduleUntil(() => !demo.Loading);
        demo.Edit(true);
        demo.Menu(false);
        demo.Pulse(true);
        await ScheduleUntil(() => !demo.Loading);
        Check(demo.AllDone && completed == 1 && demo.Rows.All(r => r.Tone == "done"),
            "offline menu, detail view and repeat visit share one completed state");
    }

#if !PET_MAC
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
#endif
}
