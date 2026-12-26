using System.Diagnostics;
using System.Text.Json;
using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamSocialQuestions()
    {
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var source=new ScheduleStub();
            using var group=new PetGroup(feeds:_=>new SampleFeed(false),windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>source,time:new Clock(),preferences:new Preferences(null),automatic:true);
            group.Configure([new PetSpec(new Selection("모의","mock","구름","qa"))],false,true);
            var pet=group.Current;
            var wait=Stopwatch.StartNew();
            while(pet.Loading)
            {
                if(wait.ElapsedMilliseconds>8000)throw new TimeoutException("isolated repeated question fixture");
                queue.Pump();
                Thread.Yield();
            }
            var area=new DesktopArea(new Rect(0,0,1600,840),1);
            var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
            var route=Corridor.For(area,path,false);
            void Tick(double now)=>pet.Actor.Advance(route,path,default,false,.04,now,false);
            Tick(1);
            Check(pet.OpenMenu(false) && pet.Answer(PartnerAsk.Pet) &&
                !pet.Answer(PartnerAsk.Pet) && pet.ReplyStatus.Contains("잠시 뒤") && pet.Actor.Touching,
                "a duplicate pat reports a brief wait and leaves the first pat untouched");
            Tick(3);
            Check(pet.OpenMenu(false) && pet.Answer(PartnerAsk.Cheer) &&
                !pet.Answer(PartnerAsk.Cheer) && pet.ReplyStatus.Contains("잠시 뒤") &&
                pet.Actor.Thought.ShowingReply && pet.Actor.Thought.ReplyValid?.Invoke()==true,
                "a duplicate cheer does not discard the pending first answer");
            Tick(4.49);
            Check(pet.OpenMenu(false) && !pet.Answer(PartnerAsk.Cheer) &&
                !pet.MenuOpen && !pet.Actor.Thought.ShowingReply && pet.OpenMenu(false) &&
                JsonSerializer.SerializeToElement(Mac.PartnerState(pet)).GetProperty("reply").GetString()==pet.ReplyStatus &&
                pet.ReplyStatus.Contains("잠시 뒤"),
                "after menu reentry the restored Mac panel gets the same retry hint as Windows");
            Tick(4.5);
            Check(pet.Answer(PartnerAsk.Cheer) && pet.ReplyStatus.Contains("응원") &&
                !pet.ReplyStatus.Contains("잠시 뒤") && source.Calls==0,
                "retries do not extend the original 1.5 second cooldown or fetch a schedule");
            Check(pet.Answer(PartnerAsk.Recent) && pet.ReplyStatus.Contains("응원") &&
                !pet.Answer(PartnerAsk.Recent) && pet.ReplyStatus.Contains("잠시 뒤"),
                "a different question can follow immediately and keeps its own duplicate guard");
        }
        finally {SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
