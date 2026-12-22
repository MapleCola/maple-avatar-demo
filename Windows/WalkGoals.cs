using System;

namespace Avatar;

// Goals are local fractions of the usable foot span. A moved window carries the goals
// along with the walker. Only the last four completed segments are remembered.
internal sealed class WalkGoals(Random random)
{
    private readonly (double Start, double Stop)[] history = new (double, double)[4];
    private int count, write;
    private double start, goal;
    private bool active, depart;
    private double? oldX;
    private nint? platform;
    public double? Approach { get; private set; }

    public void Reset(double? from = null)
    {
        count = write = 0;
        platform = null;
        oldX = from;
        active = depart = false;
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

    private double Pick(double origin, bool right, double? old, Temper trait, double exploration)
    {
        // Use varied lengths. Reward continuing through a stop when there is room.
        // Sample distance once per destination. History biases the next choice
        // without dictating the parity of short and long journeys.
        double roll=random.NextDouble()+.24*(exploration-.5);
        double wanted=roll<.42 ? .105+.20*random.NextDouble() :
            roll<.61 ? .30+.19*random.NextDouble() : .50+.40*random.NextDouble();
        if(count>0)
        {
            // Keep short and long walks in the mix even for a quiet pet.
            wanted=Math.Clamp(wanted+(trait==Temper.Lively?.055:trait==Temper.Calm?-.045:0),.1,.9);
        }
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
                // Repeated visits to the same strip matter even when approached
                // in the opposite direction after a short interruption.
                if ((int)(end*8)==(int)(previous.Stop*8)) score-=.38/(1+j);
                score -= (Math.Max(0, .1 - gap) * 18 + .54 * overlap / length) / (1 + j);
            }
            if (score > best) { best = score; result = end; }
        }
        return result;
    }

    public double Destination(Ground ground, double x, bool right, Temper trait, double exploration=.5)
    {
        if (Approach is double aim) return ground.Clamp(aim);
        if (platform != null && platform != ground.Id) Reset();
        platform = ground.Id;
        double span = ground.Right - ground.Left;
        if (span < 1) return ground.Clamp(x);
        if (!active)
        {
            start = (x - ground.Left) / span;
            // After a greeting, leave room, then return to independent goals.
            if (depart)
            {
                double room = right ? 1 - start : start;
                double distance = Math.Min(room, Math.Max(Math.Min(.2, 88 * ground.Dpi / span),
                    room * (.35 + random.NextDouble() * .65)));
                goal = start + (right ? distance : -distance);
            }
            else
                goal = Pick(start, right, oldX.HasValue ? (oldX.Value - ground.Left) / span : null,
                    trait,exploration);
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
