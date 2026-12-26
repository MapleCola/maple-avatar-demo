using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace Avatar;

// Test assembly only. Keep the real op 5 / op 17 path, but substitute an
// isolated group fed by the existing offline packet and test decoder.
public static partial class Mac
{
    internal static void WithSafetyOutfitGroup(PetGroup fixture,Action<UIQueue> body)
    {
        var savedGroup=group;
        var savedDetails=details;
        var savedPortrait=image[3];
        var previous=SynchronizationContext.Current;
        var priorDecoder=decoder;
        try
        {
            group=fixture;
            details=false;
            SynchronizationContext.SetSynchronizationContext(ui);
            body(ui);
        }
        finally
        {
            group=savedGroup;
            details=savedDetails;
            image[3]=savedPortrait;
            decoder=priorDecoder;
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }
}

internal static partial class Checks
{
    private static void TeamSafetyOutfit()
    {
        var clock=new Clock{Now=new(2026,12,27,3,0,0,TimeSpan.FromHours(9))};
        var server=new OutfitServer("fixture");
        var spec=new PetSpec(new Selection("fixture","offline-key","world","fixture","current",280));
        using var group=new PetGroup(
            feeds:s=>new CharacterFeed(s.Character!,new Nexon(server)),
            windows:(_,_)=>new HomeSurface(), preferences:new Preferences(null),
            scheduleFactory:_=>new ScheduleStub(), time:clock,automatic:true);
        Mac.WithSafetyOutfitGroup(group,queue=>RunSafetyOutfit(group,queue,clock,server,spec));
    }

    private static unsafe void RunSafetyOutfit(PetGroup group,UIQueue queue,Clock clock,OutfitServer server,PetSpec spec)
    {
        delegate* unmanaged[Cdecl]<int,double*,int,byte*,int,int> dispatch=&Mac.Dispatch;
        delegate* unmanaged[Cdecl]<byte*,int,byte*,int> pixels=&WardrobePixels;
        if(dispatch(20,null,0,(byte*)pixels,0)!=1)throw new Exception("outfit decoder setup");
        group.Configure([spec],false,true);
        var pet=group.Current;
        void Until(Func<bool> ready)
        {
            var elapsed=Stopwatch.StartNew();
            while(!ready())
            {
                if(elapsed.Elapsed.TotalSeconds>8)throw new TimeoutException("outfit recovery queue");
                queue.Pump();
                Thread.Yield();
            }
        }
        void Drain()=>Until(()=>!pet.Loading && !pet.Wardrobe.Busy && !pet.Homework.Loading);
        (int ticket,string problem) Snapshot()
        {
            var bytes=new byte[65536];
            fixed(byte* output=bytes)
            {
                int length=dispatch(5,null,0,output,bytes.Length);
                if(length<1 || length>bytes.Length)throw new Exception("outfit state packet");
                using var json=JsonDocument.Parse(bytes.AsMemory(0,length));
                var person=json.RootElement.GetProperty("people")[0];
                return (person.GetProperty("ticket").GetInt32(),person.GetProperty("problem").GetString()??"");
            }
        }
        int Retry(int? ticket)
        {
            double* args=stackalloc double[2];
            args[0]=0; args[1]=ticket??0;
            return dispatch(17,args,ticket.HasValue ? 2:1,null,0);
        }
        Drain();
        var day=new DateOnly(2024,2,29);
        Check(pet.Walking && pet.ChangeOutfit(day),"outfit recovery starts with a live walk");
        Drain();
        int calls=server.Basics;
        int images=server.Images;
        var original=pet.Portrait;
        clock.Now=clock.Now.AddDays(30).AddTicks(-1);
        Check(!pet.CheckOutfitExpiry() && original!=null && pet.Portrait==original && Snapshot().problem=="",
            "outfit gallery has no expiry error before thirty days");
        clock.Now=clock.Now.AddTicks(1);
        Check(pet.CheckOutfitExpiry() && pet.Wardrobe.Expired && !pet.Walking && !pet.MenuOpen &&
              pet.WantsWalk && pet.Portrait==null && !pet.OpenMenu(false) && pet.Library.Loaded==0,
            "expiry removes pictures and the walking menu but preserves walking intent");
        var expired=Snapshot();
        Check(expired.problem.Contains("코디") && expired.problem.Contains("2024-02-29"),
            "the gallery exposes explicit recovery for the expired historical day");
        pet.SetWalk(false);pet.SetWalk(true);
        pet.Retry();
        Drain();
        Retry(null);Retry(expired.ticket+1);Drain();
        Check(server.Basics==calls && server.Images==images && pet.Wardrobe.Expired && !pet.Walking,
            "ordinary restart, automatic retry, unticketed and stale commands cannot fetch the expired look");
        server.Status=429;
        Retry(expired.ticket);Drain();
        Check(server.Basics==calls+1 && server.Images==images && server.LastDate=="2024-02-29" &&
              Snapshot().problem.Contains("한도") && pet.Wardrobe.Expired && !pet.Wardrobe.Available && !pet.Walking,
            "gallery retry requests only the selected historical day and surfaces rate limiting");
        server.Status=200;
        Retry(expired.ticket);Drain();
        Check(server.Basics==calls+1 && pet.Portrait==null,
            "a rate-limited click cannot retry early or restore stale pixels");
        clock.Now=clock.Now.AddMinutes(1);
        server.WaitImage=images+7;
        Retry(expired.ticket);
        Until(()=>server.Gate!=null);
        Retry(expired.ticket);
        Check(server.Basics==calls+2 && server.Images==images+7 && pet.Wardrobe.Busy && pet.Wardrobe.Expired &&
              !pet.Walking && pet.Portrait==null && snapshotBusy(),
            "a second click while image seven is pending neither duplicates the call nor exposes partial pictures");
        bool snapshotBusy()=>Snapshot().problem.Contains("불러오고");
        server.FinishLate();Drain();
        Check(server.Valid && server.LastDate=="2024-02-29" && server.Basics==calls+2 &&
              pet.Wardrobe.Date==day && pet.Wardrobe.FetchedAt==clock.Now && !pet.Wardrobe.Expired &&
              pet.Portrait!=null && pet.Portrait!=original && pet.Walking && Snapshot().problem=="",
            "ticketed gallery retry clears the problem and restarts the selected walk from fresh pictures");

        pet.ChangeOutfit(null);Drain();
        calls=server.Basics;
        pet.SetWalk(false);
        clock.Now=clock.Now.AddDays(30);
        Check(pet.CheckOutfitExpiry() && Snapshot().problem.Contains("최신"),"latest recovery is explicitly identified");
        Retry(expired.ticket);Drain();
        Check(server.Basics==calls+1 && server.LastDate==null && !pet.Wardrobe.Expired &&
              pet.Portrait!=null && !pet.WantsWalk && !pet.Walking && Snapshot().problem=="",
            "retry of the latest look omits date and respects a stopped walk");
    }
}
