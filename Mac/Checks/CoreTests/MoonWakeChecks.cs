namespace Avatar;

internal static partial class Checks
{
    private static void CheckMoonWake()
    {
        var failures=new List<Exception>();
        void Run(Action check)
        {
            try {check();}
            catch(Exception ex){failures.Add(ex);}
        }
        foreach(bool nap in new[]{false,true})
        foreach(string input in new[]{"tap","drag","cancel","covered"})
            Run(()=>MoonWakeInput(nap,input));
        Run(()=>MoonWakeInput(true,"rest-continuation"));
        Run(()=>MoonWakeInput(true,"rest-after-cancel"));
        Run(()=>MoonWakeIndoor(true));
        Run(()=>MoonWakeIndoor(false));
        Run(MoonWakeNeighbours);
        if(failures.Count>0)throw new AggregateException(failures);
    }

    // E06.0/.2 blinks and the ordinary standing E08 reaction are independent.
    private static bool MoonWakeFace(RestFrames rest,Frame body)=>
        body==rest.ProneEyes[1].Frame || body==rest.Expressions[1].Frame ||
        body==rest.ProneSleepFace.Frame || body==rest.SeatedSleepFace.Frame;

    private static void MoonWakeInput(bool nap,string input)
    {
        // Use the walking controller, layout and input adapter on one offline pet.
        // A tap can start and finish between two draws. A cancelled press must
        // neither invent a tap nor resume a dream that has already disappeared.
        string label=$"moon wake {(nap?"nap":"rest")} {input}";
        var desk=new World();
        var scene=new Scene(desk);
        var space=new MeetingSpace(new Random(153));
        space.Plan.Automatic=true;
        space.Plan.SetHome(1,false);
        space.Plan.SetAppearance(145,false);
        var rest=new RestFrames(new Library());
        var faces=new GreetingFrames(rest);
        foreach(var slot in new[]{rest.Seat,rest.Expressions[1],rest.Prone,rest.ProneEyes[1]})
            rest.Store(slot,Sample.Make(slot));
        foreach(int id in new[]{0,2,5,6,30})
            foreach(var slot in faces.Cached(id))slot.Frame=Sample.Make(slot);
        var pet=new Walker(0,space,faces,()=>{},new Random(74)){SizePercent=80};
        space.Attach(pet);
        var motor=new WalkMotion(body71,0,new Random(234));
        var pointer=new DirectDrag(scene);
        var air=faces.Cached(6)[0].Frame;
        double now=0;
        WalkResult frame=default;
        SpriteLayout Tick()
        {
            now+=.025;
            scene.Update(now);
            frame=motor.Advance(scene,desk.Floor,pet,default,false,false,.025,now);
            var pose=frame.Action.Pose;
            var ordinary=faces.Cached(pose.Index<3 ? 0:2)[pose.Index<3 ? pose.Index:pose.Index-3].Frame!;
            var draw=SpriteLayout.Plan(motor.DisplayArea,frame,ordinary,frame.Picture(air),false,pet,now);
            motor.RecordDrawing(draw.Center,draw.ContactY);
            // There is no second walker or cover in this isolated fixture.
            if(draw.Image.DreamArt>=0)pet.Thought.ConfirmDream(pet,draw.Image,now);
            return draw;
        }
        Tick();
        pet.X=pet.Route.Center;
        if(nap)
        {
            pet.Life.Needs.Prime(.32,.92);
            for(int i=0;i<128 && pet.Life.Current!=BreakPose.Nap;i++)
                pet.Life.Pause(pet,faces,1.6,now);
            if(pet.Life.Current!=BreakPose.Nap)throw new Exception(label+" missing nap");
        }
        else space.Plan.Choose(DayMode.Rest,null,now);
        var dream=Tick();
        for(int i=0;i<480 && dream.Image.DreamArt<0;i++)dream=Tick();
        var old=dream.Image;
        if(!dream.Decorated || old.DreamArt<0 || old.DreamPicture==null || !MoonWakeFace(rest,old.Body) ||
           (nap ? pet.Life.Current!=BreakPose.Nap : !pet.RestSleeping))
            throw new Exception(label+" no visible sleeping dream");
        // Materialise the composite as the native renderer would, so
        // testing its release cannot pass on a never-decoded image.
        _=old.Image;
        if(old.Resident==null)throw new Exception(label+" missing decoded frame");
        // Switching activity alone should keep the exact sleeping posture.
        // A cancelled press in that same interval must clear this handoff.
        if(input=="rest-continuation")
        {
            space.Plan.Choose(DayMode.Rest,null,now);
            var continued=Tick();
            Check(pet.RestSleeping && continued.Image.Body==old.Body && continued.Image.DreamArt<0 &&
                old.Resident==null,label+" keeps the sleeping body but retires the previous clip");
            return;
        }
        double scale=frame.Path.Scale;
        var start=new System.Windows.Point(dream.Center,dream.ContactY-32*scale);
        if(!pointer.Press(pet,start,dream,scale,frame.Action.Pose,1,now,[0]) || !pet.PointerDown)
            throw new Exception(label+" no body hit");
        void Awake(SpriteLayout draw,string phase)
        {
            if(draw.Image.DreamArt>=0 || draw.Image.DreamPicture!=null || draw.Image.Body==old.Body ||
               MoonWakeFace(rest,draw.Image.Body) || pet.RestSleeping || pet.Dozing)
                throw new Exception($"{label} leaked sleep at {phase} / {draw.Image.Art} E{draw.Image.Expression}");
        }
        // A covered release must cancel the pending tap just like a
        // display-origin change or loss of capture in the Mac host.
        if(input is "cancel" or "drag")Awake(Tick(),"press");
        if(input=="drag")
        {
            var cursor=new System.Windows.Point(start.X-230,start.Y-300);
            if(!pointer.Track(pet,motor,cursor,now) || !space.IsHeld(pet))
                throw new Exception(label+" grip not claimed");
            Awake(Tick(),"held");
            if(frame.Foot.Mode!=TravelMode.Held)throw new Exception(label+" missing held frame");
            pointer.Finish(pet,motor,scene,cursor,now);
        }
        else if(input=="cancel")pointer.End(pet,motor);
        else pointer.Finish(pet,motor,scene,start,now,allowTap:input=="tap");
        if(pointer.Pressed || space.Moving || pet.PointerDown || pet.Touching!=(input=="tap"))
            throw new Exception(label+" wrong release or tap state");
        if(input=="rest-after-cancel")space.Plan.Choose(DayMode.Rest,null,now);
        Awake(Tick(),"release");
        if(input=="tap" && !frame.Action.Gesture || input=="drag" && !frame.Foot.Flying ||
           pet.Life.Current==BreakPose.Nap || old.Resident!=null)
            throw new Exception($"{label} interrupted life={pet.Life.Current} gesture={frame.Action.Gesture} "+
                $"travel={frame.Foot.Mode} decoded={old.Resident!=null}");
        // A previously composed frame can arrive after an input event.
        // The user may see an ordinary reaction, never that stale dream.
        var stale=pet.Thought.Show(pet,old,now,frame.Action.Pose.Right);
        if(stale.DreamArt>=0 || stale.DreamPicture!=null)throw new Exception(label+" stale dream replay");
        for(int i=0;i<40;i++)Awake(Tick(),"recovery");
        Check(!pet.FinishingDrop && !pet.InTransit && !pet.AwaitingLanding &&
            pet.Life.Current!=BreakPose.Nap && old.Resident==null,label+" clears the dream and its decoded frame");
    }

    private static void MoonWakeIndoor(bool tap)
    {
        // Keep both sleep faces available. Wait for a real E08 slot selection
        // and for the airborne part of a jump inside the side bubble.
        string label=tap ? "moon wake indoor tap":"moon wake indoor drag";
        for(int seed=74;seed<90;seed++)
        {
            var room=new GroupRestChecks.Room(1,seed:seed);
            room.Shelter();
            room.Plan.HomeScreen=room.Floor.Work;
            var pet=room.Pets[0];
            var rest=room.Frames[0];
            foreach(var slot in new[]{rest.Prone,rest.ProneEyes[1]})
                rest.Store(slot,Sample.Make(slot));
            // E19 robot pixels distinguish the two E08 test slots from E00.
            // Simulate the verified cache flags only for these robot frames.
            // No private art, preview registration or equipment is consulted.
            foreach(var slot in new[]{rest.ProneSleepFace,rest.SeatedSleepFace})
                rest.Store(slot,Sample.Make(new Slot(slot.Motion,0,"E19.0")));
            foreach(int id in new[]{0,6})
                foreach(var slot in rest.MotionFrames(id))
                    slot.Frame=new Frame(Sample.Make(slot).Image,true){VerifiedBody=true};
            room.Plan.Choose(DayMode.Work,null,room.Now);
            room.Settle();
            if(!pet.InHome)throw new Exception(label+" did not reach the bench");
            room.Plan.Automatic=true;
            room.Plan.Choose(DayMode.Rest,null,room.Now);
            for(int i=0;i<40*12;i++)
            {
                room.Tick();
                var image=room.WithThought(0,0).Image;
                if(image.DreamArt!=6 || image.DreamPicture?.Art!=6 ||
                   image.Body!=rest.SeatedSleepFace.Frame && image.Body!=rest.ProneSleepFace.Frame)continue;
                if(!pet.RestSleeping || image.Bubble.Side==0 || image.Expression!=8)
                    throw new Exception(label+" did not render an indoor sleeping face");
                _=image.Image;
                room.Drag(0,new System.Windows.Point(-1250,330),tap:tap);
                if(pet.RestSleeping || pet.PointerDown || room.Space.Moving || pet.Touching!=tap)
                    throw new Exception(label+" did not finish input cleanly");
                for(int t=0;t<60;t++)
                {
                    room.Tick();
                    var current=room.WithThought(0,0).Image;
                    if(pet.RestSleeping || current.Body==image.Body || current.DreamArt>=0 ||
                       current.DreamPicture!=null || image.Resident!=null ||
                       MoonWakeFace(rest,current.Body))
                        throw new Exception($"{label} E08 or jump survived waking at tick {t}");
                }
                if(pet.InHome!=tap || pet.FinishingDrop || pet.InTransit)
                    throw new Exception(label+" wrong home or landing state");
                for(int t=0;t<400;t++)
                {
                    room.Tick();
                    var next=room.WithThought(0,0).Image;
                    // A fresh sleep is possible, but the quiet interval after
                    // a displayed dream outlasts these first ten seconds.
                    if(next==image || next.DreamArt>=0 || !pet.RestSleeping && MoonWakeFace(rest,next.Body))
                        throw new Exception(label+" old sleep replayed on the way back to rest");
                }
                Check(pet.RestSleeping && image.Resident==null,
                    label+" interrupts an E08 jump and permits a fresh sleep");
                return;
            }
        }
        throw new Exception(label+" no visible E08 jump in seeded sleep episodes");
    }

    private static void MoonWakeNeighbours()
    {
        // Distant friends may overlap after staggered starts. The first
        // friend's active memory must steer the other toward its jump.
        var room=new GroupRestChecks.Room(6);
        room.Shelter();
        room.Plan.SetHome(1,false);
        room.Plan.Automatic=true;
        for(int i=0;i<6;i++)
            foreach(var slot in room.Frames[i].MotionFrames(5))slot.Frame=Sample.Make(slot,i);
        foreach(int i in new[]{4,5})
            foreach(var slot in room.Frames[i].MotionFrames(6))
                slot.Frame=new Frame(Sample.Make(slot,i).Image,true){VerifiedBody=true};
        room.Plan.Choose(DayMode.Rest,null,room.Now);
        room.For(9);
        if(!room.Pets.All(p=>p.RestSleeping))throw new Exception("moon wake missing six sleeping pets");
        room.WithThought(0,0);
        room.WithThought(4,0);
        room.WithThought(5,0);
        room.For(1);
        var opening=room.WithThought(0,0).Image;
        Check(opening.DreamArt==5 && room.WithThought(4,0).Image.DreamArt<0,
            "moon wake two friends with different choices never open in lockstep");
        room.For(1.025);
        var first=room.WithThought(0,0).Image;
        var last=room.WithThought(5,0).Image;
        if(first.DreamArt!=5 || last.DreamArt!=6 || first.Body==last.Body)
            throw new Exception($"moon wake missing staggered dreams {first.DreamArt}/{last.DreamArt}");
        _=first.Image;
        _=last.Image;
        room.Drag(0,default,tap:true);
        room.Tick();
        var awake=room.WithThought(0,0).Image;
        var sleeping=room.WithThought(5,0).Image;
        Check(!room.Pets[0].RestSleeping && room.Pets[0].Touching && awake.DreamArt<0 &&
            first.Resident==null && room.Pets.Skip(1).All(p=>p.RestSleeping && !p.Touching) &&
            sleeping.DreamArt==6 && sleeping.Body==last.Body && last.Resident!=null,
            "moon wake tapping one of six pets leaves the others asleep and preserves a distant dream");
    }
}
