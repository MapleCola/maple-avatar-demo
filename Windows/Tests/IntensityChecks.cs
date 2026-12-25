using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckIntensity()
    {
        int start=passed;
        CheckActivityPanel();
        CheckActivityMatrix();
        CheckSwitches();
        Console.WriteLine($"INTENSITY {passed-start} checks");
    }

    private static void CheckActivityPanel()
    {
        var directory=Directory.CreateTempSubdirectory("activity-test-");
        var file=Path.Combine(directory.FullName,"profile.json");
        try
        {
            var specs=PetSpec.Samples(true);
            var p=new Preferences(file);
            string a=p.Identity(specs[0]),b=p.Identity(specs[1]);
            p.Speed(a,85);p.Size(a,115);
            p.Speed(b,125);p.Size(b,60);
            p.Assign(a,Temper.Calm);p.Assign(b,Temper.Lively);p.Assign(a,b,Bond.Rival);
            p.Save();
            var doc=JsonNode.Parse(File.ReadAllText(file))!.AsObject();
            doc["Badges"]=new JsonObject { [a]=2 }; // This obsolete field must not affect activity.
            doc["Options"]=new JsonObject
            {
                [a]=new JsonObject {["HighJump"]=false,["FramesPerSecond"]=16},
                [b]=new JsonObject {["HighJump"]=true,["FramesPerSecond"]=5}
            };
            File.WriteAllText(file,doc.ToJsonString());
            PetGroup Open()=>new(_=>new Feed(),(f,i)=>new Surface(f,i),new Preferences(file));
            using(var g=Open())
            {
                g.Configure(specs,false,false);
                Check(g.Settings.Saved && g.Current.Actor.Options==new WalkOptions(false,16) &&
                    g.Pets[1].Actor.Options==new WalkOptions(true,5),"stage 12 file migrates both missing activities to auto");
                var panel=new SocialDialog(g);
                try
                {
                    ComboBox[] choices=[panel.FirstWalk,panel.FirstJump,panel.FirstClimb,panel.FirstLife,
                        panel.SecondWalk,panel.SecondJump,panel.SecondClimb,panel.SecondLife];
                    string[] labels=["0 끔","1","2","3","4","5 활발"];
                    Check(choices.All(c=>c.SelectedIndex==3 && c.Items.Cast<string>().SequenceEqual(labels)) &&
                        choices.Select(AutomationProperties.GetName).Distinct().Count()==8 &&
                        AutomationProperties.GetName(panel.FirstWalk).EndsWith(" 걷기") &&
                        AutomationProperties.GetName(panel.SecondJump).EndsWith(" 점프") &&
                        AutomationProperties.GetName(panel.FirstClimb).EndsWith(" 밧줄·사다리"),
                        "all eight selectors have six ordered labels and separate names");
                    var root=(FrameworkElement)panel.Content;
                    foreach(int height in new[]{460,800})
                    {
                        var size=new Size(548,height);
                        root.Measure(size);root.Arrange(new Rect(size));root.UpdateLayout();
                        var first=panel.FirstWalk.TransformToAncestor(root).TransformBounds(new Rect(panel.FirstWalk.RenderSize));
                        var second=panel.FirstJump.TransformToAncestor(root).TransformBounds(new Rect(panel.FirstJump.RenderSize));
                        var save=panel.ApplyButton.TransformToAncestor(root).TransformBounds(new Rect(panel.ApplyButton.RenderSize));
                        Check(!panel.IsVisible && choices.All(c=>c.ActualWidth>=86 && c.ActualHeight>=32) &&
                            first.Right<=second.Left && save.Bottom<=height+.1 && save.Top>second.Bottom &&
                            save.Width>50 && panel.Choices.ViewportHeight>180 && (height>500 || panel.Choices.ScrollableHeight>0),
                            $"hidden layout {height} keeps save accessible, choices readable and separate");
                        Console.WriteLine($"PANEL height={height} width={first.Width:F0} scroll={panel.Choices.ScrollableHeight:F0} save={save.Bottom:F0}");
                    }
                    panel.FirstWalk.SelectedIndex=0;
                    panel.FirstJump.SelectedIndex=5;
                    panel.FirstClimb.SelectedIndex=0;
                    panel.SecondClimb.SelectedIndex=4;
                    panel.SecondWalk.SelectedIndex=1;
                    panel.SecondJump.SelectedIndex=2;
                    panel.SaveChoices();
                }
                finally{panel.Close();}
            }
            using(var reverse=Open())
            {
                reverse.Configure([specs[1],specs[0]],false,false);
                var blue=reverse.Pets[1].Actor;
                var violet=reverse.Pets[0].Actor;
                Check(blue.Options==new WalkOptions(false,16,Intensity.Off,Intensity.High,Climbing:Intensity.Off) &&
                    violet.Options==new WalkOptions(true,5,Intensity.Low,Intensity.Normal,Climbing:Intensity.Brisk) &&
                    blue.SpeedPercent==85 && blue.SizePercent==115 && violet.SpeedPercent==125 && violet.SizePercent==60 &&
                    reverse.Space.Relationship==Bond.Rival && blue.Trait==Temper.Calm && violet.Trait==Temper.Lively &&
                    !reverse.Pets.Any(p=>p.Homework.Scheduled),"reversed restart retains individual options and ignores old display settings");
                var panel=new SocialDialog(reverse);
                try
                {
                    Check(panel.FirstWalk.SelectedIndex==1 && panel.FirstJump.SelectedIndex==2 &&
                        panel.SecondWalk.SelectedIndex==0 && panel.SecondJump.SelectedIndex==5 &&
                        panel.FirstClimb.SelectedIndex==4 && panel.SecondClimb.SelectedIndex==0,
                        "reopened hidden settings bind by identity after reordering");
                }
                finally { panel.Close(); }
            }
            using(var solo=Open())
            {
                solo.Configure([specs[0]],false,false);
                var panel=new SocialDialog(solo);
                try
                {
                    Check(panel.Tiles.Columns==1 && panel.SecondTile.Visibility==Visibility.Collapsed &&
                        panel.SecondWalk.Items.Count==0 && panel.FirstJump.Items.Count==6,
                        "single-pet panel hides and skips the unused tile");
                    panel.FirstWalk.SelectedIndex=2;
                    panel.FirstJump.SelectedIndex=0;
                    panel.SaveChoices();
                }
                finally{panel.Close();}
            }
            var saved=new Preferences(file);
            Check(saved.Options(a)==new WalkOptions(false,16,Intensity.Normal,Intensity.Off,Climbing:Intensity.Off) &&
                saved.Options(b)==new WalkOptions(true,5,Intensity.Low,Intensity.Normal,Climbing:Intensity.Brisk),
                "single save and restart leave absent pet intact");
            var data=File.ReadAllText(file);
            Check(!specs.Any(spec=>data.Contains(spec.Name)) && !data.Contains("fixture-only"),
                "only numeric levels persisted under existing opaque identifiers");
            foreach(string bad in new[]{"-1","999","1.25","null","true","[]","{}","\"broken\""})
            {
                var broken=JsonNode.Parse(data)!;
                broken["Options"]![a]!["Walking"]=JsonNode.Parse(bad);
                broken["Options"]![b]!["Jumping"]=JsonNode.Parse(bad);
                File.WriteAllText(file,broken.ToJsonString());
                var restored=new Preferences(file);
                if(!restored.Saved || restored.Options(a)!=new WalkOptions(false,16,Intensity.Auto,Intensity.Off,Climbing:Intensity.Off) ||
                    restored.Options(b)!=new WalkOptions(true,5,Intensity.Low,Intensity.Auto,Climbing:Intensity.Brisk) || restored.Size(a)!=115)
                    throw new Exception("damaged activity erased sibling options");
            }
            Check(true,"eight malformed field types default independently to auto");
        }
        finally { File.Delete(file);directory.Delete(); }
    }

    private readonly record struct ActivityStats(double Distance,int Skips,int Jumps,int Climbs,double Speed);
    private static void CheckActivityMatrix()
    {
        var cache=new Library();
        foreach(int id in new[]{6,8,9})
            foreach(var slot in cache.Groups[id]) cache.Store(slot,Sample.Make(slot));
        ActivityStats Run(WalkOptions options,int layout,uint? idleMs,bool automatic=false,bool homeVisible=true)
        {
            var walk=options.Walking;
            var jump=options.Jumping;
            var w=Layout12();
            w.IdleMs=idleMs;
            w.Windows=layout switch
            {
                1=>[w.Edge(101,0,1220,3439,150)],
                2=>[w.Edge(102,1100,306,1210,713)],
                _=>[]
            };
            var t=new Hiker(w,seed:415,images:cache);
            var a=t.Actor;
            a.Options=options;
            a.SpeedPercent=100;
            if(automatic)
            {
                t.Space.Plan.Automatic=true;
                t.Space.Plan.SetHome(1,homeVisible);
                t.Space.Plan.HomeScreen=homeVisible ? w.Floor.Work : Rect.Empty;
                if(HomeRoom.Bounds(t.Space.Plan,w.Floor).IsEmpty==homeVisible)
                    throw new Exception("wrong home visibility for this floor");
                a.SizePercent=Preferences.DefaultSizePercent;
            }
            t.Tick();
            t.Drop(new Point(1103,1392));
            int skips=0,jumps=0,climbs=0;
            double speed=0;
            for(int i=0;i<12000;i++)
            {
                double before=a.Walked;
                var prev=t.At.Foot;
                var r=t.Tick();
                if(layout==2)RepeatVerticalTrip(w,r);
                speed=Math.Max(speed,(a.Walked-before)/.05);
                if(r.Foot.Mode==TravelMode.Skip && prev.Mode!=TravelMode.Skip) skips++;
                if(r.Foot.Mode==TravelMode.Land && prev.Mode==TravelMode.Jump) jumps++;
                if(r.Foot.Mode==TravelMode.Climb && prev.Mode!=TravelMode.Climb) climbs++;
                if(walk==Intensity.Off && (a.Approach!=null || a.Walked!=0 || Math.Abs(a.X-1103)>.001))
                    throw new Exception($"disabled horizontal walk {layout} {a.X} {r.Foot.Mode}");
                if(jump==Intensity.Off && (r.Foot.Flying || a.Rail!=null || a.Booking!=null || a.Rails.Active ||
                    r.Foot.Mode is TravelMode.Climb or TravelMode.Prepare || r.Foot.Ground.Id!=0))
                    throw new Exception($"disabled excursion {layout}");
                if(!r.Foot.Flying && !r.Climbing.HasValue && r.Foot.Mode!=TravelMode.Prepare &&
                    !r.Foot.Ground.Supports(r.Foot.X)) throw new Exception("walk escaped ground");
            }
            if(jump==Intensity.Off && w.Scans>1) throw new Exception("unnecessary decision scans while off");
            if(Math.Abs(t.Scene.Pace-(idleMs==0 ? 1 : UserPace.Neutral))>1e-6)
                throw new Exception("unexpected input pace");
            return new(a.Walked,skips,jumps,climbs,speed);
        }
        Intensity[] levels=[Intensity.Off,Intensity.Low,Intensity.Normal,Intensity.Auto,Intensity.Brisk,Intensity.High];
        // Unavailable idle samples keep the original neutral timing. At
        // 0 ms every sample reports fresh input, lengthening normal walks
        // and shortening their pauses without raising the speed limit.
        foreach(uint? idleMs in new uint?[]{null,0})
        {
            string input=idleMs==null ? "neutral" : "continuous";
            var rows=new Dictionary<(Intensity,Intensity),ActivityStats>();
            foreach(var walk in levels)
            foreach(var jump in levels)
            {
                var options=new WalkOptions(true,10,walk,jump);
                var bare=Run(options,0,idleMs);
                var windows=Run(options,1,idleMs);
                var rail=Run(options,2,idleMs);
                var row=bare with {Jumps=windows.Jumps,Climbs=rail.Climbs};
                rows.Add((walk,jump),row);
                Console.WriteLine($"MATRIX walk={walk} jump={jump} distance={row.Distance:F1} walking={row.Distance/450:F2}% peak={row.Speed:F1} skip={row.Skips} jump={row.Jumps} climb={row.Climbs} input={input}");
                if(walk==Intensity.Off ? row.Distance!=0 : row.Distance<5000 || Math.Abs(row.Speed-75)>1e-6)
                    throw new Exception("walking activity or speed");
                if(jump==Intensity.Off ? row.Jumps+row.Skips+row.Climbs!=0 : Math.Min(row.Skips,Math.Min(row.Jumps,row.Climbs))<1)
                    throw new Exception("missing action or unexpected motion");
            }
            Check(rows.Count==36,$"{input} input, 36 activity combinations in three layouts each, 600s per layout");
            foreach(var jump in levels)
            {
                double Share(Intensity walk)=>rows[(walk,jump)].Distance/450;
                if(idleMs==null)
                    Check(Share(Intensity.Low)+18<Share(Intensity.Normal) &&
                        Share(Intensity.Normal)+10<Share(Intensity.High),
                        $"neutral walking duty rises by over 18 and 10 points at {jump} jump setting");
                else
                    Check(Share(Intensity.Low)<Share(Intensity.Normal) &&
                        Share(Intensity.Normal)<Share(Intensity.High),
                        $"continuous input preserves walking order and speed at {jump} jump setting");
            }
            foreach(var walk in levels)
            {
                var low=rows[(walk,Intensity.Low)];
                var normal=rows[(walk,Intensity.Normal)];
                var high=rows[(walk,Intensity.High)];
                Check(low.Skips<normal.Skips && normal.Skips<high.Skips &&
                    low.Jumps<normal.Jumps && normal.Jumps<high.Jumps &&
                    low.Climbs<normal.Climbs && normal.Climbs<high.Climbs,
                    $"{input} input, more spontaneous hops, window jumps and rail departures at {walk} walking setting");
            }
        }

        // Other actions can use some of the same 600 seconds. Isolate
        // walking to check all adjacent levels under continuous input.
        double previous=-1;
        foreach(var walk in levels)
        {
            var onlyWalk=new WalkOptions(true,10,walk,Intensity.Off,Intensity.Off,Intensity.Off);
            var stats=Run(onlyWalk,0,0);
            Check(stats.Distance>previous && Math.Abs(stats.Speed-(walk==Intensity.Off ? 0 : 75))<1e-6,
                $"continuous walking order and peak speed at level {walk}");
            previous=stats.Distance;
        }

        // The default global profile uses Auto on every channel. A house
        // on this floor must not change the free walk or the input response.
        ActivityStats DefaultWalk(uint? idleMs,bool visible) =>
            Run(WalkOptions.Default,0,idleMs,automatic:true,homeVisible:visible);
        var neutral=DefaultWalk(null,false);
        var active=DefaultWalk(0,false);
        Check(active.Distance>neutral.Distance && Math.Abs(active.Speed-75)<1e-6 &&
            Math.Abs(neutral.Speed-75)<1e-6,"automatic walking reacts to sustained input at the same peak speed");
        Check(DefaultWalk(null,true)==neutral && DefaultWalk(0,true)==active,
            "showing the house leaves the automatic free walk unchanged at both input levels");
    }
    private static void CheckSwitches()
    {
        WalkOptions still=new(true,10,Intensity.Off,Intensity.Off);
        WalkOptions busy=new(true,10,Intensity.High,Intensity.High);
        Hiker Setup(World world,WalkOptions settings)
        {
            var t=new Hiker(world);
            t.Actor.Options=settings;
            t.Tick();
            return t;
        }
        var w=Layout12();
        var step=w.Edge(37,170,1210,720,170);
        w.Windows=[step];
        var goal=Setup(w,busy);
        goal.Wait(()=>goal.Actor.Approach.HasValue);
        var x=goal.Actor.X;
        goal.Actor.Options=still;
        for(int i=0;i<500;i++) goal.Tick();
        Check(goal.Actor.X==x && goal.Actor.Booking==null && goal.Actor.Approach==null &&
            goal.At.Foot.Ground.Id==0,"turning both off clears walking approach and target without moving");
        goal.Actor.Options=busy;
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Prepare);
        goal.Actor.Options=still;
        goal.Tick();
        Check(goal.At.Foot.Ground.Id==0 && !goal.At.AirFrame && goal.Actor.Booking==null,
            "pending takeoff cancelled before leaving surface");
        goal.Actor.Options=busy;
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Jump);
        var launch=goal.At.Foot;
        goal.Actor.Options=still;
        var next=goal.Tick().Foot;
        Check(next.Mode==TravelMode.Jump && Math.Abs(next.X-launch.X)<30,"airborne jump does not snap on activity change");
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        Check(goal.At.Foot.Ground.Id==37 && goal.Actor.Booking==null && !goal.At.AirFrame,
            "already flying finishes its safe landing");
        var before=goal.Actor.Walked;
        x=goal.Actor.X;
        w.Windows=[w.Edge(37,185,1220,720,170)];
        for(int i=0;i<15;i++) goal.Tick();
        Check(CloseTo(goal.Actor.X,x+15) && goal.At.Foot.Y==1220 && goal.Actor.Walked==before,
            "disabled actor follows a moving window without autonomous travel");
        w.Windows=[];
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Falling);
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        Check(goal.At.Foot.Y==1392 && goal.Actor.Walked==before,"both off still allows safety fall");
        goal.Drop(new Point(736,770));
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        for(int i=0;i<70;i++) goal.Tick();
        Check(goal.Actor.X==736 && !goal.Space.Moving && goal.At.Foot.Y==1392 && goal.Actor.Walked==before,
            "manual drag and gravity still available while both off");
        goal.Actor.Options=busy;
        goal.Wait(()=>goal.Actor.Walked>before+50);
        Check(goal.Actor.X!=736,"restart from placed location after enabling walking");
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Skip);
        goal.Actor.Options=still;
        goal.Wait(()=>goal.At.Foot.Mode==TravelMode.Walking);
        x=goal.Actor.X;
        for(int i=0;i<800;i++) goal.Tick();
        Check(goal.Actor.X==x && goal.At.Foot.Y==1392 && !goal.At.AirFrame,"turning off mid-skip completes one hop only");

        var high=Layout12();
        high.Windows=[high.Edge(3,800,1170,869,714)];
        var off=Setup(high,new(false,7,Intensity.High,Intensity.High));
        for(int i=0;i<1200;i++)
        {
            var r=off.Tick();
            if(r.Foot.Ground.Id!=0 || off.Actor.Approach.HasValue) throw new Exception("bypassed high setting");
        }
        off.Actor.Options=busy with {Jumping=Intensity.Off};
        for(int i=0;i<1500;i++)
        {
            if(i%120==0) high.Windows=[high.Edge(3,700+i%360,1170,869,714)];
            var r=off.Tick();
            if(r.Foot.Mode!=TravelMode.Walking || r.AirFrame) throw new Exception("offer overrode disabled jump");
        }
        Check(off.Actor.Walked>1000 && off.Actor.Booking==null,
            "high permission and activity are independent, including offered windows");

        var railWorld=Layout12();
        railWorld.Windows=[railWorld.Edge(1,1100,306,1210,713)];
        var rail=Setup(railWorld,busy);
        rail.Wait(()=>rail.Actor.Rail!=null && !rail.At.Climbing.HasValue);
        rail.Actor.Options=busy with { Jumping=Intensity.Off };
        rail.Tick();
        Check(rail.Actor.Approach==null && rail.Actor.Rail==null && !rail.Actor.Rails.Active && rail.Actor.Booking==null,
            "cancelled climb approach drops all image and lane reservations");
        rail.Actor.Options=busy;
        rail.Wait(()=>rail.At.Climbing?.Pose.Phase==RailPhase.Edge);
        var last=rail.At.Foot;
        rail.Actor.Options=still;
        var lost=rail.Tick().Foot;
        Check(lost.Mode==TravelMode.Falling && CloseTo(last.X,lost.X) && CloseTo(last.Y,lost.Y) &&
            !rail.Actor.Rails.Active && rail.Actor.Rail==null && rail.Actor.Booking==null,
            "switch off on a side drops at the last contact with all holds released");
        rail.Wait(()=>rail.At.Foot.Mode==TravelMode.Walking);
        Check(rail.At.Foot.Y==1392 && !rail.Actor.InTransit,"climb cancellation settles on the floor");

        var quiet=Setup(railWorld,busy with{Walking=Intensity.Off});
        quiet.Drop(new Point(1750,1392));
        for(int i=0;i<1500;i++)
        {
            var r=quiet.Tick();
            if(r.Foot.X!=1750 || r.Climbing!=null || quiet.Actor.Approach.HasValue) throw new Exception("walked to distant rail");
        }
        Check(quiet.Actor.Walked==0,"no forced approach toward remote rails when walking disabled");

        var duo=Layout12();
        duo.Windows=[];
        var a=new Hiker(duo);
        var b=new Hiker(duo,1,a);
        a.Actor.Options=still;
        b.Actor.Options=busy;
        a.Tick(); b.Tick();
        double ax=a.Actor.X;
        double closest=double.MaxValue;
        for(int i=0;i<6000;i++)
        {
            a.Tick(.05,i>=1500 && i<2100);
            b.Tick();
            closest=Math.Min(closest,Math.Abs(a.Actor.X-b.Actor.X));
            if(a.Actor.X!=ax || a.At.Foot.Flying || a.Actor.Walked>0 || a.At.Action.Rise!=0)
                throw new Exception("stationary pet pushed or jumped");
        }
        Console.WriteLine($"FIXED closest={closest:F2} meetings={a.Space.Count} walk={b.Actor.Walked:F1}");
        Check(b.Actor.Walked>5000 && a.Space.Count>0 && closest>200 && !a.Actor.Idle,
            "stationary peer stays in place through greetings, idle and wake without overlap");

        var stress=Layout12();
        var multi=Setup(stress,busy);
        for(int i=0;i<4000;i++)
        {
            if(i%17==0) multi.Actor.Options=busy with {Walking=(Intensity)(i%5),Jumping=(Intensity)(i/5%5)};
            var at=multi.Tick(i%99==0?4:.05,i%91<6);
            if(!double.IsFinite(at.Foot.Y) || !double.IsFinite(at.Foot.X)) throw new Exception("nonfinite activity state");
        }
        multi.Actor.Options=still;
        for(int i=0;i<140;i++) multi.Tick();
        Check(multi.At.Foot.Mode==TravelMode.Walking && multi.Actor.Booking==null &&
            multi.Actor.Approach==null && multi.Actor.Rail==null && !multi.Actor.Rails.Active,
            "rapid activity edits interleaved with idle and suspended time leave no pending action");
    }
}
