using System;
using System.Runtime.CompilerServices;

namespace Avatar;

// The ordinary blink, the sleeping eyelid and the waking blink all have
// Expression 6. Only the actual .1 slot (or its sleeping companion) counts.
// Keep the choice on this pet across naps, but never across library changes.
internal sealed class SleepFaces
{
    private const int Closed=1, Comic=2;
    private int last, streak;
    private bool? lastProne;

    // IndoorPortrait can return a new bitmap. Remember the provenance of
    // both images, and reject either one as soon as its slot is replaced.
    private sealed class Origin(Slot slot,Frame image,Slot anchor,Frame neutral)
    {
        internal bool Live=>slot.Frame==image && anchor.Frame==neutral && !slot.Fallback && !anchor.Fallback &&
            slot.Error==null && anchor.Error==null;
        internal bool Matches(Slot face,Slot pose)=>slot==face && anchor==pose && Live;
    }
    private static readonly ConditionalWeakTable<Frame,Origin> origins=new();

    internal void Reset()
    {
        last=streak=0;
        lastProne=null;
    }

    private static Slot Face(RestFrames rest,bool prone,int lid)=>lid==Comic
        ? prone ? rest.ProneSleepFace:rest.SeatedSleepFace
        : prone ? rest.ProneEyes[1]:rest.Expressions[1];

    private static bool Valid(Slot face,Slot pose,int lid)
    {
        if(pose is not {Fallback:false,Error:null,Frame:{Walkable:true,Expression:0} neutral} ||
           face is not {Fallback:false,Error:null,Frame:{Walkable:true} image} ||
           image.Body!=image || image.Art!=pose.Motion.Id || image.Art!=neutral.Art ||
           image.Fingerprint==neutral.Fingerprint)return false;
        return lid==Closed ? face.Emotion=="E06.1" && image.Expression==6
                           : face.Emotion=="E08.1" && image.Expression==8;
    }

    internal static int Identify(RestFrames rest,Frame? frame)
    {
        if(frame?.Body is not {Walkable:true,Art:4 or 7,Expression:6 or 8} body)return -1;
        bool prone=body.Art==4;
        int lid=body.Expression==6 ? Closed:Comic;
        var face=Face(rest,prone,lid);
        var pose=prone ? rest.Prone:rest.Seat;
        if(origins.TryGetValue(body,out var known) && known.Matches(face,pose))return lid;
        if(!Valid(face,pose,lid))return -1;
        var source=face.Frame!;
        var chair=IndoorPortrait.Fit(source);
        // A cropped-away particle must not be the only visible difference
        // between an indoor portrait and the corresponding awake pose.
        bool distinct=chair!=source && chair.Fingerprint!=IndoorPortrait.Fit(pose.Frame!).Fingerprint;
        if(body!=source && (body!=chair || !distinct))return -1;
        var origin=new Origin(face,source,pose,pose.Frame!);
        origins.AddOrUpdate(source,origin);
        if(distinct)origins.AddOrUpdate(chair,origin);
        return lid;
    }

    internal static bool IsSleeping(Frame? frame)=>frame?.Body is {} body &&
        origins.TryGetValue(body,out var origin) && origin.Live;

    // A slight preference for plain eyelids and an occasional repeat avoid
    // a fixed A/B cycle. A third identical sleep needs a missing alternative.
    private int Choose(double roll,bool closed,bool comic,int avoidLid=-1)
    {
        if(!closed && !comic)return Closed;
        int lid;
        if(!closed || !comic)lid=closed ? Closed:Comic;
        else if(streak>=2)lid=last==Closed ? Comic:Closed;
        else
        {
            // When the other visible sleepers share an expression, favour
            // its counterpart without imposing a sequence on the group.
            double chance=avoidLid switch {
                Closed=>.91, Comic=>.09, _=>last==Closed ? .63:last==Comic ? .26:.43
            };
            lid=roll<chance ? Comic:Closed;
        }
        streak=last==lid ? Math.Min(2,streak+1):1;
        return last=lid;
    }

    internal (int Lid,bool Prone) Pick(RestFrames rest,Random rng,int preferredLid,bool preferredProne,
        bool inHome,int avoidLid=-1)
    {
        bool proneClosed=Valid(rest.ProneEyes[1],rest.Prone,Closed);
        bool proneComic=Valid(rest.ProneSleepFace,rest.Prone,Comic);
        bool seatClosed=Valid(rest.Expressions[1],rest.Seat,Closed);
        bool seatComic=Valid(rest.SeatedSleepFace,rest.Seat,Comic);
        // A short nap can run directly into a longer rest. Reuse its exact
        // body without counting the continuation as another sleep.
        if(preferredLid is Closed or Comic &&
            Valid(Face(rest,preferredProne,preferredLid),preferredProne ? rest.Prone:rest.Seat,preferredLid))
            return (preferredLid,preferredProne);

        bool canProne=proneClosed || proneComic;
        bool canSeat=seatClosed || seatComic;
        bool pending=inHome && rest.ProneEyes[1].Pending &&
            (rest.Prone.Pending || rest.Prone is {Fallback:false,Error:null,Frame:{Walkable:true,Art:4,Expression:0}});
        // The walker also uses this generator for trips. Keep the same two
        // samples per fresh rest even if a particular image is unavailable.
        double posture=preferredProne ? 0:rng.NextDouble();
        bool prone=(canProne || pending) && (!canSeat ||
            posture<(lastProne switch {true=>.36,false=>.62,null=>.49}));
        lastProne=prone;
        return (Choose(rng.NextDouble(),prone ? proneClosed:seatClosed,prone ? proneComic:seatComic,avoidLid),prone);
    }

    private static bool Fits(RestFrames rest,int lid)
    {
        var slot=Face(rest,true,lid);
        return Valid(slot,rest.Prone,lid) && DreamBubble.Fits(slot.Frame!);
    }

    internal static bool CanNap(RestFrames rest)
    {
        return Fits(rest,Closed) || Fits(rest,Comic);
    }

    internal Slot? PickNap(RestFrames rest,Random rng)
    {
        bool closed=Fits(rest,Closed),comic=Fits(rest,Comic);
        if(!closed && !comic)return null;
        var slot=Face(rest,true,Choose(closed && comic ? rng.NextDouble():0,closed,comic));
        lastProne=true;
        return Identify(rest,slot.Frame)>0 ? slot:null;
    }
}
