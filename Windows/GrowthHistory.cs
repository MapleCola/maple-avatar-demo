using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;

namespace Avatar;

internal sealed record GrowthNotice(string Summary,string TopicName,ThoughtCue Cue,TopicKind? PictureKind=null);

// One instance for one connected character. Call on the session thread after a
// successful *current* refresh, never on a historical outfit lookup. No JSON,
// IDs, person names, images or pending reactions survive a call.
internal sealed class GrowthHistory
{
    private readonly TimeProvider time;
    internal GrowthHistory() : this(TimeProvider.System) {}
    internal GrowthHistory(TimeProvider clock) => time=clock;

    private enum Kind { Liberation,JobStage,Level,Floor,Time,Stars,Ring,Set,Symbol,Core,Skill,Gear,Outfit }
    private readonly record struct Field(Kind Kind,string Slot="");
    private readonly record struct Value(int Amount,string Name="",DateTimeOffset? Until=null);
    private readonly record struct Look(int Preset,int Mode);
    private sealed class Snapshot(string job,int level,int? liberation)
    {
        internal readonly string Job=job;
        internal readonly int Level=level;
        internal readonly int? Liberation=liberation;
        internal int? GearPreset;
        internal Look? Outfit;
        internal bool EventLevels;
        internal DateOnly? RecordDay;
        internal readonly Dictionary<Field,Value> Values=[];
    }

    private Snapshot? last;
    private DateTimeOffset newest,expiresAt,started;
    // Suppress stale A/B/A snapshots and mirrored ring/pendant slots. Even a
    // lower-priority change is consumed in the refresh that observed it.
    private readonly Dictionary<(Kind Kind,string Subject),int> best=[];

    internal void Clear()
    {
        last=null;
        newest=expiresAt=started=default;
        best.Clear();
    }

    internal GrowthNotice? Observe(IReadOnlyDictionary<string,JsonElement> pages,
        DateTimeOffset captured,DateTimeOffset expires)
    {
        var now=time.GetUtcNow();
        if(captured<=newest || captured>now)return null;
        var prior=last;
        if(now>=expiresAt || now-started>=TimeSpan.FromDays(30))prior=null;
        newest=captured;
        var current=now<expires && now-captured<TimeSpan.FromDays(30) ? Read(pages,captured,now):null;
        // A later transport timestamp can still carry an older game snapshot.
        if(current!=null && prior!=null && current.Job==prior.Job && current.Level<prior.Level)return null;
        expiresAt=expires;
        last=current;
        if(current==null || prior==null || prior.Job!=current.Job)
        {
            started=captured;
            best.Clear();
            prior=null;
        }
        if(current==null)return null;

        // Once a record day is known, undated or older pages cannot lower it.
        // A missing field still breaks the adjacent observation pair below.
        bool staleDojang=prior?.RecordDay is {} known && !(current.RecordDay>=known);
        if(staleDojang)current.RecordDay=prior!.RecordDay;
        var changes=new Dictionary<Kind,GrowthNotice>();
        foreach(var (field,value) in current.Values)
        {
            var kind=field.Kind;
            if(kind is Kind.Floor or Kind.Time && staleDojang)continue;
            if(kind==Kind.Time && best.TryGetValue((Kind.Floor,""),out int top) &&
                current.Values[new(Kind.Floor)].Amount<top)continue;
            var key=(kind,value.Name.Length>0 ? value.Name:field.Slot);
            bool seen=best.TryGetValue(key,out int high);
            if(seen && high>=value.Amount)continue;
            best[key]=value.Amount;
            if(prior==null || !prior.Values.TryGetValue(field,out var old) || old.Until<=now)continue;
            // A lower floor or slower result cannot be the old personal best.
            // Times are negative seconds and the key includes the floor.
            if(kind is Kind.Floor or Kind.Time)
            {
                if(!seen)continue;
                old=old with {Amount=high};
            }
            if(kind is Kind.Gear or Kind.Stars or Kind.Ring or Kind.Set or Kind.Symbol &&
                current.GearPreset!=prior.GearPreset)continue;
            if(kind==Kind.Outfit && current.Outfit!=prior.Outfit)continue;
            if(kind is Kind.Gear or Kind.Outfit)
            {
                if(old.Name==value.Name || current.Values.Any(x=>x.Key.Kind==kind && x.Value.Name==old.Name))continue;
            }
            else if(value.Name!=old.Name || value.Amount<=old.Amount || value.Until!=old.Until)continue;
            changes.TryAdd(kind,Describe(field,old,value));
        }
        if(prior==null || changes.Count==0)return null;

        // 200 and 260 open new progression paths. Crossing a level does not
        // prove a job advancement. Prefer observed gear milestones after liberation.
        GrowthNotice? Get(Kind kind)=>changes.GetValueOrDefault(kind);
        bool milestone=prior.Level<200 || prior.Level<260 && current.Level>=260;
        return Get(Kind.Liberation) ?? Get(Kind.JobStage) ?? (milestone ? Get(Kind.Level):null) ??
            Get(Kind.Floor) ?? Get(Kind.Time) ??
            (current.Liberation>0 ? Get(Kind.Stars) ?? Get(Kind.Ring):null) ??
            Get(Kind.Core) ?? Get(Kind.Symbol) ?? Get(Kind.Level) ??
            Get(Kind.Stars) ?? Get(Kind.Ring) ?? Get(Kind.Set) ?? Get(Kind.Gear) ??
            Get(Kind.Skill) ?? Get(Kind.Outfit);
    }

    private static GrowthNotice Describe(Field field,Value old,Value value)
    {
        int a=old.Amount,b=value.Amount;
        string name=value.Name;
        var cheer=new ThoughtCue(ThoughtFeeling.Cheer,6);
        var joy=new ThoughtCue(ThoughtFeeling.Joy,2);
        var look=new ThoughtCue(ThoughtFeeling.Curious,11);
        return field.Kind switch
        {
            Kind.Liberation=>new(b switch {1=>"제네시스 무기 해방",2=>"데스티니 무기 1차 해방",
                _=>"데스티니 무기 2차 초월"},"",cheer),
            Kind.JobStage=>new($"{b}차 전직","",cheer),
            Kind.Level=>new($"캐릭터 레벨 {a} → {b}","",joy),
            Kind.Floor=>new($"무릉도장 최고 기록 {a}층 → {b}층","",cheer),
            Kind.Time=>new($"무릉도장 {field.Slot}층 기록 {-a}초 → {-b}초","",cheer),
            Kind.Stars=>new($"착용 장비 · {name} {a}성 → {b}성",name,joy,TopicKind.Equipment),
            Kind.Ring=>new($"착용 반지 · {name} {a}레벨 → {b}레벨",name,joy,TopicKind.Equipment),
            Kind.Set when a==0=>new($"{field.Slot} {b}세트 효과 적용","",joy),
            Kind.Set=>new($"{field.Slot} 효과 {a}세트 → {b}세트","",joy),
            Kind.Symbol=>new($"장착 심볼 · {name} {a}레벨 → {b}레벨",name,joy,TopicKind.Symbol),
            Kind.Core=>new($"헥사 코어 · {name} {a}레벨 → {b}레벨",name,joy),
            Kind.Skill=>new($"6차 스킬 표시 레벨 · {name} {a} → {b}",name,look,TopicKind.Skill),
            Kind.Gear=>new($"착용 장비 변경 · {field.Slot} · {name}",name,look,TopicKind.Equipment),
            Kind.Outfit=>new($"코디 변경 · {field.Slot} · {name}",name,look,TopicKind.Outfit),
            _=>throw new ArgumentOutOfRangeException(nameof(field))
        };
    }

    private static Snapshot? Read(IReadOnlyDictionary<string,JsonElement> pages,
        DateTimeOffset captured,DateTimeOffset now)
    {
        JsonElement Page(string key)=>pages.TryGetValue(key,out var page) ? page:default;
        var basic=Page("basic");
        if(!Unique(basic) || Name(basic,"character_class") is not {} job ||
           Number(basic,"character_level") is not (>=1 and <=350 and var level))return null;
        // A non-null reference date identifies a historical lookup. The
        // character ID is bound by the caller. Only compare page metadata here.
        foreach(var key in new[]{"basic","item-equipment","cashitem-equipment","symbol-equipment",
                                 "dojang","hexamatrix","set-effect","skill-6","pet-equipment"})
        {
            if(!pages.TryGetValue(key,out var page))continue;
            if(!Unique(page) || page.TryGetProperty("date",out var d) && d.ValueKind!=JsonValueKind.Null ||
               page.TryGetProperty("character_class",out _) && Name(page,"character_class")!=job ||
               page.TryGetProperty("world_name",out _) && basic.TryGetProperty("world_name",out _) &&
               Name(page,"world_name")!=Name(basic,"world_name"))return null;
        }
        var status=Number(basic,"liberation_quest_clear");
        var s=new Snapshot(job,level,status is >=0 and <=3 ? status:null);
        s.Values[new(Kind.Level)]=new(level);
        if(s.Liberation is {} step)s.Values[new(Kind.Liberation)]=new(step);
        if(Number(basic,"character_class_level") is >=1 and <=6 and var stage &&
            (stage<5 || stage==5 && level>=200 || stage==6 && level>=260))
            s.Values[new(Kind.JobStage)]=new(stage);

        ReadDojang(s,Page("dojang"),captured);
        ReadGear(s,Page("item-equipment"),now,false);
        ReadGear(s,Page("cashitem-equipment"),now,true);
        if(s.GearPreset!=null)ReadSets(s,Page("set-effect"));
        if(level>=200 && (s.GearPreset!=null || !pages.ContainsKey("item-equipment")))
            ReadLevels(s,Page("symbol-equipment"),Kind.Symbol,"symbol","symbol");
        if(level>=260 && StorySelection.Text(basic,"character_class_level") is null or "6")
        {
            ReadLevels(s,Page("hexamatrix"),Kind.Core,"character_hexa_core_equipment","hexa_core");
            if(!s.EventLevels && Number(Page("skill-6"),"character_skill_grade")==6)
                ReadLevels(s,Page("skill-6"),Kind.Skill,"character_skill","skill");
        }
        return s;
    }

    private static void ReadDojang(Snapshot s,JsonElement page,DateTimeOffset captured)
    {
        if(Number(page,"dojang_best_floor") is not (>0 and var floor))return;
        if(page.TryGetProperty("date_dojang_record",out var date))
        {
            if(date.ValueKind!=JsonValueKind.String)return;
            if(DateOnly.TryParseExact(date.GetString(),"yyyy-MM-dd",CultureInfo.InvariantCulture,
                DateTimeStyles.None,out var day))s.RecordDay=day;
            else if(Instant(date) is {} at)s.RecordDay=KoreanCalendar.Day(at);
            else return;
            if(s.RecordDay>KoreanCalendar.Day(captured))return;
        }
        s.Values[new(Kind.Floor)]=new(floor);
        if(Number(page,"dojang_best_time") is >0 and var seconds)
            s.Values[new(Kind.Time,floor.ToString(CultureInfo.InvariantCulture))]=new(-seconds);
    }

    private static void ReadLevels(Snapshot s,JsonElement page,Kind kind,string list,string prefix)
    {
        var rows=Rows(page,list,prefix+"_name");
        if(rows==null)return;
        foreach(var (name,row) in rows)
        {
            // Skill levels may reflect bonuses. A changed displayed value is
            // not a learned core, and active event levels make it ambiguous.
            if(kind==Kind.Core && Number(row,"hexa_core_event_level")>0)s.EventLevels=true;
            if(Number(row,prefix+"_level") is not (>0 and var level))continue;
            s.Values[new(kind,name)]=new(level,name);
        }
    }

    private static void ReadSets(Snapshot s,JsonElement page)
    {
        var rows=Rows(page,"set_effect","set_name");
        if(rows==null)return;
        foreach(var (name,row) in rows)
        {
            if(Number(row,"total_set_count") is not (>0 and var total) ||
               !row.TryGetProperty("set_effect_info",out var active) || active.ValueKind!=JsonValueKind.Array)continue;
            int highest=0;
            foreach(var effect in active.EnumerateArray())
            {
                if(!Unique(effect) || Number(effect,"set_count") is not (>0 and var count) || count>total)
                {highest=-1;break;}
                highest=Math.Max(highest,count);
            }
            // An explicit empty active list is evidence of no applied bonus.
            if(highest>=0)s.Values[new(Kind.Set,name)]=new(highest);
        }
    }

    private static void ReadGear(Snapshot s,JsonElement page,DateTimeOffset now,bool cash)
    {
        if(Number(page,"preset_no") is not (>=0 and <=3 and var preset))return;
        string list="item_equipment";
        string prefix=cash ? "cash_item":"item";
        if(cash)
        {
            if(Number(page,"character_look_mode") is not (>=0 and <=1 and var mode) ||
               mode==1 && s.Job is not ("제로" or "엔젤릭버스터") ||
               Number(page,"world_share_master_label_activate_flag")!=0)return;
            s.Outfit=new(preset,mode);
            list=mode==0 ? "cash_item_equipment_base":"additional_cash_item_equipment_base";
        }
        var rows=Rows(page,list,prefix+"_equipment_slot");
        if(rows==null)return;
        foreach(var (slot,row) in rows)
        {
            if(slot.Contains("예비",StringComparison.Ordinal) || Name(row,prefix+"_name") is not {} name ||
               !row.TryGetProperty("date_expire",out var date))continue;
            var end=Instant(date);
            if(date.ValueKind!=JsonValueKind.Null && (end==null || end<=now))continue;
            s.Values[new(cash?Kind.Outfit:Kind.Gear,slot)]=new(0,name,end);
            if(cash)continue;
            s.GearPreset=preset;
            if(Number(row,"starforce_scroll_flag")==0 &&
               Number(row,"starforce") is >=0 and <=30 and var stars &&
               !(slot=="무기" && name.StartsWith("데스티니 ",StringComparison.Ordinal) && stars>25))
                s.Values[new(Kind.Stars,slot)]=new(stars,name,end);
            if(slot.Contains("반지",StringComparison.Ordinal) &&
               Number(row,"special_ring_level") is >=1 and <=6 and var ring)
                s.Values[new(Kind.Ring,slot)]=new(ring,name,end);
        }
    }

    private static DateTimeOffset? Instant(JsonElement date)
    {
        if(date.ValueKind!=JsonValueKind.String || date.GetString() is not {Length:>=17} text ||
           !(text.EndsWith('Z') || text[^6] is '+' or '-' && text[^3]==':') ||
           !date.TryGetDateTimeOffset(out var value))return null;
        return value;
    }

    // Reject ambiguous rows rather than letting a duplicate field or slot win.
    private static bool Unique(JsonElement obj)
    {
        if(obj.ValueKind!=JsonValueKind.Object)return false;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in obj.EnumerateObject())if(!seen.Add(p.Name))return false;
        return true;
    }
    private static Dictionary<string,JsonElement>? Rows(JsonElement page,string list,string key)
    {
        if(page.ValueKind!=JsonValueKind.Object || !page.TryGetProperty(list,out var rows) ||
           rows.ValueKind!=JsonValueKind.Array || rows.GetArrayLength()>512)return null;
        var result=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        foreach(var row in rows.EnumerateArray())
            if(!Unique(row) || Name(row,key) is not {} name || !result.TryAdd(name,row))return null;
        return result;
    }
    private static string? Name(JsonElement obj,string key) =>
        obj.ValueKind==JsonValueKind.Object && obj.TryGetProperty(key,out var p) &&
        p.ValueKind==JsonValueKind.String && p.GetString() is {Length:>0 and <=128} name &&
        !string.IsNullOrWhiteSpace(name) && !name.Any(char.IsControl) ? name:null;
    private static int? Number(JsonElement obj,string key)=>StorySelection.Number(obj,key);
}
