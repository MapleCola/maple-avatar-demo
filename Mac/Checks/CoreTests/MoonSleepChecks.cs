namespace Avatar;

internal static partial class Checks
{
    // Synthetic robots only. The marker in the E08 slot has different pixels
    // from the neutral robot (Sample.Make has no dedicated E08 drawing).
    // This tests selection and composition. It cannot certify the private art.
    private static void MoonSleepPrime(RestFrames kit,int lane)
    {
        foreach(var slot in kit.ProneEyes.Prepend(kit.Prone))
            kit.Store(slot,Sample.Make(slot,lane));
        foreach(var slot in new[]{kit.ProneSleepFace,kit.SeatedSleepFace})
        {
            kit.Store(slot,Sample.Make(new Slot(slot.Motion,0,"E19.0"),lane));
            if(slot.Frame is not {Expression:8} face || face.Art!=slot.Motion.Id ||
               face.Fingerprint==(face.Art==4 ? kit.ProneEyes[1]:kit.Expressions[1]).Frame?.Fingerprint)
                throw new Exception("invalid synthetic E08 fixture");
        }
        foreach(int motion in new[]{5,6,30})
            foreach(var slot in kit.MotionFrames(motion))slot.Frame=Sample.Make(slot,lane);
    }

    // The oracle is the supplied body, independent of the production selector.
    // E06.0/.2 have the same expression number as E06.1 but are not asleep.
    private static int MoonSleepKind(RestFrames kit,Frame body)
    {
        if(body.Art is not (4 or 7))return 0;
        var shut=body.Art==4 ? kit.ProneEyes[1]:kit.Expressions[1];
        var funny=body.Art==4 ? kit.ProneSleepFace:kit.SeatedSleepFace;
        return body==shut.Frame ? 1:body==funny.Frame ? 2:0;
    }

    private sealed class MoonSleepRun
    {
        private Frame? first;
        internal int Kind {get;private set;}
        internal int Ticks {get;private set;}
        internal bool Dreamed {get;private set;}
        internal void Observe(RestFrames kit,Frame image,string scene,int tick)
        {
            var body=image.Body;
            int next=MoonSleepKind(kit,body);
            if(next==0 || first!=null && body!=first || image.Expression!=body.Expression ||
               SleepFaces.Identify(kit,body)!=next)
                throw new Exception($"wrong or flickering sleep body {scene} at {tick}, A{body.Art} E{body.Expression}");
            first=body;
            Kind=next;
            ++Ticks;
            Dreamed|=image.DreamArt>=0;
        }
    }

    private static void CheckMoonSleep()
    {
        MoonSleepInvalid();
        var poses=new HashSet<int>();
        foreach(bool indoors in new[]{false,true})
        {
            var room=new GroupRestChecks.Room(6,seed:indoors ? 205:74);
            room.Shelter();
            room.Plan.SetAppearance(145,indoors);
            room.Plan.SetHome(1,indoors);
            for(int i=0;i<6;i++)MoonSleepPrime(room.Frames[i],i);
            if(indoors)
            {
                room.Plan.HomeScreen=room.Floor.Work;
                room.Plan.Choose(DayMode.Work,null,room.Now);
                room.Settle();
                if(room.Pets.Any(w=>!w.InHome))throw new Exception("indoor sleep fixture missed the house");
            }
            var seen=new int[6];
            var groups=new HashSet<int>();
            int dreamKinds=0;
            // Sample several visits on the same six actors. Allow time to
            // reach an available spot, then observe four seconds of actual
            // sleep, well before the occasional open-eyed glance.
            for(int visit=0;visit<12;visit++)
            {
                room.Plan.Automatic=true;
                room.Plan.Choose(DayMode.Rest,null,room.Now);
                var runs=room.Pets.Select(_=>new MoonSleepRun()).ToArray();
                var labels=room.Pets.Select(w=>$"{(indoors ? "indoor":"outdoor")} visit {visit} lane {w.Lane}").ToArray();
                for(int tick=0;tick<40*40;tick++)
                {
                    room.Tick();
                    for(int i=0;i<6;i++)
                    {
                        var w=room.Pets[i];
                        var draw=room.WithThought(i,0);
                        var image=draw.Image;
                        if(!w.RestSleeping)
                        {
                            // An ordinary standing nod (A00 E08) is allowed.
                            if(runs[i].Ticks!=0 || image.DreamArt>=0 || MoonSleepKind(room.Frames[i],image.Body)!=0)
                                throw new Exception($"broken or premature sleep {labels[i]} at {tick}");
                            continue;
                        }
                        if(w.InHome!=indoors || draw.Ink.Width<=0 || draw.Ink.Height<=0 ||
                           image.Body!=room.Results[i].Action.Extra?.Body)
                            throw new Exception($"sleep body lost in layout {labels[i]} at {tick}");
                        runs[i].Observe(room.Frames[i],image,labels[i],tick);
                        poses.Add(image.Body.Art);
                    }
                    if(runs.All(run=>run.Ticks>=40*4))break;
                }
                int group=0;
                for(int i=0;i<6;i++)
                {
                    if(runs[i].Ticks<40*4)
                    {
                        var w=room.Pets[i];
                        var extra=room.Results[i].Action.Extra;
                        throw new Exception($"no sustained sleep {labels[i]} after 40 s, ticks={runs[i].Ticks}, " +
                            $"seated={w.GroupSeated}, remaining={w.Remaining:F1}, A{extra?.Art} E{extra?.Expression}");
                    }
                    seen[i]|=runs[i].Kind;
                    if(runs[i].Kind==2)group|=1<<i;
                    if(runs[i].Dreamed)dreamKinds|=runs[i].Kind;
                }
                groups.Add(group);
                room.Plan.Automatic=false;
                room.Plan.Choose(DayMode.Work,null,room.Now);
                for(int t=0;t<8;t++)
                {
                    room.Tick();
                    for(int i=0;i<6;i++)
                    {
                        var image=room.WithThought(i,0).Image;
                        if(room.Pets[i].RestSleeping || image.DreamArt>=0 ||
                           MoonSleepKind(room.Frames[i],image.Body)==2)
                            throw new Exception($"sleep carried into work {labels[i]} at {t}");
                    }
                }
            }
            // No exact order, per-visit quota or forced in-sleep alternation.
            Check(seen.All(m=>m==3) && groups.Count>2 && groups.Any(g=>g is >0 and <63) && dreamKinds==3,
                $"synthetic sleep · indoors={indoors}, per-lane face masks {string.Join(",",seen)}, " +
                $"{groups.Count} group combinations, dream face mask {dreamKinds}");
        }
        Check(poses.SetEquals([4,7]),"synthetic sleep · both sitting and lying bodies survive layout");
        MoonSleepNaps();
    }

    private static void MoonSleepNaps()
    {
        int total=0,dreams=0;
        foreach(int fps in new[]{4,8,12})
        {
            var room=new GroupRestChecks.Room(1,seed:82+fps);
            room.Shelter();
            room.Plan.SetHome(1,false);
            room.Plan.Automatic=true;
            room.Space.MotionFps=fps;
            var actor=room.Pets[0];
            actor.X=actor.Route.Center;
            var kit=room.Frames[0];
            MoonSleepPrime(kit,0);
            var faces=new GreetingFrames(kit);
            int taken=0,seen=0;
            for(int trial=0;trial<384 && taken<12;trial++)
            {
                var life=actor.Life;
                life.Reset();
                life.Needs.Prime(.32,.92);
                double span=life.Pause(actor,faces,1.6,room.Now);
                bool nap=life.Current==BreakPose.Nap;
                var run=new MoonSleepRun();
                bool ended=false;
                string label=$"nap {fps} fps trial {trial}";
                for(int tick=0;tick*.025<span;tick++)
                {
                    double time=tick*.025;
                    var pose=life.Still(actor.X,false,time,span-time);
                    var image=pose.Extra;
                    int kind=image==null ? 0:MoonSleepKind(kit,image.Body);
                    if(!nap || kind==0)
                    {
                        if(image?.DreamArt>=0 || kind==2)
                            throw new Exception($"sleep outside a nap in {label} at {tick}");
                        ended|=run.Ticks!=0;
                        continue;
                    }
                    if(ended || image is not {Body.Art:4})throw new Exception($"interrupted body in {label}");
                    var result=room.Results[0] with {Action=pose,Sitting=false};
                    var draw=SpriteLayout.Plan(room.Floor,result,kit.Seat.Frame!,image,false,actor,room.Now+time);
                    if(draw.Image.Body!=image.Body || draw.Ink.Width<=0 || draw.Ink.Height<=0)
                        throw new Exception($"nap lost in layout in {label}");
                    run.Observe(kit,draw.Image,label,tick);
                }
                life.End();
                room.Now+=span+1;
                if(!nap)continue;
                if(run.Ticks<40)throw new Exception($"no sustained sleeping body in {label}");
                if(run.Dreamed)dreams|=run.Kind;
                seen|=run.Kind;
                taken++;
                total++;
            }
            if(taken!=12 || seen!=3)throw new Exception($"nap coverage at {fps} fps, count={taken} mask={seen}");
        }
        Check(dreams==3,$"synthetic sleep · {total} short naps at three speeds, both faces support visible dreams");
    }

    private static void MoonSleepInvalid()
    {
        var room=new GroupRestChecks.Room(1);
        var kit=room.Frames[0];
        MoonSleepPrime(kit,0);
        room.Plan.Automatic=true;
        var awake=room.Pets[0];
        foreach(var wrong in new[]{kit.Prone,kit.Seat,kit.ProneEyes[0],kit.Expressions[0],kit.Expressions[2]})
            if(SleepFaces.Identify(kit,wrong.Frame)!=-1)throw new Exception("an awake or half-open frame counted as sleeping");
        foreach(var slot in new[]{kit.ProneEyes[1],kit.Expressions[1],kit.ProneSleepFace,kit.SeatedSleepFace})
        {
            var neutral=slot.Motion.Id==4 ? kit.Prone:kit.Seat;
            var original=slot.Frame!;
            if(SleepFaces.Identify(kit,original)!=MoonSleepKind(kit,original) || !SleepFaces.IsSleeping(original))
                throw new Exception("missing registered sleep fixture");
            // Even a genuine cached sleeping picture cannot put a waking
            // actor into a dream. Exercise both the bare and decorated route.
            var cached=DreamBubble.Compose(original,kit.MotionFrames(5)[0].Frame!,5,true);
            if(cached.DreamArt!=5 || awake.RestSleeping || awake.Life.Current==BreakPose.Nap ||
               awake.Thought.Show(awake,original,room.Now,false).DreamArt>=0 ||
               awake.Thought.Show(awake,original,room.Now+1,false).DreamArt>=0 ||
               awake.Thought.Show(awake,cached,room.Now+1.1,false).DreamArt>=0)
                throw new Exception("a waking actor replayed a sleep picture");
            room.Now+=2;
            slot.Duplicate=neutral.Code;
            if(SleepFaces.Identify(kit,original)!=-1 || SleepFaces.IsSleeping(original))
                throw new Exception("a flagged fallback counted as sleeping");
            slot.Duplicate=null;
            slot.Frame=new Frame(neutral.Frame!.Image,true);
            if(SleepFaces.IsSleeping(original) || SleepFaces.Identify(kit,slot.Frame)!=-1)
                throw new Exception("a replaced or relabelled neutral image counted as sleeping");
            slot.Frame=original;
        }
        Check(true,"synthetic sleep · half-open blinks, fallback slots and relabelled neutral bodies stay awake");
    }
}
