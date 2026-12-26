using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Avatar;

internal static partial class Checks
{
    // All inputs, including the credential and image, are synthetic. No default
    // HttpClient transport, native window, local profile or clock is involved.
    private static readonly Selection StoryOwner=new("모의캐릭터","fixture-only","가상세계","unit_A-19");
    private const string StoryArt="https://open.api.nexon.com/static/maplestory/";
    private const string StoryItem=StoryArt+"item/icon/",StorySkill=StoryArt+"skill/icon/";
    private static readonly DateTimeOffset StoryAt=new(2026,12,26,15,3,0,TimeSpan.Zero);

    private sealed class StoryWire : HttpMessageHandler
    {
        private const string Root="https://open.api.nexon.com/maplestory/v1/character/";
        internal static readonly string[] Required=["basic","item-equipment","set-effect","skill",
            "symbol-equipment","pet-equipment","hexamatrix","dojang","cashitem-equipment"];
        internal static readonly byte[] Square=Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAsAAAALCAYAAACprHcmAAAAFUlEQVR4nGP4z8Dwn1jMMKp4iCsGAByf8Q9BA145AAAAAElFTkSuQmCC");
        internal readonly Dictionary<string,string> Pages=[];
        internal readonly Dictionary<string,int> Status=[];
        internal readonly List<string> Calls=[];
        internal string? Damaged,Hold;
        internal bool Valid=true;
        internal CancellationToken HeldToken;
        internal readonly TaskCompletionSource<HttpResponseMessage> Delayed=
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        internal StoryWire()
        {
            foreach(var key in Required)Pages[key]="""{"date":null}""";
            Basic();
            Gear();
            Write("skill",new {character_skill_grade="6",character_skill=Array.Empty<object>()});
        }
        internal void Basic(int level=273,string name="모의캐릭터",string world="가상세계") =>
            Write("basic",new {character_name=name,world_name=world,character_class="히어로",
                character_level=level,character_class_level=level>=260 ? "6":"4",liberation_quest_clear="0"});
        internal void Write(string key,object data) =>
            Pages[key]="{\"date\":null,"+JsonSerializer.Serialize(data)[1..];
        internal static object Item(string name,string id,string slot="벨트",int stars=17,string? expire=null) =>
            new {item_equipment_slot=slot,item_name=name,item_icon=StoryItem+id,
                item_shape_name="외형",item_shape_icon=StoryItem+"Shape",date_expire=expire,
                starforce=stars.ToString(),starforce_scroll_flag="0",cuttable_count="3"};
        internal void Gear(int stars=17,int preset=1,string name="골든 클로버 벨트",string id="Belt") =>
            Write("item-equipment",new {preset_no=preset,item_equipment=new[]{Item(name,id,stars:stars)},
                item_equipment_preset_1=new[]{Item("몽환의 벨트","NotWorn",stars:25)}});

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            // Keep aliases only. Never echo data, request headers or the query in diagnostics.
            var url=request.RequestUri!.OriginalString;
            var page=Required.FirstOrDefault(p=>url==Root+p+"?ocid=unit_A-19"+
                (p=="skill"?"&character_skill_grade=6":""));
            bool auth=request.Headers.TryGetValues("x-nxopen-api-key",out var values);
            var alias=page??url.Split('/').Last();
            if(request.Method!=HttpMethod.Get || request.Content!=null ||
                request.Headers.Authorization!=null || request.Headers.Contains("Cookie") ||
                (page!=null ? !auth || !values!.SequenceEqual(["fixture-only"]) :
                    auth || url!=StoryItem+alias && url!=StorySkill+alias ||
                    alias.Length is <4 or >80 || alias.Any(c=>!char.IsAsciiLetterOrDigit(c) && c!='_' && c!='-')))
            {
                Valid=false;
                throw new InvalidOperationException("unexpected story route or credential");
            }
            Calls.Add(alias);
            if(alias==Hold)
            {
                HeldToken=token;
                return Delayed.Task;
            }
            var status=(HttpStatusCode)Status.GetValueOrDefault(alias,200);
            HttpContent body=page!=null ? new StringContent(Pages[page]) :
                new ByteArrayContent(alias==Damaged ? [0] : Square);
            return Task.FromResult(new HttpResponseMessage(status){Content=body});
        }
    }

    private static int storyTint;
    [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
    private static unsafe int ReadStoryIcon(byte* png,int size,byte* pixels)
    {
        // Different artificial pixels let the dream library distinguish all
        // icons. IconTile still checks the actual PNG envelope and all rows.
        if(size!=StoryWire.Square.Length || png[19]!=11 || png[23]!=11)return 0;
        byte tint=unchecked((byte)Interlocked.Increment(ref storyTint));
        for(int i=0;i<121;i++)
        {
            pixels[i*4]=tint;
            pixels[i*4+3]=255;
        }
        return 1;
    }

    private static void StoryFeedChecks()=>WithStoryQueue(ui=>
    {
        Task.Run(CheckStoryWire).GetAwaiter().GetResult();
        CheckStorySession(ui);
    });

    private static unsafe void WithStoryQueue(Action<UIQueue> test)
    {
        var previous=SynchronizationContext.Current;
        delegate* unmanaged[Cdecl]<int,double*,int,byte*,int,int> dispatch=&Mac.Dispatch;
        delegate* unmanaged[Cdecl]<byte*,int,byte*,int> read=&ReadStoryIcon;
        double target=1;
        if(dispatch(20,&target,1,(byte*)read,0)!=1)throw new Exception("missing icon callback");
        try
        {
            var ui=new UIQueue();
            SynchronizationContext.SetSynchronizationContext(ui);
            test(ui);
        }
        finally
        {
            dispatch(20,&target,1,null,0);
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static async Task CheckStoryWire()
    {
        static async Task<StoryBatch> Load(StoryWire http,Selection? owner=null,CancellationToken token=default)
        {
            using var api=new Nexon(http);
            return await api.CurrentStories(owner??StoryOwner,StoryAt,token);
        }
        static async Task<bool> Rejected(StoryWire http,Selection? owner=null)
        {
            try{await Load(http,owner);return false;}
            catch(LoadError e){return http.Valid && e.Kind==Problem.Invalid;}
        }

        var full=new StoryWire();
        var gear=new List<object>
        {
            StoryWire.Item("골든 클로버 벨트","Belt"),StoryWire.Item("무기","Weapon","무기"),
            StoryWire.Item("만료","Expired","모자",expire:"2026-12-27T00:03:00+09:00"),
            StoryWire.Item("기간 미상","Ambiguous","장갑",expire:"2027-01-01T00:00:00"),
            StoryWire.Item("예비","Unused","예비 특수 반지"),StoryWire.Item("잘못된 경로","Invalid?x=1","신발"),
            StoryWire.Item("공통 그림","Weapon","하의")
        };
        gear.AddRange(Enumerable.Range(1,30).Select(i=>StoryWire.Item("장비"+i,"Extra"+i,"기타"+i)));
        full.Write("item-equipment",new {preset_no=1,item_equipment=gear,
            item_equipment_preset_1=new[]{StoryWire.Item("몽환의 벨트","Preset")}});
        full.Write("set-effect",new {set_effect=new[]{new {set_name="여명의 보스 세트",total_set_count=2}}});
        full.Write("pet-equipment",new {pet_activate_flag="2",pet_1_icon=StoryItem+"Local",pet_1_date_expire=(string?)null,
            world_share_pet_1_icon=StoryItem+"Other",world_share_pet_1_date_expire=(string?)null,
            world_link_pet_1_name="별명제외",world_link_pet_1_icon=StoryItem+"Linked",
            world_link_pet_1_date_expire="2026-12-27T00:04:00+09:00",
            world_link_pet_2_icon=StoryItem+"Late",world_link_pet_2_date_expire="2026-12-27T00:03:00+09:00"});
        full.Write("skill",new {character_skill_grade="6",character_skill=new[]{0,1,4,3,2}.Select(n=>
            new {skill_name="스킬"+n,skill_level=n,skill_icon=StorySkill+"Skill"+n})});
        full.Write("symbol-equipment",new {symbol=new[]{0,1}.Select(n=>
            new {symbol_name="심볼"+n,symbol_level=n,symbol_icon=StoryItem+"Symbol"+n})});
        full.Write("cashitem-equipment",new {cash_item_equipment_base=new[]{new {cash_item_icon=StoryItem+"Cosmetic"}}});
        var batch=await Load(full);
        var publicCalls=full.Calls.Skip(9).ToArray();
        Check(full.Valid && full.Calls.Take(9).Order().SequenceEqual(StoryWire.Required.Order()) &&
            batch.Pages.Count==9 && batch.Pages.ContainsKey("skill-6") && !batch.Pages.ContainsKey("skill") &&
            batch.Profile is {Job:"히어로",Level:273,Dawn:2,Liberated:false} &&
            batch.Profile.AsOf==StoryAt && batch.Profile.Expires==StoryAt.AddDays(30),
            "story feed uses the nine current routes, exact grade query and private headers only on sheets");
        Check(full.Calls.Count==33 && publicCalls.Distinct().Count()==24 && batch.Missing==0 &&
            batch.Topics.Length==24 && batch.Topics.All(t=>t.Icon is {Walkable:false,VerifiedBody:false,IsSample:false}),
            "story feed caps distinct public icon requests at 24 including local goals");
        Check(batch.Topics.Any(t=>t is {Name:"골든 클로버 벨트",Kind:TopicKind.Equipment,Stars:17,Cuts:3}) &&
            batch.Topics.Any(t=>t is {Name:"몽환의 벨트",Kind:TopicKind.Goal}) &&
            batch.Topics.Single(t=>t.Kind==TopicKind.Pet) is {Name:"장착 펫 1",Until:var end} &&
            end==StoryAt.AddMinutes(1) && publicCalls.Contains("Linked") &&
            batch.Topics.Where(t=>t.Kind==TopicKind.Skill).Select(t=>t.Name).Order().SequenceEqual(["스킬2","스킬3","스킬4"]) &&
            batch.Topics.Single(t=>t.Kind==TopicKind.Symbol).Name=="심볼1" &&
            !publicCalls.Intersect(["Expired","Ambiguous","Unused","Late","Local","Other","Preset",
                "Cosmetic","Skill0","Skill1","Shape","Symbol0"]).Any(),
            "story sources keep active gear, anonymous active pets, strongest learned skills and equipped symbols");
        var partial=new StoryWire{Damaged="BadArt"};
        partial.Status["skill"]=400;
        partial.Status["dojang"]=404;
        partial.Status["Gone"]=404;
        partial.Write("item-equipment",new {preset_no=1,item_equipment=new[]{StoryWire.Item("실착","GoodArt"),
            StoryWire.Item("그림 누락","Gone","장갑"),StoryWire.Item("그림 오류","BadArt","모자")}});
        var few=await Load(partial);
        Check(partial.Valid && few.Missing==4 && few.Pages.Count==7 && few.Topics is [{Name:"실착"}] &&
            partial.Calls.Count==12,"story feed skips unavailable optional pages and damaged art without retry");
        var missing=new StoryWire();
        missing.Status["Belt"]=404;
        Check(await Rejected(missing) && missing.Calls.Contains("Belt"),
            "story feed cannot install just a goal after losing its only equipped picture");
        var foreign=new StoryWire();
        foreign.Basic(name:"다른캐릭터");
        var wrongWorld=new StoryWire();
        wrongWorld.Write("symbol-equipment",new {world_name="다른세계"});
        var changed=new StoryWire();
        changed.Write("skill",new {character_class="에반"});
        var historical=new StoryWire();
        historical.Pages["pet-equipment"]="""{"date":"2026-12-22"}""";
        var malformed=new StoryWire();
        malformed.Pages["dojang"]="{";
        var absent=new StoryWire();
        absent.Status["item-equipment"]=400;
        var onlyPreset=new StoryWire();
        onlyPreset.Write("item-equipment",new {item_equipment_preset_1=new[]{StoryWire.Item("장비","Hidden")}});
        foreach(var wire in new[]{foreign,wrongWorld,changed,historical,malformed,absent,onlyPreset})
            if(!await Rejected(wire) || wire.Calls.Except(StoryWire.Required).Any())
                throw new Exception("story sheet rejected too late");
        Check(foreign.Calls.Count==1 && absent.Calls.Count==2,
            "story feed rejects changed owners, jobs, dates, malformed data and missing current gear before art");
        var bad=new StoryWire();
        var badId=new StoryWire();
        Check(await Rejected(bad,new Selection("안씀","bad key","가상세계","unit_A-19")) &&
            await Rejected(badId,new Selection("안씀","fixture-only","가상세계","bad?id")) &&
            bad.Calls.Count==0 && badId.Calls.Count==0,"story feed validates credentials and identifiers before sending");
        var stopped=new StoryWire();
        using var cancellation=new CancellationTokenSource();
        cancellation.Cancel();
        try{await Load(stopped,token:cancellation.Token);throw new Exception("accepted cancelled story load");}
        catch(OperationCanceledException){Check(stopped.Calls.Count==0,"a cancelled story batch starts no requests");}
    }

    private sealed class StoryPosts(UIQueue ui) : SynchronizationContext
    {
        internal int Pending;
        public override void Post(SendOrPostCallback callback,object? state)
        {
            ui.Post(callback,state);
            Interlocked.Increment(ref Pending);
        }
    }

    private static void DrainStory(UIQueue ui,Func<bool> finished)
    {
        var watch=Stopwatch.StartNew();
        while(!finished())
        {
            if(watch.Elapsed.TotalSeconds>5)throw new TimeoutException("offline story continuation");
            ui.Pump();
            Thread.Yield();
        }
    }

    private static void CheckStorySession(UIQueue ui)
    {
        var wire=new StoryWire();
        var clock=new StoryClock(StoryAt);
        using var group=new PetGroup(spec=>spec.Character is {} c ? new CharacterFeed(c,new Nexon(wire)) :
            new SampleFeed(0),(_,_)=>new HomeSurface(),new Preferences(),_=>new ScheduleStub(),clock);
        var sample=PetSpec.Samples(1)[0];
        group.Configure([new(StoryOwner),sample],false,false);
        var p=group.Current;
        var peer=group.Pets[1];
        var album=p.Rest.Stories;
        Check(p.StoryCanRefresh && !p.StoryBusy && !peer.StoryCanRefresh && !peer.RefreshStories() &&
            !peer.StoryBusy && peer.StoryStatus.Contains("샘플") && !peer.Rest.Stories.Present && wire.Calls.Count==0,
            "story feed is opt-in and sample sessions cannot read sheets");

        // Supply the whole idle pose kit locally so that even the normal walking
        // session needs no character transport or real window.
        foreach(var slot in p.Library.WalkSlots)p.Library.Store(slot,Sample.Make(slot,0));
        foreach(var slot in p.Greetings.Slots.Concat(p.Rest.Expressions).Append(p.Rest.Seat).Distinct())
            slot.Frame=Sample.Make(slot,0);
        p.SetWalk(true);
        var area=new DesktopArea(new System.Windows.Rect(0,0,1600,840),1);
        var path=WalkTrack.Place(area,new System.Windows.Rect(120,108,68,92),0,out _);
        p.Actor.Advance(Corridor.For(area,path,false),path,default,false,.04,0,false);
        var body=p.Portrait!;
        Frame Render()=>p.Actor.Thought.Show(p.Actor,body,.1,false);
        Check(p.Walking && !p.Loading && p.OpenMenu(false) && wire.Calls.Count==0,
            "walking and opening a local action menu do not refresh the selected character");
        p.CloseMenu(false);
        int changes=0;
        bool busySeen=false;
        p.Changed+=s=>{changes++;busySeen|=s.StoryBusy;};

        void Refresh()
        {
            int before=wire.Calls.Count;
            if(!p.RefreshStories())throw new Exception("refused explicit story refresh");
            DrainStory(ui,()=>!p.StoryBusy);
            if(!wire.Valid || wire.Calls.Count-before is <1 or >33)
                throw new Exception("story refresh request boundary");
        }
        void Next(){clock.At=clock.At.AddMinutes(1);Refresh();}
        Refresh();
        Check(changes>0 && p.StoryCanRefresh && album.Topics.Count==2 &&
            album.Profile.AsOf==StoryAt && KoreanCalendar.Local(album.Profile.AsOf).ToString("MM.dd HH:mm",System.Globalization.CultureInfo.InvariantCulture)=="12.27 00:03" && p.StoryStatus.Contains("그림 2개") && !p.StoryStatus.Contains('→') && Render()==body,
            "first refresh installs current KST data without claiming growth");
        var wish=album.Topics.Single(t=>t.CanPin);
        var belt=album.Topics.Single(t=>t.InUse);
        int reads=wire.Calls.Count;
        Check(!album.Pin(belt.Key) && album.Pin(wish.Key) && album.Pinned==wish &&
            DreamLoot.Pick(p.Greetings,new Random(2),null)?[0].Frame==wish.Icon &&
            !peer.Rest.Stories.Pin(wish.Key) && wire.Calls.Count==reads,
            "a real goal enters only the selected character's dream shelf without another request");

        wire.Gear(18);
        Next();
        var upgraded=album.Topics.Single(t=>t.InUse);
        var thought=Render();
        Check(!album.Has(belt) && !album.Has(wish) && album.Pinned?.Key==wish.Key &&
            upgraded.Stars==18 && p.StoryStatus.Contains("골든 클로버 벨트 17성 → 18성") &&
            thought is {Speech:false,DreamArt:-1} && thought.TopicPicture==upgraded.Icon && thought.Body==body,
            "the worn star change crosses the story feed into one quiet thought with the new picture");
        Next();
        Check(!p.StoryStatus.Contains('→') && Render()==body,
            "an identical refresh retires the old picture and cannot replay growth");
        wire.Gear(22,2);
        Next();
        Check(!p.StoryStatus.Contains('→') && album.Topics.Single(t=>t.InUse).Stars==22,
            "switching presets updates the actual picture without a false upgrade");
        wire.Write("dojang",new {dojang_best_floor=60,dojang_best_time=500});
        Next();
        wire.Write("dojang",new {dojang_best_floor=61,dojang_best_time=600});
        Next();
        Check(p.StoryStatus.Contains("무릉도장 최고 기록 60층 → 61층"),
            "dojo data reaches the same character's growth history");

        var saved=album.Pinned;
        int generation=album.Generation;
        foreach(var (page,status,note) in new[]{("basic",401,"권한"),("skill",403,"권한"),
            ("cashitem-equipment",500,"연결"),("Belt",408,"연결"),("item-equipment",404,"유지")})
        {
            wire.Status[page]=status;
            Next();
            wire.Status.Clear();
            if(album.Generation!=generation || album.Pinned!=saved || !p.StoryStatus.Contains(note) ||
               !p.StoryStatus.Contains("유지") || p.StoryStatus.Contains(StoryOwner.Key) ||
               p.StoryStatus.Contains(StoryOwner.Id) || !p.StoryCanRefresh)
                throw new Exception("failed story refresh changed the saved catalog or exposed account details");
        }
        Check(album.Has(saved!),"auth, required page and connection failures retain the exact last good catalog");
        wire.Status["skill"]=429;
        Next();
        reads=wire.Calls.Count;
        clock.At=clock.At.AddSeconds(59);
        Check(!p.RefreshStories() && !p.StoryCanRefresh && wire.Calls.Count==reads &&
            p.StoryStatus.Contains("한도") && album.Generation==generation,
            "a rate limit on an optional page blocks retries for the selected session");
        clock.At=clock.At.AddSeconds(1);
        wire.Status.Clear();
        Check(p.StoryCanRefresh && wire.Calls.Count==reads,"the one-minute retry boundary does not auto-fetch");

        // Hold the first public picture. Cancel, finish a fresh call, then release
        // the old non-cooperative response and pump its own posted continuation.
        var old=new StoryPosts(ui);
        wire.Hold="Belt";
        busySeen=false;
        SynchronizationContext.SetSynchronizationContext(old);
        try
        {
            Check(p.RefreshStories() && busySeen && p.StoryBusy && !p.StoryCanRefresh &&
                !p.RefreshStories() && wire.HeldToken.CanBeCanceled,
                "one explicit in-flight read disables duplicate refreshes");
        }
        finally{SynchronizationContext.SetSynchronizationContext(ui);}
        p.CancelStories();
        Check(wire.HeldToken.IsCancellationRequested && !p.StoryBusy && p.StoryCanRefresh &&
            p.StoryStatus.Contains("취소") && album.Generation==generation && album.Pinned==saved,
            "cancelling an icon read keeps the prior pin and immediately releases a retry");
        wire.Hold=null;
        wire.Gear(22,2,"몽환의 벨트","Owned");
        Next();
        var noteAfter=p.StoryStatus;
        generation=album.Generation;
        reads=wire.Calls.Count;
        int after=changes;
        wire.Delayed.SetResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests));
        DrainStory(ui,()=>Volatile.Read(ref old.Pending)>0);
        ui.Pump();
        Check(p.StoryCanRefresh && noteAfter==p.StoryStatus && changes==after && album.Generation==generation &&
            wire.Calls.Count==reads && album.Pinned==null && album.Topics.Single() is {Name:"몽환의 벨트",InUse:true},
            "a late cancelled limit cannot undo a later acquisition, resurrect a pin or block a fresh update");

        var acquired=album.Topics.Single();
        clock.At=album.Profile.Expires.AddTicks(-1);
        Check(album.Has(acquired) && DreamLoot.Available(p.Greetings),"the current story remains usable up to expiry");
        clock.At=clock.At.AddTicks(1);
        Check(!album.Has(acquired) && !DreamLoot.Available(p.Greetings) && album.Topics.Count==0 &&
            p.StoryStatus.Contains("기한") && !p.Actor.Thought.OfferReply(acquired,default,.2) && wire.Calls.Count==reads,
            "the 30-day boundary blocks lookup, dream selection and replies even before a timer tick");
        wire.Basic(275);
        Refresh();
        Check(album.Profile.Level==275 && !p.StoryStatus.Contains('→') && !album.Has(acquired),
            "an expired baseline cannot produce growth after a fresh manual refresh");
        group.Configure([sample],false,false);
        Check(!p.StoryCanRefresh && !p.RefreshStories() && !album.Present && p.Rest.DreamIcons.Length==0 &&
            group.Current==peer && !peer.Rest.Stories.Present && !peer.RefreshStories() && wire.Valid,
            "removing an owner releases their story shelf and cannot transfer it to a remaining sample");
    }

    private static PetSession StorySession(StoryWire wire,StoryClock clock)=>
        new(new PetSpec(StoryOwner),0,new CharacterFeed(StoryOwner,new Nexon(wire)),
            (_,_)=>new HomeSurface(),new MeetingSpace(),new Preferences(),new ScheduleStub(),clock);

    private static void StoryFeedExpiryChecks()=>WithStoryQueue(ui=>
    {
        var wire=new StoryWire();
        var clock=new StoryClock(StoryAt);
        using var p=StorySession(wire,clock);
        void Refresh()
        {
            if(!p.RefreshStories())throw new Exception("unexpected refusal to refresh");
            DrainStory(ui,()=>!p.StoryBusy);
        }
        Refresh();
        var album=p.Rest.Stories;
        var worn=album.Topics.Single(t=>t.InUse);
        var wish=album.Topics.Single(t=>t.CanPin);
        if(!album.Pin(wish.Key))throw new Exception("missing initial wish");
        int before=album.Generation;

        // Fetch began with a valid belt. It expires while the real session is
        // waiting for its first picture, before any part of the batch commits.
        clock.At=clock.At.AddMinutes(1);
        wire.Basic(274);
        wire.Write("item-equipment",new {preset_no=1,item_equipment=new[]{
            StoryWire.Item("골든 클로버 벨트","Belt",expire:clock.At.AddSeconds(1).ToString("O"))}});
        wire.Hold="Belt";
        if(!p.RefreshStories() || !p.StoryBusy || !wire.HeldToken.CanBeCanceled)
            throw new Exception("could not suspend the picture response");
        clock.At=clock.At.AddSeconds(2);
        wire.Delayed.SetResult(new HttpResponseMessage(HttpStatusCode.OK){
            Content=new ByteArrayContent(StoryWire.Square)});
        DrainStory(ui,()=>!p.StoryBusy);
        bool kept=album.Generation==before && album.Has(worn) && album.Pinned==wish &&
            album.Profile.Level==273 && !p.StoryStatus.Contains('→');
        clock.At=clock.At.AddMinutes(1);
        wire.Hold=null;
        wire.Gear();
        wire.Basic(275);
        Refresh();
        Check(kept && wire.Valid && p.StoryStatus.Contains("273 → 275"),
            "expiry during art transfer retains the last valid catalog, pin and original growth baseline");
    });

    private static void StoryFeedSourceChecks()=>WithStoryQueue(ui=>
    {
        bool Safe(Action<StoryWire> edit,Func<StoryWire,PartnerStories,bool> safe)
        {
            var wire=new StoryWire();
            edit(wire);
            using var p=StorySession(wire,new StoryClock(StoryAt));
            if(!p.RefreshStories())throw new Exception("refused source fixture");
            DrainStory(ui,()=>!p.StoryBusy);
            return wire.Valid && wire.Calls.Count>0 && safe(wire,p.Rest.Stories);
        }
        bool grade=Safe(w=>w.Write("skill",new {character_skill_grade="5",character_skill=new[]{
            new {skill_name="모의 기술",skill_level=3,skill_icon=StorySkill+"Grade5"}}}),
            (w,a)=>!w.Calls.Contains("Grade5") && !a.Topics.Any(t=>t.Kind==TopicKind.Skill));
        bool day=Safe(w=>w.Pages["basic"]=w.Pages["basic"].Replace("{\"date\":null,",
            "{\"date\":\"2024-01-01\",\"date\":null,"),
            (w,a)=>!a.Present && !w.Calls.Except(StoryWire.Required).Any());
        bool slot=Safe(w=>w.Write("item-equipment",new {preset_no=1,item_equipment=new[]{
            StoryWire.Item("가상 벨트 가","BeltOne"),StoryWire.Item("가상 벨트 나","BeltTwo")}}),
            (w,a)=>!a.Topics.Any(t=>t.Kind==TopicKind.Equipment && t.Slot=="벨트"));
        Check(grade && day && slot,
            $"story feed rejects conflicting evidence before use, grade={grade} date={day} slot={slot}");
    });

    private static void StoryFeedDreamChecks()
    {
        static Frame Tile(byte tint)
        {
            var pixels=new byte[360000];
            for(int y=144;y<156;y++)for(int x=144;x<156;x++)
            {
                int at=(y*300+x)*4;
                pixels[at]=tint;
                pixels[at+3]=255;
            }
            return Frame.FromIcon(pixels);
        }
        static PartnerProfile Owner(DateTimeOffset at)=>new("히어로",273,false,null,at,at.AddHours(1));
        static PartnerTopic Goal(byte tint,DateTimeOffset end)=>
            new("몽환의 벨트",TopicKind.Goal,Tile(tint),"벨트",Until:end);

        var stale=new List<string>();
        foreach(string change in new[]{"replace","unpin","topic-expiry","profile-expiry"})
        {
            var clock=new StoryClock(StoryAt);
            var rest=new RestFrames(new Library(),clock);
            var faces=new GreetingFrames(rest);
            var album=rest.Stories;
            var owner=Owner(StoryAt);
            var goal=Goal(32,StoryAt.AddMinutes(change=="topic-expiry" ? 1:120));
            album.Replace(faces,owner,[goal]);
            if(!album.Pin(goal.Key))throw new Exception("missing pin for a dream");
            var life=new LocalLife(new Random(365));
            var selected=life.PickDream(faces,DayMode.Rest,default) ?? throw new Exception("missing goal clip");
            var clip=new DreamBubble();
            var body=rest.Expressions[1].Frame=Sample.Make(rest.Expressions[1]);
            clip.Begin(body,selected);
            var first=clip.Picture(.1);
            if(first?.DreamPicture!=goal.Icon || first.Body!=body || clip.Picture(.1)!=first)
                throw new Exception("the valid goal never reached the cached dream");
            switch(change)
            {
                case "replace":album.Replace(faces,owner,[Goal(96,StoryAt.AddHours(2))]);break;
                case "unpin":album.Pin(null);break;
                case "topic-expiry":clock.At=goal.Until!.Value;break;
                case "profile-expiry":clock.At=owner.Expires;break;
            }
            bool retired=clip.Picture(.1)==null && clip.Picture(.2)==null;
            var next=DreamLoot.Pick(faces,new Random(1),null);
            bool correctNext=change=="replace" ?
                album.Pinned is {} current && current.Icon!=goal.Icon && next?[0].Frame==current.Icon : next==null;
            if(!retired || !correctNext)stale.Add(change);
            clip.End();
        }

        // Rest also renders a separate reservation through Thought and the
        // final SpriteLayout. The next tick must keep the same sleeping body.
        var room=new GroupRestChecks.Room(1);
        room.Shelter();
        room.Plan.SetHome(1,false);
        room.Plan.Automatic=true;
        room.Plan.Choose(DayMode.Rest,null,room.Now);
        room.For(9);
        var sleeper=room.Pets[0];
        var source=new GreetingFrames(room.Frames[0]);
        var stories=source.Rest.Stories;
        var at=stories.Now;
        var wish=Goal(42,at.AddHours(2));
        stories.Replace(source,Owner(at),[wish]);
        if(!sleeper.RestSleeping || !stories.Pin(wish.Key))throw new Exception("missing sleeping goal owner");
        var ordinary=room.WithThought(0,0);
        var shown=room.WithThought(0,.9);
        if(shown.Image.DreamPicture!=wish.Icon)throw new Exception("missing reserved dream in rest layout");
        stories.Pin(null);
        var cleared=room.WithThought(0,.925);
        if(cleared.Image.DreamArt>=0 || cleared.Image.Body!=ordinary.Image.Body || cleared.Ink!=ordinary.Ink ||
            sleeper.Thought.PlannedDream(room.Now+.925)>=0)stale.Add("rest-layout");
        Check(stale.Count==0,
            "a reserved dream withdraws on the very next frame when its source is retired, stale="+string.Join(",",stale));
    }
}
