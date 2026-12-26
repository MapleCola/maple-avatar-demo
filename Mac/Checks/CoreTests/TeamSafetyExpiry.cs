namespace Avatar;

internal static partial class Checks
{
    private static void TeamSafetyExpiry()
    {
        unsafe
        {
            var previous=SynchronizationContext.Current;
            delegate* unmanaged[Cdecl]<int,double*,int,byte*,int,int> dispatch=&Mac.Dispatch;
            delegate* unmanaged[Cdecl]<byte*,int,byte*,int> decode=&WardrobePixels;
            try
            {
                if(dispatch(20,null,0,(byte*)decode,0)!=1)throw new Exception("test decoder unavailable");
                var queue=new UIQueue();
                SynchronizationContext.SetSynchronizationContext(queue);
                var start=new DateTimeOffset(2026,12,27,4,0,0,TimeSpan.FromHours(9));
                var clock=new StoryClock(start);
                var owner=new Selection("fixture","offline-key","world","fixture");
                int opened=0;
                PetSession Session(OutfitServer server)=>new(new PetSpec(owner),0,
                    new CharacterFeed(owner,new Nexon(server)),(_,_)=>{opened++;return new HomeSurface();},
                    new MeetingSpace(),new Preferences(null),new ScheduleStub(),clock);
                void Drain(PetSession p)=>DrainStory(queue,()=>!p.Loading && !p.Homework.Loading);

                var broken=new OutfitServer("fixture"){Broken=true};
                using(var p=Session(broken))
                {
                    p.Detail(true);
                    Drain(p);
                    Check(broken.Valid && broken.Basics==1 && broken.Images==1 &&
                        p.Library.Failed==1 && p.Portrait==null && p.Wardrobe.FetchedAt==start,
                        "first image failure retains the original retrieval time for expiry");
                    broken.Broken=false;
                    clock.At=start.AddDays(30);
                    p.Retry();
                    Drain(p);
                    Check(p.Wardrobe.Expired && p.Portrait==null && p.Library.Loaded==0 &&
                        broken.Basics==1 && broken.Images==1,
                        "a gallery retry at 30 days cannot reuse the expired image address");
                    Check(p.RefreshOutfit(),"the selected owner can explicitly refresh an expired first look");
                    DrainStory(queue,()=>!p.Wardrobe.Busy && !p.Loading);
                    Check(broken.Valid && broken.Basics==2 && broken.Images==8 && !p.Wardrobe.Expired &&
                        p.Portrait!=null && p.Wardrobe.FetchedAt==clock.At,
                        "explicit refresh obtains a new basic record and seven fresh pictures");
                    clock.At=clock.At.AddDays(30);
                    p.SetWalk(true);
                    Drain(p);
                    Check(p.Wardrobe.Expired && !p.Walking && opened==0 && p.Library.Loaded==0 &&
                        broken.Basics==2 && broken.Images==8,
                        "an already cached walk cannot reopen before a delayed expiry alarm runs");
                }

                clock.At=start;
                var delayed=new OutfitServer("fixture"){WaitImage=1};
                using(var p=Session(delayed))
                {
                    p.Detail(true);
                    DrainStory(queue,()=>delayed.Gate!=null);
                    clock.At=start.AddDays(30);
                    delayed.FinishLate();
                    Drain(p);
                    Check(delayed.Valid && delayed.Basics==1 && delayed.Images==1 &&
                        p.Portrait==null && p.Wardrobe.Expired && p.Library.Loaded==0,
                        "a picture crossing the expiry instant is retired before the portrait can use it");
                }

                clock.At=start;
                var control=new OutfitServer("fixture"){WaitImage=1};
                using(var p=Session(control))
                {
                    p.Detail(true);
                    DrainStory(queue,()=>control.Gate!=null);
                    clock.At=start.AddDays(30).AddTicks(-1);
                    control.FinishLate();
                    Drain(p);
                    Check(control.Valid && control.Basics==1 && control.Images==1 && p.Portrait!=null &&
                        !p.Wardrobe.Expired && p.Wardrobe.FetchedAt==start,
                        "the first picture is still valid exactly one tick before the retention deadline");
                }
            }
            finally
            {
                dispatch(20,null,0,null,0);
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }
    }
}
