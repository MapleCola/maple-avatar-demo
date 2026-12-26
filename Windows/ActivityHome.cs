using System;
using System.Collections.Generic;
using System.Windows;
#if WINDOWS
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
#endif

namespace Avatar;

internal static class HomeLayout
{
    // WM_RBUTTONDOWN / UP / DBLCLK, WM_CONTEXTMENU. Hit-testing already
    // routed transparent or covered pixels to the surface below us.
    internal static bool Swallow(int message)=>message is 0x0204 or 0x0205 or 0x0206 or 0x007b;

    // Publish one actual display before any walker chooses a floor or seat.
    // An explicit empty rectangle prevents another display from inventing a room.
    internal static Rect Place(ActivityPlan plan,DesktopArea floor)
    {
        plan.HomeScreen=plan.HomeVisible &&
            !HomeRoom.Frame(floor,plan.HomeSide,plan.HomePercent,plan.HomeOffset).IsEmpty
            ? floor.Work : Rect.Empty;
        return HomeRoom.Bounds(plan,floor);
    }

    // Match the clipped, nearest-neighbour image. A bounding box would steal
    // the desktop's clicks at the transparent roof corners and through holes.
    internal static bool Hit(Rect host,int phase,Occlusion popup,IReadOnlyList<Rect> cuts,Point pointer)
    {
        var cut=popup.Cut;
        return !popup.Full && !(pointer.X>=cut.Left && pointer.X<cut.Right &&
            pointer.Y>=cut.Top && pointer.Y<cut.Bottom) &&
            !GameMask.Covers(cuts,pointer) && HomeRoom.Hit(host,pointer,phase);
    }

    // Use the same global rectangles for the room and its occupants, including
    // a thought bubble extending past a wall or a pet still descending outside.
    internal static Rect[] Covers(IReadOnlyList<CoverWindow> windows,Rect[] previous)
    {
        int used=0;
        bool same=true;
        for(int i=0;i<windows.Count;i++)
        {
            var window=windows[i];
            int count=window.LayerCount;
            for(int k=0;k<count;k++,used++)
                if(used>=previous.Length || previous[used]!=window.Layer(k).Bounds)same=false;
        }
        if(same && used==previous.Length)return previous;
        if(used==0)return [];
        var cuts=new Rect[used];
        used=0;
        for(int i=0;i<windows.Count;i++)
        {
            var window=windows[i];
            int count=window.LayerCount;
            for(int k=0;k<count;k++)cuts[used++]=window.Layer(k).Bounds;
        }
        return cuts;
    }

    internal static bool SeatClear(Rect seat,IReadOnlyList<CoverWindow> windows,bool complete)
    {
        if(!complete || seat.Width<=0 || seat.Height<=0 || !double.IsFinite(seat.Right) ||
            !double.IsFinite(seat.Bottom))return false;
        for(int i=0;i<windows.Count;i++)
        {
            var window=windows[i];
            int count=window.LayerCount;
            for(int k=0;k<count;k++)
                if(GameMask.Overlaps(seat,window.Layer(k).Bounds))return false;
        }
        return true;
    }
}

// Keep the original screen-space grab point even while the HWND moves under
// the mouse. A click, failed capture or lost button must never reset a corner.
internal struct HomeDrag
{
    private Rect start,work;
    private Point down;
    private Point? previous;
    private bool moved;
    private double threshold;
    internal bool Pressed {get;private set;}

    internal void Begin(ActivityPlan plan,DesktopArea floor,Rect host,Point pointer)
    {
        start=host;
        work=floor.Work;
        down=pointer;
        previous=plan.HomeOffset;
        threshold=Math.Max(2,Math.Round(2*floor.Dpi));
        moved=false;
        Pressed=plan.HomeVisible && !host.IsEmpty && work.Contains(host);
    }

    internal void End()=>this=default;

    internal void Move(ActivityPlan plan,DesktopArea floor,Rect host,Point pointer)
    {
        if(!Pressed)return;
        if(!plan.HomeVisible || work!=floor.Work || host.Width!=start.Width || host.Height!=start.Height ||
            previous!=plan.HomeOffset || !double.IsFinite(pointer.X) || !double.IsFinite(pointer.Y))
        {
            End();
            return;
        }
        var delta=pointer-down;
        if(!moved && Math.Max(Math.Abs(delta.X),Math.Abs(delta.Y))<threshold)return;
        double mx=work.Width-start.Width,my=work.Height-start.Height;
        double x=Math.Clamp(start.Left-work.Left+delta.X,0,mx);
        double y=Math.Clamp(start.Top-work.Top+delta.Y,0,my);
        if(!moved && x==start.Left-work.Left && y==start.Top-work.Top)return;
        var offset=new Point(mx>0 ? x/mx : previous?.X ?? (plan.HomeSide<0 ? 0 : 1),
            my>0 ? y/my : previous?.Y ?? 1);
        if(offset==previous)return;
        moved=true;
        DesktopActivities.MoveHome(plan,offset);
        previous=plan.HomeOffset;
    }
}

// Keep a single house on the display with the most pets. Retain a settled
// display on ties or short trips across a seam, rather than following a drag.
internal struct HomeDisplay
{
    private DesktopArea current,pending;
    private double since;
    internal DesktopArea Choose(ReadOnlySpan<DesktopArea> floors,double now)
    {
        var best=floors[0];
        int most=0;
        for(int i=0;i<floors.Length;i++)
        {
            int votes=0;
            for(int j=0;j<floors.Length;j++)if(floors[j].Work==floors[i].Work)votes++;
            if(votes>most || votes==most && floors[i].Work==current.Work)
            {
                most=votes;
                best=floors[i];
            }
        }
        // A resize, new DPI or taskbar on the same screen is not a walk
        // across a display seam. Retire the old artwork and seats together.
        if(current.Dpi<=0 || current.Work==best.Work || GameMask.Overlaps(current.Monitor,best.Monitor))
        {
            pending=default;
            return current=best;
        }
        if(pending.Work!=best.Work) {pending=best;since=now;}
        if(now-since>=.25) {current=best;pending=default;}
        return current;
    }
}

#if WINDOWS
// Share the walkers' clock, clip rectangles and nonactivating input policy.
internal sealed class ActivityHome
{
    private HomeDisplay display;
    private double updated=double.NaN;
    private House? window;
    private double retryAt;
    private Rect[] covers=[];

    private void Hide(ActivityPlan plan)
    {
        plan.HomeScreen=Rect.Empty;
        plan.HomeFloorHint=null;
        display=default;
        var previous=window;
        window=null;
        previous?.Close();
    }

    internal void Close(ActivityPlan plan)
    {
        updated=double.NaN;
        covers=[];
        Hide(plan);
    }

    internal Rect[] Update(Walker actor,DesktopArea floor,ScreenBlock block,
        IReadOnlyList<CoverWindow> windows,double now)
    {
        var plan=actor.Space.Plan;
        if(now==updated)return covers;
        updated=now;
        covers=HomeLayout.Covers(windows,covers);
        if(!plan.HomeVisible || now<retryAt) {Hide(plan);return covers;}
        Span<DesktopArea> floors=stackalloc DesktopArea[MeetingSpace.MaxPets];
        int count=0;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            var pet=actor.Space.At(i);
            if(pet==actor)floors[count++]=floor;
            else if(pet is {Ready:true})
                floors[count++]=pet.Route.FloorArea;
        }
        if(count==0) {Hide(plan);return covers;}
        for(int i=0;i<count;i++)floors[i]=plan.HomeVote(floors[i]);
        var location=display.Choose(floors[..count],now);
        plan.HomeFloorHint=location;
        var host=HomeLayout.Place(plan,location);
        if(host.IsEmpty) {Hide(plan);return covers;}
        try
        {
            window ??= new House(plan);
            if(window.Track(location,host))host=HomeRoom.Bounds(plan,location);
            window.Draw(location,host,block,covers);
        }
        catch(Exception error) when(error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // A display change must never stop the pets or leave an input
            // surface on the desktop if the OS refuses the required styles.
            Hide(plan);
            retryAt=now+2;
        }
        return covers;
    }

    private sealed class House:Window
    {
        private readonly Canvas canvas=new() { ClipToBounds=true,Opacity=0,Background=Brushes.Transparent };
        private readonly PixelHome art=new();
        private readonly WindowMask mask=new();
        private readonly ActivityPlan plan;
        private DesktopArea floor;
        private Rect[] cuts=[];
        private Occlusion popup;
        private HwndSource? source;
        private HomeDrag drag;
        private Rect last=Rect.Empty;
        private nint handle;

        internal House(ActivityPlan plan)
        {
            this.plan=plan;
            Width=PixelHome.PixelWidth;
            Height=PixelHome.PixelHeight;
            WindowStyle=WindowStyle.None;
            ResizeMode=ResizeMode.NoResize;
            AllowsTransparency=true;
            Background=Brushes.Transparent;
            ShowInTaskbar=ShowActivated=Focusable=false;
            Content=canvas;
            canvas.Children.Add(art);
            RenderOptions.SetBitmapScalingMode(art,BitmapScalingMode.NearestNeighbor);
            DpiChanged+=(_,_)=>{EndDrag();last=Rect.Empty;};
            Closed+=(_,_)=>
            {
                EndDrag();
                if(source is {IsDisposed:false})source.RemoveHook(HandleMessage);
                source=null;
                cuts=[];
                handle=0;
            };
        }

        private bool Hit(Point point)=>plan.HomeVisible && canvas.Opacity>0 &&
            HomeLayout.Hit(last,art.Phase,popup,cuts,point);

        private nint HandleMessage(nint hwnd,int message,nint w,nint l,ref bool handled)
        {
            if(HomeLayout.Swallow(message))
            {
                handled=true;
                return 0;
            }
            switch(message)
            {
                case 0x001f: // WM_CANCELMODE
                    EndDrag();
                    break;
                case 0x0021: // WM_MOUSEACTIVATE
                    handled=true;
                    return 3; // MA_NOACTIVATE
                case 0x0084 when !IsMouseCaptured: // WM_NCHITTEST, signed physical screen coordinates
                    long packed=l.ToInt64();
                    handled=true;
                    return Hit(new(unchecked((short)packed),unchecked((short)(packed>>16)))) ? 1 : -1;
            }
            return 0;
        }

        private void EndDrag()
        {
            drag.End();
            if(IsMouseCaptured)ReleaseMouseCapture();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            var pointer=PointToScreen(e.GetPosition(this));
            if(!Hit(pointer) || !CaptureMouse())return;
            drag.Begin(plan,floor,last,pointer);
            if(!drag.Pressed)EndDrag();
            e.Handled=true;
        }

        // A nonactivating window can miss movement while the cursor is
        // crossing another app. Poll only during capture on the existing
        // walk clock, before painting either the room or its occupants.
        internal bool Track(DesktopArea location,Rect host)
        {
            if(!drag.Pressed)return false;
            if(!IsMouseCaptured || !WalkWindow.GetCursorPos(out var pointer))
            {
                EndDrag();
                return false;
            }
            var before=plan.HomeOffset;
            drag.Move(plan,location,host,new(pointer.X,pointer.Y));
            if(!drag.Pressed || Mouse.LeftButton!=MouseButtonState.Pressed)EndDrag();
            return plan.HomeOffset!=before;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if(!IsMouseCaptured || !drag.Pressed)return;
            drag.Move(plan,floor,last,PointToScreen(e.GetPosition(this)));
            EndDrag();
            e.Handled=true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            drag.End();
        }

        internal void Draw(DesktopArea location,Rect host,ScreenBlock block,Rect[] covers)
        {
            floor=location;
            cuts=covers;
            popup=Occlusion.For(block,host);
            art.ShowPhase(HomeRoom.SkyPhase(DateTime.Now.Hour));
            if(handle==0)
            {
                handle=new WindowInteropHelper(this).EnsureHandle();
                source=HwndSource.FromHwnd(handle) ?? throw new InvalidOperationException("집 창을 연결하지 못했습니다.");
                source.AddHook(HandleMessage);
                var style=WalkWindow.InputStyle(WalkWindow.GetStyle(handle),true);
                WalkWindow.SetStyle(handle,-20,style);
                const int required=WalkWindow.NoActivate | WalkWindow.ToolWindow;
                if((WalkWindow.GetStyle(handle)&(required|WalkWindow.PassThrough))!=required)
                    throw new InvalidOperationException("집 창의 마우스 설정에 실패했습니다.");
                Show();
            }
            if(last!=host)
            {
                last=host;
                // HWND_BOTTOM, SWP_NOACTIVATE | SWP_NOOWNERZORDER. The window
                // is never topmost, even when the monitor or corner changes.
                if(!WalkWindow.SetWindowPos(handle,1,(int)host.X,(int)host.Y,
                    (int)host.Width,(int)host.Height,0x0010|0x0200))
                    throw new System.ComponentModel.Win32Exception();
            }
            double dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
            // Host and mask are already in scaled physical pixels. Keep both
            // WPF surfaces in DIPs without reapplying the display multiplier.
            double width=host.Width/dpi,height=host.Height/dpi;
            if(Width!=width)Width=width;
            if(Height!=height)Height=height;
            if(art.Width!=width)art.Width=width;
            if(art.Height!=height)art.Height=height;
            mask.Apply(canvas,popup,host,dpi,covers);
        }
    }
}
#endif
