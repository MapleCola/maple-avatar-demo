using System;
using System.Windows;

namespace Avatar;

// A window contains both the body and its rendered speech or dream bubble.
// Coordinates never affect the tie-breaker, even when two friends cross.
internal readonly record struct PetLayer(nint Handle, Rect Box, bool Reacting, bool Held)
{
    internal int Rank => Held ? 2 : Reacting ? 1 : 0;
}

internal interface IPetOrder
{
    bool Read(Span<nint> handles);
    bool PlaceBehind(nint handle,nint anchor);
}

// One stack per walking group, front to back. Read native order only at
// entry or after a membership/seat change, never on each animation frame.
internal sealed class PetOrder
{
    private readonly nint[] normal=new nint[MeetingSpace.MaxPets];
    private readonly nint[] current=new nint[MeetingSpace.MaxPets];
    private int count;
    private bool dirty;
    private double retry;

    internal void Invalidate() { dirty=true; retry=0; }

    internal void Forget(nint handle)
    {
        int i=normal.AsSpan(0,count).IndexOf(handle);
        if(i>=0)
        {
            Array.Copy(normal,i+1,normal,i,count-i-1);
            normal[--count]=0;
        }
        Invalidate();
    }

    private static bool NeedsOrder(ReadOnlySpan<PetLayer> pets,bool alreadySorted)
    {
        if(pets.Length<2)return false;
        foreach(var pet in pets)
        {
            if(pet.Held)return true;
            if(!pet.Reacting)continue;
            foreach(var other in pets)
                if(!other.Reacting && (alreadySorted || GameMask.Overlaps(pet.Box,other.Box)))return true;
        }
        return false;
    }

    private static int Rank(ReadOnlySpan<PetLayer> pets,nint h)
    {
        foreach(var pet in pets)if(pet.Handle==h)return pet.Rank;
        return 0;
    }

    internal void Update(ReadOnlySpan<PetLayer> pets,IPetOrder windows,double now)
    {
        if(pets.Length<2)
        {
            count=0;
            retry=0;
            return;
        }
        bool promote=NeedsOrder(pets,count>0);
        if(!promote && count==0 || now<retry)return;
        var baseline=normal.AsSpan(0,count);
        bool changed=dirty || count!=pets.Length;
        if(!changed)
            foreach(var pet in pets)if(!baseline.Contains(pet.Handle)){changed=true;break;}
        var actual=current.AsSpan(0,pets.Length);
        Span<nint> desired=stackalloc nint[pets.Length];
        if(changed)
        {
            for(int i=0;i<pets.Length;i++)actual[i]=pets[i].Handle;
            if(!windows.Read(actual)){dirty=true;retry=now+.2;return;}
            // Keep a newcomer in its natural slot. The surviving windows
            // recover their original tie order, not the temporary promotion.
            int saved=0;
            for(int i=0;i<actual.Length;i++)
            {
                if(!baseline.Contains(actual[i])) {desired[i]=actual[i];continue;}
                while(!actual.Contains(baseline[saved]))saved++;
                desired[i]=baseline[saved++];
            }
            count=pets.Length;
            baseline=normal.AsSpan(0,count);
            desired.CopyTo(baseline);
            dirty=false;
        }
        else baseline.CopyTo(desired);

        if(promote)
        {
            int at=0;
            for(int rank=2;rank>=0;rank--)
                foreach(var handle in baseline)
                    if(Rank(pets,handle)==rank)desired[at++]=handle;
        }

        // Resolve inversions by lowering a pet behind another pet only.
        // No HWND_TOPMOST, activation or change to an unrelated window.
        for(int i=1;i<desired.Length;i++)
        {
            var anchor=desired[i-1];
            var handle=desired[i];
            int from=actual.IndexOf(handle), to=actual.IndexOf(anchor);
            if(from>to)continue;
            if(!windows.PlaceBehind(handle,anchor)){dirty=true;retry=now+.2;return;}
            actual.Slice(from+1,to-from).CopyTo(actual[from..]);
            actual[to]=handle;
        }
        if(!promote)count=0;
    }
}
