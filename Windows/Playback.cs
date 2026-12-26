using System;
using System.Linq;

namespace Avatar;

internal sealed record Motion(int Id, string Name, string Official, int Count)
{
    public bool IsSelectable => Id != 10;
    public string Code => $"A{Id:00}";
    public string Action(int frame) => $"{Code}.{frame}";
    public double Interval => Count == 1 ? 2.65 : Id < 4 || Id >= 34 ? 0.23 : 0.21;
    public int Repeats => Count == 1 ? 1 : Math.Max(3, (int)Math.Ceiling(2.65 / (Interval * Count)));
    public double Duration => Interval * Count * Repeats;
    public static readonly Motion[] All =
    [
        new(0, "서기 1", "stand1", 3),
        new(1, "서기 2", "stand2", 3),
        new(2, "걷기 1", "walk1", 4),
        new(3, "걷기 2", "walk2", 4),
        new(4, "엎드리기", "prone", 1),
        new(5, "날기", "fly", 2),
        new(6, "점프", "jump", 1),
        new(7, "앉기", "sit", 1),
        new(8, "사다리 오르기", "ladder", 2),
        new(9, "밧줄 오르기", "rope", 2),
        new(10, "회복", "heal", 3),
        new(11, "경계 자세", "alert", 3),
        new(12, "엎드려 찌르기", "proneStab", 2),
        new(13, "한손 휘두르기 1", "swingO1", 3),
        new(14, "한손 휘두르기 2", "swingO2", 3),
        new(15, "한손 휘두르기 3", "swingO3", 3),
        new(16, "한손 휘두르기 F", "swingOF", 4),
        new(17, "장병기 휘두르기 1", "swingP1", 3),
        new(18, "장병기 휘두르기 2", "swingP2", 3),
        new(19, "장병기 휘두르기 F", "swingPF", 4),
        new(20, "두손 휘두르기 1", "swingT1", 3),
        new(21, "두손 휘두르기 2", "swingT2", 3),
        new(22, "두손 휘두르기 3", "swingT3", 3),
        new(23, "두손 휘두르기 F", "swingTF", 4),
        new(24, "한손 찌르기 1", "stabO1", 2),
        new(25, "한손 찌르기 2", "stabO2", 2),
        new(26, "한손 찌르기 F", "stabOF", 3),
        new(27, "두손 찌르기 1", "stabT1", 3),
        new(28, "두손 찌르기 2", "stabT2", 3),
        new(29, "두손 찌르기 F", "stabTF", 4),
        new(30, "사격 1", "shoot1", 3),
        new(31, "사격 2", "shoot2", 5),
        new(32, "사격 F", "shootF", 3),
        new(33, "쓰러지기", "dead", 1),
        new(34, "유령 걷기", "ghostwalk", 4),
        new(35, "유령 서기", "ghoststand", 3),
        new(36, "유령 점프", "ghostjump", 1),
        new(37, "유령 엎드려 찌르기", "ghostproneStab", 2),
        new(38, "유령 사다리", "ghostladder", 2),
        new(39, "유령 밧줄", "ghostrope", 2),
        new(40, "유령 날기", "ghostfly", 2),
        new(41, "유령 앉기", "ghostsit", 1),
    ];
    public static readonly int Total = All.Sum(m => m.Count);
}

internal sealed class Player
{
    public int Current { get; private set; } = 4;
    public Motion Motion => Motion.All[Current];
    public bool Playing { get; set; } = true;
    private int start;
    private double elapsed;
    public int Showing => (start + (int)(elapsed / Motion.Interval)) % Motion.Count;

    public void Select(int id)
    {
        int requested = (id % Motion.All.Length + Motion.All.Length) % Motion.All.Length;
        // Keep the original library numbers. A10 is a skill cast, not a
        // standalone reaction. Step over it in either gallery direction.
        Current = Motion.All[requested].IsSelectable ? requested : (Current == 11 ? 9 : 11);
        start = 0;
        elapsed = 0;
    }

    public void Freeze(int index)
    {
        if (index < 0 || index >= Motion.Count) return;
        start = index;
        elapsed = 0;
        Playing = false;
    }

    public void Advance(double seconds,double scale=1)
    {
        if (!Playing) return;
        // Keep manual scrubbing exact. Walking previews follow the same
        // four-frame cadence as the pet instead of the gallery's old interval.
        elapsed += seconds*scale*(Current is 2 or 3 ? Motion.Interval*MotionTempo.Default : 1);
        if (elapsed >= Motion.Duration) Select(Current + 1);
    }
}

internal readonly record struct Pose(int Index, bool Right, double Progress)
{
    // Keep the stride and the turn on one time base, regardless of monitor refresh.
    public static Pose At(double seconds)
    {
        const double rest = 1.2, travel = 6.6, half = rest + travel;
        var t = Math.Max(0, seconds) % (half * 2);
        var right = t >= half;
        var phase = right ? t - half : t;
        if (phase < rest)
        {
            int i = (int)(phase / 0.3);
            return new(i == 3 ? 1 : i, phase < 0.6 && seconds >= half ? !right : right, right ? 0 : 1);
        }
        var distance = (phase - rest) / travel;
        return new(3 + (int)((phase - rest) / 0.15) % 4, right, right ? distance : 1 - distance);
    }
}
