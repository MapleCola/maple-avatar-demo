using System.Windows;

namespace Avatar;

// Watch the actual centres over a whole crossing. Two walkers merely being
// allowed to share one x at rest is not evidence that either can get past.
internal static class PassingChecks
{
    private static void Cross(int n,bool reverse,int leader,int direction,Intensity pace)
    {
        var floor=new DesktopArea(new Rect(-1800,0,1800,1000),1);
        var space=new MeetingSpace(new Random(10));
        space.Plan.Automatic=true;
        space.Plan.SetHome(1,false);
        var people=Enumerable.Range(0,n).Select(i=>new Walker(i,space,
            new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(601+i))
        {
            Options=WalkOptions.Default with { Lifestyle=Intensity.Off, Walking=pace },
            SpeedPercent=i==0 ? 125 : 75, SizePercent=80, Trait=Temper.Steady
        }).ToArray();
        if(leader==0)people[1].Options=people[1].Options with {Walking=Intensity.Off};
        var path=WalkTrack.Place(floor,new Rect(114,106,72,94),0,out _,size:80);
        var route=Corridor.For(floor,path,false);
        foreach(var p in people)space.Attach(p);
        for(int i=0;i<n;i++)
        {
            var p=people[i];
            p.Advance(route,path,default,false,0,0);
            p.NewPath();
            p.Place(route,-900+direction*(i==0 ? -210 : i==1 ? -40 : 300+i*40),false);
            if(i==0 || i==1 && leader!=0)p.Aim(-900+direction*(i==0 ? 750 : leader*735));
            else p.Aim(p.X);
        }
        var order=reverse ? people.Reverse().ToArray():people;
        bool touching=false,passed=false;
        var a=people[0];var b=people[1];
        // At the lowest intensity even a solo walker will pause mid-pass.
        // Compare the real position on every tick with an identical free walk.
        var blank=new MeetingSpace();
        blank.Plan.Automatic=true;
        blank.Plan.SetHome(1,false);
        var alone=new Walker(0,blank,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(601))
            { Options=a.Options,SpeedPercent=a.SpeedPercent,SizePercent=a.SizePercent,Trait=a.Trait };
        blank.Attach(alone);
        alone.Advance(route,path,default,false,0,0);
        alone.NewPath();
        alone.Place(route,a.X,false);
        alone.Aim(a.Approach);
        double old=a.X;
        int stalls=0;
        for(int t=1;t<=1100;t++)
        {
            foreach(var p in order)p.Advance(route,path,default,false,.025,.025*t,false);
            alone.Advance(route,path,default,false,.025,.025*t,false);
            if(Math.Abs(a.X-alone.X)>.0001)throw new Exception($"peer changed {pace} stride at {t}, {a.X} vs {alone.X}");
            var gap=direction*(b.X-a.X);
            if(!passed && Math.Abs(gap)<a.Route.Radius+b.Route.Radius)
            {
                touching=true;
                if(direction*(a.X-old)<=0 && double.IsPositiveInfinity(Activity.Bout(pace)))stalls++;
            }
            ChecksAtStep(a.X-old,direction);
            old=a.X;
            if(gap< -a.Route.Radius-b.Route.Radius){passed=true;break;}
        }
        Checks.Check(touching && passed && stalls==0 && (leader!=0 || Math.Abs(b.X-(-900-direction*40))<.0001),
            $"walk through {pace} n={n} reverse={reverse} leader={leader} dir={direction}: overlap={touching} pass={passed} stalls={stalls}");
    }
    private static void ChecksAtStep(double step,int direction)
    {
        if(direction*step<-.001 || Math.Abs(step)>5.01)
            throw new Exception($"unexpected push during pass {step}");
    }

    private sealed class Roll(bool greet) : Random(17)
    {
        public override int Next(int maxValue)=>greet ? 0 : maxValue-1;
    }
    private static readonly DesktopArea Area=new(new Rect(-1800,0,1800,1000),1);
    private static readonly WalkTrack Path=WalkTrack.Place(Area,new Rect(114,106,72,94),0,out _,size:80);
    private static readonly Corridor Floor=Corridor.For(Area,Path,false);
    private static Walker[] Stroll(int count,bool greet=false,int seed=601)
    {
        var space=new MeetingSpace(new Roll(greet));
        space.Plan.Automatic=true;
        space.Plan.SetHome(1,false);
        var pets=Enumerable.Range(0,count).Select(i=>new Walker(i,space,
            new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(seed+i))
            { SizePercent=80, Trait=Temper.Steady }).ToArray();
        foreach(var p in pets){space.Attach(p);p.Occluded=true;}
        foreach(var p in pets)
        {
            p.Advance(Floor,Path,default,false,0,0);
            p.NewPath();
            p.Place(Floor,-900+p.Lane*250,false);
            p.Pace=.1;
        }
        foreach(var p in pets)p.Occluded=false;
        return pets;
    }

    // No fixed aim or disabled lifestyle. Decline a greeting, then compare
    // every stride with the same slow, free walk on an empty desktop.
    private static void FreePass(bool airborne,bool behind,bool covered)
    {
        var solo=Stroll(1)[0];
        var pets=Stroll(2);
        var a=pets[0];var b=pets[1];
        b.Place(Floor,a.X-.45*MeetingSpace.Threshold(a,b),airborne);
        b.PassingBehind=behind;
        b.Occluded=covered;
        string label=$"free pass air={airborne} behind={behind} covered={covered}";
        for(int tick=1;tick<=36;tick++)
        {
            double time=1+tick*.025;
            var expected=solo.Advance(Floor,Path,default,false,.025,time);
            var step=a.Advance(Floor,Path,default,false,.025,time);
            if(Math.Abs(a.X-solo.X)>.0001 || step.Pose!=expected.Pose || Math.Abs(a.Remaining-solo.Remaining)>.0001)
                throw new Exception($"{label} at {tick}: {a.X}/{a.Remaining} vs {solo.X}/{solo.Remaining}");
        }
        Checks.Check(a.X<b.X && a.Approach==null && a.Space.Count==0 &&
            a.Space.Rolls==(airborne || behind || covered ? 0 : 1),label);
    }

    private static void HiddenStroll()
    {
        bool rested=false;
        for(int seed=1;seed<=8;seed++)
        {
            var solo=Stroll(1,seed:seed)[0];
            var pets=Stroll(3,seed:seed);
            var a=pets[0];
            pets[1].PassingBehind=true;
            pets[2].Occluded=true;
            pets[1].X=a.X-2.5*MeetingSpace.Threshold(a,pets[1]);
            pets[2].X=a.X-.45*MeetingSpace.Threshold(a,pets[2]);
            for(int tick=1;tick<=300;tick++)
            {
                double now=tick*.025;
                var expected=solo.Advance(Floor,Path,default,false,.025,now);
                var step=a.Advance(Floor,Path,default,false,.025,now);
                rested|=solo.Life.Current.HasValue;
                if(step.Pose!=expected.Pose || Math.Abs(a.X-solo.X)>.0001 ||
                    Math.Abs(a.Remaining-solo.Remaining)>.0001 || a.Life.Current!=solo.Life.Current)
                    throw new Exception($"hidden neighbour changed destination or rest at seed {seed}, tick {tick}");
            }
        }
        Checks.Check(rested,"hidden neighbours leave the whole free walk and its breaks unchanged");
    }

    private static void VisibleCrowd()
    {
        var pets=Stroll(3);
        var a=pets[0];var b=pets[1];
        double Pick()=>new WalkGoals(new Random(42)).Destination(Ground.Of(Floor),a.X,false,a.Trait,actor:a);
        b.PassingBehind=pets[2].Occluded=true;
        double clear=Pick();
        b.X=clear;
        double hidden=Pick();
        b.PassingBehind=false;
        double occupied=Pick();
        Checks.Check(hidden==clear && Math.Abs(occupied-clear)>1,
            "a visible group still prefers a free place to stop");
    }

    private static void Greeting(string obstruction,bool between)
    {
        var pets=Stroll(3,true);
        var a=pets[0];var b=pets[1];var third=pets[2];
        double gap=MeetingSpace.Threshold(a,b);
        b.X=a.X+.6*gap;
        double middle=(a.X+b.X)*.5;
        third.Place(Floor,a.X+gap*(between ? .3 : -.75),obstruction=="air");
        third.PassingBehind=obstruction=="behind";
        third.Occluded=obstruction=="covered";
        if(obstruction=="partial")third.PartialCover=77;
        a.Space.Evaluate(a,1);
        for(int tick=1;tick<=40;tick++)
        {
            a.Advance(Floor,Path,default,false,.025,1+tick*.025);
            b.Advance(Floor,Path,default,false,.025,1+tick*.025);
        }
        Checks.Check(a.Space.Count==1 && a.Space.Rolls==1 && a.Space.Other(a)==b &&
            a.Space.IsReacting(b) && !a.Space.IsReacting(third) &&
            Math.Abs((a.X+b.X)*.5-middle)<.001 && Math.Abs(b.X-a.X-gap)<.001,
            $"greeting stays centered with third={obstruction} between={between}");
    }

    private static void ReservedLanding()
    {
        var pets=Stroll(2);
        var ledge=Floor with {Platform=Floor.Platform with { Window=73, Floor=750 }};
        pets[0].Place(ledge,-900,false);
        pets[1].Place(ledge,-950,true,73);
        pets[1].Booking=Ground.Of(ledge);
        Checks.Check(Passage.KeepClear(pets[0]) is {} room && room.Clamp(-900)>-900 &&
            !Passage.CanUse(pets[0],Ground.Of(ledge),-450,ledge.Radius),
            "an incoming booked landing still owns its space during an automatic stroll");

        pets[0].Place(Floor,-900,false);
        pets[1].Place(Floor,-950,true,0);
        Checks.Check(Passage.KeepClear(pets[0])==null &&
            !Passage.CanUse(pets[0],Ground.Of(ledge),-450,ledge.Radius),
            "preparing to jump reserves the window and leaves the departure floor free");
        var wall=Area with {Target=73,Frame=new Rect(-953,500,730,430)};
        var exit=new Ground(73,-880,-300,500,1);
        foreach(bool rope in new[]{false,true})
        {
            var rail=FrameRoute.Make(wall,Ground.Of(Floor),Path,[],-1,rope,exit)
                ?? throw new Exception("missing test rail");
            pets[1].Reserve(rail);
            Checks.Check(Passage.KeepClear(pets[0]) is {} clearance && clearance.Clamp(-900)>-900,
                $"a rail keeps the vertical route clear below its booked window, rope={rope}");
            pets[1].Unbook();
        }
    }

    public static void Run()
    {
        foreach(int n in new[]{2,6})foreach(bool reverse in new[]{false,true})
            foreach(int lead in new[]{0,1,-1})foreach(int direction in new[]{1,-1})
                foreach(var pace in new[]{Intensity.Auto,Intensity.High,Intensity.Low,Intensity.Normal,Intensity.Brisk})
                    Cross(n,reverse,lead,direction,pace);
        ReservedLanding();
        HiddenStroll();
        VisibleCrowd();
        foreach(bool airborne in new[]{false,true})
        {
            FreePass(airborne,false,false);
            FreePass(airborne,true,false);
            FreePass(airborne,false,true);
        }
        foreach(string obstruction in new[]{"behind","covered","partial","air"})
            foreach(bool between in new[]{true,false})Greeting(obstruction,between);
    }
}
