using System;
using System.Windows;

namespace Avatar;

// Choosing an activity is a request to the whole walking group. Native
// adapters retain the window owner and only pass live, anonymous geometry.
internal enum DayMode { Free, Game, Video, Work, Boss, Hunt, Rest }

internal sealed partial class ActivityPlan
{
    public DayMode Mode {get; private set;}
    public double Since {get; private set;}
    public int Revision {get; private set;}
    // A missed scan changes where we may walk, not what the user chose.
    // Keep the last window ID across that gap. The owner stays native.
    internal int IntentRevision {get; private set;}
    private nint selectedId;
    public DesktopArea? Target {get; private set;}
    internal MeetingSpace? HomeGroup {get; init;}
    public int HomeSide {get; private set;}=1;
    public bool HomeVisible {get; private set;}=true;
    public int HomePercent {get; private set;}=100;
    public bool UseFaceEmotes {get; private set;}
    // Fractions of the spare width/height, independent of monitor origin,
    // DPI and the current size of the house. Null follows the chosen corner.
    public Point? HomeOffset {get; private set;}
    public void SetHomeOffset(Point? offset)
    {
        if(offset is {} p && (!(p.X>=0 && p.X<=1) || !(p.Y>=0 && p.Y<=1)))
            throw new ArgumentOutOfRangeException(nameof(offset));
        HomeOffset=offset;
    }
    public void SetAppearance(int homePercent,bool useFaceEmotes)
    {
        if(!HomeRoom.ValidPercent(homePercent))throw new ArgumentOutOfRangeException(nameof(homePercent));
        // Moving the room or toggling a face never restarts the activity clock.
        HomePercent=homePercent;
        UseFaceEmotes=useFaceEmotes;
    }
    // The native panel lives on exactly one monitor. A missing panel must
    // not create invisible benches on every floor. A standalone simulation
    // can leave this unspecified to use the supplied floor.
    internal Rect? HomeScreen {get; set;}
    // A host voting from the last drawn floors can stage a replacement.
    // The current room remains authoritative until that host publishes it.
    internal DesktopArea? HomeFloorHint {get;set;}
    internal DesktopArea HomeVote(DesktopArea floor) =>
        HomeFloorHint is {} hint && HomeScreen==floor.Work && hint.Work!=floor.Work ? hint:floor;
    public bool Automatic {get; set;}
    public static bool NeedsWindow(DayMode mode) =>
        mode is DayMode.Game or DayMode.Video or DayMode.Boss or DayMode.Hunt;

    public void Choose(DayMode mode,DesktopArea? target,double now)
    {
        if(!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if(!double.IsFinite(now) || now<0) throw new ArgumentOutOfRangeException(nameof(now));
        if(!NeedsWindow(mode)) target=null;
        IntentRevision++;
        selectedId=target?.Target ?? 0;
        if(mode==Mode && Target?.Target==target?.Target) {UpdateTarget(target);return;}
        ClearTargetCovers();
        Mode=mode;
        Since=now;
        Target=target;
        Revision++;
    }
    public void UpdateTarget(DesktopArea? target)
    {
        if(!NeedsWindow(Mode)) return;
        if(target is {Target:not 0} live)
        {
            if(selectedId!=0 && selectedId!=live.Target) IntentRevision++;
            selectedId=live.Target;
        }
        if(Target!=target) ClearTargetCovers();
        if(Target?.Target!=target?.Target) Revision++;
        Target=target;
    }
    internal void EndTarget()
    {
        // An owner change can arrive while the old window is already absent.
        if(selectedId==0)return;
        selectedId=0;
        IntentRevision++;
        UpdateTarget(null);
    }
    public void SetHome(int side,bool visible)
    {
        if(side is not (-1 or 1)) throw new ArgumentOutOfRangeException(nameof(side));
        if(side==HomeSide && visible==HomeVisible) return;
        HomeSide=side;
        HomeVisible=visible;
        if(Mode is DayMode.Rest or DayMode.Work) Revision++;
    }
    public bool Gathering(double now,int lane) => Mode switch
    {
        DayMode.Work => true,
        DayMode.Video => !Automatic || Target.HasValue && coverCount<0,
        // Automatic rest closes new greetings immediately. Only the
        // legacy coordinated walk retains the staggered trip home.
        DayMode.Rest when Automatic => true,
        DayMode.Rest => now-Since>=4+(lane*5%MeetingSpace.MaxPets)*1.2,
        _ => false
    };
    public bool StayOnFloor => Mode is DayMode.Work or DayMode.Video or DayMode.Rest;
    public bool Protects(nint window) => window!=0 && Target?.Target==window;
}

internal sealed partial class MeetingSpace
{
    private ActivityPlan? activityPlan;
    public ActivityPlan Plan=>activityPlan??=new(){HomeGroup=this};
}
