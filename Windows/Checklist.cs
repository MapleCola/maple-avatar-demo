using System;
using System.Linq;
using System.Text.Json.Serialization;

namespace Avatar;

// Only fixed NEXON symbol_icon IDs reach the views. A scheduler value never becomes a URL.
internal sealed record ChecklistRow(
    [property:JsonPropertyName("icon")] string Icon,
    [property:JsonPropertyName("name")] string Name,
    [property:JsonPropertyName("difficulty")] string Difficulty,
    [property:JsonPropertyName("tone")] string Tone,
    [property:JsonPropertyName("status")] string Status,
    [property:JsonPropertyName("value")] string Value,
    [property:JsonPropertyName("detail")] string Detail,
    [property:JsonPropertyName("fraction")] double? Fraction)
{
    [JsonPropertyName("iconSize")]
    public int IconSize => Icon.Length == 0 ? 0 : 28;

    [JsonIgnore]
    public string Accessible => string.Join(", ",
        new[] { Name, Difficulty, Value, Detail, Status }.Where(t => t.Length > 0).Distinct());
}

internal static partial class Checklist
{
    public static ChecklistRow[] Present(ProgressLine line)
    {
        if (line.Items.Length == 0 || line.Kind is ProgressKind.Old or ProgressKind.None) return [];
        var items = line.Items.AsEnumerable();
        // Bring remaining work to the top. Preserve registration order within
        // each group, the two park scopes, and the order of epic dungeons.
        if (line.Title is "주간 보스" or "일일 퀘스트")
            items = items.OrderBy(i => i.Tone switch { "pending" => 0, "done" => 2, _ => 1 });
        return items.Select(item => Describe(line.Title, item, line.LiveDaily)).ToArray();
    }

    internal static string BossDifficulty(string value) => value.Normalize().Trim().ToLowerInvariant() switch
        {
            "easy" => "이지", "normal" or "노말" => "노멀", "hard" => "하드",
            "chaos" => "카오스", "extreme" => "익스트림", "" or "unknown" => "미확인",
            _ => value
        };

    private static ChecklistRow Describe(string kind, ProgressItem item, bool liveDaily)
    {
        var name = item.Name;
        const string daily = "[일일 퀘스트]";
        if (kind == "일일 퀘스트" && name.StartsWith(daily, StringComparison.Ordinal) && name.Length > daily.Length)
            name = name[daily.Length..].TrimStart();
        if (kind == "몬스터파크")
            name = name switch { "개인" => "캐릭터", "범위 미확인" => "이용 횟수", _ => name };
        string difficulty = kind == "주간 보스" ? BossDifficulty(item.Difficulty) : "";
        var tone = item.Tone is "pending" or "done" or "none" ? item.Tone : "unknown";
        var status = tone switch
        {
            "done" => kind == "수로" ? "참여" : "완료",
            "pending" => kind == "수로" ? "미참여" : kind is "에픽던전" or "몬스터파크" ? "진행 중" : "남음",
            "none" => "미등록",
            _ => "미확인"
        };
        double? fraction = null;
        if (kind is "몬스터파크" or "에픽던전" &&
            (tone is "pending" or "done" || kind == "몬스터파크" && item.UnscopedCount) &&
            item.Current is int n && item.Maximum is int max && max > 0 && n >= 0 && n <= max)
            fraction = n / (double)max;
        var icon = liveDaily && kind == "일일 퀘스트" ? Region(name) : "";
        return new(icon, name, difficulty, tone, status, item.Value, item.Detail, fraction);
    }

    // These are the final path components returned by /character/symbol-equipment.
    // This table is independent of individual players, worlds and API keys.
    private static readonly (string Match, string Icon)[] Regions =
    [
        ("소멸의여로","KEIDJHOA"), ("츄츄아일랜드","KEIDJHOD"),
        ("레헬른","KEIDJHOC"), ("아르카나","KEIDJHOF"),
        ("모라스","KEIDJHOE"), ("에스페라","KEIDJHOH"),
        ("세르니움","KEIDIHOB"), ("아르크스","KEIDIHOA"),
        ("오디움","KEIDIHOC"), ("도원경","KEIDIHOD"),
        ("아르테리아","KEIDIHOF"), ("카르시온","KEIDIHOE"),
        ("탈라하트","KEIDPHOB"), ("기어드락","KEIDPHOA"),
        ("울티마폴리스","KEIDOHOB")
    ];

    internal static bool IsSymbol(string code) => Regions.Any(r => r.Icon == code);

    internal static bool IsSymbolPng(ReadOnlySpan<byte> data) =>
        data.Length is >= 33 and <= 32768 &&
        data.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82]) &&
        data.EndsWith((ReadOnlySpan<byte>)[73,69,78,68,174,66,96,130]) &&
        System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[16..]) is >= 8 and <= 64 &&
        System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data[20..]) is >= 8 and <= 64;

    private static string Region(string name)
    {
        var compact = name.Normalize().Replace(" ", "", StringComparison.Ordinal);
        if (compact.Contains("몬스터파크", StringComparison.Ordinal)) return "";
        foreach (var (match, icon) in Regions)
            if (compact.Contains(match, StringComparison.Ordinal)) return icon;
        return "";
    }
}
