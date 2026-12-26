using System.Text.Json;

namespace Avatar;

internal static partial class Checks
{
    private static void TeamSafetyGrowthStage()
    {
        var history = new GrowthHistory();
        var now = DateTimeOffset.UtcNow.AddHours(-1);
        GrowthNotice? Next(string? stage, int core, int skill, int level = 260)
        {
            now = now.AddSeconds(1);
            var pages = new Dictionary<string, JsonElement>
            {
                ["basic"] = JsonSerializer.SerializeToElement(new { character_class = "시험 직업", character_class_level = stage, character_level = level }),
                ["hexamatrix"] = JsonSerializer.SerializeToElement(new { character_hexa_core_equipment = new[] {
                    new { hexa_core_name = "시험 코어", hexa_core_level = core, hexa_core_event_level = 0 } } }),
                ["skill-6"] = JsonSerializer.SerializeToElement(new { character_skill_grade = "6", character_skill = new[] {
                    new { skill_name = "시험 스킬", skill_level = skill } } })
            };
            return history.Observe(pages, now, now.AddDays(1));
        }
        Check(Next("5", 4, 4) == null && Next("5", 5, 4) == null,
            "growth an explicit fifth job at level 260 cannot earn a sixth-job core milestone");
        history.Clear();
        Check(Next("5", 4, 4) == null && Next("5", 4, 5) == null,
            "growth an explicit fifth job at level 260 cannot earn a sixth-job skill change");
        history.Clear();
        Check(Next("5", 28, 28) == null && Next("6", 4, 4)?.Summary == "6차 전직" &&
            Next("6", 5, 4)?.Summary == "헥사 코어 · 시험 코어 4레벨 → 5레벨" &&
            Next("6", 5, 5)?.Summary == "6차 스킬 표시 레벨 · 시험 스킬 4 → 5",
            "growth fifth-job side pages cannot poison later real sixth-job baselines");
        history.Clear();
        Check(Next(null, 4, 4) == null && Next(null, 5, 4)?.TopicName == "시험 코어" &&
            Next(null, 5, 5)?.TopicName == "시험 스킬",
            "growth an absent class stage keeps explicit sixth-job page evidence available");
        history.Clear();
        Check(Next("5", 4, 4) == null && Next("5", 5, 5, 261)?.Summary == "캐릭터 레벨 260 → 261",
            "growth a fifth-job contradiction does not suppress an independent level increase");
    }
}
