using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
    private Rect frame = Rect.Empty;
    private HwndSource? source;
    private bool placing, blocked;
    private readonly List<Button> buttons = [];
    private ActivityPlan Plan => pet.Actor.Space.Plan;
    private bool maple, homework, issue;
    private bool closing, revealing, respond = true;

    internal PetMenu(WalkWindow? owner, PetSession target, Point pointer, Rect ink,
        ActivityKey candidate=default,IReadOnlyList<CoverWindow>? opening=null)
    {
        pet = target;
        openedFor = pet.Spec;
        anchor = pointer;
        sprite = ink;
        InitializeComponent();
        if (owner != null) Owner = owner;
        Lane.Fill = PetColors.Accent(pet);
        SampleHint.Visibility = pet.Homework.Sample ? Visibility.Visible : Visibility.Collapsed;
        NameText.Text = pet.Spec.Caption;
        NameText.ToolTip = NameText.Text;
        Tasks.Content = MenuGlyph(ActivityBubble.Tasks,17);
        Back.Content = MenuGlyph(ActivityBubble.Back,17);
        ChecklistBack.Content = MenuGlyph(ActivityBubble.Back,17);
        Release.Content = MenuGlyph(ActivityBubble.Release,17);
        Tasks.ToolTip = NameText.Text + " 숙제 보기 (H)";
        AutomationProperties.SetName(this, NameText.Text + " 활동");
        AutomationProperties.SetName(Details, NameText.Text + " 자세히 보기");
        Width = MenuWidth;
        Height = MenuHeight;
        SourceInitialized += (_, _) =>
        {
            source = PresentationSource.FromVisual(this) as HwndSource;
            source?.AddHook(HitMenu);
            PositionWindow();
        };
        DpiChanged += (_, _) => Dispatcher.InvokeAsync(PositionWindow, DispatcherPriority.Loaded);
        Loaded += (_, _) =>
        {
            if (closing || blocked) return;
            PositionWindow();
            ClaimMenu(candidate,opening);
            if (!OwnsMenu) return;
            FocusChoice();
            CaptureOutside();
        };
        PreviewKeyUp+=(_,e)=>PartnerKey(e,false);
        IsKeyboardFocusWithinChanged+=(_,_)=>{ if (Driving && !IsKeyboardFocusWithin) Dismiss(false); };
        PreviewMouseDown+=StartSelection;
        PreviewMouseUp+=FinishSelection;
        LostMouseCapture+=(_,e)=>{ if (pressed?.Button==e.OriginalSource) pressed=null; };
        Mouse.AddPreviewMouseDownOutsideCapturedElementHandler(this, (_, _) => Dismiss());
        Deactivated += (_, _) =>
        {
            // Revealing a hidden main window can deactivate this one before
            // the tab has rebound. Complete that handoff before releasing interest.
            if (!revealing) Dismiss();
        };
        Closing += (_, _) =>
        {
            closing = true;
            ReleasePartner();
        };
        Closed += (_, _) =>
        {
            ReleasePartner();
            RetireMenu();
            if (source is { IsDisposed:false }) source.RemoveHook(HitMenu);
            source = null;
            if (IsMouseCaptureWithin) Mouse.Capture(null);
            Schedule.Unbind();
            pet.CloseMenu(respond && homework);
        };
        ShowChoices(false);
    }

    private void CaptureOutside()
    {
        // The checklist is modal to the pet. The activity arc is not: its
        // center, gaps and everything beyond it belong to the desktop.
        if (homework && !closing && !blocked && IsVisible && Mouse.Captured == null)
            Mouse.Capture(this, CaptureMode.SubTree);
    }

    internal static bool IsButtonHit(IInputElement? hit) => HitButton(hit)!=null;

    private nint HitMenu(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message==0x1f || message==0x7e) // WM_CANCELMODE / WM_DISPLAYCHANGE
        {
            CancelSelection();
            if (Driving) Dismiss(false);
            else if (message==0x7e && partner!=null) Dispatcher.InvokeAsync(PositionWindow,DispatcherPriority.Loaded);
        }
        // Ignore even the semi-transparent pixels of the selection glow.
        // A child already holding a press must still get its release.
        if (message!=0x84 || homework || IsMouseCaptureWithin || !IsLoaded || closing) return 0;
        long packed=lParam.ToInt64();
        var point=new Point(unchecked((short)packed),unchecked((short)(packed>>16)));
        if (!blocked && !(Owner is WalkWindow walk && GameMask.Covers(walk.MenuCuts,point)) &&
            (partner!=null ? InputHitTest(PointFromScreen(point))!=null :
                IsButtonHit(InputHitTest(PointFromScreen(point))))) return 0;
        handled=true;
        return -1; // HTTRANSPARENT
    }

    private bool CoveredClick(MouseButtonEventArgs e,out IActivityWindows? input)
    {
        input=null;
        if (closing || blocked) return true;
        if (Owner is not WalkWindow owner) return false;
        var point=PointToScreen(e.GetPosition(this));
        if (owner.MenuPointClear(point,out input)) return false;
        e.Handled = true;
        Dismiss(false);
        return true;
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

    internal void CheckCover(Rect[] cuts,Rect ink,DesktopArea area)
    {
        if (closing || blocked || placing || frame.IsEmpty) return;
        if (CoversPartner(ink,area))
        {
            if (Mouse.LeftButton==MouseButtonState.Pressed) Dismiss(false);
            else PositionWindow();
            return;
        }
        foreach (var cut in cuts)
            if (GameMask.Overlaps(frame,cut))
            {
                if (Mouse.LeftButton == MouseButtonState.Pressed) Dismiss(false);
                else PositionWindow();
                return;
            }
    }

    private void PositionWindow()
    {
        if (closing || blocked || placing || new WindowInteropHelper(this).Handle == 0) return;
        placing = true;
        try { Place(); }
        finally { placing = false; }
    }

    private void Place()
    {
        var area = Driving && drivingArea!=null ? drivingArea : display.At(anchor);
        if (area == null)
        {
            var monitor = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)anchor.X, (int)anchor.Y));
            var work = monitor.WorkingArea;
            area = new DesktopArea(new Rect(work.X,work.Y,work.Width,work.Height), VisualTreeHelper.GetDpi(Owner ?? this).DpiScaleX);
        }
        var neighbors = new List<Rect>();
        for (int i=0;i<MeetingSpace.MaxPets;i++)
        {
            var peer = pet.Actor.Space.At(i);
            if (peer == pet.Actor || peer is not { Ready:true, Occluded:false, PassingBehind:false } ||
                peer.Route.Platform.Work != area.Value.Work) continue;
            double radius = peer.Route.Radius;
            double height = 108 * peer.SizePercent / 100.0 * area.Value.Dpi;
            neighbors.Add(new Rect(peer.X - radius, peer.Route.Platform.Floor - height, 2*radius, height));
        }
        var cuts = Owner is WalkWindow window ? window.MenuCuts : Array.Empty<Rect>();
        Rect bounds;
        if (partner!=null)
        {
            if (Driving) drivingArea=area.Value.Floor;
            bounds=PartnerControls.Position(area.Value,partnerInk,cuts,neighbors,Driving);
            if (bounds.IsEmpty)
            {
                if (Driving) { NoRoom(); return; }
                ReleasePartner();
                ChoicesView.Visibility=Visibility.Visible;
                issue=true;
                Hint.Text="함께하기를 열 공간이 부족해요. 창을 조금 옮겨 주세요.";
                Hint.ToolTip=Hint.Text;
                AutomationProperties.SetName(this,NameText.Text+" 활동");
                ErrorBox.Visibility=Visibility.Visible;
                Place();
                Together.Focus();
                return;
            }
        }
        else if (homework)
        {
            var peer = pet.Actor.Space.Other(pet.Actor);
            double? other = peer is { Ready: true, Occluded: false } && peer.Route.Platform.Work == area.Value.Work
                ? peer.X : null;
            bounds = Position(area.Value, anchor, sprite, other);
            if (Array.Exists(cuts, cut=>GameMask.Overlaps(bounds,cut)))
            {
                Rect room = Rect.Empty;
                foreach (var open in ActivityBubbles.ClearAreas(area.Value.Work,cuts))
                {
                    if (open.Width < 318*area.Value.Dpi || open.Height < 175*area.Value.Dpi) continue;
                    var candidate = Position(area.Value with {Work=open},anchor,sprite,other);
                    if (room.IsEmpty || candidate.Width*candidate.Height > room.Width*room.Height) room=candidate;
                }
                if (room.IsEmpty) { NoRoom(); return; }
                bounds=room;
            }
        }
        else
        {
            var layout = ActivityBubbles.ClearLayout(area.Value,sprite,maple,neighbors,cuts,issue,
                keepShape:Owner is WalkWindow {ActiveFrame:not null});
            if (layout == null) { NoRoom(); return; }
            ApplyLayout(layout);
            bounds = layout.Frame;
        }
        frame = bounds;
        Width = bounds.Width / area.Value.Dpi;
        Height = bounds.Height / area.Value.Dpi;
        const uint keepOrderAndFocus = 0x0004 | 0x0010 | 0x0200;
        if(!WalkWindow.SetWindowPos(new WindowInteropHelper(this).Handle, 0, (int)bounds.Left, (int)bounds.Top,
            (int)bounds.Width, (int)bounds.Height, keepOrderAndFocus))NoRoom();
    }

    private void NoRoom()
    {
        // SourceInitialized may still be inside Show(). Suppress input and
        // drawing immediately and complete closing after that call returns.
        blocked = true;
        IsHitTestVisible = false;
        Opacity = 0;
        if (IsMouseCaptureWithin) Mouse.Capture(null);
        Dispatcher.InvokeAsync(() => Dismiss(false), DispatcherPriority.Send);
    }

    private void ApplyLayout(ActivityBubbles layout)
    {
        Stage.Width = layout.Canvas.Width;
        Stage.Height = layout.Canvas.Height;
        static void PlaceControl(FrameworkElement element, Rect rect)
        {
            element.Width = rect.Width;
            element.Height = rect.Height;
            Canvas.SetLeft(element, rect.Left);
            Canvas.SetTop(element, rect.Top);
        }
        PlaceControl(LeftTools, layout.LeftTools);
        PlaceControl(RightTools, layout.RightTools);
        if (!layout.Notice.IsEmpty) PlaceControl(ErrorBox, layout.Notice);
        for (int i=0; i<buttons.Count; i++)
        {
            var btn = buttons[i];
            var rect = layout.Choices[i];
            Canvas.SetLeft(btn, rect.X);
            Canvas.SetTop(btn, rect.Y);
            btn.Width = rect.Width;
            btn.Height = rect.Height;
            btn.Tag = Outline(rect, layout.Pet, layout.Choices);
        }
    }

    private static FrameworkElement MenuGlyph(string symbol, double side)
    {
        if (WindowsEmoji.MenuIcon(symbol) is { } drawing)
            return new Image { Source=drawing, Stretch=Stretch.Uniform, Width=side, Height=side,
                IsHitTestVisible=false, Focusable=false };
        // Let local Windows symbol fallback handle an absent color font.
        return new TextBlock { Text=symbol, FontFamily=new FontFamily("Segoe UI Emoji, Segoe UI Symbol"),
            FontSize=side, FontWeight=FontWeights.Normal, IsHitTestVisible=false, Focusable=false };
    }

    // The tail and body have one continuous outline, including at high DPI.
    internal static Geometry Outline(Rect rect, Point target, IReadOnlyList<Rect> choices)
    {
        const double radius = ActivityBubbles.Radius;
        var center = new Point(rect.Width/2,rect.Height/2);
        var body = new EllipseGeometry(center,radius,radius);
        var dir = ActivityBubbles.TailDirection(rect,target);
        Point At(double reach,double across) =>
            new(center.X+dir.X*reach-dir.Y*across,center.Y+dir.Y*reach+dir.X*across);
        var a = At(radius-4,-8);
        var b = At(radius-4,8);
        var tip = At(ActivityBubbles.TailReach(rect,dir,choices),0);
        var tail = new StreamGeometry();
        using (var c = tail.Open())
        {
            c.BeginFigure(a, true, true);
            c.LineTo(tip, true, false);
            c.LineTo(b, true, false);
        }
        var shape = Geometry.Combine(body, tail, GeometryCombineMode.Union, null);
        shape.Freeze();
        return shape;
    }

    private void FocusChoice()
    {
        var choices = maple ? ActivityBubble.Maple : ActivityBubble.Main;
        int index = Array.FindIndex(choices,item=>item.Selected(Plan.Mode));
        if (buttons.Count > 0) buttons[Math.Max(0,index)].Focus();
    }

    private void ShowChoices(bool forMaple)
    {
        CancelSelection();
        maple = forMaple;
        homework = issue = false;
        if (Mouse.Captured==this) Mouse.Capture(null);
        Checklist.Visibility = Visibility.Collapsed;
        ChoicesView.Visibility = Visibility.Visible;
        Together.Visibility = Tasks.Visibility = maple ? Visibility.Collapsed : Visibility.Visible;
        Back.Visibility = maple ? Visibility.Visible : Visibility.Collapsed;
        Release.Visibility = Plan.Mode == DayMode.Free ? Visibility.Collapsed : Visibility.Visible;
        AutomationProperties.SetName(this, NameText.Text + (maple ? " 메이플 활동" : " 활동"));
        ErrorBox.Visibility = Visibility.Collapsed;
        Hint.Text = "";
        foreach (var button in buttons) Stage.Children.Remove(button);
        buttons.Clear();
        var choices = maple ? ActivityBubble.Maple : ActivityBubble.Main;
        for (int i=0; i<choices.Length; i++)
        {
            var item = choices[i];
            bool selected = item.Selected(Plan.Mode);
            string action = selected && item.Mode.HasValue ? "다시 누르면 평소대로 돌아가요" : item.Hint;
            var button = new Button {
                Style=(Style)FindResource("Speech"), Content=MenuGlyph(item.Symbol,27),
                BorderThickness=new Thickness(selected ? 4 : 2),
                ToolTip=$"{item.Label} ({i+1}) · {action}"
            };
            if (selected)
            {
                button.Background = new SolidColorBrush(Color.FromRgb(255,242,162));
                button.BorderBrush = new SolidColorBrush(Color.FromRgb(133,82,5));
                button.Effect = new System.Windows.Media.Effects.DropShadowEffect {
                    Color=Color.FromRgb(255,190,39), Opacity=.84, ShadowDepth=0, BlurRadius=8
                };
                AutomationProperties.SetItemStatus(button,"현재 활동");
            }
            AutomationProperties.SetName(button,item.Label + (selected ? " · 현재 활동" : ""));
            AutomationProperties.SetAcceleratorKey(button,(i+1).ToString());
            AutomationProperties.SetHelpText(button,action);
            button.Click += (_,_) => { if (buttons.Contains(button)) Select(item); };
            buttons.Add(button);
            Stage.Children.Add(button);
        }
        if (IsLoaded)
        {
            PositionWindow();
            FocusChoice();
        }
    }

    private void Select(ActivityBubble item,IActivityWindows? input=null)
    {
        if (!OwnsMenu || homework || partner!=null) return;
        CancelSelection();
        if (item.Action(Plan.Mode) is { } action) Choose(action,input);
        else ShowChoices(true);
    }

    private void Choose(DayMode action,IActivityWindows? input=null)
    {
        if (!OwnsMenu || homework || partner!=null) return;
        CancelSelection();
        if (!DesktopActivities.TryChoose(Plan, action, out string message,input))
        {
            issue = true;
            Hint.Text = message;
            Hint.ToolTip = message;
            ErrorBox.Visibility = Visibility.Visible;
            PositionWindow();
            return;
        }
        Dismiss(false);
    }

    private void ResetActivity(object sender, RoutedEventArgs e) => Choose(DayMode.Free);

    private void OpenTasks(object sender, RoutedEventArgs e)
    {
        if (!OwnsMenu || homework || maple || partner!=null) return;
        CancelSelection();
        if (!pet.BeginHomework()) return;
        homework = true;
        ChoicesView.Visibility = Visibility.Collapsed;
        Checklist.Visibility = Visibility.Visible;
        AutomationProperties.SetName(this, NameText.Text + " 숙제");
        Schedule.Bind(pet, compact:true);
        ChecklistScroll.ScrollToTop();
        PositionWindow();
        Details.Focus();
        CaptureOutside();
    }

    private void GoBack(object sender, RoutedEventArgs e)
    {
        if (!OwnsMenu || partner!=null) return;
        if (homework)
        {
            Schedule.Unbind();
            pet.EndHomework();
        }
        ShowChoices(false);
    }

    private void ShowDetails(object sender, RoutedEventArgs e)
    {
        if (!OwnsMenu || !homework) return;
        CancelSelection();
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
        if (e.Key == Key.Escape && (partner==null || (Keyboard.Modifiers & ~ModifierKeys.Shift)==0))
        {
            e.Handled = true;
            Dismiss();
            return;
        }
        if (partner!=null) { TogetherKeyDown(e); return; }
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        if (e.Key == Key.Back && (maple || homework)) { e.Handled = true; GoBack(sender,e); return; }
        if (homework) return;
        if (e.Key == Key.T && !maple) { e.Handled=true; if (!e.IsRepeat) OpenTogether(sender,e); return; }
        if (e.Key == Key.H && !maple) { e.Handled = true; OpenTasks(sender,e); return; }
        var options = maple ? ActivityBubble.Maple : ActivityBubble.Main;
        int index = e.Key >= Key.NumPad1 ? e.Key-Key.NumPad1 : e.Key-Key.D1;
        if ((uint)index >= options.Length) return;
        e.Handled = true;
        if (!e.IsRepeat) Select(options[index]);
    }

    private void DismissClick(object sender, RoutedEventArgs e) => Dismiss();

    internal void Dismiss(bool allowResponse = true)
    {
        if (closing) return;
        respond = allowResponse;
        Close();
    }
}
