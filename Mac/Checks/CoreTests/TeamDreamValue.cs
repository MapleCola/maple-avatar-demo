using System.Text.Json;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamDreamValue()
    {
        var start=new DateTimeOffset(2026,12,27,0,0,0,TimeSpan.FromHours(9));
        var beltEnd=start.AddMinutes(1);
        var cupEnd=start.AddMinutes(2);
        var markEnd=start.AddMinutes(3);
        static object Gear(string name,string slot,string code,string? end)=>
            new {item_name=name,item_equipment_slot=slot,item_icon=StorySelection.Static+"item/icon/"+code,
                 starforce="17",date_expire=end};
        StorySelection Select(string? beltExpiry,string cupSlot="포켓 아이템",string markSlot="얼굴장식")
        {
            var pages=new Dictionary<string,JsonElement>
            {
                ["basic"]=JsonSerializer.SerializeToElement(new {character_class="비숍",character_level=278,
                    liberation_quest_clear="1"}),
                ["item-equipment"]=JsonSerializer.SerializeToElement(new {item_equipment=new[]{
                    Gear("골든 클로버 벨트","벨트","Belt",beltExpiry),
                    Gear("핑크빛 성배",cupSlot,"Cup1",cupEnd.ToString("O")),
                    Gear("트와일라이트 마크",markSlot,"Mark",markEnd.ToString("O")),
                    Gear("장갑","장갑","Glove",null)
                }})
            };
            return StorySelection.Read(pages,start,start.AddDays(30),start);
        }
        var current=Select(beltEnd.ToUniversalTime().ToString("O"));
        var goals=current.Subjects.Where(t=>t.Kind==TopicKind.Goal).ToDictionary(t=>t.Name);
        Check(goals["몽환의 벨트"].Until==beltEnd &&
              goals["저주받은 청의 마도서"].Until==cupEnd &&
              goals["루즈 컨트롤 머신 마크"].Until==markEnd,
              "each proposed goal expires at the instant its supporting equipment expires");

        var pixels=new byte[360000];
        for(int y=144;y<156;y++)for(int x=144;x<156;x++)pixels[4*(300*y+x)+3]=255;
        var goal=goals["몽환의 벨트"].WithPicture(Frame.FromIcon(pixels));
        var clock=new StoryClock(beltEnd.AddTicks(-1));
        var faces=new GreetingFrames(new RestFrames(new Library(),clock));
        var album=faces.Rest.Stories;
        album.Replace(faces,current.Profile,[goal]);
        var reserved=DreamLoot.Pick(faces,new Random(19),null);
        Check(reserved!=null && DreamLoot.Current(reserved,goal.Icon) &&
              album.Value(goal.Icon,clock.At).Reason==ItemMemory.Goal,
              "the qualifying belt still supports an automatic dream one tick before expiry");
        clock.At=beltEnd;
        Check(album.Profile.Live(clock.At) && !album.Has(goal) && album.Find(goal.Key)==null &&
              !album.Pin(goal.Key) && !DreamLoot.Current(reserved!,goal.Icon) &&
              DreamLoot.CandidateCount(faces)==0 && DreamLoot.Pick(faces,new Random(19),null)==null,
              "a reserved or new automatic dream cannot outlive the belt even though its profile is current");
        var pinnedClock=new StoryClock(start);
        var pinnedFaces=new GreetingFrames(new RestFrames(new Library(),pinnedClock));
        var pinnedAlbum=pinnedFaces.Rest.Stories;
        pinnedAlbum.Replace(pinnedFaces,current.Profile,[goal]);
        Check(pinnedAlbum.Pin(goal.Key) && pinnedAlbum.Pinned==goal,
              "a goal supported by a live belt can be pinned");
        pinnedClock.At=beltEnd;
        Check(pinnedAlbum.Pinned==null && !DreamLoot.Available(pinnedFaces),
              "the pinned goal retires with its supporting belt");

        Check(Select(null).Subjects.Single(t=>t.Name=="몽환의 벨트").Until==null &&
              new[]{start.ToString("O"),"2026-12-27T00:01:00","unknown"}.All(value=>
                  !Select(value).Subjects.Any(t=>t.Name=="몽환의 벨트")),
              "permanent belts retain goals while expired or ambiguous belts cannot create one");
        Check(new[]{"2026-12-29Z","01/02/2027 00:00:00+09:00"}.All(value=>
                  !Select(value).Subjects.Any(t=>t.Name is "골든 클로버 벨트" or "몽환의 벨트")) &&
              Select("2026-12-27T00:01+09:00").Subjects.Single(t=>t.Name=="골든 클로버 벨트").Until==beltEnd &&
              Select("2026-12-26T15:01:00Z").Subjects.Single(t=>t.Name=="골든 클로버 벨트").Until==beltEnd,
              "a missing time or ambiguous day order cannot create an equipment source or dream");
        Check(!Select(null,"모자","신발").Subjects.Any(t=>
                   t.Name is "저주받은 청의 마도서" or "루즈 컨트롤 머신 마크"),
              "a matching equipment name in a different slot never supplies a goal");
    }
}
