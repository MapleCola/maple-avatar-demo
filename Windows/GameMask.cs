using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

// Physical desktop coordinates, in front-to-back order. The taskbar, Dock or
// work area is not a common origin when displays have different scales.
internal readonly record struct GameLayer(Rect Bounds, bool Game, bool Priority=false);

// Only the per-window choice is tied to a specific owner. A new window
// reusing a handle must still inherit its own application rule.
internal readonly record struct CoverPolicy(bool Game,bool Excluded)
{
    public bool Blocks(bool blockGame) => Excluded || Game && blockGame;
    public CoverPolicy ForOwner(uint owner,uint selectedOwner) =>
        owner!=0 && owner==selectedOwner ? this with {Excluded=true} : this;
    // A genuinely focused app may use a custom title bar, WS_POPUP or a
    // per-pixel layered surface. Protect its DWM bounds conservatively.
    public static bool CanFocus(int style,int extended) =>
        (style&0x40000000)==0 && (extended&0x08000000)==0;

    // LWA_ALPHA is uniform. A colour key or per-pixel transparency gives us
    // no evidence that the whole rectangle belongs to a visible app.
    public bool AcceptLayer(bool global,byte alpha,uint flags,out bool needsFullWindow,bool active=false)
    {
        needsFullWindow=false;
        bool uniform=global && (flags&2)!=0;
        if (uniform && alpha<11) return false;
        if (Game || Excluded || active) return true;
        if (!global || (flags&1)!=0) return false;
        needsFullWindow=uniform && alpha<255;
        return true;
    }
}

// A cover may hide another window without itself being a walking surface or
// an eligible event (for example a maximized window with no way around it).
internal readonly record struct CoverWindow(nint Id,uint Owner,Rect Bounds,bool Game=false,bool Ordinary=true,
    bool Maximized=false,bool Excluded=false,Rect Monitor=default,bool Active=false)
{
    // One serial for the current process, including independent menu scans.
    internal long Observed {get;init;}
    public bool Priority => Maximized || Excluded || Active;
    public Rect Mask => Maximized && Monitor.Width>0 && Monitor.Height>0 ? Monitor : Bounds;

    // Keep a single owner, depth and history for the HWND. Expand only its
    // masks. The original bounds still occlude rear games on another screen,
    // and the taskbar there belongs to this window only if it fills that work area.
    internal Rect[]? AdditionalMonitors {get;init;}
    internal CoverWindow OnDisplay(Rect work,Rect display,bool zoomed)
    {
        if (!FillsDisplay(Bounds,work,display,zoomed)) return this;
        if (!Maximized) return this with {Maximized=true,Monitor=display};
        if (Monitor==display || AdditionalMonitors is {} more && Array.IndexOf(more,display)>=0) return this;
        return this with {AdditionalMonitors=AdditionalMonitors==null?[display]:[..AdditionalMonitors,display]};
    }
    private bool Spanning => Maximized && Monitor.Width>0 && Monitor.Height>0 && !Monitor.Contains(Bounds);
    internal int LayerCount => 1+(Maximized ? AdditionalMonitors?.Length ?? 0 : 0)+(Spanning?1:0);
    internal GameLayer Layer(int index,bool behind=false)
    {
        if (index==0) return new(Mask,Game || Priority || behind,Priority);
        if (AdditionalMonitors is {} more && index<=more.Length) return new(more[index-1],true,true);
        return new(Bounds,Game || Excluded || Active || behind,Excluded || Active);
    }

    // Work may end before a side or bottom taskbar. Once a window owns
    // the whole work area its mask includes that display's taskbar too.
    public static bool FillsDisplay(Rect frame,Rect work,Rect monitor,bool zoomed) =>
        GameMask.Overlaps(frame,monitor) && (zoomed || frame.Contains(monitor) ||
        work.Width>0 && work.Height>0 && monitor.Contains(work) && frame.Contains(work));
}

// Extreme body edges at the two ends of the current walking corridor.
internal readonly record struct PassageRoom(double Left,double Right)
{
    public bool HasExit(Rect frame) => frame.Left>=Left || frame.Right<=Right;
}

// A button held while entering the desktop is not a fresh click. Only ask for
// a target on a rising edge, never save the pointer position or input history.
internal sealed class WindowPress
{
    private bool downPreviously=true;
    public bool Began(bool down)
    {
        bool began=down && !downPreviously;
        downPreviously=down;
        return began;
    }
}

// One instance per walking surface. The same foreground event can cover two
// pets, and each has to clear its own silhouette before walking in front again.
internal sealed class WindowPassage
{
    private Dictionary<(nint Id,uint Owner),(Rect Bounds,bool Behind,int Depth)> previous=new(), current=new();
    private readonly List<GameLayer> layers=new();
    private readonly List<Rect> exposure=new();
    private Rect[] cuts=[];
    // Context menus still use the ordinary protected regions. The room and
    // its occupants are lower than all apps, not a new desktop-wide rule.
    internal Rect[] MenuCuts => cuts;
    private Rect lastInk=Rect.Empty;
    private nint front;
    private bool initialized;
    public bool Passing { get; private set; }
    public bool OverlapsBody { get; private set; }
    public bool CoversBody { get; private set; }
    public nint PartialCover { get; private set; }

    public Rect[] Update(IReadOnlyList<CoverWindow> windows,nint foreground,Rect ink,nint support=0,bool held=false,
        nint clicked=0,PassageRoom? room=null,bool behindWithoutExit=true,Rect[]? indoorCuts=null,
        bool onSupport=true)
    {
        bool changed=false, any=false;
        int used=0;
        nint candidate=0;
        bool multiple=false;
        bool reachedSupport=false;
        Passing=false;
        current.Clear();
        for (int i=0;i<windows.Count;i++)
        {
            var window=windows[i];
            // The pet stands above its physical support in this front-to-back
            // list. Only earlier ordinary windows may cover it. Keep every
            // layer for game visibility and always refresh the passage history.
            if(onSupport && support!=0 && window.Id==support)reachedSupport=true;
            var key=(window.Id,window.Owner);
            bool known=previous.TryGetValue(key,out var old);
            bool behind=false;
            // Track an ordinary pass independently so a change of focus
            // mid-crossing does not pop the pet in front of the old window.
            if (!reachedSupport && indoorCuts==null && !held && window.Ordinary && !window.Game &&
                !window.Maximized && !window.Excluded && window.Id!=0 &&
                window.Id!=support && GameMask.Overlaps(window.Bounds,ink))
            {
                if (room?.HasExit(window.Bounds)==false)
                {
                    // A walker cannot clear this window on either side. Apply
                    // the user's choice even at startup and while it is open.
                    behind=behindWithoutExit && (old.Behind ||
                        HasVisibleOverlap(windows,i,Rect.Intersect(ink,window.Bounds)));
                }
                else if (initialized)
                {
                    // Compare both rectangles against the *same* prior footprint.
                    // Walking into an unchanged window must not arm a second pass.
                    var overlap=Rect.Intersect(lastInk,window.Bounds);
                    bool moved=known && old.Bounds!=window.Bounds &&
                        overlap.Width>0 && overlap.Height>0 && !old.Bounds.Contains(overlap);
                    bool promoted=foreground==window.Id && front!=foreground ||
                        known && old.Depth>0 && OvertookWindow(windows,i,old.Depth);
                    behind=old.Behind || (!known || promoted || moved || window.Id==clicked) &&
                        HasVisibleOverlap(windows,i,Rect.Intersect(ink,window.Bounds));
                }
            }
            current[key]=(window.Bounds,behind,i);
            if (behind)
            {
                multiple|=candidate!=0;
                candidate=window.Id;
            }
            Passing|=behind;
            int count=window.LayerCount;
            for (int k=0;k<count;k++)
            {
                var layer=window.Layer(k,behind);
                if ((window.Game || layer.Priority) && GameMask.Overlaps(layer.Bounds,ink)) multiple=true;
                any|=layer.Game;
                if (used>=layers.Count) {changed=true;layers.Add(layer);}
                else if (layers[used]!=layer) {changed=true;layers[used]=layer;}
                used++;
            }
        }
        if (layers.Count>used) {changed=true;layers.RemoveRange(used,layers.Count-used);}
        if (!any) cuts=[];
        else if (changed) cuts=GameMask.Visible(layers);
        var effective=indoorCuts ?? cuts;
        ClassifyBody(ink,effective);
        PartialCover=indoorCuts==null && OverlapsBody && !CoversBody && !multiple ? candidate : 0;
        (previous,current)=(current,previous);
        // GetForegroundWindow may report a transient zero during activation.
        if (foreground!=0) front=foreground;
        initialized=true;
        lastInk=ink;
        return effective;
    }

    private void ClassifyBody(Rect ink,Rect[] cuts)
    {
        OverlapsBody=CoversBody=false;
        foreach (var cut in cuts)
        {
            if (!GameMask.Overlaps(cut,ink)) continue;
            if (cut.Contains(ink))
            {
                OverlapsBody=CoversBody=true;
                return;
            }
            if (!OverlapsBody)
            {
                OverlapsBody=true;
                if (cuts.Length==1) return;
                exposure.Clear();
                exposure.Add(ink);
            }
            // Adjacent windows may cover the whole body together. Disable
            // input for the HWND only when no strip remains between them.
            GameMask.Subtract(exposure,0,cut);
            if (exposure.Count==0) { CoversBody=true; return; }
        }
    }

    // Z can change independently of keyboard focus. A closed neighbour also
    // changes the index, so require an actual inversion between two live IDs.
    private bool OvertookWindow(IReadOnlyList<CoverWindow> windows,int index,int oldDepth)
    {
        for (int i=index+1;i<windows.Count;i++)
        {
            var other=windows[i];
            if ((other.Game || other.Ordinary) &&
                previous.TryGetValue((other.Id,other.Owner),out var prior) && prior.Depth<oldDepth) return true;
        }
        return false;
    }

    private bool HasVisibleOverlap(IReadOnlyList<CoverWindow> windows,int index,Rect overlap)
    {
        // A new or moving window entirely under another app has never passed
        // in front of this pet. Do not leave a latent crossing on its behalf.
        exposure.Clear();
        exposure.Add(overlap);
        for (int i=0;i<index && exposure.Count>0;i++)
            if (GameMask.Overlaps(windows[i].Bounds,overlap))
                GameMask.Subtract(exposure,0,windows[i].Bounds);
        return exposure.Count!=0;
    }
}

internal static class GameMask
{
    public static bool Overlaps(Rect a,Rect b) => a.Width>0 && a.Height>0 && b.Width>0 && b.Height>0 &&
        a.Left<b.Right && a.Right>b.Left && a.Top<b.Bottom && a.Bottom>b.Top;

    private static bool Valid(Rect r) => r.Width>0 && r.Height>0 &&
        double.IsFinite(r.Left) && double.IsFinite(r.Top) &&
        double.IsFinite(r.Right) && double.IsFinite(r.Bottom);

    // Fresh input does not arm a transient crossing. Expand the same layers
    // as WindowPassage and preserve physical, half-open global coordinates.
    internal static Rect[] Protected(IReadOnlyList<CoverWindow> windows)
    {
        var layers=new List<GameLayer>(windows.Count);
        for (int i=0;i<windows.Count;i++)
        {
            var window=windows[i];
            int count=window.LayerCount;
            for(int k=0;k<count;k++) layers.Add(window.Layer(k));
        }
        return Visible(layers);
    }

    // A window in front of MapleStory keeps its ordinary behaviour. Remove
    // those rectangles from each game's bounds, including other game windows
    // already processed, so a pixel is never cut twice.
    public static Rect[] Visible(IReadOnlyList<GameLayer> frontToBack)
    {
        var result=new List<Rect>();
        for (int i=0; i<frontToBack.Count; i++)
        {
            var layer=frontToBack[i];
            if (!layer.Game || !Valid(layer.Bounds)) continue;
            int first=result.Count;
            result.Add(layer.Bounds);
            // Focus, explicit exclusions and maximized monitors are always in
            // front of the pet, even beneath a smaller foreground window.
            // Keep native Z order within each group and avoid duplicate cuts.
            for (int j=0; j<frontToBack.Count && result.Count>first; j++)
            {
                var other=frontToBack[j];
                if (other.Priority==layer.Priority ? j>=i : !other.Priority) continue;
                var cover=other.Bounds;
                if (!Valid(cover) || !cover.IntersectsWith(layer.Bounds)) continue;
                Subtract(result,first,cover);
            }
        }
        return result.ToArray();
    }

    internal static void Subtract(List<Rect> rectangles,int first,Rect cover)
    {
        for (int k=rectangles.Count-1;k>=first;k--)
        {
            var r=rectangles[k];
            var cut=Rect.Intersect(r,cover);
            if (!Valid(cut)) continue;
            rectangles[k]=rectangles[^1];
            rectangles.RemoveAt(rectangles.Count-1);
            if (cut.Top>r.Top) rectangles.Add(new(r.Left,r.Top,r.Width,cut.Top-r.Top));
            if (cut.Bottom<r.Bottom) rectangles.Add(new(r.Left,cut.Bottom,r.Width,r.Bottom-cut.Bottom));
            if (cut.Left>r.Left) rectangles.Add(new(r.Left,cut.Top,cut.Left-r.Left,cut.Height));
            if (cut.Right<r.Right) rectangles.Add(new(cut.Right,cut.Top,r.Right-cut.Right,cut.Height));
        }
    }

    public static Rect Local(Rect cut,Rect host,double dpi)
    {
        if (!Valid(cut) || !Valid(host) || !double.IsFinite(dpi) || dpi<=0) return Rect.Empty;
        var r=Rect.Intersect(cut,host);
        return !Valid(r) ? Rect.Empty : new Rect((r.Left-host.Left)/dpi,(r.Top-host.Top)/dpi,r.Width/dpi,r.Height/dpi);
    }

    public static bool Covers(IReadOnlyList<Rect> cuts,Point pointer)
    {
        for (int i=0; i<cuts.Count; i++)
        {
            var r=cuts[i];
            if (pointer.X>=r.Left && pointer.X<r.Right && pointer.Y>=r.Top && pointer.Y<r.Bottom) return true;
        }
        return false;
    }

    public static bool PassThrough(IReadOnlyList<Rect> cuts, Point pointer, bool captured) =>
        !captured && Covers(cuts,pointer);
}
