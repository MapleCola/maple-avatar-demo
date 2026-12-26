using System;

namespace Avatar;

internal sealed partial class Walker
{
    // Inspect neighbours only when a look changes. The witness keeps the
    // sight revision too because two walkers can repaint at different times.
    internal bool WatchOutfits;
    private double outfitSeen=double.NegativeInfinity;
    private uint sightRevision;
    private double nextOutfitNotice;
    private sealed record Witness(Walker Peer,uint Sight,double At,Frame[] NewFrames,int Changed);
    private Witness? witness;

    private bool SeesChange(Walker owner,double now)
    {
        double distance=Math.Abs(owner.X-X);
        return !ReferenceEquals(owner,this) && space.At(lane)==this &&
            Ready && !Idle && VisibleOnPath && !Dozing && !RestSleeping && !Checking && !PassiveMenu &&
            Reaction==null && !Touching && !LedgeEngaged && !PlayingPointer && !Life.Burst &&
            Options.Lifestyle!=Intensity.Off && !Thought.ShowingReply && !space.IsHeld(this) &&
            now-outfitSeen is >=-.08 and <=.20 && now>=nextOutfitNotice && Route.Aligned(owner.Route) &&
            FacingRight==(owner.X>X) &&
            distance>Math.Max(32*Route.Dpi,.85*(Route.Radius+owner.Route.Radius)) &&
            distance<=300*Route.Dpi;
    }

    private bool LookVisible=>Ready && !Idle && VisibleOnPath && !Dozing && !RestSleeping &&
        space.At(lane)==this && !space.Moving && space.Plan.Automatic &&
        space.Plan.Mode is DayMode.Free or DayMode.Work or DayMode.Hunt;

    internal void BeforeOutfit(Frame[] prior,Frame[] next)
    {
        witness=null;
        if(!WatchOutfits || !LookVisible || lastNow-outfitSeen is <0 or >.20 ||
            prior.Length!=next.Length || prior.Length is 0 or >7)return;
        int changed=0;
        for(int i=0;i<next.Length;i++)
        {
            // A prior picture at a different step is still the same look.
            bool known=false;
            foreach(var old in prior)
                if(next[i].Fingerprint==old.Fingerprint){known=true;break;}
            if(!known)changed|=1<<i;
        }
        if(changed==0)return;
        var rng=random ?? Random.Shared;
        Walker? observer=null;
        int seen=0;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
            if(space.At(i) is {} friend && friend.SeesChange(this,lastNow) && rng.Next(++seen)==0)observer=friend;
        if(observer==null || rng.NextDouble()>=.34+.44*observer.Life.Needs.Exploration)return;
        witness=new(observer,observer.sightRevision,lastNow,next,changed);
    }

    internal void NoteOutfit(Frame? body,double now)
    {
        if(body==null || !LookVisible)
        {
            BreakOutfitSight();
            return;
        }
        outfitSeen=now;
        if(witness is not {} pending)return;
        var observer=pending.Peer;
        double elapsed=now-pending.At;
        if(elapsed is <0 or >.8 || pending.Sight!=observer.sightRevision || !observer.SeesChange(this,now))
        {
            witness=null;
            return;
        }
        // The outfit actually has to be drawn in a changed pose. Swapping a
        // URL, changing only an undisplayed pose or hiding it earns no cue.
        if(elapsed<.16)return;
        for(int i=0;i<pending.NewFrames.Length;i++)
        {
            if((pending.Changed & 1<<i)==0 || body.Fingerprint!=pending.NewFrames[i].Fingerprint)continue;
            witness=null;
            if(observer.Thought.OfferReply(null,new(ThoughtFeeling.Wink,11),now,false))
                observer.nextOutfitNotice=now+23+17*(random ?? Random.Shared).NextDouble();
            return;
        }
    }

    private void BreakOutfitSight()
    {
        if(!double.IsNegativeInfinity(outfitSeen))sightRevision++;
        outfitSeen=double.NegativeInfinity;
        witness=null;
    }

    private void ResetOutfitSight()
    {
        BreakOutfitSight();
        nextOutfitNotice=0;
    }
}
