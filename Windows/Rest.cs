using System;

namespace Avatar;

internal interface IRestSurface
{
    void Bind(RestFrames frames, Action<bool> onRest);
}

// E00 on A07.0 is shared with the viewer. Other faces are compact and per pet.
internal sealed class RestFrames(Library library, TimeProvider? time = null, Action? loadFace = null)
{
    private readonly TimeProvider clock = time ?? TimeProvider.System;
    public ClimbFrames Rails { get; } = new(library);
    public Slot[] MotionFrames(int id)=>library.Groups[id];
    public Slot Seat => library.Groups[7][0];
    // Preserve duplicates for the 113-slot viewer. Do not call a standing
    // fallback a seated pose or apply the overhang to it.
    public Frame? Sitting
    {
        get
        {
            if(Seat.Frame is not {Walkable:true,Art:7,Expression:0} frame)return null;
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
    // A04.0 E00 is shared with the gallery and the ordinary nap. Only
    // request the one extra eyelid selected for this visit to the room.
    internal Slot Prone=>library.Groups[4][0];
    internal Slot[] ProneEyes { get; } =
    [
        new(Motion.All[4],0,"E06.0"),new(Motion.All[4],0,"E06.1")
    ];
    // These two images are optional. Keep them out of the blink
    // sequence, the standing reaction kit and the feed's request queue.
    internal SleepFaces SleepFaces { get; } = new();
    internal PartnerStories Stories { get; } = new(time ?? TimeProvider.System);
    internal Slot[] DreamIcons { get; set; } = [];
    internal Slot ProneSleepFace { get; } = new(Motion.All[4],0,"E08.1");
    internal Slot SeatedSleepFace { get; } = new(Motion.All[7],0,"E08.1");
    // Include both lids and every seated reaction before a glance or tap.
    // Loading an outfit is rare. A warm layout only compares slot references.
    private Slot[]? indoorSlots;
    private Frame?[]? indoorSources;
    private HomeRoom.Silhouette indoorBounds;
    internal HomeRoom.Silhouette IndoorBounds()
    {
        var slots=indoorSlots??=[Prone,Seat,..ProneEyes,ProneSleepFace,SeatedSleepFace,
            Expressions[0],Expressions[1],Expressions[2],..seated];
        var known=indoorSources??=new Frame?[slots.Length];
        bool changed=false;
        for(int i=0;i<slots.Length;i++)
        {
            var slot=slots[i];
            var frame=slot is {Error:null,Fallback:false} ? slot.Frame:null;
            if(frame==known[i])continue;
            known[i]=frame;
            changed=true;
        }
        if(changed)
        {
            indoorBounds=default;
            foreach(var source in known)
                if(source is {Walkable:true,Art:4 or 7})
                    indoorBounds=indoorBounds.Include(IndoorPortrait.Fit(source));
        }
        return indoorBounds;
    }
    private Slot? sleepFace;
    private bool holdProne;
    private Frame? Lying=>Prone is { Fallback:false,Error:null,Frame:{Walkable:true,Art:4,Expression:0} prone } ? prone:null;
    private Frame? SleepSeat=>Seat is {Fallback:false,Error:null} ? Sitting:null;
    private Slot? NeedProne
    {
        get
        {
            if(sleepFace is not {} eye || eye!=ProneEyes[0] && eye!=ProneEyes[1])return null;
            if(Prone.Pending)return Prone;
            return Lying!=null && eye.Pending ? eye:null;
        }
    }

    internal void BeginSleep(int lid,bool prone)
    {
        EndSleep();
        if(lid==2)
        {
            sleepFace=prone ? ProneSleepFace:SeatedSleepFace;
            return;
        }
        if(!prone || lid is not (0 or 1))return;
        sleepFace=ProneEyes[lid];
        if(NeedProne==null)return;
        Retry(onDemand:true,seatedRequest:true);
        if(!Blocked)loadFace?.Invoke();
    }
    internal void EndSleep()
    {
        holdProne=false;
        if(sleepFace==null)return;
        sleepFace.Frame?.ReleaseImage();
        if(sleepFace==ProneSleepFace)ProneEyes[1].Frame?.ReleaseImage();
        if(sleepFace==SeatedSleepFace)Expressions[1].Frame?.ReleaseImage();
        (sleepFace.Motion.Id==4 ? Prone:Seat).Frame?.ReleaseImage();
        sleepFace=null;
    }
    private static Frame? SleepImage(Slot slot,Frame neutral,int expression)=>
        slot is {Fallback:false,Error:null,Frame:{Walkable:true} image} && image.Body==image && image.Art==neutral.Art &&
        image.Expression==expression && image.Fingerprint!=neutral.Fingerprint ? image:null;

    internal Frame? Sleeping(int lid,bool peek)
    {
        // A glance changes the eyes only. If the local variant is missing,
        // keep that same posture with E06.1, never a half-open blink frame.
        if(lid==2)
        {
            if(sleepFace is not {} slot || slot!=ProneSleepFace && slot!=SeatedSleepFace)return null;
            bool prone=slot==ProneSleepFace;
            var neutral=prone ? Lying:SleepSeat;
            if(peek || neutral==null)return neutral;
            if(SleepImage(slot,neutral,8) is {} special)return special;
            return SleepImage(prone ? ProneEyes[1]:Expressions[1],neutral,6) ?? neutral;
        }
        if(lid is 0 or 1 && sleepFace is {} eye && eye==ProneEyes[lid])
        {
            // Waiting for a first prone image may use the seat. Losing it
            // later must wake the sleeper in place and end the dream.
            var awake=Lying;
            var face=awake==null ? null:SleepImage(eye,awake,6);
            // Fail can mark an already populated slot. Its old pixels are
            // invalid, but that is not a reason to sit up during a nap.
            if(face!=null || lid==1 && eye is {Error:not null,Frame:not null})holdProne=true;
            if(holdProne)return peek ? awake:face ?? awake;
        }
        var seat=lid==0 ? Sitting:SleepSeat;
        if(peek || seat==null)return seat;
        if(lid==0 && Expressions[0].Frame is {} halfway)return halfway;
        return SleepImage(Expressions[1],seat,6) ?? seat;
    }
    // The standing and seated versions of an emotion can contain different
    // pixels. The greeting kit shares only the standing smile with idle.
    private Slot[]? gestures;
    internal Slot[] Gestures => gestures ??= [
        Expressions[3], new(Motion.All[0],0,"E01.0"), new(Motion.All[6],0,"E09.0"),
        new(Motion.All[0],0,"E04.0"), new(Motion.All[0],0,"E05.0")
    ];
    // Optional standing reactions belong to the same short-lived library
    // as the ordinary expressions. They never become viewer or tap slots.
    private readonly Slot[] reactions = [
        new(Motion.All[0],0,"E03.0"), new(Motion.All[0],0,"E07.0"), new(Motion.All[0],0,"E08.0")
    ];
    internal Slot? NextReaction()
    {
        foreach(var slot in reactions)if(slot.Pending)return slot;
        return null;
    }
    internal Frame? ReactionFace(int expression)
    {
        foreach(var slot in reactions)
            if(slot.Frame is {Walkable:true,Art:0} image && image.Expression==expression)return image;
        return null;
    }
    private void StoreReaction(Slot slot,Frame frame)
    {
        if(!frame.Walkable || frame.Art>=0 && (frame.Art!=0 || frame.Expression!=slot.Emotion[2]-'0'))
        {
            slot.Error="표정 이미지 오류";
            return;
        }
        foreach(var group in library.Groups)
            foreach(var original in group)
                if(original.Frame?.Fingerprint==frame.Fingerprint){slot.Duplicate=original.Code;return;}
        foreach(var original in Gestures)
            if(original.Frame?.Fingerprint==frame.Fingerprint){slot.Duplicate=original.Emotion;return;}
        foreach(var original in reactions)
            if(original.Frame?.Fingerprint==frame.Fingerprint){slot.Duplicate=original.Emotion;return;}
        slot.Frame=frame;
    }

    // A07.0 faces are requested separately from the standing face kit.
    private readonly Slot[] seated = [
        new(Motion.All[7],0,"E02.0"), new(Motion.All[7],0,"E01.0"),
        new(Motion.All[7],0,"E04.0"), new(Motion.All[7],0,"E05.0")
    ];
    private Slot? restingFace;
    public Slot? SeatedSlot(Greeting kind) => kind switch {
        Greeting.Smile => seated[0], Greeting.Wink => seated[1],
        Greeting.Glare => seated[2], Greeting.Flustered => seated[3],
        _ => null
    };
    public Frame? SeatedFace(Greeting kind)
    {
        var seat=Sitting;
        var slot=seat==null ? null : SeatedSlot(kind);
        if (slot!=restingFace)
        {
            ReleaseSeatedFace();
            restingFace=slot;
            if (slot is {Frame:null,Duplicate:null})
            {
                Retry(onDemand:true,seatedRequest:true);
                if (!Blocked && slot.Pending) loadFace?.Invoke();
            }
        }
        return slot?.Frame ?? seat;
    }
    public void ReleaseSeatedFace()
    {
        restingFace?.Frame?.ReleaseImage();
        restingFace=null;
    }
    public bool Active { get; private set; }
    // One temporary failure per pet, shared by idle, prefetch and tap requests.
    // No polling timer. Retry on demand or at the next gesture after backoff.
    private Slot? blocked, replay;
    private DateTimeOffset retryAt;
    public bool Blocked => blocked != null;
    public bool RetryPending => !Blocked && replay is { Pending: true };
    public string? RetryMessage { get; private set; }
    public void Retry(bool onDemand = false, bool seatedRequest = false)
    {
        if (blocked == null || onDemand && clock.GetUtcNow() < retryAt) return;
        blocked.Error = null;
        // A released A07 expression must not be replayed by a later standing
        // tap. An active seat or tap retains its own requested slot in Next.
        replay = seatedRequest || Array.IndexOf(seated,blocked)>=0 || blocked.Motion.Id==4 ||
            blocked==SeatedSleepFace ? null : blocked;
        blocked = null;
        RetryMessage = null;
    }
    public void SetActive(bool active)
    {
        Active = active;
        if (active) return;
        EndSleep();
        ReleaseSeatedFace();
        Seat.Frame?.ReleaseImage();
        foreach (var slot in Expressions) slot.Frame?.ReleaseImage();
    }

    public Slot? Next()
    {
        if (Blocked) return null;
        // A manual retry can follow an already finished gesture.
        if (RetryPending) return replay;
        if (restingFace is { Pending:true } && Sitting!=null) return restingFace;
        if (!Active) return null;
        if (Seat.Pending) return Seat;
        if (NeedProne is {} nap)return nap;
        if (Sitting!=null)
            for (int i = 0; i < 3; i++)
            {
                if (Expressions[i].Error != null) break;
                if (Expressions[i].Pending) return Expressions[i];
            }
        return Expressions[3].Pending ? Expressions[3] : null;
    }

    // Reject a different pose returned for an A07 emotion, even when the
    // server decoded it into a second bitmap with identical pixels.
    private Slot? OtherPose(Frame frame,int pose)
    {
        foreach (var group in library.Groups)
            foreach (var slot in group)
                if (slot.Motion.Id!=pose && slot.Frame?.Fingerprint==frame.Fingerprint) return slot;
        foreach (var slot in Gestures)
            if (slot.Frame?.Fingerprint==frame.Fingerprint) return slot;
        foreach (var slot in pose==7 ? ProneEyes:Expressions)
            if (slot.Frame?.Fingerprint==frame.Fingerprint) return slot;
        if(pose==4)foreach (var slot in seated)
            if (slot.Frame?.Fingerprint==frame.Fingerprint) return slot;
        return null;
    }

    // The other pose may arrive later, for example when opening the gallery.
    // Check once when storing it, never by scanning the gallery on each tick.
    internal void CheckPose(Slot source)
    {
        if (source.Frame is not {} frame) return;
        foreach(var slot in reactions)Check(slot);
        if(source.Motion.Id!=4)foreach(var slot in ProneEyes)Check(slot);
        if(source.Motion.Id==7)return;
        foreach (var slot in seated) Check(slot);
        for (int i=0;i<3;i++) Check(Expressions[i]);
        void Check(Slot slot)
        {
            if (slot.Frame is not {} image || image.Fingerprint!=frame.Fingerprint) return;
            image.ReleaseImage();
            slot.Frame=null;
            slot.Duplicate=source.Code;
        }
    }

    public void Store(Slot slot, Frame frame)
    {
        if (!slot.Pending) return;
        if (Array.IndexOf(reactions,slot)>=0) StoreReaction(slot,frame);
        else if (slot==Seat || slot==Prone) library.Store(slot, frame);
        else if (slot.Motion.Id is 7 or 4)
        {
            int pose=slot.Motion.Id;
            if (!frame.Walkable || frame.Fingerprint==(pose==7 ? Seat:Prone).Frame?.Fingerprint)
                slot.Error="표정 이미지 오류";
            else if (OtherPose(frame,pose) is {} other) slot.Duplicate=other.Code;
            else if (frame.Art>=0 && (frame.Art!=pose || frame.Body!=frame ||
                frame.Expression!=(slot.Emotion[1]-'0')*10+slot.Emotion[2]-'0' || ReusesOtherEyelid()))
                slot.Error="표정 이미지 오류";
            else slot.Frame=frame;

            // Frame.Label records E06 but not its phase. A blink and closed
            // eyes can have identical pixels, yet must own separate frames.
            bool ReusesOtherEyelid()
            {
                var eyes=pose==4 ? ProneEyes:Expressions;
                if(slot==eyes[1])return ReferenceEquals(frame,eyes[0].Frame) ||
                    pose==7 && ReferenceEquals(frame,eyes[2].Frame);
                return (slot==eyes[0] || pose==7 && slot==eyes[2]) &&
                    ReferenceEquals(frame,eyes[1].Frame);
            }
        }
        else if (slot.Motion.Id == 0 && frame.Fingerprint == library.Groups[0][0].Frame?.Fingerprint)
            slot.Duplicate = library.Groups[0][0].Code;
        else if (frame.Walkable && frame.Art!=7 && frame.Fingerprint!=Seat.Frame?.Fingerprint)
        {
            slot.Frame = frame;
            CheckPose(slot);
        }
        else slot.Error = "표정 이미지 오류";
    }

    public void Fail(Slot slot, LoadError error)
    {
        if (error.Kind is Problem.Limit or Problem.Connection or Problem.Account)
        {
            blocked = slot;
            retryAt = clock.GetUtcNow().AddSeconds(error.Kind == Problem.Connection ? 5 : 60);
            RetryMessage = error.Kind == Problem.Limit ? "표정·자세 요청 한도에 도달했어요. 잠시 후 다시 시도해 주세요." :
                "표정·자세 그림을 받지 못했어요. 연결을 확인하고 다시 시도해 주세요.";
        }
        if (slot==Seat || slot==Prone)
        {
            if (!Blocked) library.Fail(slot, error.Message);
        }
        else slot.Error = error.Message;
    }

    // A historical look changes body and facial pictures only. A current
    // goal, its icon, and active equipment all retain independent lifetimes.
    internal void ClearOutfit()
    {
        SetActive(false);
        blocked = replay = null;
        RetryMessage = null;
        foreach(var slot in Expressions)slot.Reset();
        foreach(var slot in ProneEyes)slot.Reset();
        foreach(var slot in Gestures)slot.Reset();
        foreach(var slot in seated)slot.Reset();
        foreach(var slot in reactions)slot.Reset();
        ProneSleepFace.Reset();
        SeatedSleepFace.Reset();
        SleepFaces.Reset();
        indoorSources=null;
        indoorBounds=default;
    }

    public void Clear()
    {
        ClearOutfit();
        foreach(var icon in DreamIcons)icon.Frame=null;
        DreamIcons=[];
        Stories.Clear();
    }
}

internal readonly record struct WalkStep(Pose Pose, Frame? Extra, bool Seated = false, bool Waking = false);

// The walk clock is suspended during absence. The first step after input starts
// from the exact saved location. Each pet has independent deadlines.
internal sealed class WalkCycle(int lane,Random? source=null)
{
    private readonly Random rng=source ?? Random.Shared;
    private double elapsed, restingFor, wake, poseRemaining, blinkAt, idlePhase,blinkSpeed=10;
    private double dozeTime;
    private bool settled,smiling;
    private void EndSmile(RestFrames? frames)
    {
        if (!smiling) return;
        smiling=false;
        frames?.ReleaseSeatedFace();
    }
    private int phase, last, stretches;
    private void Next()
    {
        // Alternate watching, blinking and smiling without leaving the seat.
        if(phase==0) phase=last==2 || stretches>=2 || (stretches>0 && rng.NextDouble()<.46) ? 1:2;
        else if(phase==1)
            phase=stretches>=2 || rng.NextDouble()<.45 ? 2:0;
        else phase=restingFor<=5.9 || rng.NextDouble()<.48 ? 1:0;
        last=phase==0?last:phase;
        if(phase==1)stretches++;
        if(phase==2)stretches=0;
        poseRemaining=phase==1?6.6+7.4*rng.NextDouble():phase==2?1.35+1.9*rng.NextDouble():1.1+3.2*rng.NextDouble();
        blinkAt=restingFor+1.6+3.3*rng.NextDouble();
    }
    public bool Resting { get; private set; }
    public WalkStep Advance(double delta, bool idle, RestFrames? frames,double scale=1,Intensity lifestyle=Intensity.Auto,
        bool dozing=false,bool alreadySeated=false)
    {
        if (!idle || !dozing || lifestyle==Intensity.Off) dozeTime=0;
        if (!idle || dozing || lifestyle==Intensity.Off) EndSmile(frames);
        if (idle != Resting)
        {
            Resting = idle;
            restingFor = idlePhase = 0;
            if(idle)
            {
                // Only standing walkers need time to settle. A seated walker
                // keeps the same anchor through the transition to idle.
                settled=alreadySeated;
                phase=0;
                last=2;stretches=0;
                poseRemaining=settled ? 0 : .65+2.57*rng.NextDouble()+lane*rng.NextDouble()*2.45;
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
        if(lifestyle==Intensity.Off)return new(pose with { Index=0 },null);
        if (dozing)
        {
            // The same idle threshold seats both pets. Let each one nod off
            // and briefly open its eyes on its own, without extra art or ticks.
            settled=true;
            double period=5.8+lane*.9;
            dozeTime=(dozeTime+MotionV4.Delta(delta))%period;
            var quiet=pose with { Index=0 };
            if (frames?.Sitting is not { } chair) return new(quiet,null);
            int lid=dozeTime<.5 ? 0 : dozeTime<period-1.2 ? 1 : dozeTime<period-.8 ? 2 : -1;
            var eyes=lid>=0 ? frames.Expressions[lid].Frame : null;
            return new(quiet,eyes is { Walkable:true } ? eyes : chair,true);
        }
        // The lifestyle setting changes expression intervals, not blink duration.
        poseRemaining-=delta*(lifestyle switch {
            Intensity.Low=>.5, Intensity.Normal=>.75, Intensity.Brisk=>1.25, Intensity.High=>1.5, _=>1
        });
        restingFor += delta;
        idlePhase=(idlePhase+delta*scale)%1.2;
        if(poseRemaining<=0) {
            settled=true;
            EndSmile(frames);
            Next();
            // Only ten screen updates a second in background rest.
            blinkSpeed=Math.Min(10,MotionTempo.BlinkRate(scale));
            if(phase==2)poseRemaining/=Math.Clamp(scale,.72,1.6);
        }
        var still = pose with { Index = MotionV4.Stand(idlePhase * 1000) };
        if (!settled || frames==null) return new(still,null);
        if (frames.Sitting is { } seat)
        {
            if (phase==2)
            {
                smiling=true;
                return new(still,frames.SeatedFace(Greeting.Smile) ?? seat,true);
            }
            if (phase==0) return new(still,seat,true);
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
