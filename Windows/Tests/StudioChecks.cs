using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Avatar;

internal static partial class Checks
{
    // Offline WPF harness. Exercise the same controls as the sidebar and tray.
    private static async Task CheckStudio()
    {
        ActivityWindowChecks.Run();
        CheckActivityMenu();
        CheckWindowsEmoji();
        CheckPresencePanel();
        CheckSixPresence();
        using (var empty = new PetGroup(automatic:true))
        {
            var controls=new WalkSettings();
            controls.Bind(empty);
            Check(controls.Emotes.SelectedIndex==1 && empty.Settings.UseFaceEmotes && empty.Space.Plan.UseFaceEmotes,
                "an unset emotion preference starts with each character's own face");
            controls.Emotes.SelectedIndex=0;
            controls.Bind(empty);
            Check(controls.Emotes.SelectedIndex==0 && !empty.Settings.UseFaceEmotes && !empty.Space.Plan.UseFaceEmotes,
                "rebinding the settings page preserves an explicit device emoji choice");
            controls.Speed.Value=120;
            controls.PetSize.Value=75;
            controls.HomeSize.Value=130;
            controls.Emotes.SelectedIndex=1;
            Check(empty.Pets.Count==0 && empty.Settings.SpeedPercent==120 && empty.Settings.SizePercent==75 &&
                empty.Space.Plan.HomePercent==130 && empty.Space.Plan.UseFaceEmotes,
                "settings are usable with no selected character");
            empty.Configure(PetSpec.Samples(6),false,false);
            Check(empty.Pets.All(p=>p.Actor.SpeedPercent==120 && p.Actor.SizePercent==75),
                "the next six walkers receive settings chosen with an empty list");
        }
        await CheckSixStudio();
        using var group = new PetGroup(windows: (f,i) => new Surface(f,i));
        TrayCommands? tray = null;
        int restores = 0;
        var studio = new Gallery(group, (_, commands) => { tray = commands; return new TrayProbe(); },
            present: _ => restores++);
        try
        {
            Check(studio.Title=="메이플 파트너" && PetUpdate.Product=="메이플 파트너.exe",
                "the window and the distributed file use the partner name");
            const string folder=@"C:\Apps";
            foreach (string name in new[]{"메이플 파트너.exe","메이플 펫.exe"})
                Check(WindowsInstall.InstalledFile(folder,folder+"\\"+name)==folder+"\\"+name &&
                    WindowsInstall.InstalledFile(folder,@"C:\Other\"+name)==null,
                    "only the adjacent running installation is eligible for replacement");
            Check(WindowsInstall.InstalledFile(folder,@"C:\Apps\copy.exe")==null,
                "an arbitrary executable is not an update target");
            studio.Start(null);
            var walk = studio.SettingsPage;
            Check(studio.Page == StudioPage.Home && studio.HomeButton.IsChecked == true &&
                studio.Library.Loaded == 0 && studio.ReleasedViewer && group.Settings.Saved &&
                !group.Current.Homework.Scheduled && studio.HomePage.Pet == group.Current,
                "hidden home does not poll or load gallery art");
            studio.SocialButton.IsChecked = true;
            Check(studio.HomePage.Pet == null && studio.Mode.Visibility==Visibility.Collapsed &&
                string.IsNullOrEmpty(studio.Mode.Text) && walk.Speed.IsEnabled && walk.PetSize.IsEnabled &&
                walk.HomeSize.IsEnabled && walk.HomeSize.Minimum==65 && walk.HomeSize.Maximum==180 &&
                walk.HomeSize.TickFrequency==5 && walk.Emotes.SelectedIndex==1 &&
                new[] { "Trait", "Walk", "Jump", "Climb", "Life", "High", "Relation", "Distance", "Compare", "Partner" }
                    .All(name => walk.FindName(name) == null),
                "one global page with three sliders and character faces by default, without a character heading");
            studio.Configure(PetSpec.Samples(true), false);
            await Until(() => group.Pets.All(p => p.Walking && !p.Loading));
            CheckTaskEntry(group);
            var content = (FrameworkElement)studio.Content;
            foreach (var size in new[] { new Size(674, 417), new Size(780, 591) })
            {
                content.Measure(size);
                content.Arrange(new Rect(size));
                content.UpdateLayout();
                Check(walk.Speed.ActualWidth > 180 && walk.HomeSize.ActualWidth > 180 &&
                    walk.Emotes.ActualWidth >= 300 && walk.Rate.ActualWidth >= 300 &&
                    walk.House.ActualWidth >= 300 && studio.WalkButton.ActualWidth > 70 && walk.Scroller.ViewportHeight > 280,
                    $"studio at {size} has readable choices and scrollable settings");
            }
            var previous = group.Pets.Select(p => (p.Actor.Trait,p.Actor.Options)).ToArray();
            walk.Speed.Value = 85;
            walk.PetSize.Value = 135;
            walk.HomeSize.Value = 180;
            walk.Emotes.SelectedIndex = 1;
            walk.Rate.SelectedIndex = 4;
            walk.House.SelectedIndex = 0;
            Check(group.Space.Plan.HomeSide == -1 && group.Space.Plan.HomeVisible, "home at left");
            walk.ShowHome.IsChecked=false;
            walk.ShowHome.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!group.Space.Plan.HomeVisible && group.Space.Plan.HomeSide == -1, "hide without losing side");
            studio.FocusPet(1);
            Check(walk.House.SelectedIndex == 0 && walk.ShowHome.IsChecked==false && walk.Rate.SelectedIndex == 4 &&
                walk.PetSize.Value == 135 && walk.Speed.Value == 85 && walk.Emotes.SelectedIndex==1 &&
                group.Space.Plan.HomePercent==180 && group.Space.Plan.UseFaceEmotes &&
                group.Pets.All(p=>p.Actor.SizePercent==135 && p.Actor.SpeedPercent==85) &&
                studio.Page==StudioPage.Walk && studio.Mode.Visibility==Visibility.Collapsed,
                "the sidebar focus leaves all global values intact");
            DesktopActivities.MoveHome(group.Space.Plan,new Point(.5,.4));
            walk.Sync(group);
            walk.HomeSize.Value=65;
            walk.Emotes.SelectedIndex=0;
            Check(group.Space.Plan.HomeOffset==new Point(.5,.4) && !group.Space.Plan.HomeVisible &&
                group.Space.Plan.HomePercent==65 && !group.Space.Plan.UseFaceEmotes,
                "resizing or changing the face while hidden keeps the dragged location");
            walk.ShowHome.IsChecked=true;
            walk.ShowHome.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(walk.House.SelectedIndex==-1 && walk.CustomLocation.Visibility==Visibility.Visible &&
                group.Space.Plan.HomeOffset.HasValue && group.Space.Plan.HomeVisible, "show a free home without relocating it");
            walk.House.SelectedIndex = 1;
            walk.Speed.Value = 115;
            walk.PetSize.Value = 90;
            studio.FocusPet(0);
            Check(group.Space.Plan.HomeVisible && group.Space.Plan.HomeSide == 1 && walk.House.SelectedIndex == 1 &&
                !group.Space.Plan.HomeOffset.HasValue && walk.CustomLocation.Visibility==Visibility.Collapsed &&
                walk.Speed.Value == 115 && walk.PetSize.Value == 90 &&
                walk.Emotes.SelectedIndex==0 && !group.Settings.UseFaceEmotes && !group.Space.Plan.UseFaceEmotes &&
                group.Pets.All(p=>p.Actor.SizePercent==90 && p.Actor.SpeedPercent==115) && group.Space.MotionFps == 12 &&
                group.Pets.Select(p => (p.Actor.Trait,p.Actor.Options)).SequenceEqual(previous),
                "a chosen edge restores anchoring and all other settings survive switching");
            studio.GalleryButton.IsChecked = true;
            await Until(() => studio.Library.Loaded == Motion.Total);
            studio.Select(2);
            studio.Player.Freeze(1);
            studio.Refresh();
            var second = group.Pets[1];
            int before = second.Library.Loaded;
            second.ShowDetails();
            Check(restores == 1 && studio.Page == StudioPage.Home && studio.HomeButton.IsChecked == true &&
                studio.ReleasedViewer && studio.HomePage.Schedule.Rows.Children.Count == 5 &&
                studio.HomePage.Pet == second && group.Current == second &&
                studio.HomePage.NameText.Text == second.Spec.Name && studio.HomePage.Schedule.State == second.Homework &&
                !second.Loading && second.Library.Loaded == before, "B opens from A's motion preview without either gallery loading");
            studio.FocusPet(0);
            Check(studio.HomePage.Pet == group.Pets[0] && studio.HomePage.Schedule.State == group.Pets[0].Homework,
                "switching home back to A rebinds both the portrait and scheduler");
            foreach (var size in new[] { new Size(674,417), new Size(780,591) })
            {
                content.Measure(size);
                content.Arrange(new Rect(size));
                content.UpdateLayout();
                Check(studio.HomePage.Schedule.Rows.ActualWidth > 360 && studio.HomePage.Portrait.ActualHeight > 95 &&
                    studio.HomePage.Scroller.ViewportHeight > 280, $"home fits portrait and scrollable task list at {size}");
            }
            var negative = new DesktopArea(new Rect(-2560, -160, 2560, 1390), 1.5);
            foreach (var monitor in new[] { negative, new DesktopArea(new Rect(0,0,800,580),2) })
                foreach (var point in new[] { monitor.Work.TopLeft, monitor.Work.BottomRight,
                    monitor.Work.TopRight, monitor.Work.BottomLeft })
                    Check(monitor.Work.Contains(PetMenu.Position(monitor, point, new Rect(point,new Size(88,112)))),
                        "context stays on its own work area at each corner and display scale");

            studio.ConnectButton.IsChecked = true;
            var account = (ConnectionPanel)studio.ConnectHost.Content;
            account.Secret.Password = "offline-only";
            studio.SocialButton.IsChecked = true;
            Check(studio.HomePage.Pet == null && studio.HomePage.Schedule.State == null && studio.ConnectHost.Content == null &&
                account.Secret.Password.Length == 0, "switching tabs clears unsubmitted credentials and detaches tasks");
            studio.HideViewer();
            tray!.Open(StudioPage.Motions);
            Check(restores == 2 && studio.Page == StudioPage.Motions && studio.Player.Current == 2 &&
                studio.Player.Showing == 1 && !studio.Player.Playing && group.Pets.All(p => p.Walking),
                "tray reopens selected tab, keeps frozen frame and does not stop either walk");
            studio.HideViewer();
            second.ShowDetails();
            Check(restores == 3 && studio.Page == StudioPage.Home && studio.HomePage.Pet == second &&
                studio.HomePage.Schedule.State == second.Homework && studio.ReleasedViewer,
                "B can also open home when the studio was hidden in the tray");
            studio.Configure(PetSpec.Samples(false),false);
            second.ShowDetails();
            Check(restores == 3 && studio.HomePage.Pet == group.Current && group.Current != second,
                "a stale menu for a removed pet never opens a replacement");
        }
        finally { studio.ExitApp(); }
    }

    private static async Task CheckSixStudio()
    {
        string[] names = ["민트 로봇", "보라 로봇", "하늘 로봇", "살구 로봇", "라임 로봇", "분홍 로봇"];
        Check(Program.SampleCount(["--six"]) == 6 && Program.SampleCount(["--sample","--pair"]) == 2 &&
            Program.SampleCount(["--sample","--count","7"]) == 1, "six shortcut, legacy pair and out-of-range count");
        foreach (string[] args in new string[][] { ["--six"], ["--count","6"], ["--count"],
            ["--count","0"], ["--count","x"], ["--count","7","--connect"] })
        {
            var normalized = Program.SampleArguments(args);
            Check(normalized.Contains("--sample") && Program.SkipSavedKey(args) && !ConnectionStart.Decide(normalized,null).Open &&
                Program.SampleCount(normalized) == (args.Contains("6") || args.Contains("--six") ? 6 : 1),
                "count shortcuts stay offline even with a missing or malformed value");
        }
        Check(Program.SkipSavedKey(["--sample"]) && Program.SkipSavedKey(["--sample-check"]) &&
            Program.SkipSavedKey(["--verify"]) && !Program.SkipSavedKey(["--connect"]) && !Program.SkipSavedKey([]),
            "sample and verification runs detach saved keys, ordinary account startup is unchanged");
        Check(Program.SampleCount(["--count","4","--six","--pair"]) == 6 &&
            Program.SampleCount(["--count","4","--pair"]) == 4 && Program.SampleCount(["--count","x","--pair"]) == 2,
            "six overrides count, valid count overrides pair, malformed count keeps pair");
        for (int n=1; n<=names.Length; n++)
        {
            var panel = new ConnectionPanel();
            try
            {
                var size = new Size(438,338);
                panel.Measure(size);
                panel.Arrange(new Rect(size));
                panel.UpdateLayout();
                var buttons = panel.SampleButtons.Children.Cast<Button>().ToArray();
                Check(buttons.Length == 6 && buttons.All(b => b.ActualWidth >= 32),
                    "all offline choices fit the narrow connection panel");
                buttons[n-1].RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Program.SampleCount(["--sample","--count",n.ToString()]) == n &&
                    panel.Choices.Select(p => p.Name).SequenceEqual(names.Take(n)) &&
                    panel.Choices.Select(p => p.SampleIndex).SequenceEqual(Enumerable.Range(0,n)),
                    $"offline sample button and command agree for {n}");
            }
            finally { panel.Close(); }
        }

        using var group = new PetGroup(windows: (f,i) => new Surface(f,i));
        TrayCommands? tray = null;
        var studio = new Gallery(group, (_, commands) => { tray = commands; return new TrayProbe(); }, present: _ => {});
        try
        {
            studio.ConnectButton.IsChecked = true;
            var panel = (ConnectionPanel)studio.ConnectHost.Content;
            ((Button)panel.SampleButtons.Children[5]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => group.Pets.Count == 6 && group.Pets.All(p => p.Walking && !p.Loading));
            Check(group.Pets.Select(p => p.Spec.Name).SequenceEqual(names) && studio.PetCards.Children.Count == 6 &&
                group.Pets.Select(PetColors.Accent).Distinct().Count() == 6 && tray != null,
                "six distinct cards and one shared tray after offline confirmation");
            studio.SocialButton.IsChecked = true;
            var walk = studio.SettingsPage;
            var content = (FrameworkElement)studio.Content;
            var narrow = new Size(674,417);
            content.Measure(narrow);
            content.Arrange(new Rect(narrow));
            content.UpdateLayout();
            Check(walk.Speed.ActualWidth > 180 && walk.PetSize.ActualWidth > 180 &&
                studio.Sidebar.ScrollableHeight > 0 && studio.WalkButton.ActualWidth > 90 &&
                walk.House.ActualWidth > 260, "six cards scroll independently of the global controls");
            var previous = group.Pets.Select(p => (p.Actor.Trait,p.Actor.Options)).ToArray();
            for (int i = 0; i < 6; i++)
            {
                studio.FocusPet(i);
                walk.Speed.Value = 75 + 5*i;
                walk.PetSize.Value = 50 + 10*i;
                Check(group.Pets.All(p=>p.Actor.SpeedPercent==75+5*i && p.Actor.SizePercent==50+10*i),
                    $"a change while focused on walker {i+1} updates all six");
            }
            for (int i = 5; i >= 0; i--)
            {
                studio.FocusPet(i);
                Check(walk.Speed.Value == 100 && walk.PetSize.Value == 100 &&
                    walk.Rate.SelectedIndex == (group.Space.MotionFps - 4) / 2,
                    $"one speed and size with walker {i+1} focused");
            }
            Check(group.Pets.Select(p => (p.Actor.Trait,p.Actor.Options)).SequenceEqual(previous),
                "appearance changes never reapply traits or activity levels");
            studio.FocusPet(5);
            var sixth = group.Pets[5];
            var border = (Border)studio.PetCards.Children[5];
            var stop = (Button)((DockPanel)border.Child).Children[0];
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!sixth.WantsWalk && group.Pets.Take(5).All(p => p.Walking), "pause sixth without stopping five");
            studio.WalkButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => group.Pets.All(p => p.Walking));
            studio.GalleryButton.IsChecked = true;
            await Until(() => studio.Library.Loaded == Motion.Total);
            Check(studio.Library == sixth.Library, "sixth motion preview follows sidebar selection");
            studio.HideViewer();
            sixth.ShowDetails();
            Check(studio.HomePage.Pet == sixth && studio.HomePage.Schedule.State == sixth.Homework &&
                studio.HomePage.NameText.Text == names[5] && studio.HomePage.PortraitBox.Background == PetColors.Portrait(sixth),
                "sixth details restore the right portrait and checklist from tray");
            tray!.StopWalks();
            Check(group.Pets.All(p => !p.WantsWalk), "tray stops all six");
            studio.Configure(PetSpec.Samples(1), false);
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(studio.PetCards.Children.Count == 1 && !group.Current.WantsWalk &&
                walk.Speed.Value == group.Current.Actor.SpeedPercent && walk.PetSize.Value == group.Current.Actor.SizePercent,
                "shrinking the roster rebinds appearance and discards stale row clicks");
        }
        finally { studio.ExitApp(); }
    }

    private static void CheckSixPresence()
    {
        using var group = new PetGroup(_ => new SampleFeed(false), (f,i) => new Surface(f,i),
            scheduleFactory: _ => new SchedulerSource(new PetSpec(null)));
        var characters = Enumerable.Range(0,8)
            .Select(i => new Character($"fixture{i}", $"테스트{i}", "테스트", "아델", 290-i)).ToArray();
        var roster = new Roster("offline", characters);
        var selected = characters.Skip(2).Select(roster.Choose).ToArray();
        group.Configure(selected.Select(c=>new PetSpec(c)).ToArray(), false, true, roster);
        var panel = new ConnectionPanel(roster, selected:selected);
        group.Presence.Changed += panel.RefreshPresence;
        try
        {
            panel.BindPresence(group);
            var before = group.Pets.ToArray();
            panel.GameRoles.SelectedIndex = 8;
            panel.GameAssign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(panel.KeepsPresence && panel.SelectedPets().Length == 6 &&
                group.Pets.Take(5).SequenceEqual(before.Take(5)) && group.Pets[5].Spec.Name == characters[0].Name,
                "sixth walker alone yields to the highest-level unselected character");
            panel.GameReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(group.Pets.SequenceEqual(before) && !panel.KeepsPresence, "six originals return in their own slots");
        }
        finally
        {
            group.Presence.Changed -= panel.RefreshPresence;
            panel.Close();
        }
    }

    private static void CheckPresencePanel()
    {
        using var group = new PetGroup(_ => new SampleFeed(false), (f,i) => new Surface(f,i),
            scheduleFactory: _ => new SchedulerSource(new PetSpec(null)));
        Character[] characters = [
            new("a","파란달","테스트","아델",284), new("b","한라별","테스트","아크",290),
            new("c","여울","테스트","아크메이지",263), new("d","하늘빛","테스트","팔라딘",259)
        ];
        var roster = new Roster("offline",characters);
        var selected = characters.Skip(2).Select(roster.Choose).ToArray();
        group.Configure(selected.Select(c => new PetSpec(c)).ToArray(), false, true, roster);
        var panel = new ConnectionPanel(roster,selected:selected);
        group.Presence.Changed += panel.RefreshPresence;
        try
        {
            panel.BindPresence(group);
            panel.Measure(new Size(438,338));
            panel.Arrange(new Rect(0,0,438,338));
            panel.UpdateLayout();
            Check(panel.PresenceBox.Visibility==Visibility.Visible && panel.GameRoles.Items.Count==5 &&
                  !panel.GameAssign.IsEnabled && panel.GameRoles.ActualWidth>130 && !panel.KeepsPresence,
                "presence is opt-in and manual selection fits the narrow panel");
            panel.GameRoles.SelectedIndex=3;
            var editing=new SocialDialog(group);
            panel.GameAssign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(group.Presence.ManualIndex==2 && group.Pets[0].Spec.Name=="한라별" &&
                  panel.GameReset.Visibility==Visibility.Visible && panel.KeepsPresence &&
                  panel.SelectedPets().Select(p=>p.Name).SequenceEqual(["여울","하늘빛"]),
                "manual exclusion chooses the highest level while preserving original checks");
            editing.ApplyButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!editing.ApplyButton.IsEnabled && editing.Warning.Visibility==Visibility.Visible,
                "an edit started on the original pet cannot overwrite a replacement");
            editing.Close();
            panel.GameReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(!panel.KeepsPresence && group.Pets[0].Spec.Name=="여울" &&
                  panel.GameRoles.SelectedIndex==0 && !panel.GameAssign.IsEnabled,
                "manual clear restores original walker and selection control");
            panel.GameRoles.SelectedIndex=4;
            panel.GameAssign.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Check(group.Presence.ManualIndex==3 && panel.KeepsPresence &&
                  group.Pets[0].Spec.Name=="여울" && group.Pets[1].Spec.Name=="한라별" &&
                  panel.GameStatus.Text.Contains("하늘빛"),
                "the other manual choice updates its own slot and status");
            panel.ReturnToEntry();
            Check(!group.Presence.Available && group.Presence.ManualIndex==-1 &&
                  group.Pets[0].Spec.Name=="여울" && group.Pets[1].Spec.Name=="하늘빛" &&
                  panel.GameRoles.ItemsSource==null && panel.InvalidatePrevious,
                "new credentials clear the presence roster and restore the original walker");
        }
        finally
        {
            group.Presence.Changed -= panel.RefreshPresence;
            panel.Close();
        }
    }
}
