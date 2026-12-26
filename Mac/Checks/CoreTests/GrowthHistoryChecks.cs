using System.Text.Json;
using static Avatar.Checks;

namespace Avatar;

internal static class GrowthHistoryChecks
{
    private sealed class Clock : TimeProvider
    {
        internal DateTimeOffset Now=new(2026,12,27,10,0,0,TimeSpan.FromHours(9));
        public override DateTimeOffset GetUtcNow()=>Now;
    }

    private static JsonElement Json<T>(T value)=>JsonSerializer.SerializeToElement(value);
    private static Dictionary<string,JsonElement> Sheet(int level=276,int? liberated=0,string job="비숍",
        string? date=null,int? stage=6)=>new()
    {
        ["basic"]=Json(new {date,character_class=job,character_level=level,
            character_class_level=stage?.ToString(),liberation_quest_clear=liberated?.ToString()})
    };

    private static object Item(string name,string slot="벨트",int? stars=17,string? end=null,
        string? scroll="0",int? ring=null,string shape="외형")=>
        new {item_equipment_slot=slot,item_name=name,item_shape_name=shape,date_expire=end,
            starforce=stars?.ToString(),starforce_scroll_flag=scroll,special_ring_level=ring};

    private static JsonElement Gear(int preset,params object[] actual)=>Json(new
    {
        preset_no=preset,item_equipment=actual,
        item_equipment_preset_1=new[]{Item("미적용 장비",stars:30)}
    });

    private static JsonElement Outfit(string name,int preset=1,string mode="0",string shared="0")=>Json(new
    {
        preset_no=preset,character_look_mode=mode,world_share_master_label_activate_flag=shared,
        cash_item_equipment_base=new[]{new {cash_item_equipment_slot="모자",cash_item_name=name,date_expire=(string?)null}},
        additional_cash_item_equipment_base=new[]{new {cash_item_equipment_slot="모자",cash_item_name="다른 "+name,date_expire=(string?)null}}
    });

    private static JsonElement Core(int level,int bonus=0)=>Json(new {character_hexa_core_equipment=new[]
        {new {hexa_core_name="시험 코어",hexa_core_level=level,hexa_core_event_level=bonus}}});
    private static JsonElement Skill(int level,string grade="6")=>Json(new {character_skill_grade=grade,
        character_skill=new[]{new {skill_name="시험 스킬",skill_level=level}}});
    private static JsonElement Symbol(int level)=>Json(new {symbol=new[]{new {symbol_name="시험 심볼",symbol_level=level}}});
    private static JsonElement Best(int floor,int seconds,string day="2026-12-27T00:00+09:00")=>
        Json(new {dojang_best_floor=floor,dojang_best_time=seconds,date_dojang_record=day});

    internal static void Run()
    {
        var clock=new Clock();
        var history=new GrowthHistory(clock);
        GrowthNotice? Next(Dictionary<string,JsonElement> sheet,GrowthHistory? who=null)
        {
            clock.Now=clock.Now.AddMinutes(1);
            return (who??history).Observe(sheet,clock.Now,clock.Now.AddDays(30));
        }
        GrowthNotice? Pair(Dictionary<string,JsonElement> a,Dictionary<string,JsonElement> b)
        {
            history.Clear();
            if(Next(a)!=null)throw new Exception("first observation cannot be a change");
            var notice=Next(b);
            if(Next(b)!=null)throw new Exception("consumed presentation replayed");
            return notice;
        }
        GrowthNotice? Pages(string endpoint,JsonElement a,JsonElement b)
        {
            var before=Sheet();
            var after=Sheet();
            before[endpoint]=a;
            after[endpoint]=b;
            return Pair(before,after);
        }
        GrowthNotice? Worn(JsonElement a,JsonElement b)=>Pages("item-equipment",a,b);
        const string belt="몽환의 벨트";
        Check(Pair(Sheet(199,stage:4),Sheet(200,stage:4)) is
            {Summary:"캐릭터 레벨 199 → 200",TopicName:"",Cue.Feeling:ThoughtFeeling.Joy} &&
            Pair(Sheet(260,stage:5),Sheet(260,stage:6))?.Summary=="6차 전직",
            "growth level crossing is separate from an observed job advancement");
        Check(Pair(Sheet(349),Sheet(350))!=null && Pair(Sheet(350),Sheet(351))==null &&
            Pair(Sheet(),Sheet(277,job:"에반"))==null && Pair(Sheet(),Sheet(277,date:"2026-12-26"))==null &&
            Next(Sheet(277))==null && Next(Sheet(278))!=null,
            "growth changing job or viewing history seeds a fresh baseline within current KMS range");
        Check(Pair(Sheet(liberated:0),Sheet(liberated:1))?.Summary=="제네시스 무기 해방" &&
            Pair(Sheet(liberated:1),Sheet(liberated:2))?.Summary=="데스티니 무기 1차 해방" &&
            Pair(Sheet(liberated:2),Sheet(liberated:3)) is {Summary:"데스티니 무기 2차 초월",TopicName:""} &&
            Pair(Sheet(liberated:null),Sheet(liberated:1))==null &&
            Pair(Sheet(liberated:3),Sheet(liberated:1))==null && Next(Sheet(liberated:3))==null,
            "growth liberation and transcendence require explicit stages, never a weapon or a reset");
        var another=new GrowthHistory(clock);
        history.Clear();
        Check(Next(Sheet(250))==null && Next(Sheet(294),another)==null &&
            Next(Sheet(251))?.Summary=="캐릭터 레벨 250 → 251" && Next(Sheet(294),another)==null &&
            Next(Sheet(250))==null && Next(Sheet(251))==null && Next(Sheet(252))!=null,
            "growth histories are isolated and a rollback plus recovery cannot repeat a level");
        history.Clear();
        Check(Next(Sheet(252))==null &&
            history.Observe(Sheet(253),clock.Now,clock.Now.AddHours(1))==null &&
            history.Observe(Sheet(260),clock.Now.AddTicks(-1),clock.Now.AddHours(1))==null &&
            history.Observe(Sheet(261),clock.Now.AddTicks(1),clock.Now.AddHours(1))==null &&
            Next(Sheet(253))?.Summary=="캐릭터 레벨 252 → 253",
            "growth equal, out of order and future captures leave the last current baseline intact");

        var active=Gear(1,Item(belt));
        var plus=Gear(1,Item(belt,stars:18));
        Check(Worn(active,plus) is {TopicName:belt,PictureKind:TopicKind.Equipment,Summary:"착용 장비 · 몽환의 벨트 17성 → 18성"} &&
            Next(new(){{"basic",Sheet()["basic"]},{"item-equipment",active}})==null &&
            Next(new(){{"basic",Sheet()["basic"]},{"item-equipment",plus}})==null,
            "growth repeated star counts describe the worn state at most once");
        Check(Worn(active,Gear(2,Item(belt,stars:19)))==null &&
            Worn(active,Gear(1,Item(belt,shape:"꾸미기"))) ==null &&
            Worn(active,Gear(1,Item(belt,stars:21,scroll:"1")))==null &&
            Worn(active,Gear(1,Item(belt,stars:22,scroll:null)))==null &&
            Worn(active,Gear(1,Item(belt,stars:31)))==null &&
            Worn(active,Gear(1,Item(belt,stars:22,end:"expired")))==null &&
            Worn(active,Gear(1,Item(belt,stars:22,end:"2026-12-27T01:00:00")))==null &&
            Worn(active,Gear(1,Item(belt,stars:22,end:"2026-12-27T01:00+09:00")))==null,
            "growth gear presets, skins, exceptional scrolls, outliers and unknown validity cannot create stars");
        Check(Worn(Gear(1,Item("골든 클로버 벨트")),plus) is
            {Summary:"착용 장비 변경 · 벨트 · 몽환의 벨트",TopicName:belt,Cue.Feeling:ThoughtFeeling.Curious} &&
            Worn(Gear(1,Item("반지 가","반지1"),Item("반지 나","반지2")),
                 Gear(1,Item("반지 나","반지1"),Item("반지 가","반지2")))==null &&
            Worn(Gear(1,Item("반지 가","반지1",ring:5)),Gear(1,Item("반지 가","반지1",ring:6)))?.Summary==
                "착용 반지 · 반지 가 5레벨 → 6레벨" &&
            Worn(Gear(1,Item("데스티니 스태프","무기",25)),Gear(1,Item("데스티니 스태프","무기",26)))==null,
            "growth distinguishes a replacement from a star increase, moved rings and capped weapons");
        Check(Worn(active,Gear(1,Item(belt,stars:22),Item("별개 장비")))==null &&
            Worn(active,Json(new {item_equipment=new[]{Item(belt,stars:22)}}))==null &&
            Worn(active,Json(new {preset_no=1,item_equipment=new[]{new {item_equipment_slot="벨트",
                item_name=belt,starforce="23",starforce_scroll_flag="0"}}}))==null &&
            Worn(active,Json(new {preset_no=1,item_equipment=Array.Empty<object>(),item_equipment_preset_1=new[]{Item(belt,stars:22)}}))==null,
            "growth duplicate slots, missing preset, absent expiration and inactive loadouts are not observations");

        Check(Pages("cashitem-equipment",Outfit("여름"),Outfit("겨울")) is
            {Summary:"코디 변경 · 모자 · 겨울",Cue.Feeling:ThoughtFeeling.Curious} &&
            Pages("cashitem-equipment",Outfit("여름"),Outfit("겨울",2))==null &&
            Pages("cashitem-equipment",Outfit("여름"),Outfit("겨울",mode:"1"))==null &&
            Pages("cashitem-equipment",Outfit("여름"),Outfit("겨울",shared:"1"))==null,
            "growth neutral clothing response stays within a single visible outfit mode and preset");
        Check(Pages("symbol-equipment",Symbol(1),Symbol(2)) is {TopicName:"시험 심볼"} &&
            Pages("hexamatrix",Core(4),Core(5)) is {TopicName:"시험 코어",PictureKind:null,Summary:"헥사 코어 · 시험 코어 4레벨 → 5레벨"} &&
            Pages("hexamatrix",Core(4),Core(4,5))==null &&
            Pages("hexamatrix",Core(0),Core(1))==null &&
            Pages("symbol-equipment",Symbol(5),Symbol(4))==null,
            "growth symbol and core progression ignores event-only bonuses and unobserved beginnings");
        Check(Pages("dojang",Best(61,720),Best(62,775))?.Summary=="무릉도장 최고 기록 61층 → 62층" &&
            Pages("dojang",Best(61,720),Best(61,719))?.Summary=="무릉도장 61층 기록 720초 → 719초" &&
            Pages("dojang",Best(61,720),Best(60,719))==null &&
            Pages("dojang",Best(61,720),Best(62,819,"2026-12-26"))==null &&
            Pages("dojang",Best(61,720),Best(62,819,"2026-12-28"))==null &&
            Pages("dojang",Best(61,720),Best(61,0))==null,
            "growth dojo record needs a higher floor or a better valid time on the same floor");
        Check(Pages("skill-6",Skill(4),Skill(5)) is {TopicName:"시험 스킬",Cue.Feeling:ThoughtFeeling.Curious} &&
            Pages("skill-6",Skill(4),Skill(5,"5"))==null &&
            Pages("skill-6",Skill(0),Skill(1))==null,
            "growth display-level changes are neutral, observed on sixth job only");
        var eventStart=Sheet();
        eventStart["skill-6"]=Skill(4);
        eventStart["hexamatrix"]=Core(4);
        var eventEnd=Sheet();
        eventEnd["skill-6"]=Skill(6);
        eventEnd["hexamatrix"]=Core(4,2);
        Check(Pair(eventStart,eventEnd)==null,"growth temporary event skills do not look permanent");
        var realGain=Sheet();
        realGain["skill-6"]=Skill(5);
        realGain["hexamatrix"]=Core(4);
        Check(Next(eventStart)==null && Next(realGain)?.TopicName=="시험 스킬",
            "growth temporary boost does not conceal later ordinary skill progress");
        var lowRecord=Sheet();
        lowRecord["dojang"]=Best(60,690);
        Check(Pages("dojang",Best(61,720),Best(60,710))==null && Next(lowRecord)==null,
            "growth faster time on a regressed floor is not a best record");
        var normal=Sheet();
        normal["item-equipment"]=active;
        normal["symbol-equipment"]=Symbol(2);
        var fallback=Sheet(275);
        fallback["item-equipment"]=plus;
        fallback["symbol-equipment"]=Symbol(3);
        Check(Pair(normal,fallback)==null,"growth lower-level snapshot cannot trigger even unrelated gear gains");
        fallback["basic"]=Sheet()["basic"];
        fallback["item-equipment"]=Gear(2,Item(belt,stars:18));
        Check(Pair(normal,fallback)==null,"growth preset switch cannot promote a different worn symbol");
        Check(Pages("cashitem-equipment",Outfit("여름",shared:"1"),Outfit("겨울",shared:"1"))==null,
            "growth shared looks cannot prove the visible base outfit");
        var zeroStart=Sheet(job:"제로");
        zeroStart["cashitem-equipment"]=Outfit("여름",mode:"1");
        var zeroEnd=Sheet(job:"제로");
        zeroEnd["cashitem-equipment"]=Outfit("겨울",mode:"1");
        Check(Pair(zeroStart,zeroEnd) is {TopicName:"다른 겨울", PictureKind:TopicKind.Outfit},"growth alternate outfit reads the current Beta slot");
        string end=clock.Now.AddMinutes(2).ToString("yyyy-MM-ddTHH:mmzzz");
        Check(Worn(Gear(1,Item(belt,end:end)),Gear(1,Item("골든 클로버 벨트")))==null &&
            Worn(Gear(1,Item(belt,end:"2027-01-01T00:00+09:00")),Gear(1,Item(belt,stars:18,end:"2027-01-01T00:00+09:00")))!=null,
            "growth expiring prior item at boundary is silent, two matching future dates compare");
        var account=Json(new {account_list=new[]{new {achievement_achieve=new[]{new {achievement_name="업적"}}}}});
        Check(Pages("achievement",Json(new {}),account)==null,"growth cannot ascribe account-wide achievements to a pet");
        var from=Sheet(276);
        from["item-equipment"]=active;
        from["symbol-equipment"]=Symbol(1);
        from["hexamatrix"]=Core(3);
        var to=Sheet(277);
        to["item-equipment"]=plus;
        to["symbol-equipment"]=Symbol(2);
        to["hexamatrix"]=Core(4);
        Check(Pair(from,to)?.TopicName=="시험 코어","growth after sixth job prefers base cores, without deferring lower changes");
        from["basic"]=Sheet(liberated:2)["basic"];
        to["basic"]=Sheet(277,2)["basic"];
        Check(Pair(from,to)?.TopicName==belt && Next(to)==null,"growth after liberation can favor one equipped item");
        to["basic"]=Sheet(277,3)["basic"];
        Check(Pair(from,to)?.Summary=="데스티니 무기 2차 초월" && Next(to)==null,"growth one highest milestone consumes the entire refresh");
        from["basic"]=Sheet(259,stage:5)["basic"];
        to["basic"]=Sheet(260,stage:5)["basic"];
        Check(Pair(from,to)?.Summary=="캐릭터 레벨 259 → 260","growth threshold does not claim sixth job");
        var baseline=Sheet();
        var changed=Sheet();
        baseline["item-equipment"]=active;
        changed["item-equipment"]=plus;
        history.Clear();
        Check(Next(baseline)==null && Next(Sheet())==null && Next(changed)==null,
            "growth no comparison through an omitted page");

        JsonElement Set(int count)=>Json(new {set_effect=new[]{new {set_name="여명의 보스 세트",total_set_count=4,
            set_effect_info=new[]{new {set_count=count}},set_option_full=new[]{new {set_count=4}}}}});
        baseline["set-effect"]=Set(2);
        changed["set-effect"]=Set(3);
        changed["item-equipment"]=active;
        Check(Pair(baseline,changed)?.Summary=="여명의 보스 세트 효과 2세트 → 3세트",
            "growth active set effects take precedence over inventory or inactive options");
        baseline["set-effect"]=Json(new {set_effect=new[]{new {set_name="여명의 보스 세트",
            total_set_count=1,set_effect_info=Array.Empty<object>()}}});
        changed["set-effect"]=Set(2);
        Check(Pair(baseline,changed)?.Summary=="여명의 보스 세트 2세트 효과 적용",
            "growth first active set bonus requires an explicit prior empty list");
        baseline["set-effect"]=Json(new {set_effect=new[]{new {set_name="여명의 보스 세트",total_set_count=1}}});
        Check(Pair(baseline,changed)==null,"growth missing active bonuses do not mean zero active bonuses");
        baseline["set-effect"]=Set(2);
        changed["set-effect"]=Set(3);
        changed["item-equipment"]=Gear(2,Item(belt));
        Check(Pair(baseline,changed)==null,"growth set changes across a preset switch are silent");
        changed["item-equipment"]=Json(new {date="2026-12-12",preset_no=1,item_equipment=new[]{Item(belt,stars:22)}});
        Check(Pair(baseline,changed)==null,"growth stale side page is never used as a current item");
        using var duplicate=JsonDocument.Parse("""{"character_class":"비숍","character_level":276,"character_level":280}""");
        Check(Pair(Sheet(),new(){{"basic",duplicate.RootElement}})==null &&
            Pair(Sheet(),new(){{"basic",Sheet(277)["basic"]},{"symbol-equipment",Json(new {character_class="에반"})}})==null,
            "growth duplicate basic keys and inconsistent jobs are not proof");

        history.Clear();
        var start=clock.Now;
        Check(history.Observe(Sheet(),start,start.AddMinutes(1))==null &&
            Next(Sheet(277))==null && Next(Sheet(278))!=null,
            "growth prior expiration boundary starts over");
        history.Clear();
        Check(Next(Sheet())==null &&
            history.Observe(Sheet(277),clock.Now=clock.Now.AddMinutes(1),clock.Now)==null &&
            Next(Sheet(278))==null,"growth expired incoming update cannot trigger a delayed change");
        history.Clear();
        start=clock.Now;
        history.Observe(Sheet(),start,start.AddDays(45));
        clock.Now=start.AddDays(30);
        Check(history.Observe(Sheet(277),clock.Now,start.AddDays(45))==null &&
            Next(Sheet(278))!=null,"growth hard 30 day lifetime overrides a longer provider deadline");
    }
}
