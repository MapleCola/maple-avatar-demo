using System.Windows;

namespace Avatar;
internal static partial class Checks
{
    private static Frame PairIcon(byte tint)
    {
        // Asymmetric synthetic pixels. No assets, names or account requests.
        var data=new byte[360000];
        for(int y=143;y<157;y++)for(int x=142;x<158;x++)
        {
            int i=4*(y*300+x);
            data[i]=tint;data[i+1]=(byte)(x<150 ? 18:196);data[i+3]=255;
        }
        return new Frame(System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
            System.Windows.Media.PixelFormats.Pbgra32,null,data,1200),true);
    }

    private static void ConversationChecks()
    {
        var clock=new StoryClock(ItemDreamPolicy.Winter.AddDays(1));
        var owner=new PartnerProfile("테스트",280,true,null,clock.At,clock.At.AddDays(1));
        var pet=new PartnerTopic("펫 1",TopicKind.Pet,PairIcon(19),Until:clock.At.AddMinutes(1));
        var skill=new PartnerTopic("검증",TopicKind.Skill,PairIcon(221));
        var faces=new GreetingFrames(new RestFrames(new Library(),clock));
        var album=faces.Rest.Stories;
        album.Replace(faces,owner,[pet,skill]);
        var room=new MeetingSpace();
        room.Plan.Automatic=true;
        var actor=new Walker(0,room,faces,()=>throw new Exception("unexpected network request"));
        room.Attach(actor);
        var t=actor.Thought;
        var stand=faces.Cached(0)[0];
        var body=stand.Frame=Sample.Make(stand,0);
        var wink=faces.Slots[(int)Greeting.Wink];
        wink.Frame=Sample.Make(wink,0);
        var jump=faces.Cached(6)[0];
        jump.Frame=Sample.Make(jump,0);
        Frame Show(double now,bool right=false)=>t.Show(actor,body,now,right);
        Check(!t.OfferReply(null,default,0) && !t.OfferReply(null,new(ThoughtFeeling.None,10),0) &&
            !t.OfferReply(null,new(DeviceEmoji.Rock,0),0) && !t.OfferReply(pet with{},default,0) &&
            !t.OfferReply(null,new(ThoughtFeeling.Stern,0),0),
            "no reply for an empty cue, excluded art, RPS glyph, foreign topic or missing expression");
        Check(t.OfferReply(pet,default,0),"valid question before first render");
        var speech=Show(.1);
        var flip=Show(.12,true);
        if(speech==body || flip==body)throw new Exception("missing direct balloon");
        Check(speech is {Speech:true,DreamArt:-1,ThoughtArt:Frame.TopicMotion} &&
            speech.TopicPicture==pet.Icon && speech.Body==body && speech.Fingerprint!=flip.Fingerprint &&
            Show(.13)==speech,"one answer keeps the original feet and cache identity on both facings");
        var sheet=new byte[360000];
        var mirror=new byte[360000];
        speech.Image.CopyPixels(sheet,1200,0);
        flip.Image.CopyPixels(mirror,1200,0);
        var site=speech.Bubble;
        int offset=4*(site.X+300*site.Y);
        bool upright=true;
        for(int i=0;i<32;i++)
            if(sheet[offset+(i-16)*4+1]!=mirror[offset+(15-i)*4+1])upright=false;
        Check(upright && sheet[offset-16*4+1]!=sheet[offset+15*4+1],
            "the asymmetric icon stays upright when the host reflects the entire sheet");
        bool tail=true;
        for(int row=21;row<=34;row++)
            if(!Enumerable.Range(-10,19).Any(x=>sheet[offset+4*(x+row*300)+3]==255))tail=false;
        Check(tail && new Frame(speech.Image).Bounds==speech.Bounds,
            "speech has a connected tail and tight bounds");
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<8192;i++)
            if(Show(.15)!=speech)throw new Exception("recomposed a warm answer");
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes<2048,$"8192 warm icon redraws allocate {bytes} bytes");
        t.CancelReply();
        Check(speech.Resident==null && Show(.16)==body && t.OfferReply(pet,default,.17,false),
            "cancel releases the displayed bitmap and accepts a new independent thought");
        var thought=Show(.18);
        thought.Image.CopyPixels(sheet,1200,0);
        Check(thought is {Speech:false,DreamArt:-1} && thought.TopicPicture==pet.Icon &&
            thought.Fingerprint!=speech.Fingerprint && sheet[offset+4*(29*300-8)+3]==0,
            "an awake thought uses separate small bubbles without a speech tail");
        bool corners=true;
        for(int y=-14;y<14;y++)for(int x=-16;x<16;x++)
            corners &= sheet[offset+4*(x+300*y)]==19;
        Check(corners,"the whole rectangular icon, including all four corners, survives the thought crop");
        ConversationSeats(body,pet.Icon);
        Check(t.OfferReply(skill,default,.19) && !t.OfferReply(pet,default,.20,false) &&
            Show(.21).TopicPicture==skill.Icon && !t.OfferReply(null,default,.22) && Show(.23)==body,
            "a newer question replaces the only old response, including an unanswered question");
        Check(t.OfferReply(null,new(ThoughtFeeling.None,6),.31) && Show(.32) is
            {Speech:true,ThoughtArt:6,DreamArt:-1,Feeling:ThoughtFeeling.None},
            "a motion-only question uses this library's actual jump");
        jump.Frame=null;
        Check(Show(.33)==body && !t.OfferReply(null,new(ThoughtFeeling.None,6),.34),
            "a removed motion is never replaced with a substitute");
        Check(t.OfferReply(null,new(ThoughtFeeling.Wink,0),.35) &&
            Show(.36) is {Speech:true,FaceEmote:true,ThoughtArt:-1,Feeling:ThoughtFeeling.Wink} &&
            t.Show(actor,wink.Frame!,.37,false)==wink.Frame && Show(.38)==body,
            "a direct portrait is never doubled over an already expressive body");
        bool live=true;
        t.ReplyValid=()=>live;
        t.OfferReply(pet,default,.39);
        var first=Show(.4);
        live=false;
        var removed=Show(.41);
        live=true;
        Check(first.TopicPicture==pet.Icon && removed==body && Show(.42)==body,
            "an invalidated task does not replay when it becomes available again");
        t.OfferReply(pet,default,.43);
        clock.At=clock.At.AddMinutes(1);
        Check(Show(.44)==body && !t.OfferReply(pet,default,.45),"expiration applies to both pending and future answers");
        t.OfferReply(skill,default,.46);
        var visible=Show(.47);
        album.Replace(faces,owner,[skill with{}]);
        Check(visible.TopicPicture==skill.Icon && Show(.48)==body && !t.OfferReply(skill,default,.49),
            "a same-name replacement cancels the previous active icon");
        album.Replace(faces,owner,[skill]);
        t.OfferReply(skill,default,.5);
        Check(Show(1.4)==body,"a host stall never replays an old unanswered request");
        t.OfferReply(skill,default,1.5);
        actor.PassingBehind=true;
        var hidden=Show(1.55);
        actor.PassingBehind=false;
        Check(hidden==body && Show(1.56)==body,"a hidden character cannot bring back a queued answer");
        t.OfferReply(skill,default,1.6);
        actor.Dozing=true;
        var sleeping=Show(1.61);
        actor.Dozing=false;
        Check(sleeping==body && Show(1.62)==body,"sleep has priority over an incoming answer");
        t.OfferReply(skill,default,1.7);
        t.Reset();
        Check(Show(1.72)==body,"reset or a new occupant cannot inherit an answer");
        room.Detach(actor);
        ConversationSurface();
        foreach(var kind in new[]{TopicKind.Equipment,TopicKind.Skill,TopicKind.Pet})
            PairPictures(kind,"both");
        foreach(string reason in new[]{"reverse","unseen","hidden","expired","tired","other","decline","late","noicon"})
            PairPictures(TopicKind.Equipment,reason);
    }

    private static void ConversationSeats(Frame body,Frame icon)
    {
        var sheet=new byte[360000];
        foreach(int side in new[]{-1,1})
        for(int diameter=16;diameter<=52;diameter++)
        {
            var site=new BubbleSite(150+side*91,68,side,diameter);
            var speech=DreamBubble.Compose(body,icon,Frame.TopicMotion,false,site,
                awake:true,reflect:side<0,speech:true);
            speech.Image.CopyPixels(sheet,1200,0);
            var b=site.Bounds;
            bool Ink(int x,int y)=>sheet[4*(x+b.X+(y+b.Y)*300)+3]!=0;
            int tip=side>0 ? 0:diameter-1;
            if(!Ink(tip,diameter-1) || !speech.Speech || speech.Body!=body)
                throw new Exception($"missing seated pointer {side} {diameter}");
            var pending=new Queue<(int x,int y)>();
            pending.Enqueue((tip,diameter-1));
            while(pending.TryDequeue(out var p))
            {
                if((uint)p.x>=diameter || (uint)p.y>=diameter || !Ink(p.x,p.y))continue;
                sheet[4*(p.x+b.X+(p.y+b.Y)*300)+3]=0;
                pending.Enqueue((p.x-1,p.y));pending.Enqueue((p.x+1,p.y));
                pending.Enqueue((p.x,p.y-1));pending.Enqueue((p.x,p.y+1));
            }
            for(int y=0;y<diameter;y++)for(int x=0;x<diameter;x++)
                if(Ink(x,y))throw new Exception($"detached seated tail {side} {diameter}");
            speech.ReleaseImage();
        }
        Check(true,"both seated tail directions remain connected at 74 odd and even sizes");
    }

    // Exercise the packet and final mask callback in the in-memory Mac
    // renderer. No desktop panel, account or native window is involved.
    private static void ConversationSurface()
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
        var now=rest.Stories.Now;
        rest.Stories.Replace(faces,new("테스트",280,true,null,now,now.AddHours(1)),[sample]);
        space.Attach(actor);
        var window=new WalkWindow(library.WalkSlots.Select(s=>s.Frame!).ToArray(),0,new Scene(source));
        window.Bind(actor);
        window.Bind(rest,rest.SetActive);
        window.BindFlight(rest.MotionFrames(6)[0],_=>{});
        window.Show();
        try
        {
            if(!source.Sync([0,0,1,0,0,0,0,0,-1920,-42,1920,995,-1920,-42,1920,1080]))
                throw new Exception("managed reply renderer rejected the display");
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
            var bubble=window.VisibleDream(actor,tick,[])??throw new Exception("no managed answer");
            var cloud=SpriteLayout.Pixels(bubble.BubbleBounds,packet[1],packet[2],packet[3],packet[4]!=0);
            double x=cloud.Left+cloud.Width/2-packet[5],y=cloud.Top+cloud.Height/2-packet[6];
            Check(packet[mark]==3 && bubble.TopicPicture==sample.Icon &&
                window.VisibleDream(actor,tick,[x,y,1,1])==null &&
                window.VisibleDream(actor,tick-.025,[])==null,
                "only the correct unobscured first frame can acknowledge a pending answer");
            Paint();
            Check(packet[mark]==0 && !actor.Thought.ShowingReply,
                "a rejected native clip cannot replay when a window moves away");
            actor.Thought.OfferReply(sample,default,tick);
            Paint();
            var visible=window.VisibleDream(actor,tick,[])??throw new Exception("no new visible answer");
            actor.Thought.ConfirmDream(actor,visible,tick);
            Paint();
            Check(packet[mark]==1 && actor.Thought.ShowingReply && window.VisibleDream(actor,tick,[])==null,
                "one accepted native receipt keeps the answer without repeated polling");
            window.WithdrawBubble(packet);
            Paint();
            Check(packet[mark]==0 && !actor.Thought.ShowingReply,
                "final peer withdrawal permanently removes the answer");
        }
        finally
        {
            window.Close();
            space.Detach(actor);
            WindowsSource.Live=saved;
        }
    }

    private sealed class PairRoom(DesktopArea floor):IEnvironmentSource,IDropSource
    {
        public Reading Read()=>new(floor,0);
        public DesktopArea? At(Point p)=>floor;
        public DesktopArea? Follow(nint id)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea area)=>[];
    }
    private sealed class PairDraw(int seed):Random(seed)
    {
        public bool Controlled;
        public double Value=.2;
        public override int Next(int bound)=>Controlled ? 0:base.Next(bound);
        public override double NextDouble()=>Controlled ? Value:base.NextDouble();
    }
    private static void PairPictures(TopicKind kind,string reason)
    {
        var clock=new StoryClock(ItemDreamPolicy.Winter.AddDays(1));
        var owner=new PartnerProfile("테스트",280,true,null,clock.At,clock.At.AddDays(2));
        var area=new DesktopArea(new Rect(0,0,3200,1100),1);
        var bounds=new Rect(106,90,88,110);
        var path=WalkTrack.Place(area,bounds,0,out _,true);
        var floor=Corridor.For(area,path,false);
        var space=new MeetingSpace(new PairDraw(329){Controlled=true,Value=.96});
        space.Plan.Automatic=true;
        space.Plan.SetHome(1,false);
        var pets=new Walker[2];
        var faces=new GreetingFrames[2];
        var draws=new PairDraw[2];
        var topics=new PartnerTopic[2];
        var bodies=new Frame[2];
        for(int i=0;i<2;i++)
        {
            var f=faces[i]=new(new RestFrames(new Library(),clock));
            var stand=f.Cached(0)[0];
            stand.Frame=bodies[i]=Sample.Make(stand,i);
            f.Rest.Store(f.Rest.Seat,Sample.Make(f.Rest.Seat,i));
            foreach(var emotion in Enum.GetValues<Greeting>())
                if(f.SeatedSlot(emotion) is {} seat)seat.Frame=Sample.Make(seat,i);
            var topic=topics[i]=new("장착 "+i,kind,PairIcon((byte)(23+i*17)),
                i==1 && reason=="other" ? "무기":"벨트",Until:clock.At.AddMinutes(5));
            f.Rest.Stories.Replace(f,owner,i==1 && reason=="noicon" ? []:[topic]);
            var pet=pets[i]=new Walker(i,space,f,()=>{},draws[i]=new PairDraw(91+i));
            space.Attach(pet);
            pet.Occluded=true;
            pet.Advance(floor,path,default,false,0,0,false);
            pet.Place(floor,840+i*220,false);
            pet.Life.Needs.Prime(.9,.03);
        }
        foreach(var pet in pets)pet.Occluded=false;
        var scene=new Scene(new PairRoom(area));
        var trips=new[]{new Excursion(bounds,0),new Excursion(bounds,1)};
        for(int i=0;i<620;i++)
        {
            double now=i*.1;
            scene.Update(now);
            foreach(var pet in pets)
            {
                if(!pet.Corner.Update(trips[pet.Lane],scene,area,pet,Ground.Of(floor),false,true,false,.1,now))continue;
                pet.X=pet.Corner.Target;
                pet.Corner.Arrive(now,true);
                pet.LastSitting=true;
            }
        }
        if(reason=="tired")pets[1].Life.Needs.Prime(.03,.98);
        if(reason=="decline")draws[1].Value=.99;
        draws[0].Controlled=draws[1].Controlled=true;
        const double start=62;
        space.Evaluate(pets[0],start);
        if(!space.CornerGreeting || space.RoundFor(pets[0])!=null)throw new Exception("no seated chat");
        var x=pets.Select(p=>p.X).ToArray();
        double seen=-1,reply=-1,overlap=0;
        bool acknowledged=false;
        for(int i=0;i<100;i++)
        {
            double age=.025*i,now=start+age;
            if(reason=="expired" && i==14)clock.At=clock.At.AddMinutes(6);
            bool spoke=false,answered=false;
            for(int step=0;step<2;step++)
            {
                int lane=reason=="reverse" ? 1-step:step;
                var p=pets[lane];
                var action=p.Advance(floor,path,default,false,.025,now,false);
                var result=new WalkResult(path,action,new(Ground.Of(floor),action.Center,
                    floor.Platform.Floor,TravelMode.Walking,0),false,action.Perched);
                Rect? mask=reason=="hidden" && lane==0 ?
                    new Rect(0,0,area.Work.Width,floor.Platform.Floor-90):null;
                var d=SpriteLayout.Plan(area,result,bodies[lane],result.Picture(null),actor:p,now:now,foreground:mask);
                if(d.Image.Art!=7 || !d.Seated || x[lane]!=p.X || action.Pose.Right!=(x[lane]<x[1-lane]))
                    throw new Exception($"lost a seat, sightline or posture on lane {lane}");
                if(d.Image.TopicPicture==null)continue;
                if(!d.Image.Speech || d.Image.DreamArt>=0 || d.Image.TopicPicture!=topics[lane].Icon)
                    throw new Exception("wrong speaker or body");
                if(lane==0)
                {
                    spoke=true;
                    if(seen<0)seen=age;
                    if(reason!="unseen" && (reason!="late" || i>=52) && p.Thought.NeedsConfirmation(d.Image))
                    {
                        p.Thought.ConfirmDream(p,d.Image,now);
                        acknowledged=!p.WaitingForSight;
                    }
                }
                else
                {
                    if(!acknowledged)throw new Exception("unseen prompt received a reply");
                    answered=true;
                    if(reply<0)reply=age;
                }
            }
            if(spoke && answered)overlap+=.025;
        }
        foreach(var p in pets)space.Detach(p);
        bool valid=reason is "both" or "reverse";
        Check(valid ? seen>=0 && reply-seen is >.39 and <.65 && overlap>.35 :
            reply<0 && (reason=="hidden" ? seen<0:seen>=0),
            $"seated {kind} {reason} first={seen:F3} return={reply:F3} overlap={overlap:F3}");
    }
}
