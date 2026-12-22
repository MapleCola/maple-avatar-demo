using System;

namespace Avatar;

// Best landing per HWND. After two distinct visits, mix local travel and discovery.
// Feed in Z order, fragments of one HWND contiguous. Constant space per decision.
internal struct RoutePicker
{
    private Ascent? best, sample, missed;
    private int count;
    private nint group;
    public void Consider(Ascent a, nint last, nint older, bool offered, Random rng, nint[] recent)
    {
        if (best is not { } b || a.Step.Score < b.Step.Score) best = a;
        nint id = a.Area.Target;
        if (offered || older == 0 || id == last) return;
        if (recent[0] != 0 && Array.IndexOf(recent,id) < 0 &&
            (missed is not { } m || a.Step.Score < m.Step.Score)) missed = a;
        if (id != group)
        {
            group = id;
            if (++count == 1 || rng.Next(count) == 0) sample = a;
        }
        else if (sample is { } p && p.Area.Target == id && a.Step.Score < p.Step.Score)
            sample = a;
    }
    public readonly Ascent? Choose(Random rng,double exploration=.5) =>
        missed ?? (count >= 2 && rng.NextDouble() < .16+.35*exploration ? sample : best);
    public static void Record(nint[] recent,nint id)
    {
        Array.Copy(recent,1,recent,0,recent.Length-1);
        recent[^1]=id;
    }
}
