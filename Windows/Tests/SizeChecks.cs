using System;
using System.IO;
using System.Linq;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckSizeAndMotion()
    {
        int initial = passed;
        CheckSizePreferences();
        CheckSizedWalk();
        CheckHighJump();
        Console.WriteLine($"SIZE {passed-initial} checks");
    }

    private static void CheckSizePreferences()
    {
        var dir=Directory.CreateTempSubdirectory("walk-options-");
        var file=Path.Combine(dir.FullName,"fixture.json");
        var one=Demo("local-fixture-1");
        var two=Demo("local-fixture-2");
        PetGroup Group()=>new(_=>new Feed(),(f,i)=>new Surface(f,i),new Preferences(file));
        try
        {
            File.WriteAllText(file,"""{"Salt":"11111111111111111111111111111111","Traits":{},"Speeds":{},"Badges":{},"Pairs":{}}""");
            using (var group=Group())
            {
                group.Configure([one,two],false,false);
                var ui=new SocialDialog(group);
                try
                {
                    Check(!ui.IsVisible && ui.FirstSize.Items.Count==21 && ui.SecondSize.Items.Count==21 &&
                        ui.FirstSize.SelectedIndex==10 && ui.SecondSize.SelectedIndex==10 &&
                        ui.MotionRate.SelectedIndex==2 && ui.SecondHigh.IsChecked==true,
                        "old profile obtains 100 percent size and both motion options without showing the panel");
                    ui.FirstSize.SelectedIndex=0; ui.SecondSize.SelectedIndex=20;
                    ui.MotionRate.SelectedIndex=3; ui.FirstHigh.IsChecked=false;
                    ui.FirstSpeed.SelectedIndex=1; ui.SecondSpeed.SelectedIndex=9;
                    ui.SaveChoices();
                    Check(group.Current.Actor.SizePercent==50 && group.Pets[1].Actor.SizePercent==150 &&
                        group.Current.Actor.Options==new WalkOptions(false,8,Climbing:Intensity.Auto) &&
                        group.Pets[1].Actor.Options==new WalkOptions(true,8,Climbing:Intensity.Auto) && group.Space.MotionFps==10,"independent size, motion and jump choices");
                }
                finally { ui.Close(); }
            }
            using var after=Group();
            after.Configure([two,one],false,false);
            var first=after.Pets[0].Actor;
            var second=after.Pets[1].Actor;
            Check(first.SizePercent==150 && first.SpeedPercent==120 && after.Space.MotionFps==10 &&
                second.SizePercent==50 && second.SpeedPercent==80 && !second.Options.HighJump,
                "saved options follow pet identity across restart and reversed order");
            Check(!File.ReadAllText(file).Contains("local-fixture") && !File.ReadAllText(file).Contains("fixture-only"),
                "no raw account details in size settings");
            after.Configure([one],false,false);
            var single=new SocialDialog(after);
            try
            {
                Check(single.SecondTile.Visibility==Visibility.Collapsed && single.FirstSize.SelectedIndex==0,"solo controls reflect saved size");
                single.FirstSize.SelectedIndex=10;
                single.SaveChoices();
                Check(after.Current.Actor.SizePercent==100 && after.Current.Actor.SpeedPercent==80,"reset size leaves speed unchanged");
            }
            finally { single.Close(); }
            after.Configure(PetSpec.Samples(false),false,false);
            Check(after.Current.Actor.Options==WalkOptions.Default && after.Current.Actor.SizePercent==100,
                "offline sample isolated from other preferences");
            Check(!WalkTrack.ValidSize(49) && !WalkTrack.ValidSize(151) && !WalkTrack.ValidSize(103),"reject invalid size");
        }
        finally { File.Delete(file); dir.Delete(); }
    }

    private static void CheckSizedWalk()
    {
        var image=Sample.Make(new Library().Groups[0][0]);
        var w=new World();
        var tour=new Tour(w,34);
        tour.Actor.SpeedPercent=80;
        tour.Tick();
        tour.Drop(925,1032,image);
        tour.WaitFor(()=>!tour.Actor.InTransit);
        double x=tour.Actor.X, distance=tour.Actor.Walked;
        foreach(var size in new[]{150,50,80,125,100})
        {
            tour.Actor.SizePercent=size;
            var at=tour.Tick(0);
            if (!CloseTo(at.Path.Scale,2*size/100d) || at.Foot.X!=x || at.Foot.Y!=1032 || tour.Actor.Walked!=distance)
                throw new Exception("resize moved contact");
            at=tour.Tick(.05);
            if(!CloseTo(Math.Abs(at.Foot.X-x),6) || !CloseTo(tour.Actor.Walked-distance,3))
                throw new Exception("size scaled user speed");
            x=tour.Actor.X;distance=tour.Actor.Walked;
        }
        Check(true,"live 50 to 150 percent resizing preserves feet, phase and 120 physical pixels/s at 80 percent");
        tour.Actor.SizePercent=50;
        tour.Tick();
        tour.Drop(100,1032,image);
        tour.WaitFor(()=>!tour.Actor.InTransit);
        tour.Actor.SizePercent=150;
        var clamped=tour.Tick(0);
        Check(clamped.Foot.Ground.Supports(clamped.Foot.X) && clamped.Foot.X==clamped.Foot.Ground.Left,
            "enlargement at left edge stays fully on screen");
        var narrow=w.Edge(42,200,710,400);
        WalkTrack.Place(narrow,body71,0,out bool small,true,50);
        WalkTrack.Place(narrow,body71,0,out bool large,true,150);
        Check(small && !large,"size applied to both ledge clearance and width");
        var seat=Sample.Make(new Library().Groups[7][0]);
        int tested=0;
        foreach(double dpi in new[]{1d,1.25,1.5,2})
        foreach(int size in Enumerable.Range(0,21).Select(i=>50+i*5))
        {
            var area=new DesktopArea(new Rect(-3840,-90,3840,2000),dpi,Monitor:new Rect(-3840,-90,3840,2100));
            var path=WalkTrack.Place(area,body71,0,out _,true,size);
            var g=Ground.Of(Corridor.For(area,path,false));
            var sit=new WalkResult(path,new Performance(-1800,0,default,seat),new(g,-1800,g.Y,TravelMode.Walking,0),false,true);
            var drawing=SpriteLayout.Plan(area,sit,image,seat);
            var grip=new Grip(new Point(-1800+5*path.Scale,1200-20*path.Scale),-1800,1200,path.Scale,default);
            grip.Move(new Point(-1200+5*path.Scale,960-20*path.Scale));
            var point=grip.Feet(area,path);
            if (!drawing.Seated || !CloseTo(drawing.ContactY-g.Y,MotionV4.Pixel(11*path.Scale)) ||
                !CloseTo(point.X,-1200) || !CloseTo(point.Y,960)) throw new Exception("scaled anchor drift");
            tested++;
        }
        Check(tested==84,"84 DPI and size combinations keep scaled seat and grip contacts");
        var space=new MeetingSpace(new Random(501));
        var a=new Tour(w,400,0,space);
        var b=new Tour(w,800,0,space,1,a.Scene);
        a.Actor.SizePercent=50;
        b.Actor.SizePercent=150;
        for(int i=0;i<12000;i++){a.Tick();b.Tick();}
        Check(space.Count>0 && a.At.Path.Scale==1 && b.At.Path.Scale==3,"different-sized actors can greet on incidental contact");
    }

    private static void CheckHighJump()
    {
        Tour Start(int seed,double top=540)
        {
            var w=new World();
            w.Windows=[w.Edge(1,550,top,920)];
            var tour=new Tour(w,seed);
            tour.Actor.Options=WalkOptions.Default;
            return tour;
        }
        var high=Start(61);
        high.WaitFor(()=>high.At.Foot.Mode==TravelMode.Jump);
        double nearest=1032, before=high.Actor.Walked;
        while(high.At.Foot.Mode==TravelMode.Jump)
        {
            high.Tick(.025);
            nearest=Math.Min(nearest,high.At.Foot.Y);
            if(high.At.Foot.Y<high.At.Path.AnchorY) throw new Exception("head above work area");
        }
        Check(high.At.Foot.Mode==TravelMode.Land && high.At.Foot.Y==540 && nearest<540 && high.Actor.Walked==before,
            "enabled high arc reaches 540 from 1032 with safe clearance and descending landing");
        high.WaitFor(()=>high.At.Foot.Ground.Id==0 && high.At.Foot.Mode==TravelMode.Walking);
        Check(high.At.Foot.Y==1032,"autonomous walk returns to the floor after a high jump");
        var steps=Start(52);
        steps.World.Windows=[steps.World.Edge(1,100,855),steps.World.Edge(2,920,540)];
        steps.WaitFor(()=>steps.At.Foot.Mode==TravelMode.Jump);
        Check(steps.At.Foot.Ground.Id==1,"normal step wins over a distant high window on a spontaneous trip");
        var unsafeTop=Start(29,160);
        for(int i=0;i<600;i++) if(!SafeFloor(unsafeTop.Tick()) || unsafeTop.Actor.Approach.HasValue) throw new Exception("unsafe ascent");
        Check(true,"insufficient upper space rejects a high jump");
        var lost=Start(73);
        lost.WaitFor(()=>lost.At.Foot.Mode==TravelMode.Jump && lost.At.Foot.Ms>400);
        lost.World.Windows=[];
        lost.WaitFor(()=>lost.At.Foot.Mode==TravelMode.Falling);
        lost.WaitFor(()=>lost.At.Foot.Mode==TravelMode.Walking);
        Check(lost.At.Foot.Y==1032 && lost.At.Foot.Ground.Id==0,"lost high target continues its arc safely to the floor");
        var cancel=Start(89);
        cancel.World.Windows=[];
        for(int i=0;i<10;i++)cancel.Tick();
        cancel.World.Windows=[cancel.World.Edge(2,800,530,1050)];
        cancel.WaitFor(()=>cancel.At.Foot.Mode==TravelMode.Prepare,34);
        cancel.World.Windows=[];
        for(int i=0;i<50;i++)cancel.Tick();
        Check(cancel.At.Foot.Ground.Id==0 && !cancel.Actor.InTransit,
            "newly offered ledge removed before takeoff cannot launch");
        var blocked=Start(108);
        blocked.World.Block=new ScreenBlock(true,null);
        for(int i=0;i<160;i++)blocked.Tick();
        Check(blocked.At.Foot.Mode==TravelMode.Walking && blocked.World.Scans==0,
            "high window cannot override an active menu");
        var present=Start(82);
        present.World.Windows=[];
        for(int i=0;i<10;i++)present.Tick();
        for(int i=0;i<12;i++)
        {
            present.World.Windows=[present.World.Edge(2,850-i*10,500+i*3,950)];
            for(int j=0;j<4;j++) if(present.Tick().Foot.Mode!=TravelMode.Walking) throw new Exception("jumped while window in motion");
        }
        Check(present.World.Scans==0,"bringing a foreground window closer does not trigger continuous enumeration");
        double stop=present.Time;
        present.WaitFor(()=>present.At.Foot.Mode==TravelMode.Prepare,35);
        double delay=present.Time-stop;
        Check(delay>=.3 && delay<1.5 && present.Time<6,"moving a foreground window into reach triggers a priority trip only after settling");
        Console.WriteLine($"OFFER prepareAfterStop={delay:F2}s");
        present.WaitFor(()=>present.At.Foot.Mode==TravelMode.Jump);
        present.Actor.SizePercent=150;
        var prior=present.At.Path.Scale;
        present.Tick();
        Check(prior==present.At.Path.Scale,"resizing during a jump waits for contact");
        present.WaitFor(()=>present.At.Foot.Mode==TravelMode.Walking && present.At.Path.Scale==3);
        Check(present.At.Foot.Y==533 && present.At.Foot.Ground.Id==2,"high offered window reached and resized on landing");
    }
}
