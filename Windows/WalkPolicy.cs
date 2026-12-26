using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

// Ground intervals already describe valid FOOT CENTRES. Keep HWND identity intact.
internal static class WalkPolicy
{
    public static List<Ground> Open(Ground edge, double radius, double body, double scale,
        IReadOnlyList<Rect> nearer)
    {
        var parts = new List<Ground>();
        double min = 32 * scale;
        if (!(scale > 0 && edge.Right - edge.Left >= min)) return parts;
        parts.Add(edge);
        for (int n = 0; n < nearer.Count && parts.Count > 0; n++)
        {
            var r = nearer[n];
            if (r.Width <= 0 || r.Height <= 0 || r.Bottom <= edge.Y - body || r.Top >= edge.Y + 1) continue;
            double a = r.Left - radius - 1, b = r.Right + radius + 1;
            for (int i = parts.Count - 1; i >= 0; i--)
            {
                var p = parts[i];
                if (a >= p.Right || b <= p.Left) continue;
                parts.RemoveAt(i);
                if (p.Right - b >= min) parts.Insert(i, p with { Left = b });
                if (a - p.Left >= min) parts.Insert(i, p with { Right = a });
            }
        }
        return parts;
    }

    // A previous successful landing costs more than the low/high preference.
    // All distances use physical coordinates before division by TravelScale.
    public static double Cost(double x, bool right, double launch, double land,
        Ground to, double scale, bool high, nint last, nint older)
    {
        double ahead = (land - x) * (right ? 1 : -1);
        double approach = Math.Abs(launch - x) / scale;
        return (to.Id == last ? 480 : to.Id == older ? 225 : 0)
            + (high ? 90 : 0) + (ahead < -12 * scale ? 27 : 0)
            + ((launch-x)*(land-launch) < 0 && approach > 8 ? 18 : 0)
            + Math.Min(52, approach * .19)
            + Math.Max(0, 84 - (to.Right - to.Left) / scale) * .30;
    }

    internal readonly record struct Step(double Launch, double Land, double Limit, double Score);

    public static Step? Approach(double x, bool right, Ground from, Ground to, double scale,
        double minFoot, double workHeight, bool allowHigh, nint last, nint older, bool offered,
        Walker? actor=null,double radius=0)
    {
        double rise = from.Y - to.Y;
        if (scale <= 0 || rise <= 15 * scale || to.Right - to.Left < 32 * scale || from.Id == to.Id) return null;
        bool high = rise > 100 * scale;
        if (high && !allowHigh) return null;
        double limit = high ? Math.Min(520 * scale, .72 * workHeight) : 0;
        double inset = Math.Min(24 * scale, (to.Right - to.Left) * .22);
        Step? best = null;
        for (int i = 0; i < 3; i++)
        {
            double dir = i == 0 ? (right ? 1 : -1) : i == 1 ? 1 : -1;
            double land = i == 0 ? Math.Clamp(x + dir * 52 * scale, to.Left + inset, to.Right - inset)
                : i == 1 ? to.Left + inset : to.Right - inset;
            double launch = from.Clamp(Math.Clamp(x, land - 120 * scale, land + 120 * scale));
            if (Math.Abs(launch-land) < 12 * scale && !offered)
                launch = from.Clamp(land - dir * 50 * scale);
            if (Math.Abs(launch-land) < 12 * scale && !offered) continue;
            if (JumpArc.Plan(launch,from.Y,land,to.Y,scale,minFoot,limit) == null) continue;
            // In a group the cheapest landing may be occupied. Consider the
            // remaining legal take-offs before rejecting an entire wide ledge.
            if (actor!=null && (Passage.StopAtPeer(actor,launch)!=launch ||
                !Passage.CanUse(actor,to,land,radius))) continue;
            double cost = Cost(x,right,launch,land,to,scale,high,last,older)
                + Math.Abs(Math.Abs(land-launch) / scale - 52) * .06;
            if (best == null || cost < best.Value.Score) best = new Step(launch,land,limit,cost);
        }
        return best;
    }

    // A running jump keeps the incoming stride. Only count time spent walking.
    // Energy: lively +1, neutral 0, calm -1. Draw a single random sample at each reset.
    public static double Delay(int energy, double roll) =>
        11 - 3 * Math.Clamp(energy,-1,1) + 6 * Math.Clamp(roll,0,1);

    internal readonly record struct Skip(double Land, double Height, double Seconds);
    public static Skip? TrySkip(Ground floor, double x, bool right, double scale,
        double speed, double minFoot, int energy, double remaining, bool free)
    {
        if (!free || floor.Id != 0 || remaining > 0 || scale <= 0 || speed <= 0 || !floor.Supports(x)) return null;
        // Tempo changes when to jump. Running jumps use a constant impulse.
        double height = MotionV4.JumpHeight * scale;
        double seconds = MotionV4.JumpSeconds;
        double dx = speed * seconds;
        double dir = right ? 1 : -1;
        if (dx < 8 * scale || dx > 130 * scale || floor.Y - height < minFoot ||
            !floor.Supports(x + dir * (dx + 12 * scale))) return null;
        return new Skip(x + dir * dx,height,seconds);
    }
}
