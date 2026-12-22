namespace Avatar;
internal static partial class Checks {
    private static void CheckTempo()
    {
        using var group=new PetGroup();
        group.Configure(PetSpec.Samples(true),false,false);
        var pilot=group.Pets[0].Actor;
        var path=WalkTrack.Place(World.Home,body71,0,out _,true);
        var route=Corridor.For(World.Home,path,false);
        pilot.Trait=Temper.Lively;
        pilot.Options=pilot.Options with { Lifestyle=Intensity.Off };
        group.Space.Attach(pilot);
        pilot.Advance(route,path,default,false,0,0);
        pilot.X=500;pilot.Aim(1660);
        int last=pilot.Advance(route,path,default,false,.2,.2).Pose.Index;
        int switches=0;
        double before=pilot.Walked;
        for(int i=1;i<=120;i++){
            int frame=pilot.Advance(route,path,default,false,.025,.2+i*.025).Pose.Index;
            if(frame!=last){switches++;last=frame;}
        }
        Console.WriteLine($"TEMPO neutral 3s frames={switches} distance={pilot.Walked-before:F2}");
        Check(switches==24 && CloseTo(pilot.Walked-before,225),"neutral walk at 8 FPS over three seconds with ordinary travel");
        Check(group.Pets.All(p=>p.Actor.Tempo.Fps==8),"both walkers start at the common default");
        foreach(int baseRate in new[]{4,6,8,10,12}) {
            group.SetMotionFps(baseRate);
            Check(group.Pets.All(p=>p.Actor.Tempo.Fps==baseRate),"one shared control at "+baseRate);
        }
        group.SetMotionFps(8);
        var tired=group.Pets[1].Actor.Tempo;
        var eager=pilot.Tempo;
        for(int j=0;j<160;j++) {
            eager.Update(.025,1,0);
            tired.Update(.025,0,1);
            if(eager.Fps>10 || tired.Fps<6 || j==0 && eager.Fps>8.1)
                throw new Exception("tempo jumped outside the adaptive envelope");
        }
        Check(eager.Fps>9.99 && tired.Fps<6.01,"opposite conditions can approach both bounds of 8 FPS independently");
        for(int j=0;j<1600;j++)eager.Update(.025,1,0);
        Check(eager.Fps>=8 && eager.Fps<8.7,"sustained interest settles toward the selected cadence");
        eager.Notice();
        for(int j=0;j<40;j++)eager.Update(.025,1,0);
        Check(eager.Fps>9 && eager.Fps<10,"a new window still gets a brief response at high curiosity");
        eager.Reset();
        Check(eager.Fps==8,"no stale excitement on re-entry");
        var walk=new Stride();
        double x=walk.Walk(0,100,1,.09,8);
        double y=walk.Walk(x,100,1,.02,12);
        Check(walk.Index==0 && CloseTo(y,8.25),"editing preserves walking phase, no instant step");
        walk.Walk(y,100,1,.01,12);
        Check(walk.Index==1,"next step includes fractional progress at both rates");
        var player=new Player();
        player.Select(2);
        player.Advance(.125,.5);
        Check(player.Showing==0,"slower gallery walking cadence");
        player.Advance(.125,.5);
        Check(player.Showing==1,"preview follows the four walking pictures");
        player.Freeze(2);player.Advance(8,1.5);
        Check(player.Showing==2,"frame inspection stays frozen");
        CheckTempoTrace();
    }

    // Same decisions, movement, holds, ascent and descent with independent visuals.
    private static void CheckTempoTrace()
    {
        var baseline=new (double x,double y,TravelMode mode,BreakPose? action)[12000];
        int[] changes=new int[3], walking=new int[3], eyes=new int[3],other=new int[3];
        for(int run=0;run<3;run++) {
            var world=new World();
            var scene=new Scene(world);
            var lib=new Library();
            foreach(var slot in lib.Groups.SelectMany(g=>g))lib.Store(slot,Sample.Make(slot));
            var rest=new RestFrames(lib);
            var faces=new GreetingFrames(rest);
            foreach(var slot in rest.Expressions.Concat(faces.Slots))if(slot.Pending)slot.Frame=Sample.Make(slot);
            var space=new MeetingSpace(new Random(401)){MotionFps=4+run*4};
            var actor=new Walker(0,space,faces,()=>{},new Random(101)){
                Trait=Temper.Lively,Options=new(true,10,Intensity.Auto,Intensity.Auto,Intensity.High)};
            space.Attach(actor);
            var steps=lib.ForWalk();
            var motion=new WalkMotion(Frame.Union(steps),0,new Random(933));
            var cycle=new WalkCycle(0,new Random(51));
            Frame? last=null;
            for(int i=0;i<baseline.Length;i++) {
                if(i%2400==0)world.Windows=(i/2400)%2==0?[]:[world.Edge(14,410,629,895,344)];
                double now=(i+1)*.025;
                scene.Update(now);
                var r=motion.Advance(scene,scene.Area!.Value,actor,cycle.Advance(.025,false,rest),false,false,.025,now);
                var draw=SpriteLayout.Plan(motion.DisplayArea,r,steps[r.Action.Pose.Index],r.Picture(lib.Groups[6][0].Frame));
                motion.RecordDrawing(draw.Center,draw.ContactY);
                var state=(actor.X,r.Foot.Y,r.Foot.Mode,actor.Life.Current);
                if(run==0)baseline[i]=state;
                else if(state!=baseline[i])throw new Exception($"decision or position drift tick={i} from {baseline[i]} to {state}");
                if(draw.Image!=last)changes[run]++;
                if(draw.Image.Art is 2 or 3 && last!=draw.Image)walking[run]++;
                if(draw.Image.Expression==6)eyes[run]++;
                if(draw.Image.Art is 10 or 11 or >=12 and <30)other[run]++;
                last=draw.Image;
            }
            Console.WriteLine($"TRACE base={space.MotionFps} ticks=12000 changed={changes[run]} walk={walking[run]} blinkTicks={eyes[run]} gestureTicks={other[run]} distance={actor.Walked:F2} choices={actor.Life.Decisions}");
            space.Detach(actor);
        }
        Check(changes[0]<changes[1] && changes[1]<changes[2] && walking[0]<walking[1] && walking[1]<walking[2],
              "visible art changes with the preset, identical physical trajectory and decisions over 300s");
        Check(eyes[0]>eyes[1] && eyes[1]>eyes[2] && eyes[2]>0,"blinks speed up without vanishing");
        Check(other[0]>other[1] && other[1]>other[2] && other[2]>0,"gestures speed up without vanishing");
    }
}
