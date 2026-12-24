using System;
using System.Windows;

namespace Avatar;

// Screen pixels at press time are stable even while the walking HWND translates.
// A true button-up below threshold is a tap. Capture loss and teardown only cancel.
internal sealed class DirectDrag(Scene? desktop=null)
{
    private Point start;
    private SpriteLayout? atPress;
    private Pose pose;
    private nint? dragWindow, ascentAtPress;
    private uint? ownerAtGrip;
    private bool ignoreTap, fromPopup;
    private double scale, threshold, deadline;
    public bool Pressed => atPress.HasValue;
    public bool FromPopup(nint id) => Pressed && fromPopup && id!=0 && dragWindow==id;

    public static bool Available(Walker? actor) => CanPress(actor) && actor!.DragWindow.HasValue;
    public static bool CanPress(Walker? actor) =>
        actor is { Ready:true, Idle:false, Occluded:false } &&
        actor.Space.DirectDrag && !actor.Space.Moving;

    public static bool Hits(SpriteLayout drawing,Point screen,double scale,bool right,int[] pixel) =>
        drawing.Box.Contains(screen) && Grip.Hit(drawing,screen,scale,right,pixel);

    public bool Press(Walker actor,Point screen,SpriteLayout drawing,double zoom,Pose current,
        double device,double now,int[] pixel)
    {
        if (Pressed || !CanPress(actor) || !Hits(drawing,screen,zoom,current.Right,pixel)) return false;
        start=screen;
        atPress=drawing;
        pose=current;
        scale=zoom;
        threshold=Math.Max(4,Math.Ceiling(4*device));
        deadline=now+20;
        dragWindow=actor.DragWindow;
        fromPopup=false;
        ascentAtPress=actor.InTransit ? actor.Rail?.Area.Target ?? actor.Booking?.Id : null;
        // Reserve the pointer for a possible drag. A press during a response
        // never becomes a new tap, even if the user releases after it ends.
        ignoreTap=actor.TapBusy(now);
        if (!actor.InTransit && !ignoreTap) actor.Press(now);
        actor.PointerDown=true;
        return true;
    }

    public bool Valid(Walker actor,double now) => Pressed && now<deadline &&
        (actor.Space.IsHeld(actor) || CanPress(actor));

    public bool Track(Walker actor,WalkMotion motion,Point screen,double now)
    {
        if (!Valid(actor,now) || !double.IsFinite(screen.X) || !double.IsFinite(screen.Y)) return false;
        if (!actor.Space.IsHeld(actor))
        {
            if (Math.Abs(screen.X-start.X)<threshold && Math.Abs(screen.Y-start.Y)<threshold) return true;
            // A press can cross takeoff on the same trip. A natural fall or
            // a different support must not turn an old press into a grab.
            if (!dragWindow.HasValue || actor.DragWindow is not { } current ||
                current!=dragWindow && current!=ascentAtPress ||
                !actor.Space.BeginDrag(actor,start.X,now)) return false;
            dragWindow=current;
            ownerAtGrip=current!=0 ? desktop?.WindowOwner(current) : null;
            fromPopup=motion.RidingPopup;
            motion.Grab(start,atPress!.Value,scale,pose);
        }
        motion.Move(screen);
        return true;
    }

    public void Finish(Walker actor,WalkMotion motion,Scene scene,Point screen,double now)
    {
        // Check the final displacement even when no intervening move was delivered.
        bool valid=Track(actor,motion,screen,now);
        bool tap=valid && !actor.Space.IsHeld(actor) && !ignoreTap;
        if (valid && actor.Space.IsHeld(actor))
        {
            // Commit before either walker can take its next step. End alone is cancellation.
            var ground=motion.Drop(scene,actor,now);
            // A transient panel cannot accept a manual drop. Merely moving
            // sideways over it would otherwise look like a drop to the floor.
            if ((!fromPopup || screen.Y-start.Y>=threshold) &&
                dragWindow is { } window && window!=0 && ground.Id!=window &&
                (ground.Id==0 || ground.Y>atPress!.Value.ContactY))
                actor.Space.PulledDown(window,now,scene,ownerAtGrip);
        }
        End(actor,motion);
        if (tap) actor.Tap(screen.X,now);
    }

    public void End(Walker actor,WalkMotion motion)
    {
        if (!Pressed) return;
        atPress=null;
        actor.PointerDown=false;
        actor.ReleasePress();
        if (!actor.Space.IsHeld(actor)) return;
        actor.FinishingDrop=true;
        motion.Release();
        actor.Space.SetMove(false,0);
    }
}
