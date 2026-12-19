using System;
using System.Windows;

namespace Avatar;

// Synthetic fixtures only. No desktop reader or icon lookup is connected to these actions.
internal sealed class VirtualAction(Segment segment, Ground floor, double scale = 1)
{
    public static bool CanStart(Rect? trustedBounds) => trustedBounds is { } b &&
        b.Width > 0 && b.Height > 0 && double.IsFinite(b.Left) && double.IsFinite(b.Top) &&
        double.IsFinite(b.Right) && double.IsFinite(b.Bottom);

    private double ms;
    private Transit? interrupted;
    private TransitPoint? standing;
    public TransitPoint Step(double seconds, bool targetValid = true, bool seatImage = true, bool input = false)
    {
        if (standing.HasValue) return standing.Value;
        if (interrupted != null)
            return interrupted.Update(floor, floor, scale, seconds, true, false, double.NegativeInfinity);
        ms = Math.Min(segment.Ms, ms + MotionV4.Delta(seconds) * 1000);
        var p = segment.At(ms);
        double y = p.Y + (seatImage ? p.OffsetY * scale : 0);
        if (segment.State is "prone" or "poke" && (!targetValid || input)
            || segment.State == "sit" && input && targetValid)
        {
            standing = new TransitPoint(floor with { Y = p.Y }, p.X, p.Y, TravelMode.Walking, 0);
            return standing.Value;
        }
        if (targetValid) return new(default, p.X, y, segment.State == "jump" ? TravelMode.Jump :
            TravelMode.Riding, ms);
        interrupted = new();
        AirPath? trajectory = segment.State == "jump"
            ? AirPath.Jump(segment.Left, segment.Top, segment.EndX, segment.EndY, segment.Height, segment.Ms).After(ms)
            : null;
        return interrupted.LoseSupport(p.X, y, floor, scale, trajectory);
    }
}
