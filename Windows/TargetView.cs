using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal sealed partial class ActivityPlan
{
    // Rectangles come from the existing, ordered inventory. The mask used
    // for input may be larger, and must never be used to judge visibility.
    private readonly List<Rect> exposed=new();
    private Rect[] previousCovers=[];
    private int coverCount=-1;
    internal void ClearTargetCovers()
    {
        coverCount=-1;
        exposed.Clear();
    }

    internal void SetTargetCovers(ReadOnlySpan<Rect> covers)
    {
        if(Target is not {Target:not 0,Frame.Width:>0,Frame.Height:>0} target ||
           Mode is not (DayMode.Video or DayMode.Game))
        {
            ClearTargetCovers();
            return;
        }
        // On Windows several draws can share the same ordered inventory.
        // Don't recut the target or allocate for unchanged geometry.
        if(coverCount==covers.Length)
        {
            int i=0;
            while(i<coverCount && covers[i]==previousCovers[i])i++;
            if(i==coverCount)return;
        }
        if(previousCovers.Length<covers.Length)previousCovers=new Rect[covers.Length];
        coverCount=covers.Length;
        covers.CopyTo(previousCovers);
        exposed.Clear();
        exposed.Add(target.Frame);
        foreach(var cover in covers)
        {
            if(exposed.Count==0)break;
            GameMask.Subtract(exposed,0,cover);
        }
    }

    // A single visible fraction of a point is still a positive area. A
    // missing sample, stale frame or uncertain order is not proof of cover.
    internal bool? TargetVisible(Rect region)
    {
        if(coverCount<0 || Target==null)return null;
        foreach(var part in exposed)
            if(GameMask.Overlaps(region,part))return true;
        return false;
    }
}
