using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Avatar;

public partial class ConnectWindow : Window
{
    private readonly SavedKey? saved;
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

    internal ConnectWindow(Roster? existing = null, Nexon? source = null, Selection[]? selected = null,
        SavedKey? saved = null, bool automatic = false)
    {
        InitializeComponent();
        previous = selected ?? [];
        api = source ?? new Nexon();
        this.saved = saved;
        RememberPanel.Visibility = saved == null ? Visibility.Collapsed : Visibility.Visible;
        RefreshSaved();
        MaxHeight = SystemParameters.WorkArea.Height - 12;
        if (existing != null) ShowMembers(existing);
        Loaded += async (_, _) =>
        {
            FocusStep();
            if (automatic) await TryAutomaticAsync();
        };
        Closed += (_, _) =>
        {
            closed = true;
            CancelLookup();
            api.Dispose();
            Secret.Clear();
        };
    }

    private void FocusStep()
    {
        if (Roster == null) Secret.Focus();
        else Members.Focus();
    }

    private void Recenter()
    {
        if (!IsLoaded) return;
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        if (Owner == null || !area.Contains(new Point(Owner.Left, Owner.Top))) return;
        Top = Math.Clamp(Owner.Top + (Owner.ActualHeight - ActualHeight) / 2,
            area.Top, Math.Max(area.Top, area.Bottom - ActualHeight));
        FocusStep();
    }

    private void Error(string message)
    {
        Status.Text = message;
        Status.Visibility = Visibility.Visible;
    }

    private void OpenKey(object sender, RoutedEventArgs args)
    {
        var dialog = new OpenFileDialog { Title = "넥슨 API 키 파일 열기", Filter = "텍스트 파일 (*.txt)|*.txt" };
        if (dialog.ShowDialog(this) == true) AcceptFile(dialog.FileName);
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
        snapshot = saved?.Inspect() ?? default;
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
        RememberHint.Text = snapshot.State == KeyState.Unavailable ? "저장 위치를 확인한 뒤 연결 창을 다시 여세요." :
            present ? "선택하면 목록 조회 성공 후 저장 키를 교체하고 자동 연결을 켭니다. 선택하지 않으면 기존 설정을 유지합니다." :
            "목록 조회에 성공하면 이 Windows 사용자용으로 암호화해 저장하고 다음 실행부터 자동 연결합니다.";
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
        Lookup.Content = busy ? "조회 취소" : "캐릭터 목록 불러오기";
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
                else InvalidatePrevious = true;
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
        Recenter();
    }

    private void ForgetClick(object sender, RoutedEventArgs args) => DeleteSaved();
    internal void DeleteSaved()
    {
        if (closed || saved == null || snapshot.State == KeyState.Missing) return;
        CancelLookup();
        if (saved.Forget(snapshot))
        {
            InvalidatePrevious = true;
            ReturnToEntry();
            Error("저장 키와 자동 연결을 지웠습니다. 진행 중인 산책은 유지됩니다.");
        }
        else Error("저장 키를 삭제하지 못했습니다. 저장 상태를 확인하고 다시 시도하세요.");
        RefreshSaved();
        Recenter();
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
        Recenter();
    }

    private void ChangeKey(object sender, RoutedEventArgs args) => ReturnToEntry();

    internal void ReturnToEntry()
    {
        CancelLookup();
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
        Recenter();
    }

    private void SelectRow(object sender, SelectionChangedEventArgs args)
    {
        if (adjusting) return;
        bool over = Members.SelectedItems.Count > 2;
        if (over)
        {
            adjusting = true;
            while (Members.SelectedItems.Count > 2)
                Members.SelectedItems.RemoveAt(Members.SelectedItems.Count - 1);
            adjusting = false;
        }
        UpdateSelection(over);
    }

    private void UpdateSelection(bool over = false)
    {
        int count = Members.SelectedItems.Count;
        Summary.Text = over ? "최대 두 명까지 선택할 수 있습니다. 바꿀 캐릭터를 먼저 해제하세요." :
            $"선택 {count} / 2    ·    한 명은 동작 보기, 두 명은 함께 산책을 시작합니다.";
        Confirm.IsEnabled = count is 1 or 2;
        Confirm.Content = count == 2 ? "두 명 산책 시작" : "선택한 캐릭터로 시작";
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
        if (Roster == null || Members.SelectedItems.Count is < 1 or > 2) return [];
        return Members.SelectedItems.Cast<Character>().Select(c => new PetSpec(Roster.Choose(c))).ToArray();
    }

    private void ConfirmClick(object sender, RoutedEventArgs args)
    {
        Choices = SelectedPets();
        if (Choices.Length > 0) DialogResult = true;
    }

    private void SampleClick(object sender, RoutedEventArgs args) => Samples(false);
    private void PairClick(object sender, RoutedEventArgs args) => Samples(true);

    private void Samples(bool pair)
    {
        Choices = PetSpec.Samples(pair);
        Roster = null;
        DialogResult = true;
    }
}
