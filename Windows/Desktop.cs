using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Avatar;

// Global coordinates are physical pixels, including negative monitor origins.
// Application matching stays in the native adapters. No names enter the scene.
internal readonly record struct DesktopArea(Rect Work, double Dpi, nint Target = 0, Rect Frame = default,
    Rect Monitor = default, uint DisplayId = 0)
{
    // WPF Rect comparisons via the default record comparer box values at draw rate.
    public bool Equals(DesktopArea other) => Target==other.Target && Dpi==other.Dpi &&
        Work==other.Work && Frame==other.Frame && Monitor==other.Monitor && DisplayId==other.DisplayId;
    public override int GetHashCode()=>HashCode.Combine(Work,Dpi,Target,Frame,Monitor,DisplayId);
    public DesktopArea Floor => new(Work, Dpi, Monitor: Monitor, DisplayId: DisplayId);
    // Windows supplies physical pixels, AppKit supplies logical points at
    // Dpi=1. Derive one visual scale from the full display, never a window
    // or a changing Dock, and leave the user's per-pet size untouched.
    internal double DisplayScale
    {
        get
        {
            if(!double.IsFinite(Dpi) || Dpi<=0 || Monitor.Width<=0 || Monitor.Height<=0 ||
               !double.IsFinite(Monitor.Width) || !double.IsFinite(Monitor.Height))return 1;
            double logical=Math.Min(Monitor.Width,Monitor.Height)/Dpi;
            return Math.Clamp(Math.Round(logical/270,MidpointRounding.AwayFromZero)/4,.75,2.5);
        }
    }
    // A non-empty rectangle without a boarding handle only hides rear surfaces.
    public bool CoverOnly => Target==0 && Frame.Width>0 && Frame.Height>0;
    // Tiny auto-hide reveal strips and side/top taskbars are not bottom seating space.
    public double BottomSpace => Monitor.Contains(Work) && Monitor.Bottom - Work.Bottom >= Math.Ceiling(4 * Dpi)
        ? Monitor.Bottom - Work.Bottom : 0;
}

internal readonly record struct ScreenBlock(bool Present, Rect? Bounds)
{
    public nint PopupId { get; init; }
    // A taskbar touches Work.Bottom without covering a single work pixel.
    // A popup of unknown extent still blocks planning on every monitor.
    public bool BlocksTravel(Rect work) => Present && (Bounds is not { } b ||
        b.Left<work.Right && b.Right>work.Left && b.Top<work.Bottom && b.Bottom>work.Top);
    public bool Covers(Rect area) => Present && (Bounds == null || area.IntersectsWith(Bounds.Value));

    public Corridor AvoidAtStart(Corridor route)
    {
        if (!Present || Bounds is not { } box || box.Top > route.Platform.Floor ||
            box.Bottom < route.Platform.Floor - 2 * route.Radius) return route;
        double gap = 8 * route.Dpi;
        double left = Math.Clamp(box.Left - gap, route.Left, route.Right);
        double right = Math.Clamp(box.Right + gap, route.Left, route.Right);
        double room = 2 * route.Radius + 32 * route.Dpi;
        if (left - route.Left >= room && left - route.Left >= route.Right - right) return route with { Right = left };
        if (route.Right - right >= room) return route with { Left = right };
        return route;
    }
}

internal readonly record struct Reading(DesktopArea? Area, uint? IdleMs, ScreenBlock Block = default);

internal interface ILedgeProbe
{
    bool Available(nint handle);
}

// Shared by the two overlays. Never start a clock until an overlay is loaded.
internal sealed class DrawClock
{
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private static readonly TimeSpan Normal = TimeSpan.FromMilliseconds(25), Idle = TimeSpan.FromMilliseconds(100);
    private event Action<double>? Draw;
    internal event Action<double>? Drawn;
    public bool Running => timer.IsEnabled;
    public void Add(Action<double> next)
    {
        Draw += next;
        if (Running) return;
        if (timer.Interval == TimeSpan.Zero) timer.Interval = Normal;
        timer.Tick += Tick;
        timer.Start();
    }
    public void Remove(Action<double> next)
    {
        Draw -= next;
        if (Draw != null) return;
        timer.Stop();
        timer.Tick -= Tick;
    }
    public void Throttle(bool resting)
    {
        var desired = resting ? Idle : Normal;
        if (timer.Interval != desired) timer.Interval = desired;
    }
    private void Tick(object? sender, EventArgs args)
    {
        double now=MeetingSpace.Clock;
        Draw?.Invoke(now);
        Drawn?.Invoke(now);
    }
}

internal interface IEnvironmentSource
{
    Reading Read();
    // A push-based adapter may have sampled the idle age before this tick.
    Reading Read(double now) => Read();
    // This must be the OS focus handle, never a substitute chosen when a
    // palette or a popup occupies the front of the surface list.
    nint ActiveWindow(double now) => 0;
    WorkKind ActiveWork(double now) => WorkKind.Unknown;
    Rect? ActiveWorkFrame(double now) => null;
    bool HasWindowInventory => this is IDropSource;
    // A push-based host must supply a complete list first. A host that
    // enumerates on demand may become ready during the survey itself.
    bool CanSurveyWindows => HasWindowInventory;
    int SurfaceRevision => 0;
    // Positive owner, zero for a confirmed close, null when unknown. A
    // missing ledge or minimized window is not evidence that it closed.
    uint? WindowOwner(nint handle) => null;
    bool IsMoving(nint handle) => false;
    DesktopArea? Display(uint id) => null;
    // A source without a live, unprotected position supplies no invitation.
    Point? OpenPointer(double now) => null;
    bool PointerBlocked(Rect area) => false;
    bool DisplayPassClear(Rect area,double now) => HasWindowInventory && !PointerBlocked(area);
}

// The host classifies the actual foreground owner. These values also cross
// the AppKit bridge. No application names or window text enter the scene.
internal enum WorkKind { Unknown=0, Writing=1, Development=2, Drawing=3, Editing=4, Game=5, Maple=6 }

internal interface IGallerySource
{
    bool IsGallery(nint handle);
}

internal sealed partial class Scene(IEnvironmentSource source)
{
    public nint ActiveWindow { get; private set; }
    // Read lazily from this tick's focus snapshot. The foreground may be
    // protected or full-screen, so a walkable ledge cannot substitute for it.
    private double focusTime=double.NaN;
    internal WorkKind Work => double.IsFinite(focusTime) ? source.ActiveWork(focusTime) : WorkKind.Unknown;
    internal Rect? WorkFrame => double.IsFinite(focusTime) ? source.ActiveWorkFrame(focusTime) : null;
    internal bool HasRecentInput(double now,double since)=>rhythm.HasRecentInput(now,since);
    public bool IsActive(nint target) => target!=0 && target==ActiveWindow;
    internal Point? OpenPointer(double now) =>
        !Resting && !Block.Present && source.OpenPointer(now) is {} p &&
        double.IsFinite(p.X) && double.IsFinite(p.Y) && !PointerBlocked(new Rect(p.X,p.Y,1,1)) ? p : null;
    internal bool PointerBlocked(Rect area) => Block.BlocksTravel(area) || source.PointerBlocked(area);
    public DrawClock Clock { get; } = new();
    public bool IsGallery(nint handle) => handle!=0 && source is IGallerySource registry && registry.IsGallery(handle);
    public bool CanExplore => source is IDropSource;
    public bool HasWindowInventory => source.HasWindowInventory && CanExplore;
    public bool CanSurveyWindows => CanExplore && source.CanSurveyWindows;
#if WINDOWS
    // The Windows host draws its ladder and sprite in one physical-pixel HWND.
    // AppKit has its own front-to-back snapshot in logical screen points.
    internal WindowsSource? ActivitySource => source as WindowsSource;
    public (IReadOnlyList<CoverWindow> Windows,nint Foreground,nint Clicked) CoverWindows(double now) =>
        source is WindowsSource desktop ? desktop.CoverWindows(now) : (Array.Empty<CoverWindow>(),0,0);
#endif
    public DesktopArea At(Point cursor, DesktopArea fallback) =>
        (source as IDropSource)?.At(cursor)?.Floor ?? fallback.Floor;
    public DesktopArea SupportFloor(Point foot, DesktopArea attached)
    {
        // A foot can be exactly on the seam between vertically stacked screens.
        // Follow the original display through rearrangements while it still exists.
        if (attached.DisplayId != 0 && source.Display(attached.DisplayId) is { } live)
            return live.Floor;
        // Geometry-only sources need an interior probe. Never move the visible
        // foot or offset the raw pointer used to drag to a different screen.
        var work = attached.Work;
        if (work.Width >= 2 && work.Height >= 2 && work.Contains(foot))
            foot = new(Math.Clamp(foot.X,work.Left+1,work.Right-1),
                       Math.Clamp(foot.Y,work.Top+1,work.Bottom-1));
        // If the display disappeared, use a current reading, not the stale pin.
        return At(foot, Front ?? Area ?? attached);
    }
    private List<DesktopArea>? snapshot;
    private int surfaceRevision;
    internal int SurfaceRevision=>surfaceRevision;
    private readonly List<DesktopArea> candidates=new(8);
    private double sampled=-1, surveyedAt, expires;
    private int emptyStreak;
    public bool NoCandidates => snapshot is {Count:0};
    private void Invalidate()
    {
        expires=0;
        emptyStreak=0;
    }
    private DesktopArea surveyed;
    // Use the very same Z order for both ascent methods. Only live during one decision.
    public readonly struct SurveyScope(Scene scene) : IDisposable
    {
        public void Dispose() => scene.snapshot=null;
    }
    public SurveyScope Survey(DesktopArea floor,bool waiting=false)
    {
        // Share only speculative surveys. Drop placement, final validation and
        // attached surfaces always query fresh data through the source.
        if (sampled>=0 && sampled<expires && floor==surveyed && (!waiting || sampled-surveyedAt<1))
        {
            snapshot=candidates;
            return new(this);
        }
        if(floor!=surveyed) Invalidate();
        var list=candidates;
        list.Clear();
        foreach(var item in Supports(floor))
        {
            list.Add(item);
            if(list.Count==WindowBand.MaxSurfaces) break;
        }
        emptyStreak=list.Count==0 ? Math.Min(4,emptyStreak+1) : 0;
        surveyedAt=sampled;
        expires=sampled+(emptyStreak==0?.32:emptyStreak*3);
        surveyed=floor;
        snapshot=list;
        return new(this);
    }
    private static IEnumerable<DesktopArea> WithActiveCover(IEnumerable<DesktopArea> windows,nint active)
    {
        // A blocked foreground rectangle still hides the same rear ledges.
        foreach (var window in windows)
            yield return window.Target==active ? window with { Target=0 } : window;
    }
    private IEnumerable<DesktopArea> ExcludeActive(IEnumerable<DesktopArea> windows) =>
        ActiveWindow==0 ? windows : WithActiveCover(windows,ActiveWindow);
    public IEnumerable<DesktopArea> Supports(DesktopArea floor) =>
        snapshot!=null && floor==surveyed ? snapshot : ExcludeActive(
        source is IDropSource targets ? targets.Supports(floor) :
        Area is { Target: not 0 } ledge ? new[] { ledge } : Array.Empty<DesktopArea>());
    public IEnumerable<DesktopArea> Through(DesktopArea target) =>
        source is IDropSource targets ? ExcludeActive(targets.Through(target)) : Supports(target.Floor);
    public DesktopArea? Follow(nint handle) =>
        IsActive(handle) ? null : source is IDropSource targets ? targets.Follow(handle) :
        Area is { } current && current.Target == handle ? current : null;
    public ScreenBlock Block { get; private set; }
    public uint? WindowOwner(nint handle) => source.WindowOwner(handle);
    public bool Available(nint handle) => handle == 0 || !IsActive(handle) && source is ILedgeProbe probe && probe.Available(handle);
    public const uint RestAfter = 60_000;
    private readonly UserPace rhythm=new();
    public double Pace => rhythm.Value;
    internal double ActivityOnset(double now)=>rhythm.LiftAt(now);
    public bool Dozing => Resting && rhythm.Dozing;
    private double quietSince, nextRead, changedAt, lastIdleRead = double.NegativeInfinity;
    private double resumedAt = double.NegativeInfinity;

    // Both walkers share this short opportunity. A single wake-up tap or
    // recovery from a missing idle sample does not signal sustained work.
    internal bool ActiveAfterRest(double seatedAt) =>
        seatedAt<=resumedAt && lastIdleRead==sampled && sampled-resumedAt is >=3 and <=15 && Pace>=.6;
    private nint? candidate;
    public DesktopArea? Front { get; private set; }
    private nint moving;
    public DesktopArea? PlacedWindow { get; private set; }
    public long Placement { get; private set; }

    // Use the existing foreground sample. A focus change or a new window alone
    // is not a placement. Wait for a stable frame and the end of the drag.
    private void TrackWindow(DesktopArea? next)
    {
        PlacedWindow=null;
        if (next is not { Target:not 0 } live || Front is not { } old ||
            old.Target!=live.Target || old.Work!=live.Work)
        {
            moving=0;
            return;
        }
        if (old.Frame.Left!=live.Frame.Left || old.Frame.Top!=live.Frame.Top)
            moving=live.Target;
        else if (moving==live.Target && old==live && !source.IsMoving(live.Target))
        {
            moving=0;
            PlacedWindow=live;
            Placement++;
        }
    }
    public DesktopArea? Area { get; private set; }
    public bool Resting { get; private set; }

    // A single shared sample per interval, independent of rendering speed and pet count.
    public void Update(double now, bool force=false)
    {
        // Both pets share a native focus sample. Change policy immediately,
        // even during the longer idle or empty-desktop polling interval.
        nint active=source.ActiveWindow(now);
        focusTime=now;
        if (active!=ActiveWindow)
        {
            ActiveWindow=active;
            snapshot=null;
            moving=0;
            Invalidate();
            force=true;
        }
        // A background window can become cover-only without changing the front.
        if (source.SurfaceRevision!=surfaceRevision)
        {
            surfaceRevision=source.SurfaceRevision;
            Invalidate();
            force=true;
        }
        if (!force && now < nextRead)
        {
            var prior=Popup.Id;
            RefreshPopup(now);
            // If the observed panel vanished, verify its cached clipping
            // rectangle once now so it cannot hide the beginning of a fall.
            if (prior==0 || Popup.Id==prior || sampledBlock.PopupId!=prior) return;
        }
        sampled=now;
        var reading = source.Read(now);
        ObserveFrameChange(reading.Area,now);
        if (reading.Area is { } front && IsActive(front.Target))
            reading=reading with { Area=front.Floor };
        TrackWindow(reading.Area);
        Front=reading.Area;
        bool changed=reading.Block!=sampledBlock || reading.Area!=Area;
        if(changed) Invalidate();
        bool wasIdle=Resting;
        sampledBlock = reading.Block;
        RefreshPopup(now);
        rhythm.Observe(now,reading.IdleMs);
        if (reading.IdleMs is { } ms)
        {
            Resting = ms >= RestAfter;
            if (Resting || now-lastIdleRead>1.5) resumedAt=double.NegativeInfinity;
            else if (wasIdle) resumedAt=now;
            lastIdleRead = now;
        }
        else if (now - lastIdleRead > 1.5) Resting = false;

        if(wasIdle!=Resting) Invalidate();
        if(changed || !Resting || !wasIdle) quietSince=now;
        nextRead=now+(Resting && now-quietSince>=2 ? .36 : .16);

        if (reading.Area is not { } incoming)
        {
            if (Area is not { } existing) return;
            incoming = existing.Floor;
        }
        if (Area is not { } current || current.Target == incoming.Target)
        {
            candidate = null;
            Area = incoming;
            return;
        }
        if (IsActive(current.Target) || current.Target != 0 && source is ILedgeProbe && !Available(current.Target))
        {
            // A positively identified replacement can catch a fall immediately.
            // Do not debounce a ledge that is already gone.
            Area = incoming.Target != 0 && incoming.Work == current.Work ? incoming : current.Floor;
            candidate = null;
            return;
        }
        if (candidate != incoming.Target)
        {
            candidate = incoming.Target;
            changedAt = now;
        }
        if (now - changedAt >= (incoming.Target == 0 ? .85 : .38))
        {
            Area = incoming;
            candidate = null;
        }
    }
}

// Count physical handles separately from viable surfaces. Hidden tool windows
// are common above foreground applications. Never confirm an incomplete Z prefix.
internal static class WindowBand
{
    internal const int MaxHandles=256, MaxSurfaces=64;
    // A spanning window may hide an edge on its neighbour's monitor, but only
    // the monitor owning that window can board it. All rectangles are global.
    public static DesktopArea? Project(DesktopArea window,DesktopArea floor)
    {
        var f=window.Frame;
        var w=floor.Work;
        if (f.Width<=0 || f.Height<=0 || f.Left>=w.Right || f.Right<=w.Left ||
            f.Top>=w.Bottom || f.Bottom<=w.Top) return null;
        return window.Work==w && window.Dpi==floor.Dpi ? window : floor.Floor with { Frame=f };
    }
    public static IEnumerable<DesktopArea> Read(nint first,Func<nint,nint> next,
        Func<nint,DesktopArea?> inspect,Func<nint,bool> maximized,DesktopArea floor,DesktopArea? target)
    {
        nint h=first;
        int seen=0;
        int limit=MaxHandles-(target.HasValue?1:0);
        for(int i=0;i<limit && h!=0;i++,h=next(h))
        {
            if(inspect(h) is not { } area) continue;
            if(area.Target==0 && !area.CoverOnly)
            {
                if(area.Work==floor.Work && maximized(h)) yield break;
                continue;
            }
            if(Project(area,floor) is not { } visible) continue;
            if(visible.CoverOnly && visible.Frame.Contains(floor.Work)) yield break;
            yield return visible;
            if(++seen>=MaxSurfaces) yield break;
        }
        if(h==0 && target is { } t && inspect(t.Target)==t) yield return t;
    }
}

// Only used when the foreground itself has already failed eligibility.
// Keep a handle, never a title, screenshot or whole-window list.
internal sealed class ForegroundSearch
{
    private nint previous, found;
    private bool hadPopup;
    private long due;
    private int misses;

    public void Reset() { previous=found=0; due=0; misses=0; }

    public DesktopArea? Locate(nint front,bool popup,bool idle,long now,nint shell,
        Func<nint> top,Func<nint,nint> next,Func<nint,nint,DesktopArea?> inspect)
    {
        if(front!=previous || hadPopup!=popup)
        {
            Reset();
            previous=front;
            hadPopup=popup;
        }
        if(now<due)
        {
            if(found==0) return null;
            if(inspect(found,shell) is { } live) return live;
        }
        found=0;
        nint h=top();
        for(int i=0;i<WindowBand.MaxHandles && h!=0;i++,h=next(h))
        {
            if(h==front || inspect(h,shell) is not { } choice) continue;
            found=h;
            misses=0;
            due=now+(idle?1400:560);
            return choice;
        }
        misses=Math.Min(4,misses+1);
        due=now+(idle?1000:500)*misses;
        return null;
    }
}

internal sealed class WindowsSource : IEnvironmentSource, ILedgeProbe, IDropSource, IGallerySource, IPopupObservationSource,
    IActivityWindows, IHomeSeatProbe
{
    // Share one focus decision between the ledge engine, the artwork and
    // the activity menu. The shell observer still sees the raw foreground.
    private ActivityKey focus;
    private double focusAt=double.NaN;
    public nint ActiveWindow(double now)
    {
        if(now==focusAt)return focus.Id;
        focusAt=now;
        nint front=ForegroundAt(now);
        var next=new ActivityKey(front,Owner(front));
        if(front!=0 && next==focus)return front;
        // A different document owned by the same process has the same
        // category. Its bounds still need a new, exact foreground match.
        if (next.Owner!=focus.Owner || front==0) work=null;
        bool overlay=next.Owner==Environment.ProcessId && !IsGallery(front);
        bool shell=front!=0 && !overlay && (front==GetShellWindow() || ShellSurface(front) || MenuSurface(front));
        var previous=focus;
        if((front==0 || overlay) && previous.Id!=0 &&
            (Owner(previous.Id)!=previous.Owner || !IsWindowVisible(previous.Id) || IsIconic(previous.Id)))
            previous=default;
        focus=DesktopActivities.SelectFocus(next,overlay,shell,previous);
        return focus.Id;
    }
    public int SurfaceRevision => unchecked(WindowExclusions.Revision+activityRevision);
    private int activityRevision;
    private ActivityKey activity;
    internal void BindActivity(ActivityKey target,bool automatic)
    {
        senseWork=automatic;
        if (!automatic) work=null;
        if(activity==target)return;
        activity=target;
        activityRevision++;
    }
    private int lastRevision;
    private double sampledAt=double.NaN;
    private nint sampledFront;
    private bool senseWork;
    // null means unsampled. Unknown is a valid result, including a browser.
    private WorkKind? work;
    private readonly Action<WorkKind> rememberWork;

    // The protection cache is per process. Its first lookup may be for a
    // sibling window, but only the actual foreground owner can supply work.
    // The frame below still has to match the exact active window.
    private Action<WorkKind>? WorkSample(uint owner) =>
        senseWork && owner!=0 && owner!=Environment.ProcessId && focus.Id!=0 && focus.Id!=popupHost &&
        sampledFront==focus.Id && owner==focus.Owner ? rememberWork : null;

    public Rect? ActiveWorkFrame(double now)
    {
        if (now!=lastCoverTick || now!=focusAt || now!=sampledAt || focus!=coverFocus ||
            WorkSample(focus.Owner)==null) return null;
        foreach (var window in covers)
            if (window.Active && window.Id==focus.Id && window.Owner==focus.Owner) return window.Bounds;
        return null;
    }

    public WorkKind ActiveWork(double now)
    {
        if (!ActiveWorkFrame(now).HasValue) return WorkKind.Unknown;
        // The protection entry may predate this focus. Only a real visit
        // decision needs the missing category, once per foreground owner.
        return work ??= WindowExclusions.FocusedWork(focus.Owner);
    }

    private nint ForegroundAt(double now)
    {
        if (now!=sampledAt) { sampledFront=GetForegroundWindow(); sampledAt=now; }
        return sampledFront;
    }
    private readonly StartMenuObserver startMenu=new(StartMenuWindow,StartMenuObserver.IsHost);
    private nint popupHost;
    public PopupObservation ObservePopup(double now,ScreenBlock block)
    {
        var sample=startMenu.Observe(now,ForegroundAt(now));
        popupHost=sample.Id;
        return sample;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct Box
    {
        public int Left, Top, Right, Bottom;
        public readonly Rect Rect => new(Left, Top, Math.Max(0, Right - Left), Math.Max(0, Bottom - Top));
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MonitorInfo
    {
        public int Size;
        public Box Monitor, Work;
        public uint Flags;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct LastInput { public uint Size, Tick; }

    [StructLayout(LayoutKind.Sequential)]
    private struct GuiThread
    {
        public uint Size, Flags;
        public nint Active, Focus, Capture, MenuOwner, MoveSize, Caret;
        public Box CaretBounds;
    }
    [DllImport("user32.dll")] private static extern bool GetGUIThreadInfo(uint thread, ref GuiThread info);
    public bool IsMoving(nint handle)
    {
        const uint InMoveSize=0x0002;
        var info=new GuiThread { Size=(uint)Marshal.SizeOf<GuiThread>() };
        return GetGUIThreadInfo(0,ref info) && info.MoveSize==handle && (info.Flags & InMoveSize)!=0;
    }

    [DllImport("user32.dll")] private static extern bool GetLastInputInfo(ref LastInput value);
    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(System.Drawing.Point point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window,uint flags);
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    internal static uint Owner(nint hwnd) =>
        hwnd!=0 && GetWindowThreadProcessId(hwnd,out uint pid)!=0 ? pid : 0;
    [DllImport("user32.dll")] private static extern bool IsWindow(nint hwnd);
    public uint? WindowOwner(nint handle)
    {
        uint pid=Owner(handle);
        if (pid!=0) return pid;
        return IsWindow(handle) ? null : 0u;
    }
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Box frame);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint hwnd, out uint colorKey, out byte alpha, out uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int GetClassNameW(nint hwnd,[Out] char[] name,int capacity);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(System.Drawing.Point point, uint flags);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
    private delegate bool MonitorCallback(nint monitor,nint dc,nint rect,nint data);
    [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(nint dc,nint clip,MonitorCallback callback,nint data);
    [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int key, out Box frame, int size);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint hwnd, int key, out int value, int size);

    internal static uint? Age(uint now, uint last)
    {
        uint elapsed = unchecked(now - last);
        // An input timestamp can be slightly in the future. Never infer a long rest from it.
        return elapsed > uint.MaxValue - 60_000 ? null : elapsed;
    }

    internal static bool Eligible(int style, int extended, bool own, bool owned, bool shell,
        bool visible, bool minimized, bool maximized, bool cloaked) =>
        !own && !owned && !shell && visible && !minimized && !maximized && !cloaked &&
        (style & 0x00C00000) == 0x00C00000 && (style & 0x40000000) == 0 &&
        (extended & (0x80 | 0x08000000 | 0x00000008 | 0x00000001)) == 0;

    private static DesktopArea? Measure(nint hwnd, Rect frame = default)
    {
        return Describe(MonitorFromWindow(hwnd, 2), hwnd, frame);
    }

    public DesktopArea? At(Point cursor) =>
        Describe(MonitorFromPoint(new System.Drawing.Point((int)cursor.X,(int)cursor.Y),2), 0, default);

    public DesktopArea? Follow(nint handle)
    {
        var measured = Inspect(handle, GetShellWindow());
        return measured?.Target == handle ? measured : null;
    }

    // Starting from the actual landing handle, inspect only windows above it.
    // Stop without confirming the handle on overflow, stale geometry or a maximized cover.
    public IEnumerable<DesktopArea> Through(DesktopArea target)
    {
        nint shell=GetShellWindow();
        return WindowBand.Read(GetWindow(target.Target,3),h=>GetWindow(h,3),
            h=>Inspect(h,shell),IsZoomed,target.Floor,target);
    }

    public bool HasWindowInventory { get; private set; }
    public bool CanSurveyWindows => true;
    public IEnumerable<DesktopArea> Supports(DesktopArea floor)
    {
        nint shell=GetShellWindow(),first=GetTopWindow(0);
        HasWindowInventory=first!=0 && floor.Work.Width>0 && floor.Work.Height>0 &&
            floor.Dpi>0 && floor.Monitor.Contains(floor.Work);
        return WindowBand.Read(first,h=>GetWindow(h,2),
            h=>Inspect(h,shell),IsZoomed,floor,null);
    }

    private static DesktopArea? Describe(nint monitor, nint hwnd, Rect frame)
    {
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (monitor == 0 || !GetMonitorInfoW(monitor, ref info) ||
            info.Work.Rect.Width < 80 || info.Work.Rect.Height < 80) return null;
        double dpi = GetDpiForMonitor(monitor, 0, out uint x, out _) == 0 && x >= 96 ? x / 96d : 1;
        return new DesktopArea(info.Work.Rect, dpi, frame.Width > 0 ? hwnd : 0, frame, info.Monitor.Rect);
    }

    public bool Available(nint handle)
    {
        try { return Inspect(handle, GetShellWindow())?.Target == handle; }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { return false; }
    }

    // A foreground popup may belong to the shell or another app. Treat it as an occluder
    // only. Never consult titles, window contents or desktop item data here.
    internal static bool PopupStyle(int style, int extended) =>
        (style & 0x00C00000) != 0x00C00000 &&
        ((style & unchecked((int)0x80000000)) != 0 || (extended & 0x88) != 0);

    private static (uint Owner, DesktopArea? Area) StartMenuWindow(nint h)
    {
        int style=GetWindowLongW(h,-16);
        if ((style&0x40000000)!=0 || !PopupStyle(style,GetWindowLongW(h,-20)) ||
            GetWindowThreadProcessId(h,out uint pid)==0 || pid==Environment.ProcessId ||
            WindowExclusions.Blocks(h,pid)) return default;
        var gui=new GuiThread { Size=(uint)Marshal.SizeOf<GuiThread>() };
        if (!GetGUIThreadInfo(0,ref gui) || gui.Active!=h || gui.MoveSize!=0 ||
            gui.MenuOwner!=0 && gui.MenuOwner!=h || !IsWindowVisible(h) || IsIconic(h) || IsZoomed(h) ||
            DwmGetWindowAttribute(h,14,out int cloaked,4)!=0 || cloaked!=0 ||
            DwmGetWindowAttribute(h,9,out Box frame,Marshal.SizeOf<Box>())!=0)
            return (pid,null);
        return Owner(h)==pid ? (pid,Measure(h,frame.Rect)) : default;
    }

    internal static bool FullScreen(Rect frame, Rect monitor, bool maximized) =>
        !maximized && monitor.Width > 0 && monitor.Height > 0 && frame.Contains(monitor);

    private ScreenBlock ForegroundBlock(nint handle)
    {
        if (handle == 0 || handle == GetShellWindow() || !IsWindowVisible(handle) || IsIconic(handle) ||
            GetWindowThreadProcessId(handle, out var pid) == 0 || pid == Environment.ProcessId) return default;
        int style = GetWindowLongW(handle, -16);
        int ext = GetWindowLongW(handle, -20);
        bool popup = PopupStyle(style, ext);
        if (!popup && (style & 0x00C00000) == 0x00C00000) return default;
        // A visual cover is not a shell popup. Keep a captured drag alive.
        var policy=WindowExclusions.Classify(handle,pid,WorkSample(pid));
        if (policy.Game || policy.Excluded || activity==new ActivityKey(handle,pid)) return default;
        if (DwmGetWindowAttribute(handle, 9, out Box frame, Marshal.SizeOf<Box>()) != 0 ||
            frame.Right <= frame.Left || frame.Bottom <= frame.Top)
            return popup ? new(true, null) : default;
        if (!popup || FullMonitor(handle,frame.Rect).HasValue) return default;
        return new ScreenBlock(true,frame.Rect) { PopupId=handle };
    }

    private readonly ForegroundSearch fallback=new();

    private readonly List<CoverWindow> covers=new();
    private readonly WindowPress windowPress=new();
    private bool pointerDown;
    // Only the automatic group asks, once per shared draw. Use this tick's
    // cover census and button sample; never install an input hook or a timer.
    public Point? OpenPointer(double now)
    {
        if (pointerDown || now!=lastCoverTick || !completeCoverList || !DisplayInfoReady || !GetCursorPos(out var p)) return null;
        return new Point(p.X,p.Y);
    }
    public bool DisplayPassClear(Rect area,double now) =>
        lastCoverTick==now && completeCoverList && !PointerBlocked(area);
    public bool PointerBlocked(Rect area)
    {
        // Do not let a rear game block pointer play through an ordinary app.
        // Share the exact visible cuts among all walkers querying this tick.
        if (!DisplayInfoReady) return true;
        bool game=false;
        foreach(var window in covers)
        {
            if(window.Id==coverFront && GameMask.Overlaps(window.Bounds,area))return true;
            if(!window.Priority && !window.Game)continue;
            int count=window.LayerCount;
            for(int k=0;k<count;k++)
            {
                var layer=window.Layer(k);
                if(!GameMask.Overlaps(layer.Bounds,area))continue;
                if(layer.Priority)return true;
                game|=layer.Game;
            }
        }
        if(!game)return false;
        pointerCuts??=GameMask.Protected(covers);
        foreach(var cut in pointerCuts) if(GameMask.Overlaps(cut,area))return true;
        return false;
    }
    private Rect[]? pointerCuts;
    // New input probes share no edge detector, list, deadlines or work
    // sampler with the render clock. Retain the document beneath our menu.
    internal WindowsSource ForInput() => new()
    {
        focus=focus, gallery=gallery, popupHost=popupHost, inputProbe=true
    };
    private bool inputProbe;
    private ActivityKey coverFocus;
    private nint coverFront=>coverFocus.Id;
    private nint clicked;
    private bool completeCoverList;
    internal bool HasCoverOrder=>completeCoverList;
    bool IActivityWindows.CompleteInventory=>completeCoverList;
    private static long coverRead;
    long IActivityWindows.LastObservation=>System.Threading.Volatile.Read(ref coverRead);
    private int coverRevision=-1;
    private double nextCoverList, lastCoverTick=double.NegativeInfinity;

    // Both walkers use this list. Revisit only the foreground and persistent
    // covers between scans, never the whole desktop at 40 Hz.
    internal (IReadOnlyList<CoverWindow> Windows,nint Foreground,nint Clicked) CoverWindows(double now)
    {
        if (coverRevision!=SurfaceRevision)
        {
            coverRevision=SurfaceRevision;
            nextCoverList=0;
        }
        else if (now==lastCoverTick) return (covers,coverFront,clicked);
        lastCoverTick=now;
        pointerCuts=null;
        otherDisplaysRead=false;
        var foreground=ActiveWindow(now);
        clicked=0;
        // VK_LBUTTON / VK_RBUTTON high bit only. No hook, key content, event
        // injection, pointer history or inspection of another app's contents.
        pointerDown=!inputProbe && (GetAsyncKeyState(1)<0 || GetAsyncKeyState(2)<0);
        if (windowPress.Began(pointerDown) && GetCursorPos(out var mouse))
            clicked=GetAncestor(WindowFromPoint(mouse),2); // GA_ROOT
        if (now>=nextCoverList || focus!=coverFocus || clicked!=0 && clicked!=coverFront)
        {
            coverFocus=focus;
            nextCoverList=now+.32;
            covers.Clear();
            var shell=GetShellWindow();
            var h=GetTopWindow(0);
            bool sawFocus=false;
            DisplayInfoReady=true;
            completeCoverList=h!=0;
            for (int n=0; n<WindowBand.MaxHandles && h!=0; n++,h=GetWindow(h,2))
            {
                if (h==shell || !IsWindowVisible(h) || IsIconic(h)) continue;
                var pid=Owner(h);
                if (pid==0) {completeCoverList=false;continue;}
                if (!PermittedOwner(h,pid==Environment.ProcessId)) continue;
                bool active=focus==new ActivityKey(h,pid);
                sawFocus|=active;
                if (ReadCover(h,pid,active && h!=popupHost) is not { } visible) continue;
                covers.Add(visible);
                if (covers.Count==WindowBand.MaxSurfaces) break;
            }
            completeCoverList&=h==0;
            // A long list of floating tools must not push the selected app
            // beyond the scan budget and expose its input region.
            if(!sawFocus && !completeCoverList && foreground!=0 && IsWindowVisible(foreground) &&
                !IsIconic(foreground) && ReadCover(foreground,focus.Owner,foreground!=popupHost) is {} extra)
                covers.Add(extra);
            // Preserve individual exclusions behind the same limit without
            // disturbing the first 64 entries or declaring the list complete.
            if(!completeCoverList)
                foreach(var (id,owner) in WindowExclusions.MissingSelections(covers))
                    if(IsWindowVisible(id) && !IsIconic(id) && ReadCover(id,owner) is {Excluded:true} selection)
                        covers.Add(selection);
        }
        else
        {
            for (int i=covers.Count-1;i>=0;i--)
            {
                var entry=covers[i];
                if (!entry.Game && !entry.Priority && entry.Id!=coverFront) continue;
                if (Owner(entry.Id)==entry.Owner && IsWindowVisible(entry.Id) && !IsIconic(entry.Id) &&
                    ReadCover(entry.Id,entry.Owner,entry.Id!=popupHost &&
                        focus==new ActivityKey(entry.Id,entry.Owner)) is { } live)
                    covers[i]=live;
                else
                {
                    covers.RemoveAt(i);
                    nextCoverList=0;
                }
            }
        }
        return (covers,coverFront,clicked);
    }

    // A click can arrive after a focus or size change but before the next
    // walk tick. Probe just that one HWND before revealing the menu.
    internal Rect? OpeningCover(double now)
    {
        var h=ActiveWindow(now);
        return h!=0 && h!=popupHost && IsWindowVisible(h) && !IsIconic(h) &&
            ReadCover(h,focus.Owner,true) is {Active:true} current ? current.Mask:null;
    }

    private static Rect? FullMonitor(nint handle,Rect frame)
    {
        var monitor=MonitorFromWindow(handle,0);
        var info=new MonitorInfo { Size=Marshal.SizeOf<MonitorInfo>() };
        if (monitor==0 || !GetMonitorInfoW(monitor,ref info) ||
            !CoverWindow.FillsDisplay(frame,info.Work.Rect,info.Monitor.Rect,IsZoomed(handle))) return null;
        return info.Monitor.Rect;
    }

    // GetMonitorInfo for the owning display is the common case. Enumerate
    // other displays only if a frame extends beyond that display, at most
    // once per census. Never copy the owner's IsZoomed flag to a neighbour.
    internal bool DisplayInfoReady {get;private set;}=true;
    private readonly List<(nint Id,Rect Work,Rect Screen)> otherDisplays=new();
    private bool otherDisplaysRead;
    private readonly MonitorCallback collectDisplay;

    private bool CollectDisplay(nint id,nint dc,nint rect,nint data)
    {
        var info=new MonitorInfo {Size=Marshal.SizeOf<MonitorInfo>()};
        if(GetMonitorInfoW(id,ref info)) otherDisplays.Add((id,info.Work.Rect,info.Monitor.Rect));
        else DisplayInfoReady=false;
        return true;
    }

    private CoverWindow IncludeDisplays(CoverWindow window)
    {
        var owner=MonitorFromWindow(window.Id,0);
        if(owner==0)return window; // The frame can be entirely off screen.
        var info=new MonitorInfo {Size=Marshal.SizeOf<MonitorInfo>()};
        if(!GetMonitorInfoW(owner,ref info))
        {
            DisplayInfoReady=false;
            return window;
        }
        var display=info.Monitor.Rect;
        window=window.OnDisplay(info.Work.Rect,display,IsZoomed(window.Id));
        if(display.Contains(window.Bounds))return window;
        if(!otherDisplaysRead)
        {
            otherDisplaysRead=true;
            otherDisplays.Clear();
            if(!EnumDisplayMonitors(0,0,collectDisplay,0) || otherDisplays.Count==0)DisplayInfoReady=false;
        }
        foreach(var other in otherDisplays)
            if(other.Id!=owner)window=window.OnDisplay(other.Work,other.Screen,false);
        return window;
    }

    // Explorer can own both a chosen folder window and the desktop.
    // Never apply its app rule to the wallpaper or the system taskbars.
    private static readonly char[] className=new char[64];
    private static bool MenuSurface(nint handle)
    {
        int length=GetClassNameW(handle,className,className.Length);
        var name=className.AsSpan(0,length);
        return name.SequenceEqual("#32768") || name.SequenceEqual("NotifyIconOverflowWindow") ||
            name.SequenceEqual("Shell_TrayWnd") || name.SequenceEqual("Shell_SecondaryTrayWnd");
    }
    private static bool ShellSurface(nint handle)
    {
        int length=GetClassNameW(handle,className,className.Length);
        var name=className.AsSpan(0,length);
        return name.SequenceEqual("WorkerW") || name.SequenceEqual("Progman") ||
            name.SequenceEqual("Shell_TrayWnd") || name.SequenceEqual("Shell_SecondaryTrayWnd");
    }

    ActivityKey IActivityWindows.CaptureForeground()
    {
        // The pet itself is non-activating. Do not substitute an arbitrary
        // previous window when a menu, the desktop or our gallery has focus.
        var front=GetForegroundWindow();
        return new(front,Owner(front));
    }

    ActivityWindow? IActivityWindows.Probe(ActivityKey key)=>Probe(key,out _);

    public ActivityWindow? Probe(ActivityKey key,out bool replaced)
    {
        otherDisplaysRead=false;
        var h=key.Id;
        replaced=false;
        if(h==0 || key.Owner==0 || key.Owner==Environment.ProcessId)return null;
        var owner=Owner(h);
        replaced=owner!=0 && owner!=key.Owner;
        if(owner!=key.Owner ||
            !IsWindowVisible(h) || IsIconic(h) || h==GetShellWindow() || ShellSurface(h) ||
            MenuSurface(h) || (GetWindowLongW(h,-16)&0x40000000)!=0 ||
            (GetWindowLongW(h,-20)&(0x80|0x08000000))!=0 || GetWindow(h,4)!=0 ||
            ReadCover(h,key.Owner,false,out replaced) is not {} cover || Measure(h,cover.Bounds) is not {} area)
            return null;
        return new(cover,area);
    }

    IReadOnlyList<CoverWindow> IActivityWindows.Inventory(double now)
    {
        // ForInput creates a probe for exactly one event. If this release
        // picks a Maple activity, resolve it from the same protected stack.
        if(inputProbe && double.IsFinite(lastCoverTick)) return covers;
        lastCoverTick=double.NaN;
        nextCoverList=0;
        return CoverWindows(now).Windows;
    }

    bool IHomeSeatProbe.WorkAreaClear(Rect area,double now)=>
        now==lastCoverTick && HomeLayout.SeatClear(area,covers,completeCoverList);

    private double benchSample=double.NaN;
    bool IHomeSeatProbe.HomeSeatClear(Rect seat,double now)
    {
        // A release tests the pointer and several possible seats. Take one
        // fresh snapshot for all of them, never a previous frame's inventory.
        if(now!=benchSample || now!=lastCoverTick || coverRevision!=SurfaceRevision)
        {
            ((IActivityWindows)this).Inventory(now);
            benchSample=now;
        }
        return HomeLayout.SeatClear(seat,covers,completeCoverList && DisplayInfoReady);
    }

    // Do not use the ledge picker here. It erases excluded handles and
    // collapses maximized windows to their floor, losing the visible frame.
    private CoverWindow? ReadCover(nint handle,uint pid,bool active=false) =>
        ReadCover(handle,pid,active,out _);

    private CoverWindow? ReadCover(nint handle,uint pid,bool active,out bool replaced)
    {
        replaced=false;
        if (DwmGetWindowAttribute(handle,14,out int cloaked,4)!=0 || cloaked!=0) return null;
        var policy=WindowExclusions.Classify(handle,pid,WorkSample(pid));
        int ex=GetWindowLongW(handle,-20);
        int style=GetWindowLongW(handle,-16);
        active=active && CoverPolicy.CanFocus(style,ex);
        if (!policy.Game && !policy.Excluded && !active && (ex&0x20)!=0) return null;
        bool needsFullWindow=false;
        if ((ex&0x80000)!=0)
        {
            bool global=GetLayeredWindowAttributes(handle,out _,out byte alpha,out uint flags);
            if (!policy.AcceptLayer(global,alpha,flags,out needsFullWindow,active)) return null;
        }
        if ((DwmGetWindowAttribute(handle,9,out Box frame,Marshal.SizeOf<Box>())!=0 ||
             frame.Right<=frame.Left || frame.Bottom<=frame.Top) &&
            !GetWindowRect(handle,out frame)) return null;
        if (frame.Right<=frame.Left || frame.Bottom<=frame.Top) return null;
        var verified=Owner(handle);
        if (verified!=pid) {replaced=verified!=0;return null;}
        // A regular app can be raised without activating it. This is separate
        // from climbing eligibility, where topmost/nonactivating windows stay out.
        const int noActivateOrTopmost=0x08000000 | 0x00000008;
        bool ordinary=!policy.Game && pid!=Environment.ProcessId &&
            Eligible(style,ex & ~noActivateOrTopmost,false,GetWindow(handle,4)!=0,
                false,true,false,false,false);
        var cover=IncludeDisplays(new(handle,pid,frame.Rect,policy.Game,ordinary,
            Excluded:policy.Excluded,Active:active));
        // A translucent HUD must not masquerade as a maximized app.
        if (needsFullWindow && (!ordinary || (ex&noActivateOrTopmost)!=0 || !cover.Maximized)) return null;
        if ((cover.Maximized || policy.Excluded) && ShellSurface(handle)) return null;
        return cover with {Observed=System.Threading.Interlocked.Increment(ref coverRead)};
    }
    private readonly Func<nint,nint,DesktopArea?> inspect;
    public WindowsSource()
    {
        collectDisplay=CollectDisplay;
        inspect=FrontCandidate;
        rememberWork=kind=>work=kind;
    }
    // Floating tools should mask the edges they obscure, not become the pet's
    // active window. A complete cover also ends the fallback foreground search.
    private DesktopArea? FrontCandidate(nint h,nint shell)
    {
        var area=Inspect(h,shell);
        if(area is not {CoverOnly:true} cover) return area;
        return cover.Frame.Contains(cover.Work) ? cover.Floor : null;
    }
    private DesktopArea? Locate(nint foreground, bool blocked,bool idle)
    {
        if (foreground == 0) { fallback.Reset(); return null; }
        nint shell = GetShellWindow();
        if (!blocked && FrontCandidate(foreground, shell) is { } front)
        {
            fallback.Reset();
            return front;
        }
        return fallback.Locate(foreground,blocked,idle,Environment.TickCount64,shell,
            static ()=>GetTopWindow(0),static h=>GetWindow(h,2),inspect) ?? Measure(foreground);
    }

    private nint gallery;
    public void RegisterGallery(nint handle)
    {
        if(gallery!=handle) fallback.Reset();
        gallery=handle;
        // StateChanged also fires when the same HWND maximizes or restores.
        nextCoverList=0;
        lastCoverTick=focusAt=double.NaN;
    }
    public bool IsGallery(nint handle) => handle!=0 && handle==gallery;
    internal bool PermittedOwner(nint handle, bool own) => !own || IsGallery(handle);

    // Retain only our own supplied handles. No title, process or window
    // inspection is needed to restore the original order of the walkers.
    internal static bool ReadPetOrder(Span<nint> handles)
    {
        nint h=GetTopWindow(0);
        for(int i=0;i<WindowBand.MaxHandles && h!=0;i++,h=GetWindow(h,2))
        {
            int j=handles.IndexOf(h);
            if(j<0)continue;
            (handles[0],handles[j])=(handles[j],handles[0]);
            handles=handles[1..];
            if(handles.IsEmpty)return true;
        }
        return false;
    }

    // Only the settings picker requests this list. Include already excluded
    // windows and maximized apps so that a rule can be changed in either state.
    internal static IEnumerable<(nint Handle, uint Pid, Rect Bounds)> CandidateWindows()
    {
        var source=new WindowsSource();
        nint shell=GetShellWindow(),h=GetTopWindow(0);
        int found=0;
        for(int i=0;i<WindowBand.MaxHandles && h!=0;i++,h=GetWindow(h,2))
        {
            if (source.Inspect(h,shell,true) is not {Target:not 0} area) continue;
            uint pid=Owner(h);
            if (pid==0 || pid==Environment.ProcessId) continue;
            yield return (h,pid,area.Frame);
            if (++found>=WindowBand.MaxSurfaces) yield break;
        }
    }

    private DesktopArea? Inspect(nint h, nint shell, bool picker=false)
    {
        if (!IsWindowVisible(h) || IsIconic(h) || h == shell ||
            GetWindowThreadProcessId(h, out var pid) == 0 || !PermittedOwner(h,pid == Environment.ProcessId)) return null;
        int style = GetWindowLongW(h, -16), ex = GetWindowLongW(h, -20);
        if (DwmGetWindowAttribute(h, 14, out int cloaked, 4) != 0 || cloaked != 0) return null;
        // Reject transparent layered helpers before any maximized-window check.
        // Per-pixel or colour-key alpha cannot establish a boardable full edge.
        bool support=Eligible(style,ex,false,GetWindow(h,4)!=0,false,true,false,false,false);
        const int layered=0x00080000,transparent=0x20;
        if ((ex & layered)!=0)
        {
            bool known=GetLayeredWindowAttributes(h,out _,out byte alpha,out uint flags);
            if (known && (flags & 2)!=0 && alpha<11) return null;
            if (!known || (flags & 1)!=0 || (ex & transparent)!=0) support=false;
        }
        if (!picker && IsZoomed(h)) return Measure(h);
        if (DwmGetWindowAttribute(h,9,out Box frame,Marshal.SizeOf<Box>())!=0 ||
            frame.Right<=frame.Left || frame.Bottom<=frame.Top)
        {
            if (!GetWindowRect(h,out frame) || frame.Right<=frame.Left || frame.Bottom<=frame.Top)
                return support ? Measure(h) : null;
            support=false;
        }
        if (Measure(h,frame.Rect) is not { } area) return null;
        // Keep the rectangle in z-order: exclusion must not expose a rear edge.
        return support && (picker || !area.Frame.Contains(area.Work) && !WindowExclusions.Blocks(h,pid,WorkSample(pid)))
            ? area : area with { Target=0 };
    }

    public Reading Read()
    {
        if (lastRevision!=SurfaceRevision)
        {
            lastRevision=SurfaceRevision;
            fallback.Reset();
        }
        var input = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        uint? idle = GetLastInputInfo(ref input) ? Age(unchecked((uint)Environment.TickCount), input.Tick) : null;
        try
        {
            var foreground = GetForegroundWindow();
            var block = ForegroundBlock(foreground);
            return new(Locate(foreground, block.Present,idle>=Scene.RestAfter), idle, block);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException)
        {
            return new(null, idle);
        }
    }
}
