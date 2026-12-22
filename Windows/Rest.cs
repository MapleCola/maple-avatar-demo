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
// from the exact saved location. Each pet has independent deadlines.
internal sealed class WalkCycle(int lane,Random? source=null)
{
    private readonly Random rng=source ?? Random.Shared;
    private double elapsed, restingFor, wake, until, blinkAt, idlePhase,blinkSpeed=10;
    private int phase, last, stretches;
    private void Next()
    {
        // Pick a new posture only on expiry. Bound the wait for a smile and
        // vary the spacing of blinks independently from the seating interval.
        if(phase==0) phase=last==2 || stretches>=2 || (stretches>0 && rng.NextDouble()<.46) ? 1:2;
        else if(phase==1)
            phase=stretches>=2 || rng.NextDouble()<.45 ? 2:0;
        else phase=restingFor<=5.9 || rng.NextDouble()<.48 ? 1:0;
        last=phase==0?last:phase;
        if(phase==1)stretches++;
        if(phase==2)stretches=0;
        until=restingFor+(phase==1?6.6+7.4*rng.NextDouble():phase==2?1.35+1.9*rng.NextDouble():1.1+3.2*rng.NextDouble());
        blinkAt=restingFor+1.6+3.3*rng.NextDouble();
    }
    public bool Resting { get; private set; }
    public WalkStep Advance(double delta, bool idle, RestFrames? frames,double scale=1)
    {
        if (idle != Resting)
        {
            Resting = idle;
            restingFor = idlePhase = 0;
            if(idle)
            {
                // Short smile or quiet observation before settling down. An
                // unprepared smile is simply a quiet stance.
                phase=rng.NextDouble()<.34 ? 2:0;
                last=2;stretches=0;
                until=.65+2.57*rng.NextDouble()+lane*rng.NextDouble()*2.45;
                blinkAt=double.PositiveInfinity;
            }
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
        idlePhase=(idlePhase+delta*scale)%1.2;
        if(restingFor>=until) {
            Next();
            // Only ten screen updates a second in background rest.
            blinkSpeed=Math.Min(10,MotionTempo.BlinkRate(scale));
            if(phase==2)until=restingFor+(until-restingFor)/Math.Clamp(scale,.72,1.6);
        }
        var still = pose with { Index = MotionV4.Stand(idlePhase * 1000) };
        if (frames == null) return new(still, null);
        if (phase==1 && frames.Sitting is { } seat)
        {
            double blink = (restingFor-blinkAt)*blinkSpeed;
            if(blink>=3){blinkSpeed=Math.Min(10,MotionTempo.BlinkRate(scale));blinkAt=restingFor+2.4+4.4*rng.NextDouble();}
            if (blink>=0 && blink < 3 && frames.Expressions[0].Frame != null &&
                frames.Expressions[1].Frame != null && frames.Expressions[2].Frame != null)
                return new(still, frames.Expressions[(int)blink].Frame, true);
            return new(still, seat, true);
        }
        if (phase==2 && frames.Expressions[3].Frame is { Walkable: true } smile)
            return new(still, smile);
        return new(still, null);
    }
}
