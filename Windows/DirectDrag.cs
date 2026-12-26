using System;
using System.Windows;

namespace Avatar;

// Screen pixels at press time are stable even while the walking HWND translates.
// A true button-up below threshold is a tap. Capture loss and teardown only cancel.
internal sealed class DirectDrag(Scene? desktop=null,Func<Point,bool>? tapClear=null)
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

#if WINDOWS || PARTNER_TESTS
    // A captured tap may end one pixel off a boot. Only when the body
    // intersects a cover do we need proof that *some* body ink is exposed.
    // A slit showing only transparent pixels or a decoration is not enough.
    internal static bool VisibleBody(SpriteLayout drawing,double scale,bool mirror,
        System.Collections.Generic.IReadOnlyList<Rect> cuts)
    {
        var ink=drawing.Ink;
        if (ink.IsEmpty || ink.Width<=0 || ink.Height<=0 || !(scale>0)) return false;
        System.Collections.Generic.List<Rect>? visible=null;
        foreach (var cut in cuts)
        {
            if (!GameMask.Overlaps(ink,cut)) continue;
            visible??=[ink];
            GameMask.Subtract(visible,0,cut);
            if (visible.Count==0) return false;
        }
        if (visible==null) return true;
        var pool=System.Buffers.ArrayPool<byte>.Shared;
        var bytes=pool.Rent(300*300*4);
        try
        {
            drawing.Image.Body.Image.CopyPixels(bytes,1200,0);
            foreach (var r in visible)
            {
                int x0=Math.Max(0,(int)Math.Floor(150+(r.Left-drawing.Center)/scale));
                int x1=Math.Min(300,(int)Math.Ceiling(150+(r.Right-drawing.Center)/scale));
                int y0=Math.Max(0,(int)Math.Floor(200+(r.Top-drawing.ContactY)/scale));
                int y1=Math.Min(300,(int)Math.Ceiling(200+(r.Bottom-drawing.ContactY)/scale));
                for(int y=y0;y<y1;y++)
                for(int x=x0;x<x1;x++)
                    if(bytes[4*(300*y+(mirror ? 299-x:x))+3]!=0) return true;
            }
            return false;
        }
        finally {pool.Return(bytes,true);}
    }
#endif

    public bool Press(Walker actor,Point screen,SpriteLayout drawing,double zoom,Pose current,
        double device,double now,int[] pixel)
    {
        if (Pressed || !CanPress(actor) || !Hits(drawing,screen,zoom,current.Right,pixel)) return false;
        actor.EndManual();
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
        if (!actor.InTransit && !ignoreTap)
        {
            // A pointer hop lifts the drawing while the route stays grounded.
            // Hold the actual painted pose until a drag or release takes over.
            double rise=actor.Route.Platform.Floor-drawing.ContactY;
            actor.Press(now,actor.PointerState==Walker.PointerPhase.Air && rise>0
                ? new Performance(drawing.Center,rise,current,drawing.Image.Body,Gesture:true) : null);
        }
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

    public void Finish(Walker actor,WalkMotion motion,Scene scene,Point screen,double now,bool allowTap=true)
    {
        // Check the final displacement even when no intervening move was delivered.
        bool valid=Track(actor,motion,screen,now);
        // Only a pending tap needs a fresh cover test. A drag, including
        // one that crossed the threshold on this last point, must land.
        bool tap=valid && !actor.Space.IsHeld(actor) && !ignoreTap && allowTap &&
            tapClear?.Invoke(screen)!=false;
        if (valid && actor.Space.IsHeld(actor))
        {
            // Commit before either walker can take its next step. End alone is cancellation.
            var ground=motion.Drop(scene,actor,now);
            // Moving sideways off an edge can also land on the floor.
            // Count only an intentional downward drag, for every support.
            if (screen.Y-start.Y>=threshold &&
                dragWindow is { } window && window!=0 && ground.Id!=window &&
                (ground.Id==0 || ground.Y>atPress!.Value.ContactY))
                actor.Space.PulledDown(window,now,scene,ownerAtGrip);
        }
        End(actor,motion);
        if (tap) actor.Tap(screen.X,now);
    }

    public void End(Walker actor,WalkMotion motion)
    {
        if (atPress is not {} drawing) return;
        atPress=null;
        actor.PointerDown=false;
        if (actor.ReleasePress()) motion.LandPointerHop(actor,drawing.ContactY);
        if (!actor.Space.IsHeld(actor)) return;
        actor.FinishingDrop=true;
        motion.Release();
        actor.Space.SetMove(false,0);
    }
}
