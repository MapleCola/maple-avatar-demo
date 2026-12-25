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
    IReadOnlyList<CoverWindow> Inventory(double now);
}

// One binding per walking group, including when all six surfaces draw on the
// same clock tick. A temporary loss of geometry does not retarget the activity.
internal sealed class DesktopActivities
{
    private static readonly ConditionalWeakTable<ActivityPlan,DesktopActivities> groups=new();
    private ActivityKey captured, pinned;
    private DayMode mode;
    private double updated=double.NaN, composed=double.NaN;
    private CoverWindow? target;
    private readonly List<CoverWindow> covers=new();

    internal static event Action<ActivityPlan>? HomeMoved;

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

    internal static Rect? ActiveFrame(IReadOnlyList<CoverWindow> windows)
    {
        for(int i=0;i<windows.Count;i++)if(windows[i].Active)return windows[i].Mask;
        return null;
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

    internal static bool TryChoose(ActivityPlan plan,DayMode mode,out string message)
    {
        var activity=groups.GetOrCreateValue(plan);
        return activity.Choose(plan,mode,activity.Desktop,MeetingSpace.Clock,out message);
    }

    internal static DesktopActivities? Update(ActivityPlan plan,Scene scene,double now)
    {
        if(scene.ActivitySource is not { } source)return null;
        var activity=groups.GetOrCreateValue(plan);
        activity.desktop=source;
        activity.Follow(plan,source,now);
        // A borderless game or player can have WS_POPUP. Do not mistake this
        // selected cover for the shell menu that temporarily stops movement.
        source.BindActivity(activity.target.HasValue ? activity.pinned : default);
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

    internal void Remember(IActivityWindows windows) => captured=windows.CaptureForeground();

    private static ActivityWindow? Read(IActivityWindows source,ActivityKey key,bool maple)
    {
        if(key.Id==0 || key.Owner==0 || source.Probe(key) is not {} live ||
            live.Cover.Id!=key.Id || live.Cover.Owner!=key.Owner || live.Area.Target!=key.Id ||
            !GameMask.Overlaps(live.Area.Work,live.Cover.Bounds) || maple && !live.Cover.Game) return null;
        return live;
    }

    internal bool Choose(ActivityPlan plan,DayMode next,IActivityWindows source,double now,out string message)
    {
        message="";
        if(!Enum.IsDefined(next)) {message="활동을 다시 선택해 주세요.";return false;}
        ActivityWindow? pick=null;
        bool maple=next is DayMode.Boss or DayMode.Hunt;
        if(ActivityPlan.NeedsWindow(next))
        {
            // Resolve the external foreground captured before the menu became
            // active. Only Maple-specific modes can search for another window.
            if(!maple)pick=Read(source,captured,false);
            else
            {
                foreach(var entry in source.Inventory(now))
                {
                    if(!entry.Game)continue;
                    pick=Read(source,new(entry.Id,entry.Owner),true);
                    if(pick.HasValue)break;
                }
            }
            if(!pick.HasValue)
            {
                message=maple ? "메이플스토리 창을 먼저 열어 주세요." :
                    "사용할 창을 클릭한 뒤 펫을 다시 우클릭해 주세요.";
                return false;
            }
        }
        pinned=pick is {} window ? new(window.Cover.Id,window.Cover.Owner) : default;
        mode=next;
        target=pick?.Cover;
        covers.Clear();
        updated=composed=double.NaN;
        plan.Choose(next,pick?.Area,now);
        return true;
    }

    internal void Follow(ActivityPlan plan,IActivityWindows source,double now)
    {
        if(pinned.Id==0 || now==updated)return;
        updated=now;
        if(plan.Mode!=mode) {pinned=default;target=null;return;}
        var live=Read(source,pinned,mode is DayMode.Boss or DayMode.Hunt);
        target=live?.Cover;
        plan.UpdateTarget(live?.Area);
    }

    // Use the ordinary exclusion path for both drawing and input. Do not
    // mutate the OS snapshot or any saved climbing preferences. A fast restore
    // can precede the next inventory scan, so include a live target explicitly.
    internal IReadOnlyList<CoverWindow> WithTarget(IReadOnlyList<CoverWindow> windows,double now)
    {
        if(pinned.Id==0)return windows;
        if(composed==now)return covers;
        composed=now;
        covers.Clear();
        bool included=false;
        for(int i=0;i<windows.Count;i++)
        {
            var entry=windows[i];
            if(entry.Id!=pinned.Id || entry.Owner!=pinned.Owner) covers.Add(entry);
            else if(target is {} live)
            {
                covers.Add(live with { Excluded=true,Active=entry.Active });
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
