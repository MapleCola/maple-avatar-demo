using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

// A selection lives only for this process. Never put a key in UI labels or record output.
internal sealed class PetSpec(Selection? character, bool violet = false)
{
    public Selection? Character => character;
    public bool Violet => violet;
    public string Name => character?.Name ?? (violet ? "보라 로봇" : "민트 로봇");
    public string Caption => character == null ? Name : $"{Name} · {character.World}";

    public bool Matches(PetSpec other) => character is null
        ? other.Character is null && Violet == other.Violet
        : character.Id == other.Character?.Id && character.Key == other.Character.Key
            && character.Name == other.Character.Name && character.World == other.Character.World;

    public static PetSpec[] Samples(bool pair) => pair ? [new(null), new(null, true)] : [new(null)];
}

internal interface IPetFeed : IDisposable
{
    Task<Frame> Read(Slot slot, CancellationToken token);
    int DelayMs { get; }
    // Feeds can provide just the original seven walking poses.
    bool PrepareSeat => false;
}

internal sealed class SampleFeed(bool violet) : IPetFeed
{
    public int DelayMs => 0;
    public Task<Frame> Read(Slot slot, CancellationToken token) =>
        Task.Run(() => Sample.Make(slot, violet), token);
    public void Dispose() { }
}

internal sealed class CharacterFeed(Selection selection, Nexon api) : IPetFeed
{
    private bool connected;
    public int DelayMs => 225;
    public bool PrepareSeat=>true;

    public async Task<Frame> Read(Slot slot, CancellationToken token)
    {
        if (!connected)
        {
            try { await api.Connect(selection, token); }
            catch (LoadError ex) { throw new LoadError(ex.Message, Problem.Account); }
            token.ThrowIfCancellationRequested();
            connected = true;
        }
        return await api.Load(slot, token);
    }
    public void Dispose() => api.Dispose();
}

internal interface IWalkSurface
{
    event EventHandler? Closed;
    void Show();
    void Close();
}

// One serial loader per character. State changes and continuations run on the UI dispatcher.
// A switch of the viewer never resets another character's clock, frames or walk window.
internal sealed class PetSession : IDisposable
{
    private readonly IPetFeed feed;
    private readonly Func<Frame[], int, IWalkSurface> makeWindow;
    private CancellationTokenSource? load;
    private IWalkSurface? surface;
    private bool viewing, disposed;
    public PetSpec Spec { get; }
    public int Lane { get; }
    public string ProfileId { get; }
    public Walker Actor { get; }
    public GreetingFrames Greetings { get; }
    public Homework Homework { get; }
    public Player Player { get; } = new();
    public Library Library { get; } = new();
    public RestFrames Rest { get; }
    public string? Failure { get; private set; }
    public string? WalkError { get; private set; }
    public bool WantsWalk { get; private set; }
    public bool Walking => surface != null;
    public bool Loading => load != null;
    public event Action<PetSession>? Changed;

    public PetSession(PetSpec spec, int lane, IPetFeed feed, Func<Frame[], int, IWalkSurface> makeWindow,
        MeetingSpace space, Preferences preferences, IScheduleSource schedule, TimeProvider? clock)
    {
        Rest = new RestFrames(Library);
        ProfileId = preferences.Identity(spec);
        Homework = new(schedule, preferences, ProfileId, spec.Character == null, clock);
        Greetings = new GreetingFrames(Rest);
        Actor = new Walker(lane, space, Greetings, () => Schedule()) {
            Trait = preferences.Personality(ProfileId), SpeedPercent = preferences.Speed(ProfileId),
            SizePercent = preferences.Size(ProfileId), Options = preferences.Options(ProfileId)
        };
        Actor.Interactive += PreloadJump;
        if(feed is CharacterFeed or SampleFeed) Actor.Life.PrepareMore=PrepareMore;
        Spec = spec;
        Lane = lane;
        this.feed = feed;
        this.makeWindow = makeWindow;
    }

    private Slot Air => Library.Groups[6][0];
    private bool airborne, airBlocked;
    // Arm the ordinary jump once when drag mode is enabled, before the user grabs a pet.
    private bool armed;
    private void PreloadJump(bool enabled)
    {
        armed = enabled;
        if (enabled && NeedAir) Schedule();
    }
    private bool NeedAir => (airborne || armed || Actor.Faces.Selected != null) && !airBlocked && Air.Pending;

    internal void SetAirborne(bool value)
    {
        if (disposed || airborne == value) return;
        airborne = value;
        if (!value) Air.Frame?.ReleaseImage();
        if (value && NeedAir) Schedule();
    }

    public void View(bool value)
    {
        if (disposed || viewing == value) return;
        viewing = value;
        if (!value) Library.Display(-1);
        // Finish a frame already in transit when just switching tabs. Explicit
        // cancellation and removal still abandon the request immediately.
        Schedule(finishInFlight: !value);
    }

    public void SetWalk(bool value)
    {
        if (disposed || WantsWalk == value) return;
        WantsWalk = value;
        if (!value) Detach();
        else if (WalkError != null || Failure != null)
        {
            Retry();
            return;
        }
        Schedule();
        Changed?.Invoke(this);
    }

    public void Retry()
    {
        if (disposed) return;
        bool retryWalk = WalkError != null;
        if (retryWalk || Library.Failed > 0)
        {
            // Never invalidate a sibling or a valid frame after a partial failure.
            Library.ReopenFailures(retryWalk);
        }
        Failure = WalkError = null;
        airBlocked = ambientBlocked = false;
        Actor.Rails.Retry();
        localCursor=loadedThrough=0;
        if (retryWalk) WantsWalk = true;
        Schedule();
        Changed?.Invoke(this);
    }

    internal void SetRest(bool value)
    {
        if (disposed || !Walking || Rest.Active == value) return;
        Rest.SetActive(value);
        Schedule(finishInFlight: !value);
    }

    private void Schedule(bool finishInFlight = false)
    {
        if (disposed) return;
        if (WantsWalk && !Walking && !Library.WalkSlots.Any(s => s.Pending)) OpenWalk();
        if (!viewing && (!WantsWalk || Walking && !NeedAir && !NeedSeat && LocalPose()==null && Ambient()==null && Actor.Rails.Next == null && Actor.Faces.Next == null && Rest.Next() == null && Greetings.Next == null))
        {
            if (finishInFlight || readingSeat && Walking) return;
            // Do not allow even a late result from a non-cooperative request into the next run.
            var old = load;
            load = null;
            readingSeat=false;
            old?.Cancel();
            return;
        }
        if (load != null || Failure != null || Next() == null) return;
        load = new CancellationTokenSource();
        _ = Pump(load);
    }

    // Sample art is made locally. Connected characters keep the existing serial
    // loader: after the face kit, allow one small group per life decision.
    private static readonly int[] LocalMotions=[7,6,13,24,4,10,11,1,3,35,5,8,9,12,14,30,25,40,17,38,26,20,
        34,15,32,27,41,21,39,16,36,28,18,31,22,37,23,29,33,19];
    private static readonly int[] Extras=[4,11,13,24,10,35,1,3,12];
    private int allowance,loadedThrough,localLimit=13,localCursor;
    private bool ambientBlocked;
    private void PrepareMore()
    {
        if(!Walking || ambientBlocked)return;
        if(feed is CharacterFeed && allowance<Extras.Length)allowance++;
        if(feed is SampleFeed)localLimit=Math.Min(LocalMotions.Length,localLimit+3);
        if(load==null && (Ambient()!=null || LocalPose()!=null))Schedule();
    }
    private Slot? Ambient()
    {
        if(!Walking || ambientBlocked || Actor.Options.Lifestyle==Intensity.Off ||
            feed is not (CharacterFeed or SampleFeed)) return null;
        if(Greetings.Slots[0].Pending)return Greetings.Slots[0];
        if(Greetings.Slots[1].Pending)return Greetings.Slots[1];
        if(Greetings.Slots[4].Pending)return Greetings.Slots[4];
        if(Rest.Sitting!=null)
            for(int i=0;i<3;i++)if(Rest.Expressions[i].Pending)return Rest.Expressions[i];
        while(loadedThrough<allowance) {
            foreach(var s in Library.Groups[Extras[loadedThrough]])if(s.Pending)return s;
            loadedThrough++;
        }
        return null;
    }
    private bool seatTried,readingSeat;
    private bool NeedSeat=>(Walking || viewing) && feed.PrepareSeat && !seatTried && Rest.Seat.Pending;
    private Slot? LocalPose()
    {
        if(!Walking || feed is not SampleFeed)return null;
        while(localCursor<localLimit)
        {
            int id=LocalMotions[localCursor];
            if(id!=7 && id!=6 && Actor.Options.Lifestyle==Intensity.Off)return null;
            foreach(var slot in Library.Groups[id])
                if(slot.Pending)return slot;
            localCursor++;
        }
        return null;
    }

    private Slot? Next()
    {
        if (WantsWalk && !Walking)
            return Library.WalkSlots.FirstOrDefault(s => s.Pending);
        if (Walking && NeedAir) return Air;
        if (Walking && Actor.Faces.Next is { } held) return held;
        if (NeedSeat) return Rest.Seat;
        if (Walking && Greetings.Next is { } gesture) return gesture;
        if (Walking && Rest.Next() is { } extra) return extra;
        if (Walking && Actor.Rails.Next is { } climb) return climb;
        var sample=LocalPose();
        if(sample!=null && sample.Motion.Id is 7 or 6)return sample;
        if(Ambient() is {} next)return next;
        if(sample!=null)return sample;
        if(!viewing)return null;
        // Once the gallery is open, prioritize the visible move and the
        // starter gestures even if the background allowance has not advanced.
        if(feed.PrepareSeat)
        {
            foreach(var slot in Library.Groups[Player.Current]) if(slot.Pending)return slot;
            foreach(var slot in Library.Groups[13]) if(slot.Pending)return slot;
            foreach(var slot in Library.Groups[24]) if(slot.Pending)return slot;
        }
        return Library.Next(Player.Current, false);
    }

    private async Task Pump(CancellationTokenSource owner)
    {
        var ct = owner.Token;
        int consecutive = 0;
        try
        {
            await Task.Yield();
            while (!ct.IsCancellationRequested && Next() is { } slot)
            {
                bool earlySeat=NeedSeat && slot==Rest.Seat;
                if (earlySeat) seatTried=true;
                readingSeat=earlySeat;
                bool greeting = Greetings.Next == slot;
                bool climbing = Walking && Actor.Rails.Next==slot;
                bool flight = slot == Air && NeedAir;
                bool grip = slot == Actor.Faces.Selected;
                int version = Actor.Faces.Version;
                bool ambient=!earlySeat && !flight && !climbing && !grip && !greeting && slot==Ambient();
                bool optional = ambient || earlySeat || climbing || grip || flight || greeting || Rest.Active && Rest.Next() == slot;
                try
                {
                    var frame = await feed.Read(slot, ct);
                    ct.ThrowIfCancellationRequested();
                    if(ambient) {
                        if(slot==Rest.Expressions[3] || slot.Emotion.StartsWith("E06",StringComparison.Ordinal))
                            Rest.Store(slot,frame);
                        else if(slot.Emotion!="E00") Greetings.Store(slot,frame);
                        else Library.Store(slot,frame);
                    }
                    else if (grip) Actor.Faces.Complete(slot, version, frame);
                    else if (earlySeat || flight || climbing) Library.Store(slot, frame);
                    else if (greeting) Greetings.Store(slot, frame);
                    else if (optional) Rest.Store(slot, frame);
                    else Library.Store(slot, frame);
                    consecutive = 0;
                }
                catch (LoadError error) when (optional)
                {
                    ct.ThrowIfCancellationRequested();
                    if(error.Kind is Problem.Limit or Problem.Connection or Problem.Account)ambientBlocked=true;
                    if(ambient) {
                        if(!ambientBlocked) {
                            if(slot.Emotion=="E00")Library.Fail(slot,error.Message);
                            else slot.Error=error.Message;
                        }
                        if(viewing && error.Kind==Problem.Limit)throw;
                        if(feed.DelayMs>0)await Task.Delay(feed.DelayMs,ct);
                        continue;
                    }
                    if (climbing && error.Kind!=Problem.Invalid) Actor.Rails.Fail();
                    if (grip) Actor.Faces.Complete(slot, version, null, error.Kind);
                    else if (flight)
                    {
                        airBlocked = true;
                        if (error.Kind is Problem.Limit or Problem.Connection) Actor.Faces.Backoff(error.Kind);
                        if (error.Kind == Problem.Invalid) Library.Fail(slot, error.Message);
                    }
                    else if (climbing)
                    {
                        if (slot==Air) airBlocked=true;
                        if (error.Kind==Problem.Invalid) Library.Fail(slot,error.Message);
                    }
                    else if(earlySeat) Library.Fail(slot,error.Message);
                    else if (greeting) Greetings.Fail(slot, error);
                    else Rest.Fail(slot, error);
                    if (error.Kind == Problem.Limit && viewing) throw;
                }
                catch (LoadError error)
                {
                    ct.ThrowIfCancellationRequested();
                    consecutive = error.Kind == Problem.Connection ? consecutive + 1 : 0;
                    if (error.Kind is Problem.Account or Problem.Limit || consecutive >= 3) throw;
                    Library.Fail(slot, error.Message);
                }
                readingSeat=false;
                if (WantsWalk && !Walking && !Library.WalkSlots.Any(s => s.Pending)) OpenWalk();
                Changed?.Invoke(this);
                if (feed.DelayMs > 0 && Next() != null) await Task.Delay(feed.DelayMs, ct);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Failure = error is LoadError known ? known.Message : "캐릭터를 불러올 수 없습니다.";
            if (!Walking) WantsWalk = false;
        }
        finally
        {
            owner.Dispose();
            if (load == owner)
            {
                readingSeat=false;
                load = null;
                Changed?.Invoke(this);
            }
        }
    }

    private void OpenWalk()
    {
        try
        {
            var frames = Library.ForWalk();
            surface = makeWindow(frames, Lane);
            if (surface is IRestSurface target) target.Bind(Rest, SetRest);
            Actor.Space.Attach(Actor);
            if (surface is WalkWindow window)
            {
                window.Bind(Actor);
                window.BindFlight(Air, SetAirborne);
                window.BindHomework(Homework);
            }
            surface.Closed += OnClosed;
            surface.Show();
            Homework.Walk(Walking);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            WantsWalk = false;
            WalkError = error is LoadError known ? known.Message : "산책 창을 열 수 없습니다.";
            Detach();
        }
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        if (sender != surface) return;
        SetAirborne(false);
        Homework.Walk(false);
        Actor.Space.Detach(Actor);
        Rest.SetActive(false);
        surface!.Closed -= OnClosed;
        surface = null;
        WantsWalk = false;
        Schedule();
        Changed?.Invoke(this);
    }

    private void Detach()
    {
        if (surface == null) return;
        SetAirborne(false);
        Homework.Walk(false);
        Actor.Space.Detach(Actor);
        Rest.SetActive(false);
        var old = surface;
        surface = null;
        old.Closed -= OnClosed;
        old.Close();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Changed = null;
        WantsWalk = false;
        var old = load;
        load = null;
        old?.Cancel();
        Detach();
        Homework.Dispose();
        feed.Dispose();
        Actor.Interactive -= PreloadJump;
        Actor.Life.PrepareMore=null;
        Actor.Faces.Clear();
        Greetings.Clear();
        Rest.Clear();
        Library.Clear();
    }
}

internal sealed class PetGroup : IDisposable
{
    private readonly WindowsSource desktop = new();
    internal void RegisterGallery(nint handle) => desktop.RegisterGallery(handle);
    private readonly Func<PetSpec, IPetFeed> open;
    private readonly Func<Frame[], int, IWalkSurface> makeWindow;
    private readonly Func<PetSpec, IScheduleSource> schedules;
    private readonly TimeProvider? clock;
    private bool viewer;
    public IReadOnlyList<PetSession> Pets { get; private set; } = [];
    public PetSession Current { get; private set; } = null!;
    public event Action<PetSession>? Changed;

    public MeetingSpace Space { get; }
    public Preferences Settings { get; }

    public PetGroup(Func<PetSpec, IPetFeed>? feeds = null, Func<Frame[], int, IWalkSurface>? windows = null,
        Preferences? preferences = null, Func<PetSpec, IScheduleSource>? scheduleFactory = null, TimeProvider? time = null,
        Random? encounters = null)
    {
        Space = new MeetingSpace(encounters);
        Settings = preferences ?? new Preferences();
        Space.MotionFps=Settings.MotionFps;
        schedules = scheduleFactory ?? (spec => new SchedulerSource(spec));
        clock = time;
        open = feeds ?? (s => s.Character is { } c ? new CharacterFeed(c, new Nexon()) : new SampleFeed(s.Violet));
        var scene = new Scene(desktop);
        makeWindow = windows ?? ((frames, lane) => new WalkWindow(frames, lane, scene));
    }

    public void Configure(PetSpec[] specs, bool showViewer, bool startWalk)
    {
        if (specs.Length is < 1 or > 2 || specs.Length == 2 &&
            (specs[0].Matches(specs[1]) || (specs[0].Character is { } first && first.Id == specs[1].Character?.Id)))
            throw new ArgumentException("서로 다른 캐릭터를 한 명 또는 두 명 선택하세요.");
        var previous = Pets;
        var kept = previous.Where(p => specs.Any(p.Spec.Matches)).ToList();
        var slots = new List<PetSession>();
        foreach (var spec in specs)
        {
            var pet = kept.FirstOrDefault(p => p.Spec.Matches(spec));
            if (pet == null)
            {
                int lane = kept.Concat(slots).Any(p => p.Lane == 0) ? 1 : 0;
                pet = new PetSession(spec, lane, open(spec), makeWindow, Space, Settings, schedules(spec), clock);
                pet.Changed += Report;
            }
            slots.Add(pet);
        }
        foreach (var removed in previous.Except(kept)) removed.Dispose();
        Pets = slots;
        if (!kept.Contains(Current)) Current = slots[0];
        if (slots.Count == 2)
        {
            Space.Relationship = Settings.Relation(slots[0].ProfileId, slots[1].ProfileId);
            Space.Range = Settings.Distance(slots[0].ProfileId, slots[1].ProfileId);
        }
        if (showViewer || startWalk) Settings.Save();
        viewer = showViewer;
        foreach (var pet in Pets)
        {
            if (startWalk) pet.SetWalk(true);
            pet.View(viewer && pet == Current);
        }
    }

    // Both present and future members of this space use the same reference.
    public void SetMotionFps(int fps)
    {
        Settings.MotionFps=fps;
        Space.MotionFps=fps;
    }

    public void SetSocial(Temper first, Temper second, Bond bond, int? speed1 = null, int? speed2 = null,
        int? size1 = null, int? size2 = null, WalkOptions? options1 = null, WalkOptions? options2 = null,
        NoticeRange? range = null)
    {
        for (int i = 0; i < Pets.Count; i++)
        {
            var pet = Pets[i];
            if ((i == 0 ? options1 : options2) is { } options)
            {
                Settings.Options(pet.ProfileId, options);
                pet.Actor.Options = options;
            }
            if ((i == 0 ? size1 : size2) is { } size)
            {
                Settings.Size(pet.ProfileId, size);
                pet.Actor.SizePercent = size;
            }
            if ((i == 0 ? speed1 : speed2) is { } speed)
            {
                Settings.Speed(pet.ProfileId, speed);
                pet.Actor.SpeedPercent = speed;
            }
        }
        Settings.Assign(Pets[0].ProfileId, first);
        Pets[0].Actor.Trait = first;
        if (Pets.Count == 2)
        {
            Settings.Assign(Pets[1].ProfileId, second);
            Settings.Assign(Pets[0].ProfileId, Pets[1].ProfileId, bond);
            Pets[1].Actor.Trait = second;
            Space.Relationship = bond;
            if (range is { } distance)
            {
                Settings.Distance(Pets[0].ProfileId, Pets[1].ProfileId, distance);
                Space.Range = distance;
            }
        }
        Settings.Save();
        Report(Current);
    }

    private void Report(PetSession pet) => Changed?.Invoke(pet);

    public void SetViewer(bool visible)
    {
        viewer = visible;
        Current.View(visible);
    }

    public void Focus(PetSession pet)
    {
        if (Current == pet || !Pets.Contains(pet)) return;
        Current.View(false);
        Current = pet;
        Current.View(viewer);
    }

    public void Dispose()
    {
        RegisterGallery(0);
        Changed = null;
        foreach (var pet in Pets) pet.Dispose();
    }
}
