using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading.Tasks;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static async Task CheckCadence()
    {
        int before = passed;
        CheckOriginalWalk();
        CheckPriorSettings();
        await CheckShutdown(false);
        await CheckShutdown(true);
        await CheckStopOnly();
        await CheckHiddenStop();
        Console.WriteLine($"CADENCE {passed-before} checks");
    }

    private static void CheckOriginalWalk()
    {
        var home = World.Home;
        var path = WalkTrack.Place(home, body71, 0, out _, true);
        var route = Corridor.For(home, path, false);
        var lib = new Library();
        foreach (var slot in lib.WalkSlots) lib.Store(slot, Sample.Make(slot));
        var originals = lib.ForWalk();
        Walker Start(int speed, int fps)
        {
            var space = new MeetingSpace {MotionFps=fps};
            var a = new Walker(0,space,new GreetingFrames(new RestFrames(lib)),()=>{},new Random(50))
            {
                Trait = Temper.Steady, SpeedPercent = speed, Options = new WalkOptions(true,Lifestyle:Intensity.Off)
            };
            space.Attach(a);
            a.Advance(route,path,default,false,0,0);
            a.X = 500;
            a.Aim(1700);
            a.Advance(route,path,default,false,.2,.2);
            return a;
        }

        int[] rates = [4,6,8,10,12];
        bool exact = true, ordered = true;
        foreach (int speed in new[]{75,100,125})
        foreach (int fps in rates)
        {
            var a = Start(speed,fps);
            int last = 3, changes = 0;
            for (int i=1; i<=160; i++)
            {
                var act = a.Advance(route,path,default,false,.025,.2+i*.025);
                int index = act.Pose.Index;
                ordered &= act.Extra == null && index == 3+(i*fps/40)%4 &&
                    lib.Groups[2][index-3].Frame == originals[index];
                if (index!=last) { changes++; last=index; }
            }
            exact &= CloseTo(a.Walked,4*75*speed/100d) &&
                CloseTo(a.X-500,2*a.Walked) && changes==4*fps;
            Console.WriteLine($"WALK speed={speed} fps={fps} elapsed=4s units={a.Walked:F2} changes={changes}");
        }
        Check(exact,"real Walker covers 75 source units per second at 100 percent independently of FPS");
        Check(ordered,"all five frame rates follow original A02.0 through A02.3 at all movement rates");
        Check(originals.Length==7 && lib.Loaded==7 && Motion.Total==113 &&
            MotionV4.UnitsPerSecond==125*.6,"seven originals, separate viewer table and 60 percent of prior travel");
        var walker = Start(100,8);
        double now=.2;
        int Next(double dt, bool idle=false) =>
            walker.Advance(route,path,default,idle,dt,now+=dt).Pose.Index;
        int pose=Next(.05);
        double x=walker.X;
        walker.Space.MotionFps=12;
        Check(Next(0)==pose && walker.X==x && Next(.049)==pose && Next(.001)==pose+1,
            "rate edit preserves current frame and fractional progress");
        x=walker.X;
        Next(.19,true);
        Check(Next(0)==4 && walker.X==x,"idle freezes walking phase and distance");
        walker.Place(route,x+57,true);
        Next(.18);
        walker.Place(route,x+57,false);
        Check(Next(0)==4 && Next(.083)==4 && Next(1.0/3000)==5,"carried distance and time do not advance walking pose");
        x=walker.X;
        walker.Aim(x+3);
        Next(.23);
        Check(CloseTo(walker.X,x+3) && Next(.2)==0,"reaching goal starts standing without extra distance");
        walker.Aim(1600);
        Check(Next(.063)==5 && Next(1.0/3000)==6,"only 20ms of the tick at the edge contributes to the next frame");
        Check(!Stride.ValidFps(3) && Stride.ValidFps(4) && Stride.ValidFps(20) && !Stride.ValidFps(21),
            "walking frame selector bounds");
    }

    private static void CheckPriorSettings()
    {
        var dir = Directory.CreateTempSubdirectory("walk-legacy-");
        string file = Path.Combine(dir.FullName,"fixture.json");
        try
        {
            var petA=Demo("mock-stage9-first");
            var petB=Demo("mock-stage9-second");
            var prefs=new Preferences(file);
            string a=prefs.Identity(petA), b=prefs.Identity(petB);
            prefs.Assign(a,Temper.Lively);
            prefs.Assign(b,Temper.Calm);
            prefs.Assign(a,b,Bond.Shy);
            prefs.Speed(a,80); prefs.Speed(b,120);
            prefs.Size(a,75); prefs.Size(b,145);
            prefs.SetChoices(a,ShowBoth);
            prefs.SetChoices(b,BadgeChoice.Park);
            var json=JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            json["Options"]=new JsonObject
            {
                [a]=new JsonObject{ ["Smooth"]=true, ["HighJump"]=false },
                [b]=new JsonObject{ ["Smooth"]=false, ["HighJump"]=true }
            };
            File.WriteAllText(file,json.ToJsonString());
            PetGroup Open()=>new(_=>new Feed(),(f,i)=>new Surface(f,i),new Preferences(file));
            using (var group=Open())
            {
                group.Configure([petA,petB],false,false);
                var first=group.Pets[0].Actor;
                var second=group.Pets[1].Actor;
                Check(group.Settings.Saved && first.Options==new WalkOptions(false,8) &&
                    second.Options==new WalkOptions(true,8) && group.Space.Relationship==Bond.Shy,
                    "missing frame rate in both kinds of legacy profile defaults without resetting jump or bond");
                Check(first.SizePercent==75 && second.SizePercent==145 && first.SpeedPercent==80 && second.SpeedPercent==120 &&
                    first.Trait==Temper.Lively && second.Trait==Temper.Calm &&
                    group.Settings.Choices(a)==ShowBoth && group.Settings.Choices(b)==BadgeChoice.Park,
                    "legacy sizes, speeds, traits and badge switches preserved");
                var panel=new SocialDialog(group);
                try
                {
                    Check(!panel.IsVisible && panel.MotionRate.Items.Count==5 && panel.MotionRate.SelectedIndex==2,
                        "one common selector defaults to 8 FPS");
                    panel.MotionRate.SelectedIndex=4;
                    panel.SaveChoices();
                }
                finally { panel.Close(); }
            }
            using var reverse=Open();
            reverse.Configure([petB,petA],false,false);
            Check(reverse.Space.MotionFps==12 && reverse.Pets.All(p=>p.Actor.Tempo.Fps==12) &&
                reverse.Pets[0].Actor.Options.HighJump && !reverse.Pets[1].Actor.Options.HighJump &&
                reverse.Pets[0].Actor.SpeedPercent==120 && reverse.Pets[1].Actor.SizePercent==75 &&
                reverse.Settings.Choices(a)==ShowBoth && reverse.Settings.Choices(b)==BadgeChoice.Park &&
                reverse.Space.Relationship==Bond.Shy,"reversed selection after restart restores common cadence");
            string stored=File.ReadAllText(file);
            Check(!stored.Contains("Smooth") && !stored.Contains("mock-stage9") && !stored.Contains("fixture-only"),
                "saving preferences drops retired switch and contains no raw identity or access token");
            reverse.Configure([petA],false,false);
            var single=new SocialDialog(reverse);
            try
            {
                if (single.MotionRate.SelectedIndex!=4) throw new Exception("expected shared cadence");
                single.MotionRate.SelectedIndex=1;
                single.SaveChoices();
            }
            finally { single.Close(); }
            using var again=Open();
            again.Configure([petA,petB],false,false);
            Check(again.Settings.Saved && again.Space.MotionFps==6 && again.Pets.All(p=>p.Actor.Tempo.Fps==6)
                && !again.Pets[0].Actor.Options.HighJump && again.Pets[1].Actor.Options.HighJump,
                "solo save changes tempo for both, retaining individual jump switches");
        }
        finally { File.Delete(file); dir.Delete(); }
    }

    // All surfaces and tray callbacks are test doubles. Never show or activate a window.
    private static async Task CheckShutdown(bool viaTray)
    {
        var imageGate=new TaskCompletionSource<Frame>(TaskCreationOptions.RunContinuationsAsynchronously);
        var gate=new TaskCompletionSource<ScheduleData>(TaskCreationOptions.RunContinuationsAsynchronously);
        var feeds=new[]{new Feed(),new Feed()};
        var schedules=new[]{new ScheduleStub{Reply=()=>gate.Task},new ScheduleStub{Reply=()=>gate.Task}};
        var overlays=new List<Surface>();
        feeds[0].Handler=(s,ct)=>s.Motion.Id is 0 or 2 ? Task.FromResult(Sample.Make(s)) : imageGate.Task;
        using var group=new PetGroup(spec=>spec.Character==null ? new SampleFeed(false) : feeds[spec.Name=="A"?0:1],
            (f,i)=>{var surface=new Surface(f,i);overlays.Add(surface);return surface;},
            scheduleFactory:spec=>spec.Character==null ? new ScheduleStub() : schedules[spec.Name=="A"?0:1],time:new Clock());
        var tray=new TrayProbe();
        TrayCommands? menu=null;
        int trayCount=0;
        var gallery=new Gallery(group,(_,commands)=>{menu=commands;trayCount++;return tray;});
        bool ended=false;
        gallery.Closed+=(_,_)=>ended=true;
        gallery.Navigate(StudioPage.Motions);
        gallery.Configure([Demo("A"),Demo("B")],false);
        await Until(()=>overlays.Count==2 && feeds[0].Calls.Count==8 && menu!=null);
        foreach (var p in group.Pets) p.Homework.Configure(ShowBoth);
        await Until(()=>schedules.All(s=>s.Calls==1));
        var imageToken=feeds[0].Token;
        Check(group.Space.Registered==2 && group.Pets.All(p=>p.Actor.Options.HighJump && p.Walking && p.Homework.Scheduled) &&
            gallery.HideButton.Visibility==Visibility.Visible && !gallery.IsVisible,"two walkers running with high jump and pending badge requests");
        if (viaTray)
        {
            gallery.HideViewer();
            Check(!ended && gallery.ReleasedViewer && overlays.All(w=>w.Open) && !tray.Released,
                "explicit hide alone releases previews and keeps both walkers");
            menu!.Exit();
        }
        else gallery.ExitApp();
        Check(ended && gallery.ReleasedViewer && tray.Released && !gallery.Walking && group.Space.Registered==0 &&
            overlays.All(w=>!w.Open) && feeds.All(f=>f.Disposed) && group.Pets.All(p=>p.Actor.Released && p.Homework.Released) &&
            schedules.All(s=>s.Disposed && s.LastToken.IsCancellationRequested) && imageToken.IsCancellationRequested,
            viaTray ? "tray exit closes hidden viewer, two walkers, polling, image loader and tray" :
                "explicit exit terminates both walkers, tray and pending loaders without hiding");
        gate.SetResult(ProgressSample(6));
        imageGate.SetResult(Sample.Make(new Library().Groups[4][0]));
        await Task.Delay(30);
        Check(trayCount==1 && overlays.Count==2 && overlays.All(w=>!w.Open) &&
            group.Pets.All(p=>!p.Loading && !p.Walking && p.Library.Loaded==0 && !p.Homework.Scheduled &&
                p.Homework.Boss==ProgressLine.Empty),"late image and progress responses cannot bring the app back");
    }

    private static async Task CheckHiddenStop()
    {
        using var group=new PetGroup(windows:(f,i)=>new Surface(f,i));
        TrayCommands? menu=null;
        int restored=0;
        var gallery=new Gallery(group,(_,commands)=>{menu=commands;return new TrayProbe();},
            present:_=>restored++);
        bool closed=false;
        gallery.Closed+=(_,_)=>closed=true;
        try
        {
            gallery.Navigate(StudioPage.Motions);
            gallery.Configure(PetSpec.Samples(false),true);
            await Until(()=>gallery.Walking && menu!=null);
            menu!.StopWalks();
            await Until(()=>!group.Current.Loading);
            Check(!closed && restored==1 && !gallery.Walking && group.Current.Library.Loaded==113,
                "hidden solo stop-only restores access to the viewer");
            gallery.Configure(PetSpec.Samples(true),true);
            await Until(()=>group.Pets.All(p=>p.Walking));
            group.Pets[0].SetWalk(false);
            Check(restored==1 && !closed && gallery.Walking,"first individual stop leaves the other pet walking");
            group.Pets[1].SetWalk(false);
            Check(restored==2 && !closed && !gallery.Walking,"last individual stop restores the hidden viewer");
        }
        finally { gallery.Close(); }
    }

    private static async Task CheckStopOnly()
    {
        using var group=new PetGroup(windows:(f,i)=>new Surface(f,i));
        TrayCommands? menu=null;
        var tray=new TrayProbe();
        var gallery=new Gallery(group,(_,commands)=>{menu=commands;return tray;});
        bool closed=false;
        gallery.Closed+=(_,_)=>closed=true;
        try
        {
            gallery.Navigate(StudioPage.Motions);
            gallery.Configure(PetSpec.Samples(true),false);
            await Until(()=>group.Pets.All(p=>p.Walking && !p.Loading));
            menu!.StopWalks();
            Check(!closed && !gallery.Walking && tray.Released && group.Space.Registered==0 &&
                group.Current.Library.Loaded==113 && gallery.HideButton.Visibility==Visibility.Visible,
                "tray stop-walks keeps the main viewer and gallery available");
            gallery.SetAll(true);
            Check(group.Space.Registered==2 && !closed,"walkers can restart after stop-only");
        }
        finally { gallery.Close(); }
    }
}
