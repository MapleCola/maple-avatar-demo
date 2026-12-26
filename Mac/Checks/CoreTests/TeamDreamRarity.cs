namespace Avatar;

internal static partial class Checks
{
    private static void TeamDreamRarity()
    {
        // Two separately decoded sources happen to have identical display pixels.
        static Frame Tile()
        {
            var data=new byte[300*300*4];
            for(int y=143;y<157;y++)for(int x=143;x<157;x++)
            {
                int i=4*(y*300+x);
                data[i]=17;data[i+1]=84;data[i+3]=255;
            }
            return Frame.FromIcon(data);
        }

        var at=ItemDreamPolicy.Winter.AddDays(18);
        var clock=new StoryClock(at);
        var profile=new PartnerProfile("히어로",220,false,null,at,at.AddDays(1));
        var worn=new PartnerTopic("골든 클로버 벨트",TopicKind.Equipment,Tile(),"벨트");
        var goal=new PartnerTopic("몽환의 벨트",TopicKind.Goal,Tile(),"벨트",Until:at.AddMinutes(1));
        var foreign=Tile();
        var faces=new GreetingFrames(new RestFrames(new Library(),clock));
        var album=faces.Rest.Stories;
        var rng=new Random(158);

        Check(worn.Icon!=goal.Icon && worn.Icon.Fingerprint==goal.Icon.Fingerprint,
            "separate decoder results can share the same item artwork");
        foreach(bool goalFirst in new[]{true,false})
        {
            clock.At=at;
            album.Replace(faces,profile,goalFirst ? [goal,worn] : [worn,goal]);
            Check(!DreamLoot.Available(faces) && album.Pin(goal.Key) && album.Pinned==goal,
                "only a manual pin opens this goal in the current album");
            var selected=DreamLoot.Pick(faces,rng,null);
            Check(DreamLoot.CandidateCount(faces)==1 && selected?[0].Frame is {} icon &&
                icon.Fingerprint==goal.Icon.Fingerprint && DreamLoot.ItemId(faces,icon)==0 &&
                DreamLoot.Pick(faces,rng,goal.Icon.Fingerprint)==null &&
                album.Value(foreign,at).Weight==0,
                $"one dream survives matching artwork, independent of source order, goalFirst={goalFirst}");
            var picture=selected![0].Frame!;
            Check(album.Pin(null) && !DreamLoot.Current(selected,picture) &&
                !DreamLoot.Available(faces) && DreamLoot.Pick(faces,rng,null)==null,
                "unpinning a matching image revokes the reservation and the only eligible topic");
            album.Pin(goal.Key);
            var renewed=DreamLoot.Pick(faces,rng,null)!;
            clock.At=goal.Until!.Value;
            Check(album.Pinned==null && !DreamLoot.Current(renewed,renewed[0].Frame!) &&
                !DreamLoot.Available(faces),"an expired duplicate cannot borrow permission from a live but unrelated topic");
            album.Pin(null);
        }
    }
}
