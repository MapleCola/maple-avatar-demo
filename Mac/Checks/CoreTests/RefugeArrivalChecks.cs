using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Reach an already learned spot through the regular destination picker,
    // not by calling the sitting behavior or placing the walker at the goal.
    private static void CheckRefugeArrival()
    {
        CheckInterruptedRefugeWalk();
        foreach (var level in new[]{Intensity.Low,Intensity.High})
        foreach (bool ledge in new[]{false,true})
        foreach (bool fromRight in new[]{true,false})
        {
            var area=new DesktopArea(new Rect(0,0,1600,900),1);
            var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _,true);
            var route=Corridor.For(area,path,false);
            if(ledge)route=route with{Platform=route.Platform with{Window=81,Floor=680}};
            var rest=new RestFrames(new Library());
            rest.Store(rest.Seat,Sample.Make(rest.Seat));
            foreach(var blink in rest.Expressions.Take(3))rest.Store(blink,Sample.Make(blink));
            var group=new MeetingSpace();
            int requests=0;
            var pet=new Walker(0,group,new GreetingFrames(rest),()=>requests++,new RefugeRoll()) {
                Options=new(false,Walking:Intensity.Auto,Lifestyle:level)
            };
            group.Attach(pet);
            pet.Advance(route,path,default,false,0,0);
            pet.X=fromRight ? 1100:500;
            double home=fromRight ? 160:1440;
            for(int i=0;i<3;i++)pet.Refuge.Rested(route,home);
            string learned=pet.Refuge.Snapshot;
            bool arrived=false,departed=false;
            int seated=0,atHome=0;
            for(int i=1;i<=700;i++)
            {
                var view=pet.Advance(route,path,default,false,.025,i*.025);
                pet.LastSitting=view.Perched;
                if(pet.X==home)
                {
                    arrived=true;
                    if(++atHome==40 && pet.Life.Current!=BreakPose.Sit)
                        throw new Exception($"missed the seat after one second at {home}: {pet.Life.Current}, level={level}");
                }
                else if(arrived){departed=true;break;}
                if(!arrived || !view.Perched)continue;
                if(view.Center!=home || view.Rise!=0 || view.Extra?.Art!=7 ||
                    view.Pose.Right!=fromRight || !pet.Life.Busy)
                    throw new Exception($"unstable refuge pose at tick {i}, {view.Center} ledge={ledge}");
                seated++;
            }
            Check(arrived && departed && seated>=40 && requests==0 && learned==pet.Refuge.Snapshot,
                $"homecoming on {(ledge?"ledge":"floor")} from {(fromRight?"right":"left")} sits facing open space, leaves and never reinforces itself ({seated} ticks, {level})");
        }
    }

    private static void CheckInterruptedRefugeWalk()
    {
        var area=new DesktopArea(new Rect(0,0,1600,900),1);
        var path=WalkTrack.Place(area,new Rect(120,108,68,92),0,out _,true);
        var route=Corridor.For(area,path,false);
        var group=new MeetingSpace();
        var pet=new Walker(0,group,new GreetingFrames(new RestFrames(new Library())),()=>{},new RefugeRoll());
        group.Attach(pet);
        pet.Options=new(false,Walking:Intensity.Auto,Lifestyle:Intensity.Low);
        pet.Advance(route,path,default,false,0,0);
        pet.X=1100;
        for(int i=0;i<3;i++)pet.Refuge.Rested(route,130);
        int tick=0;
        void Step()=>pet.Advance(route,path,default,false,.025,++tick*.025);
        while(tick<200 && pet.Walked<42)Step();
        Check(pet.X>160 && CloseTo(pet.X-pet.Remaining,160),"homecoming began before the interruption");
        var evidence=pet.Refuge.Snapshot;
        pet.PassingBehind=true;
        Step();
        pet.PassingBehind=false;
        Check(pet.Refuge.Snapshot==evidence && pet.Refuge.Visit(pet,Ground.Of(route),new RefugeRoll())==160,
            "homecoming interrupted by cover does not spend the next three breaks on cooldown");
    }
}
