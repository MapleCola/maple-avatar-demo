using System.Windows;

namespace Avatar;

// Probe the speaking beat separately so no encounter probability or random
// hand game can turn a missing attack or a detached expression into a pass.
internal sealed partial class Walker
{
    internal Performance? GestureAt(MapleMeeting line,int turn,double phase,WalkTrack track) =>
        FriendGesture(line,turn,phase,track);
    internal bool RecentlySawHop(Walker partner,double now)=>RecentOpening(partner,now)==Sign.Hop;
}

internal static partial class Checks
{
    private static void CheckFriendGestures()
    {
        var area=new DesktopArea(new Rect(0,0,3000,1000),1);
        var target=area with {Target=7,Frame=new Rect(1700,160,1120,840)};
        var track=WalkTrack.Place(area,new Rect(112,108,76,92),0,out _,true);
        var floor=Corridor.For(area,track,false);
        var space=new MeetingSpace(new Random(843));
        space.Plan.Automatic=true;
        space.Plan.Choose(DayMode.Hunt,target,0);
        int loads=0;
        var left=new GreetingFrames(new RestFrames(new Library()));
        var right=new GreetingFrames(new RestFrames(new Library()));
        Walker Start(int lane,GreetingFrames faces)
        {
            var pet=new Walker(lane,space,faces,()=>loads++,new Random(325+lane));
            space.Attach(pet);
            pet.Occluded=true;
            pet.Advance(floor,track,default,false,0,0);
            pet.Place(floor,625+lane*220,false);
            pet.Occluded=false;
            return pet;
        }
        var a=Start(0,left);
        var b=Start(1,right);
        Check(space.StartGestureSample(a,b,1)==1 && space.MeetingFor(a) is {Turns:4} &&
            space.MeetingFor(b)==space.MeetingFor(a),"gesture QA places a pair safely outside a selected game");
        var line=space.MeetingFor(a)!.Value;
        int before=loads;
        Performance? At(Walker pet,int turn,double phase=.5)=>pet.GestureAt(line,turn,phase,track);
        void Ready(Slot slot,int lane=0)=>slot.Frame=Sample.Make(slot,lane);
        var ordinary=left.Cached(0)[0];
        Ready(ordinary);
        Check(At(a,0)==null,"gesture no art falls back to the ordinary reply");
        foreach(int id in new[]{10,12,24,25,30,31,32})
        {
            var unlikely=left.Cached(id);
            foreach(var slot in unlikely)Ready(slot);
            Check(At(a,200+id)==null && !a.CanSignal,
                $"gesture A{id} alone cannot start a display without a target");
            foreach(var slot in unlikely)slot.Frame=null;
        }
        var clip=left.Cached(13);
        var smile=right.Slots[(int)Greeting.Smile];
        Ready(smile,1);
        Ready(clip[0]);
        Ready(clip[2]);
        Check(At(b,1)?.Extra==smile.Frame && At(a,2)==null,"gesture never plays a partial attack");
        clip[1].Frame=clip[0].Frame;
        Check(At(b,3)?.Extra==smile.Frame && At(a,4)==null,"gesture rejects duplicate placeholders in a swing");
        Ready(clip[1]);
        Check(At(a,4)==null,"gesture a late load cannot start halfway through the turn");
        Check(At(b,5,.01) is {Extra:null} && At(a,6)==null,
            "gesture a chosen but unseen face cannot prompt a display");
        Check(At(b,7)?.Extra==smile.Frame,"gesture a visible smile can prompt a small demonstration");
        var played=new List<Frame>();
        for(int tick=0;tick<90;tick++)
        {
            if(At(a,8,tick/90d) is not {Extra:{} pose} act)continue;
            if(act.Pose.Right || !act.Gesture || act.Center!=a.X || act.Rise!=0)
                throw new Exception("swing moved toward a partner or shifted its pivot");
            var motion=new WalkResult(track,act,new(Ground.Of(floor),a.X,floor.Platform.Floor,
                TravelMode.Walking,0),false,false);
            var layout=SpriteLayout.Plan(area,motion,ordinary.Frame!,motion.Picture(null));
            if(layout.Image!=pose || layout.ContactY!=floor.Platform.Floor)
                throw new Exception("prepared attack did not survive layout");
            if(played.LastOrDefault()!=pose)played.Add(pose);
        }
        Check(played.SequenceEqual(clip.Select(s=>s.Frame)),"gesture attack draws each original frame once in order, facing away");
        var tears=b.Faces.Slots[2];
        Ready(tears,1);
        var cry=right.Rest.NextReaction()!;
        right.Store(cry,Sample.Make(cry,1));
        space.Plan.SetAppearance(100,true);
        Check(At(b,9)?.Extra==smile.Frame && At(a,10)==null,
            "gesture a demonstration gets no tears and cannot repeat on another smile");
        space.Plan.SetAppearance(100,false);
        Check(At(b,11)?.Extra==smile.Frame,"gesture a disabled cry does not leak from its old slot");
        foreach(var slot in clip)slot.Frame=null;
        var duck=left.Cached(4)[0];
        Ready(duck);
        var counts=new HashSet<int>();
        for(int turn=12;turn<56;turn+=2)
        {
            int runs=0;
            bool down=false;
            for(int tick=0;tick<=90;tick++)
            {
                var act=At(a,turn,tick/90d)??throw new Exception("missing prone gesture");
                if(act.Extra!=null && (act.Extra!=duck.Frame || act.Extra.Expression!=0 ||
                   act.Perched || !act.Gesture || act.Center!=a.X || act.Rise!=0))
                    throw new Exception("a duck used a nap image, moved the anchor or invented a frame");
                if(!down && act.Extra!=null)runs++;
                down=act.Extra!=null;
            }
            counts.Add(runs);
        }
        Check(counts.Contains(1) && counts.Any(i=>i is 2 or 3) && counts.All(i=>i is >=1 and <=3),
            "gesture ducks once or taps down repeatedly with real standing gaps");
        Check(At(b,55)?.Extra==smile.Frame,"gesture the other character answers with its own standing smile");
        duck.Frame=null;
        var jump=a.Faces.Slots[1];
        jump.Frame=Sample.Make(ordinary);
        Check(At(a,55)==null,"gesture a mislabeled neutral image cannot impersonate a jump face");
        Ready(jump);
        // Sample halfway between display ticks so neither the launch nor
        // the landing lies on a rounding boundary. Test both travel scales.
        int trial=800;
        foreach(double scale in new[]{1.5,2.0})
        {
            var route=track with {BaseScale=scale};
            int turn=trial++;
            int visible=0;
            for(int tick=-12;tick<12;tick++)
            {
                double t=(tick+.5)/40;
                var action=a.GestureAt(line,turn,.5+t/line.Beat,route) ??
                    throw new Exception("missing jump turn");
                if(Math.Abs(t)>.2)
                {
                    if(action.Extra!=null || action.Rise!=0)throw new Exception("a jump face outlived its landing");
                    continue;
                }
                var motion=new WalkResult(route,action,new(Ground.Of(floor),a.X,floor.Platform.Floor,
                    TravelMode.Walking,0),false,false);
                var layout=SpriteLayout.Plan(area,motion,ordinary.Frame!,motion.Picture(null));
                if(layout.Image!=jump.Frame || action.Center!=a.X || action.Rise<=0)
                    throw new Exception($"jump sprite missing at {t}s from apex at travel scale {scale}");
                double expected=24*scale*(1-t*t/.04);
                if(Math.Abs(action.Rise-expected)>1e-7 ||
                   Math.Abs(floor.Platform.Floor-layout.ContactY-expected)>.501)
                    throw new Exception("a jump missed its projected arc");
                visible++;
            }
            Check(visible==16,$"gesture the same smiling sprite survives all 16 flight ticks at scale {scale}");
        }
        var up=At(a,56,.39);
        var apex=At(a,56);
        var downstroke=At(a,56,.61);
        Check(up is {Rise:>0} && apex?.Rise>up?.Rise && downstroke is {Rise:>0} &&
            Math.Abs(downstroke.Value.Rise-up.Value.Rise)<1e-7 &&
            up?.Extra==jump.Frame && apex?.Extra==jump.Frame && downstroke?.Extra==jump.Frame &&
            At(a,56,.91) is {Extra:null,Rise:0},"gesture one jump retains its actual face from takeoff to landing");
        // A limited wardrobe can have just the plain jump, a happy jump
        // and a standing smile. Reuse the plain face on some jumps too.
        var plain=left.Cached(6)[0];
        Ready(plain);
        var faces=new HashSet<Frame>();
        var lengths=new HashSet<int>();
        for(int i=0;i<40;i++)
        {
            int turn=100+2*i;
            var start=At(a,turn,.39)?.Extra;
            if(start==null || start!=At(a,turn,.5)?.Extra || start!=At(a,turn,.61)?.Extra)
                throw new Exception("a jump changed its face in flight");
            faces.Add(start);
            int shown=0;
            for(int tick=0;tick<145;tick++)
                if(At(b,turn+1,tick/145d)?.Extra==smile.Frame)shown++;
            lengths.Add(shown);
        }
        Check(faces.SetEquals([plain.Frame!,jump.Frame!]) && loads==before,
            "gesture ordinary jump and happy jump both survive a limited wardrobe without requesting art");
        Check(lengths.Count>2 && lengths.Min()>=80 && lengths.Max()<=150,
            "gesture repeated standing smiles vary within the short expression interval");
        var bystander=Start(2,new GreetingFrames(new RestFrames(new Library())));
        Check(At(a,2,.04) is {Extra:null} && !bystander.RecentlySawHop(b,1),
            "a selected opening has no effect until the first real pose");
        Check(At(a,2,.5) is {Rise:>0} && bystander.RecentlySawHop(b,1) &&
            !bystander.RecentlySawHop(a,1) && !bystander.RecentlySawHop(b,19),
            "another pair notices a recent opening, with no permanent turn order");
        a.Occluded=true;
        Check(!bystander.RecentlySawHop(b,1),"hidden partners cannot steer another pair's opening");
        a.Occluded=false;
        a.Options=a.Options with {Jumping=Intensity.Off};
        Check(At(a,58)==null,"gesture jump disabled skips airborne responses");
        Ready(duck);
        foreach(var mode in new[]{DayMode.Boss,DayMode.Work,DayMode.Rest,DayMode.Video})
            if(a.GestureAt(line with { Mode=mode },60,.5,track)!=null)throw new Exception("loud gesture in "+mode);
        space.Plan.Automatic=false;
        Check(At(a,60)==null,"gesture quiet modes and manual walking stay untouched");
        space.Plan.Automatic=true;
        space.Plan.UpdateTarget(target with {Frame=new Rect(a.X-24,160,120,840)});
        Check(At(a,62)==null && loads==before,"gesture entering the protected window suppresses art without a load");
        space.EndGreeting(a,8);
        Check(!space.Reacting && a.Reaction==null && b.Reaction==null && At(a,63)==null,
            "gesture both participants are released together");
        Check(a.AnsweredRecently(b,50) && b.AnsweredRecently(a,50) &&
            !a.AnsweredRecently(bystander,50) && !a.AnsweredRecently(b,152),
            "gesture familiarity belongs to actual partners and soon expires");
        space.Plan.UpdateTarget(target);
        bystander.Occluded=true;
        duck.Frame=smile.Frame=null;
        Ready(right.Cached(6)[0],1);
        foreach(var slot in left.Cached(17))Ready(slot);
        foreach(var slot in left.Cached(20))Ready(slot);
        Check(space.StartGestureSample(a,b,50)==1 && space.MeetingFor(a) is {Familiar:true},
            "gesture returning partners recognise each other without a fixed trait");
        line=space.MeetingFor(a)!.Value;
        int displays=0;
        for(int turn=301;turn<401;turn+=2)
        {
            if(At(b,turn) is not {Rise:>0})throw new Exception("missing hop before a big display");
            var reply=At(a,turn+1);
            if(reply?.Extra==null)continue;
            if(reply.Value.Extra.Art is not (17 or 20) || reply.Value.Pose.Right)
                throw new Exception("missing downward demonstration");
            displays++;
            bystander.X=a.X-10;
            bystander.Occluded=false;
            Check(At(a,turn+1,.56) is {Extra:null},
                "gesture a bystander entering the outward side stops a swing");
            bystander.Occluded=true;
        }
        Check(displays==1,"gesture A17 and A20 share a cooldown after a visible demonstration");
        space.EndGreeting(a,60);
        var saved=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try { CheckGestureLoading(target,floor,track,queue); }
        finally { SynchronizationContext.SetSynchronizationContext(saved); }
    }

    // Mirror the serial connected-character loader using only generated
    // samples. Opening the gallery or supplying an API account is unnecessary.
    private static void CheckGestureLoading(DesktopArea target,Corridor floor,WalkTrack path,UIQueue queue)
    {
        var feed=new RecoveryFeed(connected:true);
        using var group=new PetGroup(feeds:_=>feed,windows:(_,_)=>new HomeSurface(),
            scheduleFactory:_=>new ScheduleStub(),time:new Clock(),automatic:true,encounters:new Random(702));
        group.Space.Plan.Choose(DayMode.Hunt,target,0);
        group.Space.Plan.SetAppearance(100,true);
        group.Configure(PetSpec.Samples(2),false,true);
        queue.Pump();
        foreach(var pet in group.Pets)
        {
            var w=pet.Actor;
            w.Occluded=true;
            w.Advance(floor,path,default,false,0,0);
            w.Occluded=false;
            pet.SetAirborne(true);
            queue.Pump();
            pet.SetAirborne(false);
            for(int i=0;i<8;i++){w.Life.PrepareMore?.Invoke();queue.Pump();}
            if(!pet.Walking || pet.Loading ||
               pet.Greetings.Slots[(int)Greeting.Smile].Frame is not {Art:0,Expression:2} ||
               new[]{4,6,12,13,24}.Any(id=>!LocalLife.ThoughtReady(pet.Library.Groups[id])))
                throw new Exception("serial load path missed required optional gestures");
        }
        Check(FriendGestureQA.Apply(group,[1])==1,
            "gesture offline serial loader prepares both speakers without the gallery");
        var line=group.Space.MeetingFor(group.Pets[0].Actor)!.Value;
        int loads=feed.Reads.Count;
        for(int turn=0;turn<4;turn++)
        {
            double now=1+(turn+.5)*line.Beat;
            int speaker=(line.FirstLane+turn)%2;
            for(int i=0;i<2;i++)
            {
                var pet=group.Pets[(turn+i)%2];
                var action=pet.Actor.Advance(floor,path,default,false,.025,now,false);
                if((pet.Lane==speaker)!=(action.Extra!=null) || action.Center!=pet.Actor.X)
                    throw new Exception("the speaker changed or lost its real pose");
            }
        }
        queue.Pump();
        Check(feed.Reads.Count==loads,"gesture four speaking beats use only prepared frames");
    }
}
