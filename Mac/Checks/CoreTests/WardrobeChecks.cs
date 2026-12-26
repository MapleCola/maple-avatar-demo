using System.Diagnostics;
using System.Net;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    private sealed class WardrobeHandler(Func<HttpRequestMessage,CancellationToken,Task<HttpResponseMessage>> reply)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
            =>reply(request,token);
    }

    // Exercise the real HTTP, signature, dimension and frame paths with a
    // tiny synthetic packet and a decoder stand-in. No desktop or API calls.
    [UnmanagedCallersOnly(CallConvs=[typeof(CallConvCdecl)])]
    private static unsafe int WardrobePixels(byte* input,int length,byte* pixels)
    {
        if(length!=37 || input[33]==0)return 0;
        int half=input[33], top=input[34];
        if(half>140)return 0;
        for(int y=top;y<200;y++)
        for(int x=150-half;x<150+half;x++)
        {
            int i=4*(300*y+x);
            pixels[i]=input[35];pixels[i+1]=input[36];pixels[i+3]=255;
        }
        return 1;
    }

    private const string WardrobeBase="https://open.api.nexon.com/static/maplestory/character/look/";
    private static HttpResponseMessage LookJson(string text)=>new(HttpStatusCode.OK){Content=new StringContent(text)};
    private static unsafe void CheckWardrobe()
    {
        var previous=SynchronizationContext.Current;
        delegate* unmanaged[Cdecl]<int,double*,int,byte*,int,int> dispatch=&Mac.Dispatch;
        delegate* unmanaged[Cdecl]<byte*,int,byte*,int> test=&WardrobePixels;
        try
        {
            SynchronizationContext.SetSynchronizationContext(null);
            if(dispatch(20,null,0,(byte*)test,0)!=1)throw new Exception("decoder setup");
            CheckOutfitSource();
            var queue=new UIQueue();
            SynchronizationContext.SetSynchronizationContext(queue);
            CheckOutfitSession(queue);
        }
        finally
        {
            dispatch(20,null,0,null,0);
            SynchronizationContext.SetSynchronizationContext(previous);
        }
    }

    private static void CheckOutfitSource()
    {
        var clock=new Clock{Now=new(2026,12,27,1,59,59,TimeSpan.FromHours(9))};
        var yesterday=new DateOnly(2026,12,26);
        var chosen=new DateOnly(2025,6,29);
        var owner=new Selection("test","fake","world","one");
        int calls=0;
        string response="";
        string Normal(string date,string? image=null)=>
            JsonSerializer.Serialize(new{date,character_name="test",world_name="world",character_image=image??WardrobeBase+"offline"});
        using var api=new Nexon(new WardrobeHandler((request,_)=>{
            calls++;
            return Task.FromResult(LookJson(response));
        }));
        CharacterLook? Read(string reply,DateOnly? day=null)
        {
            response=reply;
            try{return api.ReadLook(owner,day,clock,default).GetAwaiter().GetResult();}
            catch(LoadError){return null;}
        }
        Check(Read("",yesterday)==null && Read("",yesterday.AddDays(1))==null &&
            Read("",new(2023,12,20))==null && calls==0 && CharacterLook.Last(clock.Now)==new DateOnly(2026,12,25),
            "wardrobe rejects inaccessible dates before HTTP, including 01:59:59 KST");
        clock.Now=clock.Now.AddSeconds(1);
        Check(Read(Normal("2026-12-26"),yesterday)!=null && Read(Normal("2023-12-21"),new(2023,12,21))!=null &&
            Read(Normal("2024-02-29"),new(2024,2,29))!=null && calls==3,
            "wardrobe accepts the first day, leap day and 02:00 KST rollover");
        Check(Read(Normal("2025-06-29T00:00+09:00"),chosen)!=null &&
            Read(Normal("2025-06-28T15:00:00Z"),chosen)!=null &&
            Read(Normal("2025-06-28T15:00:00.100Z"),chosen)!=null,
            "wardrobe compares the response's Korean calendar day, including explicit foreign offsets");
        string normal=Normal("2025-06-29");
        string Append(string field)=>normal[..^1]+","+field+"}";
        string noDate=normal.Replace("\"date\":\"2025-06-29\",","");
        string nullDate=normal.Replace("\"2025-06-29\"","null");
        string duplicate="""{"character_name":"other","character_name":"test","world_name":"world","character_image":"https://open.api.nexon.com/static/maplestory/character/look/offline"}""";
        Check(Read(duplicate)==null,"wardrobe rejects ambiguous basic identity before loading any picture");
        Check(Read(noDate)!=null && Read(nullDate)!=null && Read(Normal("2026-12-27"))!=null &&
            Read(normal)==null && Read(Normal("2026-12-28"))==null,
            "latest accepts no date, null or today and never relabels an older day");
        foreach(var wrong in new[]{noDate,nullDate,Normal("2025-06-28"),Normal("2025-06-29T00:00"),
            Normal("2025-02-29"),Normal("2025-06-28T14:59:59Z"),Normal("2025/06/29"),Normal(""),
            normal.Replace("\"2025-06-29\"","42"),Append("\"date\":\"2025-06-29\""),Append("\"world_name\":\"world\""),
            Append("\"character_name\":\"test\""),Append("\"character_image\":null"),Append("\"ocid\":\"two\""),
            normal.Replace("\"world\"","\"other\""),normal.Replace("\"test\"","null"),"[]","{}","bad"})
            if(Read(wrong,chosen)!=null)throw new Exception("invalid date or identity admitted");
        Check(true,"dated outfits reject absent, malformed, ambiguous, wrong-day and wrong-owner records");
        foreach(var wrong in new[]{"http://open.api.nexon.com/static/maplestory/character/look/no",
            "https://other.invalid/static/maplestory/character/look/no",WardrobeBase+"two/parts",
            WardrobeBase+"a#frag",WardrobeBase+"a%2Fb",WardrobeBase+"a?wmotion=W05",
            WardrobeBase+"a?wmotion=W02&wmotion=W02",WardrobeBase+"a?wmotion=W01%26x"})
            if(Read(Normal("2025-06-29",wrong),chosen)!=null)throw new Exception("untrusted image route admitted");
        var verified=Read(Normal("2025-06-29",WardrobeBase+"a?ignore=1&action=A02&wmotion=W04"),chosen)!;
        Check(verified!=null && verified.Address(new(Motion.All[0],2,"E06.2"))==WardrobeBase+"a?action=A00.2&emotion=E06.2&wmotion=W04",
            "wardrobe retains exactly one valid weapon option, discarding other incoming options");
        int before=calls;
        foreach(var invalid in new Slot[]{new(Motion.All[0],3),new(Motion.All[0],-1),new(Motion.All[0],0,"E06.3"),
            new(Motion.All[0],0,"E00&x=y"),new(Motion.All[0],0,"E25")})
        {
            try{api.LoadLook(verified,invalid,default).GetAwaiter().GetResult();throw new Exception("bad slot admitted");}
            catch(LoadError){}
        }
        Check(before==calls,"wardrobe rejects out-of-range frames and injected options before sending requests");
    }

    private sealed class OutfitServer(string name):HttpMessageHandler
    {
        internal int Basics,Images;
        internal bool Valid=true;
        internal string? LastDate;
        internal byte Color=1;
        internal bool SamePictures,Broken,Unreadable;
        internal string? WrongDay;
        internal int Status=200;
        internal string? Weapon;
        internal string Route="fixture";
        internal bool WaitBasic;
        internal int WaitImage;
        internal CancellationToken PendingToken;
        internal TaskCompletionSource<HttpResponseMessage>? Gate;
        internal HttpResponseMessage? Pending;
        internal void FinishLate()
        {
            Gate!.SetResult(Pending!);
            Gate=null;Pending=null;
        }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            var uri=request.RequestUri!;
            Valid&=uri.Host=="open.api.nexon.com" && uri.Scheme=="https" && request.Method==HttpMethod.Get;
            bool basic=uri.AbsolutePath=="/maplestory/v1/character/basic";
            var keyed=request.Headers.Contains("x-nxopen-api-key");
            HttpResponseMessage response;
            if(basic)
            {
                Basics++;
                var query=uri.Query.Split('&');
                Valid&=keyed && request.Headers.GetValues("x-nxopen-api-key").Single()=="offline-key" &&
                    query.Length is 1 or 2 && query[0]=="?ocid="+name &&
                    (query.Length==1 || query[1].StartsWith("date=",StringComparison.Ordinal));
                LastDate=query.Length==1 ? null:query[1][5..];
                response=Status==200 ? LookJson(JsonSerializer.Serialize(new{
                    character_name=name,world_name="world",character_level=4,character_class="old",
                    character_image=WardrobeBase+Route+name+(Weapon==null?"":"?wmotion="+Weapon),
                    date=WrongDay??LastDate
                })) : new HttpResponseMessage((HttpStatusCode)Status){Content=new StringContent("sensitive-server-text")};
            }
            else
            {
                Images++;
                Valid&=!keyed && uri.AbsoluteUri.StartsWith(WardrobeBase+Route+name+"?action=",StringComparison.Ordinal) &&
                    uri.Query.Contains("&emotion=E") && (Weapon==null || uri.Query.EndsWith("&wmotion="+Weapon,StringComparison.Ordinal));
                string action=uri.Query.Split('&')[0];
                int slot=int.Parse(action.AsSpan(9,2))*5+int.Parse(action.AsSpan(12,1));
                if(!uri.Query.Contains("&emotion=E00",StringComparison.Ordinal))slot+=128;
                byte[] packet=[137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82,0,0,1,44,0,0,1,44,
                    8,6,0,0,0,0,0,0,0, (byte)(Unreadable?0:Color==1?20:43), (byte)(Color==1?125:91), Color, (byte)(SamePictures?1:slot)];
                if(Broken)packet[0]=0;
                response=new HttpResponseMessage(HttpStatusCode.OK){Content=new ByteArrayContent(packet)};
            }
            if(basic && WaitBasic || !basic && WaitImage==Images)
            {
                WaitBasic=false;WaitImage=0;
                PendingToken=token;
                Pending=response;
                Gate=new(TaskCreationOptions.RunContinuationsAsynchronously);
                return Gate.Task; // Intentionally ignores cancellation.
            }
            return Task.FromResult(response);
        }
    }

    private static void CheckOutfitSession(UIQueue queue)
    {
        var clock=new Clock{Now=new(2026,12,27,3,0,0,TimeSpan.FromHours(9))};
        var specs=Enumerable.Range(0,6).Select(i=>new PetSpec(new Selection("fixture"+i,"offline-key","world","fixture"+i,"current",280+i))).ToArray();
        var servers=new Dictionary<string,OutfitServer>();
        var homework=new Dictionary<string,ScheduleStub>();
        var surfaces=new WalkWindow[6];
        var originals=new Frame[6][];
        var scene=new Scene(new World());
        int opened=0;
        using var group=new PetGroup(
            feeds:s=>s.Character==null ? new SampleFeed(false):new CharacterFeed(s.Character,new Nexon(servers[s.Name]=new OutfitServer(s.Name))),
            windows:(frames,i)=>{opened++;originals[i]=frames;return surfaces[i]=new WalkWindow(frames,i,scene);},
            preferences:new Preferences(null),scheduleFactory:s=>homework[s.Name]=new ScheduleStub(),
            time:clock,automatic:true);
        group.Configure(specs,false,true);
        var pet=group.Current;
        var server=servers[pet.Spec.Name];
        void Until(Func<bool> ready)
        {
            var watch=Stopwatch.StartNew();
            while(!ready())
            {
                if(watch.Elapsed.TotalSeconds>8)throw new TimeoutException("wardrobe queue");
                queue.Pump();
                Thread.Yield();
            }
        }
        void Drain()=>Until(()=>group.Pets.All(s=>!s.Loading && !s.Wardrobe.Busy && !s.Homework.Loading));
        Drain();
        var sessions=group.Pets.ToArray();
        foreach(var s in surfaces)s.Tick(1,new double[24]);
        pet.Detail(true);
        Drain();
        var snapshot=sessions.Select(s=>(s.Actor.X,s.Wardrobe,s.Portrait,servers[s.Spec.Name].Basics,servers[s.Spec.Name].Images)).ToArray();
        var rows=pet.Homework.Rows;
        var source=homework[pet.Spec.Name];
        Check(opened==6 && sessions.All(s=>s.Walking && s.Wardrobe.Available && s.Wardrobe.FetchedAt==clock.Now) &&
            source.Calls==1 && servers.Values.All(s=>s.Valid && s.Basics==1 && s.LastDate==null),
            "six mock characters use isolated live feeds and a current-day homework source");
        var profile=new PartnerProfile("current",280,true,2,clock.Now,clock.Now.AddDays(30));
        static Frame Icon(byte tint)
        {
            byte[] pixels=new byte[360000];
            pixels[0]=tint;pixels[3]=255;
            return new Frame(new BitmapSource(pixels),true);
        }
        var item=new PartnerTopic("item",TopicKind.Equipment,Icon(1));
        var wish=new PartnerTopic("wish",TopicKind.Goal,Icon(2));
        var album=pet.Rest.Stories;
        album.Replace(pet.Greetings,profile,[item,wish]);
        album.Pin(wish.Key);
        var icons=pet.Rest.DreamIcons;
        int generation=album.Generation;
        var today=pet.Wardrobe;
        var before=pet.Library.ForWalk();
        var oldSeat=pet.Rest.Seat.Frame;
        var oldFace=pet.Greetings.Slots[0].Frame;
        int count=server.Images;
        var date=new DateOnly(2025,6,29);
        var another=new DateOnly(2024,2,29);
        var actor=pet.Actor;
        actor.SizePercent=120;
        actor.SpeedPercent=115;
        int lane=pet.Lane;
        var walk=surfaces[lane];
        bool onlyTarget=true;
        int busy=0,completed=0;
        group.Changed+=changed=>{
            onlyTarget&=changed==pet;
            if(changed.Wardrobe.Busy)busy++;
            if(changed.Wardrobe.Revision>0)completed++;
        };
        Check(!pet.ChangeOutfit(today.LastDate.AddDays(1)) && server.Basics==1 && !pet.Wardrobe.Busy,
            "out-of-range user input requires no request and cannot change an active walk");
        server.Color=2;server.Weapon="W04";
        server.WaitImage=count+7;
        clock.Now=clock.Now.AddMinutes(1);
        Check(pet.ChangeOutfit(date) && !pet.ChangeOutfit(date) && pet.Wardrobe.Busy &&
            pet.Wardrobe.RequestedDate==date && pet.Wardrobe.Date==null,"the selected date is pending, separate from the applied date");
        Until(()=>server.Gate!=null);
        Check(server.Basics==2 && server.LastDate=="2025-06-29" && server.Images==count+7 && pet.Library.ForWalk().SequenceEqual(before) &&
            originals[lane].SequenceEqual(before) && pet.Rest.Seat.Frame==oldSeat && pet.Wardrobe.FetchedAt==today.FetchedAt,
            "one authenticated request and seven keyless images, including a held final image, preserve the current outfit");
        server.FinishLate();
        Drain();
        Check(pet.Wardrobe.Date==date && pet.Wardrobe.FetchedAt==clock.Now && pet.Wardrobe.Revision==1 &&
            pet.Wardrobe.RequestedDate==null && pet.Wardrobe.VisibleChange && pet.Walking && busy>=1 && completed>=1 && onlyTarget,
            "one completed outfit publishes busy and ready signals for just that session");
        Check(pet==group.Current && group.Pets.SequenceEqual(sessions) && pet.Actor==actor && pet.Lane==lane && pet.Actor.X==snapshot[0].X &&
            actor.SizePercent==120 && actor.SpeedPercent==115 && opened==6 && WalkWindow.Get(lane)==walk &&
            !before.Intersect(originals[lane]).Any() && originals[lane].SequenceEqual(pet.Library.ForWalk()) &&
            !ReferenceEquals(oldFace,pet.Greetings.Slots[0].Frame) && !ReferenceEquals(oldSeat,pet.Rest.Seat.Frame),
            "a verified swap updates the same walking surface without moving, resizing or restarting its actor");
        Check(pet.Spec==specs[0] && pet.Spec.Character is {Level:280,Job:"current"} && album.Profile==profile &&
            album.Has(item) && album.Pinned==wish && album.Generation==generation && pet.Rest.DreamIcons==icons &&
            pet.Homework.HasRemaining && ReferenceEquals(rows,pet.Homework.Rows) && source.Calls==1,
            "past appearance never rewrites current growth, equipment, pinned goals, dream icons or homework");
        Check(sessions.Skip(1).Select(s=>(s.Actor.X,s.Wardrobe,s.Portrait,servers[s.Spec.Name].Basics,servers[s.Spec.Name].Images))
            .SequenceEqual(snapshot.Skip(1)) && homework.Values.Sum(s=>s.Calls)==1,
            "the five bystanders keep their position, pixels and request counts");
        double[] packet=new double[24];
        walk.Tick(1.01,packet);
        Check(packet[0]>0 && packet[7]>=86*packet[3] && pet.Portrait?.Bounds.Width==86 &&
            actor.Ready && actor.SizePercent==120 && WalkWindow.Get(lane)==walk,
            "the next simulated Mac surface frame fits the new, wider walking art in the same window");

        server.Weapon=null;
        server.Color=3;
        var changed=pet.Portrait;
        clock.Now=clock.Now.AddSeconds(10);
        Check(pet.RefreshOutfit(),"refresh accepted for a walking historical look");
        Drain();
        Check(server.LastDate=="2025-06-29" && pet.Wardrobe.Date==date && pet.Wardrobe.Revision==2 &&
            pet.Portrait?.Fingerprint!=changed?.Fingerprint && source.Calls==1 && server.Valid,
            "refresh keeps the requested day, revalidates reused image routes, and never attaches credentials to artwork");
        var active=pet.Portrait;
        var fetched=pet.Wardrobe.FetchedAt;
        bool Preserved()=>pet.Portrait==active && pet.Wardrobe.Date==date && pet.Wardrobe.FetchedAt==fetched &&
            pet.Wardrobe.Revision==2 && pet.Walking && !pet.Wardrobe.Busy && pet.Wardrobe.Status.Contains("유지") &&
            !pet.Wardrobe.Status.Contains("sensitive") && !pet.Wardrobe.Status.Contains("offline-key");
        server.WrongDay="2024-03-01";
        int imageStart=server.Images;
        pet.ChangeOutfit(another);Drain();
        Check(Preserved() && server.Images==imageStart,"a date mismatch leaves the outfit untouched without requesting any images");
        server.WrongDay=null;
        foreach(int status in new[]{400,403,503,429})
        {
            server.Status=status;
            pet.ChangeOutfit(null);Drain();
            Check(Preserved() && server.Images==imageStart,"an HTTP "+status+" error hides server text and keeps the previous date and pictures");
        }
        server.Status=200;
        int requests=server.Basics;
        Check(!pet.ChangeOutfit(another) && server.Basics==requests,"a rate-limited refresh does not automatically retry");
        clock.Now=clock.Now.AddMinutes(1);
        server.SamePictures=true;pet.ChangeOutfit(another);Drain();
        Check(Preserved(),"duplicate walking pictures reject the whole candidate");
        server.SamePictures=false;server.Broken=true;pet.ChangeOutfit(another);Drain();
        Check(Preserved(),"a bad image signature cannot replace the current walk");
        server.Broken=false;server.Unreadable=true;pet.ChangeOutfit(another);Drain();
        Check(Preserved(),"an undecodable image cannot replace the current walk");
        server.Unreadable=false;
        server.WaitBasic=true;
        pet.ChangeOutfit(another);
        Until(()=>server.Gate!=null);
        var cancelled=pet.OutfitCompletion;
        pet.CancelOutfit();
        Check(server.PendingToken.IsCancellationRequested && !pet.Wardrobe.Busy && pet.Wardrobe.Date==date && pet.Portrait==active,
            "manual cancellation immediately releases the request and preserves the applied day");
        server.FinishLate();
        Until(()=>cancelled.IsCompleted);
        Check(cancelled.IsCompletedSuccessfully && pet.Portrait==active && pet.Wardrobe.Revision==2,
            "a cancelled basic response was fully drained and its pictures were discarded");
        server.WaitImage=server.Images+4;
        pet.ChangeOutfit(another);
        Until(()=>server.Gate!=null);
        var superseded=pet.OutfitCompletion;
        server.Color=4;
        pet.ChangeOutfit(null);Drain();
        Check(server.PendingToken.IsCancellationRequested && pet.Wardrobe.Date==null && pet.Wardrobe.Revision==3 &&
            server.LastDate==null && server.Valid && source.Calls==1,"return to latest omits the date and supersedes an unfinished candidate");
        server.FinishLate();
        Until(()=>superseded.IsCompleted);
        Check(superseded.IsCompletedSuccessfully && pet.Wardrobe.Revision==3 && pet.Wardrobe.VisibleChange,
            "a late fourth image cannot overwrite the latest revision or its change signal");
        server.Route="alias";
        int prior=server.Images;
        var latest=pet.Portrait;
        pet.RefreshOutfit();Drain();
        Check(pet.Wardrobe.Revision==4 && !pet.Wardrobe.VisibleChange && server.Images>=prior+7 &&
            latest?.Fingerprint==pet.Portrait?.Fingerprint && server.Valid,
            "a different image address with identical pixels cannot prompt a friend reaction");
        var restored=pet.Portrait;
        clock.Now=clock.Now.AddDays(30).AddTicks(-1);
        Check(!pet.CheckOutfitExpiry() && pet.Walking && pet.Portrait==restored && pet.Wardrobe.Revision==4,
            "a late superseded candidate cannot overwrite the new frame before the retention boundary");
        clock.Now=clock.Now.AddTicks(1);
        int atExpiry=server.Basics;
        Check(pet.CheckOutfitExpiry() && pet.Wardrobe.Expired && pet.Portrait==null && !pet.Walking &&
            pet.Library.Loaded==0 && pet.Library.Failed==0 && pet.Library.Bounds.IsEmpty && server.Basics==atExpiry &&
            pet.WantsWalk && pet.Greetings.Slots.All(s=>s.Pending),"30 days after retrieval, stale pixels are retired without a background fetch");
        pet.RefreshOutfit();Drain();
        Check(!pet.Wardrobe.Expired && pet.Walking && pet.Wardrobe.FetchedAt==clock.Now && server.Basics==atExpiry+1,
            "an explicit refresh restarts only the expired walk");
        server.WaitBasic=true;
        pet.ChangeOutfit(date);
        Until(()=>server.Gate!=null);
        var reselected=pet.OutfitCompletion;
        group.Configure(specs,false,false);
        Check(server.PendingToken.IsCancellationRequested && !pet.Wardrobe.Busy && group.Current==pet,
            "reconfirming the roster cancels a pending historical candidate even for the same character");
        server.FinishLate();
        Until(()=>reselected.IsCompleted);
        server.WaitBasic=true;
        pet.ChangeOutfit(date);
        Until(()=>server.Gate!=null);
        var replacement=new PetSpec(new Selection("replacement","another-fake","world","replacement","new",1));
        var removed=pet.OutfitCompletion;
        group.Configure([replacement],false,false);
        server.FinishLate();
        Until(()=>removed.IsCompleted);
        Check(server.PendingToken.IsCancellationRequested && !pet.Wardrobe.Available && pet.Wardrobe.FetchedAt==null &&
            pet.Portrait==null && !pet.Walking && !pet.RefreshOutfit() && group.Current!=pet && group.Current.Portrait==null &&
            group.Current.Wardrobe.Date==null && !group.Current.Rest.Stories.Present && homework["replacement"].Calls==0,
            "a detached session cannot pass old artwork, private homework or a request to its replacement");
        group.Configure(PetSpec.Samples(false),false,false);
        Check(!group.Current.Wardrobe.Available && !group.Current.ChangeOutfit(date),
            "a sample pet never fabricates a historical wardrobe");
    }
}
