using System;
using System.Collections.Generic;

namespace Avatar;

// Optional, memory-only insets. The caller owns source and permission checks.
// A shelf belongs to a single motion library and expires when that library clears.
// Nothing here opens a file or requests more pictures from a character feed.
internal static class DreamLoot
{
    internal const int MotionId=90;
    // A ticket lives exactly as long as the selected clip. Replacements,
    // expiry and unpinning also invalidate an already scheduled dream.
    private sealed record Permit(PartnerStories Album,int Generation);
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Slot[],Permit> permits=new();
    internal static bool Current(Slot[] clip,Frame picture)=>
        !permits.TryGetValue(clip,out var p) ||
        p.Generation==p.Album.Generation && p.Album.Value(picture,p.Album.Now).Weight>0;
    private static readonly Motion Item=new(MotionId,"","",1);

    // Called on the UI thread. Take dedicated pictures only. Never relabel
    // a body, a sample, an expression or an existing bubble as an item.
    internal static int SetItems(GreetingFrames faces,IReadOnlyList<Frame> items)
    {
        var existing=new Dictionary<Frame,Slot>();
        foreach(var slot in faces.Rest.DreamIcons)
            if(slot.Frame is {} present)existing[present]=slot;
        var accepted=new List<Slot>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var image in items)
        {
            if(image is not {IsSample:false,VerifiedBody:false,Expression:0,Art:-1 or MotionId} ||
               image.Body!=image || !seen.Add(image.Fingerprint))continue;
            accepted.Add(existing.Remove(image,out var kept) ? kept:new Slot(Item,0){Frame=image});
        }
        // A composed clip holds the slot, not a copied picture. Retire only
        // detached slots so an expired inset disappears on the next frame.
        foreach(var retired in existing.Values)retired.Frame=null;
        faces.Rest.DreamIcons=accepted.ToArray();
        return accepted.Count;
    }

    // A single picture contributes 20 points per unit of interest.
    // A second equally strong one restores the old 32-point group weight.
    // A fading or recently skipped picture no longer borrows the full
    // weight of another item merely by being present in the album.
    internal static double Priority(GreetingFrames faces,string? except,string? prior,out int count)
    {
        var album=faces.Rest.Stories;
        var slots=faces.Rest.DreamIcons;
        count=0;
        if(slots.Length==0)return 0;
        var now=album.Now;
        double first=0,second=0;
        foreach(var cell in slots)
        {
            if(cell.Frame is not {} pic)continue;
            double weight=album.Present ? album.Value(pic,now).Weight:1;
            if(weight<=0)continue;
            count++;
            if(pic.Fingerprint==except || pic.Fingerprint==prior)continue;
            if(weight>first){second=first;first=weight;}
            else if(weight>second)second=weight;
        }
        return 20*Math.Min(1.35,first)+12*Math.Min(1.35,second);
    }
    internal static int CandidateCount(GreetingFrames faces)
    {
        Priority(faces,null,null,out int count);
        return count;
    }
    internal static bool Available(GreetingFrames faces)=>CandidateCount(faces)>0;

    // A QA index refers only to the current deduplicated shelf.
    internal static int ItemId(GreetingFrames faces,Frame? image)
    {
        var inset=image?.DreamPicture ?? image;
        if(inset==null)return -1;
        var stories=faces.Rest.Stories;
        if(stories.Present && stories.Value(inset,stories.Now).Weight<=0)return -1;
        var icons=faces.Rest.DreamIcons;
        for(int i=0;i<icons.Length;i++)if(icons[i].Frame==inset)return i;
        return -1;
    }

    internal static Slot[]? Pick(GreetingFrames faces,Random random,string? except,string? prior=null)
    {
        var icons=faces.Rest.DreamIcons;
        if(icons.Length==0)return null;
        var album=faces.Rest.Stories;
        var now=album.Now;
        double total=0;
        Slot? best=null;
        foreach(var slot in icons)
        {
            if(slot.Frame is not {} pic || except==pic.Fingerprint || prior==pic.Fingerprint)continue;
            double weight=album.Present ? album.Value(pic,now).Weight:1;
            if(weight<=0)continue;
            total+=weight;
            if(random.NextDouble()*total<weight)best=slot;
        }
        if(best==null)return null;
        Slot[] clip=[best];
        if(album.Present)permits.Add(clip,new(album,album.Generation));
        return clip;
    }
}
