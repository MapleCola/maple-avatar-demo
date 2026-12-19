using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Avatar;

public partial class Gallery : Window
{
    internal readonly Player Player = new();
    internal Library Library { get; private set; } = new();
    private readonly Stopwatch time = Stopwatch.StartNew();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly TextBlock[] alerts = new TextBlock[Motion.All.Length];
    private readonly Button[] thumbs = new Button[5];
    private readonly SpriteView[] previews = new SpriteView[5];
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0, 111, 98));
    private static readonly Brush Line = new SolidColorBrush(Color.FromRgb(210, 225, 222));
    private static readonly Brush Soft = new SolidColorBrush(Color.FromRgb(226, 245, 239));
    private CancellationTokenSource? loading;
    private Selection? choice;
    private Roster? roster;
    private string? failure;
    private double last;
    private WalkWindow? walk;
    internal bool Walking => walk != null;
    private bool wantWalk, walkOnly;
    private bool Ready => Library.Groups[Player.Current].All(s => !s.Pending);

    public Gallery()
    {
        InitializeComponent();
        var work = SystemParameters.WorkArea;
        Width = Math.Min(Width, work.Width);
        Height = Math.Min(Height, work.Height);
        Progress.Maximum = Motion.Total;
        var logo = new CroppedBitmap(Sample.Make(Library.Groups[0][0]).Image, new Int32Rect(116, 108, 70, 64));
        Icon = Logo.Source = logo;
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
        timer.Tick += (_, _) => Tick();
        timer.Start();
        Closing += (_, e) =>
        {
            if (walk == null) return;
            e.Cancel = true;
            Hide();
        };
        Closed += (_, _) =>
        {
            timer.Stop();
            loading?.Cancel();
            loading?.Dispose();
        };
    }

    internal async void Start(Selection? input, bool onlyWalk = false, bool resume = false)
    {
        loading?.Cancel();
        loading?.Dispose();
        loading = new();
        var ct = loading.Token;
        if (!resume) walk?.Close();
        choice = input;
        failure = null;
        wantWalk = walkOnly = onlyWalk;
        if (!resume) Library = new Library();
        foreach (var mark in alerts) mark.Text = "";
        Player.Select(4);
        Player.Playing = true;
        Mode.ToolTip = null;
        Mode.Text = input == null ? "오프라인 샘플" : "연결 중";
        Refresh();
        try
        {
            using var source = input == null ? null : new Nexon();
            if (source != null)
            {
                await source.Connect(input!, ct);
                ct.ThrowIfCancellationRequested();
                Mode.Text = input!.Name;
                Mode.ToolTip = input.World;
            }
            int consecutive = 0;
            while (Library.Next(Player.Current, wantWalk) is { } slot)
            {
                ct.ThrowIfCancellationRequested();
                var previous = Library.Bounds;
                try
                {
                    var frame = source == null ? await Task.Run(() => Sample.Make(slot), ct) : await source.Load(slot, ct);
                    ct.ThrowIfCancellationRequested();
                    Library.Store(slot, frame);
                    consecutive = 0;
                }
                catch (LoadError ex)
                {
                    ct.ThrowIfCancellationRequested();
                    consecutive = ex.Kind == Problem.Connection ? consecutive + 1 : 0;
                    if (ex.Kind == Problem.Limit || consecutive >= 3) throw;
                    Library.Fail(slot, ex.Message);
                    alerts[slot.Motion.Id].Text = "!";
                }
                if (wantWalk && !Library.WalkSlots.Any(s => s.Pending)) BeginWalk();
                if (slot.Motion.Id == Player.Current || previous != Library.Bounds) Refresh();
                else UpdateProgress();
                if (walkOnly && walk != null) return;
                if (source != null) await Task.Delay(225, ct);
            }
            Refresh();
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (LoadError ex)
        {
            failure = ex.Message;
            wantWalk = false;
            Mode.Text = "연결 중단";
            Refresh();
        }
    }

    private void Tick()
    {
        double t = time.Elapsed.TotalSeconds;
        double delta = Math.Clamp(t - last, 0, .09);
        last = t;
        if (!IsVisible || WindowState == WindowState.Minimized || !Player.Playing || !Ready) return;
        int id = Player.Current, frame = Player.Showing;
        Player.Advance(delta);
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
        var m = Player.Motion;
        if (List.SelectedIndex != m.Id)
        {
            List.SelectedIndex = m.Id;
            List.ScrollIntoView(List.SelectedItem);
        }
        Heading.Text = m.Name;
        Code.Text = $"{m.Code}   {m.Official}";
        Count.Text = $"{m.Id + 1} / {Motion.All.Length}";
        WalkButton.Content = walk != null ? "산책 종료" : wantWalk ? "준비 취소" : "산책 시작";
        var group = Library.Groups[m.Id];
        var extent = Frame.Union(group.Select(s => s.Frame).OfType<Frame>());
        for (int i = 0; i < thumbs.Length; i++)
        {
            var button = thumbs[i];
            button.Visibility = i < m.Count ? Visibility.Visible : Visibility.Collapsed;
            if (i >= m.Count) continue;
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
        Info.Text = failure ?? item.Error ?? (item.Duplicate != null ? $"{item.Code}  ·  {item.Duplicate}와 같은 이미지" :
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
            Start(choice, walkOnly);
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

    private void ConnectClick(object sender, RoutedEventArgs e) => OpenPicker();

    internal void OpenPicker(bool onlyWalk = false)
    {
        var dialog = new ConnectWindow(roster) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        roster = dialog.Roster;
        ConnectButton.Content = roster == null ? "캐릭터 연결" : "캐릭터 변경";
        Start(dialog.Choice, onlyWalk);
    }

    private void ToggleWalk(object sender, RoutedEventArgs e)
    {
        if (walk != null) { walk.Close(); return; }
        if (wantWalk) { wantWalk = walkOnly = false; Refresh(); return; }
        if (Library.WalkSlots.Any(s => s.Pending))
        {
            if (failure != null)
            {
                Start(choice, true);
                return;
            }
            wantWalk = true;
            Refresh();
        }
        else BeginWalk();
    }

    private void BeginWalk()
    {
        wantWalk = false;
        try
        {
            var overlay = new WalkWindow(Library.ForWalk());
            overlay.Show();
            walk = overlay;
            walk.Closed += (_, _) =>
            {
                walk = null;
                if (!IsVisible) Close();
                else Refresh();
            };
            overlay.AddTray(() =>
            {
                Show();
                WindowState = WindowState.Normal;
                Activate();
                if (walkOnly) Start(choice, resume: true);
            });
            if (walkOnly) Hide();
            Refresh();
        }
        catch (LoadError error)
        {
            walkOnly = false;
            Refresh();
            MessageBox.Show(this, error.Message, "산책을 시작할 수 없습니다", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }
}
