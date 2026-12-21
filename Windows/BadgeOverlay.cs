using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;

namespace Avatar;

// Hit testing a different application's HWND cannot depend on WPF's routed
// events. The optional badge alone stays WS_EX_TRANSPARENT for its lifetime.
// One small owned surface, allocated only when the first badge is shown.
internal sealed class BadgeOverlay : Window, IDisposable
{
    private readonly TaskBadge badge;
    private nint handle;
    private Rect previous=Rect.Empty;
    private bool disposed;
    public BadgeOverlay(Window owner,TaskBadge content)
    {
        Owner=owner;
        badge=content;
        Content=content;
        WindowStyle=WindowStyle.None;
        ResizeMode=ResizeMode.NoResize;
        ShowInTaskbar=ShowActivated=Focusable=IsHitTestVisible=false;
        AllowsTransparency=true;
        Background=Brushes.Transparent;
        Topmost=true;
        Width=Height=1;
        DpiChanged+=(_,_)=>previous=Rect.Empty;
        Closed+=(_,_)=>{disposed=true;handle=0;Content=null;};
        handle=new WindowInteropHelper(this).EnsureHandle();
        int flags=WalkWindow.InputStyle(WalkWindow.GetStyle(handle),false);
        WalkWindow.SetStyle(handle,-20,flags);
        if((WalkWindow.GetStyle(handle)&WalkWindow.PassThrough)==0) Dispose();
    }
    public void Place(Rect box)
    {
        if (disposed) return;
        if (badge.Visibility!=Visibility.Visible) badge.Visibility=Visibility.Visible;
        if(previous==box && IsVisible) return;
        double dpi=VisualTreeHelper.GetDpi(this).DpiScaleX;
        if (previous.Size!=box.Size)
        {
            Width=box.Width/dpi;
            Height=box.Height/dpi;
        }
        const uint flags=0x0004|0x0010|0x0200; // retain Z order and focus
        previous=box;
        if (!WalkWindow.SetWindowPos(handle,0,(int)box.Left,(int)box.Top,(int)box.Width,(int)box.Height,flags))
        {
            Conceal();
            return;
        }
        if (!IsVisible) Show();
    }
    public void Conceal()
    {
        if (disposed || !IsVisible) return;
        Hide();
        previous=Rect.Empty;
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed=true;
        Close();
    }
}
