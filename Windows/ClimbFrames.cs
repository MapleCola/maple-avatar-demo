using System;

namespace Avatar;

// These are ordinary library slots. Only the selected pair and shared A06 can
// become pending for a walker, never a private copy of the viewer's images.
internal sealed class ClimbFrames(Library library)
{
    private int motion;
    private bool blocked;
    private Slot Air => library.Groups[6][0];
    public Frame? Jump => Air.Frame;
    public bool Active => motion!=0;
    private static bool Usable(Slot s) => s.Error==null && s.Frame?.Walkable!=false;
    public bool Loaded(bool rope)
    {
        var slots=library.Groups[rope?9:8];
        return Jump!=null && slots[0].Frame!=null && slots[1].Frame!=null;
    }
    public bool Enabled(bool rope)
    {
        var slots=library.Groups[rope?9:8];
        if (!Usable(Air) || !Usable(slots[0]) || !Usable(slots[1])) return false;
        // A transient request failure must not start another request loop. A
        // different, already cached family remains usable without network access.
        if (!Loaded(rope)) return !blocked;
        var first=slots[0].Frame!;
        var second=slots[1].Frame!;
        if(first.Fingerprint==second.Fingerprint) return false;
        foreach(int id in WalkIds)
            foreach(var slot in library.Groups[id])
                if(slot.Frame is { } f && (f.Fingerprint==first.Fingerprint ||
                    f.Fingerprint==second.Fingerprint || f.Fingerprint==Jump!.Fingerprint))
                    return false;
        return true;
    }
    private static readonly int[] WalkIds=[0,2];
    public void Request(bool rope)
    {
        int id = rope ? 9 : 8;
        if (motion==id) return;
        Release();
        motion=id;
    }
    public Slot? Next
    {
        get
        {
            if (!Active || !Enabled(motion==9)) return null;
            if (Air.Pending) return Air;
            foreach (var slot in library.Groups[motion])
                if (slot.Pending) return slot;
            return null;
        }
    }
    public bool Ready => Active && Enabled(motion==9) && Air.Frame?.Walkable==true &&
        Frame(0)?.Walkable==true && Frame(1)?.Walkable==true;

    // A service can send a valid PNG containing the default standing pose.
    // Also allow for equipment outside the normal walking envelope.
    public FrameRoute? Fit(FrameRoute route,double scale)
    {
        if(!Loaded(route.Rope) || !Enabled(route.Rope)) return null;
        var slots=library.Groups[route.Rope?9:8];
        var first=slots[0].Frame!;
        var second=slots[1].Frame!;
        var work=route.Area.Work;
        double high=work.Top+4*route.Area.Dpi;
        bool FitsWidth(Frame frame)
        {
            var b=frame.Bounds;
            double radius=Math.Ceiling(Math.Max(150-b.X,b.X+b.Width-150)*scale);
            return Math.Min(route.X,route.LandX)-radius>=work.Left &&
                Math.Max(route.X,route.LandX)+radius<=work.Right;
        }
        if(!FitsWidth(first) || !FitsWidth(second) || !FitsWidth(Jump!)) return null;
        double minimum=high+Math.Ceiling((200-Math.Min(first.Bounds.Y,second.Bounds.Y))*scale);
        double jump=high+Math.Ceiling((200-Jump!.Bounds.Y)*scale);
        if(route.Start-route.Grab<jump) return null;
        if(route.Exit is { } g && (g.Y-10*route.Scale<jump || route.Top<minimum))
            route=route with {Exit=null,LandX=route.X};
        double top=Math.Max(minimum,route.Top);
        if (route.Start-top<80*route.Scale || top+28*route.Scale>route.Area.Frame.Bottom) return null;
        return route with {Top=top};
    }
    public Frame? Frame(int index) => Active ? library.Groups[motion][index].Frame : null;
    public void Fail() => blocked=true;
    public void Retry() => blocked=false;
    public void Release()
    {
        if (!Active) return;
        foreach (var slot in library.Groups[motion]) slot.Frame?.ReleaseImage();
        Air.Frame?.ReleaseImage();
        motion=0;
    }
}
