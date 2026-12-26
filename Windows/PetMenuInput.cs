using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Avatar;

internal partial class PetMenu
{
    // One successful, visible panel owns the group's pre-menu foreground.
    // A failed attempt to place another panel must not overwrite that choice.
    private static readonly ConditionalWeakTable<ActivityPlan,PetMenu> current=new();
    private bool OwnsMenu => !closing && !blocked && FollowsPet &&
        (Owner==null || current.TryGetValue(Plan,out var menu) && menu==this);

    private void ClaimMenu(ActivityKey candidate,IReadOnlyList<CoverWindow>? windows)
    {
        if (Owner==null || windows==null || blocked || closing || frame.IsEmpty) return;
        if (current.TryGetValue(Plan,out var previous))
        {
            if (previous==this) return;
            previous.Dismiss(false);
        }
        current.Add(Plan,this);
        DesktopActivities.Capture(Plan,candidate,windows);
        DesktopActivities.Chosen+=ActivityChosen;
    }

    private void ActivityChosen(ActivityPlan plan)
    {
        if (plan==Plan) Dismiss(false);
    }

    private void RetireMenu()
    {
        DesktopActivities.Chosen-=ActivityChosen;
        if (current.TryGetValue(Plan,out var panel) && panel==this)
        {
            current.Remove(Plan);
            DesktopActivities.Capture(Plan,default,[]);
        }
        pressed=null;
    }

    private static Button? HitButton(IInputElement? hit)
    {
        for (var visual=hit as Visual; visual!=null; visual=VisualTreeHelper.GetParent(visual) as Visual)
            if (visual is Button button) return button;
        return null;
    }

    // Preview events are delivered to the button with capture, even after
    // layout or scroll changes. Hit-test the *current* button outline too.
    private readonly record struct Intent(Button Button,bool Maple,bool Homework,DayMode? Action,int Revision);
    private Intent? pressed;
    private Intent? At(Point local)
    {
        if (!OwnsMenu || HitButton(InputHitTest(local)) is not {IsEnabled:true} button) return null;
        int i=buttons.IndexOf(button);
        var choices=maple ? ActivityBubble.Maple : ActivityBubble.Main;
        DayMode? action=i>=0 ? choices[i].Action(Plan.Mode) : null;
        return new Intent(button,maple,homework,action,partner?.Revision ?? 0);
    }

    private void CancelSelection()
    {
        var prior=pressed;
        pressed=null;
        if (prior is {} p && p.Button.IsMouseCaptured) p.Button.ReleaseMouseCapture();
    }

    private void StartSelection(object sender,MouseButtonEventArgs e)
    {
        if (pressed!=null)
        {
            CancelSelection();
            if (e.ChangedButton!=MouseButton.Left) {e.Handled=true;return;}
        }
        if (!OwnsMenu || CoveredClick(e,out _)) {e.Handled=true;return;}
        if (e.ChangedButton!=MouseButton.Left) return;
        pressed=At(e.GetPosition(this));
        if (pressed==null && !homework && partner==null)
        {
            e.Handled=true;
            if (e.OriginalSource==this) Dismiss();
        }
    }

    private void FinishSelection(object sender,MouseButtonEventArgs e)
    {
        if (e.ChangedButton!=MouseButton.Left) return;
        if (!OwnsMenu || CoveredClick(e,out var input)) {CancelSelection();e.Handled=true;return;}
        var hit=At(e.GetPosition(this));
        if (pressed is {} down)
        {
            // Do not let capture deliver this release to a different command.
            // Mouse-activated modes commit here, using this release's inventory.
            // Keyboard and automation still go through Button.Click.
            int index=buttons.IndexOf(down.Button);
            if (hit!=down || !down.Button.IsMouseCaptured)
            {
                CancelSelection();
                e.Handled=true;
            }
            else if (index>=0)
            {
                e.Handled=true;
                CancelSelection();
                Select((maple ? ActivityBubble.Maple : ActivityBubble.Main)[index],input);
            }
            else pressed=null;
        }
        else if (!homework && partner==null || hit!=null) e.Handled=true;
        if (homework) Dispatcher.InvokeAsync(CaptureOutside,DispatcherPriority.Input);
    }
}
