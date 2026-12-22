using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Avatar;

public partial class SocialDialog : Window
{
    private readonly PetGroup group;
    internal SocialDialog(PetGroup group)
    {
        InitializeComponent();
        this.group = group;
        MaxHeight = SystemParameters.WorkArea.Height - 12;
        void Fill(int i, TextBlock label, ComboBox chooser)
        {
            var pet = group.Pets[i];
            label.Text = pet.Spec.Name;
            label.ToolTip = pet.Spec.Caption;
            chooser.ItemsSource = SocialText.Traits;
            chooser.SelectedIndex = (int)pet.Actor.Trait;
            var walk = i == 0 ? FirstWalk : SecondWalk;
            var jump = i == 0 ? FirstJump : SecondJump;
            walk.ItemsSource = jump.ItemsSource = Activity.Labels;
            walk.SelectedIndex = Activity.Index(pet.Actor.Options.Walking);
            jump.SelectedIndex = Activity.Index(pet.Actor.Options.Jumping);
            AutomationProperties.SetName(walk,pet.Spec.Caption + " 걷기");
            AutomationProperties.SetName(jump,pet.Spec.Caption + " 점프·등반");
            var speed = i == 0 ? FirstSpeed : SecondSpeed;
            for (int value = 75; value <= 125; value += 5) speed.Items.Add($"{value}%");
            speed.SelectedIndex = (pet.Actor.SpeedPercent - 75) / 5;
            var size = i == 0 ? FirstSize : SecondSize;
            for (int n = WalkTrack.Smallest; n <= WalkTrack.Largest; n += WalkTrack.SizeStep)
                size.Items.Add(n == 100 ? "100% · 기본" : $"{n}%");
            size.SelectedIndex = (pet.Actor.SizePercent - WalkTrack.Smallest) / WalkTrack.SizeStep;
            var fps = i == 0 ? FirstFps : SecondFps;
            for (int n = Stride.Slowest; n <= Stride.Fastest; n++)
                fps.Items.Add(n == Stride.DefaultFps ? $"초당 {n}장 · 기본" : $"초당 {n}장");
            fps.SelectedIndex = pet.Actor.Options.FramesPerSecond - Stride.Slowest;
            var high = i == 0 ? FirstHigh : SecondHigh;
            high.IsChecked = pet.Actor.Options.HighJump;
            AutomationProperties.SetName(fps, pet.Spec.Caption + " 걷기 프레임 속도");
            AutomationProperties.SetName(high, pet.Spec.Caption + " 높은 창으로 점프");
            AutomationProperties.SetName(size, pet.Spec.Caption + " 캐릭터 크기");
            AutomationProperties.SetName(speed, pet.Spec.Caption + " 이동 속도");
            AutomationProperties.SetName(chooser, pet.Spec.Caption + " 성격");
        }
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

    private void Describe(object sender, SelectionChangedEventArgs e)
    {
        if (Relation.SelectedIndex >= 0) Example.Text = SocialText.Examples[Relation.SelectedIndex];
    }

    internal void SaveChoices()
    {
        bool pair = group.Pets.Count == 2;
        group.SetSocial((Temper)First.SelectedIndex,
            pair ? (Temper)Second.SelectedIndex : default, pair ? (Bond)Relation.SelectedIndex : default,
            75 + 5 * FirstSpeed.SelectedIndex, pair ? 75 + 5 * SecondSpeed.SelectedIndex : null,
            WalkTrack.Smallest + FirstSize.SelectedIndex * WalkTrack.SizeStep,
            pair ? WalkTrack.Smallest + SecondSize.SelectedIndex * WalkTrack.SizeStep : null,
            new WalkOptions(FirstHigh.IsChecked == true, Stride.Slowest + FirstFps.SelectedIndex,
                Activity.At(FirstWalk.SelectedIndex),Activity.At(FirstJump.SelectedIndex)),
            pair ? new WalkOptions(SecondHigh.IsChecked == true, Stride.Slowest + SecondFps.SelectedIndex,
                Activity.At(SecondWalk.SelectedIndex),Activity.At(SecondJump.SelectedIndex)) : null,
            pair ? (NoticeRange)DistanceChoice.SelectedIndex : null);
    }

    private void Apply(object sender, RoutedEventArgs e)
    {
        SaveChoices();
        if (group.Settings.Saved || Warning.IsVisible) DialogResult = true;
        else
        {
            Warning.Visibility = Visibility.Visible;
            ApplyButton.Content = "닫기";
        }
    }
}
