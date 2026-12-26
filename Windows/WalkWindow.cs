using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;

namespace Avatar;

internal sealed partial class WalkWindow : Window, IWalkSurface, IRestSurface
{
    private const int ExtendedStyle = -20;
    internal const int PassThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    internal static extern int GetStyle(IntPtr window, int index = ExtendedStyle);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    internal static extern int SetStyle(IntPtr window, int index, int style);

    [DllImport("user32.dll")]
    internal static extern bool SetWindowPos(nint hwnd, nint order, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    internal static extern bool GetCursorPos(out System.Drawing.Point point);

    private Frame[] frames;
    private readonly Canvas canvas = new() { ClipToBounds = true };
    private readonly ClimbGuide guide = new();
    private readonly Image sprite = new() { Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform flip = new();
    private readonly WalkMotion driver;
    private readonly SeatOrder seatOrder = new();
    private readonly WindowMask clip=new();
    private readonly WindowPassage passage=new();
    private Rect[] windowCuts=[];
    // Global physical rectangles, before WindowMask clips them to the sprite.
    internal Rect[] MenuCuts {get;private set;}=[];
    internal Rect? ActiveFrame {get;private set;}
    private Point menuAnchor;
    private bool covered;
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
    private PetSession? session;
    private PetMenu? menu;
    private Size previousSize;
    private Point spriteOffset = new(double.NaN, double.NaN);
    public void BindSession(PetSession pet) => session = pet;
    private bool resize, closed;
    private readonly int lane;
    internal Pose Current { get; private set; }
    internal double DrawnContactY => PointToScreen(new Point(0, Canvas.GetTop(sprite) + 200 * path.Scale / dpi)).Y;
    internal bool Suppressed => canvas.Opacity == 0 || canvas.Clip != null;
    internal bool PaintedSeat { get; private set; }
    internal double SourceScale => path.Scale;
    internal TravelMode Travel { get; private set; }
    internal bool Released => closed && painted == null && source == null && !subscribed && layers==null && setAir == null && air == null && actor == null && rest == null &&
        setRest == null && session == null && menu == null && !gesture.Pressed && sprite.Source == null && frames.Length == 0 && hwnd == 0;

    public void Bind(Walker walker)
    {
        actor = walker;
        walker.Interactive += SetInteractive;
        walker.Space.ModeChanged += RefreshInput;
    }

    internal static int InputStyle(int style, bool move) =>
        (move ? style & ~PassThrough : style | PassThrough) | ToolWindow | NoActivate;

    private readonly DirectDrag gesture;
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
        if (menu != null && (!menu.FollowsPet || actor?.Space.DirectDrag != true))
            menu.Dismiss(false);
        bool active=actor!=null && (actor.Space.IsHeld(actor) || IsMouseCaptured ||
            !covered && painted.HasValue && DirectDrag.CanPress(actor));
        // Opaque pixels in a layered window can intercept another process
        // even after HTTRANSPARENT. Make the bubble click-through at the OS
        // level too. Keep capture, and never disarm a distant body in advance.
        if (active && !IsMouseCaptured && !actor!.Space.IsHeld(actor) && painted is {} art)
        {
            // The tall, narrow guide shares the body HWND. OS clicks on
            // its exposed rope must still reach the window underneath.
            bool hanging=actor.InHome && guide.Visibility==Visibility.Visible;
            if (hanging || art.Decorated)
                active=GetCursorPos(out var cursor) && (hanging ? HasPixel(new Point(cursor.X,cursor.Y)):
                    !art.OverDecoration(new Point(cursor.X,cursor.Y)));
        }
        var pointer=active ? !actor!.DragWindow.HasValue && !actor.Space.IsHeld(actor) ? Cursors.Hand : Cursors.SizeAll : null;
        if (accepting==active)
        {
            if(Cursor!=pointer) Cursor=pointer;
            return;
        }
        SetStyle(hwnd,ExtendedStyle,InputStyle(GetStyle(hwnd),active));
        if (((GetStyle(hwnd)&PassThrough)==0)!=active) return;
        accepting=IsHitTestVisible=active;
        Cursor=pointer;
    }

    private Point Physical(MouseEventArgs args) => PointToScreen(args.GetPosition(this));

    private bool HasPixel(Point pointer) =>
        painted is { } drawing && actor!=null && DirectDrag.CanPress(actor) &&
        !GameMask.PassThrough(windowCuts,pointer,IsMouseCaptured) &&
        DirectDrag.Hits(drawing,pointer,path.Scale,Current.Right,hitPixel);

    private IntPtr HitTestOverlay(IntPtr handle, int message, IntPtr w, IntPtr l, ref bool handled)
    {
        if (message==0x1f || message==0x7e && gesture.Pressed &&
            actor!=null && !actor.Space.IsHeld(actor)) CancelPress(); // WM_CANCELMODE / WM_DISPLAYCHANGE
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

    private bool CanBeginInput(Point pointer) =>
        !covered && !IsMouseCaptured && !gesture.Pressed && !GameMask.Covers(windowCuts,pointer);

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (closed || !IsVisible || actor==null || !accepting || painted is not { } drawing) return;
        var pointer=Physical(e);
        if (!CanBeginInput(pointer) || !ReadProtection(pointer,actor.InHome,InputKind.Press,out _,out _,out _) ||
            !gesture.Press(actor,pointer,drawing,path.Scale,Current,dpi,MeetingSpace.Clock,hitPixel)) return;
        if (!CaptureMouse()) CancelPress();
        e.Handled=true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (actor==null || !IsMouseCaptured || !gesture.Pressed) return;
        if (e.LeftButton!=MouseButtonState.Pressed)
        {
            gesture.Finish(actor,driver,scene,Physical(e),MeetingSpace.Clock);
            CancelPress();
        }
        else if (!gesture.Track(actor,driver,Physical(e),MeetingSpace.Clock)) CancelPress();
        e.Handled=true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (actor==null || !IsMouseCaptured || !gesture.Pressed) return;
        gesture.Finish(actor,driver,scene,Physical(e),MeetingSpace.Clock);
        CancelPress();
        e.Handled=true;
    }

    protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseRightButtonDown(e);
        // Right-click during a press keeps its older, cancel-only meaning.
        if (gesture.Pressed || IsMouseCaptured)
        {
            CancelPress();
            e.Handled = true;
            return;
        }
        if (closed || !IsVisible || !accepting || session == null || menu != null || painted is not { } drawing) return;
        var pointer = Physical(e);
        var target = session;
        if (!HasPixel(pointer) || !CanBeginInput(pointer) ||
            !ReadProtection(pointer,target.Actor.InHome,InputKind.OpenMenu,out var candidate,out var opening,out _)) return;
        if (!target.OpenMenu(false)) return;
        menuAnchor=pointer;
        e.Handled = true;
        try
        {
            var panel = menu = new PetMenu(this, target, pointer, drawing.Ink, candidate, opening);
            panel.Closed += (_, _) => { if (menu == panel) menu = null; };
            panel.Show();
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            menu?.Dismiss(false);
            menu = null;
            target.CloseMenu(false);
        }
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
            gesture.Finish(actor,driver,scene,pointer,now);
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
        gesture=new(this.scene,TapClear);
        cycle = new WalkCycle(lane);
        bounds = Frame.Union(frames);
        driver = new WalkMotion(bounds, lane);
        Width = Height = 1;
        Title = "메이플 파트너";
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
        IsVisibleChanged += (_,_)=>layers?.VisibilityChanged(this);
        Loaded += (_, _) =>
        {
            if (closed || subscribed) return;
            resize = true;
            UpdatePosition(MeetingSpace.Clock);
            subscribed = true;
            this.scene.Clock.Add(UpdatePosition);
            this.scene.Clock.Drawn+=CheckBubbles;
            if(actor!=null)layers=LayerGroup.Join(this,actor.Space);
        };
        Closing += (_, _) => menu?.Dismiss(false);
        Closed += (_, _) =>
        {
            closed = true;
            CancelPress();
            if (source is { IsDisposed: false }) source.RemoveHook(HitTestOverlay);
            source = null;
            painted = null;
            layers?.Remove(this);
            layers=null;
            if (subscribed)
            {
                this.scene.Clock.Remove(UpdatePosition);
                this.scene.Clock.Drawn-=CheckBubbles;
            }
            subscribed = false;
            air = null;
            setAir = null;
            if (actor != null)
            {
                actor.PassingBehind = false;
                actor.Interactive -= SetInteractive;
                actor.Space.ModeChanged -= RefreshInput;
                if (!this.scene.Clock.Running) DesktopActivities.CloseHome(actor.Space.Plan);
            }
            actor = null;
            session?.CloseMenu(false);
            session = null;
            menu = null;
            guide.Update(null,Rect.Empty,1,1);
            sprite.Source = null;
            clip.Clear(canvas);
            windowCuts=[];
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

    // A later lane may move into the picture or lose a hand this tick.
    // Withdraw only the decoration before WPF commits the shared frame.
    private void CheckBubbles(double now)
    {
        if(painted is not {Decorated:true} drawing)return;
        if(DeviceEmoji.IsHand(drawing.Image.Feeling)) {
            if(actor!=null && actor.Space.RoundFor(actor)?.BothConfirmed(now)==true)return;
        }
        else if(layers?.CoversNeighbour(this,drawing)!=true)
        {
            if(actor==null || drawing.Image.DreamArt<0 && !actor.Thought.ShowingReply)return;
            bool visible=!covered && !resize && IsVisible;
            var cloud=drawing.DecorationPixels(path.Scale,Current.Right);
            foreach(var cut in windowCuts)
                if(GameMask.Overlaps(cut,cloud) || GameMask.Overlaps(cut,drawing.Ink)){visible=false;break;}
            if(visible)actor.Thought.ConfirmDream(actor,drawing.Image,now);
            if(visible || !actor.Thought.ShowingReply)return;
        }
        if(actor!=null)actor.Thought.WithdrawReply(actor);
        var body=drawing.Image.Body;
        painted=drawing with {Image=body};
        sprite.Source=body.Image;
        RefreshInput();
    }

    private void UpdatePosition(double now)
    {
        if (closed || hwnd == 0) return;
        UpdatePress(now);
        var activity=actor==null ? null : DesktopActivities.Update(actor.Space.Plan,scene,now);
        scene.Update(now);
        var area = scene.Area;
        if (area == null)
        {
            var work = SystemParameters.WorkArea;
            double factor = VisualTreeHelper.GetDpi(this).DpiScaleX;
            work.Scale(factor, factor);
            area = new DesktopArea(work, factor);
        }
        // Publish the displayed room before the first walker can choose a seat.
        // Use each pet's last actual monitor rather than a newly focused app.
        var observed=scene.CoverWindows(now);
        if(actor!=null)activity?.ObserveTarget(actor.Space.Plan,observed.Windows,scene.ActivitySource?.HasCoverOrder==true,now);
        var windows=activity?.WithTarget(observed.Windows,now) ?? observed.Windows;
        Rect[]? indoorCuts=null;
        if(activity!=null && actor!=null)
        {
            var floor=actor.Ready && driver.DisplayArea.Dpi>0 ? driver.DisplayArea.Floor : area.Value.Floor;
            indoorCuts=activity.DrawHome(actor,floor,scene.Block,windows,now);
        }
        else if(actor!=null)actor.Space.Plan.HomeScreen=Rect.Empty;
        bool idle = scene.Resting;
        bool returned = !idle && cycle.Resting;
        if (idle != cycle.Resting) scene.Clock.Throttle(idle);
        var lifestyle=actor?.Options.Lifestyle ?? Intensity.Auto;
        bool showRest=lifestyle!=Intensity.Off &&
            (idle || actor?.InHome==true || actor?.Space.Plan.Mode is DayMode.Video or DayMode.Work or DayMode.Rest);
        if (rest?.Active!=showRest) setRest?.Invoke(showRest);
        double dt = last == 0 ? 0 : MotionV4.Delta(now - last);
        last = now;
        var step = cycle.Advance(dt, idle, rest,actor?.Tempo.Scale??1,lifestyle,scene.Dozing,actor?.LastSitting==true);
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
        ActiveFrame=DesktopActivities.ActiveFrame(windows);
        var drawing = SpriteLayout.Plan(areaValue, result, frames[Current.Index], extra,
            actor:actor,now:now,block:scene.Block,foreground:ActiveFrame);
        PaintedSeat = drawing.Seated;
        Travel = result.Foot.Mode;
        var chosen = drawing.Image;
        var original = drawing.Box;
        var climbing=scene.Block.BlocksTravel(areaValue.Work) ? null : result.Climbing;
        var host = GuideLayout.View(climbing,original,areaValue.Work,path.Scale);
        bool ridesPopup=result.OnPopup || result.Foot.Mode==TravelMode.Held && gesture.FromPopup(scene.Block.PopupId);
        var mask=Occlusion.For(ridesPopup ? default : scene.Block,drawing.Ink);
        bool held=gesture.Pressed || IsMouseCaptured || result.Foot.Mode==TravelMode.Held;
        PassageRoom? room=null;
        if (actor is { Ready:true, InTransit:false })
        {
            var route=actor.Route;
            double radius=Math.Max(drawing.Center-drawing.Ink.Left,drawing.Ink.Right-drawing.Center);
            room=new(route.Clamp(route.Left)+radius,route.Clamp(route.Right)-radius);
        }
        var support=actor?.Rail?.Area.Target ?? result.Foot.Ground.Id;
        // An airborne destination or climbing rail is still exempt itself,
        // but it cannot establish the pet's depth until the feet land.
        bool onSupport=actor?.Rail==null && result.Foot.Mode is
            TravelMode.Walking or TravelMode.Riding or TravelMode.Prepare or TravelMode.Land;
        windowCuts=passage.Update(windows,observed.Foreground,drawing.Ink,support,held,observed.Clicked,room,
            WindowRules.Current.BehindWithoutExit,actor?.InHome==true ? indoorCuts : null,onSupport);
        MenuCuts=passage.MenuCuts;
        bool behind=passage.OverlapsBody;
        covered=passage.CoversBody;
        bool raise = seatOrder.Enter(idle || result.Sitting, drawing.OverBottom, scene.Block.Present || behind, actor?.Space.Moving == true);
        if (actor != null)
        {
            actor.Occluded = mask.BodyHit;
            actor.PassingBehind = behind && !held && !result.OnPopup;
            actor.PartialCover = actor.PassingBehind ? passage.PartialCover : 0;
            if (menu != null && (mask.BodyHit || !menu.FollowsPet ||
                (menu.Driving ? behind : GameMask.Covers(windowCuts,menuAnchor))))
                menu.Dismiss(false);
            else menu?.CheckCover(MenuCuts,drawing.Ink,areaValue);
            if (gesture.Pressed && (mask.BodyHit || !gesture.Valid(actor,now))) CancelPress();
        }
        guide.Update(climbing,host,path.Scale,device);
        // A completely hidden body cannot leave an orphan bubble above a
        // video or game. This is a paint decision, not a movement interrupt.
        clip.Apply(canvas,drawing.PaintMask(mask,covered),host,device,windowCuts);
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
            {
                lastX=x;
                lastY=y;
                if(raise)layers?.Raised();
            }
            else resize = true;
        }

        if (!resize && actor != null)
            driver.RecordDrawing(drawing.Center, drawing.ContactY);
        bubbleOrder=bubbleOrder.Next(drawing,path.Scale,Current.Right,lane,now,painted is {Decorated:true});
        painted = drawing;
        RefreshInput();
        // The short-lived thought or dream already owns its decoded cells.
        var bitmap = actor is { ReuseImages:true } && !idle && !drawing.Decorated
            ? actor.Images.Show(chosen) : chosen.Image;
        if (sprite.Source != bitmap) sprite.Source = bitmap;
        // The mask is final here. In particular a clear body does not mean
        // that a window above its head left the hand sign visible.
        if (DeviceEmoji.IsHand(chosen.Feeling) && !resize && !held && !Suppressed && IsVisible)
            actor?.ConfirmFriendly(chosen,now);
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
