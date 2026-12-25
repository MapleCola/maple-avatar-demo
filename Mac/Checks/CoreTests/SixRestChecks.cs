using System.Windows;

namespace Avatar;

internal static class SixRestChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"rest row "+label);
    private sealed class Desk(int width) : IEnvironmentSource,IDropSource
    {
        public readonly DesktopArea Floor=new(new Rect(-width,0,width,960),1);
        public uint Idle;
        public DesktopArea[] Windows=[];
        public Reading Read()=>new(Floor,Idle);
        public DesktopArea? At(Point cursor)=>Floor;
        public DesktopArea? Follow(nint id)=>Windows.FirstOrDefault(w=>w.Target==id) is {Target:not 0} w ? w:null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>Windows;
        public IEnumerable<DesktopArea> Through(DesktopArea window)=>Windows;
    }

    private sealed class Group
    {
        public readonly MeetingSpace Space=new(new Random(560)){Relationship=Bond.Friend};
        public readonly Scene Scene;
        public readonly Desk Desk;
        public readonly Walker[] Pets;
        private readonly RestFrames[] rest;
        private readonly WalkCycle[] cycle;
        private readonly WalkMotion[] motion;
        public readonly WalkResult[] Drawn;
        private readonly bool reverse;
        public double Now;

        public Group(int count,bool reverse=false,int width=2400)
        {
            this.reverse=reverse;
            Scene=new(Desk=new(width));
            Pets=new Walker[count];
            rest=new RestFrames[count];
            cycle=new WalkCycle[count];
            motion=new WalkMotion[count];
            Drawn=new WalkResult[count];
            for(int i=0;i<count;i++) Add(i);
            Tick();
        }

        public void Add(int i)
        {
            var frames=rest[i]=new RestFrames(new Library());
            frames.Store(frames.Seat,Sample.Make(frames.Seat));
            foreach(var slot in frames.Expressions) frames.Store(slot,Sample.Make(slot));
            var faces=new GreetingFrames(frames);
            foreach(var face in Enum.GetValues<Greeting>())
                if(faces.SeatedSlot(face) is {} slot) faces.Store(slot,Sample.Make(slot));
            var pet=Pets[i]=new(i,Space,faces,()=>{},new Random(750+i)) {
                SizePercent=55+10*i,SpeedPercent=100,
                Options=new(true,8,Intensity.High,Intensity.Auto,Intensity.Normal,Intensity.Auto)
            };
            cycle[i]=new WalkCycle(i,new Random(475+i));
            motion[i]=new WalkMotion(new Rect(111,116,78,84),i,new Random(132+i));
            Space.Attach(pet);
        }

        public void Tick()
        {
            const double dt=.025;
            Now+=dt;
            Scene.Update(Now);
            for(int j=0;j<Pets.Length;j++)
            {
                int i=reverse ? Pets.Length-1-j:j;
                var pet=Pets[i];
                if(Space.At(i)!=pet) continue;
                bool idle=Scene.Resting,returned=cycle[i].Resting && !idle;
                var pose=cycle[i].Advance(dt,idle,rest[i],pet.Tempo.Scale,pet.Options.Lifestyle,Scene.Dozing,pet.LastSitting);
                double before=pet.X;
                bool walking=pet.Corner.Active;
                var result=Drawn[i]=motion[i].Advance(Scene,Scene.Area!.Value,pet,pose,idle,returned,dt,Now);
                motion[i].RecordDrawing(result.Foot.X,result.Foot.Y);
                if(walking && pet.Corner.Active &&
                   (Math.Abs(pet.X-before)>MotionV4.Rate(pet.SpeedPercent)*result.Path.TravelScale*dt+.001 ||
                    result.Sitting && pet.X!=before || !result.Foot.Ground.Supports(pet.X)))
                    throw new Exception($"invalid corner step, lane {i} at {Now:F3}");
            }
        }

        public void For(double seconds)
        {
            for(int i=0;i<Math.Round(seconds*40);i++) Tick();
        }

        public void Until(Func<bool> ready,double seconds)
        {
            for(int i=0;i<seconds*40 && !ready();i++) Tick();
            if(!ready()) throw new Exception($"rest row timeout {Now:F2} "+string.Join(" ",Pets.Select(p=>
                $"({p.Lane} x={p.X:F1} target={p.Corner.Target:F1} side={p.Corner.Side} wait={p.Corner.Elapsed:F1} mate={p.Corner.PartnerLane})")));
        }
    }

    private static bool Clear(IEnumerable<Walker> pets,bool target=false)
    {
        double At(Walker w)=>target ? w.Corner.Target:w.X;
        var order=pets.OrderBy(At).ToArray();
        return order.Zip(order.Skip(1)).All(pair=>
            At(pair.Second)-At(pair.First)>=pair.First.Route.Radius+pair.Second.Route.Radius-.001);
    }

    public static void Run()
    {
        for(int n=3;n<=6;n++) Seats(n);
        CompactCorners();
        Changes();
        Wake(2);
        Wake(6);
        Nap(false);
        Nap(true);
        Doze();
    }

    private static void Seats(int n)
    {
        var g=new Group(n,n%2==0);
        var all=g.Pets;
        g.Until(()=>all.All(w=>w.Corner.Active),35);
        g.Tick();
        Check(Clear(all,true) && all.Any(w=>!w.Corner.Waiting),"distinct reservations while approaching "+n);
        g.Until(()=>all.All(w=>w.Corner.Seated),35);
        Check(Clear(all) && all.All(w=>Math.Abs(w.X-w.Corner.Target)<.001),"mixed sizes reach their seats "+n);
        var x=all.Select(w=>w.X).ToArray();
        g.Until(()=>all.All(w=>w.Corner.LongWait),45);
        g.For(2);
        Check(all.Count(w=>w.Corner.PartnerLane>=0)==n/2*2 &&
              all.Where(w=>w.Corner.PartnerLane>=0).All(w=>g.Space.At(w.Corner.PartnerLane) is {} p &&
                  p.Corner.PartnerLane==w.Lane && p.Corner.Side==w.Corner.Side && p.Route.Aligned(w.Route)),
              "mutual neighbours after thirty seated seconds "+n);
        g.For(15);
        Check(all.Select(w=>w.X).SequenceEqual(x) && all.All(w=>w.Corner.Seated),
              "no seat swapping through greetings "+n);
    }

    private static void Changes()
    {
        var g=new Group(6);
        var all=g.Pets;
        g.Until(()=>all.All(w=>w.Corner.Seated && w.Corner.LongWait),85);
        var fixedPet=all.MinBy(w=>w.X)!;
        double fixedX=fixedPet.X;
        fixedPet.Options=fixedPet.Options with {Walking=Intensity.Off};
        g.For(15);
        Check(fixedPet.X==fixedX && !fixedPet.Corner.Active && Clear(all) &&
              all.Where(w=>w!=fixedPet).All(w=>w.Corner.Waiting && w.Corner.PartnerLane!=fixedPet.Lane),
              "a disabled walker stays in place and releases its partner");
        var old=all.First(w=>w!=fixedPet && w.Corner.PartnerLane>=0);
        g.Space.Detach(old);
        Check(old.Corner.PartnerLane<0 && !old.Corner.Active &&
              all.All(w=>w.Corner.PartnerLane!=old.Lane),"a detached lane leaves no stale partner");
        g.For(.2);
        g.Add(old.Lane);
        g.For(2);
        Check(!all[old.Lane].Corner.Active && all[old.Lane].Corner.PartnerLane<0,
              "a replacement receives a fresh grace period");
        g.Until(()=>all.Where(w=>w.CanWalk).All(w=>w.Corner.Seated),45);
        Check(Clear(all),"a replacement finds a new seat around the fixed walker");
        g.Desk.Windows=[g.Desk.Floor with {Target=88,Frame=new Rect(-2370,825,2340,120)}];
        g.Until(()=>all.All(w=>!w.Corner.Active),3);
        Check(all.All(w=>!w.Corner.Departing && w.Corner.PartnerLane<0),
              "a new usable edge releases every affected seat and partner");
    }

    private static void CompactCorners()
    {
        var g=new Group(6,width:940);
        var all=g.Pets;
        g.Until(()=>all.All(w=>w.Corner.Seated && w.Corner.LongWait),90);
        Check(Clear(all) && all.Count(w=>w.Corner.Side<0)==3 &&
              all.Count(w=>w.Corner.PartnerLane>=0)==4,
              "compact corners use two groups of three when four cannot fit on a side");
        foreach(var line in all.GroupBy(w=>w.Corner.Side))
        {
            var ordered=line.OrderBy(w=>w.X*line.Key).ToArray();
            Check(ordered[0].Corner.PartnerLane==ordered[1].Lane &&
                  ordered[1].Corner.PartnerLane==ordered[0].Lane && ordered[2].Corner.PartnerLane<0,
                  "compact side pairs the innermost neighbours "+line.Key);
        }
        var x=all.Select(w=>w.X).ToArray();
        g.For(15);
        Check(all.Select(w=>w.X).SequenceEqual(x),"compact seats stay stable");
    }

    private static void Doze()
    {
        var g=new Group(6);
        foreach(var w in g.Pets)
            w.Options=w.Options with {Jumping=Intensity.Off,Climbing=Intensity.Off};
        g.Desk.Idle=Scene.RestAfter;
        while(!g.Scene.Resting)
        {
            foreach(var w in g.Pets) w.X=w.Route.Center;
            g.Tick();
        }
        g.For(12);
        var seated=g.Pets.Select(w=>w.X).ToArray();
        Check(Clear(g.Pets),"an idle crossing resolves into six separate positions");
        // Each lane independently draws its delay before sitting.
        g.Until(()=>g.Drawn.All(r=>r.Sitting),12);
        Check(seated.SequenceEqual(g.Pets.Select(w=>w.X)),"staggered sit poses stay at the settled positions");
        g.Desk.Idle=UserPace.DozeAfter;
        g.For(35);
        Check(g.Pets.All(w=>w.Dozing) && g.Drawn.All(r=>r.Sitting) &&
              seated.SequenceEqual(g.Pets.Select(w=>w.X)),"six sleeping pets retain their own seats");
    }

    private static void Wake(int n)
    {
        var g=new Group(n,true);
        var all=g.Pets;
        g.Until(()=>all.All(w=>w.Corner.Seated && w.Corner.LongWait) && g.Space.CornerGreeting,90);
        g.Desk.Idle=UserPace.DozeAfter;
        g.For(2);
        var lines=all.GroupBy(w=>w.Corner.Side).Select(line=>
            line.OrderBy(w=>w.X*line.Key).Select(w=>w.Lane).ToArray()).ToArray();
        var x=all.Select(w=>w.X).ToArray();
        var starts=new double[n];
        double began=g.Now,firstReply=0,lastReply=0,confirmed=0;
        // Confirmation comes late enough for the next seat to leave
        // beyond the fifteen-second observation window.
        g.Desk.Idle=24_000;
        g.For(10);
        Check(all.All(w=>w.Corner.Seated) && all.Select(w=>w.X).SequenceEqual(x),
              "brief activity preserves every seat "+n);
        g.Desk.Idle=0;
        for(int i=0;i<40*25 && starts.Any(t=>t==0);i++)
        {
            g.Tick();
            if(g.Space.CornerGreeting)
            {
                if(firstReply==0) firstReply=g.Now;
                lastReply=g.Now;
            }
            if(confirmed==0 && all.Any(w=>w.Corner.Departing)) confirmed=g.Now;
            foreach(var w in all) if(starts[w.Lane]==0 && !w.Corner.Active) starts[w.Lane]=g.Now;
        }
        Check(confirmed-began is >12 and <15.6 && starts.All(t=>t>0) && starts.Max()-began>15,
              "late confirmation reserves departures past the observation window "+n);
        Check(lines.All(line=>line.Zip(line.Skip(1)).All(pair=>
              Math.Abs(starts[pair.Second]-starts[pair.First]-3)<.051)),
              "inside-first three-second spacing on each side "+n);
        if(n==2)
            Check(firstReply>0 && firstReply<confirmed && confirmed<lastReply && starts.Min()>=lastReply &&
                  lastReply-firstReply>7.9,"a reply in progress completes all six beats before departure");
        g.For(.6);
        Check(all.All(w=>Math.Abs(w.X-x[w.Lane])>1),"every released walker actually steps off "+n);
    }

    private static void Nap(bool reverse)
    {
        var g=new Group(6,reverse);
        var pets=g.Pets;
        var route=new Corridor(new Platform(9,new Rect(-1800,0,1800,900),535),-1650,-150,65,1);
        void Place(double width)
        {
            foreach(var w in pets)
            {
                w.Reset();
                var lane=route with {Right=route.Left+width,Radius=40+w.Lane*7};
                w.Advance(lane,g.Drawn[w.Lane].Path,default,true,.025,0);
                w.Place(lane,lane.Center,false);
            }
        }
        void Wait()
        {
            for(int tick=0;tick<160;tick++)
                for(int j=0;j<pets.Length;j++)
                {
                    var w=pets[reverse ? pets.Length-j-1:j];
                    var path=g.Drawn[w.Lane].Path;
                    double before=w.X;
                    var p=w.Advance(w.Route,path,default,true,.1,60+tick*.1);
                    if(w.X!=w.Route.Clamp(w.X) || Math.Abs(w.X-before)>MotionV4.Rate(w.SpeedPercent)*path.TravelScale*.1+.001 ||
                       w.X!=before && (p.Perched || p.Pose.Index<3)) throw new Exception("invalid nap step");
                }
        }
        Place(1500);Wait();
        Check(Clear(pets),"six initially coincident positions settle without crossing "+reverse);
        var x=pets.Select(w=>w.X).ToArray();
        Wait();
        Check(pets.Select(w=>w.X).SequenceEqual(x),"separated napping positions stay fixed "+reverse);
        Place(440);Wait();
        Check(pets.Select(w=>w.X).Distinct().Count()==6 && pets.All(w=>w.Route.Clamp(w.X)==w.X),
              "a narrow ledge uses only available space "+reverse);
        var tight=pets.Select(w=>w.X).ToArray();
        Wait();
        Check(pets.Select(w=>w.X).SequenceEqual(tight),"narrow ledge positions do not oscillate "+reverse);
    }
}
