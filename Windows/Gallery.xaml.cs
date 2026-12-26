using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Avatar;

public partial class Gallery : Window
{
    private readonly PetGroup group;
    private readonly Action<Gallery> present;
    private readonly Func<PetGroup, TrayCommands, IDisposable> createTray;
    private PetSession Active => group.Current;
    internal Player Player => Active.Player;
    internal Library Library => Active.Library;
    private readonly Stopwatch time = Stopwatch.StartNew();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    // Rows are contiguous, but the source library keeps its original API IDs.
    private static readonly Motion[] GalleryMotions = Motion.All.Where(m => m.IsSelectable).ToArray();
    private static readonly int GallerySlots = GalleryMotions.Sum(m => m.Count);
    private readonly TextBlock[] alerts = new TextBlock[GalleryMotions.Length];
    private readonly Button[] thumbs = new Button[5];
    private readonly SpriteView[] previews = new SpriteView[5];
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0, 111, 98));
    private static readonly Brush Line = new SolidColorBrush(Color.FromRgb(210, 225, 222));
    private static readonly Brush Soft = new SolidColorBrush(Color.FromRgb(226, 245, 239));
    private readonly SavedKey? savedKey;
    private Roster? roster;
    private IDisposable? tray;
    private bool closeQueued;
    internal TrayNotice? Notice { get; private set; }
    private string? failure => Active.Failure;
    private double last;
    private bool configuring, hideOnWalk, hiddenForWalk, closed, suspended;
    private bool parked, exiting;
    internal bool Walking => group.Pets.Any(p => p.Walking);
    private bool Requested => group.Pets.Any(p => p.WantsWalk);
    private sealed record Card(PetSession Pet, Border Row, Button Label, Button Action, TextBlock Name, TextBlock State);
    private readonly List<Card> cards = [];
    private bool Ready => Library.Groups[Player.Current].All(s => !s.Pending);

    public Gallery() : this(new PetGroup(automatic:true), (g, commands) => new WalkTray(g, commands)) { }

    internal Gallery(PetGroup sessions, Func<PetGroup, TrayCommands, IDisposable> trayFactory, SavedKey? savedKey = null,
        Action<Gallery>? present = null)
    {
        this.savedKey = savedKey;
        group = sessions;
        createTray = trayFactory;
        this.present = present ?? PresentViewer;
        InitializeComponent();
        group.Configure(PetSpec.Samples(false), false, false);
        group.Changed += OnPetChanged;
        group.DetailRequested += OpenDetails;
        group.Space.ModeChanged += UpdateCards;
        SettingsPage.Saved += UpdateCards;
        group.Presence.Changed += UpdateGame;
        group.Presence.Replacing += BeforeReplacement;
        group.Presence.Replaced += AfterReplacement;
        BuildCards();
        var work = SystemParameters.WorkArea;
        Width = Math.Min(Width, work.Width);
        Height = Math.Min(Height, work.Height);
        Progress.Maximum = Motion.Total;
        var logo = new CroppedBitmap(Sample.Make(Library.Groups[0][0]).Image, new Int32Rect(116, 108, 70, 64));
        var iconBytes = new byte[70 * 64 * 4];
        logo.CopyPixels(iconBytes, 70 * 4, 0);
        var icon = BitmapSource.Create(70, 64, 96, 96, PixelFormats.Pbgra32, null, iconBytes, 70 * 4);
        icon.Freeze();
        Icon = icon;
        for (int i = 0; i < GalleryMotions.Length; i++)
        {
            var m = GalleryMotions[i];
            var row = new DockPanel { ToolTip = $"{m.Code}  {m.Official} · {m.Count}장" };
            var code = new TextBlock { Text = m.Code, FontFamily = new FontFamily("Consolas"), FontSize = 13,
                Width = 34, Opacity = 0.9, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(code);
            var alert = alerts[i] = new TextBlock { FontWeight = FontWeights.Bold };
            DockPanel.SetDock(alert, Dock.Right);
            row.Children.Add(alert);
            row.Children.Add(new TextBlock { Text = m.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis });
            System.Windows.Automation.AutomationProperties.SetName(row, $"{m.Code} {m.Name}");
            // Preserve selection colors when the next row scrolls into the viewport.
            List.Items.Add(new ListBoxItem { Content = row });
        }
        for (int i = 0; i < thumbs.Length; i++)
        {
            int k = i;
            previews[i] = new SpriteView { Preview = true, Height = 36, Width = 37 };
            var b = thumbs[i] = new Button { Margin = new Thickness(1,0,1,0), Width = 44, Height = 49,
                Padding = new Thickness(1), BorderThickness = new Thickness(2), Foreground = Accent };
            b.Click += (_, _) => { Player.Freeze(k); ShowFrame(); };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{k+1}번째 프레임 고정");
            Thumbs.Children.Add(b);
        }
        InitializePages();
        timer.Tick += OnTick;
        // A maximized settings window still covers the display. The native
        // ledge picker separately rejects maximized windows as walkable edges.
        void RegisterSupport() => group.RegisterGallery(!closed && IsVisible &&
            WindowState != WindowState.Minimized ? new System.Windows.Interop.WindowInteropHelper(this).Handle : 0);
        SourceInitialized += (_, _) => RegisterSupport();
        IsVisibleChanged += (_, _) => { RegisterSupport(); UpdateTimer(); };
        StateChanged += (_, _) =>
        {
            RegisterSupport();
            if (WindowState == WindowState.Minimized) SuspendViewer();
            else if (IsVisible && suspended && !hiddenForWalk && !hideOnWalk) ResumeViewer();
        };
        Closing += (_, e) =>
        {
            if (exiting || !IsVisible || Dispatcher.HasShutdownStarted) return;
            e.Cancel = true;
            // Leave WPF's close transaction before hiding or opening another window.
            if (closeQueued) return;
            closeQueued = true;
            Dispatcher.InvokeAsync(() =>
            {
                closeQueued = false;
                if (IsVisible && !Dispatcher.HasShutdownStarted) EnterTray();
            });
        };
        Closed += (_, _) =>
        {
            closed = true;
            updateNotice.Cancel();
            updateJob?.Cancel();
            Notice?.Close();
            group.RegisterGallery(0);
            timer.Stop();
            timer.Tick -= OnTick;
            group.Changed -= OnPetChanged;
            group.DetailRequested -= OpenDetails;
            group.Space.ModeChanged -= UpdateCards;
            SettingsPage.Saved -= UpdateCards;
            group.Presence.Changed -= UpdateGame;
            group.Presence.Replacing -= BeforeReplacement;
            group.Presence.Replaced -= AfterReplacement;
            LeavePage();
            roster = null;
            tray?.Dispose();
            tray = null;
            group.Dispose();
        };
    }

    private void ClearImages()
    {
        Stage.Show(null, Rect.Empty);
        foreach (var preview in previews) preview.Show(null, Rect.Empty);
        foreach (var button in thumbs) button.Content = null;
    }

    internal bool ReleasedViewer => !timer.IsEnabled && Stage.Empty && previews.All(preview => preview.Empty)
        && thumbs.All(button => button.Content == null);

    private void HideViewerClick(object sender, RoutedEventArgs e) => EnterTray();

    // Only explicit requests show the alert. --walk, minimization and exit stay silent.
    private void EnterTray()
    {
        if (closed || exiting || !IsVisible || hiddenForWalk) return;
        HideViewer();
        if (!hiddenForWalk || IsVisible || tray == null || !group.Settings.ShowTrayNotice || Notice != null) return;
        var notice = new TrayNotice(group.Settings) { Icon = Icon };
        Notice = notice;
        notice.Closed += (_, _) => Notice = null;
        notice.Show();
    }

    private void ToggleTrayNotice()
    {
        Notice?.Close();
        group.Settings.SetTrayNotice(!group.Settings.ShowTrayNotice);
        UpdateCards();
    }


    internal void ExitApp()
    {
        if (closed || exiting) return;
        if (updateJob != null)
        {
            quitAfterDownload = true;
            CancelUpdate();
            return;
        }
        exiting = true;
        Close();
    }

    private bool EnsureTray()
    {
        if (tray != null) return true;
        try
        {
            tray = createTray(group, new TrayCommands(ShowViewer, () => SetAll(false), ExitApp, OpenFromTray, ToggleTrayNotice));
            return true;
        }
        catch (Exception e) when (e is InvalidOperationException
            or System.Runtime.InteropServices.ExternalException or System.IO.IOException or ArgumentException)
        {
            return false;
        }
    }

    internal void HideViewer()
    {
        if (closed || exiting) return;
        if (!EnsureTray())
        {
            if (suspended) ResumeViewer();
            if (MessageBox.Show(this, "트레이 아이콘을 만들 수 없습니다. 앱을 종료할까요?",
                "메이플 파트너", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                Dispatcher.InvokeAsync(ExitApp);
            return;
        }
        // Inactive pets can still send late loading updates. Keep their restore handle.
        parked = !Walking && !Requested;
        hiddenForWalk = true;
        SuspendViewer();
        if (IsVisible) Hide();
    }

    internal void SuspendViewer()
    {
        suspended = true;
        LeavePage();
    }

    internal void ResumeViewer()
    {
        suspended = false;
        EnterPage();
    }

    private void UpdateTimer()
    {
        timer.IsEnabled = !closed && !suspended && page == StudioPage.Motions && IsVisible && WindowState != WindowState.Minimized && Player.Playing && Ready;
    }

    private void OnTick(object? sender, EventArgs args) => Tick();

    private void BuildCards()
    {
        PetCards.Children.Clear();
        cards.Clear();
        PetCount.Text = $"캐릭터 · {group.Pets.Count}명";
        for (int i = 0; i < group.Pets.Count; i++)
        {
            int k = i;
            var pet = group.Pets[k];
            bool CurrentRow() => k < group.Pets.Count && group.Pets[k] == pet;
            var card = new DockPanel();
            var action = new Button {
                Width = 32, Style = (Style)FindResource("Flat"), FontFamily = new FontFamily("Segoe UI Symbol"),
                FontSize = 12, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center
            };
            action.Click += (_, _) =>
            {
                if (CurrentRow()) pet.SetWalk(!pet.WantsWalk);
            };
            DockPanel.SetDock(action, Dock.Right);
            card.Children.Add(action);
            var row = new StackPanel();
            var name = new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis };
            var state = new TextBlock { FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            row.Children.Add(name);
            row.Children.Add(state);
            var label = new Button { Content = row, Style = (Style)FindResource("Flat"),
                HorizontalContentAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(6,4,2,4) };
            label.Click += (_, _) => { if (CurrentRow()) FocusPet(k); };
            card.Children.Add(label);
            var border = new Border { Child = card, CornerRadius = new CornerRadius(8), Margin = new Thickness(0,1,0,1),
                Padding = new Thickness(3,0,2,0) };
            cards.Add(new Card(pet, border, label, action, name, state));
            PetCards.Children.Add(border);
        }
    }

    internal void FocusPet(int index)
    {
        if (index < 0 || index >= group.Pets.Count || Active == group.Pets[index]) return;
        SettingsPage.FinishDrag();
        HomePage.Unbind();
        group.Focus(group.Pets[index]);
        last = time.Elapsed.TotalSeconds;
        if (!suspended)
        {
            if (page == StudioPage.Home) HomePage.Bind(Active);
            Refresh();
        }
    }

    private void UpdateCards()
    {
        if (closed || configuring) return;
        if (cards.Count != group.Pets.Count || cards.Where((row, i) => row.Pet != group.Pets[i]).Any())
            BuildCards();
        Mode.Text = page == StudioPage.Motions ? Active.Spec.Name : "";
        Mode.ToolTip = page == StudioPage.Motions ? Active.Spec.Caption : null;
        WalkButton.Visibility = cards.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        WalkButton.Content = group.Pets.All(p => p.WantsWalk) ? "모두 중지" : "함께 산책";
        if (page == StudioPage.Walk) SettingsPage.Sync(group);
        SettingsPage.MoveButton.IsChecked = group.Space.DirectDrag;
        SettingsPage.TrayAlerts.IsChecked = group.Settings.ShowTrayNotice;
        SaveWarning.Visibility = group.Settings.Saved ? Visibility.Collapsed : Visibility.Visible;
        string? problem = Active.OutfitProblem ?? Active.WalkError ?? failure ?? Active.ExpressionError ??
            (Library.Failed > 0 ? "일부 동작을 받지 못했어요." : null);
        ProblemText.Text = problem;
        ProblemBar.Visibility = problem != null && page is StudioPage.Home or StudioPage.Motions
            ? Visibility.Visible : Visibility.Collapsed;
        foreach (var (pet, row, label, action, name, status) in cards)
        {
            var error = pet.OutfitProblem ?? pet.WalkError ?? pet.Failure;
            bool waiting = pet.BlockedByPresence && pet.WantsWalk;
            var state = waiting ? "플레이 중 · 산책 대기" : pet.OutfitProblem!=null ? "코디 만료" :
                pet.Walking ? "산책 중" : pet.WantsWalk ? "준비 중" : error != null ? "오류" : "멈춤";
            var command = waiting ? "산책 대기 취소" : pet.Walking ? "산책 중지" : pet.WantsWalk ? "준비 취소" :
                error != null ? "다시 시도" : "산책 시작";
            name.Text = pet.Spec.Name;
            bool selected = page != StudioPage.Walk && Active == pet;
            name.FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal;
            status.Text = "●  " + state;
            status.Foreground = !pet.Walking && error != null ? Brushes.Firebrick : PetColors.Accent(pet);
            row.Background = selected ? (Brush)FindResource("Tint") : Brushes.Transparent;
            label.ToolTip = error ?? $"{pet.Spec.Caption} · {state}";
            action.Content = pet.WantsWalk ? "Ⅱ" : "▶";
            action.ToolTip = command;
            AutomationProperties.SetName(label, $"{pet.Spec.Caption} · {state}" + (selected ? " · 선택됨" : ""));
            AutomationProperties.SetName(action, $"{pet.Spec.Name} {command}");
        }
    }

    internal void Start(Selection? input, bool onlyWalk = false)
        => Configure([new PetSpec(input)], onlyWalk);

    internal void Configure(PetSpec[] choices, bool onlyWalk, bool startWalk = false, bool selectFirst = false)
    {
        SettingsPage.FinishDrag();
        HomePage.Unbind();
        configuring = true;
        hideOnWalk = suspended = onlyWalk;
        WalkWait.Visibility = onlyWalk ? Visibility.Visible : Visibility.Collapsed;
        if (onlyWalk)
        {
            timer.Stop();
            ClearImages();
            PageTitle.Text = (string)tabs[(int)page].Content;
            Mode.Visibility = Visibility.Collapsed;
            ProblemBar.Visibility = Visibility.Collapsed;
        }
        try
        {
            group.Configure(choices, !onlyWalk && page == StudioPage.Motions, startWalk || onlyWalk || choices.Length > 1, roster:roster);
            if (selectFirst) group.Focus(group.Pets[0]);
        }
        finally { configuring = false; }
        // A paused solo session can now start without ever opening the viewer.
        UpdateGame();
        if (!onlyWalk && page != StudioPage.Motions && !startWalk && choices.Length == 1) group.Settings.Save();
        last = time.Elapsed.TotalSeconds;
        SettingsPage.Bind(group);
        if (onlyWalk) UpdateCards();
        if (!suspended && page == StudioPage.Home) HomePage.Bind(Active);
        OnPetChanged(Active);
    }

    private void OnPetChanged(PetSession pet)
    {
        if (closed || configuring) return;
        if (Walking)
        {
            parked = false;
            if (!hideOnWalk) EnsureTray();
            if (hideOnWalk)
            {
                hideOnWalk = false;
                HideViewer();
            }
        }
        else if (!Requested && !parked)
        {
            if (tray != null)
            {
                tray.Dispose();
                tray = null;
                // The last individual stop also removes the notification icon.
                if (hiddenForWalk) { ShowViewer(); return; }
            }
            if (hideOnWalk)
            {
                hideOnWalk = false;
                ResumeViewer();
            }
        }
        if (suspended) return;
        if (Active == pet) Refresh();
        else UpdateCards();
    }

    private static void PresentViewer(Gallery viewer)
    {
        viewer.Show();
        viewer.WindowState = WindowState.Normal;
        viewer.Activate();
    }

    private void ShowViewer()
    {
        if (closed || exiting) return;
        Notice?.Close();
        hiddenForWalk = false;
        hideOnWalk = false;
        if (parked)
        {
            parked = false;
            tray?.Dispose();
            tray = null;
        }
        present(this);
        if (suspended) ResumeViewer();
    }

    private void Tick()
    {
        double t = time.Elapsed.TotalSeconds;
        double delta = Math.Clamp(t - last, 0, .09);
        last = t;
        if (suspended || page != StudioPage.Motions || !IsVisible || WindowState == WindowState.Minimized || !Player.Playing || !Ready) return;
        int id = Player.Current, frame = Player.Showing;
        Player.Advance(delta,Active.Actor.Tempo.Scale);
        if (id != Player.Current) Refresh();
        else if (frame != Player.Showing) ShowFrame();
    }

    private void UpdateProgress()
    {
        var n = Library.Loaded;
        Progress.Value = n + Library.Failed;
        string source = $"원본 {n}/{Motion.Total}칸";
        ProgressLabel.Text = failure != null ? $"조회 중단   {source}" :
            Library.Failed > 0 ? $"{source}   ·   오류 {Library.Failed}칸" :
            n == Motion.Total ? $"선택 {GalleryMotions.Length}종 {GallerySlots}칸   ·   {source}" : $"불러오는 중   {source}";
        ProgressLabel.ToolTip = $"중복 그림 {Library.Duplicates}장";
    }

    internal void Refresh()
    {
        if (suspended) return;
        UpdateCards();
        if (page == StudioPage.Home) HomePage.RefreshImage();
        if (page != StudioPage.Motions) return;
        var m = Player.Motion;
        Library.Display(m.Id);
        int row = Array.IndexOf(GalleryMotions, m);
        if (List.SelectedIndex != row)
        {
            List.SelectedIndex = row;
            List.ScrollIntoView(List.SelectedItem);
        }
        Heading.Text = m.Name;
        Heading.ToolTip = $"{m.Code}   {m.Official}";
        Count.Text = $"{row + 1} / {GalleryMotions.Length}";
        if (Library.Failed > 0 || alerts.Any(a => a.Text == "!"))
            for (int i = 0; i < alerts.Length; i++)
                alerts[i].Text = Library.Groups[GalleryMotions[i].Id].Any(s => s.Error != null) ? "!" : "";
        var group = Library.Groups[m.Id];
        var extent = Frame.Union(group.Select(s => s.Frame).OfType<Frame>());
        for (int i = 0; i < thumbs.Length; i++)
        {
            var button = thumbs[i];
            button.Visibility = i < m.Count ? Visibility.Visible : Visibility.Collapsed;
            if (i >= m.Count)
            {
                previews[i].Show(null, Rect.Empty);
                button.Content = null;
                continue;
            }
            var slot = group[i];
            button.ToolTip = slot.Error ?? slot.Code;
            button.Content = slot.Frame == null ? slot.Pending ? "…" : "!" : previews[i];
            previews[i].Show(slot.Frame, extent);
        }
        UpdateProgress();
        ShowFrame();
    }

    private void ShowFrame()
    {
        UpdateTimer();
        int i = Player.Showing;
        var item = Library.Groups[Player.Current][i];
        Stage.Show(item.Frame, Library.Bounds);
        Message.Text = item.Pending ? failure ?? "동작을 준비하고 있어요…" : item.Error;
        FrameLabel.Text = $"{i + 1}/{Player.Motion.Count}장";
        for (int j = 0; j < Player.Motion.Count; j++)
        {
            thumbs[j].BorderBrush = i == j ? Accent : Line;
            thumbs[j].Background = i == j ? Soft : Brushes.White;
        }
        Play.Content = failure != null && !Ready ? "다시 시도" : Player.Playing ? "Ⅱ   일시정지" : "▶   재생";
    }

    internal void Select(int id)
    {
        Player.Select(id);
        last = time.Elapsed.TotalSeconds;
        Refresh();
    }

    private void ListSelected(object sender, SelectionChangedEventArgs e)
    {
        int row = List.SelectedIndex;
        if (row >= 0 && GalleryMotions[row].Id != Player.Current) Select(GalleryMotions[row].Id);
    }
    private void StepMotion(int direction)
    {
        int row = Array.IndexOf(GalleryMotions, Player.Motion);
        Select(GalleryMotions[(row + direction + GalleryMotions.Length) % GalleryMotions.Length].Id);
    }
    private void Previous(object sender, RoutedEventArgs e) => StepMotion(-1);
    private void Next(object sender, RoutedEventArgs e) => StepMotion(1);
    private void TogglePlay(object sender, RoutedEventArgs e)
    {
        if (failure != null && !Ready)
        {
            Active.Retry();
            return;
        }
        Player.Playing = !Player.Playing;
        last = time.Elapsed.TotalSeconds;
        ShowFrame();
    }

    private void KeyPress(object sender, KeyEventArgs e)
    {
        if (page != StudioPage.Motions || Keyboard.Modifiers != ModifierKeys.None) return;
        // Leave control activation and sidebar navigation to WPF.
        if (Keyboard.FocusedElement is Button && e.Key == Key.Space) return;
        if (Keyboard.FocusedElement is RadioButton && e.Key is Key.Up or Key.Down) return;
        switch (e.Key)
        {
            case Key.Left or Key.Up: Previous(sender, e); break;
            case Key.Right or Key.Down: Next(sender, e); break;
            case Key.Space: if (!e.IsRepeat) TogglePlay(sender, e); break;
            default: return;
        }
        e.Handled = true;
    }

    private void Retry(object sender, RoutedEventArgs e) => Active.RetryFromPanel();

    private void ToggleWalk(object sender, RoutedEventArgs e) => SetAll(!group.Pets.All(p => p.WantsWalk));

    internal void SetAll(bool start)
    {
        if (closed) return;
        configuring = true;
        try
        {
            foreach (var pet in group.Pets) pet.SetWalk(start);
        }
        finally { configuring = false; }
        OnPetChanged(Active);
    }
}
