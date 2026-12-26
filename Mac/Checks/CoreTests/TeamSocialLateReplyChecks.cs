namespace Avatar;

internal static partial class Checks
{
    // Managed mock surface only. No AppKit window, user data or requests.
    private static void TeamSocialLateReplyChecks()
    {
        var saved=WindowsSource.Live;
        var source=new WindowsSource();
        var space=new MeetingSpace(new Random(47));
        var library=new Library();
        foreach(var slot in library.WalkSlots)library.Store(slot,Sample.Make(slot));
        var rest=new RestFrames(library);
        var faces=new GreetingFrames(rest);
        var actor=new Walker(0,space,faces,()=>{},new Random(74)){SizePercent=80};
        var sample=new PartnerTopic("펫 1",TopicKind.Pet,PairIcon(44));
        var stamp=rest.Stories.Now;
        rest.Stories.Replace(faces,new("테스트",280,true,null,stamp,stamp.AddHours(1)),[sample]);
        space.Attach(actor);
        var window=new WalkWindow(library.WalkSlots.Select(s=>s.Frame!).ToArray(),0,new Scene(source));
        window.Bind(actor);
        window.Bind(rest,rest.SetActive);
        window.BindFlight(rest.MotionFrames(6)[0],_=>{});
        window.Show();
        try
        {
            if(!source.Sync([0,0,1,0,0,0,0,0,-1920,-42,1920,995,-1920,-42,1920,1080]))
                throw new Exception("synthetic display setup failed");
            space.Plan.Automatic=true;
            space.Plan.SetHome(1,false);
            const int mark=WalkPacket.Tickets+MeetingSpace.MaxPets;
            var packet=new double[mark+MeetingSpace.MaxPets];
            double tick=0;
            void Paint()
            {
                tick+=.025;
                Array.Clear(packet);
                window.Tick(tick,packet.AsSpan(0,24));
                window.WriteCover(packet);
            }
            Paint();
            actor.Thought.OfferReply(sample,default,tick);
            Paint();
            var first=window.VisibleDream(actor,tick,[])??throw new Exception("no first answer");
            Check(packet[mark]==3 && window.CheckReplyClip(actor,tick,packet[0],[0,0,1,1])<0,
                "late clipping cannot replace the first receipt");
            actor.Thought.ConfirmDream(actor,first,tick);
            Paint();
            Check(packet[mark]==1 && actor.Thought.ShowingReply && window.VisibleDream(actor,tick,[])==null,
                "an approved reply does not request another receipt");
            var cloud=SpriteLayout.Pixels(first.BubbleBounds,packet[1],packet[2],packet[3],packet[4]!=0);
            double x=cloud.Left+cloud.Width/2-packet[5],y=cloud.Top+cloud.Height/2-packet[6];
            double[] cut=[x,y,1,1];
            int ink=WalkPacket.Ink(0);
            Check(y+1<packet[ink+1]-packet[6],"the synthetic cut reaches only the answer, never its owner");
            Check(window.CheckReplyClip(actor,tick-.025,packet[0],cut)<0 &&
                window.CheckReplyClip(actor,tick,packet[0]+1,cut)<0 &&
                window.CheckReplyClip(actor,tick,packet[0],[x,y,1])<0 &&
                window.CheckReplyClip(actor,tick,packet[0],[x,y,1,1,0,0,double.NaN,1])<0 &&
                window.CheckReplyClip(actor,tick,packet[0],new double[65*4])<0 && actor.Thought.ShowingReply,
                "stale time, texture, incomplete, malformed and excessive clips leave the current answer alone");
            Check(window.CheckReplyClip(actor,tick,packet[0],[0,0,.01,.01])==0 && actor.Thought.ShowingReply,
                "a margin-only mask leaves the approved answer alone");
            var replacement=window.CheckReplyClip(actor,tick,packet[0],cut);
            Check(replacement>0 && replacement!=packet[0] && !actor.Thought.ShowingReply &&
                window.CheckReplyClip(actor,tick,packet[0],cut)<0,
                "a later cut replaces only the bubble texture once");
            window.WriteCover(packet);
            Check(packet[mark]==0,"the removed bubble has no pending receipt");
            Paint();
            Check(packet[mark]==0 && packet[0]>0 && !actor.Thought.ShowingReply,
                "removing the native mask cannot bring the answer back");
            actor.Thought.OfferReply(sample,default,tick);
            Paint();
            Check(packet[mark]==3 && window.VisibleDream(actor,tick,[])?.TopicPicture==sample.Icon,
                "an independent later question may show the same icon");
        }
        finally
        {
            window.Close();
            space.Detach(actor);
            WindowsSource.Live=saved;
        }
    }
}
