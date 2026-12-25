using System.Windows;
using System.Windows.Media.Imaging;
using System.Runtime.CompilerServices;
namespace Avatar;

// The coordinate space is the macOS global desktop, in logical points, y downward.
// The optional policy revision invalidates old surfaces without sending app names.
internal sealed class WindowsSource : IEnvironmentSource, IDropSource, ILedgeProbe, IGallerySource, IPopupObservationSource, IHomeSeatProbe
{
    public static WindowsSource Live = null!;
    public WindowsSource() => Live=this;
    readonly List<DesktopArea> screens=new(), windows=new();
    nint gallery,active;
    public nint ActiveWindow(double _) => active;
    internal Rect? Foreground { get; private set; }
    public bool HasWindowInventory {get;private set;}
    // AppKit samples its actual backing pixel. Older pointer packets use
    // the shared point sampler. Neither result can extend the physical room.
    internal bool? DropPixel;
    public bool HomeHit(Rect house,Point p) =>
        p.X>=house.Left && p.X<house.Right && p.Y>=house.Top && p.Y<house.Bottom &&
        (DropPixel ?? HomeRoom.Hit(house,p));
    // Drop targets inside the room sit behind every visible app. The
    // ledge iterator deliberately stops at opaque full-screen windows,
    // so use the original inventory including its cover-only rectangles.
    public bool HomeSeatClear(Rect seat,double now)
    {
        if(!HasWindowInventory || seat.Width<=0 || seat.Height<=0)return false;
        foreach(var window in windows)
            if(Rect.Intersect(window.Frame,seat) is {Width:>0,Height:>0})return false;
        return true;
    }
    uint idle;
    public int SurfaceRevision {get;private set;}
    internal static unsafe delegate* unmanaged[Cdecl]<uint,int> ProbeOwner;
    public unsafe uint? WindowOwner(nint handle)
    {
        if (ProbeOwner==null || handle<=0 || (nuint)handle>uint.MaxValue) return null;
        int pid=ProbeOwner((uint)handle);
        return pid<0 ? null : (uint)pid;
    }
    bool mouseDown;
    public bool IsMoving(nint handle)=>mouseDown;
    ScreenBlock block;
    private PopupObservation popup;
    public PopupObservation ObservePopup(double now,ScreenBlock _) =>
        now>=popup.Time && now-popup.Time<=.2 ? popup : default;

    // An ordinary scan carries an optional trailer. During the short rise
    // only the selected panel is sampled, without rebuilding the desktop.
    public void SyncPopup(ReadOnlySpan<double> d)
    {
        popup=default;
        if (d.Length!=7 || d[0]<=0 || d[3]<=0 || d[4]<=0)
        {
            if (block.PopupId!=0) block=default;
            return;
        }
        nint id=(nint)d[0];
        var rect=new Rect(d[1],d[2],d[3],d[4]);
        if (block.Present && block.PopupId!=id && block.Bounds!=rect) return;
        block=new ScreenBlock(true,rect){PopupId=id};
        if (d[6]==1) popup=new(id,rect,d[5]);
    }
    public void RegisterGallery(nint id)=>gallery=id;
    public bool IsGallery(nint id)=>id!=0 && id==gallery;
    public bool Sync(ReadOnlySpan<double> d)
    {
        // No packet means a failed scan. Keep the last valid geometry but
        // never interpret an unobserved desktop as an empty one.
        HasWindowInventory=false;
        if (d.IsEmpty) return true;
        // Validate both counts against the actual remaining space before
        // multiplying or changing the previous scan, including on overflow.
        if (d.Length<8 || d[2]<1 || d[2]>(d.Length-8)/8 || d[2]!=(int)d[2]) return false;
        int n=(int)d[2], start=8+8*n;
        if (d[3]<0 || d[3]>(d.Length-start)/6 || d[3]!=(int)d[3]) return false;
        int m=(int)d[3],end=start+6*m;
        foreach(double v in d) if (!double.IsFinite(v)) return false;
        // "FRON" follows the active ID. Its one-based slot also identifies
        // a protected document with a zero handle (no boardable ledge).
        const int marker=-0x46524F4E;
        int tail=d.Length-end-n,frontSlot=0;
        if (tail is 5 or 12 && d[^2]==marker)
        {
            if (d[^1]<1 || d[^1]>m || d[^1]!=(int)d[^1]) return false;
            frontSlot=(int)d[^1];
            int j=start+6*(frontSlot-1);
            if (d[j]!=d[^3] || d[j]<0 || d[j]>uint.MaxValue || d[j]!=(uint)d[j] ||
                d[j+1]<0 || d[j+1]>=n || d[j+1]!=(int)d[j+1] ||
                d[j+4]<=0 || d[j+5]<=0 || !double.IsFinite(d[j+2]+d[j+4]) ||
                !double.IsFinite(d[j+3]+d[j+5])) return false;
            d=d[..^2];
            tail-=2;
        }
        else if (tail is 4 or 11 && d[^1]==marker) return false;
        idle=(uint)Math.Clamp(d[0],0,uint.MaxValue);
        gallery=(nint)d[1];
        block=d[6]>0 ? new(true,new Rect(d[4],d[5],d[6],d[7])):default;
        mouseDown=d.Length>end && d[end]!=0;
        bool hasDisplays=tail>=1;
        SurfaceRevision=tail>=2 ? (int)d[end+1+n] : 0;
        // The optional active ID follows either the revision alone or the
        // existing seven-value popup. Older packets have no active window.
        active=0;Foreground=null;
        if (tail is 3 or 10) {
            active=(nint)d[^1];
            d=d[..^1];
            tail--;
        }
        popup=default;
        if (tail==9) SyncPopup(d[(end+2+n)..]);
        int k=8;
        screens.Clear(); windows.Clear();
        for (int i=0;i<n;i++,k+=8)
            screens.Add(new(new(d[k],d[k+1],d[k+2],d[k+3]),1,
                Monitor:new(d[k+4],d[k+5],d[k+6],d[k+7]),
                DisplayId:hasDisplays ? (uint)d[end+1+i] : 0));
        HasWindowInventory=screens.TrueForAll(s=>s.Work.Width>0 && s.Work.Height>0 && s.Monitor.Contains(s.Work));
        for (int i=0;i<m;i++,k+=6) {
            int a=(int)d[k+1];
            if(a<0 || a>=screens.Count || a!=d[k+1]) { HasWindowInventory=false;continue; }
            var item=screens[a] with {Target=(nint)d[k],Frame=new(d[k+2],d[k+3],d[k+4],d[k+5])};
            windows.Add(item);
            if (frontSlot!=0 ? i+1==frontSlot : active!=0 && item.Target==active)
                Foreground=item.Frame;
        }
        return true;
    }
    public Reading Read()
    {
        // Keep tracking window moves behind a floating toolbar. Coverage is
        // still applied to every contact, including automatic placement.
        foreach(var front in windows) {
            if(!front.CoverOnly) return new(front,idle,block);
            if(front.Frame.Contains(front.Work)) return new(front.Floor,idle,block);
        }
        return new(screens.Count>0 ? screens[0] : null,idle,block);
    }
    public bool Available(nint id)=>Follow(id)!=null;
    public DesktopArea? Follow(nint id) {
        if (id==0) return null;
        foreach(var t in windows) if(t.Target==id)return t;
        return null;
    }
    public DesktopArea? At(Point p) {
        // Global cursor coordinates are top-left based. At a shared edge, the
        // screen starting here owns the pixel regardless of enumeration order.
        DesktopArea? edge = null;
        foreach (var d in screens) {
            var r = d.Monitor;
            if (!r.Contains(p)) continue;
            if (p.X < r.Right && p.Y < r.Bottom) return d;
            edge ??= d; // A physical outer edge has no neighbour to claim it.
        }
        return edge;
    }
    public DesktopArea? Display(uint id) {
        foreach(var d in screens)if(d.DisplayId==id)return d;
        return null;
    }
    public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>Scan(floor,0);
    public IEnumerable<DesktopArea> Through(DesktopArea target)=>Scan(target.Floor,target.Target);
    private IEnumerable<DesktopArea> Scan(DesktopArea floor,nint until) {
        foreach(var w in windows) {
            if(WindowBand.Project(w,floor) is { } item) {
                if(item.CoverOnly && item.Frame.Contains(floor.Work))yield break;
                yield return item;
            }
            if(until!=0 && w.Target==until)yield break;
        }
    }
}

internal sealed partial class Scene
{
    // Read the same snapshot as this walker, never another fixture or scene.
    internal Rect? ForegroundFrame => (source as WindowsSource)?.Foreground;
}

internal sealed class WalkWindow(Frame[] frames,int lane,Scene scene) : IWalkSurface,IRestSurface
{
    static readonly WalkWindow?[] active=new WalkWindow?[MeetingSpace.MaxPets];
    public static WalkWindow? Get(int index) => (uint)index<active.Length ? active[index] : null;
    readonly WalkMotion driver=new(Frame.Union(frames),lane);
    readonly WalkCycle cycle=new(lane);
    readonly DirectDrag drag=new(scene);
    readonly int[] alpha=new int[1];
    RestFrames rest=null!;
    Slot air=null!;
    Action<bool> setAir=null!,setRest=null!;
    Walker pet=null!;
    double last,scale;
    SpriteLayout draw;
    private bool presented;
    public double InkTop=>draw.Ink.Top;
    internal void WriteCover(Span<double> data) {
        var bounds=data.Slice(WalkPacket.Ink(lane),4);
        var ink=draw.Ink;
        bounds[0]=ink.X;bounds[1]=ink.Y;bounds[2]=ink.Width;bounds[3]=ink.Height;
        const int thoughts=WalkPacket.Tickets+MeetingSpace.MaxPets;
        if(data.Length>=thoughts+MeetingSpace.MaxPets)data[thoughts+lane]=draw.Decorated ? 1:0;
        // Keep the old packet and its optional diagnostic tail stable.
        const int indoors=thoughts+2*MeetingSpace.MaxPets;
        if(data.Length>=indoors+MeetingSpace.MaxPets)data[indoors+lane]=pet.InHome ? 1:0;
#if PET_QA
        // Optional diagnostic tail. 0 = none, positive = action + 1,
        // negative = device emoji. A mixed composition fails loudly.
        const int contents=thoughts+MeetingSpace.MaxPets;
        if(data.Length>=contents+MeetingSpace.MaxPets && draw.Decorated)
        {
            var frame=draw.Image;
            data[contents+lane]=frame.Feeling==ThoughtFeeling.None ? frame.ThoughtArt+1 :
                frame.ThoughtArt<0 ? -(int)frame.Feeling : double.NaN;
        }
#endif
        if(data.Length<94)return;
        int edge=WalkPacket.Edges(lane);
        data[edge]=data[edge+1]=double.NaN;
        if(pet is {Ready:true,InTransit:false}) {
            var route=pet.Route;
            double radius=Math.Max(draw.Center-ink.Left,ink.Right-draw.Center);
            data[edge]=route.Clamp(route.Left)+radius;
            data[edge+1]=route.Clamp(route.Right)-radius;
        }
        // While climbing, the rail is the support even before the feet land.
        data[WalkPacket.Support(lane)]=pet.Rail is {} rail ? rail.Area.Target : data[WalkPacket.Body(lane)+21];
    }
    internal double WalkFps=>pet.Tempo.Fps;
#if PET_QA
    internal int HomeCue => pet.Home.Reading ? 0 : pet.Home.Celebrating ? 2 : pet.Home.Busy ? 1 : 0;
#endif
    Pose pose;
    public event EventHandler? Closed;
    public void Bind(Walker actor)=>pet=actor;
    public void Bind(RestFrames frames,Action<bool> set){rest=frames;setRest=set;}
    public void BindFlight(Slot slot,Action<bool> set){air=slot;setAir=set;}
    private PetSession session=null!;
    public void BindSession(PetSession value)=>session=value;
    public void Show()=>active[lane]=this;
    public void Close() {
        drag.End(pet,driver);
        if(active[lane]==this) {
            active[lane]=null;
            Mac.ClearWalkImage(lane);
        }
        Closed?.Invoke(this,EventArgs.Empty);
    }
    public bool Pointer(int op,double x,double y,double now,bool homework=true,bool? roomPixel=null) {
        var p=new Point(x,y);
        if(op==31) {
            if(drag.Pressed){drag.End(pet,driver);return false;}
            return presented && scale>0 && DirectDrag.CanPress(pet) && DirectDrag.Hits(draw,p,scale,pose.Right,alpha) && session.OpenMenu(homework);
        }
        if(op==7)return presented && scale>0 && drag.Press(pet,p,draw,scale,pose,1,now,alpha);
        if(op==8 && drag.Track(pet,driver,p,now))return true;
        if(op==9) {
            var source=WindowsSource.Live;
            source.DropPixel=roomPixel;
            try {drag.Finish(pet,driver,scene,p,now);}
            finally {source.DropPixel=null;}
        }
        else drag.End(pet,driver);
        return false;
    }
    // Sample diagnostics reflect the accepted drawing, after geometry and clipping.
    public void Inspect(Span<double> d) {
        d[0]=draw.Image.Art;
        d[1]=draw.Image.Expression;
        d[2]=draw.Image.DreamArt;
        d[3]=pet.Life.Needs.Curiosity;
        d[4]=pet.Life.Needs.Fatigue;
    }
    public void Tick(double now,Span<double> data,bool passingBehind=false,nint partialCover=0) {
        // A new overlay can occupy an old lane between frames. Never inherit
        // a previous character's cover or a stale signal after a hidden frame.
        pet.PassingBehind=presented && passingBehind && !drag.Pressed;
        pet.PartialCover=pet.PassingBehind ? partialCover : 0;
        presented=false;
        scene.Update(now);
        if(scene.Area is not {} area)return;
        bool idle=scene.Resting, returned=!idle && cycle.Resting;
        bool showRest=(idle || pet.Space.Plan.StayOnFloor || pet.InHome) && pet.Options.Lifestyle!=Intensity.Off;
        if(showRest!=rest.Active)setRest(showRest);
        var dt=last==0?0:MotionV4.Delta(now-last);
        last=now;
        if(drag.Pressed&&!drag.Valid(pet,now))drag.End(pet,driver);
        var r=driver.Advance(scene,area,pet,cycle.Advance(dt,idle,rest,pet.Tempo.Scale,pet.Options.Lifestyle,scene.Dozing,pet.LastSitting),idle,returned,dt,now);
        setAir(r.AirFrame);
        pose=r.Action.Pose;
        scale=r.Path.Scale;
        // Preserve normal foot accessories without moving the seated anchor into the Dock.
        var stage=driver.DisplayArea;
        draw=SpriteLayout.Plan(stage,r,frames[pose.Index],r.Picture(air.Frame),
            useBottomReserve:false,actor:pet,now:now,block:scene.Block,foreground:scene.ForegroundFrame);
        // A popup on a neighbouring display can share an edge without covering a pixel.
        // A known Dock panel is clipped to its actual rectangle in Swift.
        pet.Occluded=!r.OnPopup && scene.Block.PopupId==0 && Occlusion.For(scene.Block,draw.Ink).BodyHit;
        if(pet.Occluded){ driver.ForgetDrawing();return;}
        var host=GuideLayout.View(r.Climbing,draw.Box,driver.DisplayArea.Work,scale);
        var guide=GuideLayout.Plan(r.Climbing,host,scale);
        driver.RecordDrawing(draw.Center,draw.ContactY);
        // The short-lived thought or dream already owns its decoded cells.
        var bmp=!idle && !draw.Decorated && pet.ReuseImages ? pet.Images.Show(draw.Image) : draw.Image.Image;
        data[0]=Mac.Hold(WalkPacket.Image(lane),draw.Image,bmp);
        presented=true;
        data[1]=draw.Center; data[2]=draw.ContactY; data[3]=scale; data[4]=pose.Right?1:0;
        data[5]=host.X;data[6]=host.Y;data[7]=host.Width;data[8]=host.Height;
        data[9]=DirectDrag.CanPress(pet)||drag.Pressed ? 1:0;
        if (guide is {} g){
            data[10]=g.Rope ? 1:2;data[11]=host.Left+scale*g.X;
            data[12]=host.Top+scale*g.First;data[13]=host.Top+scale*g.Last;
            data[14]=host.Top+scale*g.Rung;data[15]=scale*g.Pitch;
        }
        data[16]=draw.Seated?1:0;
        data[17]=pet.Reaction.HasValue?1:0;
        data[18]=(int)r.Foot.Mode;
        data[19]=r.Action.Gesture ? 1:0;
        data[20]=pet.Life.Current is {} kind?(int)kind:-1;
        data[21]=r.Foot.Ground.Id;
        data[22]=pet.InTransit?1:0;
        data[23]=idle?1:0;
    }
}
