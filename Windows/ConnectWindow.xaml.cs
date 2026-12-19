using System;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Avatar;

public partial class ConnectWindow : Window
{
    private readonly CancellationTokenSource lifetime = new();
    private readonly Nexon api;
    internal Selection? Choice { get; private set; }
    internal Roster? Roster { get; private set; }

    internal ConnectWindow(Roster? existing = null, Nexon? source = null)
    {
        InitializeComponent();
        api = source ?? new Nexon();
        MaxHeight = SystemParameters.WorkArea.Height - 12;
        if (existing != null) ShowMembers(existing);
        Loaded += (_, _) => FocusStep();
        Closed += (_, _) =>
        {
            lifetime.Cancel();
            api.Dispose();
            lifetime.Dispose();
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
        if (dialog.ShowDialog(this) != true) return;
        Secret.Clear();
        try
        {
            Secret.Password = Selection.ReadKey(dialog.FileName);
            Status.Visibility = Visibility.Collapsed;
            Lookup.Focus();
        }
        catch (LoadError error) { Error(error.Message); }
    }

    private async void LookupClick(object sender, RoutedEventArgs args) => await LookupAsync();

    internal async Task LookupAsync()
    {
        if (!Lookup.IsEnabled || Roster != null) return;
        var token = lifetime.Token;
        Status.Visibility = Visibility.Collapsed;
        Lookup.IsEnabled = Secret.IsEnabled = FileButton.IsEnabled = false;
        Lookup.Content = "목록을 불러오는 중…";
        try
        {
            var roster = await api.ListCharacters(Secret.Password.Trim(), token);
            if (!token.IsCancellationRequested) ShowMembers(roster);
        }
        catch (Exception) when (token.IsCancellationRequested) { }
        catch (LoadError ex) { Error(ex.Message); }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                Lookup.IsEnabled = Secret.IsEnabled = FileButton.IsEnabled = true;
                Lookup.Content = "캐릭터 목록 불러오기";
                if (Roster == null) { Secret.Focus(); Secret.SelectAll(); }
            }
        }
    }

    private void ShowMembers(Roster roster)
    {
        Roster = roster;
        Secret.Clear();
        Entry.Visibility = Visibility.Collapsed;
        Picker.Visibility = Confirm.Visibility = Visibility.Visible;
        Lookup.IsDefault = false;
        Confirm.IsDefault = true;
        Summary.Text = $"레벨순 {roster.Members.Length}명   ·   사용할 캐릭터를 선택하세요.";
        Members.ItemsSource = roster.Members;
        Members.SelectedIndex = -1;
        Recenter();
    }

    private void ChangeKey(object sender, RoutedEventArgs args)
    {
        Roster = null;
        Members.ItemsSource = null;
        Picker.Visibility = Confirm.Visibility = Visibility.Collapsed;
        Entry.Visibility = Visibility.Visible;
        Confirm.IsDefault = false;
        Lookup.IsDefault = true;
        Recenter();
    }

    private void SelectRow(object sender, SelectionChangedEventArgs args)
        => Confirm.IsEnabled = Members.SelectedItem is Character;

    private void DoubleClickRow(object sender, MouseButtonEventArgs args)
    {
        if (args.OriginalSource is DependencyObject target &&
            ItemsControl.ContainerFromElement(Members, target) is ListBoxItem { IsSelected: true })
            ConfirmClick(sender, args);
    }

    private void ConfirmClick(object sender, RoutedEventArgs args)
    {
        if (Roster == null || Members.SelectedItem is not Character member) return;
        Choice = Roster.Choose(member);
        DialogResult = true;
    }

    private void SampleClick(object sender, RoutedEventArgs args)
    {
        Choice = null;
        Roster = null;
        DialogResult = true;
    }
}
