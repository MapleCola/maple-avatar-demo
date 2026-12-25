using System;
using System.Windows;

namespace Avatar;

// Fit an individual body independently of its neighbours' loading progress.
internal readonly record struct WalkTrack(double Left, double Top, double Distance,
    double Width, double Height, double Scale, double AnchorY, double BaseScale = 0)
{
    // Changing the displayed size must not change the user's selected travel speed.
    public double TravelScale => BaseScale > 0 ? BaseScale : Scale;
    public const int Smallest = 50, Largest = 150, SizeStep = 5;
    public static bool ValidSize(int percent) => percent is >= Smallest and <= Largest && percent % SizeStep == 0;
    private static double Natural(double dpi) => dpi >= 2 ? 1.5 : 2;

    // Keep the original entry points for the original lanes. A larger or
    // sparse roster starts in lane order, independent of callback order.
    public double Start(Walker actor,Corridor route)
    {
        var space=actor.Space;
        int count=space.Registered;
        if(count<=1 || count==2 && space.At(0)!=null && space.At(1)!=null)
            return route.Clamp(Left+Width/2+(actor.Lane==0 ? Distance : 0));

        double lo=route.Clamp(route.Left), hi=route.Clamp(route.Right);
        double diameter=2*route.Radius;
        double margin=Math.Clamp(((hi-lo)/(count-1)-diameter)*.5,0,12*route.Dpi);
        double Spot(int rank)=>lo+margin+(hi-lo-2*margin)*rank/(count-1);
        int rank=0, used=0;
        double preferred=lo;
        bool aligned=true;
        Span<(double X,double Radius)> present=stackalloc (double,double)[MeetingSpace.MaxPets];
        for(int i=MeetingSpace.MaxPets-1;i>=0;i--)
        {
            var peer=space.At(i);
            if(peer==null)continue;
            double spot=Spot(rank++);
            if(peer==actor){preferred=spot;continue;}
            if(!peer.Ready || peer.Route.Platform!=route.Platform || space.IsHeld(peer)) continue;
            if(peer.Route.Radius!=route.Radius || Math.Abs(peer.X-spot)>.01)aligned=false;
            int j=used++;
            while(j>0 && present[j-1].X>peer.X){present[j]=present[j-1];j--;}
            present[j]=(peer.X,peer.Route.Radius);
        }
        if(aligned || hi<=lo)return preferred;

        // During staggered loads, don't split the last two free places
        // into two unusable half-places by standing in the middle.
        double best=lo, widest=0, start=route.Left;
        for(int i=0;i<=used;i++)
        {
            double end=i==used ? route.Right : Math.Min(route.Right,present[i].X-present[i].Radius);
            if(end-start>=diameter && end-start>widest)
            {
                widest=end-start;
                double slots=Math.Min(MeetingSpace.MaxPets-count+1,Math.Floor(widest/diameter));
                double pitch=widest/slots;
                double slot=Math.Clamp(Math.Floor((preferred-start)/pitch),0,slots-1);
                best=start+pitch*(slot+.5);
            }
            if(i==used)break;
            var p=present[i];
            start=Math.Max(start,p.X+p.Radius);
        }
        if(widest>0)return route.Clamp(best);

        // No full body fits. Maximise centre separation, leaving every
        // existing walker in place and keeping the requested sprite size.
        double gap=present[0].X-lo;
        for(int i=1;i<used;i++)
        {
            double half=(present[i].X-present[i-1].X)*.5;
            if(half<=gap)continue;
            gap=half;
            best=present[i-1].X+half;
        }
        return route.Clamp(hi-present[used-1].X>gap ? hi : best);
    }

    public static WalkTrack Fit(Rect area, Rect bounds, double dpi, int lane, bool solo = false, int size = 100,
        double? visualBase = null, bool supported = false)
    {
        double inset = Math.Min(16, area.Width * .04);
        double gap = Math.Min(12, area.Width * .03);
        double span = solo ? area.Width - 2 * inset : (area.Width - 2 * inset - gap) / 2;
        double end = solo || lane == 0 ? area.Right - inset : area.Left + inset + span;
        double radius = Math.Max(1, Math.Max(150 - bounds.Left, bounds.Right - 150));
        double above = Math.Max(0, 200 - bounds.Top);
        double below = Math.Max(0, bounds.Bottom - 200);
        // A window edge already passed the body and stride clearances in
        // Place. Reserving another 22% would shrink the same pet on landing.
        double available = supported ? span : span * .78;
        double limit = Math.Max(.01, Math.Min((available - 10) / (2 * radius),
            (area.Height - 26) / Math.Max(1, above + below)));
        double baseScale = Math.Min(Natural(dpi), limit);
        double scale = Math.Min((visualBase ?? Natural(dpi)) * size / 100d, limit);
        double width = 2 * Math.Ceiling(radius * scale) + 8;
        double anchor = Math.Ceiling(above * scale) + 4;
        double height = anchor + Math.Ceiling(below * scale) + 4;
        double room = Math.Max(0, span - width);
        double distance = Math.Min((lane == 0 ? 264 : 232) * scale, room);
        double start = end - width - distance - Math.Min(36, (room - distance) / 2);
        return new(start, Math.Round(area.Bottom - 8 - height), distance, width, height, scale, anchor, baseScale);
    }

    // Work and Frame are in physical monitor coordinates. Fit in local DIPs,
    // then return physical values; never scale the global monitor origin.
    public static WalkTrack Place(DesktopArea desktop, Rect bounds, int lane, out bool ledge, bool solo = false, int size = 100, bool manual = false)
    {
        Rect work = desktop.Work, frame = desktop.Frame;
        double dpi = desktop.Dpi;
        double left = Math.Max(work.Left, frame.Left), right = Math.Min(work.Right, frame.Right);
        // The reference size is two logical units per source pixel on a
        // 1080-point display. Use the same envelope for selecting a ledge,
        // walking, dragging and reattaching. The travel clock remains unchanged.
        double visualBase=desktop.Monitor.Width>0 && desktop.Monitor.Height>0
            ? 2*desktop.DisplayScale:Natural(dpi);
        double natural = visualBase * size / 100d;
        double radius = Math.Max(150 - bounds.Left, bounds.Right - 150);
        double above = Math.Max(0, 200 - bounds.Top);
        ledge = desktop.Target != 0 && frame.Height > 0 &&
            right - left >= dpi * Math.Max(280, 2 * radius * natural + 112) &&
            frame.Top - work.Top >= dpi * (above * natural + 10) && frame.Top < work.Bottom;
        // Placement need not reserve a long approach. Keep the same body, size and
        // foot anchor as the drag. Only accept room for the body and a short stride.
        if (!ledge && manual && desktop.Target!=0 && frame.Height>0 && frame.Top<work.Bottom)
        {
            var body=Place(desktop.Floor,bounds,lane,out _,solo,size);
            if (right-left >= body.Width + 6*dpi + 32*body.TravelScale &&
                frame.Top-work.Top >= body.AnchorY+6*dpi)
            {
                ledge=true;
                return body with { Left=left, Top=frame.Top-body.AnchorY, Distance=right-left-body.Width };
            }
        }
        if (!ledge) { left = work.Left; right = work.Right; }
        double floor = ledge ? frame.Top : work.Bottom;
        var span = new Rect(0, 0, (right - left) / dpi, work.Height / dpi);
        var fit = Fit(span, bounds, dpi, lane, solo || ledge, size,visualBase,ledge);
        if (ledge && !solo)
        {
            // Keep independent full-size bodies on narrow edges. Initial positions may
            // still split into two lanes if both lanes fit at exactly the same scale.
            var pair = Fit(span,bounds,dpi,lane,false,size,visualBase);
            if (pair.Scale == fit.Scale)
                fit = fit with { Left=pair.Left, Distance=pair.Distance };
        }
        double anchor = Math.Ceiling(fit.AnchorY * dpi);
        return new(left + fit.Left * dpi, floor - anchor, fit.Distance * dpi, Math.Ceiling(fit.Width * dpi),
            Math.Ceiling(fit.Height * dpi), fit.Scale * dpi, anchor, fit.TravelScale * dpi);
    }

    public static Pose At(int lane, double elapsed) =>
        Pose.At(lane == 0 ? elapsed : 3.75 + elapsed * .89);
}
