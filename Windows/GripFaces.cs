using System;

namespace Avatar;

// Exactly one choice per successful grab. Only the current request owns its result.
internal sealed class GripFaces(Random? random = null)
{
    private readonly Random rng = random ?? Random.Shared;
    public Slot[] Slots { get; } =
    [
        new(Motion.All[6], 0, "E01.0"), new(Motion.All[6], 0, "E02.0"),
        new(Motion.All[6], 0, "E03.0"), new(Motion.All[6], 0, "E04.0"),
        new(Motion.All[6], 0, "E19.0")
    ];
    private int last = -1;
    private long retryAt;
    private bool missed;
    public void Backoff(Problem error)
    {
        missed = true;
        retryAt = Environment.TickCount64 + (error == Problem.Limit ? 60000 : 5000);
    }
    public int Version { get; private set; }
    public Slot? Selected { get; private set; }
    public Slot? Next => !missed && Selected is { Pending:true } && Environment.TickCount64 >= retryAt ? Selected : null;

    public void Begin(bool automatic=false,bool playing=false)
    {
        End();
        if(automatic)
        {
            // A normal lift needs only the airborne pose. No unexplained
            // pain, anger or tears, and no load just because a grab began.
            if(!playing || rng.NextDouble()<.40)return;
            int friendly=rng.NextDouble()<(last==1?.48:.74) ? 1 : 0;
            if(friendly==last && rng.NextDouble()<.72)return;
            missed=false;
            last=friendly;
            Selected=Slots[friendly];
            return;
        }
        int n = rng.Next(last < 0 ? Slots.Length : Slots.Length - 1);
        if (n >= last && last >= 0) n++;
        missed = false;
        last = n;
        Selected = Slots[n];
    }
    public void End()
    {
        Version++;
        Selected?.Frame?.ReleaseImage();
        Selected = null;
    }
    public void Complete(Slot slot, int version, Frame? frame, Problem error = Problem.Invalid)
    {
        if (version != Version || slot != Selected) return;
        if (frame?.Walkable == true) slot.Frame = frame;
        else if (error is Problem.Limit or Problem.Connection)
            Backoff(error);
        else slot.Error = "표정 이미지 없음";
    }
    public void Clear()
    {
        End();
        last=-1;
        foreach (var slot in Slots) slot.Frame = null;
    }
}
