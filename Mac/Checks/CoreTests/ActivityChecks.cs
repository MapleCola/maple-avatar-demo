using System.Text.Json;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckActivities()
    {
        var plan=new ActivityPlan();
        var floor=new DesktopArea(new Rect(-1680,0,1680,1024),1.5);
        var video=floor with {Target=837,Frame=new Rect(-1040,40,865,820)};
        plan.SetHome(-1,true);
        Check(plan.Mode==DayMode.Free && plan.Revision==0 && plan.HomeSide==-1 && !plan.Protects(0),
            "moving an unused home leaves the walk and its clock alone");
        plan.Choose(DayMode.Video,video,10);
        int initial=plan.Revision;
        var moved=video with {Frame=new Rect(-1480,30,940,790)};
        plan.Choose(DayMode.Video,moved,15);
        Check(plan.Since==10 && plan.Revision==initial && plan.Target==moved && plan.Protects(837),
            "moving or resizing a video preserves the selected window and phase");
        plan.UpdateTarget(null);
        Check(!plan.Protects(837) && plan.Mode==DayMode.Video && plan.Target==null &&
            plan.Revision==initial+1 && plan.StayOnFloor,"a missing video holds its audience without a phantom window");
        plan.UpdateTarget(video);
        plan.Choose(DayMode.Video,video with {Target=839},21);
        Check(plan.Since==21 && !plan.Protects(837) && plan.Protects(839),
            "reselecting the same activity can change the protected window");
        plan.Choose(DayMode.Rest,video,30);
        var ticks=Enumerable.Range(0,6).Select(lane=>Enumerable.Range(0,151)
            .First(t=>plan.Gathering(30+t*.1,lane))).ToArray();
        Check(ticks.Min()==40 && ticks.Max()==100 && ticks.Distinct().Count()==6 &&
            plan.Target==null,"six distinct walks home begin four to ten seconds after choosing rest");
        int before=plan.Revision;
        plan.SetHome(1,false);
        Check(plan.Gathering(40.01,1) && plan.Since==30 && plan.Revision==before+1 && !plan.HomeVisible,
            "a new corner updates seats without restarting a finished walk home");
        plan.Choose(DayMode.Free,null,41);
        Check(!plan.StayOnFloor && !plan.Gathering(99,0) && !plan.Protects(839),
            "leaving an activity releases both the seating and window restrictions");
        CheckActivityPreferences();
        CheckActivityInterruptions();
    }

    private static void CheckActivityPreferences()
    {
        string file=Path.Combine(Path.GetTempPath(),$"activities-{Guid.NewGuid():N}.json");
        try
        {
            var six=PetSpec.Samples(6);
            var legacy=new Preferences(file);
            using(var first=new PetGroup(preferences:new Preferences(null),automatic:true))
            {
                first.Configure(six,false,false);
                Check(first.Pets.Count==6 && first.Pets.All(p=>p.Actor.SizePercent==80 && p.Actor.SpeedPercent==100)
                    && first.Space.Plan.HomePercent==100 && first.Space.Plan.UseFaceEmotes
                    && first.Pets.All(p=>p.Actor.Trait==Temper.Steady),
                    "all six start at 80 percent, common baseline, independent needs and cached face emotes");
                first.SetGlobalAppearance(100,100,100,false);
                first.Configure(six.Reverse().ToArray(),false,false);
                Check(first.Pets.All(p=>p.Actor.SizePercent==100),
                    "an explicit 100 percent is not multiplied by the new default on reorder");
            }
            string a=legacy.Identity(six[5]),b=legacy.Identity(six[2]);
            var off=new WalkOptions(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
            legacy.Assign(a,Temper.Calm);
            legacy.Options(a,off);
            legacy.Assign(a,b,Bond.Rival);
            legacy.Distance(a,b,NoticeRange.Wide);
            legacy.Speed(a,85);
            legacy.Size(a,55);
            legacy.Speed(b,85);
            legacy.Size(b,55);
            legacy.SetRememberNewKey(false);
            legacy.Save();
            var settings=new Preferences(file);
            Check(settings.SpeedPercent==85 && settings.SizePercent==55 && settings.HomePercent==100 &&
                settings.UseFaceEmotes,"migrate matching values and prefer portraits when there was no emoji preference");
            settings.SetGlobalAppearance(85,55,100,false);
            settings.Save();
            Check(!new Preferences(file).UseFaceEmotes,"an explicit device emoji choice survives reopening the file");
            legacy.Speed(b,115);
            legacy.Save();
            var mixed=new Preferences(file);
            Check(mixed.SpeedPercent==100 && mixed.SizePercent==55,
                "different speeds reset only speed, matching sizes migrate");
            legacy.Size(b,150);
            legacy.Save();
            mixed=new Preferences(file);
            Check(mixed.SpeedPercent==100 && mixed.SizePercent==80,"different old sizes start at 80 percent");
            legacy.Speed(b,85);
            legacy.Size(b,55);
            legacy.Save();
            settings=new Preferences(file);
            using(var group=new PetGroup(preferences:settings,automatic:true))
            {
                group.Configure(six,false,false);
                var actor=group.Pets[5].Actor;
                Check(group.Pets.All(p=>p.Actor.SpeedPercent==85 && p.Actor.SizePercent==55) &&
                    actor.Options==WalkOptions.Default && actor.CanWalk && actor.CanJump &&
                    actor.CanClimb && actor.Options.HighJump &&
                    group.Space.RangeFor(actor,group.Pets[2].Actor)==NoticeRange.Normal,
                    "matching values apply to every automatic walker without reactivating old disabled options");
                group.SetAppearance(5,75,50);
                Check(group.Pets.All(p=>p.Actor.SpeedPercent==75 && p.Actor.SizePercent==50),
                    "the compatibility slider message also updates every active walker");
                group.Space.Plan.SetHomeOffset(new Point(.5,.4));
                group.Space.Plan.SetHome(-1,false);
                group.Space.Plan.Choose(DayMode.Work,null,16);
                int revision=group.Space.Plan.Revision;
                var members=group.Pets.ToArray();
                group.Focus(members[5]);
                group.SetGlobalAppearance(75,50,65,false);
                Check(group.Space.Plan.HomePercent==65 && !group.Space.Plan.UseFaceEmotes &&
                    group.Space.Plan.HomeOffset.HasValue && !group.Space.Plan.HomeVisible,
                    "minimum global values leave custom home placement and visibility alone");
                group.SetGlobalAppearance(125,150,180,true);
                Check(group.Pets.SequenceEqual(members) && group.Current==members[5] &&
                    group.Space.Plan.Mode==DayMode.Work && group.Space.Plan.Since==16 &&
                    group.Space.Plan.Revision==revision && group.Space.Plan.HomeSide==-1 &&
                    group.Space.Plan.HomeOffset==new Point(.5,.4) && !group.Space.Plan.HomeVisible,
                    "global changes keep live sessions, focus, active mode, time and the exact custom home location");
                var previous=File.ReadAllBytes(file);
                foreach(var (index,speed,size) in new[]{(5,76,100),(5,80,151),(6,80,110),(-1,100,100)})
                {
                    try { group.SetAppearance(index,speed,size);throw new Exception("invalid appearance accepted"); }
                    catch(ArgumentOutOfRangeException) { }
                }
                foreach(var (speed,size,house) in new[]{(70,100,100),(130,100,100),(100,45,100),
                    (100,155,100),(99,100,100),(100,99,100),(100,100,60),(100,100,66),(100,100,185)})
                {
                    try { group.SetGlobalAppearance(speed,size,house,false);throw new Exception("invalid global settings accepted"); }
                    catch(ArgumentOutOfRangeException) { }
                }
                Check(group.Pets.All(p=>p.Actor.SpeedPercent==125 && p.Actor.SizePercent==150) &&
                    group.Space.Plan.HomePercent==180 && group.Space.Plan.UseFaceEmotes &&
                    File.ReadAllBytes(file).SequenceEqual(previous),
                    "invalid sizes, speeds, increments and old indices leave live settings and storage untouched");
                group.Configure(six.Reverse().ToArray(),false,false);
                Check(group.Pets.All(p=>p.Actor.SpeedPercent==125 &&
                    p.Actor.SizePercent==150 && p.Actor.Options==WalkOptions.Default),
                    "all six keep the global settings across reorder");
            }
            var reopened=new Preferences(file);
            Check(reopened.Options(a)==off && reopened.Personality(a)==Temper.Calm && !reopened.RememberNewKey &&
                reopened.StoredRelation(a,b)==Bond.Rival && reopened.Distance(a,b)==NoticeRange.Wide &&
                reopened.Speed(a)==85 && reopened.Size(a)==55 && reopened.Identity(six[5])==a && reopened.Saved,
                "editing the global controls preserves old profiles and the key-saving preference");
            using var data=JsonDocument.Parse(File.ReadAllBytes(file));
            Check(new[]{"Pairs","Ranges","Options","Traits"}.All(field=>
                data.RootElement.GetProperty(field).EnumerateObject().Count()==1),
                "forming six automatic walkers creates no stored moods, bonds, distances or activity controls");
            using (var next=new PetGroup(preferences:reopened,automatic:true,feeds:_=>new SampleFeed(false),
                windows:(_,_)=>new HomeSurface(),scheduleFactory:_=>new ScheduleStub()))
            {
                Check(next.Pets.Count==0 && reopened.SpeedPercent==125 && reopened.SizePercent==150 &&
                    next.Space.Plan.HomePercent==180 && next.Space.Plan.UseFaceEmotes &&
                    !next.Space.Plan.HomeOffset.HasValue && next.Space.Plan.HomeVisible,
                    "restart restores global values before choosing any characters, excluding session-only location");
                next.SetGlobalAppearance(90,80,120,false);
                next.Configure(six[..1],false,false);
                next.Configure(six,false,false);
                Check(next.Pets.All(p=>p.Actor.SpeedPercent==90 && p.Actor.SizePercent==80),
                    "editing with no selection applies to a new walker and all additions");
                var roster=new Roster("fixture",Enumerable.Range(0,3)
                    .Select(i=>new Character($"fixture-{i}",$"테스트{i}","테스트","아델",270-i)).ToArray());
                next.Configure(roster.Members.Skip(1).Select(c=>new PetSpec(roster.Choose(c))).ToArray(),false,false,roster);
                var original=next.Pets[0];
                Check(next.Presence.SetManual(1) && next.Pets[0]!=original &&
                    next.Pets.All(p=>p.Actor.SpeedPercent==90 && p.Actor.SizePercent==80),
                    "a substitute uses the same settings as the rest of the roster");
                next.SetGlobalAppearance(105,110,145,true);
                Check(next.Presence.SetManual(-1) && next.Pets[0]==original &&
                    next.Pets.All(p=>p.Actor.SpeedPercent==105 && p.Actor.SizePercent==110),
                    "an original returning from standby inherits edits made during substitution");
            }
            var malformed=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllBytes(file))!;
            malformed["SpeedPercent"]=new System.Text.Json.Nodes.JsonArray();
            malformed["SizePercent"]=151;
            malformed["HomePercent"]=66;
            malformed["UseFaceEmotes"]="true";
            File.WriteAllText(file,malformed.ToJsonString());
            var fallback=new Preferences(file);
            Check(fallback.Saved && fallback.SpeedPercent==100 && fallback.SizePercent==80 &&
                fallback.HomePercent==100 && !fallback.UseFaceEmotes && fallback.Identity(six[5])==a &&
                fallback.Speed(a)==85 && !fallback.RememberNewKey,
                "malformed optional fields do not invalidate the user's existing profile");
        }
        finally {File.Delete(file);}
    }

    private static async Task CheckActivityMenu()
    {
        var source=new ScheduleStub();
        using var group=new PetGroup(feeds:_=>new SampleFeed(true),windows:(_,_)=>new HomeSurface(),
            scheduleFactory:_=>source,time:new Clock(),automatic:true);
        group.Configure(PetSpec.Samples(1),false,true);
        var p=group.Current;
        await ScheduleUntil(()=>p.Walking && !p.Loading);
        var area=new DesktopArea(new Rect(0,0,1600,840),1);
        var track=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        p.Actor.Advance(Corridor.For(area,track,false),track,default,false,.04,1);
        Check(!p.BeginHomework() && p.OpenMenu(false) && !p.OpenMenu(false) && p.MenuOpen,
            "a right-click first enters the activity picker alone");
        await Task.Yield();
        p.CloseMenu();
        Check(source.Calls==0 && !p.Homework.Scheduled && !p.Actor.Home.Busy && !p.BeginHomework(),
            "dismissing the picker never reads a checklist or produces a checklist reaction");
        Check(p.OpenMenu(false) && p.BeginHomework() && p.Homework.Scheduled,
            "homework is available as a separate button on the same pet");
        await ScheduleUntil(()=>!p.Homework.Loading);
        p.BeginHomework();
        await Task.Yield();
        p.CloseMenu(false);
        Check(source.Calls==1 && !p.Homework.Scheduled && !p.MenuOpen,
            "a second homework click reuses the in-session response and closing ends interest");
    }

    private static void CheckActivityInterruptions()
    {
        foreach(var mode in new[]{DayMode.Game,DayMode.Work,DayMode.Video,DayMode.Rest,DayMode.Boss,DayMode.Hunt})
        {
            var world=Layout12();
            var edge=world.Edge(102,0,1220,3439,150);
            world.Windows=[edge];
            var rider=new Hiker(world);
            rider.Space.Plan.Automatic=true;
            rider.Actor.Options=new(true,8,Intensity.High,Intensity.High,Intensity.Auto,Intensity.Off);
            rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Walking && rider.At.Foot.Ground.Id==102);
            var top=rider.At.Foot;
            rider.Space.Plan.Choose(mode,edge,rider.Time);
            var released=rider.Tick().Foot;
            Check(released.Mode==TravelMode.Falling && Math.Abs(released.Y-top.Y)<20,
                $"switch to {mode} releases the ledge without teleporting");
            rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Walking,120);
            bool returned=rider.At.Foot.Ground.Id==0;
            for(int tick=0;tick<120;tick++) returned&=rider.Tick().Foot.Ground.Id==0;
            Check(returned && rider.Actor.Booking==null && rider.Actor.Rail==null,
                $"{mode} stays off the target after landing and frees every booking");
            rider.Space.Plan.Choose(DayMode.Free,null,rider.Time);
            rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Walking && rider.At.Foot.Ground.Id==102);
            Check(rider.At.Foot.Ground.Id==102,$"returning from {mode} makes a safe ordinary ledge available again");
        }
        foreach(bool climb in new[]{false,true})
        {
            var world=Layout12();
            var edge=climb ? world.Edge(1,1100,306,1210,713) : world.Edge(102,0,1220,3439,150);
            world.Windows=[edge];
            var rider=new Hiker(world);
            rider.Space.Plan.Automatic=true;
            rider.Actor.Options=new(true,8,Intensity.High,Intensity.High,Intensity.Auto,climb ? Intensity.High : Intensity.Off);
            rider.Wait(()=>climb ? rider.At.Climbing?.Pose.Phase==RailPhase.Edge : rider.At.Foot.Mode==TravelMode.Jump);
            var then=rider.At.Foot;
            rider.Space.Plan.Choose(climb ? DayMode.Game : DayMode.Video,edge,rider.Time);
            var first=rider.Tick().Foot;
            rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Walking,160);
            Check(Math.Abs(then.Y-first.Y)<50 && first.Mode!=TravelMode.Climb &&
                rider.At.Foot.Ground.Id==0 && !rider.Actor.Rails.Active && rider.Actor.Booking==null,
                $"a newly protected destination cancels mid-{(climb ? "climb" : "jump")} from the drawn position");
        }
    }
}
