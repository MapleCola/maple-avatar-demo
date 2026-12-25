using System;
using System.Windows;
using System.Windows.Controls.Primitives;

namespace Avatar;

internal static partial class Checks
{
    // No network, installed executables or process launches. The UI and the
    // startup callback use the same gate on the WPF dispatcher.
    private static void CheckUpdateDecisions()
    {
        const string next="0.23.1";
        var off=new WindowsUpdateGate();
        Check(off.CheckLaunch([],false) && !off.Begin(true,true,next),
            "opting in after launch leaves this run at notification only");
        foreach(string arg in new[]{"--sample","--sample-check","--verify","--six","--count","--pair",
            "--maple-install","--update-receipt","--update-reverted"})
        {
            var blocked=new WindowsUpdateGate();
            Check(!blocked.CheckLaunch([arg],true) && !blocked.CheckLaunch([],true) &&
                !blocked.Begin(true,true,next),"no startup update for "+arg);
        }
        foreach(string? version in new string?[]{null,""})
        {
            var missing=new WindowsUpdateGate();
            Check(missing.CheckLaunch([],true) && !missing.Begin(true,true,version),
                "a failed or current launch check cannot trigger installation");
        }
        var revoked=new WindowsUpdateGate();
        Check(revoked.CheckLaunch([],true) && !revoked.Cancel(automaticOnly:true) &&
            !revoked.Begin(true,true,next),"off then on during the check revokes this launch");
        var manual=new WindowsUpdateGate();
        Check(manual.CheckLaunch([],true) && manual.Begin(false,true,null) &&
            !manual.Begin(true,true,next) && !manual.Cancel(automaticOnly:true) && manual.Install(false,false),
            "a manual click wins a pending check and survives disabling automatic updates");
        manual.Finish();
        Check(!manual.Begin(true,true,next),"a late notice cannot follow a completed manual check");

        WindowsUpdateGate Download()
        {
            var gate=new WindowsUpdateGate();
            if(!gate.CheckLaunch([],true) || !gate.Begin(true,true,next))
                throw new Exception("automatic download did not start");
            return gate;
        }
        foreach(bool optOut in new[]{false,true})
        {
            var cancelled=Download();
            Check(cancelled.Cancel(optOut) && cancelled.Cancelling && !cancelled.Cancel() &&
                !cancelled.Install(false,true),"download cancellation beats a ready result, opt-out "+optOut);
            cancelled.Finish();
            Check(!cancelled.Begin(true,true,next) && cancelled.Begin(false,false,null),
                "a cancelled download can only be retried explicitly");
        }
        Check(!Download().Install(true,true) && !Download().Install(false,false),
            "exit or revoked consent prevents a ready result from reaching the worker");
        var job=Download();
        Check(!job.Begin(false,true,next) && !job.Begin(true,true,next) &&
            job.Install(false,true) && !job.Install(false,true) && !job.Cancel(),
            "one startup download can hand off to the installer exactly once");
        job.Finish();
        Check(!job.CheckLaunch([],true) && !job.Begin(true,true,next) && job.Begin(false,true,null),
            "installer failure never schedules another automatic attempt");
    }

    private static void CheckAutoUpdate()
    {
        CheckUpdateDecisions();
        var settings=new Preferences();
        using var group=new PetGroup(preferences:settings,automatic:true);
        var gallery=new Gallery(group,(_,_)=>throw new Exception("unexpected tray"));
        try
        {
            var page=gallery.SettingsPage;
            page.Bind(group);
            Check(page.AutoUpdate.IsChecked==false && !settings.AutoUpdate &&
                page.AutoUpdateHint.Text.Contains("다시 시작"),"automatic restart is opt-in and explained");
            foreach(bool value in new[]{true,false})
            {
                page.AutoUpdate.IsChecked=value;
                page.AutoUpdate.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                page.Bind(group);
                Check(settings.Saved && settings.AutoUpdate==value && page.AutoUpdate.IsChecked==value,
                    "automatic update preference survives rebinding, enabled "+value);
            }
        }
        finally { gallery.ExitApp(); }
    }
}
