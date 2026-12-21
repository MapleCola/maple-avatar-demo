using System;
using System.Windows;

namespace Avatar;

// Screen pixels at press time are stable even while the walking HWND translates.
// Do not ask for a pose, claim the pair or alter a goal on a click.
internal sealed class DirectDrag
{
    private Point start;
    private SpriteLayout? atPress;
    private Pose pose;
    private double scale, threshold, deadline;
    public bool Pressed => atPress.HasValue;

    public static bool Available(Walker? actor) =>
        actor is { Ready:true, Idle:false, InTransit:false, Occluded:false } &&
        actor.Space.DirectDrag && !actor.Space.Moving;

    public static bool Hits(SpriteLayout drawing,Point screen,double scale,bool right,Rect badge,int[] pixel) =>
        !badge.Contains(screen) && drawing.Box.Contains(screen) && Grip.Hit(drawing,screen,scale,right,pixel);

    public bool Press(Walker actor,Point screen,SpriteLayout drawing,double zoom,Pose current,
        double device,double now,int[] pixel)
    {
        if (Pressed || !Available(actor) || !Hits(drawing,screen,zoom,current.Right,actor.Badge,pixel)) return false;
        start=screen;
        atPress=drawing;
        pose=current;
        scale=zoom;
        threshold=Math.Max(4,Math.Ceiling(4*device));
        deadline=now+20;
        return true;
    }

    public bool Valid(Walker actor,double now) => Pressed && now<deadline &&
        (actor.Space.IsHeld(actor) || Available(actor));

    public bool Track(Walker actor,WalkMotion motion,Point screen,double now)
    {
        if (!Valid(actor,now) || !double.IsFinite(screen.X) || !double.IsFinite(screen.Y)) return false;
        if (!actor.Space.IsHeld(actor))
        {
            if (Math.Abs(screen.X-start.X)<threshold && Math.Abs(screen.Y-start.Y)<threshold) return true;
            if (!actor.Space.BeginDrag(actor,start.X,now)) return false;
            motion.Grab(start,atPress!.Value,scale,pose);
        }
        motion.Move(screen);
        return true;
    }

    public void End(Walker actor,WalkMotion motion)
    {
        if (!Pressed) return;
        atPress=null;
        if (!actor.Space.IsHeld(actor)) return;
        motion.Release();
        actor.Space.SetMove(false,0);
    }
}
