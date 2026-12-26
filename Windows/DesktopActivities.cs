using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Windows;

namespace Avatar;

// These references live only for the current walk. Names, titles and pictures
// are neither needed nor retained to follow a window.
internal readonly record struct ActivityKey(nint Id,uint Owner);
internal readonly record struct ActivityWindow(CoverWindow Cover,DesktopArea Area);

internal interface IActivityWindows
{
    ActivityKey CaptureForeground();
    ActivityWindow? Probe(ActivityKey key);
    ActivityWindow? Probe(ActivityKey key,out bool replaced)
    {
        replaced=false;
        return Probe(key);
    }
    IReadOnlyList<CoverWindow> Inventory(double now);
    bool CompleteInventory => true;
    long LastObservation => 0;
}

// One binding per walking group, including when all six surfaces draw on the
// same clock tick. A temporary loss of geometry does not retarget the activity.
internal sealed class DesktopActivities
{
    private static readonly ConditionalWeakTable<ActivityPlan,DesktopActivities> groups=new();
    private ActivityKey captured, pinned;
    private bool capturedMaple;
    private long capturedAt;
    private ActivityPlan? binding;
    private DayMode mode;
    private double updated=double.NaN, composed=double.NaN;
    private long checkedAt;
    private IReadOnlyList<CoverWindow>? composedSource;
    private CoverWindow? target;
    private readonly List<CoverWindow> covers=new();

    internal static event Action<ActivityPlan>? HomeMoved;
    internal static event Action<ActivityPlan>? Chosen;

    // A settings panel only needs to switch from a corner to free placement
    // on the first movement. Later mouse samples must not rebind its controls.
    internal static void MoveHome(ActivityPlan plan,Point offset)
    {
        bool first=!plan.HomeOffset.HasValue;
        plan.SetHomeOffset(offset);
        if(first && plan.HomeOffset.HasValue)HomeMoved?.Invoke(plan);
    }

    // Our own non-gallery overlays and a transient empty foreground do not
    // promote a background app. A real desktop selection releases the pin.
    internal static ActivityKey SelectFocus(ActivityKey next,bool overlay,bool shell,ActivityKey livePrevious) =>
        next.Id==0 || overlay ? livePrevious : shell || next.Owner==0 ? default : next;

    internal static CoverWindow? ActiveCover(IReadOnlyList<CoverWindow> windows)
    {
        for(int i=0;i<windows.Count;i++)if(windows[i].Active)return windows[i];
        return null;
    }

    internal static Rect? ActiveFrame(IReadOnlyList<CoverWindow> windows,Rect work=default) =>
        FrameForWork(ActiveCover(windows),work);

    internal static Rect? FrameForWork(CoverWindow? active,Rect work)
    {
        if(active is not {} window)return null;
        // A maximized window may extend past its own display. On a
        // neighbour use its actual overhang or that display's own mask.
        if(work.Width>0 && work.Height>0 && window.LayerCount>1)
            for(int k=0;k<window.LayerCount;k++)
            {
                var layer=window.Layer(k);
                if(GameMask.Overlaps(layer.Bounds,work))return layer.Bounds;
            }
        return window.Mask;
    }

#if WINDOWS
    private WindowsSource? desktop;
    private WindowsSource Desktop => desktop ??= new WindowsSource();
    private readonly ActivityHome home=new();

    internal static Rect? Capture(ActivityPlan plan)
    {
        var activity=groups.GetOrCreateValue(plan);
        activity.Remember(activity.Desktop);
        return activity.Desktop.OpeningCover(MeetingSpace.Clock);
    }

    internal static void Capture(ActivityPlan plan,ActivityKey key,IReadOnlyList<CoverWindow> windows) =>
        groups.GetOrCreateValue(plan).Remember(key,windows);

    internal static bool TryChoose(ActivityPlan plan,DayMode mode,out string message,IActivityWindows? input=null)
    {
        var activity=groups.GetOrCreateValue(plan);
        // Selection must not consume the draw clock's click or foreground
        // sample. Reuse the menu's independent input source when available.
        return activity.Choose(plan,mode,input ?? activity.Desktop.ForInput(),MeetingSpace.Clock,out message);
    }

    internal static DesktopActivities? Update(ActivityPlan plan,Scene scene,double now)
    {
        if(scene.ActivitySource is not { } source)return null;
        var activity=groups.GetOrCreateValue(plan);
        activity.desktop=source;
        activity.Follow(plan,source,now);
        // A borderless game or player can have WS_POPUP. Do not mistake this
        // selected cover for the shell menu that temporarily stops movement.
        source.BindActivity(activity.target.HasValue ? activity.pinned : default,plan.Automatic && plan.Mode==DayMode.Free);
        return activity;
    }

    internal Rect[] DrawHome(Walker actor,DesktopArea floor,ScreenBlock block,
        IReadOnlyList<CoverWindow> windows,double now) =>
        home.Update(actor,floor,block,windows,now);

    internal static void CloseHome(ActivityPlan plan)
    {
        if(groups.TryGetValue(plan,out var activity))activity.home.Close(plan);
    }
#endif

    internal void Remember(IActivityWindows windows)
    {
        var key=windows.CaptureForeground();
        var live=Read(windows,key,false,out _);
        captured=live.HasValue ? key : default;
        capturedMaple=live?.Cover.Game==true;
        capturedAt=windows.LastObservation;
    }

    // A menu that failed to open must not replace a different pet's choice.
    // The caller commits the pre-menu snapshot only after opening succeeds.
    internal void Remember(ActivityKey key,IReadOnlyList<CoverWindow> windows)
    {
        captured=default;
        capturedMaple=false;
        foreach(var item in windows)
            if(item.Id==key.Id && item.Owner==key.Owner)
            {
                captured=key;
                capturedMaple=item.Game;
                capturedAt=item.Observed;
                break;
            }
    }

    private static ActivityWindow? Read(IActivityWindows source,ActivityKey key,bool maple,out bool replaced)
    {
        replaced=false;
        if(key.Id==0 || key.Owner==0 || source.Probe(key,out replaced) is not {} live ||
            live.Cover.Id!=key.Id) return null;
        replaced|=live.Cover.Owner!=0 && live.Cover.Owner!=key.Owner;
        if(replaced || live.Cover.Owner==0 || live.Area.Target!=key.Id ||
            !GameMask.Overlaps(live.Area.Work,live.Cover.Bounds) || maple && !live.Cover.Game) return null;
        return live;
    }

    private void EndPin()
    {
        binding?.EndTarget();
        binding=null;
        pinned=default;
        target=null;
        composedSource=null;
    }

    internal bool Choose(ActivityPlan plan,DayMode next,IActivityWindows source,double now,out string message)
    {
        message="";
        if(!Enum.IsDefined(next)) {message="활동을 다시 선택해 주세요.";return false;}
        ActivityWindow? pick=null;
        bool maple=next is DayMode.Boss or DayMode.Hunt;
        if(ActivityPlan.NeedsWindow(next))
        {
            // A change of Maple activity is not a request for a different
            // game window. Even an absent pin takes precedence over a sibling.
            bool switching=maple && mode is DayMode.Boss or DayMode.Hunt;
            bool ambiguous=false;
            if(!maple || switching || capturedMaple)
            {
                var key=switching ? pinned : captured;
                pick=Read(source,key,maple,out bool replaced);
                if(replaced && key==captured)captured=default;
                if(key==pinned && pinned.Id!=0 && !pick.HasValue)
                {
                    if(replaced)EndPin();
                    else
                    {
                        checkedAt=source.LastObservation;
                        composedSource=null;
                        target=null;
                        plan.UpdateTarget(null);
                    }
                }
            }
            else
            {
                var inventory=source.Inventory(now);
                ambiguous=!source.CompleteInventory;
                foreach(var entry in inventory)
                {
                    if(!entry.Game || Read(source,new(entry.Id,entry.Owner),true,out _) is not {} game)continue;
                    if(pick.HasValue) {ambiguous=true;break;}
                    pick=game;
                }
                if(ambiguous)pick=null;
            }
            if(!pick.HasValue)
            {
                message=switching ? "지정한 창을 다시 열거나 평소대로를 눌러 주세요." :
                    maple && (ambiguous || capturedMaple) ? "원하는 메이플스토리 창을 클릭한 뒤 펫을 다시 우클릭해 주세요." :
                    maple ? "메이플스토리 창을 먼저 열어 주세요." :
                    "사용할 창을 클릭한 뒤 펫을 다시 우클릭해 주세요.";
                return false;
            }
        }
        pinned=pick is {} window ? new(window.Cover.Id,window.Cover.Owner) : default;
        mode=next;
        binding=pick.HasValue ? plan : null;
        target=pick?.Cover;
        checkedAt=source.LastObservation;
        composedSource=null;
        covers.Clear();
        updated=composed=viewAt=double.NaN;
        plan.Choose(next,pick?.Area,now);
        captured=default;
        capturedMaple=false;
        Chosen?.Invoke(plan);
        return true;
    }

    internal void Follow(ActivityPlan plan,IActivityWindows source,double now)
    {
        if(pinned.Id==0 || now==updated)return;
        updated=now;
        if(plan.Mode!=mode) {binding=null;EndPin();return;}
        var live=Read(source,pinned,mode is DayMode.Boss or DayMode.Hunt,out bool replaced);
        checkedAt=source.LastObservation;
        composedSource=null;
        if(replaced) {EndPin();return;}
        target=live?.Cover;
        plan.UpdateTarget(live?.Area);
    }

    private double viewAt=double.NaN;
    // Observe the raw stack once for all walkers. A target appended later
    // for input protection has no trustworthy position in this Z order.
    internal void ObserveTarget(ActivityPlan plan,IReadOnlyList<CoverWindow> windows,bool ordered,double now)
    {
        if(now==viewAt || plan.Mode is not (DayMode.Video or DayMode.Game))return;
        viewAt=now;
        if(ordered && plan.Target is {} area && pinned.Id!=0 && pinned.Id==area.Target)
        {
            Span<Rect> cuts=stackalloc Rect[WindowBand.MaxSurfaces];
            int count=0;
            for(int i=0;i<windows.Count;i++)
            {
                var item=windows[i];
                if(item.Id==pinned.Id)
                {
                    if(item.Owner!=pinned.Owner || item.Bounds!=area.Frame)break;
                    plan.SetTargetCovers(cuts[..count]);
                    return;
                }
                var cut=Rect.Intersect(area.Frame,item.Bounds);
                if(cut.Width<=0 || cut.Height<=0)continue;
                if(count==cuts.Length)break;
                cuts[count++]=cut;
            }
        }
        plan.ClearTargetCovers();
    }

    // Use the ordinary exclusion path for both drawing and input. Do not
    // mutate the OS snapshot or any saved climbing preferences. A fast restore
    // can precede the next inventory scan, so include a live target explicitly.
    internal IReadOnlyList<CoverWindow> WithTarget(IReadOnlyList<CoverWindow> windows,double now)
    {
        // A foreground captured for an open menu can be recycled before
        // the click, even while no activity is pinned. No extra OS queries.
        if(captured.Id!=0)
            for(int i=0;i<windows.Count;i++)
            {
                var item=windows[i];
                if(item.Id!=captured.Id)continue;
                if(item.Observed>capturedAt && item.Owner!=0 && item.Owner!=captured.Owner)
                    captured=default; // Keep capturedMaple to prevent sibling fallback.
                break;
            }
        if(pinned.Id==0)return windows;
        if(composed==now && ReferenceEquals(windows,composedSource))return covers;
        composed=now;
        composedSource=windows;
        covers.Clear();
        bool included=false;
        for(int i=0;i<windows.Count;i++)
        {
            var entry=windows[i];
            if(entry.Id!=pinned.Id) covers.Add(entry);
            else if(entry.Owner!=pinned.Owner)
            {
                if(entry.Owner!=0 && entry.Observed>checkedAt) {EndPin();return windows;}
                covers.Add(entry);
            }
            else if(entry.Observed>checkedAt || target.HasValue)
            {
                // A fresh button-down snapshot can be newer than this tick's
                // target probe. Keep the complete record from the later read.
                var latest=entry.Observed>checkedAt ? entry : target.GetValueOrDefault();
                covers.Add(latest with { Excluded=true,Active=entry.Active || latest.Active });
                included=true;
            }
            // Loss of an activity binding cannot weaken a separate mandatory
            // rule. The native inventory refreshes these entries every frame.
            else if(entry.Game || entry.Priority) covers.Add(entry);
        }
        if(!included && target is {} restored)covers.Add(restored with { Excluded=true });
        return covers;
    }
}
