using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;

namespace Avatar;

internal partial class TrayNotice : Window
{
    private readonly Preferences settings;
    private readonly DispatcherTimer timeout = new() { Interval = TimeSpan.FromSeconds(12) };

    internal TrayNotice(Preferences settings)
    {
        this.settings = settings;
        InitializeComponent();
        // The main window is already hidden. This notice neither owns it nor takes focus.
        Loaded += (_, _) =>
        {
            Place();
            UpdateTimeout();
        };
        SizeChanged += (_, _) => { if (IsLoaded) Place(); };
        timeout.Tick += (_, _) => Close();
        MouseEnter += (_, _) => UpdateTimeout();
        MouseLeave += (_, _) => UpdateTimeout();
        IsKeyboardFocusWithinChanged += (_, _) => UpdateTimeout();
        Closed += (_, _) => timeout.Stop();
    }

    private void Place()
    {
        var work = SystemParameters.WorkArea;
        Left = Math.Max(work.Left, work.Right - ActualWidth - 16);
        Top = Math.Max(work.Top, work.Bottom - ActualHeight - 16);
    }

    private void UpdateTimeout()
    {
        timeout.Stop();
        if (IsVisible && !IsMouseOver && !IsKeyboardFocusWithin) timeout.Start();
    }

    private void ChangePreference(object sender, RoutedEventArgs e)
    {
        settings.SetTrayNotice(DoNotShow.IsChecked != true);
        WriteError.Visibility = settings.Saved ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Dismiss(object sender, RoutedEventArgs e) => Close();

    private void KeyPress(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        e.Handled = true;
        Close();
    }
}
