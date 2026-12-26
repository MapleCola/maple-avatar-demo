namespace Avatar;
internal static partial class Checks
{
    private static void TeamDreamFade()
    {
        static Frame Tile(byte code)
        {
            var data=new byte[360000];
            for(int y=144;y<156;y++)for(int x=144;x<156;x++)
            {
                int i=4*(300*y+x);
                data[i]=code;
                data[i+3]=255;
            }
            return Frame.FromIcon(data);
        }
        var at=ItemDreamPolicy.Winter;
        var clock=new StoryClock(at);
        var rest=new RestFrames(new Library(),clock);
        var faces=new GreetingFrames(rest);
        var album=rest.Stories;
        var cup=new PartnerTopic("핑크빛 성배",TopicKind.Equipment,Tile(43),"포켓 아이템",Cuts:5);
        var goal=new PartnerTopic("몽환의 벨트",TopicKind.Goal,Tile(67),"벨트");
        var owner=new PartnerProfile("비숍",230,false,null,at,at.AddDays(30));
        album.Replace(faces,owner,[cup,goal]);
        if(!album.Pin(goal.Key))throw new Exception("missing supported wish");
        var sleeper=rest.Expressions[1].Frame=Sample.Make(rest.Expressions[1]);
        foreach(int id in new[]{5,6,16,30,35,40})
            foreach(var slot in rest.MotionFrames(id))
                slot.Frame=new Frame(Sample.Make(slot).Image,true){VerifiedBody=true};
        var painted=new Dictionary<Frame,Frame>();
        int shortGap=0;
        (int Cup,int Belt) Seen(double offset)
        {
            clock.At=at.AddDays(offset);
            int glass=0,belt=0;
            Frame? prev=null,before=null;
            var life=new LocalLife(new Random(572021));
            for(int n=0;n<4096;n++)
            {
                var slots=life.PickDream(faces,DayMode.Rest,default) ?? throw new Exception("lost all dreams");
                var shot=DreamShot.At(slots,.75) ?? throw new Exception("lost shot");
                if(!painted.TryGetValue(shot.Picture,out var shown))
                    painted[shot.Picture]=shown=DreamBubble.Compose(sleeper,shot.Picture,shot.Id,true,shot:shot);
                if(shot.Id==DreamLoot.MotionId)
                {
                    if(shot.Picture==cup.Icon)glass++;
                    else if(shot.Picture==goal.Icon)belt++;
                    else throw new Exception("unknown dream");
                    if(shot.Picture==prev || shot.Picture==before)shortGap++;
                }
                before=prev;prev=shot.Picture;
                life.RecordDream(shown);
            }
            return (glass,belt);
        }
        var start=Seen(0);
        var late=Seen(10);
        var edge=Seen(13.99);
        var end=Seen(14);
        Check(start.Cup>late.Cup && late.Cup>edge.Cup && edge.Cup<10 && end.Cup==0 &&
            end.Belt>0 && Math.Abs(edge.Belt-end.Belt)<130,
            $"a fading item cannot inherit a pinned wish's draw through forced alternation, cups={start.Cup}/{late.Cup}/{edge.Cup}/{end.Cup} belts={edge.Belt}/{end.Belt}");
        // A catalogue still loading may have just one usable motion.
        foreach(int id in new[]{5,16,30,35,40})
            foreach(var slot in rest.MotionFrames(id))slot.Frame=null;
        var near=Seen(13.99);
        var closed=Seen(14);
        Check(near.Cup<12 && closed.Cup==0 && Math.Abs(near.Belt-closed.Belt)<130,
            $"the lone fallback jump still competes with a fading item, cups={near.Cup}/{closed.Cup} belts={near.Belt}/{closed.Belt}");
        Check(shortGap==0,"two confirmed dreams separate repeated equipment even with other available items");
        rest.Clear();
    }
}
