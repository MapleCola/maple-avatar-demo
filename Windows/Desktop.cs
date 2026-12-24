using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace Avatar;

// Global coordinates are physical pixels, including negative monitor origins.
// The only inputs are window geometry, eligibility flags and session idle age.
internal readonly record struct DesktopArea(Rect Work, double Dpi, nint Target = 0, Rect Frame = default,
    Rect Monitor = default, uint DisplayId = 0)
{
    // WPF Rect comparisons via the default record comparer box values at draw rate.
    public bool Equals(DesktopArea other) => Target==other.Target && Dpi==other.Dpi &&
        Work==other.Work && Frame==other.Frame && Monitor==other.Monitor && DisplayId==other.DisplayId;
    public override int GetHashCode()=>HashCode.Combine(Work,Dpi,Target,Frame,Monitor,DisplayId);
    public DesktopArea Floor => new(Work, Dpi, Monitor: Monitor, DisplayId: DisplayId);
    // A non-empty rectangle without a boarding handle only hides rear surfaces.
    public bool CoverOnly => Target==0 && Frame.Width>0 && Frame.Height>0;
    // Tiny auto-hide reveal strips and side/top taskbars are not bottom seating space.
    public double BottomSpace => Monitor.Contains(Work) && Monitor.Bottom - Work.Bottom >= Math.Ceiling(4 * Dpi)
        ? Monitor.Bottom - Work.Bottom : 0;
}

internal readonly record struct ScreenBlock(bool Present, Rect? Bounds)
{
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
    private void Tick(object? sender, EventArgs args) => Draw?.Invoke(MeetingSpace.Clock);
}

internal interface IEnvironmentSource
{
    Reading Read();
    bool IsMoving(nint handle) => false;
    DesktopArea? Display(uint id) => null;
}

internal interface IGallerySource
{
    bool IsGallery(nint handle);
}

internal sealed class Scene(IEnvironmentSource source)
{
    public DrawClock Clock { get; } = new();
    public bool IsGallery(nint handle) => handle!=0 && source is IGallerySource registry && registry.IsGallery(handle);
    public bool CanExplore => source is IDropSource;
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
    private readonly List<DesktopArea> candidates=new(8);
    private double sampled=-1, expires;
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
    public SurveyScope Survey(DesktopArea floor)
    {
        // Share only speculative surveys. Drop placement, final validation and
        // attached surfaces always query fresh data through the source.
        if (sampled>=0 && sampled<expires && floor==surveyed)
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
        expires=sampled+(emptyStreak==0?.32:emptyStreak*3);
        surveyed=floor;
        snapshot=list;
        return new(this);
    }
    public IEnumerable<DesktopArea> Supports(DesktopArea floor) =>
        snapshot!=null && floor==surveyed ? snapshot :
        source is IDropSource targets ? targets.Supports(floor) :
        Area is { Target: not 0 } ledge ? new[] { ledge } : Array.Empty<DesktopArea>();
    public IEnumerable<DesktopArea> Through(DesktopArea target) =>
        source is IDropSource targets ? targets.Through(target) : Supports(target.Floor);
    public DesktopArea? Follow(nint handle) =>
        source is IDropSource targets ? targets.Follow(handle) :
        Area is { } current && current.Target == handle ? current : null;
    public ScreenBlock Block { get; private set; }
    public bool Available(nint handle) => handle == 0 || source is ILedgeProbe probe && probe.Available(handle);
    public const uint RestAfter = 60_000;
    private double quietSince, nextRead, changedAt, lastIdleRead = double.NegativeInfinity;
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
        if (!force && now < nextRead) return;
        sampled=now;
        var reading = source.Read();
        TrackWindow(reading.Area);
        Front=reading.Area;
        bool changed=reading.Block!=Block || reading.Area!=Area;
        if(changed) Invalidate();
        bool wasIdle=Resting;
        Block = reading.Block;
        if (reading.IdleMs is { } ms)
        {
            Resting = ms >= RestAfter;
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
        if (current.Target != 0 && source is ILedgeProbe && !Available(current.Target))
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

internal sealed class WindowsSource : IEnvironmentSource, ILedgeProbe, IDropSource, IGallerySource
{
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
    [DllImport("user32.dll")] private static extern nint GetShellWindow();
    [DllImport("user32.dll")] private static extern nint GetTopWindow(nint hwnd);
    [DllImport("user32.dll")] private static extern nint GetWindow(nint hwnd, uint command);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32.dll")] private static extern int GetWindowLongW(nint hwnd, int index);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint hwnd, out Box frame);
    [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(nint hwnd, out uint colorKey, out byte alpha, out uint flags);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint hwnd);
    [DllImport("user32.dll")] private static extern nint MonitorFromPoint(System.Drawing.Point point, uint flags);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint hwnd, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfoW(nint monitor, ref MonitorInfo info);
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

    public IEnumerable<DesktopArea> Supports(DesktopArea floor)
    {
        nint shell=GetShellWindow();
        return WindowBand.Read(GetTopWindow(0),h=>GetWindow(h,2),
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
    // only. Neither process names, titles, window contents nor desktop item data are read.
    internal static bool PopupStyle(int style, int extended) =>
        (style & 0x00C00000) != 0x00C00000 &&
        ((style & unchecked((int)0x80000000)) != 0 || (extended & 0x88) != 0);

    internal static bool FullScreen(Rect frame, Rect monitor, bool maximized) =>
        !maximized && monitor.Width > 0 && monitor.Height > 0 && frame.Contains(monitor);

    private static ScreenBlock ForegroundBlock(nint handle)
    {
        if (handle == 0 || handle == GetShellWindow() || !IsWindowVisible(handle) || IsIconic(handle) ||
            GetWindowThreadProcessId(handle, out var pid) == 0 || pid == Environment.ProcessId) return default;
        int style = GetWindowLongW(handle, -16);
        int ext = GetWindowLongW(handle, -20);
        bool popup = PopupStyle(style, ext);
        if (!popup && (style & 0x00C00000) == 0x00C00000) return default;
        if (DwmGetWindowAttribute(handle, 9, out Box frame, Marshal.SizeOf<Box>()) != 0 ||
            frame.Right <= frame.Left || frame.Bottom <= frame.Top)
            return popup ? new(true, null) : default;
        if (popup) return new(true, frame.Rect);
        return Measure(handle) is { } area && FullScreen(frame.Rect, area.Monitor, IsZoomed(handle))
            ? new(true, frame.Rect) : default;
    }

    private readonly ForegroundSearch fallback=new();
    private readonly Func<nint,nint,DesktopArea?> inspect;
    public WindowsSource() => inspect=FrontCandidate;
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
    }
    public bool IsGallery(nint handle) => handle!=0 && handle==gallery;
    internal bool PermittedOwner(nint handle, bool own) => !own || IsGallery(handle);

    private DesktopArea? Inspect(nint h, nint shell)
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
        if (IsZoomed(h)) return Measure(h);
        if (DwmGetWindowAttribute(h,9,out Box frame,Marshal.SizeOf<Box>())!=0 ||
            frame.Right<=frame.Left || frame.Bottom<=frame.Top)
        {
            if (!GetWindowRect(h,out frame) || frame.Right<=frame.Left || frame.Bottom<=frame.Top)
                return support ? Measure(h) : null;
            support=false;
        }
        if (Measure(h,frame.Rect) is not { } area) return null;
        return support && !area.Frame.Contains(area.Work) ? area : area with { Target=0 };
    }

    public Reading Read()
    {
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
