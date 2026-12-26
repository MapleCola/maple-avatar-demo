using System.Text.Json;
namespace Avatar;
internal static partial class Checks
{
    private sealed class StoryClock(DateTimeOffset start):TimeProvider
    {
        internal DateTimeOffset At=start;
        public override DateTimeOffset GetUtcNow()=>At;
    }

    private static void PartnerStoriesChecks()
    {
        static Frame Field(byte code)
        {
            var data=new byte[360000];
            for(int y=140;y<163;y++)for(int x=140;x<162;x++)
            {
                int i=4*(y*300+x);
                data[i]=code;data[i+3]=255;
            }
            return new Frame(System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
                System.Windows.Media.PixelFormats.Pbgra32,null,data,1200),true);
        }
        var t=ItemDreamPolicy.Winter;
        var clock=new StoryClock(t.AddDays(1));
        var me=new PartnerProfile("비숍",290,true,2,t,t.AddDays(35));
        var book=new PartnerTopic("저주받은 청의 마도서",TopicKind.Equipment,Field(1),"포켓 아이템",0,5);
        var ring=new PartnerTopic("여명의 가디언 엔젤 링",TopicKind.Equipment,Field(2),"반지3",18,10);
        var wish=new PartnerTopic("루즈 컨트롤 머신 마크",TopicKind.Goal,Field(3),"얼굴장식");
        var rest=new RestFrames(new Library(),clock);
        var faces=new GreetingFrames(rest);
        var album=rest.Stories;
        album.Replace(faces,me,[book,ring,wish]);
        var other=new RestFrames(new Library(),clock);
        Check(!other.Stories.Present && DreamLoot.CandidateCount(faces)==2 && album.Topics.Count==3,
            "set item and spellbook may be remembered; unpinned goal never self-reports");
        Check(album.Pin(wish.Key) && album.Pinned==wish && DreamLoot.CandidateCount(faces)==3 &&
            !album.Pin(book.Key) && !other.Stories.Pin(wish.Key) && album.Pin(null),
            "manual pin belongs to one current pet and only a real goal can be pinned");
        Check(ItemDreamPolicy.WinterInterest(t.AddTicks(-1))==0 && ItemDreamPolicy.WinterInterest(t)==1 &&
              ItemDreamPolicy.WinterInterest(t.AddDays(7))==.5 && ItemDreamPolicy.WinterInterest(t.AddDays(14))==0,
              "temporary attention starts on effective KST day and fades out after 14 days");
        double Bonus(PartnerTopic candidate,PartnerProfile? p=null)=>ItemDreamPolicy.Evaluate(p??me,candidate,false,t).Added;
        Check(Bonus(book)>0 && Bonus(book with{Cuts=0})==0 && Bonus(book with{Cuts=255})==0 &&
            Bonus(book with{Cuts=null})==0 && Bonus(book,me with{AsOf=t.AddDays(-1)})==0 &&
            Bonus(book with{Kind=TopicKind.Goal})==0 && Bonus(book with{Until=t})==0 &&
            Bonus(book with{Name="핑크빛 성배"})==0,
            "count sentinel, stale, expired, unequipped and obsolete upgrades never acquire a sale bonus");
        var astr=book with{Name="아스트라 아케인 실드 (비숍)"};
        Check(Bonus(astr)==0 && Bonus(astr with{FinalAstra=true})>0 && Bonus(ring)==0 &&
            Bonus(book with{Name="몽환의 벨트"})==0 && Bonus(book with{Name="아스트라 아워글라스"})==0 &&
            Bonus(book with{Name="아스트라 아워글라스"},me with{Job="제로"})>0,
            "winter changes apply to the right class, not every Astra or event chest");
        Check(ItemDreamPolicy.Evaluate(me,book with{Name="제네시스 스태프"},true,t).Weight==0 &&
            ItemDreamPolicy.Evaluate(me,book with{Name="데스티니 스태프"},true,t).Weight==0 &&
            ItemDreamPolicy.Evaluate(me with{Dawn=null},ring,false,t).Weight==0,
            "liberation and incomplete sets are not random jackpots");
        int Count(int day)
        {
            clock.At=t.AddDays(day);
            int n=0;
            var rng=new Random(247);
            for(int i=0;i<20000;i++)
                if(DreamLoot.Pick(faces,rng,null)?[0].Frame==book.Icon)n++;
            return n;
        }
        int first=Count(0), middle=Count(7), ordinary=Count(14);
        Check(first>middle && middle>ordinary && ordinary==Count(15) &&
            DreamLoot.Pick(faces,new Random(4),book.Icon.Fingerprint)?[0].Frame==ring.Icon,
            $"two eligible icons out of 20000 seeded selections: book days 0/7/14={first}/{middle}/{ordinary}");
        clock.At=t.AddDays(30);
        Check(DreamLoot.CandidateCount(faces)==0 && !DreamLoot.Available(faces) && album.Topics.Count==0 &&
            DreamLoot.Pick(faces,new Random(4),null)==null,"30 day cap overrides a longer provider deadline");
        clock.At=t.AddDays(1);
        album.Pin(wish.Key);
        album.Replace(faces,me,[book,ring,wish,wish with{Kind=TopicKind.Equipment,Icon=Field(31)}]);
        Check(album.Pinned==null && album.Topics.Count==3 && album.Pin(null),"acquired item retires an old wish");
        rest.Clear();
        Check(!album.Present && !DreamLoot.Available(faces),"disposing a library retires all icon state");

        JsonElement Parse(string s)=>JsonSerializer.Deserialize<JsonElement>(s);
        var pages=new Dictionary<string,JsonElement>
        {
            ["basic"]=Parse("""{"character_class":"비숍","character_level":290,"liberation_quest_clear":"1"}"""),
            ["item-equipment"]=Parse("""
            {"item_equipment":[
             {"item_equipment_slot":"포켓 아이템","item_name":"저주받은 청의 마도서","item_icon":"https://open.api.nexon.com/static/maplestory/item/icon/ABCDE","item_shape_icon":"https://open.api.nexon.com/static/maplestory/item/icon/BBBBA","cuttable_count":"5","date_expire":null},
             {"item_equipment_slot":"예비 특수 반지","item_name":"예비","item_icon":"https://open.api.nexon.com/static/maplestory/item/icon/ZZZZZ","date_expire":null},
             {"item_equipment_slot":"벨트","item_name":"가짜","item_icon":"https://open.api.nexon.com/static/maplestory/item/icon/BBBBB","date_expire":"2026-12-18T00:00+09:00"}],
             "item_equipment_preset_1":[{"item_name":"예비 장비","date_expire":null}]}
            """),
            ["pet-equipment"]=Parse("""
            {"pet_activate_flag":"1","pet_1_icon":"https://open.api.nexon.com/static/maplestory/item/icon/KKKKK","pet_1_date_expire":null,
             "world_share_pet_1_icon":"https://open.api.nexon.com/static/maplestory/item/icon/WWWWW","world_share_pet_1_date_expire":null}
            """),
            ["skill-6"]=Parse("""
            {"character_skill_grade":"6","character_skill":[{"skill_level":0,"skill_name":"미습득","skill_icon":"https://open.api.nexon.com/static/maplestory/skill/icon/AAAAA"},
            {"skill_level":2,"skill_name":"테스트","skill_icon":"https://open.api.nexon.com/static/maplestory/skill/icon/PPPPP"}]}
            """)
        };
        var set=StorySelection.Read(pages,t,t.AddDays(20),clock.At,includeGoals:false);
        Check(set.Subjects.Length==3 && set.Subjects[0].Url.EndsWith("ABCDE") && set.Subjects[0].Cuts==5 &&
            set.Subjects[1].Url.EndsWith("WWWWW") && set.Subjects[2].Name=="테스트",
            "only actual current gear, active pet family and learned skills survive source parsing");
        var u=set.Subjects[0].Url;
        Check(new[]{u+"?",u+"?a=b",u+"#a",u+"/../",u+"/more",u+"\n",u.Replace("https","http"),
            u.Replace("open.api.nexon.com","open.api.nexon.com.example.com"),u.Replace("item","fake")}.All(s=>!StorySelection.PublicIcon(s)),
            "no untrusted icon routes, parameters or credentials accepted");
    }
}
