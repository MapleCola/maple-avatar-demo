using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Avatar;

public partial class WalkSettings : UserControl
{
    private PetGroup? group;
    private PetSession? selected;
    private bool binding, sliding;

    public WalkSettings()
    {
        InitializeComponent();
        Trait.ItemsSource = SocialText.Traits;
        Walk.ItemsSource = Jump.ItemsSource = Climb.ItemsSource = Life.ItemsSource = Activity.Labels;
        Rate.ItemsSource = new[] { "4 FPS", "6 FPS", "8 FPS", "10 FPS", "12 FPS" };
        Relation.ItemsSource = SocialText.Bonds;
        Distance.ItemsSource = SocialText.Ranges;
        foreach (var list in new[] { Trait, Walk, Jump, Climb, Life, Rate, Relation, Distance })
            list.SelectionChanged += ChoiceChanged;
        High.Click += (_, _) => Apply();
        MoveButton.Click += (_, _) => group?.Space.SetDirectDrag(MoveButton.IsChecked == true);
        WindowRulesButton.Click += (_, _) =>
        {
            FinishDrag();
            new WindowRuleDialog(WindowRules.Current) { Owner=Window.GetWindow(this) }.ShowDialog();
        };
        foreach (var slider in new[] { Speed, PetSize })
        {
            slider.ValueChanged += (_, _) => { if (!binding) Apply(); };
            slider.AddHandler(Thumb.DragStartedEvent, new DragStartedEventHandler((_, _) => sliding = true), true);
            slider.AddHandler(Thumb.DragCompletedEvent, new DragCompletedEventHandler((_, _) => FinishDrag()), true);
        }
        Compare.Click += (_, _) =>
        {
            if (group == null || group.Pets.Count != 2) return;
            FinishDrag();
            SocialDialog.Edit(group, Window.GetWindow(this));
            Bind(group);
        };
    }

    internal void FinishDrag()
    {
        if (!sliding) return;
        sliding = false;
        Apply();
    }

    private void ChoiceChanged(object sender, SelectionChangedEventArgs args)
    {
        if (binding || selected == null) return;
        // Ctrl-click must not clear a required option.
        if (sender is ListBox { SelectedIndex: -1 } list && args.RemovedItems.Count != 0)
        {
            binding = true;
            try { list.SelectedItem = args.RemovedItems[0]; }
            finally { binding = false; }
            return;
        }
        Apply();
    }

    // A batch edit can come from the comparison window. Loader notifications
    // should not reset keyboard focus or move a slider while it is being dragged.
    internal void Sync(PetGroup sessions)
    {
        if (binding || sliding) return;
        var actor = sessions.Current.Actor;
        var space = sessions.Space;
        if (selected != sessions.Current || Trait.SelectedIndex != (int)actor.Trait ||
            Walk.SelectedIndex != Activity.Index(actor.Options.Walking) ||
            Jump.SelectedIndex != Activity.Index(actor.Options.Jumping) ||
            Climb.SelectedIndex != Activity.Index(actor.Options.RailLevel) ||
            Life.SelectedIndex != Activity.Index(actor.Options.Lifestyle) ||
            High.IsChecked != actor.Options.HighJump || PetSize.Value != actor.SizePercent ||
            Speed.Value != actor.SpeedPercent || Rate.SelectedIndex != (space.MotionFps - 4) / 2 ||
            Relation.SelectedIndex != (int)space.Relationship || Distance.SelectedIndex != (int)space.Range)
            Bind(sessions);
    }

    internal void Bind(PetGroup sessions)
    {
        binding = true;
        try
        {
            group = sessions;
            selected = group.Current;
            var actor = selected.Actor;
            var pair = group.Pets.Count == 2;
            PairBar.Visibility = pair ? Visibility.Visible : Visibility.Collapsed;
            Trait.SelectedIndex = (int)actor.Trait;
            Walk.SelectedIndex = Activity.Index(actor.Options.Walking);
            Jump.SelectedIndex = Activity.Index(actor.Options.Jumping);
            Climb.SelectedIndex = Activity.Index(actor.Options.RailLevel);
            Life.SelectedIndex = Activity.Index(actor.Options.Lifestyle);
            High.IsChecked = actor.Options.HighJump;
            Speed.Value = actor.SpeedPercent;
            PetSize.Value = actor.SizePercent;
            MoveButton.IsChecked = group.Space.DirectDrag;
            TrayAlerts.IsChecked = group.Settings.ShowTrayNotice;
            Rate.SelectedIndex = (group.Space.MotionFps - 4) / 2;
            Relation.SelectedIndex = (int)group.Space.Relationship;
            Distance.SelectedIndex = (int)group.Space.Range;
            foreach (var (control, name) in new (Control, string)[] {
                (Trait, "성격"), (Walk, "걷기"), (Jump, "점프"), (Climb, "밧줄·사다리"), (Life, "생활 행동"),
                (Speed, "이동 속도"), (PetSize, "크기"), (High, "높은 창으로 점프") })
                AutomationProperties.SetName(control, selected.Spec.Caption + " " + name);
            UpdatePercentages();
        }
        finally { binding = false; }
    }

    private void UpdatePercentages()
    {
        SpeedText.Text = $"{Speed.Value:0}%";
        SizeText.Text = $"{PetSize.Value:0}%";
    }

    private void Apply()
    {
        if (binding || group == null || selected == null || selected != group.Current) return;
        UpdatePercentages();
        // Keep the value live while dragging. Persist only once at release.
        if (sliding) return;
        var first = group.Pets[0];
        var second = group.Pets.Count == 2 ? group.Pets[1] : null;
        var trait = (Temper)Trait.SelectedIndex;
        var options = selected.Actor.Options with {
            HighJump = High.IsChecked == true, Walking = Activity.At(Walk.SelectedIndex),
            Jumping = Activity.At(Jump.SelectedIndex), Climbing = Activity.At(Climb.SelectedIndex),
            Lifestyle = Activity.At(Life.SelectedIndex)
        };
        int speed = (int)Math.Round(Speed.Value / 5) * 5;
        int size = (int)Math.Round(PetSize.Value / WalkTrack.SizeStep) * WalkTrack.SizeStep;
        group.SetMotionFps(4 + 2 * Rate.SelectedIndex);
        group.SetSocial(selected == first ? trait : first.Actor.Trait,
            selected == second ? trait : second?.Actor.Trait ?? default, (Bond)Relation.SelectedIndex,
            selected == first ? speed : null, selected == second ? speed : null,
            selected == first ? size : null, selected == second ? size : null,
            selected == first ? options : null, selected == second ? options : null,
            (NoticeRange)Distance.SelectedIndex);
    }
}
