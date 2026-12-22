using System;
using System.Windows;

namespace Avatar;

// Lanes never depend on the other pet's current width or loading progress.
internal readonly record struct WalkTrack(double Left, double Top, double Distance,
    double Width, double Height, double Scale, double AnchorY, double BaseScale = 0)
{
    // Changing the displayed size must not change the user's selected travel speed.
    public double TravelScale => BaseScale > 0 ? BaseScale : Scale;
    public const int Smallest = 50, Largest = 150, SizeStep = 5;
    public static bool ValidSize(int percent) => percent is >= Smallest and <= Largest && percent % SizeStep == 0;
    private static double Natural(double dpi) => dpi >= 2 ? 1.5 : 2;

    public static WalkTrack Fit(Rect area, Rect bounds, double dpi, int lane, bool solo = false, int size = 100)
    {
        double inset = Math.Min(16, area.Width * .04);
        double gap = Math.Min(12, area.Width * .03);
        double span = solo ? area.Width - 2 * inset : (area.Width - 2 * inset - gap) / 2;
        double end = solo || lane == 0 ? area.Right - inset : area.Left + inset + span;
        double radius = Math.Max(1, Math.Max(150 - bounds.Left, bounds.Right - 150));
        double above = Math.Max(0, 200 - bounds.Top);
        double below = Math.Max(0, bounds.Bottom - 200);
        double limit = Math.Max(.01, Math.Min((span * .78 - 10) / (2 * radius),
            (area.Height - 26) / Math.Max(1, above + below)));
        double baseScale = Math.Min(Natural(dpi), limit);
        double scale = Math.Min(Natural(dpi) * size / 100d, limit);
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
        double natural = Natural(dpi) * size / 100d;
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
        var fit = Fit(span, bounds, dpi, lane, solo || ledge, size);
        if (ledge && !solo)
        {
            // Keep independent full-size bodies on narrow edges. Initial positions may
            // still split into two lanes if both lanes fit at exactly the same scale.
            var pair = Fit(span,bounds,dpi,lane,false,size);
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
