using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace Avatar;

// This batch never enters preferences or a history file. It exists only until
// the selected session consumes the new sheet and computes one difference.
internal sealed record StoryBatch(IReadOnlyDictionary<string,JsonElement> Pages,
    PartnerProfile Profile,PartnerTopic[] Topics,int Missing);

internal sealed partial class Nexon
{
    // Duplicate JSON fields can conceal a stale date or conflicting slot.
    // This is checked once per explicit load, never from the frame loop.
    private static bool UniqueKeys(JsonElement node)
    {
        if(node.ValueKind==JsonValueKind.Object)
        {
            var keys=new HashSet<string>(StringComparer.Ordinal);
            foreach(var field in node.EnumerateObject())
                if(!keys.Add(field.Name) || !UniqueKeys(field.Value))return false;
        }
        else if(node.ValueKind==JsonValueKind.Array)
            foreach(var item in node.EnumerateArray())if(!UniqueKeys(item))return false;
        return true;
    }

    internal async Task<StoryBatch> CurrentStories(Selection owner,DateTimeOffset at,CancellationToken token,
        Func<byte[],Frame>? decoder=null)
    {
        Selection.ValidateKey(owner.Key);
        if(!Selection.ValidId(owner.Id))throw new LoadError("캐릭터를 다시 선택해 주세요.");
        var pages=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        int missing=0;
        foreach(string page in new[]{"basic","item-equipment","set-effect","skill-6","symbol-equipment",
            "pet-equipment","hexamatrix","dojang","cashitem-equipment"})
        {
            token.ThrowIfCancellationRequested();
            string path=page=="skill-6"?"skill":page;
            string url=Host+"/maplestory/v1/character/"+path+"?ocid="+owner.Id+
                (page=="skill-6"?"&character_skill_grade=6":"");
            byte[] data;
            try { data=await Fetch(url,owner.Key,token).ConfigureAwait(false); }
            catch(LoadError e) when(e.Kind==Problem.Invalid && page is not ("basic" or "item-equipment"))
            {
                // A character may not yet have a sixth job or a dojo record.
                missing++;
                continue;
            }
            JsonElement sheet;
            try { sheet=JsonSerializer.Deserialize<JsonElement>(data); }
            catch(JsonException) { throw new LoadError("게임 정보 형식을 확인할 수 없어요."); }
            if(sheet.ValueKind!=JsonValueKind.Object || !UniqueKeys(sheet) || !sheet.TryGetProperty("date",out var day) ||
               day.ValueKind!=JsonValueKind.Null ||
               sheet.TryGetProperty("ocid",out var id) &&
                   (id.ValueKind!=JsonValueKind.String || id.GetString()!=owner.Id) ||
               page=="basic" && (StorySelection.Text(sheet,"character_name")!=owner.Name ||
                                    StorySelection.Text(sheet,"world_name")!=owner.World) ||
               StorySelection.Text(sheet,"character_name") is {Length:>0} name && name!=owner.Name ||
               StorySelection.Text(sheet,"world_name") is {Length:>0} world && world!=owner.World)
                throw new LoadError("현재 캐릭터 정보가 달라졌어요. 목록을 다시 확인해 주세요.");
            pages.Add(page,sheet);
        }
        var selected=StorySelection.Read(pages,at,at.AddDays(30),at);
        var topics=new List<PartnerTopic>();
        decoder??=IconTile.Decode;
        foreach(var source in selected.Subjects)
        {
            token.ThrowIfCancellationRequested();
            if(!StorySelection.PublicIcon(source.Url))throw new LoadError("공개 아이콘 주소를 확인할 수 없어요.");
            try
            {
                // Never forward the key or append identifiers to public art requests.
                var data=await Fetch(source.Url,null,token).ConfigureAwait(false);
                token.ThrowIfCancellationRequested();
                var icon=await Task.Run(()=>decoder(data),token).ConfigureAwait(false);
                topics.Add(source.WithPicture(icon));
            }
            catch(LoadError error) when(error.Kind==Problem.Invalid){missing++;}
        }
        token.ThrowIfCancellationRequested();
        if(!topics.Any(t=>t.Kind==TopicKind.Equipment))
            throw new LoadError("지금 착용한 장비 그림을 확인할 수 없어요.");
        return new(pages,selected.Profile,topics.ToArray(),missing);
    }
}

internal sealed partial class PetSession
{
    private readonly GrowthHistory growth;
    private CancellationTokenSource? storyRequest;
    private DispatcherTimer? storyDeadline;
    private DateTimeOffset storyRetry;
    private DispatcherTimer? retryAlarm;
    private (GrowthNotice Change,int Version,double At)? growthOnReturn;

    // A failed request can briefly lock a button. Wake only that session
    // once when the deadline elapses. No automatic retries.
    private void UpdateRetryAlarm()
    {
        retryAlarm?.Stop();
        var now=Rest.Stories.Now;
        if(disposed || storyRetry<=now && outfitRetry<=now)return;
        if(retryAlarm==null)
        {
            retryAlarm=new DispatcherTimer(DispatcherPriority.Background);
            retryAlarm.Tick+=OnRetryReady;
        }
        var due=outfitRetry>now && (storyRetry<=now || outfitRetry<storyRetry) ? outfitRetry:storyRetry;
        retryAlarm.Interval=TimeSpan.FromMilliseconds(Math.Clamp((due-now).TotalMilliseconds,50,86400000));
        retryAlarm.Start();
    }
    private void OnRetryReady(object? sender,EventArgs e)
    {
        var now=Rest.Stories.Now;
        bool notify=false;
        if(storyRetry!=default && storyRetry<=now)
        {
            storyRetry=default;
            if(!StoryBusy)storyNote="게임 정보를 다시 불러올 수 있어요.";
            notify=true;
        }
        if(outfitRetry!=default && outfitRetry<=now)
        {
            outfitRetry=default;
            if(outfitRequest==null)outfitStatus="코디를 다시 불러올 수 있어요.";
            notify=true;
        }
        UpdateRetryAlarm();
        if(notify && !disposed)Changed?.Invoke(this);
    }

    private string? storyNote;
    internal bool StoryCanRefresh=>!disposed && feed is CharacterFeed c && c.Owns(Spec.Character) &&
        !StoryBusy && Rest.Stories.Now>=storyRetry;
    internal bool StoryBusy=>storyRequest!=null;
    internal string StoryStatus
    {
        get
        {
            if(StoryBusy)return "게임 정보를 불러오고 있어요.";
            if(Rest.Stories.Present && !Rest.Stories.Profile.Live(Rest.Stories.Now))return "게임 정보 사용 기한이 지났어요.";
            if(storyNote!=null)return storyNote;
            return feed is CharacterFeed ? "선택한 캐릭터의 최신 게임 정보를 불러올 수 있어요." :
                "샘플에서는 게임 정보를 조회하지 않아요.";
        }
    }

    // A response or cancellation can cross the old profile's deadline
    // before the dispatcher alarm. Retire that profile in either order.
    private bool ClearExpiredStories(DateTimeOffset now)
    {
        var stories=Rest.Stories;
        if(!stories.Present || stories.Profile.Live(now))return false;
        storyDeadline?.Stop();
        stories.Clear();
        DreamLoot.SetItems(Greetings,[]);
        growth.Clear();
        growthOnReturn=null;
        return true;
    }

    internal bool RefreshStories()
    {
        if(!StoryCanRefresh || feed is not CharacterFeed live)return false;
        ClearExpiredStories(Rest.Stories.Now);
        // A delayed rate-limit tick must not overwrite this attempt's result.
        storyRetry=default;
        storyRequest=new CancellationTokenSource();
        var current=storyRequest;
        _=ReadStories(live,current,Spec);
        if(storyRequest==current)Changed?.Invoke(this);
        return true;
    }
    private async Task ReadStories(CharacterFeed live,CancellationTokenSource request,PetSpec owner)
    {
        bool Current()=>!disposed && request==storyRequest && !request.IsCancellationRequested && owner.Matches(Spec);
        try
        {
            var batch=await live.ReadStories(Rest.Stories.Now,request.Token);
            if(Current())InstallStories(batch);
        }
        catch(Exception e) when(e is not OutOfMemoryException)
        {
            if(!Current())return;
            ClearExpiredStories(Rest.Stories.Now);
            if(e is LoadError {Kind:Problem.Limit})
            {
                storyRetry=Rest.Stories.Now.AddMinutes(1);
                UpdateRetryAlarm();
            }
            storyNote=e switch
            {
                LoadError {Kind:Problem.Limit} => "호출 한도에 도달했어요. 1분 뒤에 다시 시도해 주세요.",
                LoadError {Kind:Problem.Account} => "게임 정보 권한을 확인해 주세요.",
                LoadError {Kind:Problem.Connection} or OperationCanceledException=>"넥슨에 연결할 수 없어요.",
                _=>"현재 게임 정보를 확인할 수 없어요."
            };
            if(Rest.Stories.Topics.Count>0)storyNote+=" 지난 내용을 유지해요.";
        }
        finally
        {
            if(request==storyRequest)
            {
                storyRequest=null;
                if(!disposed)Changed?.Invoke(this);
            }
            request.Dispose();
        }
    }

    internal void CancelStories()
    {
        if(storyRequest is not {} current)return;
        storyRequest=null;
        current.Cancel();
        ClearExpiredStories(Rest.Stories.Now);
        storyNote="게임 정보 갱신을 취소했어요.";
        if(!disposed)Changed?.Invoke(this);
    }

    private void OnStoryReturn()
    {
        if(growthOnReturn is not {} signal)return;
        growthOnReturn=null;
        if(disposed || !Walking || signal.Version!=Rest.Stories.Generation ||
            !Rest.Stories.Profile.Live(Rest.Stories.Now) ||
            Actor.ReplyNow-signal.At is <0 or >8)return;
        var topic=Rest.Stories.Topics.FirstOrDefault(t=>t.InUse && t.Kind==signal.Change.PictureKind &&
            t.Name==signal.Change.TopicName &&
            t.Live(Rest.Stories.Now));
        Actor.ShowGrowth(topic,signal.Change.Cue);
    }

    private void InstallStories(StoryBatch batch)
    {
        var owner=batch.Profile;
        var stories=Rest.Stories;
        var now=stories.Now;
        ClearExpiredStories(now);
        if(!owner.Live(now) || !batch.Topics.Any(t=>t.Kind==TopicKind.Equipment && t.Live(now)) ||
           stories.Profile.Live(now) && (owner.AsOf<stories.Profile.AsOf ||
             owner.Job==stories.Profile.Job && owner.Level<stories.Profile.Level))
            throw new LoadError("다시 확인해 주세요.");
        var change=growth.Observe(batch.Pages,owner.AsOf,owner.Expires);
        stories.Replace(Greetings,owner,batch.Topics);
        storyNote=$"그림 {stories.Topics.Count}개" + (batch.Missing>0 ? " · 일부 자료 제외":"");
        growthOnReturn=null;
        if(change!=null)
        {
            storyNote+="\n"+change.Summary;
            if(Walking)
            {
                growthOnReturn=(change,stories.Generation,Actor.ReplyNow);
                if(!MenuOpen)OnStoryReturn();
            }
        }
        if(storyDeadline==null)
        {
            storyDeadline=new DispatcherTimer(DispatcherPriority.Background);
            storyDeadline.Tick+=StoryExpiry;
        }
        StoryExpiry(null,EventArgs.Empty);
    }

    private void StoryExpiry(object? sender,EventArgs args)
    {
        if(storyDeadline==null)return;
        storyDeadline.Stop();
        var stories=Rest.Stories;
        var now=stories.Now;
        if(disposed || !stories.Present)return;
        if(ClearExpiredStories(now))
        {
            storyNote="게임 정보 사용 기한이 지났어요.";
            Changed?.Invoke(this);
            return;
        }
        var until=stories.Profile.Expires;
        if(stories.Profile.AsOf.AddDays(30)<until)until=stories.Profile.AsOf.AddDays(30);
        storyDeadline.Interval=TimeSpan.FromMilliseconds(Math.Clamp((until-now).TotalMilliseconds,50,86400000));
        storyDeadline.Start();
    }
    private void DisposeStories()
    {
        CancelStories();
        if(storyDeadline!=null)
        {
            storyDeadline.Stop();
            storyDeadline.Tick-=StoryExpiry;
            storyDeadline=null;
        }
        if(retryAlarm!=null)
        {
            retryAlarm.Stop();
            retryAlarm.Tick-=OnRetryReady;
            retryAlarm=null;
        }
        growthOnReturn=null;
        storyNote=null;
        growth.Clear();
    }
}

internal sealed partial class Walker
{
    internal bool ShowGrowth(PartnerTopic? subject,ThoughtCue cue) =>
        !Checking && VisibleOnPath && Ready && !Idle && !Dozing && !RestSleeping && !LedgeEngaged && !space.Moving &&
        !DeviceEmoji.IsHand(FriendlyMark) && Thought.OfferReply(subject,cue,lastNow,false);
}
