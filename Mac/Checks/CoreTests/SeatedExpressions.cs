using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Use actual seat selection, press hit testing, camera geometry and pose
    // resolution. No clock sleeps, image service or real desktop.
    private sealed class SeatedTrial
    {
        public readonly Walker Pet;
        public readonly RestFrames Rest;
        public readonly GreetingFrames Faces;
        public readonly WalkMotion Motion=new(body71,0,new Random(61));
        public readonly Scene Scene=new(new World());
        public readonly DirectDrag Pointer=new();
        private readonly Frame ordinary;
        public WalkResult Result;
        public SpriteLayout Draw;
        public double Time;
        public int Requests;
        public SeatedTrial(Temper trait=Temper.Lively,bool warm=true)
        {
            var library=new Library();
            Rest=new(library,loadFace:()=>Requests++);
            ordinary=Sample.Make(library.Groups[0][0]);
            library.Store(library.Groups[0][0],ordinary);
            Rest.Store(Rest.Seat,Sample.Make(Rest.Seat));
            Faces=new(Rest);
            // Have every standing expression ready even in cold-seat tests.
            foreach(var slot in Faces.Slots) Faces.Store(slot,Sample.Make(slot));
            if(warm)
            {
                foreach(var kind in Enum.GetValues<Greeting>())
                    if(Faces.SeatedSlot(kind) is {} slot)Faces.Store(slot,Sample.Make(slot));
                foreach(var blink in Rest.Expressions.Take(3))Rest.Store(blink,Sample.Make(blink));
            }
            var space=new MeetingSpace();
            Pet=new Walker(0,space,Faces,()=>Requests++,new Random(119)) {
                Trait=trait, Options=new(true,8,Intensity.Off,Intensity.High,Intensity.High,Intensity.Off)
            };
            space.Attach(Pet);
            for(int i=0;i<7200;i++)
            {
                Tick();
                if(Draw.Seated && Draw.Image==Rest.Sitting && Pet.Life.Current==BreakPose.Sit)return;
            }
            throw new Exception("no voluntary seated frame");
        }

        public void Tick()
        {
            Time+=.025;
            Scene.Update(Time);
            Result=Motion.Advance(Scene,Scene.Area!.Value,Pet,default,false,false,.025,Time);
            Draw=SpriteLayout.Plan(Motion.DisplayArea,Result,ordinary,Result.Picture(null));
            Motion.RecordDrawing(Draw.Center,Draw.ContactY);
        }
        public void SeatedTick()
        {
            var prior=Draw;
            Tick();
            if(!Pet.LastSitting || !Result.Sitting || !Draw.Seated || !Result.Action.Perched ||
                Draw.Image.Art!=7 || Result.Action.Rise!=0 || Draw.ContactY!=prior.ContactY || Draw.Center!=prior.Center)
                throw new Exception($"posture changed at {Time:F3} art {Draw.Image.Art}, cue {Pet.Touching}, {Pet.Life.Current}");
        }
        public Point Press()
        {
            var pixel=new int[1];
            for(int y=(int)Draw.Ink.Top;y<Draw.Ink.Bottom;y+=2)
            {
                var p=new Point(Draw.Center,y);
                if(Pointer.Press(Pet,p,Draw,Result.Path.Scale,Result.Action.Pose,1,Time,pixel))return p;
            }
            throw new Exception("seated sample did not accept a press");
        }
        public void Release(Point point)=>Pointer.Finish(Pet,Motion,Scene,point,Time);
        public HashSet<int> Observe()
        {
            var seen=new HashSet<int>();
            for(int i=0;i<160 && Pet.Touching;i++)
            {
                SeatedTick();
                if(Result.Action.Gesture)seen.Add(Draw.Image.Expression);
            }
            if(Pet.Touching)throw new Exception("feedback never released its seat");
            return seen;
        }
    }

    private static void CheckSeatedExpressions()
    {
        foreach(var trait in Enum.GetValues<Temper>())
        {
            var h=new SeatedTrial(trait);
            if(trait==Temper.Calm)h.Pet.Options=h.Pet.Options with {Walking=Intensity.High};
            var p=h.Press();
            for(int i=0;i<10;i++)h.SeatedTick();
            h.Release(p);
            var faces=h.Observe();
            Check(faces.Contains(0) && faces.Any(id=>id is 1 or 2 or 5) && h.Requests==0 &&
                h.Pet.Life.Current==BreakPose.Sit,"seated press, face and recovery without standing "+trait);
        }
        var blink=new SeatedTrial();
        for(int i=0;i<7200 && blink.Draw.Image.Expression!=6;i++)blink.Tick();
        Check(blink.Draw.Seated && blink.Draw.Image.Expression==6,"voluntary seated blink is visible");
        var finger=blink.Press();
        blink.SeatedTick();
        blink.Release(finger);
        Check(blink.Observe().Any(id=>id is 1 or 2 or 5),"press during blink keeps the seated body");
        foreach(bool late in new[]{false,true})
        {
            var h=new SeatedTrial(warm:false);
            h.Release(h.Press());
            var wanted=h.Faces.Next ?? throw new Exception("no seated face request");
            for(int i=0;i<10;i++)h.SeatedTick();
            Check(h.Requests==1 && wanted.Motion.Id==7 && h.Draw.Image==h.Rest.Sitting,
                "no standing substitute during cold seated tap");
            if(late)h.Faces.Store(wanted,Sample.Make(wanted));
            var shown=h.Observe();
            Check(shown.Contains(0) && shown.Any(id=>id!=0)==late && h.Faces.Next==null,
                "late or missing seated image, received="+late);
        }
        var stale=new SeatedTrial(warm:false);
        stale.Release(stale.Press());
        var requested=stale.Faces.Next!;
        var other=stale.Faces.Cached(13)[0];
        stale.Faces.Store(requested,Sample.Make(other));
        stale.SeatedTick();
        other.Frame=Sample.Make(other);
        stale.Rest.CheckPose(other);
        stale.SeatedTick();
        Check(stale.Draw.Image==stale.Rest.Sitting && stale.Observe().SetEquals([0]),
            "a rejected in-progress image falls back to the same seat");
        var interrupted=new SeatedTrial();
        interrupted.Release(interrupted.Press());
        interrupted.SeatedTick();
        interrupted.Pet.BeginMenu();
        interrupted.SeatedTick();
        interrupted.Pet.EndMenu(false);
        interrupted.SeatedTick();
        Check(!interrupted.Pet.Touching && interrupted.Faces.Current==null &&
            interrupted.Pet.Life.Current==BreakPose.Sit,"opening a menu mid-tap keeps the original seat");
        var menu=new SeatedTrial();
        menu.Pet.BeginMenu();
        for(int i=0;i<24;i++)menu.SeatedTick();
        menu.Pet.EndMenu(true);
        Check(menu.Observe().Contains(5),"pending checklist keeps the seated glance");
        menu.Pet.BeginMenu();
        menu.Pet.CompleteSchedule();
        menu.SeatedTick();
        menu.Pet.EndMenu(false);
        var completion=menu.Observe();
        Check(completion.Contains(1) && completion.Contains(2),"seated celebration keeps feet down");
        foreach(var bond in Enum.GetValues<Bond>())
        {
            menu.Pet.Options=menu.Pet.Options with {Walking=Intensity.High};
            var before=menu.Draw.Center;
            menu.Pet.MakeRoom(menu.Pet.X+30);
            menu.Pet.Greet(true,menu.Time,1,bond);
            bool reacted=false;
            for(int i=0;i<80;i++)
            {
                menu.SeatedTick();
                reacted|=menu.Draw.Image.Expression!=0;
            }
            menu.Pet.Leave();
            menu.SeatedTick();
            Check(reacted && menu.Draw.Center==before,"greeting from a seat "+bond);
        }
        var drag=new SeatedTrial();
        var hit=drag.Press();
        drag.SeatedTick();
        var up=new Point(hit.X,hit.Y-190);
        drag.Pointer.Track(drag.Pet,drag.Motion,up,drag.Time);
        drag.Tick();
        Check(!drag.Pet.LastSitting && !drag.Draw.Seated && drag.Result.Foot.Mode==TravelMode.Held,
            "drag releases seated pose");
        drag.Release(up);
        drag.Tick();
        Check(!drag.Pet.LastSitting && !drag.Draw.Seated && drag.Result.Foot.Flying,
            "fall after seated drag does not reuse chair");
        var resume=new SeatedTrial();
        resume.Release(resume.Press());
        resume.Pet.Options=resume.Pet.Options with {Lifestyle=Intensity.Off,Walking=Intensity.High};
        for(int i=0;i<240 && resume.Pet.Walked==0;i++)resume.Tick();
        Check(!resume.Pet.LastSitting && !resume.Pet.Touching && resume.Pet.Walked>0,
            "disabling lifestyle clears the seat and resumes walking");
        foreach(bool warm in new[]{true,false})
        {
            var life=new SeatedTrial(warm:warm);
            bool responding=false,restored=false;
            for(int i=0;i<18000 && !restored;i++)
            {
                var previous=life.Draw.Seated;
                life.Tick();
                if(life.Pet.Life.Current!=BreakPose.Sit)continue;
                if(previous && !life.Draw.Seated)throw new Exception("standing gap inside seated rest");
                if(life.Result.Action.Gesture)
                {
                    if(!life.Draw.Seated || life.Draw.Image.Art!=7 || (life.Draw.Image.Expression!=0)!=warm)
                        throw new Exception("wrong ending expression during seated rest");
                    responding=true;
                }
                else if(responding)restored=life.Draw.Image==life.Rest.Sitting;
            }
            Check(restored,"spontaneous seated smile or wink and neutral recovery, warm="+warm);
        }
    }
}
