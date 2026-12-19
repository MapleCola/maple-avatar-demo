using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Forms = System.Windows.Forms;

namespace Avatar;

internal sealed class WalkWindow : Window
{
    private const int ExtendedStyle = -20;
    internal const int PassThrough = 0x20, ToolWindow = 0x80, NoActivate = 0x08000000;
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    internal static extern int GetStyle(IntPtr window, int index = ExtendedStyle);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetStyle(IntPtr window, int index, int style);

    private readonly Frame[] frames;
    private readonly Canvas canvas = new() { ClipToBounds = true };
    private readonly Image sprite = new() { Stretch = Stretch.Fill, RenderTransformOrigin = new Point(0.5, 0.5) };
    private readonly ScaleTransform flip = new();
    private readonly Stopwatch clock = new();
    private Forms.NotifyIcon? tray;
    private double origin, distance, elapsed, last;
    internal Pose Current { get; private set; }

    public WalkWindow(Frame[] frames)
    {
        this.frames = frames;
        Title = "아바타 산책";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = ShowActivated = Focusable = false;
        IsHitTestVisible = false;
        Topmost = true;
        Content = canvas;
        canvas.Children.Add(sprite);
        sprite.RenderTransform = flip;
        RenderOptions.SetBitmapScalingMode(sprite, BitmapScalingMode.NearestNeighbor);
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            int flags = PassThrough | ToolWindow | NoActivate;
            SetStyle(handle, ExtendedStyle, GetStyle(handle) | flags);
            if ((GetStyle(handle) & flags) != flags)
                throw new LoadError("산책 창의 클릭 통과 설정에 실패했습니다.");
            HwndSource.FromHwnd(handle)?.AddHook(WindowMessage);
            LayoutStage();
        };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(LayoutStage);
        Loaded += (_, _) =>
        {
            clock.Start();
            CompositionTarget.Rendering += Render;
        };
        Closed += (_, _) =>
        {
            CompositionTarget.Rendering -= Render;
            if (tray == null) return;
            tray.Visible = false;
            tray.ContextMenuStrip?.Dispose();
            tray.Dispose();
            tray = null;
        };
        LayoutStage();
    }

    public void AddTray(Action showViewer)
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("동작 보기 열기", null, (_, _) => showViewer());
        menu.Items.Add("산책 종료", null, (_, _) => Close());
        tray = new Forms.NotifyIcon
        {
            Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? System.Drawing.SystemIcons.Application,
            Text = "아바타 산책 · 두 번 클릭하면 동작 보기",
            ContextMenuStrip = menu,
            Visible = true
        };
        tray.DoubleClick += (_, _) => showViewer();
    }

    private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg is 0x007E or 0x001A) Dispatcher.InvokeAsync(LayoutStage); // Display or working area changed.
        return IntPtr.Zero;
    }

    private void LayoutStage()
    {
        var safe = SystemParameters.WorkArea;
        var bounds = Frame.Union(frames);
        double scale = Math.Min(VisualTreeHelper.GetDpi(this).DpiScaleX >= 2 ? 1.5 : 2,
            Math.Min((safe.Width - 40) / 300, (safe.Height - 24) / 300));
        double half = Math.Ceiling(Math.Max(150 - bounds.Left, bounds.Right - 150) * scale) + 4;
        double above = Math.Ceiling(Math.Max(0, 200 - bounds.Top) * scale) + 4;
        Width = half * 2;
        Height = above + Math.Ceiling(Math.Max(0, bounds.Bottom - 200) * scale) + 4;
        sprite.Width = sprite.Height = 300 * scale;
        Canvas.SetLeft(sprite, half - 150 * scale);
        Canvas.SetTop(sprite, above - 200 * scale);
        double room = Math.Max(0, safe.Width - 32 - Width);
        distance = Math.Min(264 * scale, room);
        origin = safe.Right - 16 - Width - distance - Math.Min(36, (room - distance) / 2);
        Top = Math.Round(safe.Bottom - 8 - Height);
        ShowPose();
    }

    private void Render(object? sender, EventArgs e)
    {
        double now = clock.Elapsed.TotalSeconds;
        elapsed += Math.Clamp(now - last, 0, 0.08);
        last = now;
        ShowPose();
    }

    private void ShowPose()
    {
        Current = Pose.At(elapsed);
        double x = Math.Round(origin + distance * Current.Progress);
        if (Left != x) Left = x;
        sprite.Source = frames[Current.Index].Image;
        flip.ScaleX = Current.Right ? -1 : 1;
    }
}
