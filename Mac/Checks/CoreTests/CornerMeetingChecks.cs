namespace Avatar;

internal static partial class Checks
{
    // Exercise the real floor, approach and waiting clocks. Only the desktop
    // geometry and the two offline characters are fixtures.
    private sealed class CornerRoom : IEnvironmentSource, IDropSource
    {
        public readonly World Geometry=new();
        public uint IdleMs { get; set; }
        public Reading Read()=>Geometry.Read() with {IdleMs=IdleMs};
        public DesktopArea? At(System.Windows.Point cursor)=>Geometry.At(cursor);
        public DesktopArea? Follow(nint handle)=>Geometry.Follow(handle);
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>Geometry.Supports(floor);
    }

    private sealed class CornerPair
    {
        public readonly CornerRoom Room=new();
        public readonly MeetingSpace Space;
        public readonly Scene Scene;
        public readonly Walker[] Pets=new Walker[2];
        public readonly GreetingFrames[] Faces=new GreetingFrames[2];
        public readonly WalkResult[] Drawn=new WalkResult[2];
        private readonly WalkMotion[] motions=new WalkMotion[2];
        public double Time;

        public CornerPair(Bond bond,bool loadFaces=true,bool delaySecondSeat=false)
        {
            Space=new MeetingSpace(new GreetingRoll(1)){Relationship=bond,Range=NoticeRange.Close};
            Scene=new Scene(Room);
            for(int lane=0;lane<2;lane++)
            {
                var library=new Library();
                var rest=new RestFrames(library);
                var faces=Faces[lane]=new GreetingFrames(rest);
                if (lane==0 || !delaySecondSeat) rest.Store(rest.Seat,Sample.Make(rest.Seat,lane==1));
                if (loadFaces)
                    foreach (var kind in Enum.GetValues<Greeting>())
                        if (faces.SeatedSlot(kind) is { } slot) faces.Store(slot,Sample.Make(slot,lane==1));
                var pet=Pets[lane]=new Walker(lane,Space,faces,()=>{},new Random(31+lane));
                Space.Attach(pet);
                motions[lane]=new WalkMotion(body71,lane,new Random(101+lane));
            }
        }

        public void Tick(double dt=.025)
        {
            Time+=dt;
            Scene.Update(Time);
            // Hosts can deliver partner callbacks in either order.
            for (int step=0;step<2;step++)
            {
                int i=Space.Relationship==Bond.Shy ? 1-step : step;
                var r=Drawn[i]=motions[i].Advance(Scene,Scene.Area!.Value,Pets[i],default,Scene.Resting,false,dt,Time);
                motions[i].RecordDrawing(r.Foot.X,r.Foot.Y);
            }
        }

        public void WaitForGreeting(double dt=.025)
        {
            double limit=Time+210;
            while (!Space.CornerGreeting && Time<limit) Tick(dt);
            if (!Space.CornerGreeting)
                throw new Exception("no corner greeting "+string.Join(" ",Pets.Select(p=>
                    $"({p.X:F1} side {p.Corner.Side} waiting {p.Corner.Elapsed:F1} seated {p.Corner.Seated})")));
        }
    }

    private static (double Exchange,double Pause) CornerCadence(bool quiet)
    {
        var pair=new CornerPair(Bond.Friend);
        pair.WaitForGreeting();
        double first=pair.Time;
        void Advance()
        {
            if (quiet) pair.Room.IdleMs+=25;
            pair.Tick();
            if (pair.Time-first>35) throw new Exception("the next seated exchange never started");
        }
        while (pair.Space.CornerGreeting) Advance();
        double end=pair.Time;
        while (!pair.Space.CornerGreeting) Advance();
        return (end-first,pair.Time-end);
    }

    private static void CheckCornerMeeting()
    {
        foreach (var bond in Enum.GetValues<Bond>())
        {
            var pair=new CornerPair(bond);
            var space=pair.Space;
            var a=pair.Pets[0];
            var b=pair.Pets[1];
            double dt=bond==Bond.Rival ? .05:.025;
            pair.WaitForGreeting(dt);
            Check(a.Corner.Side==b.Corner.Side && pair.Pets.All(p=>p.Corner.LongWait && p.Corner.Seated) &&
                pair.Time>=CornerRest.Grace+CornerRest.TogetherAfter && space.CornerGreetings==1 &&
                pair.Drawn.Select((r,i)=>r.Sitting && r.Action.Extra==pair.Faces[i].Seat).All(ok=>ok),
                "both reach the same corner and start on neutral seats after long waits "+bond);
            double start=pair.Time;
            var x=pair.Pets.Select(p=>p.X).ToArray();
            var y=pair.Drawn.Select(r=>r.RenderY(0)).ToArray();
            var beatFaces=new List<(int Lane,Greeting Face)>();
            int rolls=space.Rolls;
            bool neutral=true;
            while(space.CornerGreeting && pair.Time-start<12)
            {
                pair.Tick(dt);
                bool visible=false;
                for(int lane=0;lane<2;lane++)
                {
                    var r=pair.Drawn[lane];
                    var f=pair.Faces[lane];
                    if (!r.Sitting || !r.Action.Perched || r.Action.Center!=x[lane] || r.Action.Rise!=0 ||
                        r.RenderY(0)!=y[lane] || r.Action.Extra==null)
                        throw new Exception("a seated reply stood, slid or jumped "+bond);
                    if (r.Action.Extra==f.Seat) continue;
                    if (visible || pair.Pets[lane].Reaction is not { } kind ||
                        f.SeatedSlot(kind)?.Frame!=r.Action.Extra || kind==Greeting.Cheer)
                        throw new Exception($"unexpected expression {bond} after {pair.Time-start:F3}s lane {lane}, " +
                            $"previousVisible={visible}, requested={pair.Pets[lane].Reaction}, art={r.Action.Extra.Art}");
                    if (neutral) beatFaces.Add((lane,kind));
                    visible=true;
                }
                neutral=!visible;
            }
            Check(!space.Reacting && pair.Time-start>7 && pair.Time-start<10 && neutral,
                "long greeting finishes back on two unchanged seats "+bond);
            Check(beatFaces.Count==6 && beatFaces.Select(b=>b.Lane).SequenceEqual(new[]{0,1,0,1,0,1}) &&
                beatFaces.Select(b=>b.Face).Distinct().Count()>=2 &&
                beatFaces[0].Face==(bond switch { Bond.Rival=>Greeting.Glare,Bond.Shy=>Greeting.Flustered,_=>Greeting.Smile }),
                "six alternating expressions reflect the existing relationship "+bond);
            double ended=pair.Time;
            pair.WaitForGreeting(dt);
            Check(pair.Time-ended>=10 && pair.Time-ended<22 && space.CornerGreetings==2 && space.Rolls==rolls,
                "the pair pauses and replies without another ordinary encounter roll "+bond);
            for(int i=0;i<10;i++) pair.Tick(dt);
            Check(pair.Drawn[0].Action.Extra==pair.Faces[0].Seat && pair.Drawn[1].Action.Extra!=pair.Faces[1].Seat,
                "the previous listener starts the next exchange "+bond);
            if (bond==Bond.Friend)
            {
                Check(space.BeginDrag(a,a.X,pair.Time),"a resting speaker remains draggable");
                space.SetMove(false,pair.Time);
            }
            else if (bond==Bond.Rival)
            {
                b.Options=b.Options with { Lifestyle=Intensity.Off };
                space.Evaluate(a,pair.Time);
            }
            else
            {
                pair.Room.IdleMs=UserPace.DozeAfter;
                for(int i=0;i<10;i++) pair.Tick(dt);
                Check(pair.Pets.All(p=>p.Dozing && p.Idle),"both stop replying during a long absence");
            }
            Check(!space.Reacting && !space.CornerGreeting && a.Reaction==null && b.Reaction==null,
                "drag, disabled activity or dozing interrupts both partners "+bond);
        }
        var active=CornerCadence(false);
        var quiet=CornerCadence(true);
        Check(CloseTo(active.Exchange,quiet.Exchange) && quiet.Pause-active.Pause is >1 and <4.1,
            $"activity only changes seated pauses ({active.Pause:F2}s active, {quiet.Pause:F2}s quiet)");
        var rest=new CornerPair(Bond.Rival);
        rest.WaitForGreeting();
        rest.Room.IdleMs=Scene.RestAfter;
        for(int i=0;i<20;i++) rest.Tick();
        Check(!rest.Space.Reacting && rest.Pets.All(p=>p.Idle && !p.Dozing && p.Reaction==null) &&
            rest.Drawn.All(r=>r.Sitting),"normal rest also stops both partners before dozing");
        var cold=new CornerPair(Bond.Friend,false);
        cold.WaitForGreeting();
        for (int i=0;i<80;i++)
        {
            cold.Tick();
            for(int lane=0;lane<2;lane++)
                if (!cold.Drawn[lane].Sitting || cold.Drawn[lane].Action.Extra!=cold.Faces[lane].Seat)
                    throw new Exception("missing expression broke a seat");
        }
        Check(cold.Space.CornerGreeting,"missing expression frames keep the neutral seated pose");
        var pending=cold.Faces[1].Next ?? throw new Exception("missing request for listener's reply");
        cold.Faces[1].Store(pending,Sample.Make(pending,true));
        cold.Tick();
        Check(pending==cold.Faces[1].SeatedSlot(Greeting.Wink) && pending.Frame is {Art:7} &&
            cold.Drawn[1].Action.Extra==pending.Frame && cold.Drawn.All(r=>r.Sitting),
            "a delayed reply loads in the same seat during its turn");
        cold.Room.Geometry.Windows=[cold.Room.Geometry.Edge(43,320,840,1250,180)];
        for(int i=0;i<60 && cold.Space.CornerGreeting;i++) cold.Tick();
        Check(!cold.Space.CornerGreeting,"a new usable ledge ends a corner exchange");
        var late=new CornerPair(Bond.Friend,delaySecondSeat:true);
        while (late.Time<150) late.Tick(.05);
        Check(late.Space.CornerGreetings==0 && late.Pets.All(p=>p.Corner.LongWait && p.Corner.Waiting) &&
            late.Pets[0].Corner.Side==late.Pets[1].Corner.Side && !late.Drawn[1].Sitting,
            "a missing second seat cannot turn a corner exchange into standing gestures");
        var seat=late.Faces[1].Cached(7)[0];
        late.Faces[1].Store(seat,Sample.Make(seat,true));
        for (int i=0;i<12;i++) late.Tick();
        Check(late.Space.CornerGreeting && late.Drawn.All(r=>r.Sitting),
            "an available second seat starts the exchange without a new approach");
        late.Pets[1].Press(late.Time);
        late.Tick();
        Check(!late.Space.Reacting && late.Drawn.All(r=>r.Sitting),
            "a press interrupts both replies without lifting either pet");
        var away=new CornerPair(Bond.Friend);
        away.WaitForGreeting();
        away.Pets[1].X=away.Pets[1].Route.Center;
        away.Space.Evaluate(away.Pets[0],away.Time);
        Check(!away.Space.CornerGreeting && !away.Space.Reacting,"leaving the partner's side releases both");
        away.Space.Detach(away.Pets[1]);
        Check(away.Space.CornerGreetings==0,"a replacement cannot inherit the previous pair's turns");
    }
}
