using System;
using System.Collections.Generic;
using System.Linq;

namespace Avatar;

// Topics describe evidence. A goal never becomes an equipped item or a drop
// merely because the same icon appears in another character's library.
internal enum TopicKind { Equipment, Goal, Skill, Pet, Symbol, Outfit }
internal sealed record PartnerTopic(string Name,TopicKind Kind,Frame Icon,string Slot="",
    int? Stars=null,int? Cuts=null,DateTimeOffset? Until=null,bool FinalAstra=false)
{
    public bool InUse => Kind!=TopicKind.Goal;
    public bool CanPin => Kind==TopicKind.Goal;
    public bool Live(DateTimeOffset at)=>Until is not {} end || at<end;
    public string Key => ((int)Kind).ToString()+"/"+Name;
}
internal readonly record struct PartnerProfile(string Job,int Level,bool Liberated,int? Dawn,
    DateTimeOffset AsOf,DateTimeOffset Expires)
{
    internal DateTimeOffset? DawnGoalUntil {get;init;}
    internal DateTimeOffset? DawnPairUntil {get;init;}
    internal bool Live(DateTimeOffset at)=>Level>0 && !string.IsNullOrWhiteSpace(Job) &&
        AsOf<=at && at<Expires && (at-AsOf)<TimeSpan.FromDays(30);
}
internal enum ItemMemory { None, Goal, Familiar, Keepsake, Wish }
internal readonly record struct Interest(ItemMemory Reason,double Base,double Added)
{
    internal double Weight=>Base+Added;
}

internal static class ItemDreamPolicy
{
    // KMS live 1.2.422 (2026-12-17). The decay is our editorial choice,
    // never a price estimate or an assertion about individual transfers.
    internal static readonly DateTimeOffset Winter=new(2026,12,17,0,0,0,TimeSpan.FromHours(9));
    internal static double WinterInterest(DateTimeOffset now)
    {
        double age=(now-Winter).TotalDays;
        return age is >=0 and <14 ? 1-age/14:0;
    }

    internal static bool Book(string name)=>name is "저주받은 적의 마도서" or "저주받은 청의 마도서"
        or "저주받은 황의 마도서" or "저주받은 녹의 마도서";

    // Reject contradictions in known equipment only. An unknown job is
    // not assigned a new emblem family, nor are spellbook colors job locks.
    internal static bool Compatible(string job,string name,string? equippedSlot=null)
    {
        if(equippedSlot is {} slot)
        {
            if((Book(name) || name=="핑크빛 성배") && slot!="포켓 아이템" ||
                name is "몽환의 벨트" or "골든 클로버 벨트" or "분노한 자쿰의 벨트" && slot!="벨트" ||
                name is "트와일라이트 마크" or "루즈 컨트롤 머신 마크" && slot!="얼굴장식" ||
                name=="여명의 가디언 엔젤 링" && slot is not ("반지" or "반지1" or "반지2" or "반지3" or "반지4") ||
                name=="불멸의 유산" && slot!="훈장" ||
                name.StartsWith("미트라의 분노 :",StringComparison.Ordinal) && slot!="엠블렘" ||
                (name=="루인 포스실드" || name.StartsWith("아스트라 ",StringComparison.Ordinal)) && slot!="보조무기")
                return false;
        }
        if(name.StartsWith("미트라의 분노 :",StringComparison.Ordinal))
            return job switch {
                "비숍" or "에반" or "레테"=>name=="미트라의 분노 : 마법사",
                "제로" or "렌"=>name=="미트라의 분노 : 전사",
                _=>true
            };
        return name switch {
            "아스트라 보조무기 상자" or "아스트라 보조무기 전용 주문서"=>false,
            "아스트라 아워글라스"=>job=="제로",
            "아스트라 아케인 실드 (비숍)"=>job=="비숍",
            "루인 포스실드" or "아스트라 루인 포스실드"=>job is "데몬어벤져" or "데몬슬레이어",
            _=>true
        };
    }

    internal static Interest Evaluate(PartnerProfile p,PartnerTopic t,bool pinned,DateTimeOffset now)
    {
        if(!p.Live(now)||!t.Live(now)||t.Kind is not (TopicKind.Equipment or TopicKind.Goal))return default;
        string n=t.Name;
        // Liberation and transcendence are milestones, never loot.
        if(n.StartsWith("제네시스 ",StringComparison.Ordinal) ||
            n.StartsWith("봉인된 제네시스 ",StringComparison.Ordinal) ||
            n.StartsWith("데스티니 ",StringComparison.Ordinal) ||
            n.StartsWith("도전자의 ",StringComparison.Ordinal))return default;
        bool use=t.Kind==TopicKind.Equipment;
        bool hourglass=n=="아스트라 아워글라스";
        bool shield=n=="루인 포스실드";
        if(!Compatible(p.Job,n))return default;
        // A count on a non-final Astra does not permit scissors. 255 is a
        // sentinel, not a positive count. No inactive presets are admitted.
        double recent=p.AsOf>=Winter ? WinterInterest(now):0;
        bool transferred=use && t.Cuts is >=1 and <=5;
        bool chalice=n=="핑크빛 성배";
        bool handover=Book(n)||n=="불멸의 유산"||shield||chalice&&p.Level<260||
            t.FinalAstra&&n.StartsWith("아스트라 ",StringComparison.Ordinal);
        double eventWeight=hourglass ? 1.15*recent:transferred && handover ? .72*recent:0;
        if(pinned && t.CanPin)return new(ItemMemory.Wish,1.25,eventWeight);
        if(!use)
        {
            // Unowned automatic subjects are a very small, verified set.
            if(n=="몽환의 벨트" && p.Level>=260 && p.Liberated && t.Slot=="벨트")
                return new(ItemMemory.Goal,.66,0);
            if(hourglass && p.Level>=260 && p.Liberated && t.Slot=="보조무기" && recent>0)
                return new(ItemMemory.Goal,0,eventWeight);
            return default;
        }
        if(n=="몽환의 벨트"||Book(n)||n=="불멸의 유산")
            return new(ItemMemory.Keepsake,.42,eventWeight);
        if(n=="여명의 가디언 엔젤 링" && p.Dawn>=2 && (p.DawnPairUntil==null || now<p.DawnPairUntil))
            return new(ItemMemory.Familiar,.26,0);
        if(n.StartsWith("미트라의 분노 :",StringComparison.Ordinal) || n.StartsWith("아스트라 ",StringComparison.Ordinal))
            return new(ItemMemory.Familiar,.24,eventWeight);
        if(eventWeight>0)return new(ItemMemory.Familiar,0,eventWeight);
        return default;
    }
}

// One small immutable catalog per pet, replaced on the UI thread, never
// queried over the network by a thought, reaction or animation frame.
internal sealed class PartnerStories(TimeProvider time)
{
    private PartnerTopic[] list=[];
    private PartnerTopic? wish;
    private PartnerProfile profile;
    internal DateTimeOffset Now=>time.GetUtcNow();
    internal PartnerProfile Profile=>profile;
    internal bool Present=>list.Length!=0;
    internal int Generation {get;private set;}
    internal IReadOnlyList<PartnerTopic> Topics=>profile.Live(Now)?list:Array.Empty<PartnerTopic>();
    internal PartnerTopic? Pinned=>wish!=null && Has(wish) ? wish:null;
    internal PartnerTopic? Find(string key)
    {
        var now=Now;
        if(profile.Live(now))
            foreach(var t in list)if(t.Key==key && t.Live(now))return t;
        return null;
    }
    internal bool Has(PartnerTopic topic)
    {
        var now=Now;
        if(!profile.Live(now)||!topic.Live(now))return false;
        foreach(var entry in list)if(ReferenceEquals(entry,topic))return true;
        return false;
    }
    internal bool Pin(string? key)
    {
        var target=key==null ? null:Find(key);
        if(key!=null && target is not {CanPin:true})return false;
        if(!ReferenceEquals(wish,target)){wish=target;Generation++;}
        return true;
    }
    internal void Clear()
    {
        list=[];wish=null;profile=default;Generation++;
    }
    internal void Replace(GreetingFrames faces,PartnerProfile owner,IEnumerable<PartnerTopic> topics)
    {
        var now=Now;
        var valid=new List<PartnerTopic>();
        var keys=new HashSet<string>(StringComparer.Ordinal);
        if(owner.Live(now))
        {
            foreach(var t in topics)
            {
                if(valid.Count>=48)break;
                if(!t.Live(now)||string.IsNullOrWhiteSpace(t.Name)||t.Name.Length>128||
                   t.Kind is TopicKind.Equipment or TopicKind.Goal &&
                       !ItemDreamPolicy.Compatible(owner.Job,t.Name,t.InUse ? t.Slot:null) ||
                   t.Icon is not {VerifiedBody:false,IsSample:false,Expression:0,Art:-1 or DreamLoot.MotionId}||
                   t.Icon.Body!=t.Icon||!keys.Add(t.Key))continue;
                valid.Add(t);
            }
        }
        // One character cannot wish for an object on the same current sheet.
        var worn=new HashSet<string>(valid.Where(t=>t.Kind==TopicKind.Equipment).Select(t=>t.Name),StringComparer.Ordinal);
        valid.RemoveAll(t=>t.CanPin && worn.Contains(t.Name));
        profile=owner;
        list=valid.ToArray();
        if(wish!=null)wish=Find(wish.Key);
        Generation++;
        DreamLoot.SetItems(faces,list.Where(t=>t.Kind is TopicKind.Goal or TopicKind.Equipment)
            .Select(t=>t.Icon).ToArray());
    }
    internal Interest Value(Frame icon,DateTimeOffset now)
    {
        if(!profile.Live(now))return default;
        // The shelf keeps one slot per picture. Separate decodes of that
        // picture may carry different permissions in this same album.
        bool local=false;
        Interest best=default;
        foreach(var t in list)
        {
            if(t.Kind is not (TopicKind.Equipment or TopicKind.Goal))continue;
            if(t.Icon==icon)local=true;
            else if(t.Icon.Fingerprint!=icon.Fingerprint)continue;
            var v=ItemDreamPolicy.Evaluate(profile,t,ReferenceEquals(wish,t),now);
            if(v.Weight>best.Weight)best=v;
        }
        return local ? best:default;
    }
}
