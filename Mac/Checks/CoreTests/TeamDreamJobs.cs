using System.Text.Json;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamDreamJobs()
    {
        var now=ItemDreamPolicy.Winter.AddDays(1);
        static object Gear(string slot,string name,string code)=>new {
            item_equipment_slot=slot,item_name=name,
            item_icon=StorySelection.Static+"item/icon/"+code,date_expire=(string?)null};
        TopicSource[] Read(string job,params object[] gear)
        {
            var pages=new Dictionary<string,JsonElement>{
                ["basic"]=JsonSerializer.SerializeToElement(new {character_class=job,character_level=280}),
                ["item-equipment"]=JsonSerializer.SerializeToElement(new {
                    item_equipment=gear.Prepend(Gear("무기","일반 무기","TestWeapon")),
                    item_equipment_preset_1=new[] {Gear("벨트","몽환의 벨트","TestPreset")}})};
            return StorySelection.Read(pages,now,now.AddDays(20),now).Subjects;
        }
        static bool Worn(TopicSource[] sheet,string name)=>sheet.Any(t=>t.Kind==TopicKind.Equipment && t.Name==name);
        static bool Goal(TopicSource[] sheet,string name)=>sheet.Any(t=>t.Kind==TopicKind.Goal && t.Name==name);
        const string ring="여명의 가디언 엔젤 링",blue="저주받은 청의 마도서";
        const string mage="미트라의 분노 : 마법사",warrior="미트라의 분노 : 전사";
        const string bishop="아스트라 아케인 실드 (비숍)",hour="아스트라 아워글라스";
        var good=Read("비숍",Gear("포켓 아이템","핑크빛 성배","TestCup"),
            Gear("얼굴장식","트와일라이트 마크","TestFace"),Gear("벨트","골든 클로버 벨트","TestBelt"),
            Gear("엠블렘",mage,"TestBadge"),Gear("보조무기",bishop,"TestShield"));
        Check(Goal(good,blue) && Goal(good,"루즈 컨트롤 머신 마크") && Goal(good,"몽환의 벨트") &&
            !Goal(good,mage) && Worn(good,mage) && Worn(good,bishop) && !Worn(good,"몽환의 벨트"),
            "matching equipment opens the right goals, suppresses a worn emblem and ignores inactive presets");
        var rings=Read("제로",Gear("반지1","실버블라썸 링","TestRing1"),Gear("반지2","마이스터링","TestRing2"),
            Gear("반지3","거대한 공포","TestRing3"),Gear("반지4",ring,"TestRing4"),
            Gear("펜던트","고통의 근원","TestNeck1"),Gear("펜던트2","죽음의 맹세","TestNeck2"),
            Gear("예비 특수 반지","예비 장비","TestSpare"),Gear("보조무기",hour,"TestGlass"));
        Check(rings.Count(t=>t.Kind==TopicKind.Equipment)==8 && Worn(rings,ring) && Worn(rings,"실버블라썸 링") &&
            Worn(rings,hour) && !Worn(rings,"예비 장비") && Goal(rings,warrior) && !Goal(rings,mage),
            "four rings and both pendants coexist without admitting a reserve ring");
        var ordinary=Read("제로",Gear("반지1","가디언 엔젤 링","TestOrdinary"));
        Check(Worn(ordinary,"가디언 엔젤 링") && !Worn(ordinary,ring),"ordinary Guardian Angel ring is not a worn Dawn ring");
        var same=Read("비숍",Gear("포켓 아이템",blue,"TestBook"),Gear("벨트","몽환의 벨트","TestOwnBelt"),
            Gear("엠블렘",mage,"bad?icon"));
        Check(Worn(same,blue) && Worn(same,"몽환의 벨트") && !Goal(same,blue) && !Goal(same,"몽환의 벨트") &&
            !Worn(same,mage) && !Goal(same,mage),"missing icon does not invent a wish for already equipped gear");
        bool duplicate=false;
        try{Read("제로",Gear("반지3","반지 가","TestA"),Gear("반지3","반지 나","TestB"));}
        catch(LoadError){duplicate=true;}
        Check(duplicate,"duplicate physical slot is rejected even though different ring slots are legal");
        var wrong=Read("비숍",Gear("귀고리","핑크빛 성배","TestCup"),Gear("펜던트","트와일라이트 마크","TestFace"),
            Gear("반지5",ring,"TestBadRing"),Gear("모자","몽환의 벨트","TestBadBelt"));
        Check(!Goal(wrong,blue) && !Goal(wrong,"루즈 컨트롤 머신 마크") &&
            wrong.Count(t=>t.Kind==TopicKind.Equipment)==1 && !Worn(Read("비숍",Gear("장갑",blue,"TestGlove")),blue),"inconsistent equipment slots cannot seed goals or dreams");
        var swapped=Read("제로",Gear("엠블렘",mage,"TestMage"),Gear("보조무기",bishop,"TestBishop"));
        Check(!Worn(swapped,mage) && !Worn(swapped,bishop) && !Worn(Read("비숍",Gear("엠블렘",warrior,"TestWar")),warrior),
            "known wrong-class emblems and Bishop shield are excluded");
        const string shield="아스트라 루인 포스실드";
        bool Accepts(string job,string item)=>Worn(Read(job,Gear("보조무기",item,"TestSub")),item);
        Check(Accepts("데몬슬레이어",shield) && Accepts("데몬어벤져","루인 포스실드") &&
            !Accepts("비숍",hour) && !Accepts("제로",shield) && !Accepts("제로","루인 포스실드") &&
            !Accepts("비숍","아스트라 보조무기 상자") && !Accepts("비숍","아스트라 보조무기 전용 주문서"),
            "only the matching class keeps restricted subweapons, never Astra chests or scrolls");
    }
}
