namespace Avatar;

internal static partial class Checks
{
    // Compare the next voluntary action and the first few steps of the same
    // walker on otherwise identical desktops, without sending system input.
    private static void CheckActivityLift()
    {
        (double distance,double first) Trial(bool automatic,bool walk,bool quiet)
        {
            var desktop=new PaceDesktop();
            var scene=new Scene(desktop);
            var space=new MeetingSpace(new Random(28));
            space.Plan.Automatic=automatic;
            space.Plan.SetHome(1,false);
            var pet=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(204))
            {
                Options=WalkOptions.Default with { Walking=walk ? Intensity.Auto : Intensity.Off,
                    Lifestyle=walk ? Intensity.Off : Intensity.Auto, Jumping=Intensity.Off, Climbing=Intensity.Off }
            };
            space.Attach(pet);
            var motion=new WalkMotion(new(79,116,142,84),0,new Random(113));
            for(int i=0;i<=100;i++)
            {
                desktop.IdleMs=walk || quiet ? 24_000u:0;
                scene.Update(.2*i,true);
            }
            for(int i=1;i<=600;i++)
            {
                double now=20+i*.025;
                desktop.IdleMs=quiet ? 24_000u:0;
                scene.Update(now);
                double before=pet.Walked;
                var frame=motion.Advance(scene,scene.Area!.Value,pet,default,false,false,.025,now);
                if(frame.Foot.Flying || pet.Walked-before>MotionV4.Rate(pet.SpeedPercent)*.025+1e-7)
                    throw new Exception("input overrode disabled jump or speed limit");
                if(walk && i==40)return (pet.Walked,0);
                if(!walk && pet.Life.Current.HasValue)return (pet.Walked,i*.025);
            }
            throw new Exception("no voluntary break within 15 seconds");
        }
        var busy=Trial(true,false,false);
        var quiet=Trial(true,false,true);
        var resumed=Trial(true,true,false);
        var manual=Trial(false,true,false);
        Console.WriteLine($"ACTIVITY first action busy {busy.first:F2}s quiet {quiet.first:F2}s, first second after resuming {resumed.distance:F2} vs manual {manual.distance:F2}");
        Check(busy.distance==0 && quiet.distance==0 && busy.first<quiet.first &&
            Trial(false,false,false).first==Trial(false,false,true).first,
            "sustained activity advances the next automatic gesture without enabling walking or retiming manual gestures");
        Check(resumed.distance>manual.distance+5,
            "renewed input briefly lifts a quiet automatic stride within the selected speed");
        CheckSustainedWalk();
        LiftEvidence();
        LiftOrder();
        LiftDuringJump();
    }

    // The first response and the fraction spent walking are separate contracts.
    // Keep automatic pauses enabled, including the time spent on other actions.
    private static void CheckSustainedWalk()
    {
        var images=new Library();
        foreach(int id in new[]{6,8,9})
            foreach(var s in images.Groups[id]) images.Store(s,Sample.Make(s));
        double Travel(uint? idle)
        {
            double total=0;
            for(int seed=415;seed<423;seed++)
            {
                var floor=Layout12();
                floor.Windows=[];
                floor.IdleMs=idle;
                var t=new Hiker(floor,seed:seed,images:images);
                t.Space.Plan.Automatic=true;
                t.Space.Plan.SetHome(1,false);
                t.Actor.Options=WalkOptions.Default;
                t.Actor.SizePercent=Preferences.DefaultSizePercent;
                t.Actor.Trait=Temper.Steady;
                t.Tick();
                t.Drop(new(1103,1392));
                for(int i=0;i<6000;i++)
                {
                    double before=t.Actor.Walked;
                    t.Tick();
                    if(t.Actor.Walked-before>MotionV4.Rate(t.Actor.SpeedPercent)*.05+1e-7)
                        throw new Exception("sustained activity exceeded the configured speed");
                }
                total+=t.Actor.Walked;
            }
            return total/8;
        }
        double neutral=Travel(null),active=Travel(0);
        Check(active>neutral,$"ongoing input leaves more room for walking across eight free walks ({active:F0} vs {neutral:F0})");
    }

    private static void LiftEvidence()
    {
        var pace=new UserPace();
        bool Sample(double now,uint? idle)
        {
            pace.Observe(now,idle);
            return double.IsFinite(pace.LiftAt(now));
        }
        Check(!Sample(1,5_000) && !Sample(1.2,0) && !Sample(1.2,0) &&
            !Sample(1.4,200) && !Sample(1.6,400) && !Sample(1.8,600) && !Sample(2.2,0),
            "an isolated click and duplicate timestamps do not trigger a response");
        Check(!Sample(3,5_000) && !Sample(3.2,0) && Sample(3.4,0) && !Sample(3.5,null) &&
            !pace.HasRecentInput(3.5,3) && !Sample(3.6,0) && !Sample(3.8,0),
            "missing idle telemetry clears both short reactions and pointer evidence");
        Check(!Sample(4,8_000) && !Sample(4.2,0) && Sample(4.4,0) &&
            !double.IsFinite(pace.LiftAt(4.3)) && !Sample(5.1,0) && !Sample(5.3,0) &&
            !Sample(5.5,UserPace.DozeAfter) && !Sample(5.7,0) && !Sample(5.9,0),
            "late samples never replay a response and wake-up keeps its own clock");
        Sample(6.1,5_000);
        Sample(6.3,0);
        bool once=Sample(6.5,0);
        for(int i=1;i<=40;i++)
            if(Sample(6.5+i*.2,0)!=(i<10))once=false;
        Check(once,"continued input expires after two seconds without rearming");
    }

    private static void LiftOrder()
    {
        var stage=new PointerPlayChecks.Stage(6,warm:false);
        var reversed=new PointerPlayChecks.Stage(6,warm:false);
        var leads=new HashSet<int>();
        int pairs=0;
        for(int i=0;i<20;i++)
        {
            double onset=5+6*i;
            foreach(var w in stage.Pets)w.UpdateLift(onset,onset+.2,true);
            foreach(var w in reversed.Pets.Reverse())w.UpdateLift(onset,onset+.2,true);
            int lead=stage.Pets.Single(w=>w.ActivityLift>0).Lane;
            if(reversed.Pets.Single(w=>w.ActivityLift>0).Lane!=lead)
                throw new Exception("the first callback won the reaction");
            leads.Add(lead);
            foreach(var w in stage.Pets)w.UpdateLift(onset,onset+.85,true);
            foreach(var w in reversed.Pets.Reverse())w.UpdateLift(onset,onset+.85,true);
            var active=stage.Pets.Where(w=>w.ActivityLift>0).Select(w=>w.Lane).ToArray();
            if(active.Length is <1 or >2 || !active.Contains(lead) ||
                !active.SequenceEqual(reversed.Pets.Where(w=>w.ActivityLift>0).Select(w=>w.Lane)))
                throw new Exception("the later reaction ignored the original selection");
            if(active.Length==2)pairs++;
        }
        Check(leads.Count>2 && pairs is >0 and <20,
            "six walkers vary the first response and optional delayed second response in both draw orders");
        var p=stage.Pets;
        stage.Space.Plan.Choose(DayMode.Work,null,130);
        p[0].Press(130);
        p[1].Place(p[1].Route,p[1].X,true);
        p[2].Occluded=true;
        p[3].PassingBehind=true;
        stage.Space.Detach(p[4]);
        foreach(var w in p)w.UpdateLift(132,132.2,true);
        Check(p.Single(w=>w.ActivityLift>0)==p[5],
            "work response chooses an available walker, skipping held, airborne, hidden and empty lanes");
        p[5].Press(132.3);
        p[5].UpdateLift(132,132.3,true);
        p[5].ReleasePress();
        p[5].UpdateLift(132,132.5,true);
        Check(p[5].ActivityLift==0,"a press consumes the opportunity without a late reaction on release");
        foreach(var mode in new[]{DayMode.Rest,DayMode.Game,DayMode.Boss,DayMode.Video,DayMode.Hunt})
        {
            double now=140+5*(int)mode;
            stage.Space.Plan.Choose(mode,null,now);
            p[5].UpdateLift(now,now+.2,true);
            Check(p[5].ActivityLift==0,"short work reaction leaves this mode alone "+mode);
        }
    }

    private static void LiftDuringJump()
    {
        var stage=new PointerPlayChecks.Stage();
        stage.Input.Idle=8_000;
        stage.Input.Position=stage.At(-165,157);
        if(!stage.Until(Walker.PointerPhase.Air))throw new Exception("no pointer jump");
        stage.Input.Idle=0;
        stage.Scene.Update(stage.Now,true);
        bool observed=false;
        while(stage.Pet.PointerState==Walker.PointerPhase.Air)
        {
            stage.Frame();
            observed|=double.IsFinite(stage.Scene.ActivityOnset(stage.Now));
            if(stage.Pet.ActivityLift!=0 || stage.Now>9)throw new Exception("unexpected response in flight");
        }
        Check(observed && stage.Last[0].Action.Rise==0 && !stage.Pet.InTransit,
            "a real pointer hop lands through the input change without spending a walking response");
    }
}
