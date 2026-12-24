using System;
using System.Windows;

namespace Avatar;

// Screen pixels at press time are stable even while the walking HWND translates.
// A true button-up below threshold is a tap. Capture loss and teardown only cancel.
internal sealed class DirectDrag
{
    private Point start;
    private SpriteLayout? atPress;
    private Pose pose;
    private bool startedInTransit, ignoreTap;
    private double scale, threshold, deadline;
    public bool Pressed => atPress.HasValue;

    public static bool Available(Walker? actor) => CanPress(actor) && !actor!.InTransit;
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
        startedInTransit=actor.InTransit;
        // Reserve the pointer for a possible drag. A press during a response
        // never becomes a new tap, even if the user releases after it ends.
        ignoreTap=actor.TapBusy(now);
        if (!startedInTransit && !ignoreTap) actor.Press(now);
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
            // Flight accepts a tap only. Do not turn it into a grab on landing.
            if (startedInTransit || !actor.Space.BeginDrag(actor,start.X,now)) return false;
            motion.Grab(start,atPress!.Value,scale,pose);
        }
        motion.Move(screen);
        return true;
    }

    public void Finish(Walker actor,WalkMotion motion,Point screen,double now)
    {
        // Check the final displacement even when no intervening move was delivered.
        bool tap=Track(actor,motion,screen,now) && !actor.Space.IsHeld(actor) && !ignoreTap;
        End(actor,motion);
        if (tap) actor.Tap(screen.X,now);
    }

    public void End(Walker actor,WalkMotion motion)
    {
        if (!Pressed) return;
        atPress=null;
        actor.ReleasePress();
        if (!actor.Space.IsHeld(actor)) return;
        motion.Release();
        actor.Space.SetMove(false,0);
    }
}
