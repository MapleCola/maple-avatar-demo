using System;

namespace Avatar;

// Five horizontal bands of the current work area, separately for the floor
// and for safe ledges. No points, window identities or timestamps survive.
internal sealed class FavoritePlace
{
    private const int Bands=5, Familiar=34, Relocate=60;
    private readonly byte[] scores=new byte[2*Bands];
    private int cooldown, favorite=-1;
    internal bool Changed { get; set; }
    internal bool Learned => Array.Exists(scores,n=>n!=0);
    internal string Snapshot => Convert.ToHexString([..scores,(byte)(favorite+1)]);

    internal static FavoritePlace? Restore(string? encoded)
    {
        if(encoded?.Length!=2*(2*Bands+1)) return null;
        foreach(char c in encoded) if(!char.IsAsciiHexDigit(c)) return null;
        var bytes=Convert.FromHexString(encoded);
        var restored=new FavoritePlace { favorite=bytes[^1]-1 };
        if(restored.favorite>=restored.scores.Length) return null;
        Array.Copy(bytes,restored.scores,restored.scores.Length);
        int total=0;
        foreach(byte n in restored.scores) total+=n;
        return total<=(16*8) && total>=(restored.favorite<0?8:Familiar) ? restored : null;
    }

    public int PreferredCorner => favorite<0 ? 0 : Math.Sign(favorite%Bands-Bands/2);

    private static int Band(Corridor route,double x)
    {
        var work=route.Platform.Work;
        return Math.Clamp((int)((x-work.Left)*Bands/work.Width),0,Bands-1)
            +(route.Platform.Window==0?0:Bands);
    }

    internal void Rested(Corridor route,double x)
    {
        // Give the first outing less weight: all new walkers share the
        // same initial path. Two free pauses cannot establish a favorite.
        int reward=Learned ? 16 : 8;
        for(int i=0;i<scores.Length;i++) scores[i]=(byte)(scores[i]*7/8);
        int slot=Band(route,x);
        scores[slot]+=(byte)reward;
        // A trip away does not erase home. Moving needs both a sustained
        // pattern elsewhere and a lead over the old place.
        if(favorite<0 ? scores[slot]>=Familiar :
            scores[slot]>=Relocate && scores[slot]>=scores[favorite]+16) favorite=slot;
        if(cooldown>0) cooldown--;
        Changed=true;
    }

    // Interrupted journeys never count as visits. Only a real arrival
    // prevents a return for the next three freely chosen resting stops.
    internal void Arrived()=>cooldown=3;

    // This may replace one ordinary walking goal, never an approach or a
    // reservation. Reproject on today's support; don't seek a missing window.
    internal double? Visit(Walker actor,Ground ground,Random rng)
    {
        if(cooldown!=0) return null;
        int slot=favorite;
        var route=actor.Route;
        if(slot<0 || (slot>=Bands)!=(ground.Id!=0) || slot==Band(route,actor.X)) return null;
        var work=route.Platform.Work;
        double x=ground.Clamp(work.Left+work.Width*(slot%Bands+.5)/Bands);
        if(Band(route,x)!=slot || Math.Abs(x-actor.X)<(ground.Right-ground.Left)*.12 ||
            Passage.StopAtPeer(actor,x)!=x || !Passage.CanUse(actor,ground,x,route.Radius)) return null;
        // The closest walker at departure may be nowhere near the seat.
        foreach(var peer in new Passage.Neighbours(actor))
            if(peer.Route.Platform==route.Platform && Math.Abs(x-peer.X)<actor.Space.NoticeDistance(actor,peer))
                return null;
        if(rng.NextDouble()>=.26) return null;
        return x;
    }
}
