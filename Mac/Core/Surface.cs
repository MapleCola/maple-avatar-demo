using System.Windows;
using System.Windows.Media.Imaging;
using System.Runtime.CompilerServices;
namespace Avatar;

// The coordinate space is the macOS global desktop, in logical points, y downward.
// Only window IDs, dimensions and z-order cross this boundary.
internal sealed class WindowsSource : IEnvironmentSource, IDropSource, ILedgeProbe, IGallerySource
{
    public static WindowsSource Live = null!;
    public WindowsSource() => Live=this;
    readonly List<DesktopArea> screens=new(), windows=new();
    nint gallery;
    uint idle;
    bool mouseDown;
    public bool IsMoving(nint handle)=>mouseDown;
    ScreenBlock block;
    public void RegisterGallery(nint id)=>gallery=id;
    public bool IsGallery(nint id)=>id!=0 && id==gallery;
    public void Sync(ReadOnlySpan<double> d)
    {
        idle=(uint)Math.Clamp(d[0],0,uint.MaxValue);
        gallery=(nint)d[1];
        int n=(int)d[2], m=(int)d[3];
        if (n<1 || m<0 || d.Length<8+8*n+6*m) return;
        block=d[6]>0 ? new(true,new Rect(d[4],d[5],d[6],d[7])):default;
        int end=8+8*n+6*m;
        mouseDown=d.Length>end && d[end]!=0;
        int k=8;
        screens.Clear(); windows.Clear();
        for (int i=0;i<n;i++,k+=8)
            screens.Add(new(new(d[k],d[k+1],d[k+2],d[k+3]),1,
                Monitor:new(d[k+4],d[k+5],d[k+6],d[k+7])));
        for (int i=0;i<m;i++,k+=6) {
            int a=(int)d[k+1];if(a<0 || a>=screens.Count)continue;
            windows.Add(screens[a] with {Target=(nint)d[k],Frame=new(d[k+2],d[k+3],d[k+4],d[k+5])});
        }
    }
    public Reading Read()=>new(windows.Count>0 ? windows[0] : screens.Count>0 ? screens[0] : null,idle,block);
    public bool Available(nint id)=>Follow(id)!=null;
    public DesktopArea? Follow(nint id) {
        foreach(var t in windows) if(t.Target==id)return t;
        return null;
    }
    public DesktopArea? At(Point p) {
        foreach(var d in screens)if(d.Monitor.Contains(p))return d;
        return null;
    }
    public IEnumerable<DesktopArea> Supports(DesktopArea floor) {
        foreach(var w in windows) if(w.Work==floor.Work) yield return w;
    }
    public IEnumerable<DesktopArea> Through(DesktopArea target) {
        foreach(var w in windows) {
            if(w.Frame.IntersectsWith(target.Work))yield return w;
            if(w.Target==target.Target)yield break;
        }
    }
}

internal sealed class WalkWindow(Frame[] frames,int lane,Scene scene) : IWalkSurface,IRestSurface
{
    static readonly WalkWindow?[] active=new WalkWindow?[2];
    public static WalkWindow? Get(int index) => active[index];
    readonly WalkMotion driver=new(Frame.Union(frames),lane);
    readonly WalkCycle cycle=new(lane);
    readonly DirectDrag drag=new();
    readonly int[] alpha=new int[1];
    RestFrames rest=null!;
    Slot air=null!;
    Action<bool> setAir=null!,setRest=null!;
    Walker pet=null!;
    double last,scale;
    SpriteLayout draw;
    public double InkTop=>draw.Ink.Top;
    internal double WalkFps=>pet.Tempo.Fps;
    Pose pose;
    public event EventHandler? Closed;
    public void Bind(Walker actor)=>pet=actor;
    public void Bind(RestFrames frames,Action<bool> set){rest=frames;setRest=set;}
    public void BindFlight(Slot slot,Action<bool> set){air=slot;setAir=set;}
    public Homework Homework {get; private set;}=null!;
    public void BindHomework(Homework homework)=>Homework=homework;
    public void Show()=>active[lane]=this;
    public void Close() {
        drag.End(pet,driver);
        if(active[lane]==this) active[lane]=null;
        Closed?.Invoke(this,EventArgs.Empty);
    }
    public bool Pointer(int op,double x,double y,double now) {
        var p=new Point(x,y);
        if(op==7)return scale>0 && drag.Press(pet,p,draw,scale,pose,1,now,alpha);
        if(op==8 && drag.Track(pet,driver,p,now))return true;
        drag.End(pet,driver);return false;
    }
    // Sample diagnostics reflect the accepted drawing, after geometry and clipping.
    public void Inspect(Span<double> d) {
        d[0]=draw.Image.Art;
        d[1]=draw.Image.Expression;
        d[2]=draw.Image.DreamArt;
        d[3]=pet.Life.Needs.Curiosity;
        d[4]=pet.Life.Needs.Fatigue;
    }
    public void Tick(double now,Span<double> data) {
        scene.Update(now);
        if(scene.Area is not {} area)return;
        bool idle=scene.Resting, returned=!idle && cycle.Resting;
        if(idle!=cycle.Resting)setRest(idle);
        var dt=last==0?0:MotionV4.Delta(now-last);
        last=now;
        if(drag.Pressed&&!drag.Valid(pet,now))drag.End(pet,driver);
        var r=driver.Advance(scene,area,pet,cycle.Advance(dt,idle,rest,pet.Tempo.Scale),idle,returned,dt,now);
        setAir(r.AirFrame);
        pose=r.Action.Pose;
        scale=r.Path.Scale;
        // The macOS Dock can enlarge on hover. Keep seated feet inside visibleFrame.
        var stage=driver.DisplayArea;
        draw=SpriteLayout.Plan(stage with {Monitor=stage.Work},r,frames[pose.Index],r.Picture(air.Frame));
        pet.Body=draw.Box;
        pet.Occluded=scene.Block.Covers(draw.Ink);
        if(pet.Occluded){ driver.ForgetDrawing();return;}
        var host=GuideLayout.View(r.Climbing,draw.Box,driver.DisplayArea.Work,scale);
        var guide=GuideLayout.Plan(r.Climbing,host,scale);
        driver.RecordDrawing(draw.Center,draw.ContactY);
        var bmp=!idle && pet.ReuseImages ? pet.Images.Show(draw.Image) : draw.Image.Image;
        data[0]=Mac.Hold(lane,draw.Image,bmp);
        data[1]=draw.Center; data[2]=draw.ContactY; data[3]=scale; data[4]=pose.Right?1:0;
        data[5]=host.X;data[6]=host.Y;data[7]=host.Width;data[8]=host.Height;
        data[9]=DirectDrag.Available(pet)||drag.Pressed ? 1:0;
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
