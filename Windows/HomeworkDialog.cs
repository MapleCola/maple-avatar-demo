using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Avatar;

internal sealed class HomeworkDialog : Window
{
    private static readonly Brush Ink = ColorOf(24, 50, 63), Muted = ColorOf(65, 91, 99),
        Accent = ColorOf(0, 102, 89), Paper = ColorOf(242, 248, 247), Line = ColorOf(200, 222, 216);
    private static SolidColorBrush ColorOf(byte r, byte g, byte b)
    {
        var brush = new SolidColorBrush(Color.FromRgb(r,g,b));
        brush.Freeze();
        return brush;
    }

    private static TextBlock Label(string text, double size, Brush brush, bool bold = false) => new()
    {
        Text = text, Foreground = brush, FontSize = size, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, VerticalAlignment = VerticalAlignment.Center
    };

    private static Button Command(string text) => new()
    {
        Content = text, Background = Brushes.White, BorderBrush = Line, Foreground = Ink,
        Padding = new Thickness(14,6,14,6), FontWeight = FontWeights.SemiBold, FontSize = 13
    };

    internal sealed class Card : Border
    {
        private readonly Homework state;
        private readonly Preferences preferences;
        internal readonly CheckBox Master = Check("머리 위 표시");
        internal readonly CheckBox Boss = Check("주간 보스");
        internal readonly CheckBox Park = Check("일반 몬스터파크");
        internal readonly Button Refresh = Command("새로 고침");
        internal readonly TextBlock BossValue = Label("", 13, Ink), ParkValue = Label("", 13, Ink);
        internal readonly TextBlock NameTag, Status = Label("", 12, Muted);
        private readonly TextBlock warning = Label("이번 실행에만 적용됩니다. 설정 파일을 확인해 주세요.", 12, Brushes.Firebrick);

        private static CheckBox Check(string title) => new()
        {
            Content = title, Foreground = Ink, FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center
        };

        internal Card(PetSession pet, Preferences preferences)
        {
            state = pet.Homework;
            this.preferences = preferences;
            Padding = new Thickness(15,13,15,12);
            CornerRadius = new CornerRadius(12);
            Background = Paper;
            BorderBrush = Line;
            BorderThickness = new Thickness(1);
            Margin = new Thickness(0,0,0,12);
            var stack = new StackPanel();
            Child = stack;
            var header = new DockPanel();
            DockPanel.SetDock(Master, Dock.Right);
            header.Children.Add(Master);
            NameTag = Label(pet.Spec.Caption + (state.Sample ? "   ·   합성 예시" : ""), 16, Accent, true);
            NameTag.Margin = new Thickness(0,0,10,0);
            header.Children.Add(NameTag);
            stack.Children.Add(header);
            void Row(CheckBox box, TextBlock detail)
            {
                var row = new DockPanel { Margin = new Thickness(0,12,0,0) };
                box.Width = 151;
                row.Children.Add(box);
                row.Children.Add(detail);
                stack.Children.Add(row);
            }
            Row(Boss, BossValue);
            Row(Park, ParkValue);
            var footer = new DockPanel { Margin = new Thickness(0,12,0,0) };
            DockPanel.SetDock(Refresh, Dock.Right);
            footer.Children.Add(Refresh);
            footer.Children.Add(Status);
            stack.Children.Add(footer);
            stack.Children.Add(warning);
            Master.IsChecked = (state.Choices & BadgeChoice.On) != 0;
            Boss.IsChecked = (state.Choices & BadgeChoice.Boss) != 0;
            Park.IsChecked = (state.Choices & BadgeChoice.Park) != 0;
            foreach (var control in new[] { Master, Boss, Park })
            {
                AutomationProperties.SetName(control, pet.Spec.Caption + " " + control.Content);
                control.Click += (_, _) => Apply();
            }
            AutomationProperties.SetName(Refresh, pet.Spec.Caption + " 숙제 새로 고침");
            Refresh.Click += (_, _) =>
            {
                if (!state.Pulse(true) && !state.Loading)
                    Status.Text = "다음 조회 대기 중 · 호출 간격은 최소 30초입니다.";
            };
            state.Changed += Update;
            state.Edit(true);
            Update();
        }

        internal void Apply() => state.Configure((Master.IsChecked == true ? BadgeChoice.On : 0) |
            (Boss.IsChecked == true ? BadgeChoice.Boss : 0) | (Park.IsChecked == true ? BadgeChoice.Park : 0));

        private void Update()
        {
            string Value(BadgeChoice option, ProgressLine line) =>
                (state.Choices & option) == 0 ? "선택 안 함" : !state.Enabled ? "선택 유지" : line.Detail;
            BossValue.Text = Value(BadgeChoice.Boss, state.Boss);
            ParkValue.Text = Value(BadgeChoice.Park, state.Park);
            Status.Text = state.Status;
            Refresh.IsEnabled = state.Enabled && !state.Loading;
            warning.Visibility = preferences.Saved ? Visibility.Collapsed : Visibility.Visible;
        }

        internal void Disconnect()
        {
            state.Changed -= Update;
            state.Edit(false);
        }
    }

    internal Card[] Cards { get; }
    internal HomeworkDialog(PetGroup group)
    {
        Title = "숙제 표시";
        FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
        FontSize = 14;
        Background = Brushes.White;
        Width = 562;
        SizeToContent = SizeToContent.Height;
        MaxHeight = Math.Max(240, SystemParameters.WorkArea.Height - 16);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        var root = new DockPanel { Margin = new Thickness(22,18,22,16) };
        Content = root;
        var heading = new StackPanel { Margin = new Thickness(0,0,0,15) };
        heading.Children.Add(Label("머리 위 숙제 표시", 22, Ink, true));
        var hint = Label("캐릭터별로 바로 적용됩니다. 표시를 꺼도 선택한 항목은 유지돼요.", 13, Muted);
        hint.Margin = new Thickness(0,6,0,0);
        heading.Children.Add(hint);
        DockPanel.SetDock(heading, Dock.Top);
        root.Children.Add(heading);
        var footer = new DockPanel { Margin = new Thickness(0,6,0,0) };
        var close = Command("닫기");
        close.IsCancel = true;
        close.IsDefault = true;
        DockPanel.SetDock(close, Dock.Right);
        footer.Children.Add(close);
        footer.Children.Add(Label("개인·월드 범위를 알 수 없으면 배지에는 ‘확인 전’이 표시됩니다.", 12, Muted));
        DockPanel.SetDock(footer, Dock.Bottom);
        root.Children.Add(footer);
        var list = new StackPanel();
        Cards = group.Pets.Select(p => new Card(p, group.Settings)).ToArray();
        foreach (var card in Cards) list.Children.Add(card);
        root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Closed += (_, _) => { foreach (var card in Cards) card.Disconnect(); };
    }

    internal static void Edit(PetGroup group, Window? owner = null)
    {
        group.Space.SetMove(false, 0);
        var dialog = new HomeworkDialog(group);
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
    }
}
