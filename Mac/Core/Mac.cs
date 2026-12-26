using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Avatar;
// The first 94 doubles and image slots 0…3 are the 1.23 wire format.
// Additional walkers each own a complete 40-value extension. Keep the
// layout in sync with WalkPacket in Native/Runtime.swift.
internal static class WalkPacket
{
    const int Legacy=94,Stride=40;
    public const int Tickets=Legacy+(MeetingSpace.MaxPets-2)*Stride;
    public static int Body(int lane)=>lane<2 ? lane*24 : Legacy+(lane-2)*Stride;
    public static bool Fits(int lane,int length)=>lane<2 || length>=Body(lane)+Stride;
    public static int InkTop(int lane)=>lane<2 ? 62+lane : Body(lane)+24;
    public static int Inspect(int lane)=>lane<2 ? 64+5*lane : Body(lane)+25;
    public static int Fps(int lane)=>lane<2 ? 74+lane : Body(lane)+30;
    public static int Home(int lane)=>lane<2 ? 76+lane : Body(lane)+31;
    public static int Ink(int lane)=>lane<2 ? 78+4*lane : Body(lane)+32;
    public static int Cover(int lane)=>lane<2 ? 86+lane : Body(lane)+36;
    public static int Edges(int lane)=>lane<2 ? 88+2*lane : Body(lane)+37;
    public static int Support(int lane)=>lane<2 ? 92+lane : Body(lane)+39;
    // 2 and 3 are the viewer and the details portrait, even with six pets.
    public static int Image(int lane)=>lane<2 ? lane : lane+2;
}
internal sealed class UIQueue : SynchronizationContext
{
    readonly ConcurrentQueue<(SendOrPostCallback Callback,object? Arg)> jobs=new();
    public override void Post(SendOrPostCallback d,object? state)=>jobs.Enqueue((d,state));
    public void Pump() {
        for(int n=0;n<32 && jobs.TryDequeue(out var job);n++) job.Callback(job.Arg);
        DispatcherTimer.Run();
    }
}
public static partial class Mac
{
    static readonly UIQueue ui=new();
    static PetGroup group=null!;
    // Native geometry is independent of roster changes. Empty until AppKit
    // has placed one room, never automatic placement on every display.
    static System.Windows.Rect homeScreen=System.Windows.Rect.Empty;
    static long revision;
    static int error;
    static readonly BitmapSource?[] image=new BitmapSource?[MeetingSpace.MaxPets+2];
    internal static void ClearWalkImage(int lane)=>image[WalkPacket.Image(lane)]=null;
    // This process-local ticket is the only identity used by the popover.
    // Never send an account identifier, profile hash or credential to Swift.
    static readonly ConditionalWeakTable<PetSession,Number> tickets=new();
    static int Ticket(PetSession s)=>tickets.GetValue(s,static _=>new(++serial)).Value;
    static PetSession? Match(double lane,double ticket) {
        var pets=group.Pets;
        for(int i=0;i<pets.Count;i++)
            if(pets[i].Lane==lane && Ticket(pets[i])==ticket)return pets[i];
        return null;
    }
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
    internal static bool MatchesWalkImage(Frame frame,double key)=>
        numbers.TryGetValue(frame,out var held) && held.Value==key;
    static int serial;
    static IntPtr decoder,iconDecoder;
    internal static unsafe void DecodeIcon(byte[] source,byte[] pixels) {
        if(pixels.Length<IconTile.BufferSize)throw new LoadError("아이콘 크기 오류");
        fixed(byte* src=source,dst=pixels){
            if(iconDecoder==0 || ((delegate* unmanaged[Cdecl]<byte*,int,byte*,int>)iconDecoder)(src,source.Length,dst)!=1)
                throw new LoadError("아이콘을 읽지 못했습니다.");
        }
    }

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
    static void CloseGroup(){
        listing?.Cancel();listing=null;roster=null;message="";
        StopPartnerDrive();
        group?.Dispose();group=null!;
        Array.Clear(image);previous=0;
    }
    static void BindSessions(){
        image[2]=null;
        SyncDetails();
        foreach(var pet in group.Pets){
            pet.Homework.Changed-=Notify;
            pet.Homework.Changed+=Notify;
        }
        revision++;
    }
    static void Notify()=>revision++;
    static void BindGroup(){
        group.Space.Plan.Automatic=true;
        group.Space.Plan.HomeScreen=homeScreen;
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
    const int Thoughts=WalkPacket.Tickets+MeetingSpace.MaxPets;
    static bool ScheduledHand(ReadOnlySpan<double> d,Walker actor,FriendlyRound game,double now) =>
        d[Thoughts+actor.Lane]==2 && actor.Space.RoundFor(actor)==game &&
        actor.Thought.HandFrame is {} sign && game.Sign(actor.Lane,now)==sign.Feeling &&
        numbers.TryGetValue(sign,out var key) && d[WalkPacket.Body(actor.Lane)]==key.Value;

    internal static bool PairedHands(ReadOnlySpan<double> d,Walker actor,double now) {
        if(actor.Space.RoundFor(actor) is not {} game || !ScheduledHand(d,actor,game,now))return false;
        int lane=actor.Lane==game.Guest ? game.Inviter:game.Guest;
        return actor.Space.At(lane) is {} peer && ScheduledHand(d,peer,game,now);
    }
    static void Tick(Span<double> d){
        // The optional tail carries last frame's native cover decisions in,
        // and ink, usable route bounds and support IDs out. Shorter callers
        // retain the same positions, with each extension gated by length.
        Span<double> signals=stackalloc double[MeetingSpace.MaxPets];
        for(int i=0;i<signals.Length;i++)
            signals[i]=d.Length>=88 && WalkPacket.Fits(i,d.Length) ? d[WalkPacket.Cover(i)] : 0;
        var now=d[0];d.Clear();ui.Pump();
        var pets=group.Pets;
        if(d.Length>=WalkPacket.Tickets+MeetingSpace.MaxPets){
            for(int i=0;i<pets.Count;i++) d[WalkPacket.Tickets+pets[i].Lane]=Ticket(pets[i]);
        }
        // A legacy inspector can still drive all walkers without overwriting
        // its viewer or writing a partial record beyond its buffer.
        Span<double> scratch=stackalloc double[24];
        for(int i=0;i<signals.Length;i++){
            ClearWalkImage(i);
            if(WalkWindow.Get(i) is {} win){
                double signal=signals[i];
                nint cover=signal<0 && -signal<=uint.MaxValue && signal==Math.Truncate(signal) ? (nint)(-signal) : 0;
                if(!WalkPacket.Fits(i,d.Length)){
                    scratch.Clear();win.Tick(now,scratch);
                    continue;
                }
                int k=WalkPacket.Body(i);
                win.Tick(now,d.Slice(k,24),signal==1 || cover!=0,cover);
                d[WalkPacket.InkTop(i)]=win.InkTop;
                if(d.Length>=86 && d[k]>0)win.WriteCover(d);
                if(d.Length>=74 && d[k]>0)win.Inspect(d.Slice(WalkPacket.Inspect(i),5));
                if(d.Length>=76)d[WalkPacket.Fps(i)]=win.WalkFps;
#if PET_QA
                // Gesture also covers ordinary life actions. Tag only a visible
                // home response so an unrelated gesture cannot count as another win.
                if(d.Length>=78 && d[k]>0 && d[k+19]>0)d[WalkPacket.Home(i)]=win.HomeCue;
#endif
            }
        }
        // A later walker can start or end a greeting with an earlier lane.
        // Publish the final membership of every pair on this very frame.
        for(int i=0;i<pets.Count;i++)
        {
            var actor=pets[i].Actor;
            if(!WalkPacket.Fits(actor.Lane,d.Length))continue;
            int offset=WalkPacket.Body(actor.Lane);
            if(d[offset]>0)d[offset+17]=group.Space.IsReacting(actor) ? 1:0;
            if(d.Length<Thoughts+MeetingSpace.MaxPets || d[Thoughts+actor.Lane]==0 ||
               WalkWindow.Get(actor.Lane) is not {} surface)continue;
            if(d[Thoughts+actor.Lane]==2 ? !PairedHands(d,actor,now) : surface.CoversNeighbour(d))
                surface.WithdrawBubble(d);
        }
        var cur=group.Current;
        var p=cur.Player;
        image[2]=null;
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
        }
        previous=now;
        ObservePartnerDrive();
        d[52]=revision;d[53]=group.Space.Count;d[54]=group.Space.Encounters;d[55]=group.Space.Rolls;
        bool loading=listing!=null;
        for(int i=0;i<pets.Count && !loading;i++)loading=pets[i].Loading;
        d[56]=loading?1:0;
        d[57]=error;
    }
    internal static string RosterLabel(Character member) {
        return $"{member.Name} · {member.World} · {member.JobLabel} · {member.LevelLabel}";
    }
    static IEnumerable<object> Pairs(){
        for(int first=0;first<group.Pets.Count;first++)
            for(int second=first+1;second<group.Pets.Count;second++)
                yield return new {first,second,bond=(int)group.Relation(first,second),range=(int)group.Distance(first,second)};
    }
    static byte[] State() => JsonSerializer.SerializeToUtf8Bytes(new {
        availableUpdate=updateNotice.Available, autoUpdate=group.Settings.AutoUpdate, portrait=Portrait(),
        speedPercent=group.Settings.SpeedPercent, sizePercent=group.Settings.SizePercent,
        homePercent=group.Settings.HomePercent, useFaceEmotes=group.Settings.UseFaceEmotes,
        motionFps=group.Space.MotionFps,
        people=group.Pets.Select(s=>new {
            name=s.Spec.Name, lane=s.Lane, sample=s.Spec.Character==null, current=group.Current==s,
            ticket=Ticket(s), world=s.Spec.Character?.World??"", job=s.Spec.Character?.Job??"",
            level=s.Spec.Character?.Level, menu=s.MenuOpen, partner=PartnerState(s),
            walking=s.WantsWalk, blocked=s.BlockedByPresence, loaded=s.Library.Loaded, failed=s.Library.Failed,
            problem=s.OutfitProblem??s.WalkError??s.Failure??s.ExpressionError??"", loading=s.Loading,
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
        pairs=Pairs(),
        range=(int)(group.Pets.Count>1 ? group.Distance(0,1):group.Space.Range),
        bond=(int)(group.Pets.Count>1 ? group.Relation(0,1):group.Space.Relationship),drag=group.Space.DirectDrag,
        presence=new {
            available=group.Presence.Available,
            manual=group.Presence.ManualIndex, status=group.Presence.Status, names=group.Presence.Names
        },
        rememberNewKey=group.Settings.RememberNewKey, trayNotice=group.Settings.ShowTrayNotice, saved=group.Settings.Saved, busy=listing!=null,message,
        names=roster?.Members.Select(RosterLabel).ToArray()??[],
        motions=Motion.All.Select(m=>m.Name), counts=Motion.All.Select(m=>m.Count)
    });
    static bool Index(double value,int count)=>value>=0 && value<count && value==(int)value;
    static bool SampleCount(double count)=>Index(count-1,MeetingSpace.MaxPets);
    static int Select(ReadOnlySpan<double> d) {
        if(d.Length is <1 or >MeetingSpace.MaxPets)return -1;
        if(d.Length==1 && SampleCount(-d[0])){
            ResetRoster();
            Configure(PetSpec.Samples(-(int)d[0]));
            return 1;
        }
        if(roster is not {} r)return -1;
        var specs=new PetSpec[d.Length];
        for(int i=0;i<d.Length;i++){
            if(!Index(d[i],r.Members.Length))return -1;
            var member=r.Members[(int)d[i]];
            for(int j=0;j<i;j++)if(specs[j].Character!.Id==member.Id)return -1;
            specs[i]=new(r.Choose(member));
        }
        Configure(specs);
        return 1;
    }
    static int Settings(ReadOnlySpan<double> d) {
        if(d.Length is <10 or >14 || !Index(d[0],group.Pets.Count))return -1;
        int index=(int)d[0];
        var pet=group.Pets[index];var a=pet.Actor;
        if(d.Length==14 && d[13]!=Ticket(pet))return 0;
        bool legacyPair=d.Length<14 && group.Pets.Count==2;
        if(!Index(d[1],SocialText.Traits.Length) || d[2]!=(int)d[2] || d[3]!=(int)d[3] ||
           !MotionV4.ValidSpeed((int)d[2]) || !WalkTrack.ValidSize((int)d[3]) ||
           legacyPair && (!Index(d[8],SocialText.Bonds.Length) || !Index(d[9],SocialText.Ranges.Length)))return -1;
        // The former 10–12 value message ended with a shared jump/climb setting.
        bool split=d.Length>=13;
        Intensity Level(int index) => split ? Activity.At(index) :
            index is >=0 and <4 ? (Intensity)(index+1) : Intensity.Auto;
        var options=new WalkOptions(d[5]!=0,a.Options.FramesPerSecond,Level((int)d[6]),Level((int)d[7]),
            d.Length>11 ? Level((int)d[11]) : a.Options.Lifestyle,
            split ? Activity.At((int)d[12]) : a.Options.Climbing);
        // Slot 10 is retired. Keep subsequent indices compatible with existing preferences.
        group.SetPet(index,(Temper)d[1],(int)d[2],(int)d[3],options);
        if(legacyPair && (group.Relation(0,1)!=(Bond)d[8] || group.Distance(0,1)!=(NoticeRange)d[9]))
            group.SetPair(0,1,(Bond)d[8],(NoticeRange)d[9]);
        return 1;
    }
    static int Pair(ReadOnlySpan<double> d) {
        if(d.Length is not (4 or 6) || !Index(d[0],group.Pets.Count) || !Index(d[1],group.Pets.Count) ||
           d[0]==d[1] || !Index(d[2],SocialText.Bonds.Length) || !Index(d[3],SocialText.Ranges.Length))return -1;
        int first=(int)d[0],second=(int)d[1];
        if(d.Length==6 && (d[4]!=Ticket(group.Pets[first]) || d[5]!=Ticket(group.Pets[second])))return 0;
        group.SetPair(first,second,(Bond)d[2],(NoticeRange)d[3]);
        return 1;
    }
    internal static int SetDay(ActivityPlan plan,ReadOnlySpan<double> d)
    {
        if(d.Length<14 || (d.Length>=15 && !Index(d[14],3)) || !Index(d[0],(int)DayMode.Rest+1) || d[1] is not (-1 or 1) ||
            !Index(d[2],2) || d[3]<0 || d[4]<0 || d[4]>uint.MaxValue || d[4]!=(uint)d[4] ||
            d[13]<=0 || d[13]>16) return -1;
        foreach(var value in d) if(!double.IsFinite(value))return -1;
        DayMode mode=(DayMode)(int)d[0];
        DesktopArea? target=null;
        if(d[4]!=0)
        {
            if(!ActivityPlan.NeedsWindow(mode) || d[7]<=0 || d[8]<=0 || d[11]<=0 || d[12]<=0)return -1;
            for(int i=5;i<=12;i++) if(Math.Abs(d[i])>int.MaxValue) return -1;
            target=new DesktopArea(new(d[9],d[10],d[11],d[12]),d[13],
                (nint)(uint)d[4],new(d[5],d[6],d[7],d[8]));
        }
        // The optional suffix describes only overlaps with the selected
        // frame. Reject the whole packet before mutating the live plan.
        if(d.Length>=16 && (target==null || mode is not (DayMode.Video or DayMode.Game) ||
           !Index(d[15],WindowBand.MaxSurfaces) || d.Length!=16+4*(int)d[15]))return -1;
        Span<System.Windows.Rect> covers=stackalloc System.Windows.Rect[d.Length>=16 ? (int)d[15] : 0];
        for(int i=0;i<covers.Length;i++)
        {
            int j=16+i*4;
            for(int k=j;k<j+4;k++)if(Math.Abs(d[k])>int.MaxValue)return -1;
            if(d[j+2]<=0 || d[j+3]<=0)return -1;
            covers[i]=new(d[j],d[j+1],d[j+2],d[j+3]);
        }
        // The 14-value legacy form has no selection or retirement marker.
        var command=d.Length>=15 ? (int)d[14] : 0;
        if(command==2 && (plan.Mode!=mode || !ActivityPlan.NeedsWindow(mode) || target.HasValue) ||
            command==1 && ActivityPlan.NeedsWindow(mode) && !target.HasValue)return -1;
        plan.SetHome((int)d[1],d[2]!=0);
        if(command==2)plan.EndTarget();
        else if(command!=1 && plan.Mode==mode && (plan.Target==null || target==null ||
            plan.Target.Value.Target==target.Value.Target))plan.UpdateTarget(target);
        else plan.Choose(mode,target,d[3]);
        if(d.Length>=16)plan.SetTargetCovers(covers);
        else plan.ClearTargetCovers();
        return 1;
    }
    private static int Appearance(ReadOnlySpan<double> d)
    {
        if(d.Length!=4 || !Index(d[0],group.Pets.Count) || !Index(d[1],126) || !Index(d[2],151) ||
            !MotionV4.ValidSpeed((int)d[1]) || !WalkTrack.ValidSize((int)d[2]))return -1;
        if(Ticket(group.Pets[(int)d[0]])!=d[3])return 0;
        group.SetAppearance((int)d[0],(int)d[1],(int)d[2]);
        return 1;
    }
    private static int SetHomeScreen(ReadOnlySpan<double> d)
    {
        if(group is null || d.Length!=4)return -1;
        foreach(double value in d)
            if(!double.IsFinite(value) || Math.Abs(value)>int.MaxValue)return -1;
        var screen=System.Windows.Rect.Empty;
        if(d[0]!=0 || d[1]!=0 || d[2]!=0 || d[3]!=0)
        {
            if(d[2]<=0 || d[3]<=0 || d[0]+d[2]>int.MaxValue || d[1]+d[3]>int.MaxValue)return -1;
            screen=new(d[0],d[1],d[2],d[3]);
        }
        group.Space.Plan.HomeScreen=homeScreen=screen;
        return 1;
    }
    // Pure geometry query. Keep the panel and the six seat anchors on the
    // exact same scale, including when only the Dock work area changes.
    internal static int QueryRoomFrame(ActivityPlan? plan,Span<double> d)
    {
        if(d.Length is not (9 or 11) || d[8] is not (-1 or 1) || d[2]<=0 || d[3]<=0)return -1;
        if(d.Length==11 && (d[9] is <0 or >1 || d[10] is <0 or >1))return -1;
        foreach(double value in d)
            if(!double.IsFinite(value) || Math.Abs(value)>int.MaxValue)return -1;
        var work=new System.Windows.Rect(d[0],d[1],d[2],d[3]);
        if(work.Right>int.MaxValue || work.Bottom>int.MaxValue)return -1;
        var display=new System.Windows.Rect(d[4],d[5],d[6],d[7]);
        if(display!=default && (display.Width<=0 || display.Height<=0 ||
                display.Right>int.MaxValue || display.Bottom>int.MaxValue || !display.Contains(work)))return -1;
        // A drag may preview its projected destination before committing
        // the requested ratios. Keep the existing nine-value query intact.
        var room=HomeRoom.Panel(plan,new DesktopArea(work,1,Monitor:display),(int)d[8],
            d.Length==11 ? new System.Windows.Point(d[9],d[10]):null);
        if(room.IsEmpty){d[..4].Clear();return 0;}
        d[0]=room.X;d[1]=room.Y;d[2]=room.Width;d[3]=room.Height;
        return 1;
    }
    private static int ApplyAppearance(ReadOnlySpan<double> d)
    {
        if(group is null || d.Length!=4 ||
            !Index(d[0],126) || !MotionV4.ValidSpeed((int)d[0]) ||
            !Index(d[1],151) || !WalkTrack.ValidSize((int)d[1]) ||
            !Index(d[2],181) || !HomeRoom.ValidPercent((int)d[2]) || !Index(d[3],2))return -1;
        group.SetGlobalAppearance((int)d[0],(int)d[1],(int)d[2],d[3]!=0);
        Notify();
        return 1;
    }
    private static int MoveRoom(ReadOnlySpan<double> d)
    {
        if(group is null || d.Length is not (0 or 2))return -1;
        foreach(double value in d)if(!(value>=0 && value<=1))return -1;
        group.Space.Plan.SetHomeOffset(d.Length==0 ? null : new System.Windows.Point(d[0],d[1]));
        return 1;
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
                    if(count>1 || count==1 && !SampleCount(d[0]))return -1;
                    CloseGroup();
                    viewing=details=false;
                    var path=Encoding.UTF8.GetString(bytes);
#if PET_QA
                    isolated=path.Length==0;
#endif
                    group=new(preferences:new Preferences(path.Length>0?path:null));
                    BindGroup();
                    Configure(PetSpec.Samples(count==0 ? 2 : (int)d[0]));
                    return 1;
                case 2: return WindowsSource.Live.Sync(d) ? 1:-1;
#if PET_QA
                case 41: return isolated ? LedgeQA.Apply(group,d) : 0;
                case 58: return isolated && bytes.IsEmpty ? FriendlyQA.Apply(group,d) : -1;
                case 59: return isolated && bytes.IsEmpty ? PointerQA.Read(group,d,previous) : -1;
                case 68: return isolated && bytes.IsEmpty ? FriendGestureQA.Apply(group,d) : -1;
                case 69: return isolated && bytes.IsEmpty ? ModeSceneQA.Read(group,d,previous) : -1;
                case 207: return isolated && bytes.IsEmpty && group!=null ? ConversationQA.Apply(group,d,previous) : -1;
                case 70:
                {
                    // QA-only readback: verify the selected slot, viewer frame and crop.
                    if(!isolated || !viewing || !bytes.IsEmpty || d.Length!=8 || group.Pets.Count!=6)return -1;
                    var galleryPet=group.Current;
                    var galleryRows=galleryPet.Library.Groups;
                    if(galleryPet.Spec.Character!=null || Ticket(galleryPet)!=d[0] ||
                       !Index(d[1],galleryRows.Length) || !Index(d[2],galleryRows[(int)d[1]].Length) ||
                       galleryPet.Player.Current!=d[1] || galleryPet.Player.Showing!=d[2] ||
                       galleryPet.Player.Playing)return -1;
                    var gallerySlot=galleryRows[(int)d[1]][(int)d[2]];
                    if(gallerySlot.Pending)return 0;
                    if(gallerySlot.Error!=null || gallerySlot.Frame is not {} galleryFrame)return -2;
                    var galleryBounds=galleryFrame.Bounds;
                    if(!numbers.TryGetValue(galleryFrame,out var galleryKey) || galleryKey.Value!=d[3] ||
                       galleryBounds.X!=d[4] || galleryBounds.Y!=d[5] ||
                       galleryBounds.Width!=d[6] || galleryBounds.Height!=d[7])return -3;
                    if(!galleryFrame.Walkable || !galleryFrame.IsSample && !galleryFrame.VerifiedBody ||
                       gallerySlot.Duplicate==null && galleryFrame.Art!=gallerySlot.Motion.Id)return -5;
                    if(gallerySlot.Duplicate==null)return 1;
                    // The original need not come first in numeric order. Follow the
                    // library's own decoded-image deduplication, never a pose name.
                    foreach(var galleryRow in galleryRows)
                        foreach(var originalSlot in galleryRow)
                            if(originalSlot.Code==gallerySlot.Duplicate && originalSlot.Duplicate==null &&
                               originalSlot.Frame?.Fingerprint==galleryFrame.Fingerprint &&
                               (galleryFrame==originalSlot.Frame || galleryFrame.Art==gallerySlot.Motion.Id))
                                return 2+originalSlot.Motion.Id*10+originalSlot.Index;
                    return -4;
                }
#endif
                case 42: WindowsSource.Live.SyncPopup(d);return 1;
                case 56: return bytes.IsEmpty && WindowsSource.Live.SyncPointer(d) ? 1:-1;
                case 57:
                    // AppKit applies a final set of masks after layout. Return
                    // only lanes whose own partner also passed on this tick.
                    if(bytes.IsEmpty && d.IsEmpty) {
                        int visible=0;
                        foreach(var pet in group.Pets)
                            if(group.Space.RoundFor(pet.Actor)?.BothConfirmed(previous)==true)
                                visible|=1<<pet.Lane;
                        return visible;
                    }
                    // A visible hand must belong to this session's actual
                    // unmasked frame, not an older occupant of the same lane.
                    if(!bytes.IsEmpty || d.Length!=3 || Match(d[0],d[1])?.Actor is not {} player ||
                        player.Thought.HandFrame is not {} sign || !numbers.TryGetValue(sign,out var code) ||
                        code.Value!=d[2])return -1;
                    player.ConfirmFriendly(sign,previous);
                    return 1;
                case 72:
                    // A later native cut can affect only a live, already
                    // acknowledged reply. Never issue a second receipt.
                    if(group==null || !bytes.IsEmpty || d.Length<7 ||
                       Match(d[0],d[1])?.Actor is not {} speaker ||
                       WalkWindow.Get(speaker.Lane) is not {} panel)return -1;
                    return panel.CheckReplyClip(speaker,previous,d[2],d[3..]);
                case 71:
                    // One native acknowledgment per visible dream. The
                    // short-lived ticket and texture must both still match.
                    if(group==null || !bytes.IsEmpty || d.Length<3 ||
                       Match(d[0],d[1])?.Actor is not {} sleeper ||
                       WalkWindow.Get(sleeper.Lane)?.VisibleDream(sleeper,previous,d[3..]) is not {} shown ||
                       !numbers.TryGetValue(shown,out var dreamKey) || dreamKey.Value!=d[2])return -1;
                    sleeper.Thought.ConfirmDream(sleeper,shown,previous);
                    return 1;
                case 3: if(d.Length<64 || !double.IsFinite(d[0]))return -1; Tick(d); break;
                case 4:
                    if(d.Length!=1 || !Index(d[0],image.Length))return -1;
                    if(image[(int)d[0]] is not {} pic)return 0;
                    if(bytes.Length<360000)return -1;
                    pic.Write(bytes);return 1;
                case 5: var state=State();
                    if (bytes.Length>=state.Length) state.CopyTo(bytes);
                    return state.Length;
                case 6: return d.Length==1 && d[0]<0 ? Select(d) : Settings(d);
                case 43: return Pair(d);
                case >=170 and <=199: return PartnerCommand(op,d,bytes);
                case 44: return SetDay(group.Space.Plan,d);
                case 45:
                    if(d.Length!=1)return -1;
                    foreach(var pet in group.Pets)
                        if(Ticket(pet)==d[0] && pet.BeginHomework()){Notify();return 1;}
                    return 0;
                case 60:
                    if(!bytes.IsEmpty || d.Length!=2 || Match(d[0],d[1])?.EndHomework()!=true)return 0;
                    Notify();return 1;
                case 47: return Appearance(d);
                case 48:
                    if(d.Length>1 || d.Length==1 && !Index(d[0],4) ||
                       bytes.Length!=Cottage.Width*Cottage.Height*4) return -1;
                    Cottage.PixelsFor(d.IsEmpty ? 0:(int)d[0]).CopyTo(bytes);
                    return 1;
                case 50: return bytes.IsEmpty ? SetHomeScreen(d) : -1;
                case 51: return bytes.IsEmpty ? QueryRoomFrame(group?.Space.Plan,d) : -1;
                case 52: return bytes.IsEmpty ? ApplyAppearance(d) : -1;
                case 53: return bytes.IsEmpty ? MoveRoom(d) : -1;
                case 54: return bytes.IsEmpty && d.IsEmpty ? HomeRoom.SkyPhase(DateTime.Now.Hour)+1 : -1;
                case 49:
                    // Query a single Unicode scalar, then supply the glyph rendered
                    // locally by AppKit. The tile is never saved with the roster.
                    if(d.Length!=1 || !Index(d[0],DeviceEmoji.Count) || d[0]==0)return -1;
                    var feeling=(ThoughtFeeling)(int)d[0];
                    if(bytes.IsEmpty)return char.ConvertToUtf32(DeviceEmoji.Symbol(feeling),0);
                    return DeviceEmoji.Set(feeling,bytes) ? 1 : -1;
                case 7:case 8:case 9:case 30:
                    // Release payload keeps the room pixel separate from tap
                    // clearance. A display-origin change cancels an unclaimed
                    // press before its displacement can be mistaken for a drag.
                    if(d.Length is not (4 or 5) &&
                       !(op==9 && d.Length is 6 or 7 && Index(d[5],2) && (d.Length==6 || Index(d[6],3))) &&
                       !(op==8 && d.Length==6 && d[5]==0) ||
                       !Index(d[0],MeetingSpace.MaxPets) ||
                       !double.IsFinite(d[1]) || !double.IsFinite(d[2]) || !double.IsFinite(d[3]))return -1;
                    if(d.Length>=5 && Match(d[0],d[4])==null)return 0;
                    return WalkWindow.Get((int)d[0])?.Pointer(op,d[1],d[2],d[3],
                        roomPixel:op==9 && d.Length>=6 ? d[5]==1:null,
                        allowTap:d.Length!=7 || d[6]==1,
                        changedOrigin:op==8 && d.Length==6 || d.Length==7 && d[6]==2)==true?1:0;
                case 10: _=Connect(Encoding.UTF8.GetString(bytes).Trim());break;
                case 11:return Select(d);
                case 12:
                    if(d.Length!=1 || !Index(d[0],2))return -1;
                    viewing=d[0]!=0;
                    if(!viewing)image[2]=null;
                    group.SetViewer(viewing);break;
                case 13:case 16:case 17:case 19:
                    int required=op==16 ? 2:1;
                    if(d.Length<required || d.Length>required+1 || !Index(d[0],group.Pets.Count))return -1;
                    var selected=group.Pets[(int)d[0]];
                    if(d.Length>required && Ticket(selected)!=d[required])return 0;
                    if(op==13){
                        if(group.Current!=selected)image[2]=null;
                        group.Focus(selected);SyncDetails();
                    }
                    else if(op==16)selected.SetWalk(d[1]!=0);
                    else if(op==17)
                    {
                        // Legacy unticketed retry can only retry ordinary frames.
                        if(d.Length==2 && selected==group.Current)selected.RetryFromPanel();
                        else if(selected.OutfitProblem!=null)return 0;
                        else selected.Retry();
                    }
                    else selected.Homework.Pulse(true);
                    break;
                case 14: group.Space.SetDirectDrag(d[0]!=0);break;
                case 15:
                    updateNotice.Cancel();CloseGroup();homeScreen=System.Windows.Rect.Empty;return 1;
                case 18:
                    var p=group.Current.Player;
                    if(d[0]>=0)p.Select((int)d[0]);
                    else if(d[0]==-1)p.Playing=!p.Playing;
                    else p.Freeze((int)d[1]);break;
                case 20:
                    if(d.IsEmpty)decoder=(IntPtr)buffer;
                    else if(d.Length==1 && d[0]==1 && bytes.IsEmpty)iconDecoder=(IntPtr)buffer;
                    else return -1;
                    return 1;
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
                case 55:
                    if(!bytes.IsEmpty || d.Length!=1 || !Index(d[0],2))return -1;
                    group.Settings.SetAutoUpdate(d[0]==1);break;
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
                case 31:case 46:
                    if(d.Length!=5 || !double.IsFinite(d[1]) || !double.IsFinite(d[2]) ||
                        !double.IsFinite(d[3]) || Match(d[0],d[4])==null ||
                        WalkWindow.Get((int)d[0])?.Pointer(31,d[1],d[2],d[3],op==31)!=true)return 0;
                    break;
                case 32:
                    if(d.Length!=3 || Match(d[0],d[1]) is not {} closing)return 0;
                    closing.CloseMenu(d[2]!=0);break;
                case 33:
                    if(d.Length!=2 || Match(d[0],d[1]) is not { MenuOpen:true } target)return 0;
                    // Stop A's full gallery before changing focus. B needs just a portrait.
                    viewing=false;image[2]=null;group.SetViewer(false);
                    group.Focus(target);details=true;SyncDetails();target.CloseMenu();
                    break;
                case 36:
                    return d.Length==1 && d[0]==(int)d[0] && group.Presence.SetManual((int)d[0]) ? 1:0;
#if PET_QA
                case 38:
                    if (!isolated || d.Length!=1 || !Index(d[0],3)) return 0;
                    PresenceFixture((int)d[0]);
                    return 1;
                case 34:
                    if(d.Length!=2 || Match(d[0],d[1]) is not {} demo ||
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
    static void PresenceFixture(int scenario)
    {
        CloseGroup();
        // The ten fake identities only use the built-in sample feed. A
        // reorder or a manual substitution must stay on the local path too.
        group = new(feeds: s => new SampleFeed(s.Character is {} member
                ? (member.Id[0]-'a') % (scenario==2 ? MeetingSpace.MaxPets:2) : s.SampleIndex),
            scheduleFactory: _ => new SchedulerSource(new PetSpec(null)));
        BindGroup();
        if(scenario==2){
            var local=roster=new Roster("offline-fixture",[
                new("a","새벽별산책단","하늘","아크메이지(썬,콜)",290), new("b","달빛산책","하늘","나이트로드",284),
                new("c","반짝구름","노을","바이퍼",281), new("d","푸른솔","하늘","신궁",273),
                new("e","초록숲오솔길","노을","아크메이지(불,독)",265), new("f","달빛산책","노을","팔라딘",259),
                new("g","여울","하늘","아델",255), new("h","바다","노을","윈드브레이커",250),
                new("i","한라별","하늘","보우마스터",247), new("j","하늘빛","노을","아란",244)
            ]);
            Configure(local.Members.Take(MeetingSpace.MaxPets).Select(c=>new PetSpec(local.Choose(c))).ToArray());
            return;
        }
        Character[] people=[
            new("a","한라별","테스트","아델",290), new("b","파란달","테스트","나이트로드",284),
            new("c","여울","테스트","아크메이지",263), new("d","하늘빛","테스트","팔라딘",259)
        ];
        var r=roster=new Roster("offline-fixture",scenario==1 ? people[2..] : people);
        Configure([new(r.Choose(people[2])),new(r.Choose(people[3]))]);
    }
#endif
}
