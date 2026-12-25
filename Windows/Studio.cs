using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Avatar;

internal enum StudioPage { Home, Motions, Walk, Connect }

// Samples keep their own colors when the walking order changes.
internal static class PetColors
{
    private static readonly (Brush Accent, Brush Portrait)[] Colors =
    [
        Pair(0x006F62, 0xD0EFE6, 0xEDF9F6), Pair(0x714BA8, 0xE3DEF2, 0xF4F1FA),
        Pair(0x135E97, 0xD8ECFF, 0xF0F8FF), Pair(0x9A490D, 0xFFE7CE, 0xFFF6EE),
        Pair(0x416F1A, 0xE5F1CC, 0xF6FBEF), Pair(0xA13965, 0xFFE1EA, 0xFFF3F7)
    ];

    private static (Brush, Brush) Pair(int accent, int start, int end)
    {
        static Color Rgb(int n) => Color.FromRgb((byte)(n >> 16), (byte)(n >> 8), (byte)n);
        var ink = new SolidColorBrush(Rgb(accent));
        var tint = new LinearGradientBrush(Rgb(start), Rgb(end), new Point(0,0), new Point(1,1));
        ink.Freeze();
        tint.Freeze();
        return (ink, tint);
    }
    private static int Index(PetSession pet) => pet.Spec.Character == null ? pet.Spec.SampleIndex : pet.Lane;
    internal static Brush Accent(PetSession pet) => Colors[Index(pet)].Accent;
    internal static Brush Portrait(PetSession pet) => Colors[Index(pet)].Portrait;
}

public partial class Gallery
{
    private StudioPage page;
    private RadioButton[] tabs = [];
    private ConnectionPanel? picker;
    private bool automaticLookup, walkAfterLookup;
    internal StudioPage Page => page;

    private void InitializePages()
    {
        var version = typeof(Gallery).Assembly.GetName().Version;
        var info = typeof(Gallery).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>();
        var preview = info?.InformationalVersion.Contains("-studio") == true ? " · UI 시험판" : "";
        BuildLabel.Text = $"{version?.ToString(3)}  ·  Windows{preview}";
        tabs = [HomeButton, GalleryButton, SocialButton, ConnectButton];
        HomeButton.IsChecked = true;
        SettingsPage.TrayAlerts.Click += (_, _) => ToggleTrayNotice();
        SettingsPage.AutoUpdate.Click += (_, _) => ToggleAutoUpdate();
        SettingsPage.TrayButton.Click += HideViewerClick;
        SettingsPage.CheckUpdate.Click += UpdateClick;
        // The app-wide controls mirror the shortcuts in the sidebar.
        SettingsPage.CheckUpdate.SetBinding(IsEnabledProperty,
            new System.Windows.Data.Binding(nameof(IsEnabled)) { Source = UpdateButton });
        SettingsPage.UpdateText.SetBinding(TextBlock.TextProperty,
            new System.Windows.Data.Binding(nameof(TextBlock.Text)) { Source = UpdateLabel });
        SettingsPage.UpdateMark.SetBinding(VisibilityProperty,
            new System.Windows.Data.Binding(nameof(Visibility)) { Source = UpdateDot });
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
        WalkWait.Visibility = Visibility.Collapsed;
        PageTitle.Text = (string)tabs[(int)page].Content;
        Mode.Visibility = page == StudioPage.Motions ? Visibility.Visible : Visibility.Collapsed;
        SettingsPage.Visibility = page == StudioPage.Walk ? Visibility.Visible : Visibility.Collapsed;
        MotionPage.Visibility = page == StudioPage.Motions ? Visibility.Visible : Visibility.Collapsed;
        HomePage.Visibility = page == StudioPage.Home ? Visibility.Visible : Visibility.Collapsed;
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
            case StudioPage.Home:
                HomePage.Bind(Active);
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
        HomePage.Unbind();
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

    private void OpenDetails(PetSession pet)
    {
        if (closed || exiting || !IsEnabled || !group.Pets.Contains(pet)) return;
        // Detach the old page *before* moving focus. Switching B from a menu
        // while previewing A must never activate B's full gallery or query A.
        if (page != StudioPage.Home || Active != pet)
        {
            LeavePage();
            group.Focus(pet);
            page = StudioPage.Home;
            HomeButton.IsChecked = true;
            if (!suspended) EnterPage();
        }
        ShowViewer();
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
        var selected = group.Presence.Available ? group.Presence.Originals.Select(p => p.Character).OfType<Selection>().ToArray() :
            group.Pets.Select(p => p.Spec.Character).OfType<Selection>().ToArray();
        picker = new ConnectionPanel(roster, selected: selected, saved: savedKey, automatic: automaticLookup, settings: group.Settings);
        if (roster!=null && group.Presence.Available) picker.BindPresence(group);
        automaticLookup = false;
        picker.Confirmed += AcceptSelection;
        ConnectHost.Content = picker;
    }

    private void AcceptSelection()
    {
        if (picker == null || picker.Choices.Length == 0) return;
        if (picker.Roster!=null && picker.KeepsPresence) { Navigate(StudioPage.Home); return; }
        var choices = picker.Choices;
        var next = picker.Roster;
        bool onlyWalk = walkAfterLookup;
        // Bind only the newly confirmed character, never the previous account.
        LeavePage();
        roster = next;
        page = StudioPage.Home;
        HomeButton.IsChecked = true;
        Configure(choices, onlyWalk, startWalk: true, selectFirst: true);
        if (!suspended) EnterPage();
    }
}
