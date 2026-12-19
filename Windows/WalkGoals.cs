using System;

namespace Avatar;

// Goals are local fractions of the usable foot span. A moved window carries the goals
// along with the walker. Only the last four completed segments are remembered.
internal sealed class WalkGoals(Random random)
{
    private readonly (double Start, double Stop)[] history = new (double, double)[4];
    private int count, write;
    private double start, goal;
    private bool active, depart, paired;
    private double? oldX;
    private nint? platform;
    public double? Approach { get; private set; }

    public void Reset(double? from = null)
    {
        count = write = 0;
        platform = null;
        oldX = from;
        active = depart = paired = false;
        Approach = null;
    }

    public void Aim(double? x)
    {
        if (Approach == x) return;
        active = depart = false;
        Approach = x;
    }

    public void Separate()
    {
        Approach = null;
        active = false;
        depart = true;
    }

    private double Pick(double origin, bool right, double? old)
    {
        // Use varied lengths. Reward continuing through a stop when there is room.
        bool far = count > 0 && (write % 2 == 1);
        double wanted = (far ? .48 : .14) + random.NextDouble() * (far ? .41 : .19);
        double best = double.NegativeInfinity, result = origin;
        for (int i = 0; i < 28; i++)
        {
            double end = (i + random.NextDouble()) / 28;
            double length = Math.Abs(end - origin);
            if (length < .09) continue;
            double score = -Math.Abs(wanted - length) * 2.8;
            if ((end > origin) != right) score -= .68;
            if (old is double before)
            {
                if ((end - origin) * (before - origin) > 0) score -= 1.8;
                if (Math.Abs(end - before) < .12) score -= 3;
            }
            for (int j = 0; j < count; j++)
            {
                var previous = history[(write + 3 - j) % 4];
                double overlap = Math.Max(0, Math.Min(Math.Max(end,origin), Math.Max(previous.Stop,previous.Start))
                    - Math.Max(Math.Min(end,origin), Math.Min(previous.Stop,previous.Start)));
                double gap = Math.Min(Math.Abs(end - previous.Stop), Math.Abs(end - previous.Start));
                score -= (Math.Max(0, .1 - gap) * 18 + .54 * overlap / length) / (1 + j);
            }
            if (score > best) { best = score; result = end; }
        }
        return result;
    }

    public double Destination(Ground ground, double x, bool right, bool together)
    {
        if (Approach is double aim) return ground.Clamp(aim);
        if (platform != null && platform != ground.Id) Reset();
        platform = ground.Id;
        double span = ground.Right - ground.Left;
        if (span < 1) return ground.Clamp(x);
        if (together != paired)
        {
            paired = together;
            active = false;
        }
        if (!active)
        {
            start = (x - ground.Left) / span;
            // After greeting, leave space on the outside before a subsequent approach.
            if (depart)
            {
                double room = right ? 1 - start : start;
                double distance = Math.Min(room, Math.Max(Math.Min(.2, 88 * ground.Dpi / span),
                    room * (.35 + random.NextDouble() * .65)));
                goal = start + (right ? distance : -distance);
            }
            else if (together && oldX == null && write == 0)
                goal = start < .5 ? .82 + random.NextDouble() * .15 : .03 + random.NextDouble() * .15;
            else
                goal = Pick(start, right, oldX.HasValue ? (oldX.Value - ground.Left) / span : null);
            oldX = null;
            active = true;
            depart = false;
        }
        return ground.Clamp(ground.Left + goal * span);
    }

    public void Arrive()
    {
        if (!active) return;
        history[write] = (start, goal);
        write = (write + 1) % history.Length;
        count = Math.Min(count + 1, history.Length);
        active = false;
    }
}
