using System.Windows;

namespace Avatar;

internal static class LedgeRepeatChecks
{
    private static void Check(bool ok,string reason)=>Checks.Check(ok,"ledge repeat "+reason);

    // A front panel narrows the exposed edge of an otherwise wide support.
    // A second panel may safely catch a descent below it.
    private sealed class Desk : IEnvironmentSource,IDropSource,ILedgeProbe
    {
        public readonly DesktopArea Floor=new(new Rect(0,0,1800,900),1);
        public DesktopArea[] Windows=[];
        public uint Idle;
        public bool HasWindowInventory {get;set;}=true;
        public Reading Read()=>new(Floor,Idle);
        public DesktopArea? At(Point p)=>Floor;
        public DesktopArea? Follow(nint id)=>Windows.FirstOrDefault(w=>w.Target==id) is {Target:not 0} w ? w:null;
        public bool Available(nint id)=>Follow(id).HasValue;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>Windows;
        public uint? WindowOwner(nint id)=>Available(id) ? 7u:0u;
    }

    private sealed class Trip
    {
        public readonly Desk Desk=new();
        public readonly MeetingSpace Space=new(new Random(14));
        public readonly Scene Scene;
        public readonly WalkMotion Motion;
        public readonly Walker Pet;
        public readonly RestFrames Rest=new(new Library());
        public readonly Rect Body;
        public readonly DesktopArea Upper;
        public readonly WalkCycle Cycle=new(0,new Random(520));
        public WalkResult Draw;
        public Ground Edge;
        public double Now=201;
        public int Mask;
        public Trip(bool large=false,bool wide=false)
        {
            Scene=new(Desk);
            Body=large ? new(80,105,140,95):new(125,145,50,57);
            Rest.Store(Rest.Seat,Sample.Make(Rest.Seat));
            foreach(var slot in Rest.Expressions) Rest.Store(slot,Sample.Make(slot));
            Pet=new(0,Space,new GreetingFrames(Rest),()=>{},new Random(334)) {
                Trait=Temper.Steady,SizePercent=large ? 125:100,
                Options=new(true,8,Intensity.Auto,Intensity.Auto,Intensity.Auto,Intensity.Off)
            };
            Space.Attach(Pet);
            Motion=new(Body,0,new Random(112));
            Upper=Desk.Floor with {Target=1,Frame=new Rect(500,500,760,350)};
            var path=WalkTrack.Place(Upper,Body,0,out _,true,Pet.SizePercent);
            double radius=Corridor.For(Upper,path,true).Radius;
            double cover=Upper.Frame.Left+2*radius+84;
            var shield=Desk.Floor with {Frame=new Rect(cover,150,1300-cover,405)};
            Desk.Windows=wide ? [Upper]:[shield,Upper];
        }

        public void Step()
        {
            Now+=.025;
            Scene.Update(Now);
            Pet.PassingBehind=Mask!=0;
            Pet.PartialCover=Mask>0 ? Mask:0;
            bool idle=Scene.Resting,waking=Cycle.Resting && !idle;
            var pose=Cycle.Advance(.025,idle,Rest,Pet.Tempo.Scale,Pet.Options.Lifestyle,Scene.Dozing,Pet.LastSitting);
            Draw=Motion.Advance(Scene,Scene.Area!.Value,Pet,pose,idle,waking,.025,Now);
            Motion.RecordDrawing(Draw.Foot.X,Draw.Foot.Y);
        }

        public void Until(Func<bool> done,double limit)
        {
            double end=Now+limit;
            while(!done() && Now<end)Step();
            if (!done())throw new Exception($"ledge timeout at {Now:F2}, {Draw.Foot}");
        }

        public void Board()
        {
            Until(()=>Draw.Foot is {Mode:TravelMode.Walking,Ground.Id:1},60);
            Edge=Draw.Foot.Ground;
        }

        public void PlaceByHand()
        {
            Step();
            var path=WalkTrack.Place(Upper,Body,0,out _,true);
            var site=Ground.Of(Corridor.For(Upper,path,true));
            var slot=new Library().Groups[0][0];
            var sprite=SpriteLayout.Plan(Motion.DisplayArea,Draw,Sample.Make(slot),null);
            var drag=new DirectDrag(Scene);
            var start=new Point(sprite.Center,sprite.ContactY-32*Draw.Path.Scale);
            var finish=new Point(site.Left+30,site.Y-32*Draw.Path.Scale);
            if (!drag.Press(Pet,start,sprite,Draw.Path.Scale,Draw.Action.Pose,1,Now,new int[1]) ||
                !drag.Track(Pet,Motion,finish,Now)) throw new Exception("cannot take sample by hand");
            Step();
            drag.Finish(Pet,Motion,Scene,finish,Now);
            Until(()=>Draw.Foot is {Mode:TravelMode.Walking,Ground.Id:1},1);
            Edge=Draw.Foot.Ground;
        }
    }

    private static void Detector()
    {
        var strip=new Ground(11,157,240,500,1);
        bool Detect(Ground g,double[] xs,double interval=1,int interrupt=-1)
        {
            LedgeRepeat probe=default;
            for(int i=0;i<xs.Length;i++)
                if(probe.Observe(g,xs[i],57,i!=interrupt,i*interval))return true;
            return false;
        }
        double[] repeated=[173,240,157,240,157,168];
        Check(Detect(strip,repeated) && !Detect(strip,repeated[..5]),"both endpoints must recur");
        Check(!Detect(strip,repeated,interrupt:3) && !Detect(strip,repeated,2.5) &&
              !Detect(strip,[173,240,157,219,157,168]),"an interruption, a long stop or a new goal breaks the run");
        Check(!Detect(strip with {Id=0},repeated) && !Detect(strip with {Right=720},repeated),
            "neither a floor nor a broad support triggers the detector");
    }

    private static void Descend(bool large,bool lower)
    {
        var t=new Trip(large);
        t.Board();
        var p=t.Pet;
        var g=t.Edge;
        Check(Math.Abs(g.Right-g.Left-83)<.001,$"usable fragment with body radius {p.Route.Radius}");
        var landing=t.Desk.Floor with {Target=5,Frame=new Rect(350,750,950,100)};
        // The same geometry is either in front or hidden by the support.
        t.Desk.Windows=lower ? [landing,..t.Desk.Windows]:[..t.Desk.Windows,landing];
        t.Mask=large ? -1:2;
        double start=t.Now;
        t.Until(()=>t.Draw.Foot.Mode==TravelMode.Falling,4);
        double departure=t.Now,x=t.Draw.Foot.X;
        Check(departure-start>1.5 && t.Draw.Foot.Y==g.Y && p.SkipsLedge(g) &&
              !p.SkipsLedge(g with {Right=g.Right+200}) && !t.Space.Avoids(g.Id),
            "only the repeated fragment is deferred after a real fall");
        t.Mask=0;
        double prior=g.Y;
        while(t.Draw.Foot.Mode==TravelMode.Falling && t.Now-departure<2)
        {
            t.Step();
            if (Math.Abs(x-t.Draw.Foot.X)>.01 || t.Draw.Foot.Y<prior)
                throw new Exception("fall left the release position");
            prior=t.Draw.Foot.Y;
        }
        Check(t.Draw.Foot.Mode==TravelMode.Land && t.Draw.Foot.Ground.Id==(lower?5:0) &&
            t.Draw.Foot.Y==(lower?750:900),lower ? "lands on an open lower ledge":"lands on the actual floor");
        if(lower)return;
        t.Desk.Windows=t.Desk.Windows[..^1];
        t.Until(()=>t.Draw.Foot.Mode==TravelMode.Walking,1);
        var planner=new ClimbPlanner(t.Body,0,new Random(313));
        FrameRoute? Route()=>planner.Pick(t.Scene,t.Desk.Floor,p,t.Draw.Foot.Ground,100,sideOnly:true);
        Check(Route()==null,"the same climb cannot bypass the jump delay");
        var peer=new Walker(1,t.Space,new GreetingFrames(new RestFrames(new Library())),()=>{});
        t.Space.Attach(peer);
        Check(!peer.SkipsLedge(g),"the other walker may still use the fragment");
        t.Space.Detach(peer);
        while(t.Now-departure<19.9)
        {
            t.Step();
            if (p.Booking==g || p.Rail?.Exit==g || t.Draw.Foot.Ground==g)
                throw new Exception("reboarded immediately");
        }
        t.Until(()=>!p.SkipsLedge(g),1);
        Check(Route()?.Exit==g,"the exact same climb is eligible when the delay expires");
        t.Until(()=>p.Booking==g,45);
        Check(t.Now-departure>=20 && !p.SkipsLedge(g),"automatic jump reservations resume");
    }

    private static void Pause(bool manual)
    {
        var t=new Trip();
        if(manual)t.PlaceByHand();
        else {
            t.Board();
            var p=new Walker(1,t.Space,new GreetingFrames(new RestFrames(new Library())),()=>{});
            t.Space.Attach(p);
            var path=WalkTrack.Place(t.Desk.Floor,t.Body,1,out _);
            var route=Corridor.For(t.Desk.Floor,path,false);
            p.Advance(route,path,default,false,0,t.Now);
            p.Place(route,(t.Edge.Left+t.Edge.Right)/2,false);
        }
        t.Mask=-1;
        t.Until(()=>t.Pet.Ledge.Paused(t.Now),5);
        double x=t.Pet.X;
        for(int n=0;n<76;n++)
        {
            t.Step();
            if(t.Pet.X!=x || t.Draw.Foot.Ground!=t.Edge || t.Draw.Foot.Mode!=TravelMode.Walking)
                throw new Exception("unsafe movement during the brief pause");
        }
        t.Until(()=>t.Pet.X!=x,.5);
        Check(!t.Pet.SkipsLedge(t.Edge) && t.Draw.Foot.Ground==t.Edge,
            manual ? "a hand-placed pet rests, then walks on the same ledge":
                "a neighbour below prevents a drop");
    }

    private static void ManualOverride()
    {
        var t=new Trip();
        t.Board();
        var original=t.Edge;
        t.Mask=2;
        t.Until(()=>t.Draw.Foot.Mode==TravelMode.Falling,4);
        t.Mask=0;
        t.Until(()=>t.Draw.Foot is {Mode:TravelMode.Walking,Ground.Id:0},2);
        t.PlaceByHand();
        Check(t.Edge==original && t.Pet.SkipsLedge(t.Edge) && !t.Space.Avoids(t.Edge.Id),
            "direct placement can override a temporary automatic delay");
    }

    private static void Interruptions()
    {
        var t=new Trip();
        t.Board();
        t.Mask=2;
        t.Pet.BeginMenu();
        for(int i=0;i<240;i++)t.Step();
        Check(t.Pet.Checking && t.Draw.Foot.Ground==t.Edge && !t.Pet.SkipsLedge(t.Edge),
            "reading the menu takes priority");
        t.Pet.EndMenu(false);
        t.Desk.Idle=121000;
        for(int i=0;i<240;i++)t.Step();
        Check(t.Scene.Dozing && t.Pet.Idle && t.Draw.Foot.Ground==t.Edge && !t.Pet.Ledge.Paused(t.Now),
            "sleeping takes priority over reversing");
        t.Desk.Idle=0;
        t.Space.Plan.Choose(DayMode.Work,null,t.Now);
        t.Until(()=>t.Draw.Foot.Ground.Id==0,4);
        Check(!t.Pet.SkipsLedge(t.Edge),"returning home remains an ordinary departure");
        var wide=new Trip(wide:true);
        wide.Board();
        wide.Mask=2;
        for(int i=0;i<16*40;i++)wide.Step();
        Check(wide.Draw.Foot.Ground==wide.Edge && !wide.Pet.Ledge.Paused(wide.Now) && !wide.Pet.SkipsLedge(wide.Edge),
            "unrestricted passage on wide ledges remains unchanged");
    }

    public static void Run()
    {
        Detector();
        Descend(false,false);
        Descend(true,true);
        Pause(true);
        Pause(false);
        ManualOverride();
        Interruptions();
    }
}
