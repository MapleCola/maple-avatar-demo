using System;
using System.Windows;

namespace Avatar;

// Only a native adapter can identify a moving shell panel. An ordinary
// foreground window or a ScreenBlock alone is never evidence for a lift.
internal readonly record struct PopupObservation(nint Id, Rect Bounds, double Time);
internal interface IPopupObservationSource
{
    PopupObservation ObservePopup(double now, ScreenBlock block);
}

internal sealed partial class Scene
{
    private ScreenBlock sampledBlock;
    private double popupAt=double.NegativeInfinity;
    private PopupObservation sample;
    public PopupObservation Popup { get; private set; }

    // A single lightweight observation per drawing tick shared by all pets.
    // Keep the slower foreground/desktop sample separate from this overlay.
    private void RefreshPopup(double now)
    {
        Block=sampledBlock;
        Popup=default;
        if (source is not IPopupObservationSource observer) return;
        if (now!=popupAt)
        {
            popupAt=now;
            sample=observer.ObservePopup(now,sampledBlock);
        }
        var r=sample.Bounds;
        if (sample.Id==0 || !(now>=sample.Time && now-sample.Time<=.21) ||
            !(r.Width>0 && r.Height>0) || !double.IsFinite(r.Left) || !double.IsFinite(r.Top) ||
            !double.IsFinite(r.Right) || !double.IsFinite(r.Bottom)) return;
        if (sampledBlock.Present && (sampledBlock.PopupId!=0 ?
            sampledBlock.PopupId!=sample.Id : sampledBlock.Bounds!=r)) return;
        Block=new ScreenBlock(true,r) { PopupId=sample.Id };
        Popup=sample;
    }
}

internal sealed partial class WalkMotion
{
    private PopupObservation observedPopup;
    private DesktopArea popupFloor;
    private Point popupContact;
    private bool onPopup;
    internal bool RidingPopup => onPopup;
    private int upwardSteps;
    private double popupStart, firstRise, lastFloorStep=double.NegativeInfinity;

    // Never re-board a panel after leaving its edge, grabbing the pet,
    // or rejecting a discontinuity. Wait for a new opening.
    private void LeavePopup()
    {
        upwardSteps=-1;
        onPopup=false;
    }

    private bool CanFollowPopup(Walker actor, DesktopArea area, PopupObservation current, bool interrupted)
    {
        var box=current.Bounds;
        var work=area.Work;
        var dpi=area.Dpi;
        if (area.Target!=0 || area!=previous || !started || transit.Point.Mode!=TravelMode.Walking ||
            transit.Point.Ground.Id!=0 || transit.Point.Y!=work.Bottom || interrupted ||
            actor.Idle || !actor.CanWalk || actor.Space.IsHeld(actor) || !onPopup && actor.Space.Avoids(current.Id) ||
            box.Top<work.Top+bottom.AnchorY || box.Top>work.Bottom || box.Bottom<work.Bottom-24*dpi ||
            box.Left<work.Left-24*dpi || box.Right>work.Right+24*dpi ||
            box.Width<2*floor.Radius+32*dpi || actor.X<box.Left || actor.X>box.Right)
            return false;

        if (observedPopup.Id!=current.Id)
        {
            // Record eligibility at first contact. Do not collect evidence
            // retrospectively for pets entering from the side or at rest.
            popupFloor=area.Floor;
            popupStart=current.Time;
            upwardSteps=0;
            return !actor.Touching && !actor.PointerDown && !actor.Space.Moving && !actor.Space.IsReacting(actor) &&
                !actor.PassingBehind && !actor.Occluded && current.Time-lastFloorStep<=.15 &&
                current.Time>=lastFloorStep-.025 && work.Bottom-box.Top<=12*dpi &&
                actor.X>=box.Left+floor.Radius && actor.X<=box.Right-floor.Radius;
        }
        if (upwardSteps<0 || popupFloor!=area.Floor) return false;
        var old=observedPopup.Bounds;
        double elapsed=current.Time-observedPopup.Time;
        if (elapsed==0) return old==box;
        double rise=old.Top-box.Top;
        if (elapsed<0 || elapsed>.21 || Math.Abs(old.Left-box.Left)>dpi ||
            Math.Abs(old.Right-box.Right)>dpi ||
            Math.Min(Math.Abs(old.Height-box.Height),Math.Abs(old.Bottom-box.Bottom))>2*dpi ||
            rise<0 || rise>Math.Min(96,3200*elapsed+4)*dpi ||
            rise>0 && (elapsed>.10 || current.Time-popupStart>.42)) return false;
        if (!onPopup)
        {
            if (actor.Touching || actor.PointerDown || actor.Space.Moving || actor.Space.IsReacting(actor) ||
                current.Time-popupStart>.16 || work.Bottom-box.Top>48*dpi) return false;
            // A duplicate timestamp is just a cached sample (handled above).
            // A genuinely new but stationary sample breaks the rising run.
            if (rise<dpi) upwardSteps=0;
            else
            {
                if (++upwardSteps==1) firstRise=rise;
                else
                {
                    // Two ordinary 25 ms steps of a 320 px / 400 ms opening
                    // can cover 40 px. A tiny nudge then a jump is not that.
                    if (work.Bottom-box.Top>24*dpi &&
                        (rise>2*firstRise || firstRise>2*rise || current.Time-popupStart>.10)) return false;
                    onPopup=true;
                }
            }
        }
        return true;
    }

    private void UpdatePopup(Scene scene, Walker actor, ref DesktopArea area, ref double dt, double now, bool interrupted)
    {
        var current=scene.Popup;
        if (current.Id==0 && observedPopup.Id==0) return;
        if (current.Id==0 || onPopup && current.Id!=observedPopup.Id ||
            !CanFollowPopup(actor,area,current,interrupted))
        {
            if (onPopup)
            {
                area=DropFromPopup(scene,actor,now);
                dt=0;
            }
            else LeavePopup();
        }
        observedPopup=current;
    }

    private DesktopArea DropFromPopup(Scene scene, Walker actor, double now)
    {
        // Release from the last drawn top, never the new panel's top
        // or the unseen floor path used for horizontal walking.
        var foot=popupContact;
        var site=DropPlacement.Choose(scene,scene.SupportFloor(foot,popupFloor),
            foot,bounds,lane,false,observedPopup.Id,solo,size,actor);
        LeavePopup();
        actor.Space.EndGreeting(actor,now);
        Pin(site,foot,now);
        actor.LoseMenuSupport();
        excursion.Cancel(actor,true);
        actor.Unbook();
        actor.NewPath();
        return site.Area;
    }
}
