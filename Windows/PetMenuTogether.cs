using System;
using System.Windows;
using System.Windows.Input;

namespace Avatar;

internal partial class PetMenu
{
    private PartnerPanel? partner;
    private readonly PetSpec openedFor;
    private DesktopArea? drivingArea;
    private Rect partnerInk;
    private PartnerKeys keys;
    private bool dispatching;
    internal bool Driving { get; private set; }
    private bool SamePet => ReferenceEquals(pet.Spec,openedFor) && pet.Walking &&
        pet.Actor.Space.At(pet.Lane)==pet.Actor && !pet.BlockedByPresence;

    // Both Answer and BeginManual release the ordinary menu hold synchronously.
    // Keep the same foreground window and its existing protected-area checks.
    internal bool FollowsPet => partner==null ? pet.MenuOpen : SamePet &&
        (dispatching || (Driving ? pet.ManualActive : pet.MenuOpen));

    internal bool CanUse(PartnerPanel panel) =>
        partner==panel && !dispatching && !Driving && OwnsMenu && SamePet;

    private void OpenTogether(object sender,RoutedEventArgs e)
    {
        if (!OwnsMenu || maple || homework || partner!=null) return;
        if (!SamePet) { Dismiss(false); return; }
        CancelSelection();
        ChoicesView.Visibility=Visibility.Collapsed;
        partnerInk=sprite;
        partner=new PartnerPanel(this,pet);
        PartnerHost.Content=partner;
        PartnerHost.Visibility=Visibility.Visible;
        pet.Changed+=PartnerChanged;
        PositionWindow();
        partner?.Open();
    }

    private void PartnerChanged(PetSession changed)
    {
        if (partner==null || changed!=pet || closing || blocked || dispatching) return;
        if (!FollowsPet) { Dismiss(false); return; }
        partner.RefreshPage();
    }

    internal void BackToActivities(PartnerPanel panel)
    {
        if (!CanUse(panel)) return;
        ReleasePartner();
        ShowChoices(false);
        Together.Focus();
    }

    private void ReleasePartner()
    {
        pet.Changed-=PartnerChanged;
        if (Driving)
        {
            Driving=false;
            keys=default;
            pet.EndManual();
        }
        if (partner==null) return;
        partner=null;
        PartnerHost.Content=null;
        PartnerHost.Visibility=Visibility.Collapsed;
    }

    internal void AskPartner(PartnerPanel panel,PartnerAsk ask)
    {
        if (!CanUse(panel)) return;
        CancelSelection();
        dispatching=true;
        bool answered;
        try { answered=pet.Answer(ask); }
        finally { dispatching=false; }
        if (answered) { Dismiss(false); return; }
        string reason=pet.ReplyStatus;
        if (!RestorePartner(panel)) return;
        panel.Warn(string.IsNullOrWhiteSpace(reason) ? "지금은 반응을 확인할 수 없어요." : reason);
    }

    private bool RestorePartner(PartnerPanel panel)
    {
        if (closing || blocked || partner!=panel) return false;
        if (SamePet && (pet.MenuOpen || pet.OpenMenu(false))) return true;
        Dismiss(false);
        return false;
    }

    internal void StartDriving(PartnerPanel panel)
    {
        if (!CanUse(panel) || !IsActive || !IsKeyboardFocusWithin || !pet.CanManual ||
            !panel.Exit.Focus() || !panel.Exit.IsKeyboardFocused) return;
        CancelSelection();
        keys=default;
        dispatching=true;
        try { Driving=pet.BeginManual(); }
        finally { dispatching=false; }
        if (!Driving)
        {
            if (RestorePartner(panel)) panel.Warn(pet.ManualStatus);
            return;
        }
        if (closing || blocked || !SamePet || !IsActive || !IsKeyboardFocusWithin || !pet.ManualActive)
        {
            ReleasePartner();
            Dismiss(false);
            return;
        }
        panel.DrivingStarted();
        PositionWindow();
    }

    private void PartnerKey(KeyEventArgs e,bool down)
    {
        if (!Driving) return;
        if (!IsActive || !IsKeyboardFocusWithin || !OwnsMenu)
        {
            Dismiss(false);
            return;
        }
        var key=e.Key switch {
            Key.System=>e.SystemKey, Key.ImeProcessed=>e.ImeProcessedKey, _=>e.Key
        };
        var previous=keys.Held;
        // Start moves focus to Exit. Its activating Enter must not repeat there.
        if (down && e.Key==Key.Enter && e.IsRepeat) { e.Handled=true; return; }
        // Release movement on a shortcut, leaving the modifier to the system.
        if (down && key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            keys=default;
        else if (keys.Accept(key,down,e.IsRepeat,Keyboard.Modifiers)) e.Handled=true;
        if (keys.Held!=previous && !pet.SetManual((int)keys.Held)) Dismiss(false);
    }

    private void TogetherKeyDown(KeyEventArgs e)
    {
        if (Driving) { PartnerKey(e,true); return; }
        if (partner==null) return;
        if (e.IsRepeat && e.Key is Key.Enter or Key.Space) { e.Handled=true; return; }
        if (Keyboard.Modifiers!=ModifierKeys.None) return;
        if (e.Key==Key.Back && !partner.Day.IsKeyboardFocusWithin)
        {
            e.Handled=true;
            if (!e.IsRepeat) partner.Back();
        }
    }

    // The caller already holds the physical sprite and clip rectangles. Do
    // not query monitors, rebuild controls, or allocate on ordinary frames.
    private bool CoversPartner(Rect ink,DesktopArea area)
    {
        if (partner==null) return false;
        partnerInk=ink;
        bool changed=false;
        if (Driving)
        {
            partner.DriveHint(pet.ManualStatus);
            if (area.Dpi>0 && area.Work.Width>0 && area.Work.Height>0 &&
                (drivingArea is not {} last || area.Work!=last.Work || area.Dpi!=last.Dpi))
            {
                drivingArea=area.Floor;
                changed=true;
            }
        }
        return changed || GameMask.Overlaps(frame,ink);
    }
}
