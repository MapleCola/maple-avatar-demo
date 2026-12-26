using System.Windows;

namespace Avatar;

// Exercise the same surface samples, foot contacts, route policy and draw
// clocks the desktop uses. Only the initial conditions and window moves
// come from the test. The scenario never sets an invitation or a landing.
internal static class LedgeFriendChecks
{
    private static void Check(bool ok,string text)=>Checks.Check(ok,"new ledge "+text);
    private sealed class Desk:IEnvironmentSource,IDropSource,ILedgeProbe
    {
        public readonly DesktopArea Floor;
        public DesktopArea Front,Rear;
        public bool Covered;
        public bool Closed{ get;set; }
        public bool Focused{ get;set; }
        public bool Moving{ get;set; }
        public bool HasWindowInventory{ get;set; }=true;
        public uint? Owner=7;
        public int Scans,OwnerReads,Contacts;
        public Desk(double dpi)
        {
            Floor=new(new Rect(-1600*dpi,0,1600*dpi,900*dpi),dpi);
            Front=Floor with {Target=11,Frame=Frame(550)};
            Rear=Floor with {Target=12,Frame=new Rect(-980*dpi,784*dpi,610*dpi,110*dpi)};
        }
        public Rect Frame(double x)=>new((x-1600)*Floor.Dpi,240*Floor.Dpi,(1530-x)*Floor.Dpi,660*Floor.Dpi);
        public Reading Read()=>new(Front,0);
        public bool IsMoving(nint id)=>id==Front.Target && Moving;
        public nint ActiveWindow(double now)=>Focused ? Rear.Target:Front.Target;
        public DesktopArea? At(Point p)=>Floor;
        public DesktopArea? Follow(nint id)=>id==Front.Target ? Front:id==Rear.Target && !Closed ? Rear:null;
        public bool Available(nint id)=>Follow(id)!=null;
        public uint? WindowOwner(nint id)
        {
            OwnerReads++;
            return id==12 ? Owner:8;
        }
        public IEnumerable<DesktopArea> Through(DesktopArea target)
        {
            Contacts++;
            return Supports(target.Floor);
        }
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)
        {
            Scans++;
            yield return Front;
            if(Covered)yield return Rear with {Target=0};
            if(!Closed)yield return Rear;
        }
    }

    private sealed class Walk
    {
        public readonly MeetingSpace Space=new(new Random(987));
        public readonly Desk Desktop;
        public readonly Scene Scene;
        public readonly Walker[] Pets;
        public readonly WalkMotion[] Drivers;
        public readonly WalkResult[] Last;
        public readonly int[] Jumps,Landings;
        public double Now=201;
        private readonly int[] order;
        internal readonly List<string> Log=[];
        internal int Leader,Friend;
        internal Walker Host=>Pets[Leader];
        internal Walker Peer=>Pets[Friend];
        public Walk(int n=2,bool reverse=false,double dpi=1,bool swapped=false,string reply="follow",bool prime=true,
            double? startDistance=null,bool exchangeArt=false,int seed=312)
        {
            Desktop=new(dpi);
            Scene=new(Desktop);
            Space.Plan.Automatic=true;
            Space.Plan.SetHome(1,false);
            Leader=swapped ? 1:0;
            Friend=swapped ? 0:1;
            order=Enumerable.Range(0,n).ToArray();
            if(reverse)Array.Reverse(order);
            Pets=new Walker[n];Drivers=new WalkMotion[n];Last=new WalkResult[n];
            Jumps=new int[n];Landings=new int[n];
            for(int i=0;i<n;i++)
            {
                var rest=new RestFrames(new Library());
                int art=n==2 && exchangeArt ? 1-i:i;
                rest.Store(rest.Seat,Sample.Make(rest.Seat,art));
                foreach(var slot in rest.Expressions)rest.Store(slot,Sample.Make(slot,art));
                Pets[i]=new(i,Space,new GreetingFrames(rest),()=>{},new Random(seed+i))
                {
                    Options=WalkOptions.Default,SizePercent=80,Trait=Temper.Steady
                };
                Drivers[i]=new(new Rect(118,118,64,82),i,new Random(226+i));
                Space.Attach(Pets[i]);
            }
            for(int i=0;i<4;i++)Step();
            if(!prime && !startDistance.HasValue)return;
            double x=Desktop.Rear.Frame.Left-(startDistance??90)*dpi;
            if(!prime)
            {
                Host.NewPath();Host.X=x;
                Host.Life.Needs.Prime(.96,.02);
                return;
            }
            Host.PrimeLedge(x,true,.95,.02,Now);
            if(n>1)Peer.PrimeLedge(x-140*dpi,reply!="miss",reply=="miss" ? .1:reply=="watch" ? .65:.9,
                reply=="watch" ? .75:.04,Now);
            for(int i=2;i<n;i++)Pets[i].PrimeLedge((-80-(i-2)*110)*dpi,true,.12,.4,Now);
        }
        internal void Step()
        {
            Now+=.025;
            Scene.Update(Now,true);
            foreach(int i in order)
            {
                var p=Pets[i];
                var previous=Last[i].Foot;
                var beat=p.LedgeBeat;
                var draw=Drivers[i].Advance(Scene,Scene.Area!.Value,p,default,false,false,.025,Now);
                var foot=draw.Foot;
                if(foot.Mode==TravelMode.Jump && previous.Mode!=TravelMode.Jump)Jumps[i]++;
                if(foot.Ground.Id==12 && foot.Mode==TravelMode.Land && previous.Mode!=TravelMode.Land)Landings[i]++;
                if(beat!=p.LedgeBeat || foot.Mode!=previous.Mode)
                    Log.Add($"{Now-201:F2} {i} {p.LedgeBeat} {foot.Mode} W{foot.Ground.Id} {p.X:F0}");
                Drivers[i].RecordDrawing(foot.X,foot.Y);
                Last[i]=draw;
            }
        }
        public string Trace=>string.Join(" | ",Log);
        public bool Seen(int lane,LedgeBeat beat)=>(Pets[lane].LedgeHistory&(1u<<(int)beat))!=0;
        internal void Until(Func<bool> done,double seconds=14)
        {
            double end=Now+seconds;
            while(!done() && Now<end)Step();
            if(!done())throw new Exception($"timeout {Trace}");
        }
        internal void Open(double limit=1320)
        {
            for(int i=0;i<10;i++)Step();
            Desktop.Moving=true;
            for(int i=1;i<=24;i++)
            {
                Desktop.Front=Desktop.Front with {Frame=Desktop.Frame(550+(limit-550)*i/24)};
                Step();
                if(Host.LedgeEngaged)throw new Exception("reacted while resizing");
            }
            Desktop.Moving=false;
        }
    }

    private static void Follow(int n,bool reverse,bool swapped,double dpi)
    {
        var m=new Walk(n,reverse,dpi,swapped);
        m.Open();
        m.Until(()=>m.Host.LedgeBeat==LedgeBeat.Invite);
        double old=m.Host.X;
        m.Until(()=>m.Host.LedgeBeat==LedgeBeat.Yield);
        Check(m.Peer.LedgeBeat==LedgeBeat.Follow && Math.Abs(m.Host.X-old)<5*dpi &&
            m.Host.LedgePeer==m.Friend && m.Peer.LedgePeer==m.Leader,"agreement precedes the step aside");
        m.Until(()=>m.Host.LedgeBeat==LedgeBeat.Together);
        Check(m.Landings[m.Leader]==1 && m.Landings[m.Friend]==1 &&
            m.Last[m.Leader].Foot.Ground.Id==12 && m.Last[m.Friend].Foot.Ground.Id==12 &&
            Math.Abs(m.Host.X-m.Peer.X)>m.Host.Route.Radius+m.Peer.Route.Radius &&
            Math.Abs(m.Peer.X-old)<.01 && m.Pets.Skip(2).All(p=>p.LedgeHistory==0),
            $"two actual landings, no third invite n={n} reverse={reverse} swapped={swapped} scale={dpi}");
        m.Step();
        Check(m.Last[m.Leader].Action.Pose.Right==(m.Host.X<m.Peer.X) &&
            m.Last[m.Friend].Action.Pose.Right==(m.Peer.X<m.Host.X),
            "both turn toward each other after the guest lands");
        m.Until(()=>!m.Host.LedgeEngaged);
        Check(!m.Peer.LedgeEngaged && !m.Seen(m.Leader,LedgeBeat.Cancel) &&
            m.Host.Booking==null && m.Peer.Booking==null && m.Desktop.Scans<180,"both friends released and scans bounded");
    }

    // The visitor books the window while both feet are still on the floor.
    // A third, freely walking pet must keep its stride across the launch point.
    private static void WalkPastLaunch(int n,bool reverse)
    {
        var w=new Walk(n,reverse);
        var passer=w.Pets[2];
        passer.PrimeLedge(-1300,true,.12,.4,w.Now);
        w.Open();
        w.Until(()=>w.Last[w.Friend].Foot.Mode==TravelMode.Prepare);
        double launch=w.Peer.X;
        bool clear=passer.X<launch && w.Peer.Booking?.Id==12;
        for(int tick=0;tick<20 && w.Last[w.Friend].Foot.Mode==TravelMode.Prepare;tick++)
        {
            double before=passer.X;
            w.Step();
            clear&=passer.X>before && passer.Approach==null && passer.Route.Platform.Window==0;
        }
        w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Together);
        Check(clear && passer.X>launch && w.Landings[w.Friend]==1,
            $"a booked window leaves the launch floor open n={n} reverse={reverse}");
    }

    private static void OtherAnswers()
    {
        var alone=new Walk(1);
        alone.Open();
        alone.Until(()=>alone.Seen(0,LedgeBeat.Solo));
        Check(alone.Landings[0]==1 && !alone.Seen(0,LedgeBeat.Invite),"single walker explores without calling anyone");
        var watch=new Walk(reply:"watch");
        watch.Open();
        watch.Until(()=>watch.Last[1].Sitting && watch.Peer.LedgeBeat==LedgeBeat.Watch);
        int seated=0,stood=0;
        double finish=watch.Now+10;
        while(watch.Peer.LedgeBeat==LedgeBeat.Watch && watch.Now<finish)
        {
            if(!watch.Last[1].Sitting || watch.Last[1].Action.Extra?.Art!=7)stood++;
            else seated++;
            watch.Step();
        }
        Check(!watch.Peer.LedgeEngaged && watch.Seen(0,LedgeBeat.Together) && seated>100 && stood==0,$"watcher stays seated through return and second landing ({stood} standing frames)");

        Check(watch.Seen(1,LedgeBeat.Watch) && watch.Seen(0,LedgeBeat.Show) &&
            watch.Jumps[0]==2 && watch.Landings[0]==2 && watch.Jumps[1]==0 &&
            watch.Peer.Route.Platform.Window==0 && !watch.Seen(0,LedgeBeat.Yield),"observer remains below through a real second leap");
        var missed=new Walk(reply:"miss");
        missed.Open();
        missed.Until(()=>missed.Seen(0,LedgeBeat.Miss));
        Check(!missed.Seen(0,LedgeBeat.Yield) && missed.Peer.LedgeHistory==0,"unseen invitation doesn't move either friend");
        foreach(bool facing in new[]{true,false})
        {
            var gaze=new Walk();
            gaze.Open();
            gaze.Until(()=>gaze.Host.LedgeBeat==LedgeBeat.Invite);
            gaze.Peer.PrimeLedge(gaze.Peer.X,facing,.9,.04,gaze.Now);
            gaze.Until(()=>gaze.Host.LedgeBeat!=LedgeBeat.Invite);
            Check(facing ? gaze.Peer.LedgeBeat==LedgeBeat.Follow :
                gaze.Host.LedgeBeat==LedgeBeat.Miss && gaze.Peer.LedgeHistory==0,
                $"same interest and fatigue, looking toward caller={facing}");
        }
        var narrow=new Walk();
        narrow.Open(840);
        narrow.Until(()=>narrow.Seen(0,LedgeBeat.Together));
        Check(!narrow.Seen(0,LedgeBeat.Yield) && narrow.Seen(1,LedgeBeat.Watch) &&
              narrow.Landings[0]==2 && narrow.Landings[1]==0,"only room for one, friend stays and watches");
        var hidden=new Walk();
        hidden.Open(615);
        for(int i=0;i<95;i++)hidden.Step();
        Check(hidden.Pets.All(p=>p.LedgeHistory==0) && hidden.Landings.Sum()==0,"still covered or too small");
    }

    private static void Interruptions()
    {
        foreach(var interrupt in new[]{"covered","closed","active","owner","leave","press","drag","visitor","mode","size","disabled"})
        {
            var w=new Walk(6);
            w.Open();
            w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Yield);
            switch(interrupt)
            {
                case "covered":w.Desktop.Front=w.Desktop.Front with {Frame=w.Desktop.Frame(550)};break;
                case "closed":w.Desktop.Closed=true;break;
                case "active":w.Desktop.Focused=true;break;
                case "owner":w.Desktop.Owner++;break;
                case "leave":w.Peer.PassingBehind=true;break;
                case "press":w.Host.Press(w.Now);break;
                case "drag":
                    var x=w.Peer.X;
                    if(!w.Space.BeginDrag(w.Peer,x,w.Now))throw new Exception("could not start guest grip");
                    w.Space.Drop(w.Peer,-1420,w.Now);
                    Check(Math.Abs(w.Peer.X+1420)<.1 && !w.Host.LedgeEngaged && !w.Peer.LedgeEngaged,
                        "the hand decides where the visitor went, no obsolete invitation");
                    break;
                case "visitor":
                    w.Space.Detach(w.Peer);
                    var replacement=new Walker(1,w.Space,new GreetingFrames(new RestFrames(new Library())),()=>{});
                    w.Pets[1]=replacement;
                    w.Space.Attach(replacement);
                    break;
                case "mode":w.Space.Plan.Choose(DayMode.Work,null,w.Now);break;
                case "size":w.Peer.SizePercent=120;break;
                case "disabled":w.Peer.Options=w.Peer.Options with {Jumping=Intensity.Off};break;
            }
            for(int i=0;i<14;i++)w.Step();
            Check(w.Seen(0,LedgeBeat.Cancel) && !w.Seen(0,LedgeBeat.Together) &&
                !w.Host.LedgeEngaged && !w.Peer.LedgeEngaged && !w.Seen(1,LedgeBeat.Jump) &&
                w.Pets.Skip(2).All(a=>a.LedgeHistory==0) &&
                (interrupt!="visitor" || w.Peer.LedgeHistory==0) &&
                (interrupt!="drag" || w.Peer.X< -1330), "after agreement cancel both sides on "+interrupt);
        }
        var flying=new Walk();
        flying.Open();
        flying.Until(()=>flying.Last[0].Foot.Mode==TravelMode.Jump);
        flying.Desktop.Closed=true;
        flying.Until(()=>!flying.Host.LedgeEngaged && flying.Last[0].Foot is {Mode:TravelMode.Walking, Ground.Id:0});
        Check(flying.Landings[0]==0 && flying.Seen(0,LedgeBeat.Cancel) && flying.Host.Booking==null,
            "a missing landing mid-flight returns to the floor");
        var noJump=new Walk(1);
        noJump.Host.Options=noJump.Host.Options with {Jumping=Intensity.Off};
        noJump.Open();
        for(int i=0;i<99;i++)noJump.Step();
        Check(noJump.Jumps[0]==0 && noJump.Host.LedgeHistory==0,"a disabled jump is never opted into a discovery");
    }

    private static void Revoked()
    {
        static void Stop(Walker p)=>p.Options=p.Options with {Jumping=Intensity.Off,Climbing=Intensity.Off};
        foreach(uint? owner in new uint?[]{null,0})
        {
            var unknown=new Walk();
            unknown.Desktop.Owner=owner;
            unknown.Open();
            for(int i=0;i<90;i++)unknown.Step();
            Check(unknown.Pets.All(p=>p.LedgeHistory==0),
                "a missing or closed owner cannot start a visit, owner="+(owner?.ToString()??"unknown"));
        }
        foreach(var beat in new[]{LedgeBeat.Notice,LedgeBeat.Invite,LedgeBeat.Yield,LedgeBeat.Together})
        {
            var w=new Walk();
            w.Open();
            w.Until(()=>w.Host.LedgeBeat==beat);
            Stop(w.Host);
            Stop(w.Peer);
            w.Step();
            Check(w.Seen(0,LedgeBeat.Cancel) && !w.Host.LedgeEngaged && !w.Peer.LedgeEngaged,
                "turning off both ways up releases the visit at "+beat);
        }
        foreach(bool reverse in new[]{false,true})
        foreach(int lane in new[]{0,1})
        foreach(var mode in new[]{TravelMode.Prepare,TravelMode.Jump})
        foreach(string change in new[]{"off","walk","life","owner","inventory"})
        {
            var w=new Walk(reverse:reverse);
            w.Open();
            w.Until(()=>w.Last[lane].Foot.Mode==mode);
            var p=w.Pets[lane];
            int before=w.Jumps[lane];
            switch(change)
            {
                case "off":Stop(p);break;
                case "walk":p.Options=p.Options with {Walking=Intensity.Off};break;
                case "life":p.Options=p.Options with {Lifestyle=Intensity.Off};break;
                case "owner":w.Desktop.Owner++;break;
                case "inventory":w.Desktop.HasWindowInventory=false;break;
            }
            w.Until(()=>!w.Host.LedgeEngaged && !w.Peer.LedgeEngaged, .25);
            w.Until(()=>w.Last[lane].Foot.Mode==TravelMode.Walking,2);
            Check(w.Seen(0,LedgeBeat.Cancel) && !w.Seen(0,LedgeBeat.Together) && p.Booking==null &&
                w.Jumps[lane]==before && w.Landings[lane]==0 && w.Last[lane].Foot.Ground.Id==0 &&
                (change is not ("owner" or "inventory") || w.Last.All(draw=>draw.Foot.Ground.Id!=12)),
                $"no stale landing after {change} in {mode}, lane={lane}, reverse={reverse}");
        }
        var observer=new Walk();
        Stop(observer.Peer);
        observer.Open();
        observer.Until(()=>observer.Seen(0,LedgeBeat.Together));
        Check(observer.Seen(1,LedgeBeat.Watch) && observer.Landings[0]==2 && observer.Jumps[1]==0,
            "a friend with both ways up disabled can still sit and watch");
    }

    private static void Sit(Walker p)
    {
        var rest=new RestFrames(new Library());
        rest.Store(rest.Seat,Sample.Make(rest.Seat,p.Lane));
        if(!p.Life.TryRestAtRefuge(p,new GreetingFrames(rest),true))throw new Exception("missing seat");
    }

    private static void BusyAudience(bool reverse,bool finishes)
    {
        var w=new Walk(reverse:reverse);
        w.Open();
        w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Invite);
        Sit(w.Peer);
        for(int i=0;i<49;i++)w.Step();
        Check(w.Peer.Life.Busy && !w.Peer.LedgeEngaged && w.Host.LedgeBeat==LedgeBeat.Invite,
            "a friend in the middle of a rest keeps sitting through the invitation");
        if(finishes)
        {
            w.Peer.Life.End();
            w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Together);
            Check(w.Seen(1,LedgeBeat.Follow) && w.Landings.All(n=>n==1),
                "a friend finishing within two seconds can still decide to join");
        }
        else
        {
            w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Miss,1);
            Check(w.Peer.Life.Busy && w.Peer.LedgeHistory==0,
                "the invitation expires without taking over a long rest");
            w.Peer.Life.End();
            w.Until(()=>!w.Host.LedgeEngaged);
            Check(w.Peer.LedgeHistory==0,"a late release does not reopen that invitation");
        }
    }

    private static void WatchOnly(string reason,bool reverse)
    {
        var w=new Walk(3,reverse,reply:"watch");
        if(reason=="tired")w.Host.PrimeLedge(w.Host.X,true,.90,.69,w.Now);
        w.Open();
        w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Invite);
        double x=w.Host.X;
        if(reason=="near")w.Peer.PrimeLedge(x-w.Host.Route.Radius,true,.65,.75,w.Now);
        if(reason=="aligned")w.Peer.PrimeLedge(x,true,.65,.75,w.Now);
        if(reason=="subpixel")w.Peer.PrimeLedge(x+.04,true,.65,.75,w.Now);
        if(reason=="bystander")w.Pets[2].PrimeLedge(x,true,.12,.4,w.Now);
        w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Look);
        w.Step();
        Check(w.Last[1].Sitting && w.Peer.LedgeBeat==LedgeBeat.Watch &&
            w.Last[0].Action.Pose.Right!=w.Last[1].Action.Pose.Right &&
            (w.Host.X==w.Peer.X || w.Last[0].Action.Pose.Right==(w.Host.X<w.Peer.X)),
            "host and seated friend face each other from separate levels "+reason);
        double start=w.Host.Visit!.Since;
        bool supported=true;
        while(w.Host.LedgeEngaged && w.Now-start<2)
        {
            supported&=w.Last[0].Foot.Ground.Id==12 && w.Last[1].Foot.Ground.Id==0 &&
                w.Host.X==x && w.Last[1].Sitting && w.Last[1].Action.Extra?.Art==7;
            w.Step();
        }
        Check(supported && w.Now-start>=1.15 && !w.Peer.LedgeEngaged && !w.Host.LedgeEngaged &&
            !w.Seen(0,LedgeBeat.Cancel) && !w.Seen(1,LedgeBeat.Cancel) &&
            !w.Seen(0,LedgeBeat.Together) && !w.Seen(1,LedgeBeat.Follow) &&
            w.Jumps[0]==1 && w.Jumps[1]==0 && w.Landings[0]==1 && w.Landings[1]==0 &&
            w.Host.Booking==null && w.Peer.Booking==null,
            "watching is complete without a drop or a second landing "+reason);
    }

    private static void YieldToArrival(bool reverse)
    {
        var w=new Walk(3,reverse);
        w.Open();
        w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Yield);
        var part=Ground.Of(w.Host.Route);
        var third=w.Pets[2];
        Check(w.Space.ReservesLedge(part) && !w.Space.ReservesLedge(part with {Id=13}) &&
            !w.Space.ReservesLedge(part with {Left=part.Right+1,Right=part.Right+200}),
            "only the overlapping ledge is deferred for another automatic trip");
        // An independent booking is still binding even if it arrives after
        // agreement. A courtesy pause never grants priority at take-off.
        third.PrimeLedge(third.X,true,.12,.4,w.Now);
        third.Booking=part;
        w.Until(()=>!w.Host.LedgeEngaged,3);
        Check(w.Seen(0,LedgeBeat.Cancel) && w.Seen(1,LedgeBeat.Cancel) &&
            !w.Seen(0,LedgeBeat.Together) && w.Jumps[1]==0 && w.Landings[1]==0 &&
            !w.Space.ReservesLedge(part) && third.Booking==part,
            "a conflicting real booking wins and is not erased");
    }

    private static void InterruptView(string reason)
    {
        var w=new Walk(reply:"watch");
        w.Host.PrimeLedge(w.Host.X,true,.90,.69,w.Now);
        w.Open();
        w.Until(()=>w.Host.LedgeBeat==LedgeBeat.Look);
        for(int i=0;i<44;i++)w.Step();
        switch(reason)
        {
            case "viewer input":w.Peer.Press(w.Now);break;
            case "owner":w.Desktop.Owner++;break;
            case "covered":w.Desktop.Covered=true;break;
            case "focus":w.Desktop.Focused=true;break;
        }
        w.Until(()=>!w.Host.LedgeEngaged,.3);
        Check(!w.Peer.LedgeEngaged && w.Seen(0,LedgeBeat.Cancel) && w.Seen(1,LedgeBeat.Cancel) &&
            w.Jumps[0]==1 && w.Jumps[1]==0 && !w.Seen(0,LedgeBeat.Together),
            "even the last instant of a look can be interrupted by "+reason);
    }

    private static void Attention(int n)
    {
        Walk Waiting()
        {
            var w=new Walk(n,reverse:n==6,reply:"miss");
            w.Open();
            Sit(w.Host);
            w.Until(()=>w.Host.LedgeCue.Id!=0,.8);
            return w;
        }

        var w=Waiting();
        long id=w.Host.LedgeCue.Id;
        double noticed=w.Host.LedgeCue.NoticedAt;
        int scans=w.Desktop.Scans,reads=w.Desktop.OwnerReads,contacts=w.Desktop.Contacts;
        for(int i=0;i<30;i++)w.Step();
        Check(w.Host.Life.Busy && w.Host.LedgeHistory==0 && w.Host.LedgeCue.Pending(id,w.Now) &&
            w.Host.LedgeCue.NoticedAt==noticed && w.Peer.LedgeCue.Id==id &&
            !w.Peer.LedgeCue.Pending(id,w.Now) && w.Desktop.Scans==scans && w.Desktop.OwnerReads==reads,
            $"sit undisturbed, uninterested peer sees too, no repeated survey n={n}");
        w.Host.Life.End();
        w.Step();
        Check(w.Host.LedgeBeat==LedgeBeat.Notice && w.Host.RememberedLedge==default && !w.Host.LedgeCue.Pending(id,w.Now) &&
            w.Host.LedgeCue.NoticedAt==noticed && w.Desktop.Scans-scans==1+w.Desktop.Contacts-contacts,
            $"one fresh decision on release n={n}");
        w.Until(()=>w.Seen(0,LedgeBeat.Invite),5);
        Check(w.Landings[0]==1,"deferred choice reaches the same window");

        var group=new Walk(n,reverse:n==6);
        group.Open();
        foreach(var pet in group.Pets)
        {
            pet.PrimeLedge(-1060-25*pet.Lane,true,.95,.02,group.Now);
            Sit(pet);
        }
        scans=group.Desktop.Scans;
        reads=group.Desktop.OwnerReads;
        group.Until(()=>group.Host.LedgeCue.Id!=0,.8);
        Check(group.Pets.All(a=>a.LedgeCue.Pending(group.Host.LedgeCue.Id,group.Now) && a.Life.Busy) &&
            group.Desktop.Scans==scans+1 && group.Desktop.OwnerReads==reads+1,
            $"all {n} notice one reveal with a shared survey and owner check");
        foreach(var pet in group.Pets)pet.Life.End();
        contacts=group.Desktop.Contacts;
        group.Step();
        Check(group.Pets.Count(a=>a.LedgeEngaged)==1 &&
            group.Pets.All(a=>a.RememberedLedge==default && !a.LedgeCue.Pending(a.LedgeCue.Id,group.Now)) &&
            group.Desktop.Scans-scans==2+group.Desktop.Contacts-contacts &&
            group.Desktop.OwnerReads==reads+2,
            $"all {n} released together use one fresh survey and choose one visitor");

        var first=new Walk(n);
        first.Open();
        Sit(first.Peer);
        first.Until(()=>first.Host.LedgeEngaged,.8);
        Check(first.Peer.LedgeCue.Id==first.Host.LedgeCue.Id && first.Peer.LedgeCue.Id!=0 &&
            !first.Peer.LedgeCue.Pending(first.Peer.LedgeCue.Id,first.Now) && first.Peer.Life.Busy,
            "first choice clears other reservations");

        foreach(string change in new[]{"closed","owner","inventory","active","covered","moved","far","protected","disabled","late","tired"})
        {
            var lost=Waiting();
            switch(change)
            {
                case "closed":lost.Desktop.Closed=true;break;
                case "owner":lost.Desktop.Owner++;break;
                case "inventory":lost.Desktop.HasWindowInventory=false;break;
                case "active":lost.Desktop.Focused=true;break;
                case "covered":lost.Desktop.Covered=true;break;
                case "moved":lost.Desktop.Rear=lost.Desktop.Rear with {Frame=new Rect(-960,784,610,110)};break;
                case "far":lost.Host.X=-1480;break;
                case "protected":lost.Space.PulledDown(12,lost.Now,lost.Scene,lost.Desktop.Owner);break;
                case "disabled":lost.Host.Options=lost.Host.Options with {Jumping=Intensity.Off};break;
                case "late":
                    for(int i=0;i<74;i++)lost.Step();
                    Check(lost.Host.Life.Busy && lost.Host.RememberedLedge==default,
                        "still occupied when the window details expire");
                    break;
                case "tired":lost.Host.Life.Needs.Prime(.99,.98);break;
            }
            lost.Host.Life.End();
            for(int i=0;i<10;i++)lost.Step();
            Check(lost.Host.LedgeHistory==0 && lost.Host.RememberedLedge==default && !lost.Host.LedgeCue.Pending(lost.Host.LedgeCue.Id,lost.Now),
                $"no stale choice after {change} n={n}");
        }
    }

    private static void Ordinary()
    {
        // No staged pause. Apply ordinary steps throughout the resize and
        // decline to act twice on the same change, even after the cooldown.
        var distant=new Walk(1,prime:false,startDistance:140);
        distant.Open();
        for(int i=0;i<90;i++)distant.Step();
        Check(distant.Host.LedgeHistory==0,"a walker already far away continues its stroll");
        var w=new Walk(1,prime:false,startDistance:40);
        w.Open();
        w.Until(()=>w.Seen(0,LedgeBeat.Solo),6);
        Check(w.Jumps[0]==1 && w.Landings[0]==1,"unpaused walk surveys an actual change to the front window");
        // Keep both initial positions, headings and needs from the seeded
        // walkers. Resize after four seconds of autonomous movement.
        var pair=new Walk(2,prime:false,seed:325);
        for(int i=0;i<160;i++)pair.Step();
        pair.Open();
        pair.Until(()=>pair.Pets.All(p=>p.LedgeBeat==LedgeBeat.Together),8);
        Check(pair.Pets.Any(p=>pair.Seen(p.Lane,LedgeBeat.Invite)) &&
              pair.Pets.Any(p=>pair.Seen(p.Lane,LedgeBeat.Follow)) && pair.Landings.All(n=>n==1),
            "two walkers without a staged pause agree and land once each");
        w.Until(()=>!w.Host.LedgeEngaged,2);
        for(int i=0;i<480;i++)
        {
            w.Step();
            if(w.Host.LedgeEngaged)throw new Exception("invited twice on a stationary desktop");
        }
        Check(true,"no duplicate invitation after the same window stops moving");
        var held=new Walk();
        held.Open();
        held.Desktop.Moving=true;
        for(int i=0;i<100;i++)held.Step();
        Check(held.Pets.All(p=>p.LedgeHistory==0),"a continuous drag is not a new invitation");
        var slight=new Walk();
        slight.Open(555);
        for(int i=0;i<99;i++)slight.Step();
        Check(slight.Pets.All(p=>p.LedgeHistory==0),"a five-point jiggle does not qualify");
    }


    // A costume is allowed to change the room needed on a ledge. With the
    // same footprint, swapping the images must not change either decision.
    private static void SameChoices(string reply)
    {
        string Run(bool exchange)
        {
            var pair=new Walk(reply:reply,exchangeArt:exchange);
            pair.Open();
            var end=reply=="miss" ? LedgeBeat.Miss:LedgeBeat.Together;
            pair.Until(()=>pair.Seen(0,end));
            pair.Until(()=>!pair.Host.LedgeEngaged && !pair.Peer.LedgeEngaged);
            return pair.Trace;
        }
        Check(Run(false)==Run(true),"only exchange art, keep the same walk and "+reply+" decision");
    }

    public static void Run()
    {
        foreach(int n in new[]{2,6})foreach(bool reverse in new[]{false,true})
            foreach(bool swapped in new[]{false,true})foreach(double dpi in new[]{1.0,1.5})
                Follow(n,reverse,swapped,dpi);
        foreach(var reply in new[]{"follow","watch","miss"})SameChoices(reply);
        foreach(int n in new[]{3,6})foreach(bool reverse in new[]{false,true})WalkPastLaunch(n,reverse);
        foreach(bool reverse in new[]{false,true})
        {
            foreach(bool finishes in new[]{false,true})BusyAudience(reverse,finishes);
            foreach(var reason in new[]{"near","aligned","subpixel","bystander","tired"})WatchOnly(reason,reverse);
            YieldToArrival(reverse);
        }
        foreach(var reason in new[]{"viewer input","owner","covered","focus"})InterruptView(reason);
        OtherAnswers();
        Interruptions();
        Revoked();
        Ordinary();
        foreach(int n in new[]{2,6})Attention(n);
    }
}
