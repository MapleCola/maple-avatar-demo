#if PET_QA
namespace Avatar;

// Read only. The scene supplies a lane, the expected activity and its own
// selected window number (0 if missing). Report no names or window details.
internal static class ModeSceneQA
{
    internal static int Read(PetGroup group,ReadOnlySpan<double> d,double now)
    {
        var plan=group.Space.Plan;
        if(d.Length!=3 || !plan.Automatic || d[1]!=(int)plan.Mode ||
           d[2]!=(plan.Target?.Target ?? 0) || !(d[0]>=0 && d[0]<MeetingSpace.MaxPets) ||
           d[0]!=(int)d[0])return -1;
        foreach(var pet in group.Pets)
        {
            if(pet.Lane!=d[0])continue;
            var actor=pet.Actor;
            if(pet.Spec.Character!=null || !pet.Walking || !actor.Ready ||
               !(actor.Pace>=0 && actor.Pace<=1))return -1;
            int result=(int)Math.Round(actor.Pace*1000);
            if(actor.ActivityLift>0)result|=1<<10;
            if(actor.WatchingVideo)result|=1<<11;
            if(actor.WatchingGame)result|=1<<12;
            if(actor.Corner.Waiting && !actor.Corner.LongWait)result|=1<<13;
            if(plan.Mode is DayMode.Video or DayMode.Game)
                result|=plan.TargetVisible(actor.Route.Platform.Work) switch {
                    true=>1<<14,false=>1<<15,null=>0
                };
            if(plan.Mode==DayMode.Work && WindowsSource.Live.ActiveWork(now)==WorkKind.Writing)result|=1<<16;
            if(actor.ShowingFriendGesture)result|=1<<17;
            return result;
        }
        return -1;
    }
}
#endif
