using System.Net;

namespace Avatar;

internal sealed partial class PetSession
{
    internal void TeamSafetyStoryTick()=>StoryExpiry(null,EventArgs.Empty);
}

internal static partial class Checks
{
    private static void TeamSafetyStoryBoundary()=>WithStoryQueue(ui=>
    {
        foreach(bool alarmFirst in new[]{false,true})
        foreach(int status in new[]{200,401,429,503,0})
        {
            var wire=new StoryWire();
            var clock=new StoryClock(StoryAt);
            using var p=StorySession(wire,clock);
            var stories=p.Rest.Stories;
            if(!p.RefreshStories())throw new Exception("expected first request");
            DrainStory(ui,()=>!p.StoryBusy);
            var wish=stories.Topics.Single(t=>t.CanPin);
            if(!stories.Pin(wish.Key))throw new Exception("expected initial wish");
            clock.At=StoryAt.AddDays(30).AddSeconds(-1);
            wire.Hold=status==200 ? "Belt":"basic";
            var queue=new StoryPosts(ui);
            SynchronizationContext.SetSynchronizationContext(queue);
            try
            {
                if(!p.RefreshStories() || !p.StoryBusy || !wire.HeldToken.CanBeCanceled)
                    throw new Exception("expected held response");
            }
            finally {SynchronizationContext.SetSynchronizationContext(ui);}
            clock.At=StoryAt.AddDays(30);
            if(stories.Pinned!=null)throw new Exception("expired pin was still visible");
            if(alarmFirst)p.TeamSafetyStoryTick();
            if(status==0)p.CancelStories();
            var reply=new HttpResponseMessage((HttpStatusCode)(status==0 ? 429:status));
            if(status==200)reply.Content=new ByteArrayContent(StoryWire.Square);
            wire.Delayed.SetResult(reply);
            DrainStory(ui,()=>Volatile.Read(ref queue.Pending)>0 && !p.StoryBusy);
            ui.Pump();
            string hint=status switch {200=>"그림",401=>"권한",429=>"한도",503=>"연결",_=>"취소"};
            string shown=p.StoryStatus;
            p.TeamSafetyStoryTick();
            Check(wire.Valid && stories.Present==(status==200) && stories.Pinned==null &&
                p.StoryCanRefresh==(status!=429) && shown.Contains(hint) && p.StoryStatus==shown &&
                !shown.Contains("유지") && !shown.Contains('→'),
                $"story expiry preserves current outcome and cannot resurrect the pin, status {status}, alarm first {alarmFirst}");
        }
    });
}
