using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    static void CheckHomeGestures()
    {
        var area = new DesktopArea(new Rect(0,0,1600,840),1);
        var path = WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
        var route = Corridor.For(area,path,false);
        var room = new MeetingSpace();
        var faces = new GreetingFrames(new RestFrames(new Library()));
        int requests=0;
        foreach(var s in faces.Slots) faces.Store(s,Sample.Make(s));
        var a=new Walker(0,room,faces,()=>requests++,new Random(17));
        var b=new Walker(1,room,new(new RestFrames(new Library())),()=>{},new Random(28));
        room.Attach(a);
        room.Attach(b);
        double time=0;
        Performance Tick() => a.Advance(route,path,default,false,.04,time+=.04);
        Tick();
        b.Advance(route,path,default,false,.04,time);
        b.X=a.X+3;
        a.BeginMenu();
        var x=a.X;
        for(int i=0;i<250;i++) {
            var p=Tick();
            if(p.Center!=x || p.Gesture || p.Rise!=0 || room.Reacting || b.Touching)
                throw new Exception("schedule froze another pet or opened a greeting");
        }
        Check(a.Checking && a.Touching && !b.Touching && room.Rolls==0,"only the menu owner holds still");
        // After checking the bystander, isolate automatic greetings from the
        // count of resources requested by the schedule reaction itself.
        room.Detach(b);
        a.EndMenu(true);
        Check(Tick().Gesture,"closing a pending list acknowledges it");
        for(int i=0;i<60;i++) Tick();
        a.BeginMenu(); a.EndMenu(true);
        Check(!a.Touching,"repeated menu dismissals do not nag");
        foreach(var trait in Enum.GetValues<Temper>()) {
            a.Trait=trait;
            foreach(bool jump in new[]{true,false}) {
                a.Options=new(true,8,Intensity.Off,jump ? Intensity.Auto : Intensity.Off);
                a.BeginMenu();
                a.CompleteSchedule();
                Check(!Tick().Gesture,"completion waits for dismissal");
                a.EndMenu(false);
                int rising=0, smiles=0, winks=0, arcs=0;
                bool up=false;
                for(int i=0;i<86;i++) {
                    var frame=Tick();
                    if(!frame.Gesture)continue;
                    if(frame.Extra==faces.Slots[0].Frame)smiles++;
                    if(frame.Extra==faces.Slots[1].Frame)winks++;
                    if(frame.Rise>0) { rising++;if(!up)arcs++; }
                    up=frame.Rise>0;
                }
                Check(!a.Touching && smiles>0 && (trait!=Temper.Lively || winks>0) &&
                    (trait==Temper.Lively && jump ? arcs==1 && rising>=6 : rising==0),
                    $"local celebration finishes, {trait}, jumping={jump}");
            }
        }
        a.Trait=Temper.Lively;
        a.Options=WalkOptions.Default;
        a.CompleteSchedule();
        for(int i=0;i<52;i++) {
            var frame=a.Advance(route,path with {Top=3},default,false,.04,time+=.04);
            if(frame.Rise>0)throw new Exception("leapt through a low ceiling");
        }
        Check(requests==0,"no gesture-induced requests or jump without headroom");
        a.CompleteSchedule();
        a.Press(time);
        Check(!Tick().Gesture && !a.Home.Busy,"press wins over celebration");
        a.ReleasePress();
        a.Options=new(true,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        a.CompleteSchedule();
        a.BeginMenu();a.EndMenu(true);
        Check(!Tick().Gesture,"automatic mood disabled at lifestyle zero");
        a.Tap(a.X,time);
        Check(Tick().Gesture,"direct feedback remains at lifestyle zero");
        a.BeginMenu();
        room.Detach(a);
        Check(!a.Touching && !a.Checking,"teardown drops menu state");
        // Menu/response delays must never change an in-flight destination.
        foreach(bool card in new[] {false,true}) {
            var world=Layout12();
            world.Windows=[world.Edge(102,0,1220,3439,150)];
            var rider=new Hiker(world);
            rider.Actor.Options=new(true,8,Intensity.High,Intensity.High,Intensity.Auto,Intensity.Off);
            rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Jump);
            if(card)rider.Actor.BeginMenu(); else rider.Actor.CompleteSchedule();
            var next=rider.Tick();
            Check(next.Foot.Mode==TravelMode.Jump && !next.Action.Gesture,
                  $"airborne destination survives schedule handoff, menu={card}");
            rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Walking,120);
            Check(rider.At.Foot.Ground.Id==102 && rider.Actor.Booking==null,
                  $"schedule waits for safe window landing, menu={card}");
            if(card) {
                double held=rider.Actor.X;
                for(int i=0;i<12;i++)rider.Tick();
                Check(rider.Actor.X==held,"menu holds on a real support");
                world.Windows=[];
                rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Falling,80);
                rider.Wait(()=>rider.At.Foot.Mode==TravelMode.Walking,100);
                Check(rider.At.Foot.Ground.Id==0 && !rider.Actor.Touching,
                    "closing the support allows a safe fall and menu teardown");
            } else {
                Check(rider.At.Action.Gesture,"completion starts only once landed");
            }
        }
        var member=new Character("unit","이름","월드","직업",301);
        Check(Mac.RosterLabel(member with { Job="아크메이지(불,독)" })=="이름 · 월드 · 아크메이지(불,독) · Lv. 301",
              "connection list shows the job between the world and level without an account identifier");
        Check(new[]{"—"," ",""}.All(job=>Mac.RosterLabel(member with {Job=job})=="이름 · 월드 · 직업 미확인 · Lv. 301"),
              "connection list keeps the row and labels a missing class explicitly");
        Check(new[]{"—"," ",""}.Select(job=>member with {Job=job})
            .All(row=>new Roster("mock",[row]).Choose(row).Job=="직업 미확인"),
              "a missing job keeps the same label on selection and details");
        var pick=new Roster("mock",[member]).Choose(member);
        Check(pick.Job=="직업" && pick.Level==301 && pick.Name==member.Name,"roster metadata reaches details");
    }

    private sealed class HomeSurface : IWalkSurface
    {
        public event EventHandler? Closed;
        public void Show() {}
        public void Close() => Closed?.Invoke(this, EventArgs.Empty);
    }

    static async Task AllScheduleScenarios()
    {
        await CheckActivityMenu();
        await CheckHomework();
        foreach(string end in new[]{"lost","error","targets","reconnect","queued"})
        {
            var clock = new Clock();
            var source = new ScheduleStub { Reply=()=>Task.FromResult(SchedulerSource.Sample(true,false)) };
            var member=new Character("unit","이름","월드","직업",301);
            PetSpec Pick() => new(new Roster("mock",[member]).Choose(member));
            using var group=new PetGroup(feeds:_=>new SampleFeed(true),
                windows:(_,_)=>new HomeSurface(), scheduleFactory:_=>source, time:clock);
            group.Configure([Pick()],false,false);
            var p=group.Current;
            p.Detail(true);
            await ScheduleUntil(()=>!p.Loading && !p.Homework.Loading);
            Check(p.Portrait!=null && p.Library.Loaded==1 && p.Homework.HasRemaining,
                $"profile reads only one frame ({end})");
            p.SetWalk(true);
            await ScheduleUntil(()=>p.Walking && !p.Loading);
            var area = new DesktopArea(new Rect(0,0,1600,840),1);
            var track = WalkTrack.Place(area,new Rect(120,108,68,92),0,out _);
            p.Actor.Advance(Corridor.For(area,track,false),track,default,false,.04,1);
            Check(p.OpenMenu() && !p.OpenMenu() && source.Calls==1 && p.Homework.Scheduled,
                $"detail and menu share one request ({end})");
            if (end=="reconnect")
            {
                group.Configure([Pick()],false,false);
                Check(ReferenceEquals(p,group.Current) && p.Homework.HasRemaining && !p.Homework.CanRefresh,
                    "reconfirm keeps cached progress and throttling");
            }
            var completed=SchedulerSource.Sample(true,true);
            source.Reply=()=>Task.FromResult(completed);
            clock.Now=clock.Now.AddMinutes(11);
            p.Homework.Pulse();
            await ScheduleUntil(()=>!p.Homework.Loading);
            Check(source.Calls==2 && p.Homework.AllDone && p.Actor.Home.Celebrating==(end!="reconnect"),
                $"completion after observing the same targets without reconnect ({end})");
            if (end=="queued")
            {
                group.Configure([Pick()],false,false);
                Check(!p.Actor.Home.Celebrating,"reconnecting cancels queued gesture");
            }
            if (end=="error" || end=="targets")
            {
                var lines=completed.Lines!.ToArray();
                lines[0]=new ProgressLine("주간 보스",ProgressKind.Done,"완료","신규 목록","other");
                source.Reply=()=>end=="error" ? throw new FormatException() : Task.FromResult(new ScheduleData(lines));
                clock.Now=clock.Now.AddSeconds(32);
                p.Homework.Pulse(true);
                await ScheduleUntil(()=>!p.Homework.Loading);
                Check(source.Calls==3 && !p.Actor.Home.Celebrating && p.Homework.AllDone==(end=="targets"),
                    $"a newer result invalidates a queued reaction ({end})");
            }
            int changed=0;
            group.Changed+=_=>changed++;
            p.Actor.LoseMenuSupport();
            Check(changed>0 && !p.MenuOpen && !p.Actor.Home.Busy && p.Homework.Scheduled,
                $"losing support dismisses menu, preserves detail interest ({end})");
            p.Detail(false);
            Check(!p.Homework.Scheduled && !p.Homework.Loading,"closing final interest stops work");
        }
    }
}
