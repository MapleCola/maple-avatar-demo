namespace Avatar;

internal static partial class Checks
{
    // Exercise the ordinary wish picker with synthetic pixels. No feed or files.
    private static void CheckTeamDreamRecall()
    {
        static Frame Tile(byte tint)
        {
            var data=new byte[360000];
            for(int y=144;y<156;y++)for(int x=144;x<156;x++)
            {
                int i=4*(300*y+x);
                data[i]=tint;
                data[i+3]=255;
            }
            return Frame.FromIcon(data);
        }
        var now=ItemDreamPolicy.Winter;
        var clock=new StoryClock(now);
        var book=new Library();
        var rest=new RestFrames(book,clock);
        var faces=new GreetingFrames(rest);
        var album=rest.Stories;
        var owner=new PartnerProfile("히어로",270,false,null,now,now.AddHours(1));
        var a=new PartnerTopic("첫 번째 목표",TopicKind.Goal,Tile(43));
        var b=new PartnerTopic("두 번째 목표",TopicKind.Goal,Tile(67));
        album.Replace(faces,owner,[a,b]);
        var life=new LocalLife(new Random(215));
        var body=rest.Expressions[1].Frame=Sample.Make(rest.Expressions[1]);
        Slot[]? Next()=>life.PickDream(faces,DayMode.Rest,default);
        void Show(Slot[]? slots)
        {
            if(slots==null)throw new Exception("missing dream for a confirmed presentation");
            var bubble=new DreamBubble();
            bubble.Begin(body,slots);
            life.RecordDream(bubble.Picture(.1) ?? throw new Exception("no dream bubble"));
            bubble.End();
        }

        Check(album.Pin(a.Key) && Next()?[0].Frame==a.Icon && Next()?[0].Frame==a.Icon,
            "reserving an unseen wish leaves the same sole candidate available");
        Show(Next());
        var copy=a with {Icon=Tile(43)};
        album.Replace(faces,owner,[copy,b]);
        Check(album.Pinned==copy && Next()==null,
            "refreshing a lone wish with identical pixels cannot bypass its cooldown");
        Check(album.Pin(b.Key) && DreamLoot.CandidateCount(faces)==1 && Next()?[0].Frame==b.Icon,
            "a different sole wish can appear when there are no alternative movements");
        Show(Next());
        Check(Next()==null && album.Pin(null) && Next()==null,
            "neither a confirmed replacement nor an unpinned wish loops");
        foreach(var slot in book.Groups[5])slot.Frame=Sample.Make(slot);
        Check(album.Pin(copy.Key) && Next()==book.Groups[5],
            "even a changed wish waits for an available movement immediately after an item");
        Show(Next());
        Check(Next()==book.Groups[5],
            "the existing two-movement pause survives a pin change when a clip is available");
        book.Groups[5][0].Frame=null;
        Check(Next()?[0].Frame==copy.Icon,
            "a different sole wish recovers if the only movement becomes incomplete");
        clock.At=owner.Expires;
        Check(Next()==null,"a missing movement cannot revive an expired goal");
    }
}
