using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace Avatar;

// A native view can follow this value and PetGroup.Changed. Never send it
// a request URL, a server error, the account, or the character identifier.
internal readonly record struct WardrobeState(bool Available,bool Busy,bool Expired,
    DateOnly? Date,DateOnly? RequestedDate,DateOnly FirstDate,DateOnly LastDate,
    DateTimeOffset? FetchedAt,string Status,int Revision,bool VisibleChange);

internal sealed partial class PetSession
{
    private CancellationTokenSource? outfitRequest;
    private DispatcherTimer? outfitAlarm;
    private DateOnly? outfitDate,requestedOutfit;
    private DateTimeOffset? outfitFetched;
    private DateTimeOffset outfitRetry;
    private bool outfitExpired;
    private int outfitRevision;
    // This flag belongs to the last completed revision. It reports changed
    // pixels only. Each friend still has to witness both sides of a swap.
    private bool outfitChanged;
    internal Task OutfitCompletion { get; private set; } = Task.CompletedTask;
    private string outfitStatus="";
    // Both live surfaces retain exactly the seven frames passed to makeWindow.
    // Keep the window, contact, direct-manipulation state and lane in place.
    private Frame[]? walkPictures;

    private bool CanChangeOutfit => !disposed && !BlockedByPresence &&
        feed is CharacterFeed c && c.Owns(Spec.Character);

    internal WardrobeState Wardrobe
    {
        get
        {
            var now=Rest.Stories.Now;
            string status=outfitStatus;
            if(disposed)status="연결이 종료됐어요.";
            else if(BlockedByPresence)status="산책에 돌아오면 코디를 바꿀 수 있어요.";
            else if(!CanChangeOutfit)status="연결한 캐릭터만 코디를 불러올 수 있어요.";
            return new(CanChangeOutfit && now>=outfitRetry,outfitRequest!=null,outfitExpired,outfitDate,requestedOutfit,
                CharacterLook.First,CharacterLook.Last(now),outfitFetched,status,outfitRevision,outfitChanged);
        }
    }

    // An expired walker no longer has a right-click menu. Keep recovery
    // on the selected character's existing, explicit gallery retry button.
    internal string? OutfitProblem => !disposed && outfitExpired ? Wardrobe.Status : null;
    internal void RetryFromPanel()
    {
        if(disposed || outfitRequest!=null)return;
        CheckOutfitExpiry();
        if(outfitExpired)RefreshOutfit();
        else Retry();
    }

    internal bool RefreshOutfit()=>ChangeOutfit(outfitDate);

    internal bool ChangeOutfit(DateOnly? date)
    {
        if(!CanChangeOutfit || feed is not CharacterFeed source)return false;
        CheckOutfitExpiry();
        if(outfitRequest!=null && requestedOutfit==date)return false;
        CancelCandidate();
        var now=source.Clock.GetUtcNow();
        if(!CharacterLook.Available(date,now) || now<outfitRetry)
        {
            outfitStatus=now<outfitRetry ? "호출 한도에 도달했어요. 잠시 뒤에 다시 시도해 주세요." :
                $"{CharacterLook.Format(CharacterLook.First)}∼{CharacterLook.Format(CharacterLook.Last(now))} 중에서 골라 주세요.";
            Changed?.Invoke(this);
            return false;
        }
        // The old rate-limit alarm can still be queued on the dispatcher.
        outfitRetry=default;
        requestedOutfit=date;
        var owner=outfitRequest=new CancellationTokenSource();
        outfitStatus=date is {} day ? $"{CharacterLook.Format(day)} 코디를 불러오고 있어요." :
            "최신 코디를 불러오고 있어요.";
        OutfitCompletion=LoadOutfit(source,Spec,owner,date);
        Changed?.Invoke(this);
        return true;
    }

    internal void CancelOutfit()
    {
        if(outfitRequest==null)return;
        CancelCandidate();
        outfitStatus="코디 불러오기를 취소했어요.";
        Changed?.Invoke(this);
    }
    private void CancelCandidate()
    {
        var request=outfitRequest;
        outfitRequest=null;
        requestedOutfit=null;
        request?.Cancel();
    }

    private async Task LoadOutfit(CharacterFeed source,PetSpec selected,CancellationTokenSource owner,DateOnly? date)
    {
        var token=owner.Token;
        bool Current()=>owner==outfitRequest && !token.IsCancellationRequested && Spec==selected && CanChangeOutfit;
        bool preparingImages=false,applied=false;
        try
        {
            await Task.Yield();
            if(!Current())return;
            var look=await source.Look(date,token);
            if(!Current())return;
            preparingImages=true;
            var candidate=new Library();
            foreach(var slot in candidate.WalkSlots)
            {
                if(source.DelayMs>0)await Task.Delay(source.DelayMs,token);
                if(!look.Live(source.Clock.GetUtcNow()))throw new LoadError("코디 기록의 사용 기한이 지났어요.");
                var image=await source.Read(look,slot,token);
                if(!Current())return;
                candidate.StoreCharacterBody(slot,image);
            }
            var pictures=candidate.ForWalk(); // Includes distinctness and transparency.
            CheckOutfitExpiry();
            if(!Current())return;
            if(!look.Live(source.Clock.GetUtcNow()))throw new LoadError("코디 기록의 사용 기한이 지났어요.");

            // No await from validation to adoption. A refreshed URL alone
            // cannot vouch for the old expressions, even on the same day.
            outfitChanged=false;
            if(walkPictures is {} previous)
                for(int i=0;i<pictures.Length;i++)
                    if(previous[i].Fingerprint!=pictures[i].Fingerprint){outfitChanged=true;break;}
            if(outfitChanged && walkPictures!=null)Actor.BeforeOutfit(walkPictures,pictures);
            bool active=Rest.Active;
            DiscardPictures();
            source.Current=look;
            foreach(var slot in candidate.WalkSlots)
                Library.StoreCharacterBody(Library.Groups[slot.Motion.Id][slot.Index],slot.Frame!);
            if(walkPictures!=null)pictures.CopyTo(walkPictures,0);
            Actor.OutfitBounds=candidate.Bounds;
            Rest.SetActive(active);
            if(resumeWalkOnRetry)WantsWalk=true;
            resumeWalkOnRetry=false;
            Failure=WalkError=null;
            outfitExpired=false;
            ObserveOutfit();
            outfitRevision++;
            applied=true;
            outfitStatus=date is {} day ? $"{CharacterLook.Format(day)} 코디를 적용했어요." : "최신 코디를 적용했어요.";
        }
        catch(Exception error) when(error is not OutOfMemoryException)
        {
            if(!Current())return;
            CheckOutfitExpiry();
            if(!Current())return;
            if(error is LoadError {Kind:Problem.Limit})
            {
                outfitRetry=source.Clock.GetUtcNow().AddMinutes(1);
                UpdateRetryAlarm();
            }
            outfitStatus=error switch
            {
                LoadError {Kind:Problem.Limit} => "호출 한도에 도달했어요. 잠시 뒤에 다시 시도해 주세요.",
                LoadError {Kind:Problem.Connection} or OperationCanceledException => "넥슨에 연결할 수 없어요. 잠시 뒤에 다시 시도해 주세요.",
                LoadError known when !preparingImages => known.Message,
                _ when preparingImages => "산책에 필요한 코디 그림 7장을 확인할 수 없어요.",
                _ => "코디를 불러올 수 없어요."
            };
            if(!outfitExpired && Portrait!=null)outfitStatus+=" 기존 코디를 유지해요.";
        }
        finally
        {
            owner.Dispose();
            if(owner==outfitRequest)
            {
                outfitRequest=null;
                requestedOutfit=null;
                if(applied)Schedule();
                Changed?.Invoke(this);
            }
        }
    }

    private void DiscardPictures()
    {
        var previous=load;
        load=null;
        previous?.Cancel();
        readingSeat=airBlocked=faceTurn=false;
        reactionRead=null;
        detailRequest=failedReaction=null;
        optionalProblem=null;
        allowance=loadedThrough=0;
        Actor.ForgetOutfit();
        Greetings.Release();
        Rest.ClearOutfit();
        Library.Clear();
    }

    private void ObserveOutfit()
    {
        if(feed is not CharacterFeed {Current:{} look})return;
        outfitDate=look.Date;
        outfitFetched=look.FetchedAt;
        if(outfitAlarm==null)
        {
            outfitAlarm=new DispatcherTimer(DispatcherPriority.Background);
            outfitAlarm.Tick+=CheckDeadline;
        }
        ArmOutfitAlarm();
    }

    private void ArmOutfitAlarm()
    {
        if(outfitAlarm==null || outfitFetched is not {} received)return;
        var now=Rest.Stories.Now;
        // One wake-up at the next KST historical rollover or expiry. WPF
        // also limits the timer interval to Int32.MaxValue milliseconds.
        var release=KoreanCalendar.MidnightAfter(now).AddHours(2);
        if(KoreanCalendar.Local(now).Hour<2)release=release.AddDays(-1);
        var expires=received.AddDays(30);
        var due=release<expires ? release:expires;
        outfitAlarm.Stop();
        outfitAlarm.Interval=TimeSpan.FromMilliseconds(Math.Clamp((due-now).TotalMilliseconds,50,86400000));
        outfitAlarm.Start();
    }

    private void CheckDeadline(object? sender,EventArgs args)
    {
        if(disposed)return;
        if(!CheckOutfitExpiry())
        {
            ArmOutfitAlarm();
            Changed?.Invoke(this);
        }
    }

    // Never auto-fetch a historical date or silently fall back to today's
    // picture at expiry. Retain the selected day for an explicit retry.
    internal bool CheckOutfitExpiry()
    {
        if(disposed || outfitExpired || feed is not CharacterFeed {Current:{} look} source ||
            look.Live(source.Clock.GetUtcNow()))return false;
        outfitExpired=true;
        outfitChanged=false;
        outfitAlarm?.Stop();
        Detach();
        DiscardPictures();
        source.Current=null;
        var label=outfitDate is {} day ? CharacterLook.Format(day) : "최신";
        outfitStatus=$"{label} 코디의 사용 기한이 지났어요. 재시도하면 다시 불러와요.";
        Changed?.Invoke(this);
        return true;
    }

    private void ReleaseOutfit()
    {
        CancelCandidate();
        if(outfitAlarm!=null)
        {
            outfitAlarm.Tick-=CheckDeadline;
            outfitAlarm.Stop();
        }
        if(feed is CharacterFeed source)source.Current=null;
        outfitChanged=false;
        OutfitCompletion=Task.CompletedTask;
        outfitDate=null;
        outfitFetched=null;
        outfitStatus="";
    }
}

internal sealed partial class Walker
{
    internal Rect? OutfitBounds {get;set;}
    // Retire held images without resetting the walker, the meeting space,
    // personal preferences, itinerary, or a pending homework celebration.
    internal void ForgetOutfit()
    {
        Life.End();
        Thought.Reset();
        Home.ForgetOutfit();
        WakeIndoor();
        EndFriendGesture();
        Images.Clear();
        Faces.Clear();
        foreach(var slot in Faces.Slots)slot.Reset();
        Rails.Retry();
        tapPicture=jumpFrame=gatherFrame=ending=null;
        lastTapPicture=null;
        if(pressedHop is {} hop)pressedHop=hop with {Extra=null};
        OutfitBounds=null;
    }
}
