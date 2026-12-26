using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamSafetyTodo()
    {
        var previous = SynchronizationContext.Current;
        var queue = new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var clock = new Clock();
            var source = new ScheduleStub();
            var owner = new Selection("합성", "mock", "테스트", "fixture-a");
            var peer = new Selection("합성", "mock", "테스트", "fixture-b");
            using var group = new PetGroup(feeds:_=>new SampleFeed(false),windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>source,time:clock,preferences:new Preferences(null),automatic:true);
            group.Configure([new PetSpec(owner)], false, true);
            var pet = group.Current;
            void Drain()
            {
                var elapsed = Stopwatch.StartNew();
                while (pet.Loading || pet.Homework.Loading)
                {
                    if (elapsed.ElapsedMilliseconds > 8000) throw new TimeoutException("synthetic pending fixture");
                    queue.Pump();
                    Thread.Yield();
                }
            }
            Drain();
            var area = new DesktopArea(new Rect(0,0,1600,840),1);
            var path = WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
            var route = Corridor.For(area,path,false);
            double t = 0;
            static object Boss(string difficulty, bool complete, string name="루시드") =>
                new {cycle="bossWeekly", content_name=name, difficulty, registration_flag=true, complete_flag=complete};
            static object Quest(string name, string state="1") =>
                new {type="quest", content_name=name, registration_flag=true, quest_state=state};
            static object Park(bool registered=false) =>
                new {type="contents",content_name="몬스터파크 (개인)",registration_flag=registered,now_count=0,max_count=7};
            var checks = new List<string>();
            void Expect(bool ok,string name) { if(!ok) checks.Add(name); else Check(true,"pending: "+name); }
            string Ask(object[] bosses,object[] daily,Selection? who=null,string? day="2026-01-07")
            {
                var result = SchedulerParser.Parse(JsonSerializer.SerializeToUtf8Bytes(new {
                    date=day, boss_contents=bosses, daily_contents=daily, weekly_contents=Array.Empty<object>()
                }),who??owner);
                clock.Now=clock.Now.AddSeconds(31);
                pet.Actor.Advance(route,path,default,false,.04,t+=2,false);
                source.Reply=()=>Task.FromResult(result);
                if (!pet.Homework.Scheduled) pet.Detail(true);
                else if (!pet.Homework.Pulse(true)) throw new Exception("synthetic pending refresh was blocked");
                Drain();
                var calls=source.Calls;
                if (pet.Answer(PartnerAsk.Pending) || source.Calls != calls)
                    throw new Exception("text-only fixture must never render or query");
                return pet.ReplyStatus;
            }

            var normal=Boss("normal",true);
            var hard=Boss("hard",false);
            var quest=Quest("[일일 퀘스트] 오디움 일대 탐사");
            var duplicate=Quest("오디움 일대 탐사".Normalize(NormalizationForm.FormD),"2");
            Expect(Ask([normal,hard],[]).Contains("이번 주 남은 보스 · 하드 루시드"),"separate difficulties keep the remaining weekly boss");
            Expect(Ask([hard],[quest]).Contains("오늘 남은 일일 퀘스트"),"a confirmed daily is reported as daily");
            Expect(Ask([hard],[Quest("오디움","2")]).Contains("이번 주 남은 보스"),"a completed daily does not hide the weekly boss");
            Expect(Ask([],[Quest("오디움","2"),Park()]).Contains("모두 마쳤어요"),"completed rows have a distinct status");
            Expect(Ask([],[quest],peer).Contains("선택한 캐릭터"),"a different owner cannot reuse a report");
            Expect(Ask([],[quest],day:null).Contains("날짜"),"an undated report cannot answer");
            Expect(Ask([],[quest],day:"2026-01-06").Contains("오늘"),"same-week history is not current daily work");
            Expect(Ask([],[quest,duplicate]).Contains("일부"),"an obvious canonical duplicate cannot answer");
            Expect(Ask([normal,Boss("노말",false)],[]).Contains("일부") &&
                Checklist.Present(pet.Homework.Rows[0]).All(row=>row.Tone=="unknown"),
                "conflicting spellings of the same boss difficulty cannot answer");
            Expect(Ask([normal,Boss("노말",false),Boss("hard",false,"스우")],[]).Contains("하드 스우"),
                "a separate known boss survives an ambiguous registration");
            var many = new List<object> {quest};
            for(int i=0;i<95;i++) many.Add(Quest("시험 항목 "+i,"2"));
            many.Add(duplicate);
            Expect(Ask([],many.ToArray()).Contains("일부") &&
                !Checklist.Present(pet.Homework.Rows[1]).Any(row=>row.Name.Contains("오디움") && row.Tone=="pending"),
                "a duplicate outside the 96-row display limit cannot authorize today's answer");
            Expect(Ask([],[quest,duplicate,Quest("도원경")]).Contains("도원경"),"unrelated eligible daily stays available");
            Expect(Checklist.ForQuest("문브릿지 및 오디움 탐사")==null && Checklist.ForQuest("오디움 및 리멘")==null,
                "an iconless region still makes a two-region query ambiguous");
            clock.Now = new DateTimeOffset(2026,1,7,23,59,20,TimeSpan.FromHours(9));
            Expect(Ask([hard],[]).Contains("이번 주 남은 보스"),"a fresh weekly row can answer before Thursday");
            pet.Detail(false);
            clock.Now=clock.Now.AddSeconds(9);
            Expect(!pet.Homework.Scheduled && pet.ReplyStatus.Contains("오늘") &&
                !pet.ReplyStatus.Contains("루시드"),"even a closed weekly answer retires at Thursday midnight");
            if (checks.Count!=0) throw new Exception("pending fixture failed: "+string.Join(" | ",checks));
        }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
    }
}
