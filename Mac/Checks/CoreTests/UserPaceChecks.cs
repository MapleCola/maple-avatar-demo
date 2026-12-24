using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private sealed class PaceDesktop : IEnvironmentSource
    {
        public uint? IdleMs;
        public int Reads;
        public Reading Read()
        {
            Reads++;
            return new(new DesktopArea(new Rect(0,0,1920,1032),1,Monitor:new Rect(0,0,1920,1080)),IdleMs);
        }
    }

    private static void CheckUserPace()
    {
        var desk=new PaceDesktop();
        var scene=new Scene(desk);
        void SampleAt(double time,uint? age)
        {
            desk.IdleMs=age;
            scene.Update(time,true);
        }
        SampleAt(0,null);
        Check(scene.Pace==UserPace.Neutral && !scene.Resting && !scene.Dozing,
            "missing input starts neutral, without manufacturing a recent event");
        SampleAt(.2,0);
        scene.Update(.2);
        Check(desk.Reads==2 && scene.Pace==UserPace.Neutral,"two lanes share one activity sample");
        for(int i=2;i<=100;i++)SampleAt(i*.2,0);
        double busy=scene.Pace;
        SampleAt(20,0);
        Check(busy>.95 && busy<=1 && scene.Pace==busy,"frequent activity rises smoothly, duplicate timestamps cannot accelerate it");
        double previous=busy;
        for(int i=1;i<300;i++)
        {
            SampleAt(20+i*.2,(uint)i*200);
            if (i>=10 && scene.Pace>=previous || scene.Pace<0 || scene.Pace>1)
                throw new Exception("non-monotone activity decay at "+i);
            previous=scene.Pace;
        }
        SampleAt(79.999,59_999);
        Check(scene.Pace<.03 && !scene.Resting,"a quiet desktop slows gradually before the minute boundary");
        SampleAt(80,60_000);
        Check(scene.Resting && !scene.Dozing && scene.Pace==0,"one minute still starts normal rest");
        SampleAt(139.999,119_999);
        Check(scene.Resting && !scene.Dozing,"a long timer gap cannot start dozing early");
        SampleAt(140,120_000);
        Check(scene.Resting && scene.Dozing,"dozing starts at exactly two minutes");
        SampleAt(141,null);
        Check(scene.Dozing && scene.Pace==0,"briefly missing idle information preserves sleep");
        SampleAt(141.6,null);
        Check(!scene.Resting && !scene.Dozing && scene.Pace==UserPace.Neutral,"extended loss returns to the neutral gait");
        SampleAt(400,180_000);
        SampleAt(400.2,0);
        Check(!scene.Resting && !scene.Dozing && scene.Pace is >0 and <.1,"one input wakes at once without a full-speed burst");
        SampleAt(800,0);
        Check(scene.Pace==UserPace.Neutral,"a suspended clock does not replay a backlog of activity");
        var a=new UserPace();
        var b=new UserPace();
        for(int i=0;i<=600;i++)
        {
            a.Observe(i*.025,0);
            if(i%8==0)b.Observe(i*.025,0);
        }
        Check(Math.Abs(a.Value-b.Value)<1e-10,"sampling the same activity at different cadences cannot change its weight");
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=1;i<=60_000;i++)a.Observe(15+i*.16,(uint)(i%100)*160);
        Check(GC.GetAllocatedBytesForCurrentThread()==start,"60,000 activity samples retain no event list or per-sample allocation");

        foreach(var level in new[]{Intensity.Normal,Intensity.Auto})
        {
            var fast=PacePatrol(level,0);
            var regular=PacePatrol(level,4_000);
            var rare=PacePatrol(level,15_000);
            var quiet=PacePatrol(level,60_000);
            Check(fast.Time>regular.Time && regular.Time>rare.Time && rare.Time>quiet.Time &&
                fast.Distance>regular.Distance && regular.Distance>rare.Distance && rare.Distance>quiet.Distance,
                $"activity changes both the fraction spent walking and actual travel, level {level}");
        }
        Check(PacePatrol(Intensity.Off,0)==(0d,0d),"constant input never overrides disabled walking");
        CheckDozingPair();
        CheckRestContinuity();
        CheckPaceInterruption();
        CheckWakeFromPause();
    }

    private static (double Time,double Distance) PacePatrol(Intensity level,uint period)
    {
        double moving=0,walked=0;
        const double dt=.05;
        foreach(int speed in new[]{75,100,125})
        {
            var desk=new PaceDesktop();
            var scene=new Scene(desk);
            var space=new MeetingSpace(new Random(306));
            var pet=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(407))
            {
                Options=new(false,8,level,Intensity.Off,Intensity.Off,Intensity.Off),SpeedPercent=speed
            };
            space.Attach(pet);
            var motion=new WalkMotion(new(79,116,142,84),0,new Random(809));
            for(uint tick=1;tick<=1180;tick++)
            {
                double now=tick*dt;
                desk.IdleMs=period==0 ? 0 : tick*50%period;
                scene.Update(now);
                double old=pet.Walked;
                motion.Advance(scene,scene.Area!.Value,pet,default,false,false,dt,now);
                double travel=pet.Walked-old;
                if (pet.Pace!=scene.Pace || travel>dt*MotionV4.Rate(speed)+1e-8 || travel<0)
                    throw new Exception("activity escaped the selected speed limit");
                if(travel>0)moving+=dt;
            }
            walked+=pet.Walked;
        }
        Console.WriteLine($"PACE {level} idle period={period}ms walk={moving/3:F2}s of 59s distance={walked/3:F1}");
        return (moving,walked);
    }

    private static void CheckDozingPair()
    {
        var desk=new PaceDesktop{IdleMs=120_000};
        var scene=new Scene(desk);
        var space=new MeetingSpace(new Random(14));
        var pets=new Walker[2];
        var clocks=new WalkCycle[2];
        var rests=new RestFrames[2];
        var motions=new WalkMotion[2];
        var positions=new double[2];
        var closed=new bool[2];
        int together=0,apart=0;
        for(int i=0;i<2;i++)
        {
            var rest=rests[i]=new RestFrames(new Library());
            rest.Store(rest.Seat,Sample.Make(rest.Seat));
            foreach(var slot in rest.Expressions)rest.Store(slot,Sample.Make(slot));
            clocks[i]=new WalkCycle(i,new Random(33+i));
            motions[i]=new WalkMotion(new(79,116,142,84),i,new Random(37+i));
            pets[i]=new Walker(i,space,new GreetingFrames(rest),()=>{},new Random(41+i));
            space.Attach(pets[i]);
        }
        for(int tick=0;tick<150;tick++)
        {
            double now=tick*.1;
            scene.Update(now);
            for(int i=0;i<2;i++)
            {
                var step=clocks[i].Advance(.1,scene.Resting,rests[i],dozing:scene.Dozing);
                var r=motions[i].Advance(scene,scene.Area!.Value,pets[i],step,scene.Resting,false,.1,now);
                if(tick==0)positions[i]=pets[i].X;
                if(!pets[i].Dozing || !r.Sitting || !step.Seated || r.Action.Extra!=step.Extra ||
                    pets[i].Walked!=0 || positions[i]!=pets[i].X)
                    throw new Exception($"dozing moved the pet or lost its seat at lane {i}, tick {tick}");
                closed[i]=r.Action.Extra==rests[i].Expressions[1].Frame;
            }
            if(closed[0] && closed[1])together++;
            if(closed[0]!=closed[1])apart++;
        }
        Check(together>65 && apart>10,"both pets nod off together with independent eyelids and planted feet");
        desk.IdleMs=0;
        scene.Update(15,true);
        for(int i=0;i<2;i++)
        {
            var step=clocks[i].Advance(.05,scene.Resting,rests[i],dozing:scene.Dozing);
            var r=motions[i].Advance(scene,scene.Area!.Value,pets[i],step,scene.Resting,true,.05,15);
            Check(step.Waking && !pets[i].Dozing && !r.Sitting && r.Action.Extra==null && pets[i].X==positions[i],
                $"input wakes lane {i} in place before walking");
        }
        var missing=new RestFrames(new Library());
        var cycle=new WalkCycle(0,new Random(8));
        WalkStep Doze(Intensity level=Intensity.Auto)=>cycle.Advance(.1,true,missing,1,level,true);
        Check(Doze() is {Seated:false,Extra:null},"a missing seat never applies seated alignment to a standing sprite");
        missing.Store(missing.Seat,Sample.Make(missing.Seat));
        Check(Doze() is {Seated:true} fallback && fallback.Extra==missing.Sitting,
            "a missing blink falls back to the seated frame without another request");
        Check(Doze(Intensity.Off) is {Seated:false,Extra:null},"dozing respects disabled lifestyle gestures");
    }

    private static void CheckRestContinuity()
    {
        var desk=new PaceDesktop{IdleMs=0};
        var scene=new Scene(desk);
        var space=new MeetingSpace(new Random(60));
        var library=new Library();
        var rest=new RestFrames(library);
        rest.Store(rest.Seat,Sample.Make(rest.Seat));
        foreach(var s in rest.Expressions)rest.Store(s,Sample.Make(s));
        var smile=rest.SeatedSlot(Greeting.Smile)!;
        var ordinary=Sample.Make(library.Groups[0][0]);
        var pet=new Walker(0,space,new GreetingFrames(rest),()=>{},new Random(61))
        {
            Trait=Temper.Calm,Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.High,Intensity.Off)
        };
        space.Attach(pet);
        var motion=new WalkMotion(new(79,116,142,84),0,new Random(62));
        var clock=new WalkCycle(0,new Random(63));
        double now=0;
        WalkResult Next(uint ms)
        {
            desk.IdleMs=ms;
            now+=.1;
            scene.Update(now,true);
            bool returned=!scene.Resting && clock.Resting;
            var step=clock.Advance(.1,scene.Resting,rest,pet.Tempo.Scale,pet.Options.Lifestyle,scene.Dozing,pet.LastSitting);
            return motion.Advance(scene,scene.Area!.Value,pet,step,scene.Resting,returned,.1,now);
        }
        SpriteLayout Draw(WalkResult r,bool reserve) =>
            SpriteLayout.Plan(motion.DisplayArea,r,ordinary,r.Picture(null),reserve);
        var previous=Next(0);
        for(int i=0;i<1200 && !previous.Sitting;i++) previous=Next(0);
        Check(previous.Sitting && pet.LastSitting,"an actual seated life gesture can enter the idle clock");
        var win=Draw(previous,true);
        var mac=Draw(previous,false);
        bool pending=false,smiled=false,blinked=false,dozed=false;
        for(uint i=0;i<=700;i++)
        {
            var r=Next(60_000+i*100);
            var w=Draw(r,true);
            var m=Draw(r,false);
            if (!w.Seated || !m.Seated || w.Center!=win.Center || m.Center!=mac.Center ||
                w.ContactY!=win.ContactY || m.ContactY!=mac.ContactY || w.Image!=m.Image ||
                w.Image==rest.Expressions[3].Frame || !pet.LastSitting)
                throw new Exception("seated anchor or pose changed at rest tick "+i);
            if(smile.Pending && rest.Next()==smile)
            {
                pending=w.Image==rest.Sitting;
                rest.Store(smile,Sample.Make(smile));
            }
            smiled|=w.Image==smile.Frame;
            blinked|=!pet.Dozing && w.Image==rest.Expressions[1].Frame;
            dozed|=pet.Dozing && w.Image==rest.Expressions[1].Frame;
        }
        Check(pending && smiled && blinked && dozed,
            "a pending seated smile, blink and shared nap preserve both desktop contact heights for 701 ticks");
        Check(!Next(0).Sitting && !pet.LastSitting,"intentional waking still releases the idle seat");
    }

    private static void CheckWakeFromPause()
    {
        var desk=new PaceDesktop{IdleMs=45_000};
        var scene=new Scene(desk);
        var space=new MeetingSpace(new Random(121));
        var rest=new RestFrames(new Library());
        var pet=new Walker(0,space,new GreetingFrames(rest),()=>{},new Random(122))
        {
            Options=new(false,8,Intensity.Low,Intensity.Off,Intensity.Off,Intensity.Off)
        };
        space.Attach(pet);
        var clock=new WalkCycle(0,new Random(123));
        var motion=new WalkMotion(new(79,116,142,84),0,new Random(124));
        double now=0;
        void Tick(uint idle)
        {
            desk.IdleMs=idle;
            now+=.05;
            scene.Update(now,true);
            bool returned=!scene.Resting && clock.Resting;
            var s=clock.Advance(.05,scene.Resting,rest,1,pet.Options.Lifestyle,scene.Dozing);
            motion.Advance(scene,scene.Area!.Value,pet,s,scene.Resting,returned,.05,now);
        }
        for(uint i=1;i<=64;i++)Tick(45_000+i*50);
        double before=pet.Walked;
        Tick(48_250);
        if (before<=0 || pet.Walked!=before)throw new Exception("not in a walking break");
        Tick(120_000);
        int ticks=0;
        while(pet.Walked==before && ticks<24) {Tick(0); ticks++;}
        Check(ticks is >7 and <24,"waking clears any remaining long pause from a quiet patrol");
    }

    private static void CheckPaceInterruption()
    {
        var desk=new PaceDesktop{IdleMs=48_000};
        var scene=new Scene(desk);
        var rest=new RestFrames(new Library());
        rest.Store(rest.Seat,Sample.Make(rest.Seat));
        var space=new MeetingSpace(new Random(155));
        var pet=new Walker(0,space,new GreetingFrames(rest),()=>{},new Random(156));
        space.Attach(pet);
        var clock=new WalkCycle(0,new Random(157));
        var motion=new WalkMotion(new(79,116,142,84),0,new Random(158));
        double now=0;
        WalkResult Next()
        {
            now+=.05;
            scene.Update(now,true);
            var step=clock.Advance(.05,scene.Resting,rest,dozing:scene.Dozing,alreadySeated:pet.LastSitting);
            return motion.Advance(scene,scene.Area!.Value,pet,step,scene.Resting,false,.05,now);
        }
        var first=Next();
        var drawing=SpriteLayout.Plan(motion.DisplayArea,first,Sample.Make(rest.MotionFrames(0)[0]),null);
        pet.Press(now);
        double start=pet.Walked;
        for(int i=0;i<16;i++)Next();
        Check(pet.Walked==start && pet.Pace<.1,"a quiet pace never advances the stride under a held press");
        pet.ReleasePress();
        if(!space.BeginDrag(pet,drawing.Center,now))throw new Exception("pace drag failed");
        motion.Grab(new Point(drawing.Center,drawing.ContactY),drawing,first.Path.Scale,first.Action.Pose);
        motion.Move(new Point(628,420));
        desk.IdleMs=0;
        for(int i=0;i<9;i++)
            if(Next().Foot.Mode!=TravelMode.Held || pet.Walked!=start)throw new Exception("input moved a held stride");
        motion.Drop(scene,pet,now);
        space.SetMove(false,now);
        desk.IdleMs=120_000;
        bool fell=false,landed=false;
        WalkResult r=default;
        for(int i=0;i<100;i++)
        {
            r=Next();
            if(r.Sitting)break;
            fell|=r.Foot.Mode==TravelMode.Falling;
            landed|=r.Foot.Mode==TravelMode.Land;
        }
        Check(fell && landed && r.Foot.Mode==TravelMode.Walking && r.Sitting && pet.Walked==start,
            "a full idle reading during a dropped flight leaves fall and landing intact before dozing");
    }
}
