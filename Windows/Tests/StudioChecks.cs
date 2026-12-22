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
            Check(studio.Page == StudioPage.Walk && studio.SocialButton.IsChecked == true &&
                studio.Library.Loaded == 0 && studio.ReleasedViewer && group.Settings.Saved &&
                walk.PairBar.Visibility == Visibility.Collapsed, "solo settings do not load gallery art or report a stale save error");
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
            walk.Life.SelectedIndex = 3;
            walk.Speed.Value = 85;
            walk.PetSize.Value = 135;
            walk.Rate.SelectedIndex = 4;
            walk.Relation.SelectedIndex = (int)Bond.Rival;
            walk.Distance.SelectedIndex = (int)NoticeRange.Wide;
            studio.FocusPet(1);
            Check(walk.Walk.SelectedIndex == 4 && walk.Life.SelectedIndex == 4 && walk.Rate.SelectedIndex == 4 &&
                walk.PetSize.Value == 100 && walk.Speed.Value == 100, "sidebar swaps pet settings and shares only motion rate");
            walk.Jump.SelectedIndex = 1;
            walk.Life.SelectedIndex = 0;
            studio.FocusPet(0);
            Check(group.Current.Actor.Trait == Temper.Calm && walk.Walk.SelectedIndex == 0 && walk.Life.SelectedIndex == 3 &&
                walk.Jump.SelectedIndex == 4 && walk.Speed.Value == 85 && walk.PetSize.Value == 135 &&
                group.Pets[1].Actor.Options.Jumping == Intensity.Low && group.Pets[1].Actor.Options.Lifestyle == Intensity.Off &&
                group.Space.Relationship == Bond.Rival && group.Space.Range == NoticeRange.Wide && group.Space.MotionFps == 12,
                "individual controls survive a focus round trip with shared pair settings intact");

            studio.GalleryButton.IsChecked = true;
            await Until(() => studio.Library.Loaded == Motion.Total);
            studio.Select(2);
            studio.Player.Freeze(1);
            studio.Refresh();
            studio.HomeworkButton.IsChecked = true;
            Check(studio.ReleasedViewer && studio.TaskHost.Content is HomeworkDialog.Card,
                "the tasks page releases all previews");
            var card = (HomeworkDialog.Card)studio.TaskHost.Content;
            card.Master.IsChecked = true;
            card.Apply();
            studio.FocusPet(1);
            Check(studio.TaskHost.Content is HomeworkDialog.Card other && other != card && other.Master.IsChecked != true &&
                group.Pets[0].Homework.Enabled && !group.Pets[1].Homework.Enabled, "badge controls rebind to the selected pet");
            studio.FocusPet(0);

            studio.ConnectButton.IsChecked = true;
            var account = (ConnectionPanel)studio.ConnectHost.Content;
            account.Secret.Password = "offline-only";
            studio.SocialButton.IsChecked = true;
            Check(studio.TaskHost.Content == null && studio.ConnectHost.Content == null &&
                account.Secret.Password.Length == 0, "switching tabs clears unsubmitted credentials and detaches tasks");
            studio.HideViewer();
            tray!.Open(StudioPage.Motions);
            Check(restores == 1 && studio.Page == StudioPage.Motions && studio.Player.Current == 2 &&
                studio.Player.Showing == 1 && !studio.Player.Playing && group.Pets.All(p => p.Walking),
                "tray reopens selected tab, keeps frozen frame and does not stop either walk");
        }
        finally { studio.ExitApp(); }
    }
}
