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
    static readonly BitmapSource?[] image=new BitmapSource?[3];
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
        group.Configure(specs,viewing,true);
        foreach(var pet in group.Pets){
            pet.Homework.Changed-=Notify;
            pet.Homework.Changed+=Notify;
        }
        revision++;
    }
    static void Notify()=>revision++;
    static void Tick(Span<double> d){
        var now=d[0];d.Clear();ui.Pump();
        for(int i=0;i<2;i++){
            if(WalkWindow.Get(i) is {} win){win.Tick(now,d[(i*24)..]);d[62+i]=win.InkTop;
                if(d.Length>=74 && d[24*i]>0)win.Inspect(d[(64+i*5)..]);
                if(d.Length>=76)d[74+i]=win.WalkFps;}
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
    static byte[] State() => JsonSerializer.SerializeToUtf8Bytes(new {
        availableUpdate=updateNotice.Available,
        people=group.Pets.Select(s=>new {
            name=s.Spec.Caption, lane=s.Lane, sample=s.Spec.Character==null, current=group.Current==s,
            walking=s.WantsWalk, loaded=s.Library.Loaded, failed=s.Library.Failed,
            problem=s.WalkError??s.Failure??"", loading=s.Loading,
            trait=(int)s.Actor.Trait, speed=s.Actor.SpeedPercent, size=s.Actor.SizePercent,
            fps=group.Space.MotionFps, high=s.Actor.Options.HighJump,
            walk=Activity.Index(s.Actor.Options.Walking), jump=Activity.Index(s.Actor.Options.Jumping),
            life=Activity.Index(s.Actor.Options.Lifestyle),
            badges=(int)s.Homework.Choices, status=s.Homework.Status, boss=s.Homework.Boss.Badge,park=s.Homework.Park.Badge
        }),
        range=(int)group.Space.Range,bond=(int)group.Space.Relationship,drag=group.Space.DirectDrag,
        trayNotice=group.Settings.ShowTrayNotice, saved=group.Settings.Saved, busy=listing!=null,message,
        names=roster?.Members.Select(m=>$"{m.Name} · {m.World} · {m.LevelLabel}").ToArray()??[],
        motions=Motion.All.Select(m=>m.Name), counts=Motion.All.Select(m=>m.Count)
    });
    static void Settings(ReadOnlySpan<double> d) {
        var pet=group.Pets[(int)d[0]];var a=pet.Actor;
        a.Trait=(Temper)d[1];a.SpeedPercent=(int)d[2];a.SizePercent=(int)d[3];
        a.Options=new(d[5]!=0,a.Options.FramesPerSecond,Activity.At((int)d[6]),Activity.At((int)d[7]),
            d.Length>11 ? Activity.At((int)d[11]) : a.Options.Lifestyle);
        var pref=group.Settings;var id=pet.ProfileId;
        pref.Assign(id,a.Trait);pref.Speed(id,a.SpeedPercent);pref.Size(id,a.SizePercent);pref.Options(id,a.Options);
        if(group.Pets.Count==2) {
            var first=group.Pets[0].ProfileId;var second=group.Pets[1].ProfileId;
            pref.Assign(first,second,group.Space.Relationship=(Bond)d[8]);
            pref.Distance(first,second,group.Space.Range=(NoticeRange)d[9]);
        }
        if(pet.Homework.Choices!=(BadgeChoice)d[10])pet.Homework.Configure((BadgeChoice)d[10]);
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
                    var path=Encoding.UTF8.GetString(bytes);
                    group=new(preferences:new Preferences(path.Length>0?path:null));
                    group.Changed+=_=>Notify();
                    Configure(PetSpec.Samples(count==0||d[0]!=1));
                    return 1;
                case 2: WindowsSource.Live.Sync(d);break;
                case 3: Tick(d); break;
                case 4:
                    if(image[(int)d[0]] is not {} pic)return 0;
                    pic.Write(bytes);return 1;
                case 5: var state=State();state.CopyTo(bytes);return state.Length;
                case 6: Settings(d);break;
                case 7:case 8:case 9:
                    return WalkWindow.Get((int)d[0])?.Pointer(op,d[1],d[2],d[3])==true?1:0;
                case 10: _=Connect(Encoding.UTF8.GetString(bytes).Trim());break;
                case 11:
                    if(d[0]<0){ResetRoster();Configure(PetSpec.Samples(d[0]==-2));}
                    else if(roster is {} r) {
                        Configure(d.ToArray().Select(i=>new PetSpec(r.Choose(r.Members[(int)i]))).ToArray());
                    } break;
                case 12: viewing=d[0]!=0;group.SetViewer(viewing);break;
                case 13: group.Focus(group.Pets[(int)d[0]]);break;
                case 14: group.Space.SetDirectDrag(d[0]!=0);break;
                case 15: updateNotice.Cancel();ResetRoster();group.Dispose();return 1;
                case 16: group.Pets[(int)d[0]].SetWalk(d[1]!=0);break;
                case 17: group.Pets[(int)d[0]].Retry();break;
                case 18:
                    var p=group.Current.Player;
                    if(d[0]>=0)p.Select((int)d[0]);
                    else if(d[0]==-1)p.Playing=!p.Playing;
                    else p.Freeze((int)d[1]);break;
                case 19: group.Pets[(int)d[0]].Homework.Pulse(true);break;
                case 20: decoder=(IntPtr)buffer;return 1;
                case 21: ResetRoster();break;
                case 22:
                    foreach(var s in group.Pets)s.Homework.Edit(s==group.Current && d[0]!=0);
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
                default:return -1;
            }
            if(op>9)revision++;
            return 1;
        }catch(Exception e){
            if(error++<2)Console.Error.WriteLine($"PetCore operation {op}: {e.GetType().Name}");
            return -1;
        }finally{SynchronizationContext.SetSynchronizationContext(prior);}
    }
}
