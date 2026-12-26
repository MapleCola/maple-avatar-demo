#if PET_QA
namespace Avatar;

// Only dispatched in an isolated QA process. This wire operation can set up
// a starting walk or inspect a beat. It cannot select a ledge or an outcome.
internal static class LedgeQA
{
    internal static int Apply(PetGroup group, ReadOnlySpan<double> d)
    {
        var pets=group.Pets;
        if(pets.Count is <1 or >MeetingSpace.MaxPets)return -1;
        foreach(var pet in pets)
            if(pet.Spec.Character!=null || !pet.Walking)return -1;
        foreach(double value in d) if(!double.IsFinite(value))return -1;
        if(d.Length==2)
        {
            // Read-only. Keep the existing thought/indoor diagnostic packet
            // intact. The caller supplies its own rear NSWindow number.
            if(d[1]<1 || d[1]>int.MaxValue || d[1]!=(int)d[1])return -1;
            foreach(var pet in pets)
            {
                if(pet.Lane!=d[0])continue;
                var a=pet.Actor;
                int target=a.LedgeTarget==0 ? 0 : a.LedgeTarget==(nint)d[1] ? 1 : 2;
                return (int)(a.LedgeHistory & 0x3fffU) | ((int)a.LedgeBeat<<14) |
                    (a.LedgeEngaged ? 1<<18 : 0) | ((a.LedgePeer+1)<<19) | (target<<22);
            }
            return -1;
        }
        // Commit all starting conditions on the same frame, or none at all.
        // Each lane contributes x, facing, current interest and current fatigue.
        if(d.Length!=1+4*pets.Count || d[0]<0)return -1;
        foreach(var pet in pets)
        {
            var a=pet.Actor;
            if((uint)pet.Lane>=pets.Count)return -1;
            int k=1+pet.Lane*4;
            if(d[k+1] is not (0 or 1) || d[k+2] is <0 or >1 || d[k+3] is <0 or >1)return -1;
            if(!a.Ready || a.InHome || a.InTransit || a.PointerDown || a.Route.Platform.Window!=0 ||
               a.Route.Clamp(d[k])!=d[k])return 0;
        }
        foreach(var pet in pets)
        {
            int k=1+pet.Lane*4;
            pet.Actor.PrimeLedge(d[k],d[k+1]!=0,d[k+2],d[k+3],d[0]);
        }
        return 1;
    }
}
#endif
