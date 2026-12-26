using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

// A selection lives only for this process. Never put a key in UI labels or record output.
internal sealed class PetSpec
{
    public Selection? Character { get; }
    public int SampleIndex { get; }
    public bool Violet => SampleIndex == 1;
    public string Name => Character?.Name ?? Sample.Name(SampleIndex);
    public string Caption => Character == null ? Name : $"{Name} · {Character.World}";

    public PetSpec(Selection? character, bool violet = false)
    {
        Character = character;
        SampleIndex = violet ? 1 : 0;
    }
    private PetSpec(int sampleIndex) => SampleIndex = sampleIndex;

    public bool Matches(PetSpec other) => Character is null
        ? other.Character is null && SampleIndex == other.SampleIndex
        : Character.Id == other.Character?.Id && Character.Key == other.Character.Key
            && Character.Name == other.Character.Name && Character.World == other.Character.World;

    public static PetSpec[] Samples(bool pair) => Samples(pair ? 2 : 1);
    public static PetSpec[] Samples(int count)
    {
        if (count is < 1 or > MeetingSpace.MaxPets) throw new ArgumentOutOfRangeException(nameof(count));
        return Enumerable.Range(0, count).Select(i => new PetSpec(i)).ToArray();
    }
}

internal interface IPetFeed : IDisposable
{
    Task<Frame> Read(Slot slot, CancellationToken token);
    int DelayMs { get; }
    // Feeds can provide just the original seven walking poses.
    bool PrepareSeat => false;
    bool PrepareExtras => false;
}

internal sealed class SampleFeed(int sampleIndex) : IPetFeed
{
    public SampleFeed(bool violet) : this(violet ? 1 : 0) { }
    public int DelayMs => 0;
    public Task<Frame> Read(Slot slot, CancellationToken token) =>
        Task.Run(() => Sample.Make(slot, sampleIndex), token);
    public void Dispose() { }
}

internal sealed class CharacterFeed(Selection selection, Nexon api) : IPetFeed
{
    internal Task<StoryBatch> ReadStories(DateTimeOffset at,CancellationToken token) =>
        api.CurrentStories(selection,at,token);
    internal TimeProvider Clock { get; set; } = TimeProvider.System;
    internal CharacterLook? Current { get; set; }
    internal bool Owns(Selection? owner)=>owner!=null && selection.Id==owner.Id &&
        selection.Key==owner.Key && selection.Name==owner.Name && selection.World==owner.World;
    public int DelayMs => api.PictureDelay;
    public bool PrepareSeat=>true;
    public bool PrepareExtras=>true;

    internal Task<CharacterLook> Look(DateOnly? date,CancellationToken token) =>
        api.ReadLook(selection,date,Clock,token);
    internal Task<Frame> Read(CharacterLook look,Slot slot,CancellationToken token) =>
        api.LoadLook(look,slot,token);

    public async Task<Frame> Read(Slot slot, CancellationToken token)
    {
        if (Current==null)
        {
            CharacterLook initial;
            try { initial=await Look(null,token); }
            catch (LoadError ex) { throw new LoadError(ex.Message, Problem.Account); }
            token.ThrowIfCancellationRequested();
            Current=initial;
        }
        return await Read(Current,slot,token);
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
internal sealed partial class PetSession : IDisposable
{
    private readonly IPetFeed feed;
    private readonly Preferences settings;
    private readonly Func<Frame[], int, IWalkSurface> makeWindow;
    private CancellationTokenSource? load;
    private IWalkSurface? surface;
    private bool viewing, disposed;
    public PetSpec Spec { get; internal set; }
    public Frame? Portrait => Library.Groups[0][0].Frame;
    private bool showingDetail;
    private bool NeedPortrait => showingDetail && Library.Groups[0][0].Pending;
    public void Detail(bool visible)
    {
        if (disposed || showingDetail==visible) return;
        showingDetail=visible;
        Homework.Edit(visible);
        if (!NeedWalk && !viewing) Schedule(finishInFlight:!visible);
    }

    // The UI keeps a reference to the exact session, never the selected row
    // index. The selection can change while a refresh is still in flight.
    public bool MenuOpen => Actor.Checking || Actor.PassiveMenu;
    private bool showingHomework;
    public bool OpenMenu(bool homework=true)
    {
        if (disposed || !Walking || MenuOpen || !DirectDrag.CanPress(Actor)) return false;
        // The menu still offers mode and management commands while a
        // private hand reveal or a nap owns the body. Do not wake either.
        Actor.PassiveMenu=Actor.ProtectedMoment;
        if(!Actor.PassiveMenu)
        {
            Actor.Thought.CancelReply();
            Actor.BeginMenu();
        }
        if(homework) BeginHomework();
        return true;
    }
    public bool BeginHomework()
    {
        if(disposed || !MenuOpen) return false;
        showingHomework=true;
        Homework.Menu(true);
        return true;
    }
    public bool EndHomework()
    {
        if(disposed || !MenuOpen || !showingHomework) return false;
        showingHomework=false;
        Homework.Menu(false);
        return true;
    }
    public void CloseMenu(bool respond=true)
    {
        if (!MenuOpen) return;
        respond &= showingHomework;
        showingHomework=false;
        if(Actor.PassiveMenu)Actor.PassiveMenu=false;
        else
        {
            if (!respond) Actor.Home.Cancel();
            Actor.EndMenu(respond && Homework.HasRemaining);
        }
        Homework.Menu(false);
        OnStoryReturn();
    }
    public event Action<PetSession>? DetailRequested;
    public void ShowDetails()
    {
        if (!disposed) DetailRequested?.Invoke(this);
    }
    private void OnMenuLost()
    {
        CloseMenu(false);
        // The task data can stay identical on a visible home page. The native
        // overlay must still dismiss its menu without waiting for another fetch.
        Changed?.Invoke(this);
    }
    private void CheckResponse()
    {
        // A newer failure, rollover or changed target invalidates a queued
        // celebration, even if the menu is still holding the pet in place.
        if(lastAsk==PartnerAsk.Pending && !ReplyStillValid())Actor.Thought.CancelReply();
        if (!Homework.CelebrationValid && (Actor.Home.Celebrating || Actor.Home.Deferred)) Actor.Home.Cancel();
    }
    private void OnCompleted()
    {
        if (!disposed && Walking && !Actor.PassiveMenu) Actor.CompleteSchedule();
    }

    public int Lane => Actor.Lane;
    public string ProfileId { get; }
    public Walker Actor { get; }
    public GreetingFrames Greetings { get; }
    public Homework Homework { get; }
    public Player Player { get; } = new();
    public Library Library { get; } = new();
    public RestFrames Rest { get; }
    public string? Failure { get; private set; }
    public string? WalkError { get; private set; }
    public string? ExpressionError => Rest.RetryMessage ?? optionalProblem;
    private bool resumeWalkOnRetry;
    public bool WantsWalk { get; private set; }
    public bool BlockedByPresence { get; private set; }
    internal bool ResumeOriginal => WantsWalk || resumeWalkOnRetry;
    private bool NeedWalk => WantsWalk && !BlockedByPresence;
    public bool Walking => surface != null;
    public bool Loading => load != null;
    public event Action<PetSession>? Changed;

    public PetSession(PetSpec spec, int lane, IPetFeed feed, Func<Frame[], int, IWalkSurface> makeWindow,
        MeetingSpace space, Preferences preferences, IScheduleSource schedule, TimeProvider? clock)
    {
        Rest = new RestFrames(Library, clock, () => Schedule());
        settings = preferences;
        ProfileId = preferences.Identity(spec);
        Homework = new(schedule, spec.Character == null, clock);
        Homework.Completed += OnCompleted;
        Homework.Changed += CheckResponse;
        Greetings = new GreetingFrames(Rest);
        Actor = new Walker(lane, space, Greetings, () => Schedule()) {
            Refuge = preferences.Refuge(ProfileId),
            // Every automatic walker shares a starting rule. Ongoing choices
            // depend on what each has just seen and done, never the profile ID.
            Trait = space.Plan.Automatic ? Temper.Steady : preferences.Personality(ProfileId),
            SpeedPercent = space.Plan.Automatic || preferences.HasGlobalAppearance ?
                preferences.SpeedPercent : preferences.Speed(ProfileId),
            SizePercent = space.Plan.Automatic || preferences.HasGlobalAppearance ?
                preferences.SizePercent : preferences.Size(ProfileId),
            Options = space.Plan.Automatic ? WalkOptions.Default : preferences.Options(ProfileId)
        };
        replyOwner=spec;
        Actor.Thought.ReplyValid=ReplyStillValid;
        Actor.Interactive += PreloadJump;
        Actor.MenuLost += OnMenuLost;
        if(feed.PrepareExtras || feed is SampleFeed) Actor.Life.PrepareMore=PrepareMore;
        Spec = spec;
        this.feed = feed;
        if(feed is CharacterFeed character)character.Clock=clock ?? TimeProvider.System;
        this.makeWindow = makeWindow;
        Actor.WatchOutfits=feed is CharacterFeed;
        growth=new(clock ?? TimeProvider.System);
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
        if (disposed) return;
        if (!value) resumeWalkOnRetry = false;
        if (WantsWalk == value) return;
        WantsWalk = value;
        if (!value) Detach();
        else if (WalkError != null || Failure != null)
        {
            Retry();
            return;
        }
        else Rest.Retry(onDemand:true);
        Schedule();
        Changed?.Invoke(this);
    }

    // Keep user intent separate from an automatic pause. A tray command can
    // still cancel a deferred walk when there is no eligible substitute.
    internal void BlockWalk(bool blocked)
    {
        if (disposed || BlockedByPresence == blocked) return;
        BlockedByPresence = blocked;
        if(blocked)CancelOutfit();
        if (blocked) Detach();
        Schedule();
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
        airBlocked = false;
        optionalProblem = null;
        if(failedReaction!=null)
        {
            failedReaction.Error=null;
            failedReaction=null;
        }
        Actor.Rails.Retry();
        Greetings.Retry();
        localCursor=loadedThrough=0;
        if (resumeWalkOnRetry) WantsWalk = true;
        resumeWalkOnRetry = false;
        Schedule();
        Changed?.Invoke(this);
    }

    internal void SetRest(bool value)
    {
        if (disposed || !Walking || Rest.Active == value) return;
        Rest.SetActive(value);
        if (value) Rest.Retry(onDemand:true);
        Schedule(finishInFlight: !value);
    }

    private void Schedule(bool finishInFlight = false)
    {
        if (disposed || outfitExpired) return;
        if (!NeedWalk) CancelReaction();
        if (NeedWalk && !Walking && !Library.WalkSlots.Any(s => s.Pending))
        {
            if (CheckOutfitExpiry()) return;
            OpenWalk();
        }
        if (!viewing && !NeedPortrait && (!NeedWalk || Walking && !NeedAir && !NeedSeat && LocalPose()==null && Ambient()==null && Actor.Rails.Next == null && Actor.Faces.Next == null && Rest.Next() == null && Greetings.Next == null))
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
    private static readonly int[] Extras=[4,11,13,24,10,1,3,12];
    private int allowance,loadedThrough,localLimit=13,localCursor;
    private Slot? detailRequest, failedReaction;
    private CancellationTokenSource? reactionRead;
    private void CancelReaction()
    {
        if(detailRequest is {Pending:true,Emotion:not "E00"})detailRequest=null;
        reactionRead?.Cancel();
    }
    private bool faceTurn;
    private bool CanPrepareReaction=>Actor.Space.Plan.Automatic && Actor.Space.Plan.UseFaceEmotes &&
        !Actor.Occluded && !Actor.PassingBehind && Actor.PartialCover==0 && !Actor.InTransit &&
        !Actor.PointerDown && !Actor.Touching && !Actor.FinishingDrop && !Actor.Space.Moving &&
        Actor.Reaction==null && !Actor.Idle;
    private string? optionalProblem;
    private void PrepareMore()
    {
        if(!Walking)return;
        Rest.Retry(onDemand:true);
        if(optionalProblem==null)
        {
            if(feed.PrepareExtras && Actor.Options.Lifestyle!=Intensity.Off && !Rest.Blocked) {
                if(allowance<Extras.Length)allowance++;
                // Borrow the single dream-frame allowance on alternate breaks.
                // No new startup burst and no queueing from render callbacks.
                if(detailRequest is not {Pending:true} || detailRequest.Emotion!="E00" && !CanPrepareReaction)
                {
                    var reaction=faceTurn && CanPrepareReaction ? Rest.NextReaction():null;
                    detailRequest=reaction ?? Actor.Life.NextDreamFrame(Greetings);
                    faceTurn=reaction==null;
                }
            }
            if(feed is SampleFeed)
            {
                localLimit=Math.Min(LocalMotions.Length,localLimit+3);
                // The offline robot already has tearful eyes, but no E07/E08.
                if(CanPrepareReaction && Rest.NextReaction() is {Emotion:"E03.0"} tear)
                    detailRequest=tear;
            }
        }
        if(load==null && (Rest.RetryPending || Ambient()!=null || LocalPose()!=null))Schedule();
    }
    internal void PrepareEmotes()
    {
        if(!Actor.Space.Plan.UseFaceEmotes)CancelReaction();
        else if(Walking && load==null && Ambient()!=null)Schedule();
    }
    private Slot? Ambient()
    {
        if(!Walking || optionalProblem!=null || Rest.Blocked || Actor.Options.Lifestyle==Intensity.Off ||
            (!feed.PrepareExtras && feed is not SampleFeed)) return null;
        if(Greetings.Slots[0].Pending)return Greetings.Slots[0];
        if(Greetings.Slots[1].Pending)return Greetings.Slots[1];
        if(Greetings.Slots[4].Pending)return Greetings.Slots[4];
        if(Rest.Sitting!=null)
            for(int i=0;i<3;i++)if(Rest.Expressions[i].Pending)return Rest.Expressions[i];
        // Finish the two expressions the usual greeting kit loads on
        // demand. Share its slots, cancellation and request-limit handling.
        if(Actor.Space.Plan.UseFaceEmotes)
        {
            if(Greetings.Slots[(int)Greeting.Glare].Pending)return Greetings.Slots[(int)Greeting.Glare];
            if(Greetings.Slots[(int)Greeting.Cheer].Pending)return Greetings.Slots[(int)Greeting.Cheer];
        }
        while(loadedThrough<allowance) {
            foreach(var s in Library.Groups[Extras[loadedThrough]])if(s.Pending)return s;
            loadedThrough++;
        }
        return detailRequest is {Pending:true} && (detailRequest.Emotion=="E00" || CanPrepareReaction)
            ? detailRequest : null;
    }
    // Store and Fail finish the slot. A cancelled read must remain eligible
    // when walking resumes, and reopening a failed slot must be sufficient.
    private bool readingSeat;
    private bool NeedSeat=>(Walking || viewing) && feed.PrepareSeat && Rest.Seat.Pending;
    private Slot? LocalPose()
    {
        if(!Walking || feed is not SampleFeed)return null;
        if(ManualActive && ManualSamplePose() is {} pose)return pose;
        while(localCursor<localLimit)
        {
            int id=LocalMotions[localCursor];
            if(id!=7 && id!=6 && Actor.Options.Lifestyle==Intensity.Off)return null;
            foreach(var slot in Library.Groups[id])
                if(slot.Pending)return slot;
            // The offline robot used to have closed eyes painted over
            // every prone expression. Keep its ordinary nap asleep too.
            if(id==4 && Rest.ProneEyes[1].Pending)return Rest.ProneEyes[1];
            localCursor++;
        }
        return null;
    }

    private Slot? Next()
    {
        if (NeedWalk && !Walking)
            return Library.WalkSlots.FirstOrDefault(s => s.Pending);
        if (NeedPortrait) return Library.Groups[0][0];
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
                // The wall clock can pass the deadline before the dispatcher runs.
                if (CheckOutfitExpiry()) return;
                bool earlySeat=NeedSeat && slot==Rest.Seat;
                readingSeat=earlySeat;
                bool greeting = Greetings.Next == slot;
                bool climbing = Walking && Actor.Rails.Next==slot;
                bool flight = slot == Air && NeedAir;
                bool grip = slot == Actor.Faces.Selected;
                int version = Actor.Faces.Version;
                bool ambient=!earlySeat && !flight && !climbing && !grip && !greeting && slot==Ambient();
                bool reaction=ambient && slot==detailRequest && slot.Emotion!="E00";
                bool optional = ambient || earlySeat || climbing || grip || flight || greeting || Rest.Next() == slot;
                // The gallery and the walk share this pump. An optional
                // expression alone can be retired without stopping either.
                using var request=reaction ? CancellationTokenSource.CreateLinkedTokenSource(ct):null;
                var token=request?.Token ?? ct;
                if(reaction)reactionRead=request;
                Task<Frame>? reading=null;
                try
                {
                    // Optional reactions have a per-session ceiling. If the
                    // walk stops during one, do not reissue it at restart.
                    using var deferred=reaction ? token.Register(static value=>{
                        if(value is Slot {Pending:true} pending)pending.Error="표정 불러오기 취소";
                    },slot):default;
                    reading=feed.Read(slot,token);
                    var frame=reaction ? await reading.WaitAsync(token):await reading;
                    token.ThrowIfCancellationRequested();
                    if (CheckOutfitExpiry()) return;
                    if (grip) Actor.Faces.Complete(slot, version, frame);
                    else if (slot.Emotion != "E00")
                    {
                        Greetings.Store(slot, frame);
                        if(slot.Frame is {} expression)
                            IndoorPortrait.Prepare(expression,Library.Groups[slot.Motion.Id][slot.Index].Frame);
                    }
                    else
                    {
                        if(feed is CharacterFeed)Library.StoreCharacterBody(slot,frame);
                        else Library.Store(slot, frame);
                        Rest.CheckPose(slot);
                    }
                    consecutive = 0;
                }
                catch (Exception error) when (reaction && token.IsCancellationRequested && error is not OutOfMemoryException)
                {
                    // A late response (including a 429) no longer owns the
                    // queue. Preserve any existing, unrelated retry state.
                    if(load==owner && slot.Pending)slot.Error="표정 불러오기 취소";
                    // WaitAsync can finish before an uncooperative feed.
                    // Observe its eventual fault without retaining the pet.
                    if(reading!=null)_=reading.ContinueWith(static t=>{_ = t.Exception;},
                        CancellationToken.None,TaskContinuationOptions.OnlyOnFaulted |
                        TaskContinuationOptions.ExecuteSynchronously,TaskScheduler.Default);
                    ct.ThrowIfCancellationRequested();
                }
                catch (LoadError error) when (optional && !grip && !reaction && slot.Emotion != "E00" &&
                    error.Kind is Problem.Connection or Problem.Limit or Problem.Account)
                {
                    ct.ThrowIfCancellationRequested();
                    // Idle and direct reactions share artwork. Pause their requests
                    // together, without disabling the walk or losing its cache.
                    Greetings.Fail(slot, error);
                    if (viewing && error.Kind == Problem.Limit) throw;
                }
                catch (LoadError error) when (optional)
                {
                    ct.ThrowIfCancellationRequested();
                    // Grip has its own backoff. Other interrupted preload groups
                    // must surface a Retry action, not silently stall for this run.
                    if(!grip && error.Kind is Problem.Limit or Problem.Connection or Problem.Account)
                        optionalProblem = error.Kind==Problem.Limit ? "동작 요청 한도에 도달했어요. 잠시 후 다시 시도해 주세요." :
                            "동작 그림을 받지 못했어요. 연결을 확인하고 다시 시도해 주세요.";
                    if (climbing && error.Kind!=Problem.Invalid) Actor.Rails.Fail();
                    if (ambient)
                    {
                        if (slot.Emotion=="E00") Library.Fail(slot,error.Message);
                        else
                        {
                            slot.Error=error.Message;
                            // Do not keep retrying an optional reaction on a
                            // timer. Only an explicit retry can reopen it.
                            if(reaction && optionalProblem!=null)failedReaction=slot;
                        }
                    }
                    else if (grip) Actor.Faces.Complete(slot, version, null, error.Kind);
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
                finally
                {
                    if(reaction && reactionRead==request)reactionRead=null;
                    // The address was acquired before the picture. Track its
                    // lifetime even if that very first picture failed or stopped.
                    if(!disposed && feed is CharacterFeed && outfitFetched==null)ObserveOutfit();
                }
                readingSeat=false;
                if (NeedWalk && !Walking && !Library.WalkSlots.Any(s => s.Pending)) OpenWalk();
                Changed?.Invoke(this);
                if (feed.DelayMs > 0 && Next() != null) await Task.Delay(feed.DelayMs, ct);
            }
        }
        catch (Exception) when (ct.IsCancellationRequested) { }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            Failure = error is LoadError known ? known.Message : "캐릭터를 불러올 수 없습니다.";
            if (!Walking && NeedWalk)
            {
                resumeWalkOnRetry = true;
                WantsWalk = false;
            }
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
            walkPictures=frames;
            if (surface is IRestSurface target) target.Bind(Rest, SetRest);
            Actor.Space.Attach(Actor);
            if (surface is WalkWindow window)
            {
                window.Bind(Actor);
                window.BindFlight(Air, SetAirborne);
                window.BindSession(this);
            }
            surface.Closed += OnClosed;
            surface.Show();
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            resumeWalkOnRetry = true;
            WantsWalk = false;
            WalkError = error is LoadError known ? known.Message : "산책 창을 열 수 없습니다.";
            Detach();
        }
    }

    private void OnClosed(object? sender, EventArgs args)
    {
        if (sender != surface) return;
        SetAirborne(false);
        CloseMenu(false);
        ForgetReplies();
        Actor.Space.Detach(Actor);
        settings.SaveRefuge(Actor.Refuge);
        Rest.SetActive(false);
        surface!.Closed -= OnClosed;
        surface = null;
        walkPictures=null;
        WantsWalk = false;
        Schedule();
        Changed?.Invoke(this);
    }

    private void Detach()
    {
        settings.SaveRefuge(Actor.Refuge);
        if (surface == null) return;
        SetAirborne(false);
        CloseMenu(false);
        ForgetReplies();
        Actor.Space.Detach(Actor);
        Rest.SetActive(false);
        var old = surface;
        surface = null;
        walkPictures=null;
        old.Closed -= OnClosed;
        old.Close();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Changed = null;
        ReleaseOutfit();
        WantsWalk = false;
        var old = load;
        load = null;
        old?.Cancel();
        Detach();
        DetailRequested=null;
        Homework.Completed -= OnCompleted;
        Homework.Changed -= CheckResponse;
        DisposeStories();
        Homework.Dispose();
        feed.Dispose();
        Actor.Thought.ReplyValid=null;
        Actor.Interactive -= PreloadJump;
        Actor.MenuLost -= OnMenuLost;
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

    public event Action<PetSession>? DetailRequested;
    private void Reveal(PetSession pet)
    {
        if (Pets.Contains(pet)) DetailRequested?.Invoke(pet);
    }
    public MeetingSpace Space { get; }
    public Preferences Settings { get; }
    public PlayPresence Presence { get; }
    private PetSession? restingOriginal;
    private int restingSlot;
    private bool switching, disposed;

    public PetGroup(Func<PetSpec, IPetFeed>? feeds = null, Func<Frame[], int, IWalkSurface>? windows = null,
        Preferences? preferences = null, Func<PetSpec, IScheduleSource>? scheduleFactory = null, TimeProvider? time = null,
        Random? encounters = null, bool automatic = false)
    {
        Space = new MeetingSpace(encounters);
        Space.Plan.Automatic=automatic;
        Presence = new PlayPresence(this);
        Settings = preferences ?? new Preferences();
        Space.MotionFps=Settings.MotionFps;
        Space.Plan.SetAppearance(Settings.HomePercent,Settings.UseFaceEmotes);
        var requests = Nexon.RequestPool.Shared;
        schedules = scheduleFactory ?? (spec => new SchedulerSource(spec, requests: requests));
        clock = time;
        open = feeds ?? (s => s.Character is { } c
            ? new CharacterFeed(c, new Nexon(requests: requests)) : new SampleFeed(s.SampleIndex));
        var scene = new Scene(desktop);
        makeWindow = windows ?? ((frames, lane) => new WalkWindow(frames, lane, scene));
    }

    private PetSession Create(PetSpec spec, int lane)
    {
        var feed = open(spec);
        IScheduleSource? source = null;
        try
        {
            source = schedules(spec);
            var pet = new PetSession(spec, lane, feed, makeWindow, Space, Settings, source, clock);
            pet.Changed += Report;
            pet.DetailRequested += Reveal;
            return pet;
        }
        catch
        {
            source?.Dispose();
            feed.Dispose();
            throw;
        }
    }

    public void Configure(PetSpec[] specs, bool showViewer, bool startWalk, Roster? roster = null)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        if (specs.Length is < 1 or > MeetingSpace.MaxPets ||
            specs.Select(Settings.Identity).Distinct().Count() != specs.Length)
            throw new ArgumentException($"서로 다른 캐릭터를 1∼{MeetingSpace.MaxPets}명 선택하세요.");

        // Reserve every surviving lane before filling gaps. The original and its
        // stand-in share one lane until both are explicitly selected together.
        var previous = Pets;
        var kept = previous.Where(p => specs.Any(p.Spec.Matches)).ToList();
        var used = kept.Select(p => p.Lane).ToHashSet();
        int Vacant() => Enumerable.Range(0,MeetingSpace.MaxPets).First(lane => !used.Contains(lane));
        int parkedLane = -1;
        if (restingOriginal != null && specs.Any(restingOriginal.Spec.Matches))
        {
            parkedLane = used.Contains(restingOriginal.Lane) ? Vacant() : restingOriginal.Lane;
            used.Add(parkedLane);
            kept.Add(restingOriginal);
        }
        var slots = new List<PetSession>(specs.Length);
        try
        {
            foreach (var spec in specs)
            {
                var pet = kept.FirstOrDefault(p => p.Spec.Matches(spec)) ?? Create(spec,Vacant());
                slots.Add(pet);
                used.Add(pet.Lane);
            }
        }
        catch
        {
            foreach (var created in slots.Except(kept)) created.Dispose();
            throw;
        }

        switching = true;
        try
        {
            if (restingOriginal != null)
            {
                if (parkedLane < 0) restingOriginal.Dispose();
                else
                {
                    restingOriginal.SetWalk(previous[restingSlot].ResumeOriginal);
                    if (parkedLane != restingOriginal.Lane) restingOriginal.Actor.ChangeDetachedLane(parkedLane);
                    if (Current == previous[restingSlot] && !kept.Contains(Current)) Current = restingOriginal;
                }
                restingOriginal = null;
            }
            foreach (var removed in previous.Except(kept)) removed.Dispose();
            for (int i=0;i<slots.Count;i++)
            {
                var pet = slots[i];
                if (!kept.Contains(pet)) continue;
                pet.CancelOutfit();
                if(pet.Spec.Character is {} previousOwner && specs[i].Character is {} nextOwner &&
                   (previousOwner.Level!=nextOwner.Level || previousOwner.Job!=nextOwner.Job))
                    pet.CancelStories();
                pet.Spec = specs[i]; // Same credentials, possibly a newer level or job.
                if (pet.Spec.Character != null)
                {
                    pet.Homework.Reconnected();
                    pet.Actor.Home.Cancel();
                }
            }
            Pets = slots;
            if (!kept.Contains(Current)) Current = slots[0];
            RefreshPairs();
            if (showViewer || startWalk) Settings.Save();
            viewer = showViewer;
            foreach (var pet in Pets)
            {
                pet.StandIn=false;
                pet.BlockWalk(false);
                if (startWalk) pet.SetWalk(true);
                pet.View(viewer && pet == Current);
            }
        }
        finally { switching = false; }
        Presence.Bind(roster,specs);
        Report(Current);
    }

    private void RefreshPairs()
    {
        for (int i=0;i<Pets.Count;i++)
            for (int j=i+1;j<Pets.Count;j++) ApplyPair(Pets[i],Pets[j]);
    }

    private void ApplyPair(PetSession a, PetSession b)
    {
        // A live encounter decides its own reaction. Don't create or overwrite
        // a persistent relationship when assembling the group.
        if(Space.Plan.Automatic) return;
        var bond = Settings.Relation(a.ProfileId,b.ProfileId);
        var range = Settings.Distance(a.ProfileId,b.ProfileId);
        Space.SetPair(a.Lane,b.Lane,bond,range);
        if (Pets.Count == 2)
        {
            Space.Relationship = bond;
            Space.Range = range;
        }
    }

    // Keep the original session and its cached art. When the user switches
    // between selected characters, move the same substitute to the new lane.
    internal void Substitute(int slot, PetSpec? replacement)
    {
        var slots = Pets.ToArray();
        int focus = Array.IndexOf(slots,Current);
        var outgoing = restingOriginal == null ? null : slots[restingSlot];
        var next = replacement == null ? null :
            outgoing != null && outgoing.Spec.Matches(replacement) ? outgoing : Create(replacement,slots[slot].Lane);
        switching = true;
        try
        {
            if (restingOriginal != null)
            {
                restingOriginal.SetWalk(outgoing!.ResumeOriginal);
                if (outgoing == next) Park(outgoing);
                else outgoing.Dispose();
                slots[restingSlot] = restingOriginal;
                restingOriginal = null;
            }
            if (next != null)
            {
                restingOriginal = slots[slot];
                restingSlot = slot;
                Park(restingOriginal);
                if (next.Lane != restingOriginal.Lane) next.Actor.ChangeDetachedLane(restingOriginal.Lane);
                next.StandIn=true;
                slots[slot] = next;
            }
            Pets = slots;
            Current = slots[focus];
            RefreshPairs();
            if (next != null) next.SetWalk(restingOriginal!.WantsWalk);
            for (int i=0;i<slots.Length;i++)
            {
                var pet = slots[i];
                pet.BlockWalk(i==slot && next==null);
                pet.View(viewer && pet==Current);
            }
            Settings.Save();
        }
        finally { switching = false; }
    }

    private static void Park(PetSession pet)
    {
        pet.Detail(false);
        pet.View(false);
        pet.BlockWalk(true);
    }

    // Both present and future members of this space use the same reference.
    public void SetMotionFps(int fps)
    {
        Settings.MotionFps=fps;
        Space.MotionFps=fps;
    }

    private PetSession Member(int index)
    {
        if ((uint)index >= Pets.Count) throw new ArgumentOutOfRangeException(nameof(index));
        return Pets[index];
    }

    private (PetSession A,PetSession B) Pair(int first,int second)
    {
        if (first == second) throw new ArgumentException("서로 다른 두 캐릭터를 선택하세요.");
        return (Member(first),Member(second));
    }

    public Bond Relation(int first,int second)
    {
        var (a,b) = Pair(first,second);
        return Space.Plan.Automatic ? Settings.StoredRelation(a.ProfileId,b.ProfileId) :
            Settings.Relation(a.ProfileId,b.ProfileId);
    }

    public NoticeRange Distance(int first,int second)
    {
        var (a,b) = Pair(first,second);
        return Settings.Distance(a.ProfileId,b.ProfileId);
    }

    public void SetGlobalAppearance(int speed,int size,int homePercent,bool useFaceEmotes)
    {
        ObjectDisposedException.ThrowIf(disposed,this);
        Settings.SetGlobalAppearance(speed,size,homePercent,useFaceEmotes);
        Space.Plan.SetAppearance(homePercent,useFaceEmotes);
        void Apply(PetSession pet)
        {
            pet.Actor.SpeedPercent=speed;
            pet.Actor.SizePercent=size;
            pet.PrepareEmotes();
        }
        foreach (var pet in Pets) Apply(pet);
        // A parked player shares a lane with the replacement, not its actor.
        if (restingOriginal != null) Apply(restingOriginal);
        Settings.Save();
        if (Pets.Count>0) Report(Current);
    }

    public void SetAppearance(int index,int speed,int size)
    {
        if(!MotionV4.ValidSpeed(speed))throw new ArgumentOutOfRangeException(nameof(speed));
        if(!WalkTrack.ValidSize(size))throw new ArgumentOutOfRangeException(nameof(size));
        var pet=Member(index);
        if (Space.Plan.Automatic || Settings.HasGlobalAppearance)
        {
            SetGlobalAppearance(speed,size,Settings.HomePercent,Settings.UseFaceEmotes);
            return;
        }
        Settings.Speed(pet.ProfileId,speed);
        Settings.Size(pet.ProfileId,size);
        pet.Actor.SpeedPercent=speed;
        pet.Actor.SizePercent=size;
        Settings.Save();
        Report(pet);
    }

    public void SetPet(int index,Temper trait,int speed,int size,WalkOptions options)
    {
        var pet = Member(index);
        ValidatePet(trait,speed,size,options);
        ApplyPet(pet,trait,speed,size,options);
        Settings.Save();
        Report(pet);
    }

    private static void ValidatePet(Temper trait,int? speed,int? size,WalkOptions? options)
    {
        if (!Enum.IsDefined(trait) || speed.HasValue && !MotionV4.ValidSpeed(speed.Value) ||
            size.HasValue && !WalkTrack.ValidSize(size.Value) ||
            options.HasValue && !Stride.ValidFps(options.Value.FramesPerSecond))
            throw new ArgumentException("캐릭터의 산책 설정을 확인하세요.");
    }

    private void ApplyPet(PetSession pet,Temper trait,int? speed,int? size,WalkOptions? options)
    {
        Settings.Assign(pet.ProfileId,trait);
        pet.Actor.Trait = trait;
        if (options is { } walk)
        {
            Settings.Options(pet.ProfileId,walk);
            pet.Actor.Options = walk.Validated();
        }
        if (size is { } scale)
        {
            Settings.Size(pet.ProfileId,scale);
            pet.Actor.SizePercent = scale;
        }
        if (speed is { } rate)
        {
            Settings.Speed(pet.ProfileId,rate);
            pet.Actor.SpeedPercent = rate;
        }
    }

    public void SetPair(int first,int second,Bond bond,NoticeRange range)
    {
        var (a,b) = Pair(first,second);
        UpdatePair(a,b,bond,range);
        Settings.Save();
        Report(Current);
    }

    private void UpdatePair(PetSession a,PetSession b,Bond bond,NoticeRange? range)
    {
        if (range.HasValue && !Enum.IsDefined(range.Value)) throw new ArgumentOutOfRangeException(nameof(range));
        Settings.Assign(a.ProfileId,b.ProfileId,bond);
        if (range is { } distance) Settings.Distance(a.ProfileId,b.ProfileId,distance);
        ApplyPair(a,b);
    }

    public void SetSocial(Temper first, Temper second, Bond bond, int? speed1 = null, int? speed2 = null,
        int? size1 = null, int? size2 = null, WalkOptions? options1 = null, WalkOptions? options2 = null,
        NoticeRange? range = null, int firstIndex = 0, int secondIndex = 1)
    {
        // Validate both rows before committing either. A single-pet editor keeps
        // the legacy default indices and supplies no second row.
        ValidatePet(first,speed1,size1,options1);
        if (Pets.Count == 1 && firstIndex == 0 && secondIndex == 1)
            ApplyPet(Pets[0],first,speed1,size1,options1);
        else
        {
            var (a,b) = Pair(firstIndex,secondIndex);
            ValidatePet(second,speed2,size2,options2);
            UpdatePair(a,b,bond,range);
            ApplyPet(a,first,speed1,size1,options1);
            ApplyPet(b,second,speed2,size2,options2);
        }
        Settings.Save();
        Report(Current);
    }

    private void Report(PetSession pet)
    {
        if (!switching && pet!=restingOriginal) Changed?.Invoke(pet);
    }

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
        if (disposed) return;
        disposed = true;
        RegisterGallery(0);
        Presence.Dispose();
        restingOriginal?.Dispose();
        restingOriginal = null;
        DetailRequested = null;
        Changed = null;
        foreach (var pet in Pets) pet.Dispose();
        Pets = [];
        Current = null!;
    }
}
