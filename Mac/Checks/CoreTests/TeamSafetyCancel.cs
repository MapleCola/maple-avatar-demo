using System.Net;

namespace Avatar;

// Test target only. Advance the real retry callback with a fake clock
// without sleeping or touching the native event loop.
internal sealed partial class PetSession
{
    internal void TeamSafetyRetryTick()=>OnRetryReady(null,EventArgs.Empty);
}

internal static partial class Checks
{
    private static void TeamSafetyCancel()=>WithStoryQueue(ui=>
    {
        bool Reselect(string job,int level,bool limited,bool expectCancel)
        {
            var wire=new StoryWire();
            var clock=new StoryClock(StoryAt);
            using var group=new PetGroup(s=>new CharacterFeed(s.Character!,new Nexon(wire)),
                (_,_)=>new HomeSurface(),new Preferences(null),_=>new ScheduleStub(),clock);
            PetSpec Select(string role,int rank)=>new(new Selection(StoryOwner.Name,StoryOwner.Key,
                StoryOwner.World,StoryOwner.Id,role,rank));
            group.Configure([Select("히어로",273)],false,false);
            var pet=group.Current;
            var album=pet.Rest.Stories;
            if(!pet.RefreshStories())throw new Exception("missing initial read");
            DrainStory(ui,()=>!pet.StoryBusy);
            var goal=album.Topics.Single(t=>t.CanPin);
            if(!album.Pin(goal.Key))throw new Exception("missing baseline pin");
            var original=album.Generation;
            clock.At=clock.At.AddMinutes(1);
            wire.Hold="Belt";
            wire.Gear(18);
            var posts=new StoryPosts(ui);
            SynchronizationContext.SetSynchronizationContext(posts);
            try
            {
                if(!pet.RefreshStories() || !pet.StoryBusy || !wire.HeldToken.CanBeCanceled)
                    throw new Exception("failed to hold the first picture");
            }
            finally{SynchronizationContext.SetSynchronizationContext(ui);}
            int calls=wire.Calls.Count;
            group.Configure([Select(job,level)],false,false);
            bool owned=group.Current==pet && pet.Spec.Character?.Job==job && pet.Spec.Character.Level==level &&
                pet.StoryBusy!=expectCancel && wire.HeldToken.IsCancellationRequested==expectCancel;
            var after=pet.StoryStatus;
            wire.Delayed.SetResult(limited ? new HttpResponseMessage(HttpStatusCode.TooManyRequests) :
                new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(StoryWire.Square)});
            DrainStory(ui,()=>Volatile.Read(ref posts.Pending)>0);
            ui.Pump();
            return owned && wire.Valid && pet.StoryCanRefresh && !pet.StoryBusy &&
                (expectCancel ? album.Generation==original && album.Pinned==goal &&
                    wire.Calls.Count==calls && pet.StoryStatus==after :
                    album.Generation>original && album.Topics.Single(t=>t.InUse).Stars==18);
        }

        bool LateStoryAlarm()
        {
            var wire=new StoryWire();
            var clock=new StoryClock(StoryAt);
            using var pet=StorySession(wire,clock);
            wire.Status["basic"]=429;
            if(!pet.RefreshStories())throw new Exception("rate-limit test did not start");
            DrainStory(ui,()=>!pet.StoryBusy);
            if(pet.StoryCanRefresh || !pet.StoryStatus.Contains("한도"))return false;
            clock.At=clock.At.AddMinutes(1);
            wire.Status["basic"]=401;
            if(!pet.RefreshStories())return false;
            DrainStory(ui,()=>!pet.StoryBusy);
            var result=pet.StoryStatus;
            pet.TeamSafetyRetryTick();
            return pet.StoryCanRefresh && result.Contains("권한") && result==pet.StoryStatus &&
                wire.Valid && wire.Calls.Count==2;
        }

        bool LateOutfitAlarm()
        {
            var server=new OutfitServer("fixture"){Status=429};
            var clock=new StoryClock(StoryAt);
            var owner=new Selection("fixture","offline-key","world","fixture");
            using var pet=new PetSession(new PetSpec(owner),0,new CharacterFeed(owner,new Nexon(server)),
                (_,_)=>new HomeSurface(),new MeetingSpace(),new Preferences(null),new ScheduleStub(),clock);
            if(!pet.RefreshOutfit())throw new Exception("outfit rate-limit test did not start");
            DrainStory(ui,()=>!pet.Wardrobe.Busy);
            if(pet.Wardrobe.Available || !pet.Wardrobe.Status.Contains("한도"))return false;
            clock.At=clock.At.AddMinutes(1);
            server.Status=503;
            if(!pet.RefreshOutfit())return false;
            DrainStory(ui,()=>!pet.Wardrobe.Busy);
            var result=pet.Wardrobe.Status;
            pet.TeamSafetyRetryTick();
            return pet.Wardrobe.Available && result.Contains("연결") && result==pet.Wardrobe.Status &&
                server.Valid && server.Basics==2 && server.Images==0;
        }

        var results=new (bool Ok,string Description)[]{
            (Reselect("히어로",273,false,false),"unchanged identity and metadata retain the pending read"),
            (Reselect("히어로",274,false,true),"a newer roster level invalidates a delayed former story"),
            (Reselect("팔라딘",273,true,true),"a changed job cannot inherit the old pending 429"),
            (LateStoryAlarm(),"a delayed game-info alarm preserves a newer permission error"),
            (LateOutfitAlarm(),"a delayed outfit alarm preserves a newer connection error")
        };
        var failed=results.Where(r=>!r.Ok).Select(r=>r.Description).ToArray();
        if(failed.Length!=0)throw new Exception(string.Join(" / ",failed));
        foreach(var item in results)Check(item.Ok,item.Description);
    });
}
