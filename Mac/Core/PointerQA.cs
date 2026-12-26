#if PET_QA
namespace Avatar;

// Read-only in the isolated robot fixture. Do not expose a position, a
// window handle or an operation capable of choosing a walker's response.
internal static class PointerQA
{
    internal static int Read(PetGroup group,ReadOnlySpan<double> d,double now)
    {
        if(!d.IsEmpty || group.Pets.Count!=1 || group.Pets[0].Spec.Character!=null ||
           group.Pets[0].Lane!=0 || !group.Pets[0].Walking)return -1;
        var actor=group.Pets[0].Actor;
        var source=WindowsSource.Live;
        return (int)actor.PointerState | (source.OpenPointer(now).HasValue ? 16:0) |
            (actor.PointerCue.Id!=0 ? 32:0) |
            (source.ActiveWork(now)==WorkKind.Writing && source.ActiveWorkFrame(now).HasValue ? 64:0);
    }
}
#endif
