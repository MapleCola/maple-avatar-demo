using System.Diagnostics;
using System.Text.Json;
using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void DirectRepliesChecks()
    {
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var clock=new Clock();
            var source=new ScheduleStub();
            var member=new Selection("하나","mock","구름","pet-1");
            var peer=new Selection("둘","mock","별","pet-2");
            using var group=new PetGroup(feeds:_=>new SampleFeed(false),windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>source,time:clock,preferences:new Preferences(null),automatic:true);
            group.Configure([new PetSpec(member),new PetSpec(peer)],false,true);
            var pet=group.Current;
            var other=group.Pets[1];
            void Drain()
            {
                var elapsed=Stopwatch.StartNew();
                while(group.Pets.Any(p=>p.Loading || p.Homework.Loading))
                {
                    if(elapsed.ElapsedMilliseconds>8000)throw new TimeoutException("isolated reply fixtures");
                    queue.Pump();Thread.Yield();
                }
            }
            Drain();
            var area=new DesktopArea(new Rect(0,0,1600,840),1);
            var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
            var route=Corridor.For(area,path,false);
            double now=1;
            Performance Tick(double seconds=.04)=>pet.Actor.Advance(route,path,default,false,.04,now+=seconds,false);
            Tick();
            other.Actor.Advance(route,path,default,false,.04,now);
            Check(pet.OpenMenu(false) && pet.Answer(PartnerAsk.Pet) && !pet.MenuOpen &&
                !other.Actor.Touching && source.Calls==0,"direct pet closes own menu and never queries a service");
            Check(!pet.Answer(PartnerAsk.Pet) && Tick(.2) is {Extra:{Art:0,Expression:1 or 2},Rise:0,Perched:false,Gesture:true}
                && !other.Actor.Touching,"a repeated pat is not queued and keeps the standing posture");
            Tick(1.5);
            Check(!pet.Actor.Touching && pet.Answer(PartnerAsk.Recent) && pet.ReplyStatus.Contains("쓰다듬") &&
                !other.Answer(PartnerAsk.Recent) && other.ReplyStatus.Contains("확인한 행동이 없어요"),
                "direct experience belongs solely to the addressee");
            other.Actor.Occluded=true;
            Tick(25);
            Check(!pet.Answer(PartnerAsk.Recent) && pet.ReplyStatus.Contains("확인한 행동이 없어요"),
                "a short memory expires independently of wall time");
            var seated=pet.Rest.SeatedSlot(Greeting.Smile)!;
            seated.Frame=Sample.Make(seated);
            pet.Actor.LastSitting=true;
            var x=pet.Actor.X;
            Check(pet.OpenMenu(false) && pet.Answer(PartnerAsk.Pet) &&
                Tick(.22) is {Extra:{Art:7,Expression:2},Rise:0,Perched:true} && pet.Actor.X==x,
                "petting a seated partner does not move its feet or borrow a standing image");
            Tick(2);
            seated.Frame=null;
            pet.Rest.Expressions[1].Frame??=Sample.Make(pet.Rest.Expressions[1]);
            x=pet.Actor.X; // The walk may resume between the two independent pats.
            pet.Actor.LastSitting=true;
            Check(pet.OpenMenu(false) && pet.Answer(PartnerAsk.Pet) &&
                Tick(.2) is {Extra:{Art:7,Expression:6},Perched:true,Rise:0} && pet.Actor.X==x,
                "a missing seated smile can use the cached seated eyelid without fetching or changing pose");
            pet.Actor.PartialCover=9;
            var interrupted=Tick(.06);
            pet.Actor.PartialCover=0;
            Check(!interrupted.Gesture && !Tick(.04).Gesture && !pet.Actor.Touching,
                "window clipping retires a pat and uncovering does not resume it");
            Tick(2);
            pet.Actor.LastSitting=false;
            pet.Actor.Dozing=true;
            Check(pet.OpenMenu(false) && pet.MenuOpen && !pet.Actor.Checking && pet.Actor.Dozing &&
                !pet.Answer(PartnerAsk.Cheer) && !pet.MenuOpen && pet.Actor.Dozing,
                "a protected menu leaves sleep intact and never queues a response");
            Check(pet.OpenMenu(false),"passive menu can reopen");
            pet.Actor.LoseMenuSupport();
            Check(!pet.MenuOpen && pet.Actor.Dozing,"support loss dismisses a passive menu without a wake");
            pet.Actor.Dozing=false;
            pet.Actor.PassingBehind=true;
            Check(!pet.Answer(PartnerAsk.Pet),"partial window cover blocks a pat");
            pet.Actor.PassingBehind=false;
            pet.Actor.PointerDown=true;
            Check(!pet.Answer(PartnerAsk.Recent),"a held pointer owns this action");
            pet.Actor.PointerDown=false;
            group.Space.SetDirectDrag(false);
            Check(!pet.Answer(PartnerAsk.Cheer),"disabled direct control also blocks keyboard requests");
            group.Space.SetDirectDrag(true);
            Check(!pet.Answer((PartnerAsk)99) && !pet.Answer(PartnerAsk.Wish) &&
                !pet.Answer(PartnerAsk.Pending) && source.Calls==0 && pet.ReplyStatus.Contains("먼저 확인"),
                "unknown commands, no wish and no read never imply a successful answer");

            Frame Icon(byte value)
            {
                byte[] pixels=new byte[360000];
                for(int y=138;y<164;y++)for(int i=136;i<164;i++)
                {
                    int index=4*(300*y+i);pixels[index]=value;pixels[index+3]=255;
                }
                return new Frame(System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
                    System.Windows.Media.PixelFormats.Pbgra32,null,pixels,1200),true);
            }
            var profile=new PartnerProfile("비숍",282,true,2,clock.Now.AddHours(-3),clock.Now.AddDays(2));
            var symbol=new PartnerTopic("어센틱심볼 : 오디움",TopicKind.Symbol,Icon(101),"심볼");
            var second=new PartnerTopic("어센틱심볼 : 아르크스",TopicKind.Symbol,Icon(102),"심볼");
            var goal=new PartnerTopic("몽환의 벨트",TopicKind.Goal,Icon(103),"벨트");
            var album=pet.Rest.Stories;
            album.Replace(pet.Greetings,profile,[goal,second,symbol]);
            Check(!pet.Answer(PartnerAsk.Wish) && album.Pin(goal.Key) && pet.Answer(PartnerAsk.Wish) &&
                pet.ReplyStatus.Contains(goal.Name) && pet.Actor.Thought.ReplyValid?.Invoke()==true,
                "only a confirmed pin qualifies, never an inferred goal");
            Check(album.Pin(null) && pet.Actor.Thought.ReplyValid?.Invoke()==false &&
                !pet.ReplyStatus.Contains(goal.Name) && !pet.Answer(PartnerAsk.Wish),
                "withdrawn pin immediately loses its image and description");
            int generation=album.Generation;
            Check(pet.Answer(PartnerAsk.Cheer) && pet.ReplyStatus.Contains("응원") && !pet.Answer(PartnerAsk.Cheer) &&
                album.Generation==generation && album.Pinned==null && source.Calls==0,
                "one cheer performs no transaction, item mutation or read");
            Tick(2);
            Check(pet.Answer(PartnerAsk.Recent) && pet.ReplyStatus.Contains("응원"),"a recent cheer is a received action");
            var jump=pet.Library.Groups[6][0].Frame!;
            var act=new Performance(pet.Actor.X,0,new Pose(0,true,0),jump,Gesture:true);
            var result=new WalkResult(path,act,new(Ground.Of(route),act.Center,route.Platform.Floor,TravelMode.Walking,0),false,false);
            var front=new Rect(0,0,1600,880);
            SpriteLayout.Plan(area,result,pet.Library.Groups[0][0].Frame!,jump,actor:pet.Actor,now:now,foreground:front);
            Check(pet.Actor.DirectRecent(now,out var message,out _).Motion==0 && message.Contains("응원"),
                "a rejected layout never writes a claimed motion");
            SpriteLayout.Plan(area,result,pet.Library.Groups[0][0].Frame!,jump,actor:pet.Actor,now:now);
            Check(pet.Actor.DirectRecent(now,out message,out _).Motion==6 && message.Contains("점프"),
                "a visible jump, not an intended future jump, is the walker's own memory");
            Tick(2);
            Check(pet.Answer(PartnerAsk.Recent) && pet.ReplyStatus.Contains("점프"),
                "an exact cached motion is replayable on demand");

            static object Quest(string name,string state="1",bool registered=true)=>
                new{type="quest",content_name=name,registration_flag=registered,quest_state=state};
            ScheduleData Rows(Selection? owner,object[] daily,string? day="2026-01-07")=>
                SchedulerParser.Parse(JsonSerializer.SerializeToUtf8Bytes(new {
                    date=day,boss_contents=Array.Empty<object>(),daily_contents=daily,weekly_contents=Array.Empty<object>()
                }),owner);
            var odium=Quest("[일일 퀘스트] 오디움 일대 탐사");
            var hotel=Quest("[일일 퀘스트] 호텔 아르크스 주변 청소");
            var data=Rows(member,[odium,hotel,Quest("도원경","0")]);
            void Fetch(ScheduleData? reply)
            {
                clock.Now=clock.Now.AddSeconds(31);
                Tick(2);
                source.Reply=()=>reply.HasValue ? Task.FromResult(reply.Value) : throw new FormatException();
                if(!pet.Homework.Scheduled)pet.Detail(true);
                else if(!pet.Homework.Pulse(true))throw new Exception("fixture did not refresh");
                Drain();
            }
            Fetch(data);
            int reads=source.Calls;
            Check(pet.Homework.Rows[1].Kind==ProgressKind.Unknown &&
                ReferenceEquals(pet.PendingTopic(),symbol) && other.PendingTopic()==null &&
                pet.Answer(PartnerAsk.Pending) && pet.ReplyStatus.Contains("오디움") &&
                !pet.ReplyStatus.Contains("아르크스") && source.Calls==reads,
                "a partial report answers exactly one known daily quest in registration order");
            var bound=pet.Actor.Thought.ReplyValid!;
            Check(bound() && !pet.Answer(PartnerAsk.Pending) && bound(),"repetition never queues a second answer");
            var firstRead=clock.Now;
            clock.Now=firstRead.AddMinutes(10).AddTicks(-1);
            Check(bound() && pet.PendingTopic()==symbol,"a fresh closed snapshot stays current under ten minutes");
            clock.Now=firstRead.AddMinutes(10);
            Check(!bound() && pet.PendingTopic()==null && pet.ReplyStatus.Contains("이전"),
                "the tenth minute retires an answer even without a timer tick");
            clock.Now=firstRead.AddSeconds(-1);
            Check(pet.PendingTopic()==null,"a future receipt cannot be replayed");
            clock.Now=firstRead;
            Fetch(Rows(peer,[odium]));
            Check(!pet.Answer(PartnerAsk.Pending) && pet.PendingTopic()==null && pet.ReplyStatus.Contains("선택한 캐릭터"),
                "data from a different request owner does not transfer");
            Fetch(Rows(new Selection(member.Name,"different",member.World,member.Id),[odium]));
            Check(pet.PendingTopic()==null,"identical displayed names and ids never authorize another account");
            Fetch(Rows(null,[odium]));
            Check(pet.PendingTopic()==null,"a sample parsed without a character stays excluded");
            Fetch(Rows(member,[odium],null));
            Check(pet.PendingTopic()==null,"no provider day is never certified as today's progress");
            Fetch(Rows(member,[odium],"2026-01-06"));
            Check(pet.PendingTopic()==null,"an old report read just now is still old");
            Fetch(data);
            pet.StandIn=true;
            Check(pet.PendingTopic()==null,"stand-ins do not answer personal schedules");
            pet.StandIn=false;
            Fetch(null);
            Check(!pet.Answer(PartnerAsk.Pending) && pet.PendingTopic()==null && pet.ReplyStatus.Contains("실패"),
                "an intervening failure invalidates a previously usable answer");
            Fetch(Rows(member,[Quest("오디움","2"),Quest("오디움","1"),Quest("아르크스","1",false)]));
            Check(pet.PendingTopic()==null && !pet.Answer(PartnerAsk.Pending) && pet.ReplyStatus.Contains("일부"),
                "duplicate and unregistered rows provide no icon");
            Fetch(Rows(member,[]));
            Check(!pet.Answer(PartnerAsk.Pending) && pet.ReplyStatus.Contains("등록한 숙제가 없어요"),
                "no registration has its own status, distinct from all done");
            Fetch(Rows(member,[Quest("오디움","2"),new{type="contents",content_name="몬스터파크 (개인)",registration_flag=false}]));
            Check(!pet.Answer(PartnerAsk.Pending) && pet.ReplyStatus.Contains("모두 마쳤어요") &&
                !pet.Actor.Home.Celebrating,"a completed first snapshot is a status, never a new celebration");
            Fetch(Rows(member,[Quest("오디움 아르크스"),Quest("[계정] 오디움"),Quest("예비 오디움"),
                new{type="contents",content_name="몬스터파크 (월드)",registration_flag=true,now_count=1,max_count=14}]));
            Check(pet.PendingTopic()==null,"ambiguous regions, reserve and account-wide entries never borrow a symbol");
            Fetch(Rows(member,[Quest("문브릿지 일대 정리")]));
            Check(!pet.Answer(PartnerAsk.Pending) && pet.ReplyStatus.Contains("문브릿지") &&
                pet.PendingTopic()==null,"a known region without a symbol remains a text-only menu fact");
            Fetch(Rows(member,[odium,Quest("오디움 일대 탐사".Normalize(System.Text.NormalizationForm.FormD),"2")]));
            Check(pet.PendingTopic()==null,"visually identical contradictory registrations have no answer");
            Fetch(Rows(member,[odium]));
            album.Replace(pet.Greetings,profile,[second,symbol with{Slot="예비 심볼"}]);
            Check(pet.PendingTopic()==null && !pet.Answer(PartnerAsk.Pending) && pet.ReplyStatus.Contains("그림 없음"),
                "the wrong region or a reserve icon leaves a truthful text-only status");
            album.Replace(pet.Greetings,profile,[symbol]);
            Check(pet.PendingTopic()==symbol && pet.Answer(PartnerAsk.Pending),"exact current ownership restores one eligible answer");
            album.Clear();
            Check(!bound() && pet.PendingTopic()==null,"a replaced sheet permanently retires the old icon");
            album.Replace(pet.Greetings,profile,[symbol]);
            clock.Now=new DateTimeOffset(2026,1,7,23,59,15,TimeSpan.FromHours(9));
            Fetch(data);
            pet.Detail(false);
            Check(!pet.Homework.Scheduled && pet.Answer(PartnerAsk.Pending),"a current checked snapshot survives closing the details page");
            clock.Now=clock.Now.AddSeconds(14);
            Check(!bound() && pet.PendingTopic()==null && pet.ReplyStatus.Contains("오늘"),
                "Korean midnight immediately invalidates even a fourteen-second-old report");
            pet.SetWalk(false);
            Check(!pet.Answer(PartnerAsk.Pet) && !pet.Actor.Touching && !pet.MenuOpen,
                "a detached walker cannot replay old commands");
        }
        finally {SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
