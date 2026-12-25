using System;
using System.Windows;

namespace Avatar;

// All geometry is physical pixels. The walking corridor never depends on the temporary pose.
internal readonly record struct SpriteLayout(Rect Box, Rect Ink, Frame Image, double ContactY,
    bool Seated, bool OverBottom)
{
    // A clipped host may no longer be symmetric around the original sprite pivot.
    public double Center { get; init; } = Box.Left + Box.Width / 2;
    public bool Decorated => Image!=null && Image!=Image.Body;

    // A bubble above or beside a chair never participates in hit testing.
    public bool OverDecoration(Point pointer) =>
        Decorated && !Ink.Contains(pointer) && Box.Contains(pointer);

    // This affects only painting. A hidden body continues its walk.
    public Occlusion PaintMask(Occlusion mask,bool covered) =>
        covered && Decorated ? mask with { Full=true } : mask;

    public Point Origin(Rect host, double scale, double device) =>
        new((Center - host.Left - 150 * scale) / device, (ContactY - host.Top - 200 * scale) / device);

    internal static Rect Pixels(Int32Rect bounds,double center,double contact,double scale,bool right)
    {
        double dx=right ? 150-bounds.X-bounds.Width : bounds.X-150;
        return new(center+dx*scale,contact+(bounds.Y-200)*scale,bounds.Width*scale,bounds.Height*scale);
    }

    // On a large display one source dot spans several screen pixels. Use
    // the same target for both postures, adding one dot at a time until
    // their projected diameters match. Never stretch a face or move a pet.
    private static double RoomDiameter(double unit,bool sample)
    {
        const double seated=IndoorPortrait.SeatScale, prone=IndoorPortrait.ProneScale;
        const double step=(seated+prone)/2;
        double size=39.5;
        if(!sample)
            while(size+step<=44.5 &&
                  Math.Abs(Math.Round(size/seated)*seated-Math.Round(size/prone)*prone)*unit>2)
                size+=step;
        return size;
    }

    // Every seat has a free side towards its nearest wall. Reserve the
    // other side for its neighbour even if that neighbour has not arrived.
    internal static BubbleSite? Beside(Rect room,int seat,Frame body,double center,
        double contact,double scale,bool right)
    {
        if(room.IsEmpty || (uint)seat>=HomeRoom.Seats || !(scale>0))return null;
        double unit=HomeRoom.Unit(room);
        var anchor=HomeRoom.Seat(room,seat);
        if(Math.Abs(center-anchor.X)>Math.Max(unit,1))return null;
        int side=((seat&1)==0 ? -1:1)*(right ? -1:1);
        var b=body.Bounds;
        // The outer post is 12 room units inside the canvas. Preserve
        // at least three extra units, including at the corner seats.
        double inset=15*unit;
        var bay=new Rect(room.Left+inset,anchor.Y-(HomeRoom.Above-2)*unit,
            room.Width-2*inset,(HomeRoom.Above-2)*unit);
        int d=(int)Math.Round(RoomDiameter(unit,body.IsSample)*unit/scale);
        if(d is <16 or >300)return null;
        int gap=Math.Max(1,(int)Math.Floor(1.5*unit/scale));
        int left=side<0 ? b.X-gap-d:b.X+b.Width+gap;
        if(left<0 || left+d>300)return null;
        int top=(int)Math.Ceiling(200+(bay.Top-contact)/scale);
        int bottom=(int)Math.Floor(200+(bay.Bottom-contact)/scale);
        int min=Math.Max(b.Y,Math.Max(0,top)+d/2);
        int max=Math.Min(b.Y+b.Height-1,Math.Min(300,bottom)-d+d/2);
        if(max<min)return null;
        int y=Math.Clamp(b.Y+Math.Max(d/2,2*b.Height/5),min,max);
        var site=new BubbleSite(left+d/2,y,side,d);
        return bay.Contains(Pixels(site.Bounds,center,contact,scale,right)) ? site:null;
    }

    public static SpriteLayout Plan(DesktopArea area, WalkResult result, Frame ordinary, Frame? extra,
        bool useBottomReserve = true,Walker? actor=null,double now=0,ScreenBlock block=default,
        Rect? foreground=null)
    {
        var path = result.Path;
        double scale = path.Scale;
        double width = path.Width, anchor = path.AnchorY, below = path.Height - anchor;
        double left = MotionV4.Pixel(result.Action.Center - width / 2);
        double center = left + width / 2;
        double top = MotionV4.Pixel(result.RenderY(area.Work.Top, false));
        double contact = top + anchor;
        bool seated = result.Sitting && extra?.Body.Walkable == true;
        bool bottom = result.Foot.Ground.Id == 0 && Math.Abs(result.Foot.Y - area.Work.Bottom) < .5;
        // An accessory below the foot anchor is also present in ordinary walk frames.
        // Retain that envelope, bounded by the monitor. Only sitting may claim extra room.
        // Keep the ordinary silhouette while taking off and landing next to a Dock.
        double reserve = bottom || result.Foot.Flying || result.Foot.Mode == TravelMode.Climb
            ? area.BottomSpace : 0;
        double allowedBelow = seated && useBottomReserve ? reserve : Math.Min(reserve, below);
        if (extra != null)
        {
            var b = extra.Body.Bounds;
            double radius = Math.Ceiling(Math.Max(150 - b.X, b.X + b.Width - 150) * scale);
            double above = Math.Ceiling((200 - b.Y) * scale);
            double under = Math.Ceiling((b.Y + b.Height - 200) * scale);
            if (seated && (!bottom || useBottomReserve))
            {
                double room = Math.Floor(area.Work.Bottom + allowedBelow - contact - Math.Max(0, under));
                double shift = Math.Min(MotionV4.Pixel(result.Offset), Math.Max(0, room));
                contact += shift;
            }
            if (seated || result.Action.Gesture ||
                result.Foot.Mode is TravelMode.Held or TravelMode.Climb || result.Foot.Flying)
            {
                // Grow around the original pivot. The walking path never changes with a pose.
                double pad = Math.Ceiling(Math.Max(0, radius - width / 2));
                left -= pad;
                width += 2 * pad;
                anchor = Math.Max(above, anchor);
                below = Math.Max(below, under);
                top = contact - anchor;
            }
            else if (radius > width / 2 || above > anchor || under > below) extra = null;
        }
        var chosen = extra ?? ordinary;
        var body=chosen.Body;
        bool right=result.Action.Pose.Right;
        var ink=Pixels(body.Bounds,center,contact,scale,right);
        var box = new Rect(left, top, width, anchor + below);
        var visible = new Rect(area.Work.Left, area.Work.Top, area.Work.Width, area.Work.Height + allowedBelow);
        if (result.Foot.Mode != TravelMode.Held)
        {
            // Clip the actual window and hit region together. A pose reaching past one
            // edge must neither spill onto the next display nor lose its visible face.
            if (!visible.Contains(box))
            {
                box = Rect.Intersect(box, visible);
                ink = Rect.Intersect(ink, box);
                if (ink.Width <= 0 || ink.Height <= 0)
                {
                    if (extra != null) return Plan(area, result, ordinary, null, useBottomReserve,actor,now,block,foreground);
                    // A disconnected display can leave the falling body above the next screen.
                    // Do not pass infinity from Rect.Empty on to the native hosts.
                    box = ink = new Rect(visible.Left, visible.Top, 0, 0);
                }
            }
        }
        var layout=new SpriteLayout(box, ink, body, contact, seated,
            seated && useBottomReserve && reserve > 0 && ink.Bottom > area.Work.Bottom) { Center = center };
        // Settle the pose before asking for any optional art. Never change
        // the pivot, seated offset, clipped body or climbing-guide geometry.
        if (ink.Width<=0 || ink.Height<=0) return layout;
        // The current motion can be remembered even when the feet are
        // moving between supports and no bubble may be displayed yet.
        if (actor!=null)
        {
            BubbleSite? seat=actor.InHome && actor.GroupSeated ?
                Beside(HomeRoom.Bounds(actor.Space.Plan,area),actor.IndoorSeat,body,center,contact,scale,right):null;
            chosen=actor.Thought.Show(actor,chosen,now,right,seat);
        }
        if (result.Foot.Mode!=TravelMode.Walking ||
            result.AirFrame || result.Climbing!=null || result.OnPopup) return layout;
        if (chosen==body || chosen.Body!=body) return layout;
        var bubble=Pixels(chosen.BubbleBounds,center,contact,scale,right);
        // A walker beside the game or below a video can be completely
        // visible even though the bubble would intrude into that window.
        if (!visible.Contains(bubble) || block.BlocksTravel(bubble) ||
            foreground is {} front && Rect.Intersect(front,bubble) is {Width:>0,Height:>0} ||
            actor?.Space.Plan.Target is {Target:not 0} target &&
            Rect.Intersect(target.Frame,bubble) is {Width:>0,Height:>0})return layout;
        // Round outwards in physical coordinates. Rounding the anchor or
        // re-centring an asymmetric bubble would move the feet on a flip.
        double x=Math.Floor(bubble.Left), y=Math.Floor(bubble.Top);
        box.Union(new Rect(x,y,Math.Ceiling(bubble.Right)-x,Math.Ceiling(bubble.Bottom)-y));
        return layout with {Box=Rect.Intersect(box,visible),Image=chosen};
    }
}

internal readonly record struct Occlusion(bool Full, Rect Cut)
{
    public bool BodyHit => Full || !Cut.IsEmpty;
    public static Occlusion For(ScreenBlock block, Rect ink)
    {
        if (ink.Width <= 0 || ink.Height <= 0) return new(true,Rect.Empty);
        if (!block.Present) return new(false,Rect.Empty);
        // Unknown popup geometry is deliberately fail-closed until the next sample.
        if (block.Bounds is not { } box) return new(true,Rect.Empty);
        var cut = Rect.Intersect(box, ink);
        if (cut.Width <= 0 || cut.Height <= 0) cut = Rect.Empty;
        return new(box.Contains(ink), cut);
    }
}

// Raise our own nonactivating, click-through HWND at most once per continuous idle period.
// Do not chase the shell's Z order after it reclaims the foreground.
internal sealed class SeatOrder
{
    private bool used;
    public bool Enter(bool idle, bool overlaps, bool blocked, bool moving)
    {
        if (!idle) used = false;
        if (!idle || used || !overlaps || blocked || moving) return false;
        used = true;
        return true;
    }
}
