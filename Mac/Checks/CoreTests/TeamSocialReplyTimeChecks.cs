namespace Avatar;

internal static partial class Checks
{
    private static void TeamSocialReplyTimeChecks()
    {
        var clock=new StoryClock(ItemDreamPolicy.Winter.AddDays(1));
        var faces=new GreetingFrames(new RestFrames(new Library(),clock));
        var sample=new PartnerTopic("펫 1",TopicKind.Pet,PairIcon(35));
        faces.Rest.Stories.Replace(faces,new("테스트",280,true,null,clock.At,clock.At.AddHours(1)),[sample]);
        var room=new MeetingSpace();
        room.Plan.Automatic=true;
        var actor=new Walker(0,room,faces,()=>throw new Exception("unexpected lookup"));
        room.Attach(actor);
        try
        {
            var t=actor.Thought;
            var stand=faces.Cached(0)[0];
            var body=stand.Frame=Sample.Make(stand,0);
            var wink=faces.Slots[(int)Greeting.Wink];
            wink.Frame=Sample.Make(wink,0);
            Frame Show(double now)=>t.Show(actor,body,now,false);
            void Accept(double now)
            {
                var first=Show(now);
                Check(first!=body && first.Speech && t.NeedsConfirmation(first),
                    "fresh delayed reply reaches the host");
                t.ConfirmDream(actor,first,now);
                Check(!t.NeedsConfirmation(first),"one receipt consumes the pending reply");
            }

            t.OfferReply(null,new(ThoughtFeeling.Wink,0),0);
            Accept(.75);
            Check(Show(1.375).FaceEmote && Show(1.625).FaceEmote && Show(2.125).FaceEmote &&
                Show(2.15625)==body && !t.ShowingReply,
                "a .75 s queue delay does not consume an accepted 1.4 s portrait");

            t.OfferReply(sample,default,4);
            Accept(4.75);
            foreach(var at in new[]{5.375,6,6.625,7.25,7.875})
                Check(Show(at).TopicPicture==sample.Icon,"icon remains visible through its own interval");
            Check(Show(8)==body && !t.ShowingReply,"the icon ends 3.25 s after the initial receipt");

            t.OfferReply(sample,default,9);
            Check(Show(9.875)==body && !t.ShowingReply,"a stale queued reply never starts");
            t.OfferReply(sample,default,10);
            Accept(10.375);
            Check(Show(11.25)==body && !t.ShowingReply,"a stalled displayed reply never resumes");
            t.OfferReply(sample,default,12);
            Accept(12.5);
            Check(Show(12.25)==body && !t.ShowingReply,"a backwards clock cancels a displayed reply");
        }
        finally {room.Detach(actor);}
    }
}
