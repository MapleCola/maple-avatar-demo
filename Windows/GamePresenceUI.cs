using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Avatar;

public partial class Gallery
{
    private void ManageGame(object sender,RoutedEventArgs e)
    {
        Navigate(StudioPage.Connect);
        picker?.FocusPresence();
    }

    private void UpdateGame()
    {
        if (closed) return;
        var state=group.Presence;
        GameShortcut.Visibility=state.ManualIndex>=0 ? Visibility.Visible : Visibility.Collapsed;
        GameShortcut.ToolTip=state.Status;
        picker?.RefreshPresence();
    }

    private void BeforeReplacement()
    {
        configuring=true;
        // Finish the old gesture before rebinding either slider to a new pet.
        if ((SettingsPage.Speed.IsMouseCaptureWithin || SettingsPage.PetSize.IsMouseCaptureWithin) &&
            Mouse.Captured is Thumb thumb && thumb.IsDragging) thumb.CancelDrag();
        SettingsPage.FinishDrag();
        HomePage.Unbind();
        timer.Stop();
        ClearImages();
    }

    private void AfterReplacement()
    {
        configuring=false;
        if (closed) return;
        last=time.Elapsed.TotalSeconds;
        SettingsPage.Bind(group);
        if (!suspended && page==StudioPage.Home) HomePage.Bind(Active);
        OnPetChanged(Active);
    }
}

public partial class ConnectionPanel
{
    private PetGroup? presenceGroup;
    private int shownManual=-1;
    internal bool KeepsPresence => Roster!=null && presenceGroup?.Presence is {Available:true,ManualIndex:>=0} p &&
        Members.SelectedItems.Count==p.Originals.Length &&
        Members.SelectedItems.Cast<Character>().All(m=>p.Originals.Any(s=>s.Character?.Id==m.Id));

    internal void BindPresence(PetGroup group)
    {
        presenceGroup=group;
        GameRoles.ItemsSource=new[]{"캐릭터 선택"}.Concat(group.Presence.Names).ToArray();
        GameRoles.SelectedIndex=0;
        RefreshPresence();
    }

    internal void FocusPresence()
    {
        if (!IsLoaded || PresenceBox.Visibility!=Visibility.Visible) return;
        GameRoles.Focus();
        PresenceBox.BringIntoView();
    }

    internal void RefreshPresence()
    {
        if (closed || presenceGroup==null) return;
        var p=presenceGroup.Presence;
        var visible=p.Available && Roster!=null;
        PresenceBox.Visibility=visible ? Visibility.Visible : Visibility.Collapsed;
        PresenceHint.Visibility=visible ? Visibility.Collapsed : Visibility.Visible;
        if (!visible) return;
        GameStatus.Text=p.Status;
        GameStatus.Visibility=string.IsNullOrEmpty(p.Status) ? Visibility.Collapsed : Visibility.Visible;
        if (shownManual!=p.ManualIndex)
        {
            shownManual=p.ManualIndex;
            GameRoles.SelectedIndex=shownManual+1;
        }
        GameReset.Visibility=p.ManualIndex>=0 ? Visibility.Visible : Visibility.Collapsed;
        GameAssign.Content=p.ManualIndex>=0 ? "지정 변경" : "직접 지정";
        UpdateAssignButton();
        UpdateSelection();
    }

    private void ReleasePresence()
    {
        presenceGroup=null;
        GameRoles.ItemsSource=null;
        GameStatus.Text="";
        shownManual=-1;
        PresenceBox.Visibility=Visibility.Collapsed;
        PresenceHint.Visibility=Visibility.Visible;
        ShowGameIssue(null);
    }

    private void ShowGameIssue(string? issue)
    {
        GameIssue.Text=issue ?? "";
        GameIssue.Visibility=string.IsNullOrEmpty(issue) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void UpdateAssignButton() =>
        GameAssign.IsEnabled=GameRoles.SelectedIndex>0 && GameRoles.SelectedIndex!=shownManual+1;

    private void SelectGameRole(object sender,SelectionChangedEventArgs e) => UpdateAssignButton();

    private void GameRoleKey(object sender,KeyEventArgs e)
    {
        // Enter in this picker must not confirm the separate walking roster.
        if (e.Key!=Key.Enter || GameRoles.IsDropDownOpen || Keyboard.Modifiers!=ModifierKeys.None) return;
        e.Handled=true;
        if (GameAssign.IsEnabled) SetPlayed(sender,e);
        else GameRoles.IsDropDownOpen=true;
    }

    private void SetPlayed(object sender,RoutedEventArgs e)
    {
        if (GameRoles.SelectedIndex<=0 || presenceGroup==null) return;
        ShowGameIssue(presenceGroup.Presence.SetManual(GameRoles.SelectedIndex-1) ? null : "캐릭터를 다시 선택해 주세요.");
    }

    private void ResetPlayed(object sender,RoutedEventArgs e)
    {
        if (presenceGroup==null) return;
        ShowGameIssue(presenceGroup.Presence.SetManual(-1) ? null : "산책 목록을 다시 확인해 주세요.");
        FocusPresence();
    }
}
