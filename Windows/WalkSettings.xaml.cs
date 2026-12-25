using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Avatar;

public partial class WalkSettings : UserControl
{
    private PetGroup? group;
    private bool binding, sliding;

    public WalkSettings()
    {
        InitializeComponent();
        Rate.ItemsSource = new[] { "4 FPS", "6 FPS", "8 FPS", "10 FPS", "12 FPS" };
        House.ItemsSource = new[] { "왼쪽", "오른쪽" };
        Emotes.ItemsSource = new[] { "기기 이모지", "캐릭터 얼굴" };
        Rate.SelectionChanged += GlobalChoice;
        House.SelectionChanged += GlobalChoice;
        Emotes.SelectionChanged += GlobalChoice;
        Loaded += (_,_) =>
        {
            DesktopActivities.HomeMoved += HomeMoved;
            if (group != null) Sync(group);
        };
        Unloaded += (_,_) => DesktopActivities.HomeMoved -= HomeMoved;
        ShowHome.Click += (_,_) =>
        {
            if (group == null) return;
            var plan=group.Space.Plan;
            plan.SetHome(plan.HomeSide, ShowHome.IsChecked == true);
        };
        MoveButton.Click += (_, _) => group?.Space.SetDirectDrag(MoveButton.IsChecked == true);
        WindowRulesButton.Click += (_, _) =>
        {
            FinishDrag();
            new WindowRuleDialog(WindowRules.Current) { Owner=Window.GetWindow(this) }.ShowDialog();
        };
        foreach (var slider in new[] { Speed, PetSize, HomeSize })
        {
            slider.ValueChanged += (_, _) => Apply();
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => sliding = true), true);
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => FinishDrag()), true);
        }
    }
    internal void FinishDrag()
    {
        if (!sliding) return;
        sliding = false;
        if (group != null) Sync(group);
    }

    private void GlobalChoice(object sender, SelectionChangedEventArgs args)
    {
        if (binding || group == null) return;
        // Ctrl-click must not clear a required option.
        if (sender is ListBox { SelectedIndex: -1 } list && args.RemovedItems.Count != 0)
        {
            binding = true;
            try { list.SelectedItem = args.RemovedItems[0]; }
            finally { binding = false; }
            return;
        }
        if (sender == Rate && Rate.SelectedIndex >= 0)
        {
            group.SetMotionFps(4 + 2 * Rate.SelectedIndex);
            group.Settings.Save();
            Saved?.Invoke();
        }
        else if (sender == House && House.SelectedIndex >= 0)
        {
            var plan = group.Space.Plan;
            int side = House.SelectedIndex == 0 ? -1 : 1;
            plan.SetHomeOffset(null);
            plan.SetHome(side,true);
            HomeMoved(plan);
        }
        else if (sender == Emotes && Emotes.SelectedIndex >= 0) Apply();
    }

    internal event Action? Saved;
    private static int HomeIndex(ActivityPlan plan) => plan.HomeOffset.HasValue ? -1 : plan.HomeSide < 0 ? 0 : 1;

    private void HomeMoved(ActivityPlan plan)
    {
        if (binding || group?.Space.Plan != plan) return;
        binding=true;
        try { SetHomeControls(plan); }
        finally { binding=false; }
    }

    private void SetHomeControls(ActivityPlan plan)
    {
        House.SelectedIndex = HomeIndex(plan);
        ShowHome.IsChecked = plan.HomeVisible;
        CustomLocation.Visibility = plan.HomeOffset.HasValue ? Visibility.Visible : Visibility.Collapsed;
    }

    // A focus or roster change must never rebind an in-progress slider.
    internal void Sync(PetGroup sessions)
    {
        if (binding || sliding) return;
        var settings=sessions.Settings;
        if (group != sessions || PetSize.Value != settings.SizePercent || Speed.Value != settings.SpeedPercent ||
            HomeSize.Value != settings.HomePercent || Emotes.SelectedIndex != (settings.UseFaceEmotes ? 1 : 0) ||
            AutoUpdate.IsChecked != settings.AutoUpdate ||
            Rate.SelectedIndex != (sessions.Space.MotionFps - 4) / 2 ||
            House.SelectedIndex != HomeIndex(sessions.Space.Plan) || ShowHome.IsChecked != sessions.Space.Plan.HomeVisible)
            Bind(sessions);
    }

    internal void Bind(PetGroup sessions)
    {
        binding = true;
        try
        {
            group = sessions;
            Speed.Value = group.Settings.SpeedPercent;
            PetSize.Value = group.Settings.SizePercent;
            HomeSize.Value = group.Settings.HomePercent;
            Emotes.SelectedIndex = group.Settings.UseFaceEmotes ? 1 : 0;
            MoveButton.IsChecked = group.Space.DirectDrag;
            TrayAlerts.IsChecked = group.Settings.ShowTrayNotice;
            AutoUpdate.IsChecked = group.Settings.AutoUpdate;
            Rate.SelectedIndex = (group.Space.MotionFps - 4) / 2;
            SetHomeControls(group.Space.Plan);
            UpdatePercentages();
        }
        finally { binding = false; }
    }
    private void UpdatePercentages()
    {
        SpeedText.Text = $"{Speed.Value:0}%";
        SizeText.Text = $"{PetSize.Value:0}%";
        HomeSizeText.Text = $"{HomeSize.Value:0}%";
    }

    private void Apply()
    {
        if (binding || group == null || Emotes.SelectedIndex<0) return;
        UpdatePercentages();
        static int Percent(Slider value) => (int)Math.Round(value.Value / 5) * 5;
        group.SetGlobalAppearance(Percent(Speed),Percent(PetSize),Percent(HomeSize),Emotes.SelectedIndex==1);
    }
}
