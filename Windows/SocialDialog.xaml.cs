using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Avatar;

public partial class SocialDialog : Window
{
    private readonly PetGroup group;
    private readonly PetSession[] editing;
    internal SocialDialog(PetGroup group)
    {
        InitializeComponent();
        this.group = group;
        editing = group.Pets.ToArray();
        MaxHeight = SystemParameters.WorkArea.Height - 12;
        void Fill(int i, TextBlock label, ComboBox chooser)
        {
            var pet = group.Pets[i];
            label.Text = pet.Spec.Name;
            label.ToolTip = pet.Spec.Caption;
            chooser.ItemsSource = SocialText.Traits;
            chooser.SelectedIndex = (int)pet.Actor.Trait;
            var walk = i == 0 ? FirstWalk : SecondWalk;
            var climb = i == 0 ? FirstClimb : SecondClimb;
            var jump = i == 0 ? FirstJump : SecondJump;
            var life = i == 0 ? FirstLife : SecondLife;
            walk.ItemsSource = jump.ItemsSource = climb.ItemsSource = life.ItemsSource = Activity.Labels;
            life.SelectedIndex = Activity.Index(pet.Actor.Options.Lifestyle);
            AutomationProperties.SetName(life,pet.Spec.Caption + " 생활 행동");
            walk.SelectedIndex = Activity.Index(pet.Actor.Options.Walking);
            climb.SelectedIndex = Activity.Index(pet.Actor.Options.RailLevel);
            jump.SelectedIndex = Activity.Index(pet.Actor.Options.Jumping);
            AutomationProperties.SetName(walk,pet.Spec.Caption + " 걷기");
            AutomationProperties.SetName(jump,pet.Spec.Caption + " 점프");
            AutomationProperties.SetName(climb,pet.Spec.Caption + " 밧줄·사다리");
            var speed = i == 0 ? FirstSpeed : SecondSpeed;
            for (int value = 75; value <= 125; value += 5) speed.Items.Add($"{value}%");
            speed.SelectedIndex = (pet.Actor.SpeedPercent - 75) / 5;
            var size = i == 0 ? FirstSize : SecondSize;
            for (int n = WalkTrack.Smallest; n <= WalkTrack.Largest; n += WalkTrack.SizeStep)
                size.Items.Add(n == 100 ? "100% · 기본" : $"{n}%");
            size.SelectedIndex = (pet.Actor.SizePercent - WalkTrack.Smallest) / WalkTrack.SizeStep;
            var high = i == 0 ? FirstHigh : SecondHigh;
            high.IsChecked = pet.Actor.Options.HighJump;
            AutomationProperties.SetName(high, pet.Spec.Caption + " 높은 창으로 점프");
            AutomationProperties.SetName(size, pet.Spec.Caption + " 캐릭터 크기");
            AutomationProperties.SetName(speed, pet.Spec.Caption + " 이동 속도");
            AutomationProperties.SetName(chooser, pet.Spec.Caption + " 성격");
        }
        for(int j=0;j<MotionTempo.Titles.Length;j++) {
            int fps=4+2*j;
            MotionRate.Items.Add($"{MotionTempo.Titles[j]}  ·  {fps} FPS"+(fps==MotionTempo.Default?"  ·  기본":""));
        }
        MotionRate.SelectedIndex=(group.Space.MotionFps-4)/2;
        Fill(0, FirstName, First);
        if (group.Pets.Count == 2)
        {
            Fill(1, SecondName, Second);
            DistanceChoice.ItemsSource = SocialText.Ranges;
            DistanceChoice.SelectedIndex = (int)group.Space.Range;
            Relation.ItemsSource = SocialText.Bonds;
            Relation.SelectedIndex = (int)group.Space.Relationship;
        }
        else
        {
            Tiles.Columns = 1;
            SecondTile.Visibility = Pair.Visibility = Visibility.Collapsed;
        }
    }

    internal static void Edit(PetGroup group, Window? owner = null)
    {
        group.Space.SetMove(false, 0);
        var dialog = new SocialDialog(group);
        if (owner is { IsVisible: true }) dialog.Owner = owner;
        else dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        dialog.ShowDialog();
    }

    internal void SaveChoices()
    {
        bool pair = group.Pets.Count == 2;
        if(MotionRate.SelectedIndex>=0)group.SetMotionFps(4+MotionRate.SelectedIndex*2);
        group.SetSocial((Temper)First.SelectedIndex,
            pair ? (Temper)Second.SelectedIndex : default, pair ? (Bond)Relation.SelectedIndex : default,
            75 + 5 * FirstSpeed.SelectedIndex, pair ? 75 + 5 * SecondSpeed.SelectedIndex : null,
            WalkTrack.Smallest + FirstSize.SelectedIndex * WalkTrack.SizeStep,
            pair ? WalkTrack.Smallest + SecondSize.SelectedIndex * WalkTrack.SizeStep : null,
            new WalkOptions(FirstHigh.IsChecked == true, group.Pets[0].Actor.Options.FramesPerSecond,
                Activity.At(FirstWalk.SelectedIndex),Activity.At(FirstJump.SelectedIndex),Activity.At(FirstLife.SelectedIndex),Activity.At(FirstClimb.SelectedIndex)),
            pair ? new WalkOptions(SecondHigh.IsChecked == true, group.Pets[1].Actor.Options.FramesPerSecond,
                Activity.At(SecondWalk.SelectedIndex),Activity.At(SecondJump.SelectedIndex),Activity.At(SecondLife.SelectedIndex),Activity.At(SecondClimb.SelectedIndex)) : null,
            pair ? (NoticeRange)DistanceChoice.SelectedIndex : null);
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        if (!editing.SequenceEqual(group.Pets))
        {
            Warning.Text = "산책 캐릭터가 바뀌었습니다. 창을 닫고 다시 설정해 주세요.";
            Warning.Visibility = Visibility.Visible;
            ApplyButton.IsEnabled = false;
            return;
        }
        SaveChoices();
        if (group.Settings.Saved || Warning.IsVisible) DialogResult = true;
        else
        {
            Warning.Visibility = Visibility.Visible;
            ApplyButton.Content = "닫기";
        }
    }
}
