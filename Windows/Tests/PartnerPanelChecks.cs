using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Avatar;

internal static partial class Checks
{
    // Use the native XAML tree, but no Show(), real windows, network or
    // keyboard injection. Test data never leaves this disposable sample group.
    private static async Task CheckPartnerPanel()
    {
        CheckPartnerControls();
        var clock=new Clock {Now=new DateTimeOffset(2026,12,31,16,5,0,TimeSpan.Zero)};
        using var group=new PetGroup(windows:(f,i)=>new Surface(f,i),time:clock);
        group.Configure(PetSpec.Samples(2),false,true);
        await Until(()=>group.Pets.All(p=>p.Walking && !p.Loading));
        CheckTaskEntry(group);
        var pet=group.Pets[1];
        var other=group.Current;
        var album=pet.Rest.Stories;
        var pixels=new byte[300*300*4];
        pixels[4*(150*300+150)+3]=255;
        var picture=Frame.FromIcon(pixels);
        var now=album.Now;
        var profile=new PartnerProfile("테스트",272,true,null,now,now.AddHours(1));
        var first=new PartnerTopic("첫 번째 목표",TopicKind.Goal,picture);
        var second=new PartnerTopic(new string('가',110),TopicKind.Goal,picture);
        album.Replace(pet.Greetings,profile,[first,second,new("이미 착용",TopicKind.Equipment,picture),
            new("이미 착용",TopicKind.Goal,picture),new("만료",TopicKind.Goal,picture,Until:now)]);
        Check(pet.OpenMenu(false),"open a second sample without selecting its gallery row");
        var menu=new PetMenu(null,pet,new Point(20,20),new Rect(0,0,40,40));
        PartnerPanel Attached() => menu.PartnerHost.Content as PartnerPanel ??
            throw new InvalidOperationException("Together did not attach its native panel");
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            Check(menu.PartnerHost.Content==null && AutomationProperties.GetName(menu.Together)=="함께하기" &&
                AutomationProperties.GetAcceleratorKey(menu.Together)=="T",
                "an ordinary menu does not construct a partner panel or start its commands");
            Click(menu.Together);
            var panel=Attached();
            Check(menu.ChoicesView.Visibility==Visibility.Collapsed && panel.Home.Visibility==Visibility.Visible &&
                !pet.StoryBusy && !pet.Wardrobe.Busy && !pet.ManualActive && !other.MenuOpen &&
                pet.MenuOpen && group.Current==other && group.Pets.All(p=>!p.Homework.Scheduled),
                "opening Together targets only the clicked walker, with no task, story, outfit or movement side effect");
            Check(new[]{panel.Stroke,panel.Recent,panel.Pending,panel.Wish,panel.Cheer}
                .Select(button=>button.Content).SequenceEqual(new[]{"쓰다듬기","뭐 해?","뭐 남았어?","뭐 갖고 싶어?","응원하기"}),
                "the five direct actions remain separate from day modes");
            Click(menu.Tasks);
            Click(menu.Stage.Children.OfType<Button>().ElementAt(2));
            Check(!pet.Homework.Scheduled && group.Space.Plan.Mode==DayMode.Free && pet.MenuOpen,
                "hidden activity buttons cannot mutate the active partner panel");
            void Fits(Size size)
            {
                panel.Measure(size);
                panel.Arrange(new Rect(new Point(),size));
                panel.UpdateLayout();
                Check(panel.Pages.ViewportHeight>45 && panel.Pages.ExtentWidth<=panel.Pages.ViewportWidth+1 &&
                    panel.Exit.ActualWidth>=44,"a small panel keeps the exit visible and wraps instead of scrolling sideways");
            }
            Fits(new Size(376,366));
            Fits(new Size(222,136));
            Click(panel.Control);
            Click(panel.Start);
            Check(panel.Drive.Visibility==Visibility.Visible && !pet.ManualActive && !menu.Driving,
                "a start event without an actual focused window cannot seize movement");
            Click(panel.Previous);
            Click(panel.Bookmark);
            Check(panel.Targets.Children.Count==2 && panel.ClearPin.Visibility==Visibility.Collapsed,
                "worn or stale topics cannot be pinned");
            var oldButton=(Button)panel.Targets.Children[0];
            Fits(new Size(222,136));
            Check(oldButton.Content is PartnerPanel.GoalEntry {Icon:{PixelWidth:1,PixelHeight:1,IsFrozen:true}} &&
                picture.Resident==null && PartnerPanel.GoalImage(other.Rest.Stories,first)==null,
                "the selected catalog owns a tight pixel crop without retaining the decoded sheet");
            Click(oldButton);
            Check(album.Pinned==first && other.Rest.Stories.Pinned==null && panel.Targets.Children.Count==1 &&
                panel.ClearPin.Content is PartnerPanel.GoalEntry {Icon:not null} &&
                AutomationProperties.GetName(panel.ClearPin).Contains(first.Name),
                "a pin affects exactly one walker");
            Click((Button)panel.Targets.Children[0]);
            Fits(new Size(244,168));
            Click(oldButton);
            Check(album.Pinned==second && panel.PinHint.Text.Contains(second.Name),
                "changing a pin retires its old controls and preserves long Korean names");
            Click(panel.ClearPin);
            var stale=(Button)panel.Targets.Children[0];
            pixels[4*(150*300+150)]=127;
            var replacement=first with {Icon=Frame.FromIcon(pixels)};
            album.Replace(pet.Greetings,profile,[replacement]);
            Click(stale);
            Check(album.Pinned==null && panel.Problem.Visibility==Visibility.Visible,
                "a replacement catalog invalidates a stale button even with the same name");
            var updated=(PartnerPanel.GoalEntry)((Button)panel.Targets.Children[0]).Content;
            var crop=new byte[4];
            updated.Icon?.CopyPixels(crop,4,0);
            Check(PartnerPanel.GoalImage(album,first)==null && crop[0]==127 && crop[3]==255,
                "a same-name replacement shows only its own unmodified icon pixels");
            var temporary=replacement with {Until=now.AddSeconds(1)};
            album.Replace(pet.Greetings,profile,[temporary]);
            panel.RefreshPage();
            clock.Now=now.AddSeconds(1);
            panel.RefreshPage();
            Check(panel.Targets.Children.Count==0 && PartnerPanel.GoalImage(album,temporary)==null,
                "an expired goal releases its list entry at the exact deadline");

            // 32 DIP is the display slot, never a source-pixel limit. Recreate
            // the observed ink extents with markers only, no saved artwork.
            foreach (var (width,height) in new[]{(36,35),(34,34),(32,33),(32,29),(23,29),(38,35),(128,128)})
            {
                Array.Clear(pixels);
                int left=(300-width)/2,top=(300-height)/2;
                pixels[4*(top*300+left)+3]=1;
                pixels[4*((top+height-1)*300+left+width-1)+3]=255;
                var goal=new PartnerTopic("여명의 가디언 엔젤 링",TopicKind.Goal,Frame.FromIcon(pixels));
                album.Replace(pet.Greetings,profile,[goal]);
                panel.RefreshPage();
                var target=(Button)panel.Targets.Children[0];
                foreach (var button in new[]{target,panel.ClearPin})
                {
                    Fits(new Size(222,136));
                    var image=((PartnerPanel.GoalEntry)button.Content).Icon ??
                        throw new InvalidOperationException($"missing goal image {width}x{height}");
                    var edges=new byte[width*height*4];
                    image.CopyPixels(edges,width*4,0);
                    Check(image.PixelWidth==width && image.PixelHeight==height && edges[3]==1 && edges[^1]==255 &&
                        goal.Icon.Resident==null,$"preserve both source corners for {width}x{height}");
                    var content=(DockPanel)button.ContentTemplate.LoadContent();
                    var pictureView=(Image)content.Children[0];
                    Check(pictureView.Width==32 && pictureView.Height==32 && pictureView.Stretch==Stretch.Uniform &&
                        pictureView.StretchDirection==StretchDirection.DownOnly &&
                        RenderOptions.GetBitmapScalingMode(pictureView)==BitmapScalingMode.NearestNeighbor,
                        "fit the full source in 32 DIP without stretching or smoothing");
                    Click(button);
                }
                Check(album.Pinned==null,"unpin restores the target after its icon is checked");
            }
            album.Replace(pet.Greetings,profile,[replacement,..Enumerable.Range(1,23)
                .Select(i=>new PartnerTopic("그림 "+i,TopicKind.Skill,picture))]);
            Click(panel.Previous);
            Click(panel.Game);
            Check(panel.StoryTime.Text=="한국 시각 2027-01-01 01:05 기준" && !panel.StoryHint.Text.Contains("2027") &&
                panel.OfflineHint.Text.Contains("24개") && panel.OfflineHint.Text.Contains("꺼짐") &&
                panel.StoryRequests.Visibility==Visibility.Collapsed,
                "a saved game sheet shows the actual count, one Korean date and no live request offer");
            clock.Now=profile.Expires;
            panel.RefreshPage();
            Check(panel.StoryTime.Visibility==Visibility.Collapsed && !panel.OfflineHint.Text.Contains("24개"),
                "an expired game sheet leaves neither its date nor its old image count on screen");
            album.Replace(pet.Greetings,profile with {AsOf=clock.Now,Expires=clock.Now.AddHours(1)},[replacement]);
            panel.RefreshPage();
            Click(panel.LoadGame);
            Check(!panel.LoadGame.IsEnabled && !pet.StoryBusy && panel.StoryHint.Text.Length>0,
                "a sample cannot send a live game refresh");
            Click(panel.Previous);
            Click(panel.Outfit);
            Fits(new Size(222,136));
            Check(panel.Day.ActualWidth>=80,"the numeric date has room for a full date in a narrow panel");
            panel.Day.Text="2024-02-30";
            Click(panel.ApplyDay);
            Click(panel.Latest);
            Click(panel.Reload);
            Check(!panel.ApplyDay.IsEnabled && !panel.Latest.IsEnabled && !panel.Reload.IsEnabled &&
                !pet.Wardrobe.Busy && panel.OutfitHint.Text.Length>0,
                "sample and invalid date actions cannot start remote outfits");
            Click(panel.Previous);
            Click(panel.Previous);
            Click(panel.Stroke);
            Check(menu.PartnerHost.Content==null && pet.MenuOpen && menu.ChoicesView.Visibility==Visibility.Visible,
                "returning restores the activity menu and detaches the old response controls");
            Click(menu.Together);
            var reopened=Attached();
            Click(reopened.Pending);
            Check(reopened.Problem.Visibility==Visibility.Visible && !pet.Homework.Scheduled && pet.MenuOpen,
                "a missing real schedule explains why it cannot answer without fetching anything");
            Click(reopened.Bookmark);
            var pending=(Button)reopened.Targets.Children[0];
            group.Configure(PetSpec.Samples(2),false,false);
            Click(pending);
            Check(album.Pinned==null && !menu.FollowsPet && group.Current==other,
                "a reconfigured target cannot inherit an in-progress click");
        }
        finally { menu.Dismiss(false); }
        Check(!pet.MenuOpen && !pet.ManualActive && !other.MenuOpen,"dismissal releases the selected sample only");
    }
}
