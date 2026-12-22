using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;

namespace Avatar;

internal sealed class WalkWindow : Window, IWalkSurface, IRestSurface
{
    private const int ExtendedStyle = -20;
    internal const int PassThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    internal static extern int GetStyle(IntPtr window, int index = ExtendedStyle);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    internal static extern int SetStyle(IntPtr window, int index, int style);

    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(nint hwnd, nint order, int x, int y, int width, int height, uint flags);

    private Frame[] frames;
    private readonly Canvas canvas = new() { ClipToBounds = true };
    private readonly ClimbGuide guide = new();
    private readonly Image sprite = new() { Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform flip = new();
    private readonly WalkMotion driver;
    private readonly SeatOrder seatOrder = new();
    private RectangleGeometry? clipHost, clipCut;
    private CombinedGeometry? visiblePart;
    private bool subscribed;
    private SpriteLayout? painted;
    private readonly int[] hitPixel = new int[1];
    private HwndSource? source;
    private Slot? air;
    private Action<bool>? setAir;
    private bool wantsAir;
    public void BindFlight(Slot slot, Action<bool> callback) { air = slot; setAir = callback; }
    private readonly Scene scene;
    private readonly WalkCycle cycle;
    private readonly Rect bounds;
    private RestFrames? rest;
    private Action<bool>? setRest;
    private WalkTrack path;
    private nint hwnd;
    private double dpi, last;
    private int lastX = int.MinValue, lastY = int.MinValue;
    private Walker? actor;
    private Homework? homework;
    private TaskBadge? badge;
    private BadgeOverlay? badgeHost;
    private Size previousSize;
    private Point spriteOffset = new(double.NaN, double.NaN);
    public void BindHomework(Homework tracker)
    {
        homework = tracker;
        tracker.Changed += BadgeChanged;
        BadgeChanged();
    }
    private void BadgeChanged()
    {
        if (closed || homework == null) return;
        if (badge == null && homework.Enabled)
        {
            badge = new TaskBadge();
        }
        badge?.Update(homework);
    }
    private bool resize, closed;
    private readonly int lane;
    internal Pose Current { get; private set; }
    internal double DrawnContactY => PointToScreen(new Point(0, Canvas.GetTop(sprite) + 200 * path.Scale / dpi)).Y;
    internal bool Suppressed => canvas.Opacity == 0 || canvas.Clip != null;
    internal bool PaintedSeat { get; private set; }
    internal double SourceScale => path.Scale;
    internal TravelMode Travel { get; private set; }
    internal bool Released => closed && painted == null && source == null && !subscribed && setAir == null && air == null && actor == null && rest == null &&
        setRest == null && homework == null && badge == null && badgeHost==null && !gesture.Pressed && sprite.Source == null && frames.Length == 0 && hwnd == 0;

    public void Bind(Walker walker)
    {
        actor = walker;
        walker.Interactive += SetInteractive;
        walker.Space.ModeChanged += RefreshInput;
    }

    internal static int InputStyle(int style, bool move) =>
        (move ? style & ~PassThrough : style | PassThrough) | ToolWindow | NoActivate;

    private readonly DirectDrag gesture=new();
    private bool accepting;
    private void SetInteractive(bool move)
    {
        if (closed) return;
        if (!move)
        {
            driver.Release();
            CancelPress();
        }
        RefreshInput();
    }

    private void RefreshInput()
    {
        if (closed || hwnd==0) return;
        bool active=actor!=null && (actor.Space.IsHeld(actor) ||
            painted.HasValue && DirectDrag.Available(actor));
        if (accepting==active) return;
        SetStyle(hwnd,ExtendedStyle,InputStyle(GetStyle(hwnd),active));
        if (((GetStyle(hwnd)&PassThrough)==0)!=active) return;
        accepting=IsHitTestVisible=active;
        Cursor=active ? Cursors.SizeAll : null;
    }

    private Point Physical(MouseEventArgs args) => PointToScreen(args.GetPosition(this));

    private bool HasPixel(Point pointer) =>
        painted is { } drawing && actor!=null && DirectDrag.Available(actor) &&
        DirectDrag.Hits(drawing,pointer,path.Scale,Current.Right,actor.Badge,hitPixel);

    private IntPtr HitTestOverlay(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message==0x1f) CancelPress(); // WM_CANCELMODE
        if (message==0x21 && accepting) // WM_MOUSEACTIVATE
        {
            handled=true;
            return new IntPtr(3); // MA_NOACTIVATE
        }
        if (message!=0x84 || IsMouseCaptured) return IntPtr.Zero;
        long packed=l.ToInt64();
        var pointer=new Point(unchecked((short)packed),unchecked((short)(packed>>16)));
        if (accepting && HasPixel(pointer)) return IntPtr.Zero;
        handled=true;
        return new IntPtr(-1);
    }

    private void CancelPress()
    {
        if (actor!=null) gesture.End(actor,driver);
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (actor==null || !accepting || painted is not { } drawing ||
            !gesture.Press(actor,Physical(e),drawing,path.Scale,Current,dpi,MeetingSpace.Clock,hitPixel)) return;
        if (!CaptureMouse()) CancelPress();
        e.Handled=true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (actor==null || !IsMouseCaptured || !gesture.Pressed) return;
        if (e.LeftButton!=MouseButtonState.Pressed)
        {
            if (actor.Space.IsHeld(actor)) driver.Move(Physical(e));
            CancelPress();
        }
        else if (!gesture.Track(actor,driver,Physical(e),MeetingSpace.Clock)) CancelPress();
        e.Handled=true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (actor==null || !IsMouseCaptured || !gesture.Pressed) return;
        gesture.Track(actor,driver,Physical(e),MeetingSpace.Clock);
        CancelPress();
        e.Handled=true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        if (!gesture.Pressed) return;
        CancelPress();
        e.Handled=true;
    }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (actor!=null) gesture.End(actor,driver);
    }

    // Non-activating HWNDs may receive fewer moves outside the client area.
    // Only sample the pointer during our own capture, using the existing draw clock.
    private void UpdatePress(double now)
    {
        if (actor==null || !gesture.Pressed) return;
        if (!IsMouseCaptured || !gesture.Valid(actor,now)) { CancelPress(); return; }
        var pointer=PointToScreen(Mouse.GetPosition(this));
        if (Mouse.LeftButton!=MouseButtonState.Pressed)
        {
            // The render clock may see the release before WPF delivers MouseUp.
            if (actor.Space.IsHeld(actor)) driver.Move(pointer);
            CancelPress();
        }
        else if (!gesture.Track(actor,driver,pointer,now)) CancelPress();
    }

    public void Bind(RestFrames stack, Action<bool> callback)
    {
        rest = stack;
        setRest = callback;
    }

    public WalkWindow(Frame[] frames, int lane = 0, Scene? scene = null)
    {
        this.lane = lane;
        this.frames = frames;
        this.scene = scene ?? new Scene(new WindowsSource());
        cycle = new WalkCycle(lane);
        bounds = Frame.Union(frames);
        driver = new WalkMotion(bounds, lane);
        Width = Height = 1;
        Title = "아바타 산책";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        Content = canvas;
        canvas.Children.Add(guide);
        canvas.Children.Add(sprite);
        sprite.RenderTransform = flip;
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.NearestNeighbor);
        SourceInitialized += (_, _) =>
        {
            var handle = hwnd = new WindowInteropHelper(this).Handle;
            source = HwndSource.FromHwnd(handle);
            source?.AddHook(HitTestOverlay);
            int flags = PassThrough | ToolWindow | NoActivate;
            SetStyle(handle, ExtendedStyle, GetStyle(handle) | flags);
            if ((GetStyle(handle) & flags) != flags)
                throw new LoadError("산책 창의 클릭 통과 설정에 실패했습니다.");
            UpdatePosition(MeetingSpace.Clock);
        };
        DpiChanged += (_, _) => resize = true;
        Loaded += (_, _) =>
        {
            if (closed || subscribed) return;
            resize = true;
            UpdatePosition(MeetingSpace.Clock);
            subscribed = true;
            this.scene.Clock.Add(UpdatePosition);
        };
        Closed += (_, _) =>
        {
            closed = true;
            CancelPress();
            if (source is { IsDisposed: false }) source.RemoveHook(HitTestOverlay);
            source = null;
            painted = null;
            if (subscribed) this.scene.Clock.Remove(UpdatePosition);
            subscribed = false;
            air = null;
            setAir = null;
            if (actor != null)
            {
                actor.Interactive -= SetInteractive;
                actor.Space.ModeChanged -= RefreshInput;
            }
            actor = null;
            if (homework != null) homework.Changed -= BadgeChanged;
            homework = null;
            badgeHost?.Dispose();
            badgeHost=null;
            badge = null;
            guide.Update(null,Rect.Empty,1,1);
            sprite.Source = null;
            canvas.Clip = null;
            visiblePart = null;
            clipHost = clipCut = null;
            this.frames = Array.Empty<Frame>();
            rest = null;
            setRest = null;
            hwnd = 0;
        };
    }

    // Used only by the legacy standalone desktop probe without a PetSession.
    private WalkResult Preview(DesktopArea area, WalkStep step)
    {
        var track = WalkTrack.Place(area, bounds, lane, out _);
        var action = new Performance(track.Left + track.Width / 2 + track.Distance * step.Pose.Progress, 0, step.Pose, step.Extra);
        return new(track, action, new TransitPoint(default, action.Center, track.Top + track.AnchorY, TravelMode.Walking, 0), false, step.Seated);
    }

    private void ApplyOcclusion(Occlusion mask, Rect host, double device)
    {
        if (canvas.Opacity != (mask.Full ? 0 : 1)) canvas.Opacity = mask.Full ? 0 : 1;
        if (mask.Full || mask.Cut.IsEmpty)
        {
            if (canvas.Clip != null) canvas.Clip = null;
            return;
        }
        clipHost ??= new RectangleGeometry();
        clipCut ??= new RectangleGeometry();
        visiblePart ??= new CombinedGeometry(GeometryCombineMode.Exclude, clipHost, clipCut);
        var outer = new Rect(0, 0, host.Width / device, host.Height / device);
        var inner = new Rect((mask.Cut.Left - host.Left) / device, (mask.Cut.Top - host.Top) / device,
            mask.Cut.Width / device, mask.Cut.Height / device);
        if (clipHost.Rect != outer) clipHost.Rect = outer;
        if (clipCut.Rect != inner) clipCut.Rect = inner;
        if (canvas.Clip != visiblePart) canvas.Clip = visiblePart;
    }

    private void UpdatePosition(double now)
    {
        if (closed || hwnd == 0) return;
        UpdatePress(now);
        scene.Update(now);
        var area = scene.Area;
        if (area == null)
        {
            var work = SystemParameters.WorkArea;
            double factor = VisualTreeHelper.GetDpi(this).DpiScaleX;
            work.Scale(factor, factor);
            area = new DesktopArea(work, factor);
        }
        bool idle = scene.Resting;
        bool returned = !idle && cycle.Resting;
        if (idle != cycle.Resting)
        {
            setRest?.Invoke(idle);
            scene.Clock.Throttle(idle);
        }
        double dt = last == 0 ? 0 : MotionV4.Delta(now - last);
        last = now;
        var step = cycle.Advance(dt, idle, rest,actor?.Tempo.Scale??1);
        var areaValue = area.Value;
        var result = actor != null
            ? driver.Advance(scene, areaValue, actor, step, idle, returned, dt, now)
            : Preview(areaValue, step);
        if (actor != null) areaValue = driver.DisplayArea;
        if (result.AirFrame != wantsAir)
        {
            wantsAir = result.AirFrame;
            setAir?.Invoke(wantsAir);
        }
        var performance = result.Action;
        bool layout = path != result.Path;
        path = result.Path;
        double device = VisualTreeHelper.GetDpi(this).DpiScaleX;
        Current = performance.Pose;
        var extra = result.Picture(air?.Frame);
        var drawing = SpriteLayout.Plan(areaValue, result, frames[Current.Index], extra);
        PaintedSeat = drawing.Seated;
        Travel = result.Foot.Mode;
        var chosen = drawing.Image;
        var original = drawing.Box;
        var placed = new BadgePlan(original, Rect.Empty);
        if (actor != null)
        {
            // Reserve the entire opaque envelope, including weapons and the highest alternate pose.
            double top = drawing.ContactY - (200 - Math.Min(bounds.Top, chosen.Bounds.Y)) * path.Scale;
            actor.Body = new Rect(original.X, Math.Floor(top), original.Width, Math.Max(1, original.Bottom - Math.Floor(top)));
            if (badge != null && !actor.Space.Moving && badge.ContentSize.Width > 0)
            {
                var neighbor = actor.Space.Other(actor);
                placed = BadgePlan.Place(areaValue.Work, original, actor.Body, badge.ContentSize,
                    areaValue.Dpi, lane, neighbor?.Body ?? Rect.Empty, neighbor?.Badge ?? Rect.Empty);
            }
        }
        var climbing=scene.Block.BlocksTravel(areaValue.Work) ? null : result.Climbing;
        var host = GuideLayout.View(climbing,original,areaValue.Work,path.Scale);
        // The badge and transparent walking envelope must not decide visibility of the body.
        var mask = Occlusion.For(scene.Block, drawing.Ink, placed.Badge);
        if (mask.HideBadge) placed = placed with { Badge = Rect.Empty };
        bool raise = seatOrder.Enter(idle || result.Sitting, drawing.OverBottom, scene.Block.Present, actor?.Space.Moving == true);
        if (actor != null)
        {
            actor.Badge = placed.Badge;
            actor.Occluded = mask.BodyHit;
            if (gesture.Pressed && (mask.BodyHit || !gesture.Valid(actor,now))) CancelPress();
        }
        guide.Update(climbing,host,path.Scale,device);
        ApplyOcclusion(mask,host,device);
        if (badge!=null && IsLoaded && !placed.Badge.IsEmpty && !mask.Full)
            (badgeHost??=new BadgeOverlay(this,badge)).Place(placed.Badge);
        else badgeHost?.Conceal();
        if (mask.Full)
        {
            painted = null;
            RefreshInput();
            driver.ForgetDrawing();
            return;
        }
        if (previousSize != host.Size || dpi != device)
        {
            previousSize = host.Size;
            Width = host.Width / device;
            Height = host.Height / device;
            resize = true;
        }
        int x = (int)host.Left;
        int y = (int)host.Top;
        if (raise || resize || x != lastX || y != lastY)
        {
            bool size = resize;
            resize = false;
            // SWP_NOACTIVATE | SWP_NOOWNERZORDER. Preserve Z order except on safe seat entry.
            const uint NoZOrder = 0x0004u, NoActivateWindow = 0x0010u, NoOwnerZOrder = 0x0200u;
            if (SetWindowPos(hwnd, raise ? new IntPtr(-1) : IntPtr.Zero, x, y, (int)host.Width, (int)host.Height,
                (raise ? 0u : NoZOrder) | NoActivateWindow | NoOwnerZOrder | (size ? 0u : 1u)))
            { lastX = x; lastY = y; }
            else resize = true;
        }

        if (!resize && actor != null)
            driver.RecordDrawing(drawing.Center, drawing.ContactY);
        painted = drawing;
        RefreshInput();
        var bitmap = actor is { ReuseImages:true } && !idle
            ? actor.Images.Show(chosen) : chosen.Image;
        if (sprite.Source != bitmap) sprite.Source = bitmap;
        double direction = Current.Right ? -1 : 1;
        if (flip.ScaleX != direction) flip.ScaleX = direction;
        var relative = drawing.Origin(host,path.Scale,device);
        if (!layout && dpi == device && spriteOffset == relative) return;
        spriteOffset = relative;
        dpi = device;
        sprite.Width = sprite.Height = 300 * path.Scale / dpi;
        Canvas.SetLeft(sprite, relative.X);
        Canvas.SetTop(sprite, relative.Y);
    }
}
