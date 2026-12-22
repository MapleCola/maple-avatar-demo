using System;
using System.Windows;

namespace Avatar;

// All geometry is physical pixels. The walking corridor never depends on the temporary pose.
internal readonly record struct SpriteLayout(Rect Box, Rect Ink, Frame Image, double ContactY,
    bool Seated, bool OverBottom)
{
    public double Center => Box.Left + Box.Width / 2;

    public Point Origin(Rect host, double scale, double device) =>
        new((Center - host.Left - 150 * scale) / device, (ContactY - host.Top - 200 * scale) / device);

    public static SpriteLayout Plan(DesktopArea area, WalkResult result, Frame ordinary, Frame? extra)
    {
        var path = result.Path;
        double scale = path.Scale;
        double width = path.Width, anchor = path.AnchorY, below = path.Height - anchor;
        double left = MotionV4.Pixel(result.Action.Center - width / 2);
        double center = left + width / 2;
        double top = MotionV4.Pixel(result.RenderY(area.Work.Top, false));
        double contact = top + anchor;
        bool seated = result.Sitting && extra?.Walkable == true;
        bool bottom = result.Foot.Ground.Id == 0 && Math.Abs(result.Foot.Y - area.Work.Bottom) < .5;
        if (extra != null)
        {
            var b = extra.Bounds;
            double radius = Math.Ceiling(Math.Max(150 - b.X, b.X + b.Width - 150) * scale);
            double above = Math.Ceiling((200 - b.Y) * scale);
            double under = Math.Ceiling((b.Y + b.Height - 200) * scale);
            if (seated)
            {
                // A07 can extend past the A00/A02 envelope. Grow the overlay, not the stride.
                // Only the seated image may use the actual reserved space below the work area.
                double bottomLimit = area.Work.Bottom + (bottom ? area.BottomSpace : 0);
                double room = Math.Floor(bottomLimit - contact - Math.Max(0, under));
                double shift = Math.Min(MotionV4.Pixel(result.Offset), Math.Max(0, room));
                double pad = Math.Ceiling(Math.Max(0, radius - width / 2));
                if (room < 0 || contact + shift - above < area.Work.Top ||
                    center - radius < area.Work.Left || center + radius > area.Work.Right)
                {
                    extra = null;
                    seated = false;
                }
                else
                {
                    left -= pad;
                    width += 2 * pad;
                    contact += shift;
                    anchor = Math.Min(Math.Max(above, anchor), contact - area.Work.Top);
                    below = Math.Min(Math.Max(below, under), bottomLimit - contact);
                    top = contact - anchor;
                }
            }
            else if(result.Action.Gesture)
            {
                if(center-radius<area.Work.Left || center+radius>area.Work.Right ||
                    contact-above<area.Work.Top || contact+under>area.Work.Bottom) extra=null;
                else
                {
                    double pad=Math.Ceiling(Math.Max(0,radius-width*.5));
                    left-=pad;
                    width+=2*pad;
                    anchor=Math.Max(above,anchor);
                    below=Math.Max(below,under);
                    top=contact-anchor;
                }
            }
            else if (result.Foot.Mode is TravelMode.Held or TravelMode.Climb || result.Foot.Flying)
            {
                // Keep the grip contact fixed even if the jump image exceeds the walk envelope.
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
        var bounds = chosen.Bounds;
        double dx = result.Action.Pose.Right ? 150 - bounds.X - bounds.Width : bounds.X - 150;
        var ink = new Rect(center + dx * scale, contact + (bounds.Y - 200) * scale,
            bounds.Width * scale, bounds.Height * scale);
        return new(new Rect(left,top,width,anchor+below),ink,chosen,contact,seated,
            seated && bottom && area.BottomSpace > 0 && ink.Bottom > area.Work.Bottom);
    }
}

internal readonly record struct Occlusion(bool Full, Rect Cut, bool HideBadge)
{
    public bool BodyHit => Full || !Cut.IsEmpty;
    public static Occlusion For(ScreenBlock block, Rect ink, Rect badge)
    {
        if (!block.Present) return new(false,Rect.Empty,false);
        // Unknown popup geometry is deliberately fail-closed until the next sample.
        if (block.Bounds is not { } box) return new(true,Rect.Empty,true);
        var cut = Rect.Intersect(box, ink);
        if (cut.Width <= 0 || cut.Height <= 0) cut = Rect.Empty;
        var label = Rect.Intersect(box,badge);
        return new(box.Contains(ink), cut, label.Width > 0 && label.Height > 0);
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
