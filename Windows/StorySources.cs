using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

// Source pages live only while an update is in flight. No API credentials,
// avatar names, pet nicknames or identifiers are retained by a topic.
internal sealed record TopicSource(string Name,TopicKind Kind,string Url,string Slot,
    int? Stars=null,int? Cuts=null,DateTimeOffset? Until=null)
{
    internal PartnerTopic WithPicture(Frame image)=>new(Name,Kind,image,Slot,Stars,Cuts,Until);
}

internal sealed record StorySelection(PartnerProfile Profile,TopicSource[] Subjects)
{
    internal const int Limit=24;
    internal const string Static="https://open.api.nexon.com/static/maplestory/";
    private static readonly Regex Picture=new(@"\Ahttps://open\.api\.nexon\.com/static/maplestory/(?:item|skill)/icon/[A-Za-z0-9_-]{4,80}\z",
        RegexOptions.CultureInvariant|RegexOptions.NonBacktracking);
    internal static bool PublicIcon(string url)=>url.Length<165 && Picture.IsMatch(url);

    internal static string? Text(JsonElement el,string field)
    {
        if(el.ValueKind!=JsonValueKind.Object || !el.TryGetProperty(field,out var v))return null;
        return v.ValueKind switch {JsonValueKind.String=>v.GetString(),JsonValueKind.Number=>v.GetRawText(),_=>null};
    }
    internal static int? Number(JsonElement el,string key)=>int.TryParse(Text(el,key),NumberStyles.None,
        CultureInfo.InvariantCulture,out int n)?n:null;

    private static IEnumerable<JsonElement> Rows(JsonElement source,string key)
    {
        if(source.ValueKind!=JsonValueKind.Object || !source.TryGetProperty(key,out var items) ||
           items.ValueKind!=JsonValueKind.Array)yield break;
        foreach(var row in items.EnumerateArray())if(row.ValueKind==JsonValueKind.Object) yield return row;
    }
    private static bool Active(JsonElement row,string field,DateTimeOffset now,out DateTimeOffset? end)
    {
        end=null;
        if(row.ValueKind!=JsonValueKind.Object || !row.TryGetProperty(field,out var e))return false;
        if(e.ValueKind==JsonValueKind.Null)return true;
        // Match GrowthHistory: require the full date, a time and an explicit zone.
        if(e.ValueKind!=JsonValueKind.String || e.GetString() is not {Length:>=17} iso ||
           !(iso.EndsWith('Z') || iso[^6] is '+' or '-' && iso[^3]==':') ||
           !e.TryGetDateTimeOffset(out var limit))return false;
        end=limit;
        return now<limit;
    }

    private static int? DawnCount(JsonElement page)
    {
        int? total=null;
        foreach(var row in Rows(page,"set_effect"))
        {
            if(Text(row,"set_name")!="여명의 보스 세트")continue;
            // A repeated set row makes the evidence ambiguous, even if a
            // later row is well formed. Several descriptions in one tier are fine.
            if(total!=null || Number(row,"total_set_count") is not (>=1 and <=4 and var count))return null;
            total=count;
            if(!row.TryGetProperty("set_effect_info",out var active))continue;
            // One piece has no active bonus. Starting at two, the Dawn set
            // must report an active tier. set_option_full only lists possibilities.
            if(active.ValueKind!=JsonValueKind.Array || count>=2 && active.GetArrayLength()==0)return null;
            foreach(var effect in active.EnumerateArray())
                if(Number(effect,"set_count") is not (>=2 and var tier) || tier>count)return null;
        }
        return total;
    }

    internal static StorySelection Read(IReadOnlyDictionary<string,JsonElement> pages,
        DateTimeOffset captured,DateTimeOffset deadline,DateTimeOffset now,bool includeGoals=true)
    {
        JsonElement Page(string k)=>pages.TryGetValue(k,out var v)?v:default;
        var basic=Page("basic");
        string job=Text(basic,"character_class")??"";
        int level=Number(basic,"character_level")??-1;
        if(level is <1 or >1000 || job.Length is <1 or >60 || captured>now ||
           now>=deadline || now-captured>=TimeSpan.FromDays(30))throw new LoadError("최근 게임 정보를 확인할 수 없어요.");
        foreach(var x in pages.Values)
            if(Text(x,"character_class") is {Length:>0} owner && owner!=job)
                throw new LoadError("직업이 바뀌었어요. 잠시 후 다시 확인해 주세요.");
        int? dawn=DawnCount(Page("set-effect"));
        var dawnParts=new Dictionary<string,DateTimeOffset?>(StringComparer.Ordinal);

        var slots=new HashSet<string>(StringComparer.Ordinal);
        var actual=new List<TopicSource>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var row in Rows(Page("item-equipment"),"item_equipment"))
        {
            string name=Text(row,"item_name")??"",slot=Text(row,"item_equipment_slot")??"";
            // Do not read inactive presets, appearance overrides or reserves.
            if(string.IsNullOrWhiteSpace(slot) || slot.Length>64 || slot.Any(char.IsControl) ||
               slot.Contains("예비",StringComparison.Ordinal) || string.IsNullOrWhiteSpace(name) ||
               name.Length>128 || name.Any(char.IsControl) ||
               !Active(row,"date_expire",now,out var end))continue;
            if(!slots.Add(slot))throw new LoadError("같은 부위의 장비가 두 번 들어 있어요.");
            seen.Add(name);
            if(!ItemDreamPolicy.Compatible(job,name,slot))continue;
            // Artwork is optional evidence. Missing artwork cannot extend the
            // lifetime of an equipped set member or resolve contradictory rows.
            if(dawn is {} count && name is ("여명의 가디언 엔젤 링" or "에스텔라 이어링" or
                    "트와일라이트 마크" or "데이브레이크 펜던트"))
            {
                if(!dawnParts.TryAdd(name,end) || dawnParts.Count>count)dawn=null;
            }
            var icon=Text(row,"item_icon")??"";
            if(!PublicIcon(icon) || !icon.StartsWith(Static+"item/icon/",StringComparison.Ordinal))continue;
            actual.Add(new(name,TopicKind.Equipment,icon,slot,Number(row,"starforce"),Number(row,"cuttable_count"),end));
        }
        if(actual.Count==0)throw new LoadError("현재 장비를 확인할 수 없어 지난 내용을 유지해요.");
        var profile=new PartnerProfile(job,level,Text(basic,"liberation_quest_clear") is "1" or "2" or "3",dawn,captured,deadline);
        if(dawn is {} pieces && dawnParts.Count==pieces)
        {
            // A wish needs one remaining piece, the bonus two. Permanent pieces
            // sort first, followed by timed pieces from latest to earliest.
            var ends=dawnParts.Values.OrderBy(end=>end.HasValue).ThenByDescending(end=>end).ToArray();
            profile=profile with{DawnGoalUntil=ends[0],DawnPairUntil=pieces>=2 ? ends[1]:null};
        }

        var result=new List<TopicSource>();
        var urls=new HashSet<string>(StringComparer.Ordinal);
        void Add(TopicSource t)
        {
            if(result.Count<Limit && PublicIcon(t.Url) && urls.Add(t.Url)) result.Add(t);
        }
        foreach(var t in actual)
            if(t.Slot is "무기" or "보조무기" or "포켓 아이템" or "벨트" or "엠블렘" ||
                t.Name is "여명의 가디언 엔젤 링" or "불멸의 유산" or "루인 포스실드")Add(t);
        // Targets are suggestions for a manual bookmark, not inferred ownership.
        // Only public art identifiers are shared. Each character independently
        // qualifies for a goal from their own current, active equipment.
        if(includeGoals)
            AddGoals(seen,profile,actual,Add);
        // Use the activated pet family, never the first populated tab.
        var pet=Page("pet-equipment");
        string? prefix=Text(pet,"pet_activate_flag") switch {"0"=>"","1"=>"world_share_","2"=>"world_link_",_=>null};
        if(prefix!=null)
            for(int i=1;i<=3;i++)
            {
                string k=prefix+"pet_"+i;
                // In world-link slots a null name explicitly means no link.
                // Only check presence. Keep the displayed topic anonymous.
                if(prefix=="world_link_" && (!pet.TryGetProperty(k+"_name",out var link) ||
                    link.ValueKind!=JsonValueKind.String || string.IsNullOrWhiteSpace(link.GetString())))continue;
                string image=Text(pet,k+"_icon")??"";
                if(!Active(pet,k+"_date_expire",now,out var end)||!PublicIcon(image) ||
                    !image.StartsWith(Static+"item/icon/",StringComparison.Ordinal))continue;
                Add(new("장착 펫 "+i,TopicKind.Pet,image,"펫"+i,Until:end));
            }
        int learned=0;
        var sixth=level>=260 && Text(basic,"character_class_level") is null or "6"
            ? Page("skill-6"):default;
        foreach(var row in Rows(Number(sixth,"character_skill_grade")==6 ? sixth:default,"character_skill")
            .Where(r=>Number(r,"skill_level")>0).OrderByDescending(r=>Number(r,"skill_level")))
        {
            var icon=Text(row,"skill_icon")??"";
            var name=Text(row,"skill_name")??"";
            if(string.IsNullOrWhiteSpace(name) || name.Length>128 || name.Any(char.IsControl) || !PublicIcon(icon) || !icon.StartsWith(Static+"skill/icon/",StringComparison.Ordinal) ||
               urls.Contains(icon))continue;
            Add(new(name,TopicKind.Skill,icon,"6차"));
            if(++learned==3)break;
        }
        foreach(var row in Rows(level>=200 ? Page("symbol-equipment"):default,"symbol").Reverse())
        {
            var icon=Text(row,"symbol_icon")??"";
            var name=Text(row,"symbol_name")??"";
            if(string.IsNullOrWhiteSpace(name) || name.Length>128 || name.Any(char.IsControl) || !icon.StartsWith(Static+"item/icon/",StringComparison.Ordinal) ||
                !(Number(row,"symbol_level")>0))continue;
            var code=icon[(Static+"item/icon/").Length..];
            if((Checklist.IsSymbol(code) || Checklist.ForQuest(name)!=null) &&
               !Checklist.IsQuestSymbol(code,name))continue;
            Add(new(name,TopicKind.Symbol,icon,"심볼"));
        }
        foreach(var t in actual)Add(t);
        return new(profile,result.ToArray());
    }
    internal static void AddGoals(HashSet<string> seen,PartnerProfile profile,IReadOnlyList<TopicSource> actual,
        Action<TopicSource> add)
    {
        // Constant identifiers of public item art, no private keys. Never
        // request an unrelated slot, use a lookalike or swap spellbook colors.
        void Goal(string name,string id,string slot,DateTimeOffset? until=null)
        {
            if(!seen.Contains(name))add(new(name,TopicKind.Goal,Static+"item/icon/"+id,slot,Until:until));
        }
        if(profile.Level<200)return;
        // An inferred goal cannot outlive the equipped item that justified it.
        if(actual.FirstOrDefault(t=>t.Slot=="벨트" && t.Name is "골든 클로버 벨트" or "분노한 자쿰의 벨트") is {} belt)
            Goal("몽환의 벨트","KEOBJEOJ","벨트",belt.Until);
        if(profile.Job is "비숍" or "에반" or "레테" &&
           actual.FirstOrDefault(t=>t.Slot=="포켓 아이템" && t.Name=="핑크빛 성배") is {} cup)
            Goal("저주받은 청의 마도서","KEOEJHGA","포켓 아이템",cup.Until);
        if(profile.Dawn is >=1 and <4)
        {
            Goal("여명의 가디언 엔젤 링","KEODIEPH","반지",profile.DawnGoalUntil);
            Goal("에스텔라 이어링","KEPBJENB","귀고리",profile.DawnGoalUntil);
        }
        if(profile.Job is "비숍" or "에반" or "레테")
            Goal("미트라의 분노 : 마법사","KEOLLCLG","엠블렘");
        if(profile.Job is "렌" or "제로")
            Goal("미트라의 분노 : 전사","KEOLLCLE","엠블렘");
        if(profile.Level>=260 && actual.FirstOrDefault(t=>t.Slot=="얼굴장식" && t.Name=="트와일라이트 마크") is {} mark)
            Goal("루즈 컨트롤 머신 마크","KEPDJBND","얼굴장식",mark.Until);
    }
}
