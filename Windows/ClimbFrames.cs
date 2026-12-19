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
    public bool Enabled(bool rope) => !blocked && Usable(Air) &&
        Usable(library.Groups[rope?9:8][0]) && Usable(library.Groups[rope?9:8][1]);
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
        if(!Ready) return null;
        var first=Frame(0)!;
        var second=Frame(1)!;
        if(first.Fingerprint==second.Fingerprint) return null;
        foreach(var slot in library.WalkSlots)
            if(slot.Frame!=null && (slot.Frame.Fingerprint==first.Fingerprint ||
                slot.Frame.Fingerprint==second.Fingerprint || slot.Frame.Fingerprint==Jump!.Fingerprint))
                return null;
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
