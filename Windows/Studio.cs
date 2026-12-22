using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;

namespace Avatar;

internal enum StudioPage { Walk, Motions, Tasks, Connect }

public partial class Gallery
{
    private StudioPage page;
    private RadioButton[] tabs = [];
    private HomeworkDialog.Card? task;
    private ConnectionPanel? picker;
    private bool automaticLookup, walkAfterLookup;
    internal StudioPage Page => page;

    private void InitializePages()
    {
        var version = typeof(Gallery).Assembly.GetName().Version;
        var info = typeof(Gallery).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        var preview = info?.InformationalVersion.Contains("-studio") == true ? " · UI 시험판" : "";
        BuildLabel.Text = $"{version?.ToString(3)}  ·  Windows{preview}";
        tabs = [SocialButton, GalleryButton, HomeworkButton, ConnectButton];
        SocialButton.IsChecked = true;
        foreach (var tab in tabs)
            tab.Checked += (_, _) => Navigate((StudioPage)Array.IndexOf(tabs, tab));
        EnterPage();
    }

    internal void Navigate(StudioPage target)
    {
        if (closed || page == target || !tabs[(int)target].IsEnabled) return;
        LeavePage();
        page = target;
        tabs[(int)page].IsChecked = true;
        if (!suspended) EnterPage();
    }

    private void EnterPage()
    {
        if (closed || suspended) return;
        PageTitle.Text = (string)tabs[(int)page].Content;
        Mode.Visibility = page == StudioPage.Connect ? Visibility.Collapsed : Visibility.Visible;
        SettingsPage.Visibility = page == StudioPage.Walk ? Visibility.Visible : Visibility.Collapsed;
        MotionPage.Visibility = page == StudioPage.Motions ? Visibility.Visible : Visibility.Collapsed;
        TasksPage.Visibility = page == StudioPage.Tasks ? Visibility.Visible : Visibility.Collapsed;
        ConnectHost.Visibility = page == StudioPage.Connect ? Visibility.Visible : Visibility.Collapsed;
        last = time.Elapsed.TotalSeconds;
        switch (page)
        {
            case StudioPage.Walk:
                SettingsPage.Bind(group);
                break;
            case StudioPage.Motions:
                group.SetViewer(true);
                break;
            case StudioPage.Tasks:
                ConnectTasks();
                break;
            case StudioPage.Connect:
                ConnectAccount();
                break;
        }
        Refresh();
    }

    private void LeavePage()
    {
        SettingsPage.FinishDrag();
        timer.Stop();
        ClearImages();
        group.SetViewer(false);
        DisconnectTasks();
        if (picker != null)
        {
            if (picker.InvalidatePrevious) roster = null;
            picker.Close();
            ConnectHost.Content = null;
            picker = null;
            walkAfterLookup = false;
        }
    }

    private void OpenFromTray(StudioPage target)
    {
        if (closed || exiting || !IsEnabled) return;
        Navigate(target);
        ShowViewer();
    }

    private void ConnectTasks()
    {
        if (task != null) return;
        task = new HomeworkDialog.Card(Active, group.Settings, inline: true);
        TaskHost.Content = task;
        PairTasks.Visibility = group.Pets.Count == 2 ? Visibility.Visible : Visibility.Collapsed;
        Active.Homework.Changed += TaskUpdated;
    }

    private void TaskUpdated() => SaveWarning.Visibility = group.Settings.Saved ? Visibility.Collapsed : Visibility.Visible;

    private void DisconnectTasks()
    {
        if (task == null) return;
        Active.Homework.Changed -= TaskUpdated;
        task.Disconnect();
        TaskHost.Content = null;
        task = null;
    }

    private void EditHomework(object sender, RoutedEventArgs e)
    {
        // The edit flag has a single owner, even in the two-character comparison.
        DisconnectTasks();
        try { HomeworkDialog.Edit(group, this); }
        finally { if (!closed && !suspended && page == StudioPage.Tasks) ConnectTasks(); }
    }

    internal void OpenPicker(bool onlyWalk = false, bool automatic = false)
    {
        if (!ConnectButton.IsEnabled || closed || page == StudioPage.Connect) return;
        automaticLookup = automatic;
        walkAfterLookup = onlyWalk;
        Navigate(StudioPage.Connect);
    }

    private void ConnectAccount()
    {
        if (picker != null) return;
        group.Space.SetMove(false, 0);
        var selected = group.Pets.Select(p => p.Spec.Character).OfType<Selection>().ToArray();
        picker = new ConnectionPanel(roster, selected: selected, saved: savedKey, automatic: automaticLookup);
        automaticLookup = false;
        picker.Confirmed += AcceptSelection;
        ConnectHost.Content = picker;
    }

    private void AcceptSelection()
    {
        if (picker == null || picker.Choices.Length == 0) return;
        var choices = picker.Choices;
        var next = picker.Roster;
        bool onlyWalk = walkAfterLookup;
        Navigate(StudioPage.Walk);
        roster = next;
        Configure(choices, onlyWalk, startWalk: true);
        FocusPet(0);
    }
}
