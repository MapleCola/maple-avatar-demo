using System.Diagnostics;
using System.Text.Json;
using static Avatar.Checks;

namespace Avatar;

// Offline only. Real sample feeds exercise rendering, and synthetic roster
// sessions exercise switching without contacting the game or the API.
internal static class SixRosterChecks
{
    private sealed class Surface : IWalkSurface
    {
        public bool Active { get; private set; }
        public event EventHandler? Closed;
        public void Show() => Active = true;
        public void Close() { Active = false; Closed?.Invoke(this,EventArgs.Empty); }
    }

    private sealed class Feed : IPetFeed
    {
        public int Disposals, Reads;
        public int DelayMs => 0;
        public Task<Frame> Read(Slot slot,CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            Reads++;
            return Task.FromResult(Sample.Make(slot));
        }
        public void Dispose() => Disposals++;
    }

    private sealed class Schedule : IScheduleSource
    {
        public int Disposals;
        public Task<ScheduleData> Read(CancellationToken token) =>
            Task.FromResult(SchedulerSource.Sample(false,false));
        public void Dispose() => Disposals++;
    }

    public static void Run()
    {
        var roster = Task.Run(CheckRequests).GetAwaiter().GetResult();
        var old = SynchronizationContext.Current;
        var queue = new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        string file = Path.Combine(Path.GetTempPath(),$"six-roster-{Guid.NewGuid():N}.json");
        try
        {
            CheckSamples(queue,file);
            CheckSelection(queue,roster);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(old);
            File.Delete(file);
        }
    }

    private static void Drain(UIQueue queue,PetGroup group)
    {
        var timeout = Stopwatch.StartNew();
        while (group.Pets.Any(p=>p.Loading))
        {
            if (timeout.Elapsed.TotalSeconds > 10) throw new TimeoutException("offline roster loading");
            queue.Pump();
            Thread.Yield();
        }
    }

    private static bool Walks(PetGroup group,int count) =>
        group.Space.Registered == count && group.Pets.Count(p=>p.Walking) == count &&
        group.Pets.Select(p=>p.Lane).Distinct().Count() == group.Pets.Count &&
        group.Pets.All(p=>group.Space.At(p.Lane) == (p.Walking ? p.Actor : null));

    private static bool Reject(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }

    private static void CheckSamples(UIQueue queue,string file)
    {
        var all = PetSpec.Samples(6);
        var windows = new List<Surface>();
        var settings = new Preferences(file);
        using var group = new PetGroup(windows:(_,_) => {
            var screen = new Surface();
            windows.Add(screen);
            return screen;
        },preferences:settings);
        Check(all.Select(p=>p.Name).Distinct().Count()==6 &&
            all.Select(settings.Identity).Distinct().Count()==6 &&
            Sample.Identity(0)=="demo/mint" && Sample.Identity(1)=="demo/violet" &&
            PetSpec.Samples(true).Select(settings.Identity).SequenceEqual(all.Take(2).Select(settings.Identity)) &&
            Reject(()=>PetSpec.Samples(0)) && Reject(()=>PetSpec.Samples(7)),
            "six unique samples preserve the original two identities and enforce the selection limit");
        for (int n=1;n<=6;n++)
        {
            group.Configure(PetSpec.Samples(n),false,true);
            Drain(queue,group);
            Check(Walks(group,n) && windows.Count==n,$"growing to {n} walkers retains existing surfaces");
            if (n==1)
            {
                group.SetSocial(Temper.Calm,Temper.Lively,Bond.Rival,115);
                Check(group.Current.Actor.Trait==Temper.Calm && group.Current.Actor.SpeedPercent==115 &&
                    Reject(()=>group.SetSocial(Temper.Steady,Temper.Lively,Bond.Friend,firstIndex:1,secondIndex:0)) &&
                    Reject(()=>group.SetSocial(Temper.Steady,Temper.Lively,Bond.Friend,secondIndex:0)) &&
                    group.Current.Actor.Trait==Temper.Calm,
                    "legacy solo editing applies one row and rejects invalid explicit indices");
            }
        }
        var initial = group.Pets.ToArray();
        Check(initial.SelectMany(p=>p.Library.ForWalk()).Select(f=>f.Fingerprint).Distinct().Count()==42,
            "all seven walking frames distinguish each of six sample palettes");
        for (int i=0;i<6;i++)
        {
            group.SetPet(i,(Temper)(i%3),75+i*10,50+i*20,
                new WalkOptions(i%2==0,Walking:(Intensity)i,Climbing:(Intensity)(5-i)));
            for (int j=0;j<i;j++)
                group.SetPair(i,j,(Bond)((i+j)%3),(NoticeRange)((i-j)%3));
        }
        bool Correct(PetGroup target)
        {
            for (int i=0;i<6;i++)
            {
                int index = target.Pets[i].Spec.SampleIndex;
                var actor = target.Pets[i].Actor;
                if (actor.Trait!=(Temper)(index%3) || actor.SpeedPercent!=75+index*10 ||
                    actor.SizePercent!=50+index*20 || actor.Options.HighJump!=(index%2==0) ||
                    actor.Options.Walking!=(Intensity)index || actor.Options.RailLevel!=(Intensity)(5-index)) return false;
                for (int j=0;j<i;j++)
                {
                    int other = target.Pets[j].Spec.SampleIndex;
                    var bond = (Bond)((index+other)%3);
                    var range = (NoticeRange)(Math.Abs(index-other)%3);
                    if (target.Relation(j,i)!=bond || target.Distance(i,j)!=range ||
                        target.Space.RelationFor(actor,target.Pets[j].Actor)!=bond ||
                        target.Space.RangeFor(actor,target.Pets[j].Actor)!=range) return false;
                }
            }
            return true;
        }
        Check(Correct(group) && Reject(()=>group.SetPair(5,5,Bond.Friend,NoticeRange.Close)) &&
            Reject(()=>group.SetPair(5,3,Bond.Friend,(NoticeRange)10)) &&
            Reject(()=>group.SetPet(5,Temper.Lively,75,0,WalkOptions.Default)) && Correct(group),
            "six separate walk settings and fifteen symmetric relationships reject invalid edits atomically");
        group.Focus(initial[5]);
        group.Configure(all.Reverse().ToArray(),false,true);
        Check(Correct(group) && group.Pets.SequenceEqual(initial.Reverse()) && group.Current==initial[5] &&
            Walks(group,6) && windows.Count==6, "reordered samples keep selected identity, lanes, pictures and pair settings");
        Check(Reject(()=>group.SetSocial(Temper.Calm,Temper.Lively,Bond.Rival,firstIndex:-1,secondIndex:3)) &&
            Reject(()=>group.SetSocial(Temper.Calm,Temper.Lively,Bond.Rival,firstIndex:4,secondIndex:6)) &&
            Reject(()=>group.SetSocial(Temper.Calm,Temper.Lively,Bond.Rival,firstIndex:2,secondIndex:2)) &&
            Reject(()=>group.SetSocial(Temper.Calm,Temper.Lively,Bond.Rival,120,0,firstIndex:5,secondIndex:3)) &&
            Reject(()=>group.SetSocial(Temper.Calm,Temper.Lively,(Bond)5,firstIndex:5,secondIndex:3)) &&
            Reject(()=>group.SetPet(6,Temper.Calm,120,75,WalkOptions.Default)) && Correct(group),
            "invalid second-row values, relationships and indices cannot partially change a batch");
        bool allPairs = true;
        for (int i=1;i<6;i++)
            for (int j=0;j<i;j++)
            {
                var a = group.Pets[i].Actor;
                var b = group.Pets[j].Actor;
                var original = (a.Trait,b.Trait,a.SpeedPercent,b.SpeedPercent,group.Relation(i,j),group.Distance(i,j));
                group.SetSocial(Temper.Lively,Temper.Steady,Bond.Rival,120,90,
                    range:NoticeRange.Wide,firstIndex:i,secondIndex:j);
                allPairs &= a.Trait==Temper.Lively && b.Trait==Temper.Steady && a.SpeedPercent==120 &&
                    b.SpeedPercent==90 && group.Relation(i,j)==Bond.Rival && group.Distance(j,i)==NoticeRange.Wide;
                group.SetSocial(original.Item1,original.Item2,original.Item5,original.Item3,original.Item4,
                    range:original.Item6,firstIndex:i,secondIndex:j);
                allPairs &= Correct(group);
            }
        Check(allPairs,"a batch edit targets only its two rows in each of fifteen reordered pairs");
        group.Configure([all[5],all[2]],false,false);
        Check(Walks(group,2) && group.Pets[0].Lane==5 && group.Pets[1].Lane==2 &&
            group.Space.Relationship==group.Relation(0,1) && group.Space.Range==group.Distance(1,0),
            "a sparse pair preserves its original lanes and legacy social settings");
        group.Configure([all[4],all[1],all[3],all[5],all[0],all[2]],false,true);
        Drain(queue,group);
        Check(Correct(group) && group.Pets[3]==initial[5] && group.Pets[5]==initial[2] &&
            Walks(group,6) && windows.Count==10, "vacancies are filled without occupying late-listed survivors' lanes");
        group.Dispose();
        Check(windows.All(w=>!w.Active) && initial.All(p=>p.Library.Loaded==0) && group.Space.Registered==0,
            "closing a sparse then refilled group clears every sample window and frame library");
        using var reopened = new PetGroup(preferences:new Preferences(file));
        reopened.Configure(all.Reverse().ToArray(),false,false);
        Check(reopened.Settings.Saved && Correct(reopened) && !File.ReadAllText(file).Contains("로봇"),
            "all six personal profiles and fifteen relationships reopen from opaque local identities");
    }

    private static void CheckSelection(UIQueue queue,Roster roster)
    {
        var feeds = new List<Feed>();
        var schedules = new List<Schedule>();
        bool refuse = false;
        using var group = new PetGroup(_ => {
            var f = new Feed(); feeds.Add(f); return f;
        }, (_,_)=>new Surface(),scheduleFactory:spec=>{
            if (refuse && spec.Character!.Id=="9") throw new InvalidOperationException("fixture");
            var s = new Schedule(); schedules.Add(s); return s;
        });
        PetSpec Pick(int i) => new(roster.Choose(roster.Members[i]));
        PetSpec[] originals = [Pick(0),Pick(2),Pick(3),Pick(4),Pick(5),Pick(6)];
        group.Configure(originals,false,true,roster);
        Drain(queue,group);
        var active = group.Pets.ToArray();
        var presence = group.Presence;
        group.Focus(active[4]);
        Check(Walks(group,6) && feeds.All(f=>f.Reads==7) && presence.Names.Length==10 &&
            active[3].Spec.Name==active[4].Spec.Name && active[3].ProfileId!=active[4].ProfileId,
            "same display names remain separate and background sessions load only walking poses");
        var duplicate = new PetSpec(new Selection("다른표기","other-fixture","새마을",roster.Members[0].Id));
        Check(Reject(()=>group.Configure([..originals,Pick(7)],false,true)) &&
            Reject(()=>group.Configure([..originals[..5],duplicate],false,true)) &&
            Reject(()=>group.Configure([],false,true)) && group.Pets.SequenceEqual(active) && Walks(group,6),
            "a seventh member, an empty walk or repeated identifier cannot disturb six active sessions");
        group.SetPair(5,0,Bond.Shy,NoticeRange.Close);
        group.SetPet(5,Temper.Steady,115,75,WalkOptions.Default);
        presence.SetManual(6);
        Drain(queue,group);
        var spare = group.Pets[5];
        Check(Walks(group,6) && spare.Spec.Matches(Pick(1)) && !active[5].Walking && group.Current==active[4] &&
            presence.Originals.SequenceEqual(originals) && group.Pets.Take(5).SequenceEqual(active.Take(5)),
            "the highest unselected character replaces only the sixth walker");
        group.SetPair(5,0,Bond.Rival,NoticeRange.Wide);
        group.SetPet(5,Temper.Calm,90,125,WalkOptions.Default);
        presence.SetManual(5);
        Drain(queue,group);
        Check(Walks(group,6) && group.Pets[4]==spare && spare.Lane==4 && group.Current==spare &&
            group.Pets[5]==active[5] && active[5].Actor.SpeedPercent==115 && spare.Actor.SpeedPercent==90 &&
            group.Relation(5,0)==Bond.Shy && group.Distance(5,0)==NoticeRange.Close &&
            group.Relation(4,0)==Bond.Rival && group.Distance(4,0)==NoticeRange.Wide &&
            feeds.Count==7 && feeds.All(f=>f.Reads==7),
            "switching manual exclusion moves the same cached substitute and restores the original profile");
        spare.SetWalk(false);
        presence.SetManual(-1);
        Check(Walks(group,5) && group.Pets.SequenceEqual(active) && !active[4].WantsWalk && feeds[6].Disposals==1,
            "stopping a substitute pauses just its original slot after manual release");
        active[4].SetWalk(true);
        presence.SetManual(5);
        Drain(queue,group);
        spare = group.Pets[4];
        int before = feeds.Sum(f=>f.Reads);
        group.Configure([Pick(5),Pick(1),Pick(6),Pick(0),Pick(2),Pick(3)],false,true,roster);
        Drain(queue,group);
        Check(Walks(group,6) && group.Pets[0]==active[4] && group.Pets[1]==spare && spare.Lane==4 &&
            active[4].Lane==3 && group.Current==spare && feeds.Sum(f=>f.Reads)==before && presence.ManualIndex==-1,
            "explicitly selecting both the original and its substitute reuses both cached sessions on distinct lanes");
        var shortList = new Roster("offline-fixture",roster.Members[..6]);
        group.Configure(Enumerable.Range(0,6).Select(Pick).ToArray(),false,true,shortList);
        Drain(queue,group);
        presence.SetManual(5);
        Check(Walks(group,5) && group.Pets[5].BlockedByPresence && group.Pets[5].WantsWalk &&
            group.Pets.Take(5).All(p=>p.Walking), "a full six-member roster without a spare hides only the selected pet");
        presence.Reset();
        Check(Walks(group,6) && !presence.Available && group.Pets.All(p=>!p.BlockedByPresence),
            "clearing a six-member account restores the blocked slot");
        var unchanged = group.Pets.ToArray();
        refuse = true;
        try { group.Configure([Pick(8),Pick(9)],false,true,roster); }
        catch (InvalidOperationException ex) when (ex.Message=="fixture") { }
        Check(group.Pets.SequenceEqual(unchanged) && Walks(group,6) &&
            feeds[^1].Disposals==1 && feeds[^2].Disposals==1 && schedules[^1].Disposals==1,
            "failed staging releases every new feed and leaves the running six unchanged");
        group.Configure(originals,false,true,roster);
        Drain(queue,group);
        presence.SetManual(6);
        Drain(queue,group);
        group.Dispose();
        Check(feeds.All(f=>f.Disposals==1) && schedules.All(s=>s.Disposals==1) &&
            group.Space.Registered==0 && !presence.Available,
            "closing the group releases active and parked feeds, homework sources and lanes exactly once");
    }

    private sealed class OfflineList : HttpMessageHandler
    {
        public readonly TaskCompletionSource Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Count;
        public readonly System.Collections.Concurrent.ConcurrentQueue<long> Starts=new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Starts.Enqueue(Stopwatch.GetTimestamp());
            Interlocked.Increment(ref Count);
            await Ready.Task.WaitAsync(token);
            var rows = new[] { 0,11,9,0,5,8,7,3,1,6,4,2,10 }.Select(i=>new {
                ocid=i.ToString(), character_name=i is 4 or 5 ? "같은이름" : $"모의{i}",
                character_level=290-i, world_name=i==5 ? "마을2" : "마을1"
            });
            var json = JsonSerializer.Serialize(new { account_list=new[]{ new{ character_list=rows }}});
            return new HttpResponseMessage { Content=new StringContent(json) };
        }
    }

    private static async Task<Roster> CheckRequests()
    {
        var http = new OfflineList();
        var pool = new Nexon.RequestPool();
        using var api = new Nexon(http,pool);
        using var canceled = new CancellationTokenSource();
        var jobs = Enumerable.Range(0,6).Select(i=>api.ListCharacters("offline-fixture",
            i==3 ? canceled.Token : default)).ToArray();
        canceled.Cancel();
        try { await jobs[3].WaitAsync(TimeSpan.FromSeconds(3)); }
        catch (OperationCanceledException) { }
        Check(http.Count==2 && jobs[3].IsCanceled,
            "six readers share two network slots and queued cancellation makes no request");
        var timer = Stopwatch.StartNew();
        http.Ready.SetResult();
        var results = await Task.WhenAll(jobs.Where((_,i)=>i!=3)).WaitAsync(TimeSpan.FromSeconds(5));
        Check(http.Count==5 && timer.ElapsedMilliseconds>=2*Nexon.RequestIntervalMs-20 &&
            results.All(r=>r.Members.Select(c=>c.Id).SequenceEqual(Enumerable.Range(0,10).Select(i=>i.ToString()))),
            "offline reads respect the existing pause and keep the ten highest distinct characters");
        // The sixth quick authenticated read can come from another
        // character in the same group. The two network slots alone aren't
        // a five-per-second limit. No actual network is used here.
        var fast = new OfflineList();
        fast.Ready.SetResult();
        var quota = new Nexon.RequestPool();
        using var one = new Nexon(fast,quota);
        using var two = new Nexon(fast,quota);
        var burst=Enumerable.Range(0,8).Select(i=>(i%2==0?one:two)
            .ListCharacters("offline-fixture",default)).ToArray();
        await Task.WhenAll(burst).WaitAsync(TimeSpan.FromSeconds(6));
        var starts=fast.Starts.Order().ToArray();
        Check(starts.Length==8 && Enumerable.Range(5,3).All(i=>
            Stopwatch.GetElapsedTime(starts[i-5],starts[i]).TotalMilliseconds>=1000),
            "authenticated calls across six walkers and menu refreshes respect the one second limit");
        await CheckArtworkQueue();
        return results[0];
    }

    private static async Task CheckArtworkQueue()
    {
        var pool=new Nexon.RequestPool();
        var releases=new List<Task>();
        for(int i=0;i<5;i++)
        {
            await pool.Enter(true,default);
            releases.Add(pool.ReleaseAfterInterval(true));
        }
        using var abort=new CancellationTokenSource();
        var sixth=pool.Enter(true,abort.Token);
        var seventh=pool.Enter(true,abort.Token);
        var art=pool.Enter(false,default);
        var first=await Task.WhenAny(art,sixth,seventh).WaitAsync(TimeSpan.FromSeconds(4));
        abort.Cancel();
        try { await Task.WhenAll(sixth,seventh); } catch(OperationCanceledException) { }
        Check(first==art && sixth.IsCanceled && seventh.IsCanceled,
            "waiting for the key budget leaves public artwork flowing and a queued read can be cancelled");
        releases.Add(pool.ReleaseAfterInterval(false));
        await Task.WhenAll(releases);
        var both=Task.WhenAll(pool.Enter(true,default),pool.Enter(true,default));
        await both.WaitAsync(TimeSpan.FromSeconds(2));
        Check(both.IsCompletedSuccessfully,"both network slots remain available after quota cancellation");
        await Task.WhenAll(pool.ReleaseAfterInterval(true),pool.ReleaseAfterInterval(true));
    }
}
