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
        using var group = new PetGroup(windows: (f,i) => new Surface(f,i));
        TrayCommands? tray = null;
        int restores = 0;
        var studio = new Gallery(group, (_, commands) => { tray = commands; return new TrayProbe(); },
            present: _ => restores++);
        try
        {
            studio.Start(null);
            var walk = studio.SettingsPage;
            Check(studio.Page == StudioPage.Home && studio.HomeButton.IsChecked == true &&
                studio.Library.Loaded == 0 && studio.ReleasedViewer && group.Settings.Saved &&
                !group.Current.Homework.Scheduled && studio.HomePage.Pet == group.Current,
                "hidden home does not poll or load gallery art");
            studio.SocialButton.IsChecked = true;
            Check(walk.PairBar.Visibility == Visibility.Collapsed && studio.HomePage.Pet == null,
                "solo settings hide pair controls and release the home view");
            studio.Configure(PetSpec.Samples(true), false);
            await Until(() => group.Pets.All(p => p.Walking && !p.Loading));
            var content = (FrameworkElement)studio.Content;
            foreach (var size in new[] { new Size(674, 417), new Size(780, 591) })
            {
                content.Measure(size);
                content.Arrange(new Rect(size));
                content.UpdateLayout();
                Check(walk.Walk.ActualWidth >= 300 && walk.Rate.ActualWidth >= 300 &&
                    studio.WalkButton.ActualWidth > 70 && walk.Scroller.ViewportHeight > 280,
                    $"studio at {size} has readable choices and scrollable settings");
            }
            walk.Trait.SelectedIndex = (int)Temper.Calm;
            walk.Walk.SelectedIndex = 0;
            walk.Life.SelectedIndex = 5;
            walk.Climb.SelectedIndex = 4;
            walk.Speed.Value = 85;
            walk.PetSize.Value = 135;
            walk.Rate.SelectedIndex = 4;
            walk.Relation.SelectedIndex = (int)Bond.Rival;
            walk.Distance.SelectedIndex = (int)NoticeRange.Wide;
            studio.FocusPet(1);
            Check(walk.Walk.SelectedIndex == 3 && walk.Life.SelectedIndex == 3 && walk.Climb.SelectedIndex == 3 && walk.Rate.SelectedIndex == 4 &&
                walk.PetSize.Value == 100 && walk.Speed.Value == 100, "sidebar swaps pet settings and shares only motion rate");
            walk.Jump.SelectedIndex = 1;
            walk.Climb.SelectedIndex = 0;
            walk.Life.SelectedIndex = 0;
            studio.FocusPet(0);
            Check(group.Current.Actor.Trait == Temper.Calm && walk.Walk.SelectedIndex == 0 && walk.Life.SelectedIndex == 5 &&
                walk.Climb.SelectedIndex == 4 && walk.Jump.SelectedIndex == 3 && walk.Speed.Value == 85 && walk.PetSize.Value == 135 &&
                group.Pets[1].Actor.Options.RailLevel == Intensity.Off && group.Pets[1].Actor.Options.Jumping == Intensity.Low && group.Pets[1].Actor.Options.Lifestyle == Intensity.Off &&
                group.Space.Relationship == Bond.Rival && group.Space.Range == NoticeRange.Wide && group.Space.MotionFps == 12,
                "individual controls survive a focus round trip with shared pair settings intact");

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
}
