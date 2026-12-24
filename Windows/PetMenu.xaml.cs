using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Avatar;

// This panel belongs to the walking HWND, independently of gallery selection.
// It takes focus only on explicit right-click. No keyboard hook or polling.
internal partial class PetMenu : Window
{
    private const double MenuWidth = 368, MenuHeight = 362;
    private readonly PetSession pet;
    private readonly Point anchor;
    private readonly Rect sprite;
    private readonly WindowsSource display = new();
    private bool closing, revealing, respond = true;

    internal PetMenu(WalkWindow owner, PetSession target, Point pointer, Rect ink)
    {
        pet = target;
        anchor = pointer;
        sprite = ink;
        InitializeComponent();
        Owner = owner;
        Lane.Fill = pet.Lane == 0 ? (Brush)FindResource("Green") : new SolidColorBrush(Color.FromRgb(113, 75, 168));
        SampleHint.Visibility = pet.Homework.Sample ? Visibility.Visible : Visibility.Collapsed;
        NameText.Text = pet.Spec.Caption;
        NameText.ToolTip = NameText.Text;
        AutomationProperties.SetName(this, NameText.Text + " 숙제");
        AutomationProperties.SetName(Details, NameText.Text + " 자세히 보기");
        Width = MenuWidth;
        Height = MenuHeight;
        SourceInitialized += (_, _) => PositionWindow();
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(PositionWindow, DispatcherPriority.Loaded);
        Loaded += (_, _) =>
        {
            if (closing) return;
            PositionWindow();
            Details.Focus();
            CaptureOutside();
        };
        // Clicking a child button temporarily takes over WPF mouse capture.
        PreviewMouseUp += (_, _) => Dispatcher.InvokeAsync(CaptureOutside, DispatcherPriority.Input);
        Mouse.AddPreviewMouseDownOutsideCapturedElementHandler(this, (_, _) => Dismiss());
        Deactivated += (_, _) =>
        {
            // Revealing a hidden main window can deactivate this one before
            // the tab has rebound. Complete that handoff before releasing interest.
            if (!revealing) Dismiss();
        };
        Closing += (_, _) => closing = true;
        Closed += (_, _) =>
        {
            if (IsMouseCaptureWithin) Mouse.Capture(null);
            Schedule.Unbind();
            pet.CloseMenu(respond);
        };
        Schedule.Bind(target, compact: true);
    }

    private void CaptureOutside()
    {
        if (!closing && IsVisible && Mouse.Captured == null)
            Mouse.Capture(this, CaptureMode.SubTree);
    }

    // The cursor and sprite already use physical pixels. Converting Left/Top
    // as DIPs relative to the primary screen misplaces mixed-DPI monitors.
    internal static Rect Position(DesktopArea area, Point anchor, Rect sprite, double? neighborX=null)
    {
        var work = area.Work;
        var width = Math.Min(work.Width, Math.Ceiling(MenuWidth * area.Dpi));
        var height = Math.Min(work.Height, Math.Ceiling(MenuHeight * area.Dpi));
        var gap = Math.Ceiling(9 * area.Dpi);
        double right = sprite.Right + gap, left = sprite.Left - gap - width;
        bool preferLeft = neighborX.HasValue && neighborX.Value > anchor.X;
        double x = left >= work.Left && (right + width > work.Right || preferLeft)
            ? left : right + width <= work.Right ? right
            : sprite.Left - work.Left > work.Right - sprite.Right ? work.Left : work.Right - width;
        return new Rect(Math.Clamp(Math.Round(x), work.Left, work.Right - width),
            Math.Clamp(Math.Round(anchor.Y - height / 2), work.Top, work.Bottom - height), width, height);
    }

    private void PositionWindow()
    {
        if (closing || new WindowInteropHelper(this).Handle == 0) return;
        var area = display.At(anchor);
        if (area == null)
        {
            var monitor = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)anchor.X, (int)anchor.Y));
            var work = monitor.WorkingArea;
            area = new DesktopArea(new Rect(work.X,work.Y,work.Width,work.Height), VisualTreeHelper.GetDpi(Owner).DpiScaleX);
        }
        var peer = pet.Actor.Space.Other(pet.Actor);
        double? other = peer is { Ready: true, Occluded: false } && peer.Route.Platform.Work == area.Value.Work
            ? peer.X : null;
        var bounds = Position(area.Value, anchor, sprite, other);
        Width = bounds.Width / area.Value.Dpi;
        Height = bounds.Height / area.Value.Dpi;
        const uint keepOrderAndFocus = 0x0004 | 0x0010 | 0x0200;
        WalkWindow.SetWindowPos(new WindowInteropHelper(this).Handle, 0, (int)bounds.Left, (int)bounds.Top,
            (int)bounds.Width, (int)bounds.Height, keepOrderAndFocus);
    }

    private void ShowDetails(object sender, RoutedEventArgs e)
    {
        if (closing) return;
        // Let home acquire the same snapshot before dropping menu interest.
        revealing = true;
        try { pet.ShowDetails(); }
        finally
        {
            revealing = false;
            Dismiss();
        }
    }

    private void KeyPress(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Dismiss();
    }

    private void DismissClick(object sender, RoutedEventArgs e) => Dismiss();

    internal void Dismiss(bool allowResponse = true)
    {
        if (closing) return;
        respond = allowResponse;
        Close();
    }
}
