using System.Text.Json;

namespace Avatar;

internal static partial class Checks
{
    private static void TeamSafetyGrowth()
    {
        var history = new GrowthHistory();
        var now = DateTimeOffset.UtcNow.AddHours(-1);
        var day = DateOnly.FromDateTime(now.UtcDateTime);
        string Day(int offset) => day.AddDays(offset).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        GrowthNotice? Next(int floor = 61, int seconds = 720, int? offset = -2, int? preset = 1,
            int symbol = 4, string job = "시험 직업", int level = 276)
        {
            var page = new Dictionary<string, JsonElement>
            {
                ["basic"] = JsonSerializer.SerializeToElement(new { character_class = job, character_class_level = "6", character_level = level }),
                ["symbol-equipment"] = JsonSerializer.SerializeToElement(new { symbol = new[] { new { symbol_name = "시험 심볼", symbol_level = symbol } } })
            };
            var equipped = new[] { new { item_equipment_slot = "벨트", item_name = "시험 벨트", date_expire = (string?)null, starforce = "17", starforce_scroll_flag = "0" } };
            page["item-equipment"] = preset.HasValue
                ? JsonSerializer.SerializeToElement(new { preset_no = preset.Value, item_equipment = equipped })
                : JsonSerializer.SerializeToElement(new { item_equipment = equipped });
            if (floor > 0)
                page["dojang"] = offset.HasValue
                    ? JsonSerializer.SerializeToElement(new { dojang_best_floor = floor, dojang_best_time = seconds, date_dojang_record = Day(offset.Value) })
                    : JsonSerializer.SerializeToElement(new { dojang_best_floor = floor, dojang_best_time = seconds });
            now = now.AddSeconds(1);
            return history.Observe(page, now, now.AddDays(1));
        }
        Check(Next() == null && Next(60, 700, -4) == null && Next(62, 730, -3) == null &&
            Next(62, 730, -1)?.Summary == "무릉도장 최고 기록 61층 → 62층",
            "growth does not regress the last trusted dojo day after consecutive stale records");
        history.Clear();
        Check(Next() == null && Next(60, 700, -2) == null &&
            Next(62, 730, -1)?.Summary == "무릉도장 최고 기록 61층 → 62층",
            "growth reports the previous best floor after a lower transient record");
        history.Clear();
        Check(Next() == null && Next(61, 760, -2) == null &&
            Next(61, 715, -1)?.Summary == "무릉도장 61층 기록 720초 → 715초",
            "growth measures a faster time against the best previously observed time");
        history.Clear();
        Check(Next() == null && Next(62, 730, null) == null &&
            Next(63, 750, -3) == null && Next(63, 750, -1)?.Summary == "무릉도장 최고 기록 61층 → 63층",
            "growth missing record day cannot erase a known chronological boundary");
        history.Clear();
        Check(Next(60, 700, null) == null && Next(61, 720, null)?.Summary == "무릉도장 최고 기록 60층 → 61층",
            "growth preserves consistently undated dojo data supported by the existing feed");
        history.Clear();
        Check(Next() == null && Next(0) == null && Next(62, 730, -1) == null &&
            Next(63, 740, 0)?.Summary == "무릉도장 최고 기록 62층 → 63층",
            "growth no comparison across an omitted dojo page, then a new pair compares");
        history.Clear();
        Check(Next(preset: null) == null && Next(preset: null, symbol: 5) == null &&
            Next(preset: 1, symbol: 6) == null && Next(preset: 1, symbol: 7)?.TopicName == "시험 심볼",
            "growth a missing current preset is not evidence the same symbol stayed equipped");
        history.Clear();
        Check(Next() == null && Next(62, 730, -4, level: 277)?.Summary == "캐릭터 레벨 276 → 277" &&
            Next(62, 730, -3, job: "다른 시험 직업") == null &&
            Next(63, 740, -2, job: "다른 시험 직업")?.Summary == "무릉도장 최고 기록 62층 → 63층",
            "growth ignores only the stale dojo field and resets the day on job change");
    }
}
