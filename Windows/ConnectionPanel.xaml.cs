using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Avatar;

public partial class ConnectionPanel : UserControl
{
    private readonly SavedKey? saved;
    private readonly Preferences settings;
    private KeySnapshot snapshot;
    private CancellationTokenSource? request;
    private bool closed, triedAutomatic;
    internal bool InvalidatePrevious { get; private set; }
    private readonly Nexon api;
    private readonly Selection[] previous;
    private bool adjusting;
    internal PetSpec[] Choices { get; private set; } = [];
    internal Selection? Choice => Choices.FirstOrDefault()?.Character;
    internal Roster? Roster { get; private set; }

    internal ConnectionPanel(Roster? existing = null, Nexon? source = null, Selection[]? selected = null,
        SavedKey? saved = null, bool automatic = false, Preferences? settings = null)
    {
        InitializeComponent();
        for (int i=1;i<=MeetingSpace.MaxPets;i++)
        {
            int count=i;
            var button=new Button {
                Content=$"{count}명", FontSize=13, Padding=new Thickness(2,5,2,5),
                Margin=new Thickness(2,0,2,0), ToolTip=$"샘플 로봇 {count}명과 산책"
            };
            AutomationProperties.SetName(button,$"샘플 {count}명과 산책");
            button.Click+=(_,_)=>Samples(count);
            SampleButtons.Children.Add(button);
        }
        previous = selected ?? [];
        api = source ?? new Nexon();
        this.saved = saved;
        this.settings = settings ?? new Preferences();
        RememberPanel.Visibility = saved == null ? Visibility.Collapsed : Visibility.Visible;
        RefreshSaved();
        Remember.IsChecked = saved != null && existing == null && snapshot.State == KeyState.Missing &&
            this.settings.RememberNewKey;
        // Only an explicit click changes the preference. Refresh and roster transitions reset the UI.
        Remember.Click += (_, _) =>
        {
            if (snapshot.State == KeyState.Missing) this.settings.SetRememberNewKey(Remember.IsChecked == true);
        };
        if (existing != null) ShowMembers(existing);
        Loaded += async (_, _) =>
        {
            if (closed) return;
            FocusStep();
            if (automatic) await TryAutomaticAsync();
        };
    }

    internal event Action? Confirmed;

    internal void Close()
    {
        if (closed) return;
        closed = true;
        CancelLookup();
        api.Dispose();
        Secret.Clear();
        ReleasePresence();
        Confirmed = null;
    }

    private void FocusStep()
    {
        if (Roster == null) Secret.Focus();
        else if (PresenceBox.Visibility == Visibility.Visible) FocusPresence();
        else Members.Focus();
    }

    private void Error(string message)
    {
        Status.Text = message;
        Status.Visibility = Visibility.Visible;
    }

    private void OpenKey(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog { Title = "넥슨 API 키 파일 열기", Filter = "텍스트 파일 (*.txt)|*.txt" };
        if (dialog.ShowDialog(Window.GetWindow(this)) == true) AcceptFile(dialog.FileName);
    }

    internal void AcceptFile(string? path)
    {
        if (path == null || closed || request != null || Roster != null) return;
        Secret.Clear();
        try
        {
            Secret.Password = Selection.ReadKey(path);
            Status.Visibility = Visibility.Collapsed;
            if (IsLoaded) Lookup.Focus();
        }
        catch (LoadError error) { Error(error.Message); }
    }

    private void RefreshSaved()
    {
        var prior = snapshot;
        snapshot = saved?.Inspect() ?? default;
        if (snapshot != prior) Remember.IsChecked = false;
        bool present = snapshot.State != KeyState.Missing;
        SavedPanel.Visibility = present ? Visibility.Visible : Visibility.Collapsed;
        SavedStatus.Text = snapshot.State switch
        {
            KeyState.Automatic => "이 PC에 키 저장됨  ·  자동 연결 켜짐",
            KeyState.Manual => "이 PC에 키 저장됨  ·  자동 연결 꺼짐",
            KeyState.Damaged => "저장한 키를 읽을 수 없습니다. 삭제하거나 새 키로 다시 저장하세요.",
            KeyState.Unavailable => "저장 위치를 열 수 없습니다. 직접 입력한 키는 이번에만 사용합니다.",
            _ => ""
        };
        Remember.IsEnabled = saved != null && request == null && snapshot.State != KeyState.Unavailable;
        Remember.Content = present ? "저장 키 교체 및 자동 연결" : "키 저장 및 자동 연결";
        UseSaved.Visibility = snapshot.Ready && Roster == null ? Visibility.Visible : Visibility.Collapsed;
        UseSaved.IsEnabled = request == null;
        ToggleAuto.Visibility = snapshot.Ready ? Visibility.Visible : Visibility.Collapsed;
        ToggleAuto.Content = snapshot.State == KeyState.Automatic ? "자동 연결 끄기" : "자동 연결 켜기";
        Forget.Visibility = present && snapshot.State != KeyState.Unavailable ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SetBusy(bool busy)
    {
        Secret.IsEnabled = FileButton.IsEnabled = !busy;
        Remember.IsEnabled = !busy && saved != null && snapshot.State != KeyState.Unavailable;
        UseSaved.IsEnabled = !busy;
        Lookup.Content = busy ? "조회 취소" : "목록 조회";
    }

    private async void LookupClick(object sender, RoutedEventArgs args)
    {
        if (request != null) CancelLookup();
        else await LookupAsync();
    }

    internal void CancelLookup()
    {
        var old = request;
        request = null;
        old?.Cancel();
        if (!closed) SetBusy(false);
    }

    internal Task TryAutomaticAsync()
    {
        if (closed || triedAutomatic || request != null || Roster != null) return Task.CompletedTask;
        triedAutomatic = true;
        return snapshot.State == KeyState.Automatic ? SavedLookupAsync(true) : Task.CompletedTask;
    }

    private async void SavedClick(object sender, RoutedEventArgs args) => await SavedLookupAsync();

    internal Task SavedLookupAsync(bool automatic = false)
    {
        if (closed || saved == null || request != null || Roster != null) return Task.CompletedTask;
        var current = saved.Read(true, out string? value);
        if (current != snapshot || value == null || automatic && current.State != KeyState.Automatic)
        {
            RefreshSaved();
            Error("저장 키가 변경되었거나 읽을 수 없습니다. 저장 상태를 확인하거나 직접 입력하세요.");
            return Task.CompletedTask;
        }
        Secret.Clear();
        Remember.IsChecked = false;
        return QueryAsync(value, true, false);
    }

    internal Task LookupAsync()
    {
        if (closed || request != null || Roster != null) return Task.CompletedTask;
        return QueryAsync(Secret.Password.Trim(), false, Remember.IsEnabled && Remember.IsChecked == true);
    }

    private async Task QueryAsync(string value, bool fromStore, bool remember)
    {
        using var owner = new CancellationTokenSource();
        request = owner;
        var token = owner.Token;
        var expected = snapshot;
        Status.Visibility = Visibility.Collapsed;
        SetBusy(true);
        bool Current() => !closed && request == owner && !token.IsCancellationRequested;
        try
        {
            var roster = await api.ListCharacters(value, token).WaitAsync(token);
            if (!Current()) return;
            if (fromStore && saved?.Inspect() != expected)
            {
                RefreshSaved();
                Error("저장 키가 변경되어 조회를 중단했습니다. 다시 연결하세요.");
                return;
            }
            if (remember && saved != null)
            {
                if (!saved.SaveVerified(value, expected))
                    Error("목록을 불러왔지만 키를 저장하지 못했습니다. 이번 연결은 계속 사용할 수 있습니다.");
                else
                {
                    settings.SetRememberNewKey(false);
                    InvalidatePrevious = true;
                }
            }
            ShowMembers(roster);
            RefreshSaved();
        }
        catch (Exception) when (!Current()) { }
        catch (LoadError ex)
        {
            Error(fromStore ? "저장 키로 연결하지 못했습니다. " + ex.Message : ex.Message);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Error("목록을 불러오지 못했습니다. 다시 시도하거나 다른 키를 입력해 주세요.");
        }
        finally
        {
            if (Current())
            {
                request = null;
                SetBusy(false);
                if (Roster == null && IsLoaded) { Secret.Focus(); Secret.SelectAll(); }
            }
        }
    }

    private void AutoClick(object sender, RoutedEventArgs args) => ToggleAutomatic();
    internal void ToggleAutomatic()
    {
        if (closed || saved == null || !snapshot.Ready) return;
        CancelLookup();
        Status.Visibility = Visibility.Collapsed;
        if (!saved.Toggle(snapshot)) Error("자동 연결 설정을 바꾸지 못했습니다. 저장 상태를 확인하세요.");
        RefreshSaved();
        if (IsLoaded) FocusStep();
    }

    private void ForgetClick(object sender, RoutedEventArgs args) => DeleteSaved();
    internal void DeleteSaved()
    {
        if (closed || saved == null || snapshot.State == KeyState.Missing) return;
        CancelLookup();
        if (saved.Forget(snapshot))
        {
            settings.SetRememberNewKey(false);
            InvalidatePrevious = true;
            ReturnToEntry();
            Error("저장 키와 자동 연결을 지웠습니다. 진행 중인 산책은 유지됩니다.");
        }
        else Error("저장 키를 삭제하지 못했습니다. 저장 상태를 확인하고 다시 시도하세요.");
        RefreshSaved();
        if (IsLoaded) FocusStep();
    }

    private void ShowMembers(Roster roster)
    {
        Roster = roster;
        Secret.Clear();
        Remember.IsChecked = false;
        UseSaved.Visibility = Visibility.Collapsed;
        Entry.Visibility = Visibility.Collapsed;
        Picker.Visibility = Confirm.Visibility = Visibility.Visible;
        Lookup.IsDefault = false;
        Confirm.IsDefault = true;
        Members.ItemsSource = roster.Members;
        foreach (var row in roster.Members)
            if (previous.Any(s => s.Id == row.Id && s.Key == roster.Choose(row).Key))
                Members.SelectedItems.Add(row);
        UpdateSelection();
        if (IsLoaded) FocusStep();
    }

    private void ChangeKey(object sender, RoutedEventArgs args) => ReturnToEntry();

    internal void ReturnToEntry()
    {
        CancelLookup();
        if (presenceGroup?.Presence.Available==true)
        {
            InvalidatePrevious=true;
            presenceGroup.Presence.Reset();
            ReleasePresence();
        }
        Roster = null;
        Secret.Clear();
        Remember.IsChecked = false;
        Status.Visibility = Visibility.Collapsed;
        RefreshSaved();
        Members.ItemsSource = null;
        Picker.Visibility = Confirm.Visibility = Visibility.Collapsed;
        Entry.Visibility = Visibility.Visible;
        Confirm.IsDefault = false;
        Lookup.IsDefault = true;
        if (IsLoaded) FocusStep();
    }

    private void SelectRow(object sender, SelectionChangedEventArgs args)
    {
        if (adjusting) return;
        bool over = Members.SelectedItems.Count > MeetingSpace.MaxPets;
        if (over)
        {
            adjusting = true;
            try
            {
                // Undo only new picks, even if an earlier row was added last.
                foreach (var row in args.AddedItems.Cast<object>().Reverse())
                {
                    if (Members.SelectedItems.Count<=MeetingSpace.MaxPets) break;
                    Members.SelectedItems.Remove(row);
                }
            }
            finally { adjusting = false; }
        }
        UpdateSelection(over);
    }

    private void UpdateSelection(bool over = false)
    {
        int count = Members.SelectedItems.Count;
        Summary.Text = over ? $"최대 {MeetingSpace.MaxPets}명까지 선택할 수 있어요. 한 명을 해제하고 다시 선택하세요." :
            $"선택 {count} / {MeetingSpace.MaxPets}";
        Confirm.IsEnabled = count is >=1 and <=MeetingSpace.MaxPets;
        Confirm.Content = KeepsPresence ? "내 캐릭터로 돌아가기" : "선택한 캐릭터로 산책";
        if (!over && presenceGroup?.Presence.ManualIndex>=0 && !KeepsPresence)
            Summary.Text += "  ·  선택을 바꾸면 플레이 중인 캐릭터 제외를 해제합니다.";
    }

    private void DoubleClickRow(object sender, MouseButtonEventArgs args)
    {
        if (args.ClickCount != 2 || args.OriginalSource is not DependencyObject target ||
            ItemsControl.ContainerFromElement(Members, target) is not ListBoxItem { IsSelected: true }) return;
        args.Handled = true;
        ConfirmClick(sender, args);
    }

    internal PetSpec[] SelectedPets()
    {
        if (Roster == null || Members.SelectedItems.Count is < 1 or > MeetingSpace.MaxPets) return [];
        return Members.SelectedItems.Cast<Character>().Select(c => new PetSpec(Roster.Choose(c))).ToArray();
    }

    private void ConfirmClick(object sender, RoutedEventArgs args)
    {
        Choices = SelectedPets();
        if (Choices.Length > 0) Confirmed?.Invoke();
    }

    private void Samples(int count)
    {
        if (closed) return;
        Choices = PetSpec.Samples(count);
        Roster = null;
        Confirmed?.Invoke();
    }
}
