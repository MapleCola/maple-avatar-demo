using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Avatar;

internal static partial class Checks
{
    // Uses TeamSafetyOutfit.cs's isolated in-process dispatcher fixture.
    private static unsafe void TeamSafetyOutfitCandidate()
    {
        var clock=new Clock{Now=new(2026,12,27,3,0,0,TimeSpan.FromHours(9))};
        var server=new OutfitServer("fixture");
        var spec=new PetSpec(new Selection("fixture","offline-key","world","fixture","current",280));
        using var group=new PetGroup(feeds:s=>new CharacterFeed(s.Character!,new Nexon(server)),
            windows:(_,_)=>new HomeSurface(),preferences:new Preferences(null),
            scheduleFactory:_=>new ScheduleStub(),time:clock,automatic:true);
        Mac.WithSafetyOutfitGroup(group,queue=>
        {
            delegate* unmanaged[Cdecl]<int,double*,int,byte*,int,int> dispatch=&Mac.Dispatch;
            delegate* unmanaged[Cdecl]<byte*,int,byte*,int> pixels=&WardrobePixels;
            if(dispatch(20,null,0,(byte*)pixels,0)!=1)throw new Exception("outfit candidate decoder setup");
            group.Configure([spec],false,true);
            var pet=group.Current;
            void Until(Func<bool> ready)
            {
                var elapsed=Stopwatch.StartNew();
                while(!ready())
                {
                    if(elapsed.Elapsed.TotalSeconds>8)throw new TimeoutException("outfit candidate queue");
                    queue.Pump();
                    Thread.Yield();
                }
            }
            void Drain()=>Until(()=>!pet.Loading && !pet.Wardrobe.Busy && !pet.Homework.Loading);
            Drain();
            var day=new DateOnly(2024,2,29);
            var another=new DateOnly(2024,3,1);
            pet.ChangeOutfit(day);Drain();
            int calls=server.Basics;
            int images=server.Images;
            server.WaitBasic=true;
            server.Status=503;
            pet.ChangeOutfit(another);
            Until(()=>server.Gate!=null);
            clock.Now=clock.Now.AddDays(30);
            server.FinishLate();Drain();
            Check(pet.Wardrobe.Expired && pet.Wardrobe.Date==day && !pet.Walking && pet.Portrait==null &&
                server.Basics==calls+1 && server.Images==images && !pet.Wardrobe.Status.Contains("유지"),
                "failed candidate after a clock jump cannot advertise retention of expired pixels");

            server.Status=200;
            pet.RefreshOutfit();Drain();
            Check(pet.Walking && pet.Wardrobe.Date==day && server.LastDate=="2024-02-29",
                "failed candidate does not overwrite the date retained for explicit recovery");
            calls=server.Basics;
            images=server.Images;
            server.WaitImage=images+1;
            pet.ChangeOutfit(another);
            Until(()=>server.Gate!=null);
            clock.Now=clock.Now.AddDays(30);
            server.FinishLate();Drain();
            Check(server.Basics==calls+1 && server.Images==images+1 && pet.Wardrobe.Date==day &&
                pet.Wardrobe.Expired && !pet.Walking && pet.Portrait==null && !pet.Wardrobe.Status.Contains("유지"),
                "a candidate that expires during image one cannot fetch images two through seven");

            pet.RefreshOutfit();Drain();
            clock.Now=clock.Now.AddDays(29);
            server.Color=2;
            server.WaitImage=server.Images+7;
            pet.ChangeOutfit(another);
            Until(()=>server.Gate!=null);
            clock.Now=clock.Now.AddDays(1);
            server.FinishLate();Drain();
            Check(server.Valid && !pet.Wardrobe.Expired && pet.Wardrobe.Date==another && pet.Portrait!=null &&
                  pet.Walking && pet.Wardrobe.FetchedAt==clock.Now.AddDays(-1) && !pet.Wardrobe.VisibleChange,
                "fresh candidate survives old expiry without presenting retired pictures as a witnessed change");
        });
    }
}
