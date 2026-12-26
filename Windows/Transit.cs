using System;

namespace Avatar;

internal enum TravelMode { Walking, Riding, Prepare, Jump, Falling, Land, Held, Skip, Climb }
internal readonly record struct Ground(nint Id, double Left, double Right, double Y, double Dpi)
{
    public double Clamp(double x) => Left <= Right ? Math.Clamp(x, Left, Right) : (Left + Right) * .5;
    public bool Supports(double x) => Left <= x && x <= Right;
    public static Ground Of(Corridor r) => new(r.Platform.Window, r.Left + r.Radius,
        r.Right - r.Radius, r.Platform.Floor, r.Dpi);
}

internal readonly record struct TransitPoint(Ground Ground, double X, double Y, TravelMode Mode, double Ms)
{
    public bool Flying => Mode is TravelMode.Falling or TravelMode.Jump or TravelMode.Skip;
    public bool Hold => Mode != TravelMode.Walking;
}

internal readonly record struct JumpArc(double Height, double Duration)
{
    public static JumpArc? Plan(double x, double y, double landing, double top, double scale,
        double minFootY, double highLimit)
    {
        if (scale <= 0) return null;
        if (Transit.Reachable(x, y, landing, top, scale, minFootY))
            return new(MotionV4.JumpHeight * scale, MotionV4.JumpSeconds * 1000);
        double rise = y - top;
        if (rise <= 100 * scale || rise > highLimit || Math.Abs(landing - x) > 260 * scale) return null;
        double clear = Math.Min(44 * scale, top - minFootY - 1);
        if (clear < 12 * scale) return null;
        // Reach the apex above the ledge, then land on the descending branch. Keep
        // gravity identical to an ordinary floor jump, even if the target vanishes.
        double sum = Math.Sqrt(rise + clear) + Math.Sqrt(clear);
        double height = sum * sum / 4;
        return new(height, 1000 * MotionV4.FlightSeconds(height,scale));
    }
}

// Keeps absolute contact coordinates. Neither the resize transform nor flight advances a foot.
internal sealed class Transit
{
    private Ground current, requested, goal;
    private double x, y, fromX, fromY, toX, age, duration, height;
    private bool valid, stay, recorded;
    private double drawnX, drawnY;
    private AirPath flight;
    public AirPath Ballistic => flight.After(age);
    public bool LandingWithin(double dt) => mode is TravelMode.Jump or TravelMode.Falling &&
        age + MotionV4.Delta(dt)*1000 >= duration;
    public double LandingX => mode == TravelMode.Falling ? flight.After(duration).X : toX;

    // A changed occlusion boundary is not a translation of the underlying window.
    public void Reframe(Ground part, double contact, bool moved)
    {
        if (mode is TravelMode.Jump or TravelMode.Prepare or TravelMode.Falling)
        {
            if (goal.Id == part.Id) requested = goal = part;
            return;
        }
        if (current.Id != part.Id) return;
        current = requested = goal = part;
        x = contact;
        y = part.Y;
        if (!moved) return;
        recorded = false;
        if (mode != TravelMode.Riding) age = 0;
        mode = TravelMode.Riding;
        duration = age + 185;
    }

    public void Skip(WalkPolicy.Skip skip)
    {
        fromX = x;
        fromY = y;
        goal = current;
        toX = skip.Land;
        height = skip.Height;
        duration = skip.Seconds * 1000;
        age = 0;
        recorded = false;
        flight = AirPath.Jump(x,y,toX,y,height,duration);
        mode = TravelMode.Skip;
    }
    public double JumpDx => toX - fromX;
    private TravelMode mode;
    public nint LaunchWindow => mode is TravelMode.Jump or TravelMode.Prepare ? current.Id : 0;
    public TransitPoint Point => new(mode is TravelMode.Falling or TravelMode.Jump ? goal : current, x, y, mode, age);

    public void Reset(Ground ground, double actual)
    {
        valid = true;
        stay = recorded = false;
        requested = current = goal = ground;
        x = ground.Clamp(actual);
        y = ground.Y;
        age = 0;
        mode = TravelMode.Walking;
    }

    public void Record(double actual)
    {
        if (mode is TravelMode.Walking or TravelMode.Riding) x = actual;
    }

    public void RecordDrawing(double center, double baseline)
    {
        if (mode is TravelMode.Jump or TravelMode.Falling or TravelMode.Skip) return;
        recorded = true;
        drawnX = center;
        drawnY = baseline;
    }

    public void ForgetDrawing() => recorded = false;

    private void TouchDown(Ground target, double hold)
    {
        recorded = false;
        current = goal = target;
        x = target.Clamp(x);
        y = target.Y;
        age = 0;
        duration = hold;
        mode = TravelMode.Land;
    }

    private void Fall(Ground available, Ground floor, double scale)
    {
        stay = false;
        if (mode is TravelMode.Jump or TravelMode.Falling or TravelMode.Skip)
        {
            // Continue the parabola at the current position AND velocity.
            flight = flight.After(age);
            x = flight.X;
            y = flight.Y;
            goal = floor;
            duration = flight.TimeTo(floor.Y);
            double hit = flight.TimeTo(available.Y);
            if (hit > 0 && hit < duration && available.Supports(flight.After(hit).X))
            {
                duration = hit;
                goal = available;
            }
            if (duration <= 0 || !double.IsFinite(duration) || !floor.Supports(x))
            {
                TouchDown(floor, 190);
                return;
            }
        }
        else
        {
            if (recorded) { x = drawnX; y = drawnY; }
            goal = available.Supports(x) && available.Y > y && available.Y < floor.Y ? available : floor;
            if (goal.Y <= y || !floor.Supports(x)) { TouchDown(floor, 190); return; }
            duration = Math.Clamp(480 * Math.Sqrt((goal.Y - y) / (184 * scale)), 160, 920);
            flight = new(x, y, 0, 0, 2 * (goal.Y - y) / (duration * duration));
        }
        recorded = false;
        age = 0;
        mode = TravelMode.Falling;
    }

    // Dropping starts at the grabbed body's current contact, independent of its old support.
    public void ReleaseAt(Ground destination, Ground floor, double center, double baseline, double scale, bool near)
    {
        Reset(destination, center);
        if (near) TouchDown(destination, 170);
        else
        {
            y = baseline;
            Fall(destination, floor, scale);
        }
    }

    // Virtual supports (ladder, rope, etc.) feed the same loss and landing calculation
    // as the overlay. Airborne interruptions carry their instantaneous velocity.
    public TransitPoint LoseSupport(double center, double baseline, Ground floor, double scale, AirPath? velocity = null)
    {
        Reset(floor, center);
        x = center;
        y = baseline;
        if (velocity is { } initial)
        {
            mode = TravelMode.Jump;
            flight = initial;
        }
        Fall(floor, floor, scale);
        return Point;
    }

    public static bool Reachable(double x, double y, double landing, double top, double scale, double minFootY) =>
        Math.Abs(landing - x) <= 260 * scale && Math.Abs(top - y) <= 100 * scale &&
        Math.Min(y, top) - MotionV4.JumpHeight * scale >= minFootY;

    // previousAvailable is positive evidence that a former ledge still exists.
    public TransitPoint Update(Ground next, Ground floor, double scale, double seconds, bool previousAvailable,
        bool interrupt, double minFootY, double? plannedX = null, double highLimit = 0)
    {
        if (!valid) throw new InvalidOperationException("Transit requires an initial foot position");
        double ms = 1000 * MotionV4.Delta(seconds);
        bool changed = requested != next;
        requested = next;
        if (changed || !previousAvailable) stay = false;
        if (mode is TravelMode.Jump or TravelMode.Skip)
        {
            // A departure window is irrelevant after take-off.
            if (changed || interrupt)
            {
                Fall(next, floor, scale);
                return Point;
            }
        }
        else if (mode == TravelMode.Prepare)
        {
            if (changed || interrupt || !previousAvailable)
            {
                if (previousAvailable && current.Supports(x))
                {
                    stay = true;
                    TouchDown(current, 170);
                }
                else Fall(next, floor, scale);
                return Point;
            }
        }
        else if (mode == TravelMode.Falling)
        {
            if (goal.Id != 0 && goal != next || goal.Id == 0 && goal != floor ||
                changed && next.Id != 0 && next.Y > y && next.Y < goal.Y)
            {
                Fall(next, floor, scale);
                return Point;
            }
        }
        else if (current.Id == next.Id)
        {
            if (current != next)
            {
                // Keep a point in the old window's local space, including changes in monitor DPI.
                x = next.Clamp(next.Left + (x - current.Left) * next.Dpi / current.Dpi);
                y = next.Y;
                current = next;
                if (mode != TravelMode.Riding) age = 0;
                mode = TravelMode.Riding;
                duration = age + 185;
                return Point;
            }
        }
        else if (!stay && (current.Id != 0 || changed || current != floor))
        {
            double landing = next.Clamp(plannedX ?? x);
            if (next.Id != 0 && previousAvailable && !interrupt && floor.Supports(x) &&
                JumpArc.Plan(x, y, landing, next.Y, scale, minFootY, highLimit) is { } arc)
            {
                mode = TravelMode.Prepare;
                fromX = x;
                fromY = y;
                toX = landing;
                goal = next;
                height = arc.Height;
                duration = arc.Duration;
                flight = AirPath.Jump(x, y, toX, goal.Y, height, duration);
                age = 0;
                return Point;
            }
            if (current.Id != 0 || current != floor) Fall(next, floor, scale);
            return Point;
        }

        age += ms;
        if (mode == TravelMode.Prepare && age >= 165)
        {
            age -= 165;
            mode = TravelMode.Jump;
        }
        if (mode is TravelMode.Jump or TravelMode.Skip)
        {
            double u = Math.Min(1, age / duration);
            x = fromX + (toX - fromX) * u;
            y = MotionV4.Arc(fromY, goal.Y, height, u);
            if (u >= 1) TouchDown(goal, mode == TravelMode.Skip ? 0 : 170);
        }
        else if (mode == TravelMode.Falling)
        {
            var at = flight.After(Math.Min(duration, age));
            x = floor.Clamp(at.X);
            y = at.Y;
            if (age >= duration) TouchDown(goal, 190);
        }
        else if (mode is TravelMode.Land or TravelMode.Riding && age >= duration)
        {
            mode = TravelMode.Walking;
            age = 0;
        }
        return Point;
    }
}
