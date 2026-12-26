namespace Avatar;

internal static partial class Checks
{
    // Replay the near-expiry pair without other loaded motions.
    // Use the same synthetic frame treatment as the existing recall test.
    private static void TeamDreamRaritySparse()
    {
        static Frame Tile(byte value)
        {
            var raw=new byte[300*300*4];
            for(int y=143;y<157;y++)for(int x=143;x<157;x++)
            {
                int k=4*(y*300+x);
                raw[k]=value;
                raw[k+3]=255;
            }
            return Frame.FromIcon(raw);
        }
        var start=ItemDreamPolicy.Winter;
        var clock=new StoryClock(start.AddDays(13.99));
        var rest=new RestFrames(new Library(),clock);
        var faces=new GreetingFrames(rest);
        var stories=rest.Stories;
        var profile=new PartnerProfile("비숍",230,false,null,start,start.AddDays(30));
        var cup=new PartnerTopic("핑크빛 성배",TopicKind.Equipment,Tile(18),"포켓 아이템",Cuts:5);
        var belt=new PartnerTopic("몽환의 벨트",TopicKind.Goal,Tile(67),"벨트");
        stories.Replace(faces,profile,[cup,belt]);
        Check(stories.Pin(belt.Key) && DreamLoot.CandidateCount(faces)==2 &&
            stories.Value(cup.Icon,clock.At).Weight is >0 and <.001,
            "the sparse shelf has one pinned goal and one almost faded item");
        var life=new LocalLife(new Random(572021));
        var body=rest.Expressions[1].Frame=Sample.Make(rest.Expressions[1]);
        var seen=new List<Frame>();
        for(int i=0;i<4096 && seen.Count<=2;i++)
        {
            var clip=life.PickDream(faces,DayMode.Rest,default);
            if(clip==null)continue;
            var bubble=new DreamBubble();
            bubble.Begin(body,clip);
            var picture=bubble.Picture(.1) ?? throw new Exception("missing sparse dream");
            seen.Add(picture.DreamPicture!);
            life.RecordDream(picture);
            bubble.End();
        }
        Check(seen.Count is 1 or 2 && seen.Contains(belt.Icon) && seen.Distinct().Count()==seen.Count,
            $"two item-only candidates do not lock the dream into A-B-A, takes={seen.Count}, cups={seen.Count(t=>t==cup.Icon)}");
        rest.Clear();
    }
}
