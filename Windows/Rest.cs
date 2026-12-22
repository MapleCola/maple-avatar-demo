using System;

namespace Avatar;

internal interface IRestSurface
{
    void Bind(RestFrames frames, Action<bool> onRest);
}

// E00 on A07.0 is shared with the viewer. Only four extra expression slots.
internal sealed class RestFrames(Library library)
{
    public ClimbFrames Rails { get; } = new(library);
    public Slot[] MotionFrames(int id)=>library.Groups[id];
    public Slot Seat => library.Groups[7][0];
    // Preserve duplicates for the 113-slot viewer. Do not call a standing
    // fallback a seated pose or apply the overhang to it.
    public Frame? Sitting
    {
        get
        {
            if(Seat.Frame is not {Walkable:true} frame)return null;
            foreach(var s in library.Groups[0])if(s.Frame==frame)return null;
            foreach(var s in library.Groups[2])if(s.Frame==frame)return null;
            return frame;
        }
    }
    public Slot[] Expressions { get; } =
    [
        new(Motion.All[7], 0, "E06.0"),
        new(Motion.All[7], 0, "E06.1"),
        new(Motion.All[7], 0, "E06.2"),
        new(Motion.All[0], 0, "E02.0")
    ];
    public bool Active { get; private set; }
    public bool Blocked { get; private set; }
    public void SetActive(bool active)
    {
        Active = active;
        if (active) return;
        Seat.Frame?.ReleaseImage();
        foreach (var slot in Expressions) slot.Frame?.ReleaseImage();
    }

    public Slot? Next()
    {
        if (!Active || Blocked) return null;
        if (Seat.Pending) return Seat;
        if (Sitting!=null)
            for (int i = 0; i < 3; i++)
            {
                if (Expressions[i].Error != null) break;
                if (Expressions[i].Pending) return Expressions[i];
            }
        return Expressions[3].Pending ? Expressions[3] : null;
    }

    public void Store(Slot slot, Frame frame)
    {
        if (slot == Seat) library.Store(slot, frame);
        else if (frame.Walkable && frame.Fingerprint != (slot == Expressions[3] ?
            library.Groups[0][0].Frame : Seat.Frame)?.Fingerprint) slot.Frame = frame;
        else slot.Error = "표정 이미지 오류";
    }

    public void Fail(Slot slot, LoadError error)
    {
        if (error.Kind is Problem.Limit or Problem.Connection) Blocked = true;
        if (slot == Seat)
        {
            if (!Blocked) library.Fail(slot, error.Message);
        }
        else slot.Error = error.Message;
    }

    public void Clear()
    {
        SetActive(false);
        foreach (var slot in Expressions) slot.Frame = null;
    }
}

internal readonly record struct WalkStep(Pose Pose, Frame? Extra, bool Seated = false, bool Waking = false);

// The walk clock is suspended during absence. The first step after input starts
// from the exact saved location. One pet settles sooner, the other smiles first.
internal sealed class WalkCycle(int lane)
{
    private double elapsed, restingFor, wake;
    public bool Resting { get; private set; }
    public WalkStep Advance(double delta, bool idle, RestFrames? frames)
    {
        if (idle != Resting)
        {
            Resting = idle;
            restingFor = 0;
            wake = idle ? 0 : .36;
        }
        if (!idle && wake <= 0) elapsed += delta;
        var pose = WalkTrack.At(lane, elapsed);
        if (!idle && wake <= 0) return new(pose, null);
        if (!idle)
        {
            wake -= delta;
            return new(pose with { Index = 0 }, null, Waking: true);
        }
        restingFor += delta;
        double t = (restingFor + (lane == 0 ? 0 : 13.2)) % (lane == 0 ? 18.6 : 20.1);
        var still = pose with { Index = MotionV4.Stand(restingFor * 1000) };
        if (frames == null) return new(still, null);
        if (t is >= .48 and < 12.5 && frames.Sitting is { } seat)
        {
            double blink = (t + (lane == 0 ? 1.1 : .5)) % 4.6;
            if (blink < .30 && frames.Expressions[0].Frame != null &&
                frames.Expressions[1].Frame != null && frames.Expressions[2].Frame != null)
                return new(still, frames.Expressions[(int)(blink * 10)].Frame, true);
            return new(still, seat, true);
        }
        if (t is >= 13 and < 15.4 && frames.Expressions[3].Frame is { Walkable: true } smile)
            return new(still, smile);
        return new(still, null);
    }
}
