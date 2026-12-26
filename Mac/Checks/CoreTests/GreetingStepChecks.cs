using System.Windows;

namespace Avatar;

internal static class GreetingStepChecks
{
    private sealed class Draw(Bond bond):Random(22)
    {
        private int roll;
        public override int Next(int bound)=>roll++==1 ? (int)bond : 0;
    }

    private sealed class Trial
    {
        internal readonly MeetingSpace Space;
        internal readonly Walker[] Pets;
        internal readonly Corridor Floor;
        internal readonly WalkTrack Path;
        internal readonly double Gap;

        internal Trial(DayMode mode,Bond bond,int size,int speed,double dpi,int side)
        {
            var area=new DesktopArea(new Rect(0,0,4500,1200),dpi);
            Path=WalkTrack.Place(area,new Rect(116,108,68,92),0,out _,false,size);
            Floor=Corridor.For(area,Path,false);
            Space=new MeetingSpace(new Draw(bond));
            Space.Plan.Automatic=true;
            Space.Plan.SetHome(1,false);
            Space.Plan.Choose(mode,area with {Target=71,Frame=new Rect(3700,80,640,1120)},0);
            Pets=Enumerable.Range(0,side==0 ? 2 : 3).Select(i=>
            {
                var frames=new GreetingFrames(new RestFrames(new Library()));
                foreach(var slot in frames.Slots)slot.Frame=Sample.Make(slot);
                var pet=new Walker(i,Space,frames,()=>{},new Random(900+i))
                    {SizePercent=size,SpeedPercent=speed,Trait=Temper.Steady,Occluded=true};
                Space.Attach(pet);
                pet.Advance(Floor,Path,default,false,0,0);
                return pet;
            }).ToArray();
            Gap=MeetingSpace.Threshold(Pets[0],Pets[1]);
            double radius=side==0 ? .64 : .41;
            foreach(var pet in Pets)
            {
                double offset=pet.Lane==2 ? -side*.63 : pet.Lane==0 ? -radius : radius;
                pet.Place(Floor,1700+offset*Gap,false);
                pet.Occluded=false;
            }
        }

        internal Performance Tick(int lane,double now,double dt)=>
            Pets[lane].Advance(Floor,Path,default,false,dt,now,false);
    }

    // The third passer is close to the outside shoulder. Both partners
    // must clear the same side before turning to face each other.
    private static bool Together(DayMode mode,int side,bool reverse,int size,int speed,double dpi)
    {
        var t=new Trial(mode,Bond.Friend,size,speed,dpi,side);
        var initial=t.Pets.Select(p=>p.X).ToArray();
        var frames=new HashSet<int>[] {[],[]};
        t.Space.Evaluate(t.Pets[side>0 ? 1:0],1);
        if(!t.Space.IsReacting(t.Pets[0]) || !t.Space.IsReacting(t.Pets[1]) ||
            t.Space.IsReacting(t.Pets[2]) || t.Pets.Where((p,i)=>p.X!=initial[i]).Any())return false;
        // The passer continues out of view and cannot start a second
        // encounter on the exact tick this exchange ends.
        t.Pets[2].Place(t.Floor,3000,false);
        double duration=t.Space.MeetingFor(t.Pets[0])!.Value.Duration;
        double now=1,lastMove=1;
        int together=0;
        bool answered=false;
        for(int tick=0;tick<500;tick++)
        {
            double dt=tick%3==0 ? .016 : tick%3==1 ? .025 : .04;
            now+=dt;
            int moved=0;
            for(int i=0;i<2;i++)
            {
                int lane=reverse ? 1-i : i;
                var p=t.Pets[lane];
                double before=p.X,walked=p.Walked;
                var pose=t.Tick(lane,now,dt);
                if(!t.Space.IsReacting(p))
                    return together>=3 && answered && now-lastMove>=duration-1e-6 &&
                        frames.All(f=>f.Count>=2) && !t.Space.Reacting;
                double dx=p.X-before;
                if(Math.Abs(dx)<1e-7)
                {
                    if(pose.Extra!=null || pose.Rise>0)answered=true;
                    continue;
                }
                if(PhaseInvalid(pose,p,dx,walked,dt) || answered)return false;
                frames[lane].Add(pose.Pose.Index);
                moved++;
                lastMove=now;
            }
            if(moved==2)together++;
        }
        return false;

        bool PhaseInvalid(Performance pose,Walker p,double dx,double walked,double dt)=>
            dx*side<0 || Math.Abs(dx)>MotionV4.Rate(speed)*t.Path.TravelScale*dt+1e-6 ||
            Math.Abs(p.Walked-walked-Math.Abs(dx)/t.Path.TravelScale)>1e-6 ||
            pose.Pose.Index is <3 or >6 || pose.Pose.Right!=(side>0) ||
            pose.Perched || pose.Extra!=null || pose.Rise!=0 || pose.Center!=p.X;
    }

    private static bool Sway(Bond bond)
    {
        var t=new Trial(DayMode.Free,bond,80,100,1,0);
        // Explicit relationships are a manual walking setting. A random
        // invitation in automatic mode can no longer force one.
        t.Space.Plan.Automatic=false;
        t.Space.SetPair(0,1,bond,NoticeRange.Normal);
        double x=t.Pets[0].X,low=x,high=x;
        for(int i=0;i<78;i++)
        {
            var a=t.Tick(0,1+i*.025,.025);
            t.Tick(1,1+i*.025,.025);
            if(t.Pets[0].X!=x || t.Pets[0].Walked!=0 || a.Pose.Index>=3)return false;
            low=Math.Min(low,a.Center);
            high=Math.Max(high,a.Center);
        }
        return bond==Bond.Shy ? low<x-5 && high==x : low<x-1 && high>x+1;
    }

    internal static void Run()
    {
        foreach(var mode in new[]{DayMode.Free,DayMode.Game,DayMode.Boss,DayMode.Hunt})
        foreach(int side in new[]{-1,1})
        foreach(bool reverse in new[]{false,true})
            Checks.Check(Together(mode,side,reverse,80,100,1) &&
                         Together(mode,side,reverse,150,75,2) &&
                         Together(mode,side,reverse,50,125,1),
                $"walk into greetings {mode} side {side} reverse {reverse}");
        foreach(var bond in new[]{Bond.Rival,Bond.Shy})
            Checks.Check(Sway(bond),$"keep a small gesture in place {bond}");
        var close=new Trial(DayMode.Free,Bond.Friend,80,100,1,0);
        close.Pets[1].Place(close.Floor,close.Pets[0].X+close.Gap-4,false);
        var a=close.Tick(0,1,.025);
        var b=close.Tick(1,1,.025);
        Checks.Check(close.Pets[0].Walked>0 && close.Pets[1].Walked>0 && a.Pose.Right && !b.Pose.Right &&
            close.Tick(0,1.025,.025).Pose.Right && !close.Tick(1,1.025,.025).Pose.Right,
            "a tiny meeting backstep keeps both partners facing each other");
        var interrupted=new Trial(DayMode.Free,Bond.Friend,80,100,1,1);
        interrupted.Tick(1,1,.025);
        var pet=interrupted.Pets[0];
        Checks.Check(interrupted.Space.IsReacting(pet) && interrupted.Space.BeginDrag(pet,pet.X,1.03) &&
            !interrupted.Space.Reacting && interrupted.Pets.All(p=>p.Reaction==null),
            "drag ends a moving greeting for both partners");
    }
}
