using System;

namespace Avatar;

// Calibrated demo reference, in unscaled source units. No HWND, DPI or network dependency.
internal static class MotionV4
{
    public const int Cycle = 48, Step = Cycle / 4, ClimbStep = 16, StandMs = 300, Seat = 11;
    public const double ReferenceUnitsPerSecond = 125;
    private const double DesktopRatio = .6;
    public const double UnitsPerSecond = ReferenceUnitsPerSecond * DesktopRatio;
    // This is the app default, independent of character stats and jump frequency.
    internal const int DefaultJumpPowerPercent = 123;
    // Apply the same projection as walking, keeping time independent of DPI.
    private const double GroundImpulse = 555d * DefaultJumpPowerPercent / 100;
    private const double GroundGravity = 2000;
    internal const double JumpSeconds = 2 * GroundImpulse / GroundGravity;
    internal const double JumpHeight = DesktopRatio * GroundImpulse * GroundImpulse / (2 * GroundGravity);
    internal static double FlightSeconds(double height,double scale) =>
        Math.Sqrt(8 * height / (GroundGravity * DesktopRatio * scale));
    public static bool ValidSpeed(int value) => value is >= 75 and <= 125 && value % 5 == 0;
    public static double Rate(int percent) => UnitsPerSecond * percent / 100d;
    public static int Foot(double distance) => (int)Math.Floor((Math.Abs(distance) + 1e-9) / Step) % 4;
    public static int Stand(double ms) => ((int)(ms / StandMs) % 4) switch { 3 => 1, var i => i };
    public static int Pixel(double value) => (int)Math.Floor(value + .50000001);
    public static double Ease(double u) => u * u * (3 - 2 * u);
    public static double Drop(double from, double to, double u) => from + (to - from) * u * u;
    public static double Arc(double from, double to, double height, double u) =>
        from + (to - from) * u - 4 * height * u * (1 - u);
    public static double Delta(double seconds) => seconds is >= 0 and <= .25 ? seconds : 0;
}

internal readonly record struct Segment(string State, int Ms, double Left, double Top,
    double EndX, double EndY, double Height = 0, int PokeFrame = 0)
{
    public double Duration(int speed) => State == "walk" ? Ms * 100d / speed : Ms;

    public Position At(double relativeMs, int poseSet = 1, int speed = 100)
    {
        double u = Math.Clamp(relativeMs / Duration(speed), 0, 1);
        double p = State == "carry" ? MotionV4.Ease(u) : u;
        double x = Left + (EndX - Left) * p;
        double y = State switch
        {
            "fall" => MotionV4.Drop(Top, EndY, u),
            "jump" => MotionV4.Arc(Top, EndY, Height, u),
            _ => Top + (EndY - Top) * p
        };
        int pose = State switch
        {
            "stand" or "carry" => poseSet == 1 ? 0 : 1,
            "walk" => poseSet == 1 ? 2 : 3,
            "prone" => 4, "jump" or "fall" => 6, "sit" => 7,
            "ladder" => 8, "rope" => 9, "poke" => 12,
            _ => throw new ArgumentOutOfRangeException(nameof(State))
        };
        int frame = State switch
        {
            "walk" => MotionV4.Foot((EndX - Left) * u),
            "ladder" or "rope" => (int)Math.Floor(Math.Abs(EndY - Top) * u / MotionV4.ClimbStep) % 2,
            "stand" or "carry" => MotionV4.Stand(relativeMs),
            "poke" => PokeFrame,
            _ => 0
        };
        return new(State, x, y, pose, frame, State is not ("ladder" or "rope"), pose == 7 ? MotionV4.Seat : 0);
    }
}

internal readonly record struct Position(string State, double X, double Y, int Pose, int Frame, bool Mirror, int OffsetY);

internal sealed class SceneSequence(Segment[] steps)
{
    public Position Sample(double ms, int poseSet, int speed, out int index)
    {
        double start = 0;
        for (int i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            double end = start + step.Duration(speed);
            if (ms < end || i == steps.Length - 1)
            {
                index = i;
                return step.At(Math.Clamp(ms - start, 0, end - start), poseSet, speed);
            }
            start = end;
        }
        throw new InvalidOperationException();
    }
}

// Desktop cadence and translation are independent. Count only the time actually
// spent walking. Neither a transported sprite nor the unused part of a tick at an edge advances a pose.
internal sealed class Stride
{
    // Legacy profile bounds. Presets are now defined by MotionTempo.
    public const int Slowest = 4, Fastest = 20, DefaultFps = MotionTempo.Default;
    public static bool ValidFps(int value) => value is >= Slowest and <= Fastest;
    private int percent = 100;
    private double phase;
    public int Percent
    {
        get => percent;
        set => percent = MotionV4.ValidSpeed(value) ? value : throw new ArgumentOutOfRangeException(nameof(value));
    }
    public double Distance { get; private set; }
    public int Index => (int)Math.Floor(phase + 1e-9) % 4;
    public void Reset() => phase = Distance = 0;

    public double Walk(double x, double goal, double scale, double seconds, double fps=DefaultFps)
    {
        double dt = MotionV4.Delta(seconds);
        if (dt == 0 || scale <= 0 || goal == x) return x;
        double available = Math.Abs(goal - x);
        double rate = MotionV4.Rate(percent) * scale;
        double step = Math.Min(available, rate * dt);
        phase = (phase + fps * (step / rate)) % 4;
        Distance += step / scale;
        return step == available ? goal : x + Math.CopySign(step, goal - x);
    }
}

// Physical or logical distance, milliseconds. The positive Y direction is down.
internal readonly record struct AirPath(double X, double Y, double Vx, double Vy, double Gravity)
{
    public static AirPath Jump(double x, double y, double endX, double endY, double height, double duration)
        => new(x, y, (endX - x) / duration, (endY - y - 4 * height) / duration, 8 * height / (duration * duration));

    public AirPath After(double ms) =>
        new(X + Vx * ms, Y + Vy * ms + .5 * Gravity * ms * ms, Vx, Vy + Gravity * ms, Gravity);

    public double TimeTo(double floor)
    {
        if (Gravity <= 0) return double.PositiveInfinity;
        double discriminant = Vy * Vy + 2 * Gravity * (floor - Y);
        if (discriminant < 0) return double.PositiveInfinity;
        return Math.Max(0, (Math.Sqrt(discriminant) - Vy) / Gravity);
    }
}
