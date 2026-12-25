using System;
using System.Windows;

namespace Avatar;

// Choosing an activity is a request to the whole walking group. Native
// adapters retain the window owner and only pass live, anonymous geometry.
internal enum DayMode { Free, Game, Video, Work, Boss, Hunt, Rest }

internal sealed class ActivityPlan
{
    public DayMode Mode {get; private set;}
    public double Since {get; private set;}
    public int Revision {get; private set;}
    public DesktopArea? Target {get; private set;}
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
    public bool Automatic {get; set;}
    public static bool NeedsWindow(DayMode mode) =>
        mode is DayMode.Game or DayMode.Video or DayMode.Boss or DayMode.Hunt;

    public void Choose(DayMode mode,DesktopArea? target,double now)
    {
        if(!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if(!double.IsFinite(now) || now<0) throw new ArgumentOutOfRangeException(nameof(now));
        if(!NeedsWindow(mode)) target=null;
        if(mode==Mode && Target?.Target==target?.Target) {UpdateTarget(target);return;}
        Mode=mode;
        Since=now;
        Target=target;
        Revision++;
    }
    public void UpdateTarget(DesktopArea? target)
    {
        if(!NeedsWindow(Mode)) return;
        if(Target?.Target!=target?.Target) Revision++;
        Target=target;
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
        DayMode.Work or DayMode.Video => true,
        // The audience drifts home individually. Callback order is immaterial.
        DayMode.Rest => now-Since>=4+(lane*5%MeetingSpace.MaxPets)*1.2,
        _ => false
    };
    public bool StayOnFloor => Mode is DayMode.Work or DayMode.Video or DayMode.Rest;
    public bool Protects(nint window) => window!=0 && Target?.Target==window;
}

internal sealed partial class MeetingSpace
{
    public ActivityPlan Plan {get;}=new();
}
