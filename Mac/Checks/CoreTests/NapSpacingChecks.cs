using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Exercise the two clocks and motion drivers with an offline pair.
    private sealed class NapPair
    {
        private readonly PaceDesktop desk=new();
        public readonly MeetingSpace Space=new(new Random(3047));
        public readonly Walker[] Pets=new Walker[2];
        private readonly WalkCycle[] clocks=new WalkCycle[2];
        private readonly WalkMotion[] motions=new WalkMotion[2];
        private readonly RestFrames[] rests=new RestFrames[2];
        public readonly WalkResult[] Results=new WalkResult[2];
        public readonly Scene Scene;
        public int Ms;
        public double Gap=>Math.Abs(Pets[0].X-Pets[1].X);
        public double Need=>Pets[0].Route.Radius+Pets[1].Route.Radius;

        public NapPair()
        {
            Scene=new Scene(desk);
            for(int i=0;i<2;i++)
            {
                var rest=rests[i]=new RestFrames(new Library());
                rest.Store(rest.Seat,Sample.Make(rest.Seat,i==1));
                foreach(var slot in rest.Expressions)rest.Store(slot,Sample.Make(slot,i==1));
                clocks[i]=new(i,new Random(1047+2*i));
                motions[i]=new(new Rect(111,116,78,84),i,new Random(2047+2*i));
                var pet=Pets[i]=new(i,Space,new GreetingFrames(rest),()=>{},new Random(47+2*i)) {
                    Options=new(true,8,Intensity.Auto,Intensity.Off,Intensity.Auto,Intensity.Off),
                    Trait=i==0?Temper.Lively:Temper.Calm
                };
                Space.Attach(pet);
            }
            Tick(0);
        }

        public void AtLedge(Corridor a,Corridor b,double x)
        {
            Pets[0].Place(a,x,false);
            Pets[1].Place(b,x,false);
            for(int tick=0;tick<80;tick++)
                for(int i=0;i<2;i++)
                {
                    var pet=Pets[i];
                    var route=pet.Route;
                    var path=Results[i].Path;
                    double before=pet.X;
                    var pose=pet.Advance(route,path,default,true,.1,60+tick*.1);
                    if(route.Clamp(pet.X)!=pet.X ||
                        Math.Abs(pet.X-before)>MotionV4.Rate(pet.SpeedPercent)*path.TravelScale*.1+1e-7 ||
                        pet.X!=before && (pose.Perched || pose.Pose.Index<3))
                        throw new Exception("invalid settling step on a ledge");
                }
        }

        public void Tick(uint idle,bool behind=false,bool reverse=false)
        {
            int interval=Scene.Resting?100:25;
            Ms+=interval;
            double dt=interval*.001,now=Ms*.001;
            desk.IdleMs=idle;
            Scene.Update(now);
            for(int k=0;k<2;k++)
            {
                int i=reverse?1-k:k;
                var pet=Pets[i];
                pet.PassingBehind=behind;
                var rest=rests[i];
                if(rest.Active!=Scene.Resting)rest.SetActive(Scene.Resting);
                bool returned=!Scene.Resting && clocks[i].Resting;
                var step=clocks[i].Advance(dt,Scene.Resting,rest,pet.Tempo.Scale,
                    pet.Options.Lifestyle,Scene.Dozing,pet.LastSitting);
                double before=pet.X;
                var r=Results[i]=motions[i].Advance(Scene,Scene.Area!.Value,pet,step,Scene.Resting,returned,dt,now);
                motions[i].RecordDrawing(r.Foot.X,r.Foot.Y);
                if(Scene.Resting && (!r.Foot.Ground.Supports(pet.X) ||
                    Math.Abs(pet.X-before)>MotionV4.Rate(pet.SpeedPercent)*dt*r.Path.TravelScale+1e-7 ||
                    r.Sitting && pet.X!=before))
                    throw new Exception("rest must not teleport, slide a seated pose or leave the floor");
            }
        }
    }

    private static void CheckNapSpacing()
    {
        var quiet=new NapPair();
        while(quiet.Ms<52_000)quiet.Tick((uint)quiet.Ms,true);
        foreach(var pet in quiet.Pets)pet.X=960;
        while(quiet.Ms<59_950)quiet.Tick((uint)quiet.Ms);
        Check(!quiet.Scene.Resting && quiet.Gap>=quiet.Need,
            "a quiet approach clears the crossing before idle begins");

        var ledge=new Corridor(new(71,new(-1600,0,1600,900),500),-1200,-600,85,1);
        var narrow=ledge with {Right=-983};
        var small=new NapPair();
        small.AtLedge(narrow,narrow,-1090);
        Check(small.Gap==47,"a short ledge only allows the actual available space");
        var split=new NapPair();
        split.AtLedge(ledge,ledge with { Platform=ledge.Platform with { Window=72 } },-880);
        Check(split.Gap==0,"separate supports never displace each other");
        var unequal=new NapPair();
        unequal.Pets[0].SpeedPercent=75;
        unequal.AtLedge(ledge,ledge with {Radius=115},-1083);
        Check(unequal.Gap>=200 && unequal.Pets[1].X>=-1085,
            "unequal walkers clear one another beside the left edge");
        var disabled=new NapPair();
        disabled.Pets[1].Options=disabled.Pets[1].Options with { Walking=Intensity.Off };
        disabled.AtLedge(ledge,ledge,-1100);
        Check(disabled.Pets[1].X==-1100 && disabled.Gap>=170,
            "the enabled walker makes room without moving a stationary pet");
        var off=new NapPair();
        foreach(var pet in off.Pets)pet.Options=pet.Options with { Lifestyle=Intensity.Off };
        off.AtLedge(ledge,ledge,-880);
        Check(off.Gap==0,"disabled lifestyle keeps standing rest stationary");
        var pointer=new NapPair();
        pointer.Pets[0].PointerDown=true;
        pointer.AtLedge(ledge,ledge,-880);
        Check(pointer.Gap==0,"a pending manual placement overrides automatic spacing");

        foreach(bool reverse in new[]{false,true})
        {
            var pair=new NapPair();
            // A window can hide the crossing until the very first idle tick.
            while(pair.Ms<59_975)pair.Tick((uint)pair.Ms,true,reverse);
            while(!pair.Scene.Resting)
            {
                foreach(var pet in pair.Pets)pet.X=960;
                pair.Tick((uint)pair.Ms,true,reverse);
            }
            var start=pair.Ms;
            while(pair.Ms<start+7_000)pair.Tick((uint)pair.Ms,false,reverse);
            Check(pair.Gap>=pair.Need && pair.Results.All(r=>r.Sitting),
                "a covered crossing settles side by side before the shared nap");
            var spots=pair.Pets.Select(p=>p.X).ToArray();
            while(pair.Ms<365_000)pair.Tick((uint)pair.Ms,false,reverse);
            Check(pair.Pets.All(p=>p.Dozing) && pair.Results.All(r=>r.Sitting) &&
                pair.Pets.Select(p=>p.X).SequenceEqual(spots),
                "two separate seats stay still through five more minutes");
            while(pair.Ms<367_000)pair.Tick(0,false,reverse);
            Check(pair.Pets.All(p=>!p.Idle && !p.Dozing) && pair.Pets.Where((p,i)=>p.X!=spots[i]).Any(),
                "fresh input frees the resting walkers");
        }
    }
}
