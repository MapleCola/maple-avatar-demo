using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private sealed class RefugeSeatRoll(double draw):Random
    {
        public override double NextDouble()=>draw;
    }

    private static void CheckRefugeSeat()
    {
        var area=new DesktopArea(new Rect(-1600,0,1600,900),1);
        var path=WalkTrack.Place(area,body71,0,out _,true);
        // A short ledge with a different centre from the desktop.
        var ledge=Corridor.For(area,path,false) with { Left=-1450,Right=-850 };
        int requests=0;
        void Request()=>requests++;
        var rest=new RestFrames(new Library(),loadFace:Request);
        var faces=new GreetingFrames(rest);
        var smile=faces.SeatedSlot(Greeting.Smile)!;
        Walker Pet(Temper trait,double pace,double draw)
        {
            var space=new MeetingSpace();
            var pet=new Walker(0,space,faces,Request,new RefugeSeatRoll(draw)) {
                Trait=trait, Options=new(false,Walking:Intensity.Auto,Lifestyle:Intensity.High)
            };
            space.Attach(pet);
            pet.Pace=pace;
            pet.Advance(ledge,path,default,false,0,0);
            pet.X=-1000;
            pet.Life.PrepareMore=Request;
            return pet;
        }
        bool Start(Walker pet,bool right=true)=>pet.Life.TryRestAtRefuge(pet,faces,right);
        var blocked=Pet(Temper.Lively,1,0);
        bool Declined()=>!Start(blocked) && blocked.Life.Current==null && !blocked.Life.Busy;
        Check(Declined(),"no refuge rest without a sitting frame");
        rest.Store(rest.Seat,Sample.Make(rest.Seat));
        blocked.Options=blocked.Options with {Lifestyle=Intensity.Off};
        Check(Declined(),"disabled lifestyle skips the refuge");
        blocked.Options=blocked.Options with {Lifestyle=Intensity.High,Walking=Intensity.Off};
        Check(Declined(),"disabled walking skips the refuge");

        double Run(Temper trait,double pace,double draw,bool warm,bool right=true,Intensity level=Intensity.High)
        {
            var pet=Pet(trait,pace,draw);
            pet.Options=pet.Options with {Lifestyle=level};
            pet.X=right ? -1000:-1300;
            var life=pet.Life;
            string snapshot=pet.Refuge.Snapshot;
            if(!Start(pet,right) || !life.Busy || !life.Restoring || life.Current!=BreakPose.Sit)
                throw new Exception("refuge rest failed to lock");
            const double dt=.025;
            double first=0;
            bool blink=false,smiled=false,neutral=false;
            for(int n=1;n<=325;n++)
            {
                double t=n*dt;
                var result=life.Play(pet,faces,right,dt,t,false,false);
                if(result is not {} action)
                {
                    if(life.Current!=null || life.Busy || !neutral || first<.54 || first>.83 ||
                        t-first<3.37 || t-first>7.03 || pet.Refuge.Snapshot!=snapshot ||
                        warm!=blink || smiled!=(warm && draw==0))
                        throw new Exception($"invalid refuge rest at {first} to {t}, blink {blink}, smile {smiled}");
                    for(int i=1;i<=40;i++)
                        if(life.Play(pet,faces,right,dt,t+i*dt,true,false)!=null)
                            throw new Exception("another life action immediately followed the refuge");
                    return t;
                }
                if(action.Center!=pet.X || action.Rise!=0 || !life.Busy || t<=.1 && action.Pose.Right!=right ||
                    t>=.45 && action.Pose.Right==right)
                    throw new Exception("refuge approach, turn or foot position changed");
                if(!action.Perched)
                {
                    if(first!=0 || action.Extra!=null)throw new Exception("stood up in the middle of resting");
                    continue;
                }
                if(first==0)first=t;
                if(action.Extra is not {Art:7,Walkable:true} frame)
                    throw new Exception("non-seated picture during refuge rest");
                blink|=frame.Expression==6;
                smiled|=frame.Expression==2;
                neutral=frame==rest.Sitting;
                if(n==60 && (Start(pet,right) || life.Elapsed<1.45))
                    throw new Exception("duplicate arrival restarted the current rest");
            }
            throw new Exception("refuge seat never ended");
        }
        double cold=Run(Temper.Lively,1,0,false);
        Check(requests==0 && rest.Next()==null && faces.Next==null,
            "no loader, optional prefetch or standing expression for an uncached refuge smile");
        var ready=faces.Slots[(int)Greeting.Smile];
        rest.Store(ready,Sample.Make(ready));
        rest.Store(smile,Sample.Make(smile));
        foreach(var lid in rest.Expressions.Take(3))rest.Store(lid,Sample.Make(lid));
        double fast=Run(Temper.Lively,1,0,true,false);
        double steady=Run(Temper.Steady,1,0,true);
        double calm=Run(Temper.Calm,1,0,true);
        double quiet=Run(Temper.Calm,0,0,true);
        double gentle=Run(Temper.Calm,0,0,true,false,Intensity.Low);
        double longest=Run(Temper.Calm,0,.99999,true,false,Intensity.Low);
        Check(cold is >=3.94 and <=3.98 && fast==cold && fast<steady && steady<calm && quiet-calm is >1.42 and <1.48 &&
            gentle-quiet is >.37 and <.43 && longest is >=7.78 and <=7.83 && requests==0,
            $"refuge glance, seated blink, cached smile and departure from {fast:F3}s to {longest:F3}s");
        var touched=Pet(Temper.Lively,1,0);
        touched.X=ledge.Center;
        bool facing=touched.FacingRight,glanced=false;
        Start(touched,facing);
        int ticks=0;
        Performance Step()
        {
            var action=touched.Advance(ledge,path,default,false,.025,++ticks*.025);
            touched.LastSitting=action.Perched;
            return action;
        }
        while(ticks<32)
        {
            var p=Step();
            if(!p.Perched && p.Pose.Right!=facing)glanced=true;
            if(p.Perched && p.Pose.Right!=facing)throw new Exception("unstable facing on a symmetric ledge");
        }
        Check(glanced && touched.LastSitting,"glance back before settling at a centred refuge");
        double held=touched.Life.Elapsed;
        touched.Press(ticks*.025);
        Step();
        touched.ReleasePress();
        touched.Tap(touched.X,ticks*.025);
        bool responded=false;
        while(touched.Touching && ticks<160)
        {
            var p=Step();
            if(!p.Perched || p.Center!=ledge.Center)throw new Exception("refuge seat lost on a tap");
            responded|=p.Gesture && p.Extra==smile.Frame;
        }
        Check(responded && !touched.Touching && touched.Life.Busy && touched.Life.Elapsed-held is >0 and <.03,
            "tap suspends and resumes the same refuge rest");
        touched.Options=touched.Options with {Walking=Intensity.Off};
        bool stayed=Step().Perched;
        touched.Options=touched.Options with {Walking=Intensity.High};
        Check(stayed && Step().Perched && touched.Life.Busy,"walking changes keep an existing refuge seat");
        touched.Options=touched.Options with {Lifestyle=Intensity.Off};
        Check(!Step().Perched && !touched.Life.Busy,"disabling lifestyle ends an existing refuge seat");
        var stopped=Pet(Temper.Steady,.5,0);
        Start(stopped);
        stopped.Life.MovedByHand(0);
        Check(stopped.Life.Current==null && !stopped.Life.Busy && stopped.Life.Elapsed==0,
            "moving the pet by hand cancels the refuge rest");
        Start(stopped);
        stopped.PassingBehind=true;
        var passing=stopped.Advance(ledge,path,default,false,.025,1);
        Check(!passing.Perched && !stopped.Life.Busy && stopped.Walked>0 && requests==0,
            "walking behind a covering window ends the refuge rest");
    }
}
