using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Avatar;
internal sealed class UIQueue : SynchronizationContext
{
    readonly ConcurrentQueue<(SendOrPostCallback Callback,object? Arg)> jobs=new();
    public override void Post(SendOrPostCallback d,object? state)=>jobs.Enqueue((d,state));
    public void Pump() {
        for(int n=0;n<32 && jobs.TryDequeue(out var job);n++) job.Callback(job.Arg);
        DispatcherTimer.Run();
    }
}
public static class Mac
{
    static readonly UIQueue ui=new();
    static PetGroup group=null!;
    static long revision;
    static int error;
    static readonly BitmapSource?[] image=new BitmapSource?[4];
    // This process-local ticket is the only identity used by the popover.
    // Never send an account identifier, profile hash or credential to Swift.
    static readonly ConditionalWeakTable<PetSession,Number> tickets=new();
    static int Ticket(PetSession s)=>tickets.GetValue(s,static _=>new(++serial)).Value;
    static PetSession? Match(int lane,int ticket) =>
        group.Pets.FirstOrDefault(s=>s.Lane==lane && Ticket(s)==ticket);
    static bool details;
    static void SyncDetails() {
        foreach(var pet in group.Pets) pet.Detail(details && pet==group.Current);
        image[3]=null;
    }
    static int[] Portrait() {
        if(!details || group.Current.Portrait is not { } pic) { image[3]=null; return []; }
        var box=pic.Bounds;
        return [Hold(3,pic,pic.Image),box.X,box.Y,box.Width,box.Height];
    }
    sealed record Number(int Value);
    static readonly ConditionalWeakTable<Frame,Number> numbers=new();
    static int serial;
    static IntPtr decoder;
    internal static unsafe BitmapSource Decode(byte[] source) {
        var pixels=new byte[360000];
        fixed(byte* src=source,dst=pixels){
            if(decoder==0 || ((delegate* unmanaged[Cdecl]<byte*,int,byte*,int>)decoder)(src,source.Length,dst)!=1)
                throw new LoadError("캐릭터 그림을 읽지 못했습니다.");
        }
        return new BitmapSource(pixels);
    }
    internal static int Hold(int lane,Frame f,BitmapSource bitmap){
        image[lane]=bitmap;
        return numbers.GetValue(f,static _=>new(++serial)).Value;
    }
    static readonly PetUpdate.StartupNotice updateNotice = new();
    static PetUpdate? update;
    static Roster? roster;
    static CancellationTokenSource? listing;
    static string message="";
    static void ResetRoster(){
        listing?.Cancel();listing=null;roster=null;message="";
        group.Presence.Reset();
        revision++;
    }
    static async Task Connect(string key) {
        ResetRoster();
        using var owner=new CancellationTokenSource();
        listing=owner;
        try {
            using var api=new Nexon();
            var result=await api.ListCharacters(key,owner.Token);
            if(owner==listing)roster=result;
        }catch(Exception e) {
            if(owner==listing)message=e is LoadError l ? l.Message:"목록을 가져오지 못했습니다.";
        }finally{if(owner==listing){listing=null;revision++;}}
    }
    static bool viewing;
    static double previous;
    static void Configure(PetSpec[] specs){
        group.Configure(specs,viewing,true,roster);
        BindSessions();
    }
    static void BindSessions(){
        SyncDetails();
        foreach(var pet in group.Pets){
            pet.Homework.Changed-=Notify;
            pet.Homework.Changed+=Notify;
        }
        revision++;
    }
    static void Notify()=>revision++;
    static void BindGroup(){
        group.Changed+=_=>Notify();
        group.Presence.Changed+=Notify;
        // A restored cached pet must not accept an old menu's commands.
        // Keep the other pet's ticket valid if its overlay never closed.
        IReadOnlyList<PetSession>? before=null;
        group.Presence.Replacing+=()=>before=group.Pets;
        group.Presence.Replaced+=()=>{
            foreach(var pet in before!)
                if(pet.BlockedByPresence || !group.Pets.Contains(pet))tickets.Remove(pet);
            before=null;
            BindSessions();
        };
    }
#if PET_QA
    static bool isolated;
#endif
    static void Tick(Span<double> d){
        // The optional tail carries last frame's native cover decisions in,
        // and ink, usable route bounds and support IDs out. Shorter callers
        // retain the same positions, with each extension gated by length.
        double first=d.Length>=88 ? d[86] : 0,second=d.Length>=88 ? d[87] : 0;
        var now=d[0];d.Clear();ui.Pump();
        for(int i=0;i<2;i++){
            if(WalkWindow.Get(i) is {} win){
                double signal=i==0 ? first : second;
                nint cover=signal<0 && -signal<=uint.MaxValue && signal==Math.Truncate(signal) ? (nint)(-signal) : 0;
                win.Tick(now,d[(i*24)..],signal==1 || cover!=0,cover);
                d[62+i]=win.InkTop;
                if(d.Length>=86 && d[24*i]>0)win.WriteCover(d);
                if(d.Length>=74 && d[24*i]>0)win.Inspect(d[(64+i*5)..]);
                if(d.Length>=76)d[74+i]=win.WalkFps;
#if PET_QA
                // Gesture also covers ordinary life actions. Tag only a visible
                // home response so an unrelated gesture cannot count as another win.
                if(d.Length>=78 && d[24*i]>0 && d[24*i+19]>0)d[76+i]=win.HomeCue;
#endif
            }
            else image[i]=null;
        }
        var cur=group.Current;
        var p=cur.Player;
        if(viewing){
            p.Advance(previous==0?0:Math.Clamp(now-previous,0,.12),cur.Actor.Tempo.Scale);
            cur.Library.Display(p.Current);
            var f=cur.Library.Groups[p.Current][p.Showing].Frame;
            if(f!=null){
                d[48]=Hold(2,f,f.Image);
                var b=f.Bounds;
                d[58]=b.X; d[59]=b.Y;d[60]=b.Width;d[61]=b.Height;
            }
            d[49]=p.Current;d[50]=p.Showing;d[51]=p.Playing?1:0;
        }else image[2]=null;
        previous=now;
        d[52]=revision;d[53]=group.Space.Count;d[54]=group.Space.Encounters;d[55]=group.Space.Rolls;
        var pets=group.Pets;
        bool loading=listing!=null;
        for(int i=0;i<pets.Count && !loading;i++)loading=pets[i].Loading;
        d[56]=loading?1:0;
        d[57]=error;
    }
    internal static string RosterLabel(Character member) {
        return $"{member.Name} · {member.World} · {member.JobLabel} · {member.LevelLabel}";
    }
    static byte[] State() => JsonSerializer.SerializeToUtf8Bytes(new {
        availableUpdate=updateNotice.Available, portrait=Portrait(),
        people=group.Pets.Select(s=>new {
            name=s.Spec.Name, lane=s.Lane, sample=s.Spec.Character==null, current=group.Current==s,
            ticket=Ticket(s), world=s.Spec.Character?.World??"", job=s.Spec.Character?.Job??"",
            level=s.Spec.Character?.Level, menu=s.MenuOpen,
            walking=s.WantsWalk, blocked=s.BlockedByPresence, loaded=s.Library.Loaded, failed=s.Library.Failed,
            problem=s.WalkError??s.Failure??s.ExpressionError??"", loading=s.Loading,
            trait=(int)s.Actor.Trait, speed=s.Actor.SpeedPercent, size=s.Actor.SizePercent,
            fps=group.Space.MotionFps, high=s.Actor.Options.HighJump,
            walk=Activity.Index(s.Actor.Options.Walking), jump=Activity.Index(s.Actor.Options.Jumping),
            life=Activity.Index(s.Actor.Options.Lifestyle), climb=Activity.Index(s.Actor.Options.RailLevel),
            status=s.Homework.Status, refreshing=s.Homework.Loading, refreshable=s.Homework.CanRefresh,
            complete=s.Homework.AllDone,
            rows=s.Homework.Rows.Select(r=>new {
                title=r.Title,label=r.Label,summary=r.Summary,detail=r.Detail,tone=r.Tone,
                items=Checklist.Present(r),note=r.Note
            })
        }),
        range=(int)group.Space.Range,bond=(int)group.Space.Relationship,drag=group.Space.DirectDrag,
        presence=new {
            available=group.Presence.Available,
            manual=group.Presence.ManualIndex, status=group.Presence.Status, names=group.Presence.Names
        },
        rememberNewKey=group.Settings.RememberNewKey, trayNotice=group.Settings.ShowTrayNotice, saved=group.Settings.Saved, busy=listing!=null,message,
        names=roster?.Members.Select(RosterLabel).ToArray()??[],
        motions=Motion.All.Select(m=>m.Name), counts=Motion.All.Select(m=>m.Count)
    });
    static void Settings(ReadOnlySpan<double> d) {
        var pet=group.Pets[(int)d[0]];var a=pet.Actor;
        a.Trait=(Temper)d[1];a.SpeedPercent=(int)d[2];a.SizePercent=(int)d[3];
        // The former 10–12 value message ended with a shared jump/climb setting.
        bool split=d.Length>=13;
        Intensity Level(int index) => split ? Activity.At(index) :
            index is >=0 and <4 ? (Intensity)(index+1) : Intensity.Auto;
        a.Options=new(d[5]!=0,a.Options.FramesPerSecond,Level((int)d[6]),Level((int)d[7]),
            d.Length>11 ? Level((int)d[11]) : a.Options.Lifestyle,
            split ? Activity.At((int)d[12]) : a.Options.Climbing);
        var pref=group.Settings;var id=pet.ProfileId;
        pref.Assign(id,a.Trait);pref.Speed(id,a.SpeedPercent);pref.Size(id,a.SizePercent);pref.Options(id,a.Options);
        if(group.Pets.Count==2) {
            var first=group.Pets[0].ProfileId;var second=group.Pets[1].ProfileId;
            pref.Assign(first,second,group.Space.Relationship=(Bond)d[8]);
            pref.Distance(first,second,group.Space.Range=(NoticeRange)d[9]);
        }
        // Slot 10 is retired. Keep subsequent indices compatible with existing preferences.
        pref.Save();revision++;
    }
    // Dispatch is synchronous on AppKit's main run loop. Async feed continuations
    // use UIQueue, and never call into AppKit while a native frame is being drawn.
    [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
    public static unsafe int Dispatch(int op,double* values,int count,byte* buffer,int len) {
        var prior=SynchronizationContext.Current;
        try {
            SynchronizationContext.SetSynchronizationContext(ui);
            Span<double> d=new(values,count);
            Span<byte> bytes=new(buffer,len);
            switch(op) {
                case 1:
                    viewing=details=false;
                    var path=Encoding.UTF8.GetString(bytes);
#if PET_QA
                    isolated=path.Length==0;
#endif
                    group=new(preferences:new Preferences(path.Length>0?path:null));
                    BindGroup();
                    Configure(PetSpec.Samples(count==0||d[0]!=1));
                    return 1;
                case 2: WindowsSource.Live.Sync(d);break;
                case 42: WindowsSource.Live.SyncPopup(d);return 1;
                case 3: if(d.Length<64)return -1; Tick(d); break;
                case 4:
                    if(image[(int)d[0]] is not {} pic)return 0;
                    pic.Write(bytes);return 1;
                case 5: var state=State();
                    if (bytes.Length>=state.Length) state.CopyTo(bytes);
                    return state.Length;
                case 6: if(d.Length<10)return -1; Settings(d);break;
                case 7:case 8:case 9:case 30:
                    return WalkWindow.Get((int)d[0])?.Pointer(op,d[1],d[2],d[3])==true?1:0;
                case 10: _=Connect(Encoding.UTF8.GetString(bytes).Trim());break;
                case 11:
                    if(d[0]<0){ResetRoster();Configure(PetSpec.Samples(d[0]==-2));}
                    else if(roster is {} r) {
                        Configure(d.ToArray().Select(i=>new PetSpec(r.Choose(r.Members[(int)i]))).ToArray());
                    } break;
                case 12: viewing=d[0]!=0;group.SetViewer(viewing);break;
                case 13: group.Focus(group.Pets[(int)d[0]]);SyncDetails();break;
                case 14: group.Space.SetDirectDrag(d[0]!=0);break;
                case 15:
                    updateNotice.Cancel();listing?.Cancel();listing=null;roster=null;message="";
                    group.Dispose();Array.Clear(image);return 1;
                case 16: group.Pets[(int)d[0]].SetWalk(d[1]!=0);break;
                case 17: group.Pets[(int)d[0]].Retry();break;
                case 18:
                    var p=group.Current.Player;
                    if(d[0]>=0)p.Select((int)d[0]);
                    else if(d[0]==-1)p.Playing=!p.Playing;
                    else p.Freeze((int)d[1]);break;
                case 19:
                    var refreshed=group.Pets[(int)d[0]];
                    if(d.Length>1 && Ticket(refreshed)!=(int)d[1])return 0;
                    refreshed.Homework.Pulse(true);break;
                case 20: decoder=(IntPtr)buffer;return 1;
                case 40: WindowsSource.ProbeOwner=(delegate* unmanaged[Cdecl]<uint,int>)buffer;return 1;
                case 21: ResetRoster();break;
                case 22:
                    details=d[0]!=0;SyncDetails();
                    break;
                case 23:
                    if(d.Length!=1 || d[0]!=(int)d[0] || !MotionTempo.Valid((int)d[0]))return -1;
                    group.SetMotionFps((int)d[0]);group.Settings.Save();break;
                case 24:
                    if(d.Length!=1 || (d[0]!=0 && d[0]!=1))return -1;
                    group.Settings.SetTrayNotice(d[0]==1);break;
                case 25:
                    if (update != null && !update.Completion.IsCompleted) return -1;
                    var launch = JsonSerializer.Deserialize<string[]>(bytes);
                    if (launch?.Length != 2 || !Version.TryParse(launch[0], out var version) ||
                        !Path.IsPathFullyQualified(launch[1])) return -1;
                    updateNotice.Cancel();
                    update = new PetUpdate(version, launch[1]);
                    return 1;
                case 26:
                    if (update == null) return -1;
                    var result = update.Progress;
                    if (updateNotice.Observe(result)) Notify();
                    var progress = JsonSerializer.SerializeToUtf8Bytes(result);
                    progress.CopyTo(bytes);
                    return progress.Length;
                case 27: update?.Cancel();return 1;
                case 28:
                    if (!Version.TryParse(Encoding.UTF8.GetString(bytes), out var installed)) return -1;
                    _ = updateNotice.CheckOnce(installed, Notify);
                    return 1;
                case 29:
                    if(d.Length!=1 || (d[0]!=0 && d[0]!=1))return -1;
                    group.Settings.SetRememberNewKey(d[0]==1);break;
                case 31:
                    if(d.Length!=5 || Match((int)d[0],(int)d[4])==null ||
                        WalkWindow.Get((int)d[0])?.Pointer(op,d[1],d[2],d[3])!=true)return 0;
                    break;
                case 32:
                    if(d.Length!=3 || Match((int)d[0],(int)d[1]) is not {} closing)return 0;
                    closing.CloseMenu(d[2]!=0);break;
                case 33:
                    if(d.Length!=2 || Match((int)d[0],(int)d[1]) is not { MenuOpen:true } target)return 0;
                    // Stop A's full gallery before changing focus. B needs just a portrait.
                    viewing=false;group.SetViewer(false);
                    group.Focus(target);details=true;SyncDetails();target.CloseMenu();
                    break;
                case 36:
                    return d.Length==1 && d[0]==(int)d[0] && group.Presence.SetManual((int)d[0]) ? 1:0;
#if PET_QA
                case 38:
                    if (!isolated || d.Length!=1 || (d[0]!=0 && d[0]!=1)) return 0;
                    PresenceFixture(d[0]==1);
                    return 1;
                case 34:
                    if(d.Length!=2 || Match((int)d[0],(int)d[1]) is not {} demo ||
                       demo.Spec.Character!=null || !demo.Homework.DemoComplete())return 0;
                    break;
#endif
                default:return -1;
            }
            if(op>9)revision++;
            return 1;
        }catch(Exception e){
            if(error++<2)Console.Error.WriteLine($"PetCore operation {op}: {e.GetType().Name}");
            return -1;
        }finally{SynchronizationContext.SetSynchronizationContext(prior);}
    }
#if PET_QA
    // Isolated fake account. Both feed factories are local for all identities,
    // including the highest-level substitute after a manual selection.
    static void PresenceFixture(bool small)
    {
        ResetRoster();
        group.Dispose();
        Array.Clear(image);
        group = new(feeds: s => new SampleFeed(s.Character?.Id is "d" or "b"),
            scheduleFactory: _ => new SchedulerSource(new PetSpec(null)));
        BindGroup();
        Character[] people=[
            new("a","한라별","테스트","아델",290), new("b","파란달","테스트","나이트로드",284),
            new("c","여울","테스트","아크메이지",263), new("d","하늘빛","테스트","팔라딘",259)
        ];
        var r=roster=new Roster("offline-fixture",small ? people[2..] : people);
        Configure([new(r.Choose(people[2])),new(r.Choose(people[3]))]);
    }
#endif
}
