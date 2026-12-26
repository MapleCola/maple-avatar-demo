using System.Windows;
using static Avatar.ManualKeys;
namespace Avatar;

internal static partial class Checks
{
    // Exercise only explicit input snapshots and the same output path as
    // a host. No native capture or requests for character material.
    private static readonly Lazy<Library> ManualArt=new(() =>
    {
        var library=new Library();
        foreach(int id in new[]{0,2,4,6,8,9,12,13,24,31})
            foreach(var slot in library.Groups[id])library.Store(slot,Sample.Make(slot));
        return library;
    });

    private static Tour Controlled(double x=850,double y=1032,World? world=null,MeetingSpace? group=null,
        int lane=0,Scene? scene=null,int size=100)
    {
        var t=new Tour(world??new World(),667+lane,space:group,lane:lane,scene:scene);
        t.Space.Plan.Automatic=true;
        t.Actor.SizePercent=size;
        t.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        foreach(var slots in ManualArt.Value.Groups)
            foreach(var source in slots)
                if(source.Frame!=null)t.Actor.ManualFrames(source.Motion.Id)[source.Index].Frame=source.Frame;
        t.Tick();
        t.Drop(x,y,ManualArt.Value.Groups[0][0].Frame!);
        t.WaitFor(()=>t.At.Foot.Mode==TravelMode.Walking);
        if(!t.Actor.BeginManual())throw new Exception("manual begin on open ground");
        t.Tick(0);
        return t;
    }

    private static void SendControl(Tour t,ManualKeys held)
    {
        if(!t.Actor.SetManual((int)held))throw new Exception("manual unexpectedly inactive");
    }
    private static void UntilGround(Tour t)
    {
        for(int j=0;j<240;j++)
        {
            t.Tick(.016);
            if(t.At.Foot.Mode==TravelMode.Walking)return;
        }
        throw new Exception("manual flight has no landing");
    }

    private static void CheckManualControl()
    {
        CheckManualSession();
        CheckManualLoader();
        CheckManualTiming();
        CheckManualStep();
        CheckManualJump();
        CheckManualActions();
        CheckManualSharedProne();
        CheckManualEdges();
        CheckManualGrip();
        CheckManualLife();
        CheckManualLimits();
    }

    private static void CheckManualSession()
    {
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            var feed=new RecoveryFeed();
            using var group=new PetGroup(_=>feed,(_,_)=>new HomeSurface(),new Preferences(null),
                _=>new ScheduleStub(),automatic:true);
            group.Configure(PetSpec.Samples(false),false,true);
            var p=group.Current;
            var deadline=System.Diagnostics.Stopwatch.StartNew();
            while(p.Loading && deadline.Elapsed.TotalSeconds<5){queue.Pump();Thread.Yield();}
            var world=new World();
            var scene=new Scene(world);
            var driver=new WalkMotion(body71,0);
            scene.Update(1);
            driver.Advance(scene,world.Floor,p.Actor,default,false,false,0,1);
            int reads=feed.Reads.Count;
            Check(p.Walking && p.OpenMenu(false) && p.CanManual && p.BeginManual() && !p.MenuOpen &&
                p.ManualActive && p.Actor.Space.Controlled==p.Actor && !p.Actor.Space.Moving,
                "manual opens from an existing menu without capturing the walking group");
            p.SetManual((int)Attack);
            var result=driver.Advance(scene,world.Floor,p.Actor,default,false,false,.03,1.03);
            Check(result.Action.Extra==null && p.ManualStatus.Contains("공격") && feed.Reads.Count==reads,
                "manual empty cache never schedules a read or pretends a standing frame attacked");
            p.EndManual();
            p.EndManual();
            Check(!p.ManualActive && !p.SetManual((int)Right) && p.BeginManual(),
                "manual focus loss clears snapshots and permits explicit re-entry");
            p.BlockWalk(true);
            Check(!p.ManualActive && !p.CanManual && group.Space.Controlled==null && !p.SetManual(0),
                "manual presence hide relinquishes the exact session");
        }
        finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }

    private static void CheckManualLoader()
    {
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            foreach(bool sample in new[]{true,false})
            {
                var feed=new RecoveryFeed(connected:true);
                using var group=new PetGroup(_=>sample ? new SampleFeed(0):feed,
                    (_,_)=>new HomeSurface(),new Preferences(null),_=>new ScheduleStub(),automatic:true);
                group.Configure(PetSpec.Samples(false),false,true);
                var pet=group.Current;
                pet.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
                void Flush()
                {
                    var clock=System.Diagnostics.Stopwatch.StartNew();
                    while(pet.Loading && clock.Elapsed.TotalSeconds<5){queue.Pump();Thread.Yield();}
                    if(pet.Loading || !pet.Walking)throw new Exception("manual fixture loader stalled");
                }
                Flush();
                var world=new World();
                var area=world.Edge(88,300,600,1120,120);
                world.Windows=[area];
                var scene=new Scene(world);
                var driver=new WalkMotion(body71,0);
                double now=0;
                WalkResult Next(double dt=.05)
                {
                    now+=dt;
                    scene.Update(now);
                    var r=driver.Advance(scene,world.Floor,pet.Actor,default,false,false,dt,now);
                    pet.SetAirborne(r.AirFrame);
                    return r;
                }
                var result=Next();
                var layout=SpriteLayout.Plan(driver.DisplayArea,result,pet.Portrait!,null);
                var point=new Point(layout.Center,layout.ContactY);
                driver.Grab(point,layout,result.Path.Scale,result.Action.Pose);
                driver.Move(new(810,600));
                driver.Release();
                for(int i=0;i<12;i++)result=Next();
                int reads=feed.Reads.Count;
                if(result.Foot.Ground.Id!=88 || !pet.OpenMenu(false) || !pet.BeginManual())
                    throw new Exception("manual connected-style fixture could not start");
                Flush();
                if(sample)
                {
                    Check(new[]{4,6,8,9,12,13}.All(id=>pet.Library.Groups[id].All(s=>s.Frame?.Art==id)) &&
                        pet.Library.Groups[10].All(s=>s.Frame==null) && pet.ManualStatus==ManualDrive.Ready,
                        "manual offline sample fills only control poses even with automatic life disabled");
                    pet.SetManual((int)(Down|Attack));
                    int[] art=[Next().Action.Extra!.Art,Next(.15).Action.Extra!.Art,Next(.15).Action.Extra!.Art];
                    Check(art.SequenceEqual(new[]{4,12,12}),
                        "manual fresh sample paints prone and both stab cells without opening the gallery");
                    continue;
                }
                Check(pet.ManualStatus.Contains("동작 보기") && pet.Library.Groups[6][0].Pending,
                    "manual connected-style loader explains missing artwork before the first command");
                foreach(var key in new[]{Jump,Down,Attack,Down|Attack})
                {
                    pet.SetManual(0);
                    pet.SetManual((int)key);
                    result=Next();
                    if(result.AirFrame || result.Action.Extra!=null || !pet.ManualStatus.Contains("동작 보기"))
                        throw new Exception("manual unavailable action lacks specific guidance");
                }
                pet.SetManual(0);pet.SetManual((int)(Down|Jump));
                Next();Next(.08);pet.EndManual();
                for(int i=0;i<45;i++)result=Next();
                Flush();
                Check(!pet.ManualActive && result.Foot is {Mode:TravelMode.Walking,Ground.Id:0} &&
                    pet.Library.Groups[6][0].Pending && feed.Reads.Count==reads,
                    "manual unavailable jumps, attacks, drop and ESC recovery add no connected-style reads");
            }
        }
        finally{SynchronizationContext.SetSynchronizationContext(previous);}
    }

    private static void CheckManualTiming()
    {
        double? stop=null;
        foreach(int hz in new[]{20,40,60,120})
        {
            var t=Controlled();
            foreach(var segment in new[]{(Right,.4),(Left,.5),(None,.25)})
            {
                SendControl(t,segment.Item1);
                for(int i=0;i<Math.Round(segment.Item2*hz);i++)t.Tick(1d/hz);
            }
            stop??=t.Actor.X;
            if(!CloseTo(stop.Value,t.Actor.X))throw new Exception("manual drift depends on frame rate");
        }
        Check(true,"manual movement, full reversal and release agree from 20 to 120 Hz");
    }

    private static void CheckManualStep()
    {
        var t=Controlled();
        SendControl(t,Right);
        t.Tick(.04);
        double shortStep=t.Actor.X-850;
        t.Tick(.15);
        double x=t.Actor.X;
        t.Tick(.1);
        Check(shortStep is >0 and <6 && CloseTo(t.Actor.X-x,15) && t.At.Action.Pose is {Right:true,Index:>=3},
            "manual steps accelerate to configured speed with a real walking pose");
        x=t.Actor.X;
        SendControl(t,Left);
        t.Tick(.03);
        Check(!t.At.Action.Pose.Right && t.Actor.X>x,
            "manual reversal changes gaze before momentum changes sign");
        t.Tick(.24);
        x=t.Actor.X;
        SendControl(t,None);
        t.Tick(.04);
        double drift=t.Actor.X-x;
        t.Tick(.2);
        double stopped=t.Actor.X;
        t.Tick(.2);
        Check(drift is <0 and >-6 && t.Actor.X==stopped && t.At.Action.Pose.Index<3,
            "manual release decelerates and stays where it stopped");
        t.Actor.Options=t.Actor.Options with {Walking=Intensity.High};
        t.Actor.EndManual();
        for(int i=0;i<80;i++)t.Tick(.04);
        Check(t.Actor.X!=stopped && !t.Actor.ManualActive && t.Space.Controlled==null,
            "manual release resumes autonomous walking at the same location");
    }

    private static void CheckManualJump()
    {
        foreach(int speed in new[]{75,100,125})
        foreach(int size in new[]{80,100,130})
        foreach(var direction in new[]{Left,None,Right})
        {
            var t=Controlled(size:size);
            t.Actor.SpeedPercent=speed;
            SendControl(t,direction);
            t.Tick(.2);
            double origin=t.Actor.X;
            SendControl(t,direction|Jump);
            SendControl(t,direction);
            t.Tick(0);
            if(t.At.Foot.Mode!=TravelMode.Jump || !t.At.AirFrame)throw new Exception("lost jump edge");
            t.Tick(.22);t.Tick(.121325);
            if(!CloseTo(1032-t.At.Foot.Y,139.80330675))throw new Exception($"manual jump apex {1032-t.At.Foot.Y}");
            t.Tick(.12);t.Tick(.221325);
            double travel=(direction==Left?-1:direction==Right?1:0)*150d*speed/100*.68265;
            if(t.At.Foot.Mode!=TravelMode.Walking || !CloseTo(t.Actor.X-origin,travel) ||
                t.At.Foot.Y!=1032 || t.Actor.InTransit)throw new Exception($"manual jump travel {speed} {size} expected {travel} actual {t.Actor.X-origin} mode {t.At.Foot.Mode} y {t.At.Foot.Y}");
        }
        Check(true,"manual 27 jump combinations retain 123 percent height, airtime, and actual running speed");
        foreach(double change in new[]{.10,.34,.60})
        foreach(bool reverse in new[]{false,true})
        {
            var t=Controlled();
            SendControl(t,Right); t.Tick(.2);
            double x=t.Actor.X;
            SendControl(t,Jump|Right);
            t.Tick(0);
            for(int i=0;i<(int)Math.Round(change*100);i++)t.Tick(.01);
            if(!CloseTo(t.Actor.X-x,150*change))throw new Exception("manual anticipates a future input");
            double before=t.Actor.X;
            SendControl(t,reverse?Left:None);
            t.Tick(.01);
            if(t.At.Action.Pose.Right==reverse || t.Actor.X<=before)throw new Exception("manual air reversal");
            // Compare at contact, before the remainder becomes a ground stride.
            for(double left=.68265-change-.01;left>1e-9;left-=.016)t.Tick(Math.Min(.016,left));
            if(t.At.Foot.Mode!=TravelMode.Walking || t.Actor.InTransit || t.At.Action.Pose.Right==reverse ||
                t.Actor.X-x>=150*.68265 || t.At.Foot.Y!=1032)
                throw new Exception("manual airborne control lost at touchdown");
        }
        Check(true,"manual changes at takeoff, apex and descent preserve trajectory and gaze through touchdown");
    }

    private static void CheckManualActions()
    {
        var t=Controlled();
        SendControl(t,Down);t.Tick();
        Check(t.At.Action.Extra?.Art==4 && t.At.Action.Gesture,"manual crouch uses the actual cached prone pose");
        SendControl(t,Down|Attack);SendControl(t,None);
        var frames=new List<Frame>();
        for(int i=0;i<6;i++)
        {
            t.Tick(.12);
            if(t.At.Action.Extra is not {} image)continue;
            if(frames.Count==0 || image!=frames[^1])frames.Add(image);
            var draw=SpriteLayout.Plan(t.Motion.DisplayArea,t.At,t.Actor.ManualFrames(0)[0].Frame!,
                t.At.Picture(null),useBottomReserve:false,actor:t.Actor,now:t.Time);
            var ink=SpriteLayout.Pixels(image.Bounds,draw.Center,draw.ContactY,t.At.Path.Scale,t.At.Action.Pose.Right);
            if(draw.Image!=image || draw.Ink!=ink)throw new Exception("manual stab clipped");
        }
        Check(frames.SequenceEqual(t.Actor.ManualFrames(12).Select(s=>s.Frame)),
            "manual short stab plays through the distinct final image and survives host layout");
        SendControl(t,Attack);
        frames.Clear();
        for(int i=0;i<8;i++)
        {
            SendControl(t,Attack);
            t.Tick(.23);
            if(t.At.Action.Extra is {} image)frames.Add(image);
        }
        Check(frames.SequenceEqual(t.Actor.ManualFrames(13).Select(s=>s.Frame)) && !t.Actor.Drive!.Attacking,
            "manual held attack and delayed draw produce one complete, ordered clip");
        SendControl(t,None);
        t.Actor.ManualFrames(12)[1].Frame=null;
        SendControl(t,Down|Attack);t.Tick();
        Check(t.At.Action.Extra?.Art==4 && t.Actor.ManualStatus.Contains("찌르기"),
            "manual missing stab tail leaves the valid prone body in place");
        foreach(int id in new[]{13,24,31})
        {
            var clip=t.Actor.ManualFrames(id);
            clip[^1].Frame=clip[0].Frame;
        }
        SendControl(t,None);SendControl(t,Attack);t.Tick();
        Check(t.At.Action.Extra==null && t.Actor.ManualStatus.Contains("공격"),
            "manual repeated fallback cannot be counted as an attack");
    }

    private static void CheckManualSharedProne()
    {
        // Abstract robot pixels in fresh in-memory character slots exercise
        // both Library.StoreCharacterBody and the audited cache path. No API.
        foreach(bool reverse in new[]{false,true})
        foreach(bool separate in new[]{false,true})
        foreach(bool crouched in new[]{false,true})
        {
            var t=Controlled();
            var book=new Library();
            var low=book.Groups[4][0];
            var stab=book.Groups[12][0];
            var tip=book.Groups[12][1];
            Frame source=ManualArt.Value.Groups[4][0].Frame!;
            var first=reverse?stab:low;
            var second=reverse?low:stab;
            book.StoreCharacterBody(first,new Frame(source.Image,true));
            book.StoreCharacterBody(second,new Frame(source.Image,true){VerifiedBody=separate});
            book.StoreCharacterBody(tip,new Frame(ManualArt.Value.Groups[12][1].Frame!.Image,true));
            if(first.Frame!.VerifiedBody!=true || second.Frame!.VerifiedBody!=true ||
                first.Frame.Fingerprint!=second.Frame.Fingerprint || second.Duplicate!=first.Code ||
                (first.Frame!=second.Frame)!=separate)throw new Exception("manual shared stance fixture");
            foreach(var slot in new[]{low,stab,tip})
            {
                var target=t.Actor.ManualFrames(slot.Motion.Id)[slot.Index];
                target.Frame=slot.Frame;
                target.Duplicate=slot.Duplicate;
            }
            int original=first.Frame.Art;
            if(crouched)
            {
                SendControl(t,Down);
                t.Tick();
                if(t.At.Action.Extra?.Art!=4)throw new Exception("manual shared prone cannot crouch");
            }
            SendControl(t,Down|Attack);SendControl(t,None);
            t.Tick(.01);
            if(!crouched)
            {
                if(t.At.Action.Extra is not {Art:4} before || before.Fingerprint!=first.Frame.Fingerprint)
                    throw new Exception("manual shared stance missing verified lead");
                t.Tick(.145);
            }
            var hit=t.At.Action.Extra;
            t.Tick(.15);
            Check(hit==tip.Frame && hit!.Art==12 && first.Frame.Art==original &&
                second.Duplicate==first.Code && !t.Actor.Drive!.Attacking &&
                t.Actor.ManualFrames(4)[0].Frame==low.Frame && t.Actor.ManualFrames(12)[0].Frame==stab.Frame,
                $"manual shared stance paints A04 once then only A12.1, reverse={reverse}, distinct storage={separate}, already low={crouched}");

            foreach(string invalid in new[]{"wrong reference","unverified","missing","repeated","unverified tip","unrelated lead"})
            {
                var a=t.Actor.ManualFrames(4)[0];var b=t.Actor.ManualFrames(12)[0];var c=t.Actor.ManualFrames(12)[1];
                a.Frame=low.Frame;a.Duplicate=low.Duplicate;b.Frame=stab.Frame;b.Duplicate=stab.Duplicate;
                a.Frame!.VerifiedBody=b.Frame!.VerifiedBody=true;
                c.Frame=tip.Frame;c.Frame!.VerifiedBody=true;
                if(invalid=="wrong reference")(reverse?a:b).Duplicate="A00.0";
                if(invalid=="unverified")b.Frame.VerifiedBody=false;
                if(invalid=="missing")c.Frame=null;
                if(invalid=="unverified tip")c.Frame!.VerifiedBody=false;
                if(invalid=="repeated")c.Frame=new Frame(source.Image,true){VerifiedBody=true};
                if(invalid=="unrelated lead")b.Frame=new Frame(ManualArt.Value.Groups[13][0].Frame!.Image,true){VerifiedBody=true};
                SendControl(t,Down|Attack);SendControl(t,None);t.Tick(.01);
                if(t.At.Action.Extra!=null || t.Actor.Drive!.Attacking)
                    throw new Exception("manual unsafe shared stance accepted "+invalid);
            }
        }
        Check(true,"manual shared stab refuses unrelated duplicates, missing art and unverified source or tip in all eight variants");
    }

    private static void CheckManualEdges()
    {
        var world=new World();
        var ledge=world.Edge(38,360,940,1010,88);
        foreach(string change in new[]{"open","closed","covered","moved","active","protected","work","video","rest"})
        {
            var source=new FocusSource(world);
            world.Windows=[ledge];
            var t=Controlled(world:world,scene:new Scene(source));
            DayMode mode=change switch{"protected"=>DayMode.Game,"work"=>DayMode.Work,
                "video"=>DayMode.Video,"rest"=>DayMode.Rest,_=>DayMode.Free};
            if(mode!=DayMode.Free)
            {
                t.Actor.EndManual();
                t.Space.Plan.Choose(mode,ledge,t.Time);
                if(!t.Actor.BeginManual())throw new Exception("manual floor policy");
            }
            SendControl(t,Jump);t.Tick(0);t.Tick(.2);t.Tick(.16);
            if(change=="active")source.Active=ledge.Target;
            if(change=="closed")world.Windows=[];
            if(change=="covered")world.Windows=[world.Edge(82,730,810,200,146) with {Target=0},ledge];
            if(change=="moved")world.Windows=[world.Edge(38,360,945,1010,82)];
            UntilGround(t);
            bool board=change=="open";
            Check(t.At.Foot.Ground.Id==(board?38:0) && t.At.Foot.Y==(board?940:1032) &&
                t.Actor.ManualActive && t.Space.Plan.Mode==mode,
                $"manual descending window contact respects {change} and retains the chosen activity");
            if(!board)continue;
            SendControl(t,None);SendControl(t,Down|Jump);t.Tick();
            if(t.At.Foot.Mode!=TravelMode.Falling)throw new Exception("manual downward jump failed");
            UntilGround(t);
            Check(t.At.Foot.Ground.Id==0 && t.Actor.ManualActive,
                "manual drop through a ledge cannot snap back to the departure window");
        }
        var upper=world.Edge(42,360,510,1050,85);
        var lower=world.Edge(45,290,887,1200,107);
        world.Windows=[upper,lower];
        var u=Controlled(810,510,world);
        SendControl(u,Down|Jump);u.Tick(0);u.Tick(.1);
        double before=u.At.Foot.Y;
        u.Actor.EndManual();u.Tick(.01);
        Check(u.At.Foot is {Mode:TravelMode.Falling,Ground.Id:45} && CloseTo(u.At.Foot.Y,before),
            "manual ESC just below a ledge starts a fall at the same contact toward a lower exposed window");
        UntilGround(u);
        Check(!u.Actor.ManualActive && u.At.Foot is {Ground.Id:45,Y:887},
            "manual ESC hands a lower landing back to ordinary pin tracking");
    }

    private static void CheckManualGrip()
    {
        var world=new World();
        var upper=world.Edge(70,590,410,740,320);
        var lower=world.Edge(71,210,960,1410,60);
        foreach(bool rope in new[]{false,true})
        foreach(string exit in new[]{"crest","release","escape","focus","mode","down"})
        {
            world.Windows=[upper,lower];
            var source=new FocusSource(world);
            var t=Controlled(rope?1327:593,world:world,scene:new Scene(source));
            SendControl(t,Up);t.Tick(.02);
            if(t.At.Climbing?.Route.Rope!=rope || t.Actor.Rails.Next!=null ||
                t.At.Action.Extra?.Art!=(rope?9:8))throw new Exception("manual grip unavailable "+t.Actor.ManualStatus);
            var hands=new HashSet<int>();
            for(int i=0;i<40;i++)
            {
                t.Tick(.025);
                hands.Add(t.At.Climbing!.Value.Pose.Frame);
            }
            double high=t.At.Foot.Y;
            SendControl(t,None);t.Tick(.2);
            if(hands.Count!=2 || !CloseTo(t.At.Foot.Y,high))throw new Exception("manual grip did not pause or animate");
            SendControl(t,Down);t.Tick(.15);
            if(t.At.Foot.Y<=high)throw new Exception("manual descent missing");
            double y=t.At.Foot.Y;
            switch(exit)
            {
                case "crest": SendControl(t,Up);break;
                case "release": SendControl(t,Jump);break;
                case "escape": t.Actor.EndManual();break;
                case "focus": source.Active=upper.Target;break;
                case "mode": t.Space.Plan.Choose(DayMode.Work,null,t.Time);break;
            }
            t.Tick(.01);
            if(exit is "escape" or "focus" or "release" or "mode")
                if(!CloseTo(y,t.At.Foot.Y) || t.At.Foot.Mode!=TravelMode.Falling || t.Actor.Rail!=null)
                    throw new Exception("manual rail release changed contact "+exit);
            UntilGround(t);
            int target=exit switch{"crest"=>70,"down" or "mode"=>0,_=>71};
            Check(t.At.Foot.Ground.Id==target && t.Actor.Rail==null && !t.Actor.Rails.Active &&
                t.Actor.ManualActive==(exit is "crest" or "down" or "release"),
                $"manual {(rope?"rope":"ladder")} {exit} finishes on the correct support with no stale reservation");
        }
    }

    private static void CheckManualLimits()
    {
        var world=new World();
        var upper=world.Edge(29,590,410,740,320);
        world.Windows=[upper];
        var t=Controlled(565,world:world);
        SendControl(t,Up);
        t.Tick(.016);
        if(t.At.Foot.X!=565 || t.At.Climbing?.Pose.Phase!=RailPhase.Catch)
            throw new Exception("manual reach missed the first catch pose");
        for(int i=0;i<10;i++)
        {
            double x=t.Actor.X;
            t.Tick(.016);
            if(t.Actor.X<x || t.Actor.X>x+6)throw new Exception("manual reach warped");
        }
        Check(t.Actor.X==593 && t.At.Action.Extra?.Art==8 && t.At.Foot.Y<1032,
            "manual nearby ladder takes a short smooth catch before climbing");
        for(int i=0;i<12;i++)t.Tick(.03);
        SendControl(t,Up|Jump);t.Tick(.025);
        SendControl(t,Up);t.Tick(.025);
        Check(t.At.Foot.Mode==TravelMode.Falling && t.At.Climbing==null,
            "manual held up cannot immediately catch a released rail");
        t=Controlled(593,world:world);
        SendControl(t,Up);t.Tick(.01);t.Tick(.12);
        world.Windows=[world.Edge(77,520,350,125,500) with {Target=0},upper];
        t.Tick(.12);
        Check(!t.Actor.ManualActive && t.Actor.Rail==null && t.At.Foot.Mode==TravelMode.Falling,
            "manual newly covered rail releases at its current height");
        world.Windows=[upper];
        t=Controlled(900,410,world);
        world.Windows=[world.Edge(29,610,430,740,320)];
        t.Tick(.2);
        Check(t.Actor.ManualActive && t.At.Foot is {X:920,Y:430,Ground.Id:29},
            "manual visible moving window carries its foot exactly once");
        world.Floor=new(new Rect(1920,0,1920,1032),1,Monitor:new Rect(1920,0,1920,1080));
        world.Windows=[world.Edge(29,2530,430,740,320)];
        t.Tick(.2);t.Tick(.18);
        Check(!t.Actor.ManualActive && t.At.Foot is {X:2840,Y:430,Ground.Id:29} &&
            t.Motion.DisplayArea.Work.Left==1920,
            "manual support moved to another screen hands back its translated contact without a second shift");
        t=Controlled(149);
        t.Actor.ManualFrames(13)[0].Frame=null;
        t.Actor.ManualFrames(31)[0].Frame=null;
        SendControl(t,Left|Attack);t.Tick(.02);
        Check(!t.Actor.Drive!.Attacking && t.At.Action.Extra==null && t.Actor.ManualStatus.Contains("화면 안쪽"),
            "manual wide blade is refused before a single clipped frame can paint");
        t=Controlled();
        SendControl(t,Attack);t.Tick();
        t.Actor.ManualFrames(13)[1].Frame=null;
        t.Tick(.16);
        Check(!t.Actor.Drive!.Attacking && t.At.Action.Extra==null,
            "manual withdrawn source art cannot survive in a staged attack");
        t=Controlled();
        SendControl(t,Right);
        for(int i=0;i<48;i++)t.Tick(.016);
        long before=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<240;i++)t.Tick(.016);
        long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        Check(bytes<4096 && t.World.Scans<=2,
            $"manual ordinary 240-tick walk stays bounded ({bytes} allocated bytes)");
    }

    private static void CheckManualLife()
    {
        var t=Controlled();
        t.Space.SetDirectDrag(false);
        Check(!t.Actor.ManualActive && !t.Actor.BeginManual(),"manual lock immediately clears control");
        t.Space.SetDirectDrag(true);
        t.Actor.BeginManual();t.Tick();
        Check(!t.Actor.SetManual(256) && !t.Actor.ManualActive,"manual invalid snapshot fails closed");
        t.Actor.BeginManual();t.Tick();
        t.Actor.Occluded=true;t.Tick();
        Check(!t.Actor.ManualActive,"manual protected interruption ends input ownership");
        t.Actor.Occluded=false;t.Tick();t.Actor.BeginManual();t.Tick();
        t.Tick(idle:true);
        Check(!t.Actor.ManualActive,"manual idle cancels input");
        t=Controlled();
        var target=t.World.Edge(42,700,300,740,237);
        t.Actor.EndManual();
        t.Space.Plan.Choose(DayMode.Hunt,target,t.Time);
        t.Tick();
        if(!t.Actor.BeginManual())throw new Exception("manual hunt begin");
        SendControl(t,Right);t.Tick(.1);
        t.Space.Plan.UpdateTarget(t.World.Edge(42,701,310,720,217));
        t.Tick(.05);
        Check(t.Actor.ManualActive && t.Space.Plan.Mode==DayMode.Hunt,
            "manual unchanged selected owner moving its window preserves input and the mode");
        t.Space.Plan.UpdateTarget(t.World.Edge(43,650,300,800,220));
        t.Tick(.05);
        Check(!t.Actor.ManualActive && t.Space.Plan.Target?.Target==43 && !t.Actor.SetManual(0),
            "manual replacement of the selected owner invalidates stale movements");
        t=Controlled();
        SendControl(t,Right);t.Tick(.1);
        t.Drop(1240,860,ManualArt.Value.Groups[0][0].Frame!);
        UntilGround(t);
        Check(!t.Actor.ManualActive && !t.Space.Moving && t.Actor.X==1240,
            "manual drag overrides locomotion without a second drop at the old coordinates");
        var group=new MeetingSpace(new Random(65));
        var world=new World();
        var party=new Tour[6];
        for(int i=0;i<6;i++)party[i]=new Tour(world,i+75,space:group,lane:i);
        group.Plan.Automatic=true;
        foreach(var pet in party)
        {
            pet.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.Off);
            pet.Tick();
        }
        var a=party[0];
        if(!a.Actor.BeginManual())throw new Exception("manual party unavailable");
        Check(!party[1].Actor.BeginManual() && !group.Moving && group.Controlled==a.Actor,
            "manual control belongs to only one registered pet");
        SendControl(a,Left);
        bool met=false,crossed=false;
        double first=a.Actor.X;
        for(int i=0;i<440;i++)
        {
            foreach(var pet in party)pet.Tick(.025);
            double gap=a.Actor.X-party[1].Actor.X;
            if(Math.Abs(gap)<a.Actor.Route.Radius)met=true;
            if(met && gap<0)crossed=true;
            if(a.Actor.Reaction!=null)throw new Exception("manual intercepted by a social gesture");
        }
        Check(crossed && first-a.Actor.X>1000 && party.Skip(1).All(p=>p.Actor.Walked>0),
            "manual pet passes through a peer while five independent walkers continue");
        group.Detach(a.Actor);
        Check(group.Controlled==null && !a.Actor.ManualActive && !a.Actor.SetManual(1),
            "manual removal cannot route stale input to a replacement");
    }
}
