using System.Text.Json;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamDreamSets()
    {
        const string dawn="여명의 보스 세트",ring="여명의 가디언 엔젤 링",ear="에스텔라 이어링";
        var at=ItemDreamPolicy.Winter.AddDays(1);
        static object Item(string name,string slot,string code)=>new
        {
            item_name=name,item_equipment_slot=slot,item_icon=StorySelection.Static+"item/icon/"+code,
            date_expire=(string?)null
        };
        static object Set(string name,int total,params int[] active)=>new
        {
            set_name=name,total_set_count=total,
            set_effect_info=active.Select(count=>new {set_count=count}).ToArray(),
            set_option_full=new[]{new {set_count=2},new {set_count=3},new {set_count=4}}
        };
        var r=Item(ring,"반지1","TestRing");
        var p=Item("데이브레이크 펜던트","펜던트","TestPendant");
        var e=Item(ear,"귀고리","TestEar");
        var m=Item("트와일라이트 마크","얼굴장식","TestMark");
        StorySelection Read(object[] items,params object[] rows)
        {
            var pages=new Dictionary<string,JsonElement>
            {
                ["basic"]=JsonSerializer.SerializeToElement(new
                    {character_class="히어로",character_level=273,liberation_quest_clear="1"}),
                ["item-equipment"]=JsonSerializer.SerializeToElement(new {item_equipment=items}),
                ["set-effect"]=JsonSerializer.SerializeToElement(new {set_effect=rows})
            };
            return StorySelection.Read(pages,at,at.AddDays(1),at);
        }
        static bool Goal(StorySelection s,string name)=>
            s.Subjects.Any(t=>t.Kind==TopicKind.Goal && t.Name==name);

        var data=new byte[360000];
        for(int y=140;y<160;y++)for(int x=140;x<160;x++)data[4*(y*300+x)+3]=255;
        var picture=Frame.FromIcon(data);
        var rest=new RestFrames(new Library(),new StoryClock(at));
        var faces=new GreetingFrames(rest);
        int RingDreams(StorySelection s)
        {
            var worn=s.Subjects.Single(t=>t.Kind==TopicKind.Equipment && t.Name==ring);
            rest.Stories.Replace(faces,s.Profile,[worn.WithPicture(picture)]);
            return DreamLoot.CandidateCount(faces);
        }

        var two=Set(dawn,2,2);
        var ok=Read([r,p],two);
        Check(ok.Profile.Dawn==2 && RingDreams(ok)==1 && Goal(ok,ear) && !Goal(ok,ring),
            "one active Dawn bonus remembers the worn ring once and does not offer it again");
        var clip=DreamLoot.Pick(faces,new Random(31),null) ?? throw new Exception("missing active set dream");
        var empty=Read([r,p],Set(dawn,2));
        Check(RingDreams(empty)==0 && !DreamLoot.Current(clip,picture) && !Goal(empty,ear),
            "explicitly empty active effects override the full option catalog and retire the old dream");
        var one=Read([p],Set(dawn,1));
        Check(one.Profile.Dawn==1 && Goal(one,ring) && Goal(one,ear),
            "one real piece without a bonus may still lead to a second-piece goal");
        var full=Read([r,p,e,m],Set(dawn,4,4,3,2));
        Check(full.Profile.Dawn==4 && RingDreams(full)==1 && !Goal(full,ring) && !Goal(full,ear),
            "all active tiers in one set row count once, irrespective of order");
        var single=Set(dawn,1);
        var invalid=new[]
        {
            Read([r,p],single,two),Read([r,p],two,single),Read([r,p],two,two),
            Read([r,p],Set(dawn,2,3)),Read([r,p],Set(dawn,2,0)),
            Read([r,p],new {set_name=dawn,total_set_count=2,set_effect_info="invalid"})
        };
        Check(invalid.All(s=>RingDreams(s)==0 && !Goal(s,ear) && !Goal(s,ring)),
            "duplicate set rows in either order and impossible tiers cannot supply set evidence");
        var unrelated=Set("별개 세트",3,3);
        Check(RingDreams(Read([r,p],unrelated,two,unrelated))==1 &&
            RingDreams(Read([r,p],Set(dawn,2,2,2)))==1,
            "other sets and repeated descriptions within a tier never double the dream weight");
        var bare=Read([r,p],new {set_name=dawn,total_set_count=2});
        Check(bare.Profile.Dawn==2,"a count-only sheet retains the existing profile metadata");
        var mark=Read([m,p],two);
        var goal=mark.Subjects.Single(t=>t.Kind==TopicKind.Goal && t.Name=="루즈 컨트롤 머신 마크");
        var wish=goal.WithPicture(picture);
        Check(ItemDreamPolicy.Evaluate(mark.Profile,wish,false,at).Weight==0 &&
            ItemDreamPolicy.Evaluate(mark.Profile,wish,true,at).Reason==ItemMemory.Wish,
            "replacing one of two Dawn pieces remains a manual wish, never an automatic upgrade");
        rest.Clear();
    }
}
