using System;
using System.Linq;

namespace Avatar;

internal enum PartnerAsk { Pet=1, Recent=2, Pending=3, Wish=4, Cheer=5 }

// A question reads the existing snapshot. It never starts a fetch, extends
// its lifetime or observes a completion transition on its own.
internal sealed partial class Homework
{
    private object? replyOwner;
    internal int ReplyRevision {get;private set;}
    private DateOnly? replyDate;

    internal string? ReplyProblem(object? expected)
    {
        if(disposed)return "숙제 연결이 끝났어요.";
        if(Sample || expected==null)return "샘플 숙제는 실제 진행도에 포함하지 않아요.";
        if(Loading)return "숙제를 확인하고 있어요.";
        if(failed)return "최근 숙제 조회에 실패했어요.";
        if(received is not {} stamp)return "숙제 보기에서 오늘 기록을 먼저 확인해 주세요.";
        if(last==null)return "조회할 수 있는 숙제 기록이 없어요.";
        if(replyOwner==null)return "실제 캐릭터의 숙제 기록을 확인하지 못했어요.";
        if(replyOwner!=expected)return "선택한 캐릭터의 숙제 기록이 아니에요.";
        var now=clock.GetUtcNow();
        if(replyDate==null)return "숙제 기록의 날짜를 확인할 수 없어요.";
        if(replyDate!=KoreanCalendar.Day(now) || replyDate!=KoreanCalendar.Day(stamp))
            return "한국 시각으로 오늘의 숙제 기록이 필요해요.";
        if(now<stamp || now-stamp>=TimeSpan.FromMinutes(10) || !ReferenceEquals(last,Rows))
            return "이전 숙제 기록이에요. 숙제 보기에서 새로고침해 주세요.";
        if(last.Length!=5 || !last[1].LiveDaily)return "이 캐릭터의 등록 목록을 확인할 수 없어요.";
        return null;
    }
}

internal static partial class Checklist
{
    // The details view can use a broader hint, but a direct reply needs a
    // single known region in the quest and an exact equipped symbol.
    internal static string QuestKey(string name)
    {
        var compact=name.Normalize().Replace(" ","",StringComparison.Ordinal);
        const string prefix="[일일퀘스트]";
        return compact.StartsWith(prefix,StringComparison.Ordinal) ? compact[prefix.Length..] : compact;
    }

    internal static bool PersonalQuest(string key)=>
        !key.Contains("몬스터파크",StringComparison.Ordinal) && !key.Contains("월드",StringComparison.Ordinal) &&
        !key.Contains("계정",StringComparison.Ordinal) && !key.Contains("예비",StringComparison.Ordinal) &&
        !key.Contains("본캐",StringComparison.Ordinal) && !key.Contains("메이플ID",StringComparison.OrdinalIgnoreCase);

    internal static string? ForQuest(string name)
    {
        var compact=QuestKey(name);
        if(!PersonalQuest(compact) || compact.Contains("문브릿지",StringComparison.Ordinal) ||
           compact.Contains("고통의미궁",StringComparison.Ordinal) || compact.Contains("리멘",StringComparison.Ordinal))return null;
        string? region=null;
        foreach(var (match,icon) in Regions)
        {
            if(!compact.Contains(match,StringComparison.Ordinal))continue;
            if(region!=null)return null;
            region=icon;
        }
        return region;
    }

    internal static bool IsQuestSymbol(string icon,string name)
    {
        foreach(var (match,code) in Regions)
            if(code==icon)
            {
                var family=code switch {
                    "KEIDOHOB"=>"프라임어센틱심볼",
                    "KEIDPHOA" or "KEIDPHOB"=>"그랜드어센틱심볼",
                    _ when code.StartsWith("KEIDJ",StringComparison.Ordinal)=>"아케인심볼",
                    _=>"어센틱심볼"
                };
                return name.Normalize().Replace(" ","",StringComparison.Ordinal)==family+":"+match;
            }
        return false;
    }
}

internal sealed partial class PetSession
{
    private readonly PetSpec replyOwner;
    internal bool StandIn {get;set;}
    private PartnerAsk lastAsk;
    private double lastAskedAt=double.NegativeInfinity;
    private int replyGeneration;
    private int? replyVersion;
    private string replyStatus="";
    private bool replyBound;

    private bool SameWalker=>!disposed && Walking && !BlockedByPresence &&
        Actor.Space.At(Lane)==Actor && replyOwner.Matches(Spec);

    private string? PendingProblem()
    {
        if(disposed || BlockedByPresence || StandIn || !replyOwner.Matches(Spec))
            return "직접 선택한 캐릭터의 숙제를 확인해 주세요.";
        return Homework.ReplyProblem(replyOwner.Character?.ScheduleOwner);
    }

    internal PartnerTopic? PendingTopic()=>PendingAnswer(out _);

    private PartnerTopic? PendingAnswer(out string status)
    {
        if(PendingProblem() is {} reason){status=reason;return null;}
        var rows=Homework.Rows;
        var stories=Rest.Stories;
        string? daily=null;
        foreach(var item in rows[1].Items)
        {
            if(item.Tone!="pending" || item.UnscopedCount || item.Detail.Length!=0)continue;
            var key=Checklist.QuestKey(item.Name);
            if(!Checklist.PersonalQuest(key))continue;
            if(Checklist.ForQuest(item.Name) is not {} icon)
            {
                if(key.StartsWith("문브릿지",StringComparison.Ordinal) ||
                   key.StartsWith("고통의미궁",StringComparison.Ordinal) || key.StartsWith("리멘",StringComparison.Ordinal))
                    daily??=item.Name;
                continue;
            }
            daily??=item.Name;
            foreach(var topic in stories.Topics)
                if(topic.Kind==TopicKind.Symbol && topic.Slot=="심볼" &&
                   Checklist.IsQuestSymbol(icon,topic.Name) && stories.Has(topic))
                {
                    status=$"오늘 남은 일일 퀘스트 · {item.Name}";
                    return topic;
                }
        }
        // No unrelated icon, no guessed count and no account-wide progress
        // attributed to one character. The menu can still report a known row.
        if(daily!=null)status=$"오늘 남은 일일 퀘스트 · {daily} · 해당 심볼 그림 없음";
        else if(Checklist.Present(rows[0]).FirstOrDefault(x=>x.Tone=="pending" && x.Difficulty!="미확인") is {} boss)
            status=$"이번 주 남은 보스 · {boss.Difficulty} {boss.Name}";
        else if(rows[2].Items.Any(x=>x is {Name:"개인",Tone:"pending",UnscopedCount:false}))
            status="이 캐릭터의 몬스터파크 횟수가 남았어요.";
        else if(rows.All(x=>x.Kind==ProgressKind.None))status="등록한 숙제가 없어요.";
        else if(Homework.AllDone)status="스케줄러에 등록된 항목을 모두 마쳤어요.";
        else if(rows.Any(x=>x.Kind==ProgressKind.Unknown))status="일부 숙제의 진행 상태를 확인할 수 없어요.";
        else status="숙제 보기에서 항목별 진행 상태와 적용 범위를 확인해 주세요.";
        return null;
    }

    // Validate again during display, including while the schedule panel is
    // closed and no timer is running. Use the same revision, never scan
    // the checklist, allocate a key or read a frame on every drawing tick.
    private bool ReplyStillValid()=>replyBound && SameWalker && Actor.DirectAvailable &&
        Rest.Stories.Generation==replyGeneration && (lastAsk!=PartnerAsk.Pending ||
            replyVersion==Homework.ReplyRevision && PendingProblem()==null);

    internal string ReplyStatus
    {
        get
        {
            if(!replyOwner.Matches(Spec) || disposed)return "";
            if(replyVersion!=null && PendingProblem() is {} reason)return reason;
            if(replyVersion!=null && replyVersion!=Homework.ReplyRevision ||
               replyBound && (Rest.Stories.Generation!=replyGeneration ||
                lastAsk==PartnerAsk.Wish && Rest.Stories.Pinned==null))
                return "기록이 바뀌었어요. 다시 물어봐 주세요.";
            return replyStatus;
        }
    }

    private void ForgetReplies()
    {
        lastAsk=default;
        replyBound=false;
        replyVersion=null;
        lastAskedAt=double.NegativeInfinity;
        replyStatus="";
        Actor.Thought.CancelReply();
    }

    internal bool Answer(PartnerAsk ask)
    {
        bool looking=Homework.Loading,passive=Actor.PassiveMenu;
        if(MenuOpen)CloseMenu(false);
        if(passive || Actor.ProtectedMoment)
        {
            ForgetReplies();
            replyStatus="잠에서 깨거나 놀이가 끝난 다음에 다시 물어봐 주세요.";
            return false;
        }
        var now=Actor.ReplyNow;
        if(lastAsk==ask && now-lastAskedAt is >=0 and <1.5 && replyBound && SameWalker &&
           Rest.Stories.Generation==replyGeneration && (ask!=PartnerAsk.Pending || ReplyStillValid()))
        {
            replyStatus="같은 요청은 잠시 뒤에 다시 해 주세요.";
            return false;
        }
        if(ask is <PartnerAsk.Pet or >PartnerAsk.Cheer || !SameWalker || !Actor.DirectAvailable)
        {
            ForgetReplies();
            replyStatus=Actor.Options.Lifestyle==Intensity.Off ?
                "생활 행동이 꺼져 있어요. 생활 행동을 켠 뒤에 다시 물어봐 주세요." :
                "산책 중인 캐릭터가 보이고 직접 조작할 수 있을 때 물어봐 주세요.";
            return false;
        }
        ForgetReplies();
        lastAsk=ask;
        lastAskedAt=now;
        replyGeneration=Rest.Stories.Generation;
        PartnerTopic? topic=null;
        ThoughtCue cue=default;
        switch(ask)
        {
            case PartnerAsk.Pet:
                replyStatus="쓰다듬기";
                if(Actor.PetHere())return replyBound=true;
                cue=new(ThoughtFeeling.Joy,0);
                break;
            case PartnerAsk.Recent:
                cue=Actor.DirectRecent(now,out replyStatus,out topic);
                if(cue==default && topic==null)return false;
                break;
            case PartnerAsk.Pending:
                if(looking)
                {
                    replyStatus=Homework.Loading ? "숙제를 확인하고 있어요." : "숙제 보기를 닫아 조회가 중단됐어요.";
                    return false;
                }
                topic=PendingAnswer(out replyStatus);
                replyVersion=Homework.ReplyRevision;
                if(topic==null)return false;
                break;
            case PartnerAsk.Wish:
                topic=Rest.Stories.Pinned;
                if(topic==null || !topic.CanPin || !Rest.Stories.Has(topic))
                {
                    replyStatus="이 캐릭터에게 직접 찜한 물건을 확인할 수 없어요.";
                    return false;
                }
                replyStatus=$"직접 찜한 물건 · {topic.Name}";
                break;
            case PartnerAsk.Cheer:
                replyStatus="응원만 전해요. 게임 내 구매나 선물은 진행하지 않아요.";
                cue=new(ThoughtFeeling.Cheer,0);
                break;
        }
        replyBound=Actor.Thought.OfferReply(topic,cue,now);
        if(!replyBound)replyStatus=ask is PartnerAsk.Pet or PartnerAsk.Cheer
            ? "이 자세에 맞는 표정을 확인할 수 없어요." : replyStatus+" · 표시할 그림 없음";
        else if(ask is PartnerAsk.Pet or PartnerAsk.Cheer)Actor.RememberInput(ask,cue);
        return replyBound;
    }
}

internal sealed partial class Walker
{
    private enum ReplySource { None, Own, Pet, Cheer, Play, Watch, Shared, Seen }
    private readonly record struct ReplyEvent(ReplySource Source,ThoughtCue Cue,double At,int Revision,
        int Generation=0,string? Subject=null);
    private ReplyEvent latest;
    private double glancedAt=double.NaN,visibleGlance=double.NaN;
    private int glanceLane=-1;
    private bool glanceSeated,directPat;
    internal double ReplyNow=>lastNow;
    internal bool PassiveMenu {get;set;}
    internal bool ProtectedMoment=>Dozing || RestSleeping || Life.Current==BreakPose.Nap ||
        space.RoundFor(this) is {Answer:FriendlyAnswer.Play};
    internal bool DirectAvailable=>DirectDrag.CanPress(this) && !PassingBehind && PartialCover==0 &&
        !InTransit && !PointerDown && !FinishingDrop && !AwaitingLanding && !Touching &&
        Reaction==null && space.RoundFor(this)==null && !DeviceEmoji.IsHand(FriendlyMark) &&
        !RestSleeping && !Dozing && Life.Current is not (BreakPose.Nap or BreakPose.Tap or BreakPose.Restore) &&
        !PlayingPointer && !Life.Burst && !LedgeEngaged &&
        !PointerJumping && (!InHome || GroupSeated) && Options.Lifestyle!=Intensity.Off;

    // Use a cached matching slot only. Reuse the normal tap's anchoring,
    // interruption and cleanup; never request a picture or start a jump.
    internal bool PetHere()
    {
        bool seated=SeatedResponse;
        Slot? Cached(Greeting kind)
        {
            var slot=seated ? frames.SeatedSlot(kind) : frames.Slots[(int)kind];
            return slot?.Error==null && GreetingFrames.GreetingImage(slot)!=null ? slot:null;
        }
        var slot=Cached(Greeting.Smile) ?? Cached(Greeting.Wink);
        if(slot==null && seated && frames.Expressions[1] is
            {Error:null,Fallback:false,Frame:{Walkable:true,Art:7,Expression:6}} lid)slot=lid;
        if(slot?.Frame is not {} image || image.Body!=image || image.Art!=(seated?7:0) ||
           image.Fingerprint==frames.Cached(image.Art)[0].Frame?.Fingerprint)return false;
        if(!seated)Life.End();
        frames.SelectCached(slot);
        directPat=true;
        tapSeated=seated;
        tapPicture=image;
        faceResolved=true;
        tapOnlyLooks=tapTurns=waitingForFace=false;
        lookRight=right;
        tappedAt=lastNow;
        tapDelay=0;
        tapFaceEnd=1.02;
        tapLength=1.21;
        RememberInput(PartnerAsk.Pet,image.Expression switch {
            1=>new(ThoughtFeeling.Wink,0), 2=>new(ThoughtFeeling.Joy,0),
            _=>new(ThoughtFeeling.None,7)
        });
        return true;
    }

    private void ForgetDirectMemory()
    {
        PassiveMenu=false;
        latest=default;
        glancedAt=visibleGlance=double.NaN;
        glanceLane=-1;
    }

    internal void RememberInput(PartnerAsk ask,ThoughtCue cue)=>
        latest=new(ask==PartnerAsk.Pet ? ReplySource.Pet:ReplySource.Cheer,cue,lastNow,space.Plan.Revision);

    internal bool CanRememberPose(Frame body,double now)=>
        now==lastNow && !Touching && !Occluded && !PassingBehind && PartialCover==0 && !Idle &&
        !PointerDown && !FinishingDrop && !space.Moving && !Dozing && !RestSleeping &&
        Life.Current!=BreakPose.Nap && body.Walkable && body==body.Body &&
        (glancedAt==now || space.RoundFor(this)==null && body.Expression==0 &&
            body.Art is >=2 and <=9 or >=11 and <=29 &&
            (latest.Revision!=space.Plan.Revision || latest.Source==ReplySource.None ||
             now-latest.At>=PoseMemoryDelay(body.Art)));

    // Walking and staying seated are the background of an exchange. A new
    // deliberate motion may supersede it; the same idle pose may not.
    private double PoseMemoryDelay(int art)
    {
        if(art is not (2 or 3 or 7))return art==latest.Cue.Motion ? .25:0;
        return latest.Source==ReplySource.Own || latest.Source==ReplySource.Shared &&
            latest.Generation!=frames.Rest.Stories.Generation ? 8:24;
    }

    internal void RememberPose(Frame body,double now)
    {
        if(glancedAt==now)
        {
            visibleGlance=now;
            glanceSeated=body==frames.Seat;
            if(space.At(glanceLane) is {} player && space.RoundFor(player) is {} round)
                ConfirmGlance(round,now);
            return;
        }
        foreach(var slot in frames.Cached(body.Art))
            if(slot.Frame==body && !slot.Fallback)
            {
                latest=new(ReplySource.Own,new(ThoughtFeeling.None,body.Art),now,space.Plan.Revision);
                return;
            }
    }

    // A look towards a wind-up is not evidence of seeing the actual game.
    // Layout and the two native hand confirmations can arrive in either order.
    internal void MarkGlance(FriendlyRound round,double now)
    {
        glancedAt=now;
        glanceLane=round.Inviter;
    }

    internal void ConfirmGlance(FriendlyRound round,double now)
    {
        if(glanceLane!=round.Inviter || round.Spectator!=this || glancedAt!=now || visibleGlance!=now ||
           !round.BothConfirmed(now) || !FreeToWatch)return;
        latest=new(ReplySource.Watch,glanceSeated ? new(ThoughtFeeling.None,7):default,now,space.Plan.Revision);
        glanceLane=-1;
    }

    internal void RememberPlay(double now)=>latest=new(ReplySource.Play,default,now,space.Plan.Revision);

    // The existing seated conversation has confirmed the actual display,
    // both sightlines and interest. The listener retains no foreign picture,
    // name or identifier and cannot turn a sighting into an owned item.
    partial void RememberSharedTopic(PartnerTopic topic,Walker peer,double now)
    {
        latest=new(ReplySource.Shared,default,now,space.Plan.Revision,frames.Rest.Stories.Generation,topic.Key);
        peer.latest=new(ReplySource.Seen,new(ThoughtFeeling.None,7),now,space.Plan.Revision);
    }

    internal ThoughtCue DirectRecent(double now,out string status,out PartnerTopic? topic)
    {
        topic=null;
        var memory=latest.Revision==space.Plan.Revision && now-latest.At is >=0 and <24 ? latest:default;
        if(memory.Source==ReplySource.Shared && memory.Generation==frames.Rest.Stories.Generation &&
           memory.Subject is {} key)topic=frames.Rest.Stories.Find(key);
        status=memory.Source switch {
            ReplySource.Pet=>"방금 쓰다듬어 줬어요.",
            ReplySource.Cheer=>"방금 응원을 받았어요.",
            ReplySource.Play=>"친구와 가위바위보를 했어요.",
            ReplySource.Watch=>"친구들의 가위바위보를 지켜봤어요.",
            ReplySource.Shared when topic!=null=>"친구에게 직접 보여 준 그림 · "+topic.Name,
            ReplySource.Seen=>"앉아서 친구가 보여 준 그림을 봤어요.",
            ReplySource.Own=>"최근에 직접 한 동작 · "+Motion.All[memory.Cue.Motion].Name,
            _=>"최근에 확인한 행동이 없어요."
        };
        return memory.Cue;
    }
}
