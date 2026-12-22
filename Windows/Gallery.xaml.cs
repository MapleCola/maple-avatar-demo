using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
    private readonly TextBlock[] alerts = new TextBlock[Motion.All.Length];
    private readonly Button[] thumbs = new Button[5];
    private readonly SpriteView[] previews = new SpriteView[5];
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0, 111, 98));
    private static readonly Brush Line = new SolidColorBrush(Color.FromRgb(210, 225, 222));
    private static readonly Brush Soft = new SolidColorBrush(Color.FromRgb(226, 245, 239));
    private readonly SavedKey? savedKey;
    private Roster? roster;
    private IDisposable? tray;
    private string? failure => Active.Failure;
    private double last;
    private bool configuring, hideOnWalk, hiddenForWalk, closed, suspended;
    private bool parked, exiting;
    internal bool Walking => group.Pets.Any(p => p.Walking);
    private bool Requested => group.Pets.Any(p => p.WantsWalk);
    private readonly Button[] labels = new Button[2], actions = new Button[2];
    private readonly TextBlock[] names = new TextBlock[2], states = new TextBlock[2];
    private bool Ready => Library.Groups[Player.Current].All(s => !s.Pending);

    public Gallery() : this(new PetGroup(), (g, commands) => new WalkTray(g, commands)) { }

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
        group.Space.ModeChanged += UpdateCards;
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
        Icon = Logo.Source = icon;
        foreach (var m in Motion.All)
        {
            var row = new DockPanel { ToolTip = $"{m.Code}  {m.Official} · {m.Count}장" };
            var code = new TextBlock { Text = m.Code, FontFamily = new FontFamily("Consolas"), FontSize = 13,
                Width = 39, Opacity = 0.8, VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(code);
            var alert = alerts[m.Id] = new TextBlock { FontWeight = FontWeights.Bold };
            DockPanel.SetDock(alert, Dock.Right);
            row.Children.Add(alert);
            row.Children.Add(new TextBlock { Text = m.Name, FontSize = 13 });
            System.Windows.Automation.AutomationProperties.SetName(row, $"{m.Code} {m.Name}");
            // Preserve selection colors when the next row scrolls into the viewport.
            List.Items.Add(new ListBoxItem { Content = row });
        }
        for (int i = 0; i < thumbs.Length; i++)
        {
            int k = i;
            previews[i] = new SpriteView { Preview = true, Height = 52, Width = 67 };
            var b = thumbs[i] = new Button { Margin = new Thickness(4,0,4,0), Width = 78, Height = 64,
                Padding = new Thickness(3), BorderThickness = new Thickness(2), Foreground = Accent };
            b.Click += (_, _) => { Player.Freeze(k); ShowFrame(); };
            System.Windows.Automation.AutomationProperties.SetName(b, $"{k+1}번째 프레임 고정");
            Thumbs.Children.Add(b);
        }
        timer.Tick += OnTick;
        void RegisterSupport() => group.RegisterGallery(!closed && IsVisible &&
            WindowState == WindowState.Normal ? new System.Windows.Interop.WindowInteropHelper(this).Handle : 0);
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
            // The tray must be available before the last visible window goes away.
            e.Cancel = true;
            HideViewer();
        };
        Closed += (_, _) =>
        {
            closed = true;
            group.RegisterGallery(0);
            timer.Stop();
            timer.Tick -= OnTick;
            group.Changed -= OnPetChanged;
            group.Space.ModeChanged -= UpdateCards;
            ClearImages();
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

    private void HideViewerClick(object sender, RoutedEventArgs e) => HideViewer();
    internal void ExitApp()
    {
        if (closed || exiting) return;
        exiting = true;
        Close();
    }

    private bool EnsureTray()
    {
        if (tray != null) return true;
        try
        {
            tray = createTray(group, new TrayCommands(ShowViewer, () => SetAll(false), ExitApp));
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
                "아바타 산책", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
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
        timer.Stop();
        ClearImages();
        group.SetViewer(false);
    }

    internal void ResumeViewer()
    {
        suspended = false;
        group.SetViewer(true);
        last = time.Elapsed.TotalSeconds;
        Refresh();
    }

    private void UpdateTimer()
    {
        timer.IsEnabled = !closed && !suspended && IsVisible && WindowState != WindowState.Minimized && Player.Playing;
    }

    private void OnTick(object? sender, EventArgs args) => Tick();

    private void BuildCards()
    {
        for (int i = 0; i < 2; i++)
        {
            int k = i;
            var card = new DockPanel { Margin = new Thickness(5, 0, 5, 0) };
            var action = actions[i] = new Button { Width = 88, Margin = new Thickness(6,0,0,0), Padding = new Thickness(4,6,4,6) };
            action.Click += (_, _) =>
            {
                var pet = group.Pets[k];
                pet.SetWalk(!pet.WantsWalk);
            };
            DockPanel.SetDock(action, Dock.Right);
            card.Children.Add(action);
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            names[i] = new TextBlock { MaxWidth = 122, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center };
            states[i] = new TextBlock { FontSize = 12, Margin = new Thickness(10,0,0,0),
                VerticalAlignment = VerticalAlignment.Center };
            row.Children.Add(names[i]);
            row.Children.Add(states[i]);
            var label = labels[i] = new Button { Content = row, Padding = new Thickness(5,8,5,8) };
            label.Click += (_, _) =>
            {
                FocusPet(k);
            };
            card.Children.Add(label);
            PetCards.Children.Add(card);
        }
    }

    internal void FocusPet(int index)
    {
        group.Focus(group.Pets[index]);
        last = time.Elapsed.TotalSeconds;
        Refresh();
    }

    private void UpdateCards()
    {
        bool pair = group.Pets.Count == 2;
        HideButton.Visibility = Walking ? Visibility.Visible : Visibility.Collapsed;
        PairBar.Visibility = pair ? Visibility.Visible : Visibility.Collapsed;
        Mode.Text = Active.Spec.Character == null ? (pair ? Active.Spec.Name : "오프라인 샘플") : Active.Spec.Name;
        Mode.ToolTip = Active.Spec.Caption;
        WalkButton.Content = pair ? (Requested ? "모두 중지" : "함께 산책") :
            (Walking ? "산책 종료" : Requested ? "준비 취소" : "산책 시작");
        if (!pair) return;
        var space = group.Space;
        BondLabel.Content = "둘의 관계   ·   " + SocialText.Bonds[(int)space.Relationship] + "  ›";
        PreviewRelation.Text = space.Moving ? "원하는 위치에서 마우스 버튼을 놓으세요." :
            SocialText.Examples[(int)space.Relationship];
        MoveButton.IsEnabled = Walking;
        MoveButton.Content = space.DirectDrag ? "바로 드래그 켜짐" : "바로 드래그 꺼짐";
        MoveButton.Background = space.DirectDrag ? Soft : Brushes.White;
        for (int i = 0; i < 2; i++)
        {
            var pet = group.Pets[i];
            var error = pet.WalkError ?? pet.Failure;
            var state = pet.Walking ? "산책 중" : pet.WantsWalk ? "준비 중" : error != null ? "오류" : "멈춤";
            names[i].Text = pet.Spec.Name;
            states[i].Text = SocialText.Traits[(int)pet.Actor.Trait] + " · " + state;
            states[i].Foreground = !pet.Walking && error != null ? Brushes.Firebrick : Accent;
            labels[i].Background = Active == pet ? Soft : Brushes.White;
            labels[i].BorderBrush = Active == pet ? Accent : Line;
            labels[i].ToolTip = pet.Spec.Caption + " · " + (error ?? "동작 보기");
            actions[i].Content = pet.Walking ? "중지" : pet.WantsWalk ? "취소" : error != null ? "다시 시도" : "시작";
            System.Windows.Automation.AutomationProperties.SetName(labels[i], $"{pet.Spec.Caption} 동작 보기 · {state}");
            System.Windows.Automation.AutomationProperties.SetName(actions[i], $"{pet.Spec.Name} 산책 {actions[i].Content}");
        }
    }

    internal void Start(Selection? input, bool onlyWalk = false)
        => Configure([new PetSpec(input)], onlyWalk);

    internal void Configure(PetSpec[] choices, bool onlyWalk)
    {
        configuring = true;
        hideOnWalk = suspended = onlyWalk;
        if (onlyWalk) { timer.Stop(); ClearImages(); }
        try { group.Configure(choices, !onlyWalk, onlyWalk || choices.Length == 2); }
        finally { configuring = false; }
        last = time.Elapsed.TotalSeconds;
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
        if (closed) return;
        hiddenForWalk = false;
        hideOnWalk = false;
        if (parked)
        {
            parked = false;
            tray?.Dispose();
            tray = null;
        }
        present(this);
        ResumeViewer();
    }

    private void Tick()
    {
        double t = time.Elapsed.TotalSeconds;
        double delta = Math.Clamp(t - last, 0, .09);
        last = t;
        if (!IsVisible || WindowState == WindowState.Minimized || !Player.Playing || !Ready) return;
        int id = Player.Current, frame = Player.Showing;
        Player.Advance(delta,Active.Actor.Tempo.Scale);
        if (id != Player.Current) Refresh();
        else if (frame != Player.Showing) ShowFrame();
    }

    private void UpdateProgress()
    {
        var n = Library.Loaded;
        Progress.Value = n + Library.Failed;
        ProgressLabel.Text = failure != null ? $"조회 중단   {n} / {Motion.Total}장" :
            Library.Failed > 0 ? $"{n} / {Motion.Total}장   ·   오류 {Library.Failed}장" :
            n == Motion.Total ? $"{n}장 준비 완료   ·   중복 {Library.Duplicates}장" : $"불러오는 중   {n} / {Motion.Total}장";
    }

    internal void Refresh()
    {
        if (suspended) return;
        var m = Player.Motion;
        Library.Display(m.Id);
        if (List.SelectedIndex != m.Id)
        {
            List.SelectedIndex = m.Id;
            List.ScrollIntoView(List.SelectedItem);
        }
        Heading.Text = m.Name;
        Code.Text = $"{m.Code}   {m.Official}";
        Count.Text = $"{m.Id + 1} / {Motion.All.Length}";
        UpdateCards();
        if (Library.Failed > 0 || alerts.Any(a => a.Text == "!"))
            for (int i = 0; i < alerts.Length; i++)
                alerts[i].Text = Library.Groups[i].Any(s => s.Error != null) ? "!" : "";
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
            button.ToolTip = $"{slot.Code} · " + (slot.Error ?? "이 장면에서 멈추기");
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
        FrameLabel.Text = $"프레임   {i + 1} / {Player.Motion.Count}";
        for (int j = 0; j < Player.Motion.Count; j++)
        {
            thumbs[j].BorderBrush = i == j ? Accent : Line;
            thumbs[j].Background = i == j ? Soft : Brushes.White;
        }
        Play.Content = failure != null && !Ready ? "다시 시도" : Player.Playing ? "Ⅱ   일시정지" : "▶   재생";
        Info.Text = Active.WalkError ?? failure ?? item.Error ?? (item.Duplicate != null ? $"{item.Code}  ·  {item.Duplicate}와 같은 이미지" :
            !Player.Playing ? $"{item.Code}  ·  일시정지" : Player.Motion.Count == 1 ?
            "한 장으로 된 동작입니다" : "프레임을 클릭하면 해당 장면에서 멈춥니다");
    }

    internal void Select(int id)
    {
        Player.Select(id);
        last = time.Elapsed.TotalSeconds;
        Refresh();
    }

    private void ListSelected(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedIndex >= 0 && List.SelectedIndex != Player.Current) Select(List.SelectedIndex);
    }
    private void Previous(object sender, RoutedEventArgs e) => Select(Player.Current - 1);
    private void Next(object sender, RoutedEventArgs e) => Select(Player.Current + 1);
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
        if (Keyboard.Modifiers != ModifierKeys.None) return;
        switch (e.Key)
        {
            case Key.Left or Key.Up: Previous(sender, e); break;
            case Key.Right or Key.Down: Next(sender, e); break;
            case Key.Space: if (!e.IsRepeat) TogglePlay(sender, e); break;
            default: return;
        }
        e.Handled = true;
    }

    private void EditHomework(object sender, RoutedEventArgs e) => HomeworkDialog.Edit(group, this);

    private void EditSocial(object sender, RoutedEventArgs e) => SocialDialog.Edit(group, this);

    private void SwitchMove(object sender, RoutedEventArgs e) =>
        group.Space.SetDirectDrag(!group.Space.DirectDrag);

    private void ConnectClick(object sender, RoutedEventArgs e) => OpenPicker();

    internal void OpenPicker(bool onlyWalk = false, bool automatic = false)
    {
        group.Space.SetMove(false, 0);
        var selected = group.Pets.Select(p => p.Spec.Character).OfType<Selection>().ToArray();
        var dialog = new ConnectWindow(roster, selected: selected, saved: savedKey, automatic: automatic) { Owner = this };
        if (dialog.ShowDialog() != true)
        {
            if (dialog.InvalidatePrevious)
            {
                roster = null;
                ConnectButton.Content = "캐릭터 연결";
            }
            return;
        }
        roster = dialog.Roster;
        ConnectButton.Content = roster == null ? "캐릭터 연결" : "캐릭터 변경";
        Configure(dialog.Choices, onlyWalk);
    }

    private void ToggleWalk(object sender, RoutedEventArgs e) => SetAll(!Requested);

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
