using System.Windows;

namespace Avatar;

internal static class GroupRestChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"group rest "+label);
    internal sealed class Room : IEnvironmentSource,IDropSource,IHomeSeatProbe
    {
        private const double Step=.025;
        internal readonly DesktopArea Floor;
        internal readonly MeetingSpace Space=new(new Random(153));
        internal ActivityPlan Plan=>Space.Plan;
        internal readonly Scene Scene;
        internal readonly Walker[] Pets;
        internal readonly WalkResult[] Results;
        internal readonly RestFrames[] Frames;
        internal readonly Library[] Books;
        private readonly WalkMotion[] drivers;
        private readonly WalkCycle[] cycles;
        private readonly Frame[] ordinary;
        internal uint Idle;
        internal double Now;
        internal double[] Positions=>Pets.Select(w=>w.X).ToArray();
        internal SpriteLayout Drawing(int i,bool reserve=true)=>
            SpriteLayout.Plan(Floor,Results[i],ordinary[i],Results[i].Action.Extra,reserve);
        internal SpriteLayout WithThought(int i,double seconds,bool displayed=true)
        {
            var pet=Pets[i];
            var draw=SpriteLayout.Plan(Floor,Results[i],ordinary[i],Results[i].Action.Extra,false,pet,Now+seconds);
            if(displayed && draw.Image.DreamArt>=0)pet.Thought.ConfirmDream(pet,draw.Image,Now+seconds);
            return draw;
        }
        internal Rect Ink(int i)=>Drawing(i).Ink;
        internal DesktopArea Video(double x,double width,double bottom=960)=>
            Floor with {Target=37,Frame=new Rect(Floor.Work.Left+x,0,width,bottom)};
        internal Rect Obstacle=Rect.Empty;
        internal ScreenBlock Block;
        internal bool Inventory=true;
        internal int Probes;
        public bool HasWindowInventory {get;set;}
        public bool HomeSeatClear(Rect seat,double now)
        {
            Probes++;
            return Inventory && Rect.Intersect(seat,Obstacle) is not {Width:>0,Height:>0};
        }
        public Reading Read()=>new(Floor,Idle,Block);
        public DesktopArea? At(Point point)=>Floor;
        public DesktopArea? Follow(nint id)=>Plan.Target is {} area && area.Target==id ? area:null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
        public IEnumerable<DesktopArea> Through(DesktopArea window)=>[];

        internal Room(int count,int width=2400,double dpi=1,bool cold=false,int monitorHeight=0,int seed=74)
        {
            if(monitorHeight==0)Floor=new(new Rect(-width,-60,width,1020),dpi);
            else
            {
                var monitor=new Rect(-width,-monitorHeight,width,monitorHeight);
                Floor=new(new Rect(-width,-monitorHeight,width,monitorHeight-48*dpi),dpi,Monitor:monitor);
            }
            Scene=new(this);
            Pets=new Walker[count];
            Frames=new RestFrames[count];
            Books=new Library[count];
            drivers=new WalkMotion[count];
            cycles=new WalkCycle[count];
            Results=new WalkResult[count];
            ordinary=new Frame[count];
            for(int i=0;i<count;i++)
            {
                var book=Books[i]=new Library();
                ordinary[i]=Sample.Make(book.Groups[0][0],i);
                var frames=Frames[i]=new RestFrames(book);
                if(!cold)
                {
                    frames.Store(frames.Seat,Sample.Make(frames.Seat,i));
                    foreach(var face in frames.Expressions)frames.Store(face,Sample.Make(face,i));
                }
                var w=Pets[i]=new(i,Space,new GreetingFrames(frames),()=>{},new Random(seed+i))
                {
                    SizePercent=55+i*10,
                    Options=new(true,8,Intensity.High,Intensity.Auto,Intensity.Normal,Intensity.Auto)
                };
                Space.Attach(w);
                drivers[i]=new(new Rect(111,116,78,84),i,new Random(234+i));
                cycles[i]=new(i,new Random(825+i));
            }
            Tick();
        }

        internal void Shelter(int size=80,int percent=145)
        {
            Plan.SetAppearance(percent,false);
            foreach(var p in Pets)p.SizePercent=size;
        }

        internal double OutsideScale(Walker pet)=>
            WalkTrack.Place(Floor,new Rect(111,116,78,84),pet.Lane,out _,Pets.Length==1,pet.SizePercent).Scale;

        internal void SetBody(int i,Frame body,Frame seat)
        {
            ordinary[i]=body;
            drivers[i]=new(Frame.Union([body]),i,new Random(234+i));
            Frames[i].Store(Frames[i].Seat,seat);
        }

        internal void Tick()
        {
            Now+=Step;
            Scene.Update(Now);
            for(int j=0;j<Pets.Length;j++)
            {
                int i=Pets.Length%2==0 ? Pets.Length-1-j:j;
                var w=Pets[i];
                if(Space.At(i)!=w)continue;
                bool idle=Scene.Resting,returned=cycles[i].Resting && !idle;
                var pose=cycles[i].Advance(Step,idle,Frames[i],w.Tempo.Scale,w.Options.Lifestyle,Scene.Dozing,w.LastSitting);
                double was=w.X;
                var r=Results[i]=drivers[i].Advance(Scene,Floor,w,pose,idle,returned,Step,Now);
                drivers[i].RecordDrawing(r.Foot.X,r.Foot.Y);
                if(Plan.StayOnFloor && !Space.Moving && !r.Foot.Flying && !w.InHome &&
                   (Math.Abs(was-w.X)>MotionV4.Rate(w.SpeedPercent)*r.Path.TravelScale*Step+.001 ||
                    was!=w.X && (r.Sitting || r.Action.Pose.Index<3)))
                    throw new Exception($"invalid group step {Now:F3} lane {i} {was:F1}->{w.X:F1}");
                w.PassingBehind=Plan.Target is {} target && target.Frame.IntersectsWith(Ink(i));
            }
        }

        internal void For(double seconds)
        {
            for(int t=0;t<Math.Round(seconds/Step);t++)Tick();
        }

        internal void Drag(int i,Point cursor,bool tap=false,bool cancel=false)
        {
            var p=Pets[i];
            var drawing=Drawing(i);
            var path=Results[i].Path;
            var pose=Results[i].Action.Pose;
            var drag=new DirectDrag(Scene);
            var pixel=new int[1];
            for(double y=drawing.Ink.Top+1;y<drawing.Ink.Bottom;y+=2)
            for(double x=drawing.Ink.Left+1;x<drawing.Ink.Right;x+=2)
            {
                var point=new Point(x,y);
                if(!drag.Press(p,point,drawing,path.Scale,pose,Floor.Dpi,Now,pixel))continue;
                if(tap)
                {
                    drag.Finish(p,drivers[i],Scene,point,Now);
                    if(!p.Touching || Space.Moving || drag.Pressed)throw new Exception("indoor tap lost");
                    return;
                }
                if(!drag.Track(p,drivers[i],cursor,Now) || !Space.IsHeld(p))
                    throw new Exception("indoor capture did not reach the pointer");
                if(cancel)drag.End(p,drivers[i]);
                else drag.Finish(p,drivers[i],Scene,cursor,Now);
                if(Space.Moving || drag.Pressed)throw new Exception("indoor capture did not end");
                return;
            }
            throw new Exception("indoor body has no clickable pixel");
        }
        internal void Settle()
        {
            For(.5);
            for(int t=0;t<40*32 && Pets.Any(w=>Space.At(w.Lane)==w && !w.GroupSeated);t++)Tick();
            if(Pets.Any(w=>Space.At(w.Lane)==w && !w.GroupSeated))
                throw new Exception($"group timeout {Plan.Mode} {Now:F3} "+string.Join(" ",Pets.Select(w=>
                    $"[{w.Lane} x={w.X:F1} left={w.Remaining:F1} seated={w.GroupSeated}]")));
        }

        internal bool Separate()
        {
            var present=Pets.Where(w=>Space.At(w.Lane)==w).OrderBy(w=>w.X).ToArray();
            return present.All(w=>w.Route.Clamp(w.X)==w.X && w.Route.Platform.Window==0) &&
                present.All(w=>present.All(peer=>w==peer ||
                    !Ink(w.Lane).IntersectsWith(Ink(peer.Lane))));
        }
        internal bool Watching(DesktopArea video)=>Pets.All(w=>w.GroupSeated && Results[w.Lane].Sitting &&
            w.FacingRight==(w.X<video.Frame.Left+video.Frame.Width*.5) && !Ink(w.Lane).IntersectsWith(video.Frame));
    }

    public static void Run()
    {
        for(int n=1;n<=6;n++) Audience(n);
        MoveVideo();
        TightVideo();
        Compact();
        QuietWork();
        Home();
        IndoorSeats();
        MoveRoom();
        SleepFrames();
        Checks.CheckBedtimeQueue();
        RoomSleep();
        WakeDepartures();
        StablePortraits();
        IndoorHatChecks.Run();
        IndoorThoughts();
        ScreenScale();
        EnterAndLeave();
        DirectSeats();
        Exceptions();
    }

    private static void Audience(int n)
    {
        var g=new Room(n);
        // The ordered audience is retained by the manual mode. Automatic
        // participation and cover continuity are in VideoAudienceChecks.
        g.Plan.Automatic=false;
        var video=g.Video(630,1140);
        g.Plan.Choose(DayMode.Video,video,g.Now);
        g.Settle();
        Check(g.Separate() && g.Watching(video),"side seats face the selected video "+n);
        var x=g.Positions;
        g.For(12);
        Check(x.SequenceEqual(g.Positions) && !g.Space.Reacting && g.Space.Encounters==0,
            "watching stays quiet and stationary "+n);
        video=g.Video(45,2310,490);
        g.Plan.UpdateTarget(video);
        g.Settle();
        Check(g.Separate() && g.Watching(video) && g.Pets.All(w=>video.Frame.Left<w.X && w.X<video.Frame.Right),
            "room below the video takes the whole row "+n);
    }

    private static void MoveVideo()
    {
        var g=new Room(6,3000,1.5);
        g.Plan.Automatic=false;
        var video=g.Video(0,1600);
        g.Plan.Choose(DayMode.Video,video,g.Now);
        g.Settle();
        Check(g.Separate() && g.Watching(video) && g.Pets.All(w=>w.X>video.Frame.Right),
            "negative screen origin with scaled right seats");
        int revision=g.Plan.Revision;
        var x=g.Positions;
        video=g.Video(1400,1600);
        g.Plan.UpdateTarget(video);
        g.For(.4);
        Check(g.Plan.Revision==revision && !g.Positions.SequenceEqual(x) && g.Pets.Any(w=>!w.GroupSeated),
            "same handle moving causes real walking");
        g.Settle();
        Check(g.Separate() && g.Watching(video) && g.Pets.All(w=>w.X<video.Frame.Left),
            "all cross behind and settle on the other side");
        g.Plan.UpdateTarget(g.Video(0,3000));
        g.Settle();
        x=g.Positions;
        g.For(4);
        Check(g.Pets.All(w=>w.PassingBehind && w.GroupSeated) && x.SequenceEqual(g.Positions),
            "a maximized video keeps hidden seats still");
        g.Plan.UpdateTarget(null);
        g.For(4);
        Check(x.SequenceEqual(g.Positions) && g.Plan.Mode==DayMode.Video && g.Pets.All(w=>w.GroupSeated),
            "a missing target is not replaced and the seated audience waits");
        g.Plan.UpdateTarget(video);
        g.Settle();
        Check(g.Separate() && g.Watching(video),"restoring the selected video reclaims its seats");
        g.Plan.UpdateTarget(g.Video(3150,1200));
        g.Settle();
        Check(g.Pets.All(w=>w.FacingRight && w.X<0) && g.Pets.Max(w=>w.X)>-200,
            "a separate screen never teleports the audience");
    }

    private static void TightVideo()
    {
        var g=new Room(6);
        g.Plan.Automatic=false;
        g.Plan.Choose(DayMode.Video,g.Video(0,2400),g.Now);
        g.Settle();
        var order=g.Pets.OrderBy(w=>w.X).ToArray();
        double left=order.Take(3).Sum(w=>2*w.Route.Radius)+1;
        double right=order.Skip(3).Sum(w=>2*w.Route.Radius)+1;
        var tight=g.Video(left,2400-left-right);
        g.Plan.UpdateTarget(tight);
        g.Settle();
        Check(g.Separate() && g.Watching(tight),"let the optional gaps shrink before hiding a pet");
        g.Plan.UpdateTarget(g.Video(230,1940));
        g.Settle();
        var x=g.Positions;
        g.For(2);
        Check(g.Separate() && g.Pets.Any(w=>w.PassingBehind) && g.Pets.Any(w=>!w.PassingBehind) &&
              x.SequenceEqual(g.Positions),"only overflow waits behind a partly visible video");
    }

    private static void Compact()
    {
        // An extreme floor where the wide walkers cannot move off the
        // midpoint. Narrower neighbours must sit at reachable positions.
        var g=new Room(6);
        g.Plan.Choose(DayMode.Video,g.Video(0,2400),g.Now);
        double[] widths=[80,49,80,58,80,64];
        var floor=new Platform(0,new Rect(-160,0,160,960),960);
        var track=new WalkTrack(0,0,0,100,160,1,155,2);
        foreach(var w in g.Pets)
        {
            w.SyncActivity(g.Now);
            w.Place(new(floor,-160,0,widths[w.Lane],1),-80,false);
        }
        void Run()
        {
            for(int k=0;k<40;k++)
                foreach(var w in g.Pets)
                {
                    double x=w.X;
                    w.Advance(w.Route,track,default,false,.025,g.Now+.025*k);
                    if(Math.Abs(w.X-x)>MotionV4.Rate(w.SpeedPercent)*track.TravelScale*.025+.001)
                        throw new Exception("compact floor warp");
                }
            g.Now+=1;
        }
        Run();
        var settled=g.Positions;
        Run();
        Check(g.Pets.All(w=>w.GroupSeated && w.Route.Clamp(w.X)==w.X) && settled.SequenceEqual(g.Positions),
            "a shorter reachable interval never leaves a standing queue");
    }

    private static void QuietWork()
    {
        var g=new Room(6);
        g.Shelter();
        // The fixed household row is the manual mode. WorkdayChecks exercises
        // autonomous placement, awake gestures and foreground changes.
        g.Plan.Automatic=false;
        g.Plan.SetHome(-1,true);
        g.Plan.Choose(DayMode.Work,null,g.Now);
        g.Settle();
        var x=g.Positions;
        Check(g.Separate() && g.Pets.All(w=>w.InHome && w.X<g.Floor.Work.Left*.5 && w.FacingRight),
            "work settles everyone inside the room");
        g.Idle=UserPace.DozeAfter;
        g.For(45);
        g.Idle=0;
        g.For(5);
        Check(g.Positions.SequenceEqual(x) && g.Pets.All(w=>w.GroupSeated && !w.Corner.Active &&
            !w.Life.Busy && g.Results[w.Lane].Action.Extra==g.Frames[w.Lane].Sitting) && g.Space.Encounters==0,
            "work keeps plain expressions through idle and wake");
        var pet=g.Pets[2];
        pet.Tap(pet.X,g.Now);
        g.Tick();
        Check(g.Results[2].Action.Gesture && g.Results[2].Sitting,"a direct seated tap wins");
        g.For(3);
        Check(g.Positions.SequenceEqual(x) && !g.Results[2].Action.Gesture,"a tap returns to the same seat");
        g.Plan.SetHome(1,false);
        g.Settle();
        Check(g.Separate() && g.Pets.All(w=>w.X>g.Floor.Work.Left*.5 && !w.FacingRight),
            "moving a hidden house still moves the work row");
        g.Plan.Choose(DayMode.Free,null,g.Now);
        x=g.Positions;
        g.For(5);
        Check(g.Pets.All(w=>!w.GroupSeated) && !x.SequenceEqual(g.Positions),"free mode resumes walking");
    }

    private static void Home()
    {
        var g=new Room(6);
        g.Shelter();
        g.Plan.Automatic=false; // legacy timed return
        g.Plan.SetHome(-1,false);
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        var before=g.Pets.Select(w=>w.Walked).ToArray();
        g.For(2.8);
        Check(g.Pets.All(w=>!w.GroupSeated && w.Walked>before[w.Lane]),"each pet walks before going home");
        var halfway=g.Pets.Select(w=>w.Walked).ToArray();
        g.For(1.15);
        Check(g.Pets.All(w=>w.Walked>halfway[w.Lane]),"approaching pets turn while the opposite side is free");
        g.For(3);
        Check(g.Pets.Any(w=>g.Plan.Gathering(g.Now,w.Lane)) &&
              g.Pets.Any(w=>!g.Plan.Gathering(g.Now,w.Lane) && !w.GroupSeated),
              "independent four to ten second starts");
        g.Settle();
        var x=g.Positions;
        bool varied=false;
        var blink=new bool[6];
        for(int t=0;t<12*40;t++)
        {
            g.Tick();
            int closed=0;
            foreach(var w in g.Pets)
            {
                int i=w.Lane;
                if(g.Results[i].Action.Extra==g.Frames[i].Expressions[1].Frame) {blink[i]=true;closed++;}
            }
            varied|=closed is >0 and <6;
        }
        Check(g.Separate() && x.SequenceEqual(g.Positions) && blink.All(v=>v) && varied && g.Pets.All(w=>w.GroupSeated),
            "everyone nods at a separate pace without losing a seat");
        g.Plan.SetHome(-1,true);
        g.Settle();
        Check(g.Separate() && g.Pets.All(w=>w.InHome) && !x.SequenceEqual(g.Positions),
            "revealing the house lets the resting row walk inside");
    }

    private static void IndoorSeats()
    {
        foreach(int side in new[]{-1,1})
        foreach(double scale in new[]{1.0,1.25,1.5,2.0})
        foreach(var mode in new[]{DayMode.Work,DayMode.Rest})
        {
            var g=new Room(6,(int)(scale*1840),scale);
            g.Shelter();
            g.Plan.Automatic=false; // exercise all indoor seats via legacy return
            g.Plan.SetHome(side,true);
            g.Plan.Choose(mode,null,g.Now);
            if(mode==DayMode.Rest)g.For(10.2);
            g.Settle();
            var work=g.Floor.Work;
            double margin=Math.Round(10*scale,MidpointRounding.AwayFromZero);
            double zoom=Math.Min(1.45*scale,work.Height/360);
            double width=Math.Round(336*zoom),height=Math.Round(360*zoom);
            double left=side<0 ? work.Left+margin:work.Right-width-margin;
            var room=new Rect(left,work.Bottom-height,width,height);
            Check(g.Separate() && g.Pets.All(p=>p.InHome && p.GroupSeated && room.Contains(g.Ink(p.Lane))) &&
                  g.Pets.Select(p=>p.IndoorSeat).Order().SequenceEqual(Enumerable.Range(0,6)),
                $"six occupied indoor positions at {scale}x, side={side}, mode={mode}");
            foreach(var pet in g.Pets)
            {
                int seat=pet.IndoorSeat,row=seat/2;
                var ink=g.Ink(pet.Lane);
                var draw=g.Drawing(pet.Lane,false);
                double x=left+CottageChecks.SeatX[seat]*width/168;
                double y=work.Bottom-(34+104*row)*height/360;
                if(Math.Abs(pet.X-x)>.01 || Math.Abs(g.Results[pet.Lane].Foot.Y-y)>.01 ||
                   Math.Abs(draw.ContactY-y-MotionV4.Seat*g.Results[pet.Lane].Path.Scale)>1.01 ||
                   draw.Ink!=ink || !draw.Box.Contains(ink) || ink.Bottom<y-1 ||
                   g.Results[pet.Lane].Path.Scale!=g.OutsideScale(pet))
                    throw new Exception($"indoor bounds {seat}, {scale}x {ink} at {x}, {y}");
            }
        }
    }

    private static void MoveRoom()
    {
        foreach(var (offset,side) in new[]{(new Point(.43,.42),1),(new Point(1,0),-1),(new Point(0,.1),1)})
        {
            var g=new Room(6);
            g.Shelter();
            g.Plan.HomeScreen=g.Floor.Work;
            g.Plan.SetHome(side,true);
            g.Plan.SetHomeOffset(offset);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.Settle();
            var seats=g.Pets.Select(p=>p.IndoorSeat).ToArray();
            Check(seats.Distinct().Count()==6 && g.Separate(),"approach an elevated room from either side "+side);
            g.Pets[0].BeginMenu();
            for(int j=0;j<=46;j++)
            {
                g.Plan.SetHomeOffset(new Point(j/46d,(46-j)/46d));
                g.Plan.SetAppearance(65+5*(j%24),false);
                foreach(var p in g.Pets)p.SizePercent=j%2==0 ? 50:150;
                g.Tick();
                var room=HomeRoom.Bounds(g.Plan,g.Floor);
                // Large bodies can overlap in a small shelter. Keep the
                // non-overlap check for generous rooms and small bodies.
                bool spacious=j%2==0 && g.Plan.HomePercent>=100;
                if(spacious && !g.Separate() || !g.Pets[0].Checking || !g.Floor.Work.Contains(room))
                    throw new Exception("room lost a seat or menu while moving "+j);
                foreach(var p in g.Pets)
                {
                    var seat=HomeRoom.Seat(room,seats[p.Lane]);
                    var r=g.Results[p.Lane];
                    if(!p.GroupSeated || !p.InHome || p.IndoorSeat!=seats[p.Lane] ||
                       Math.Abs(p.X-seat.X)>.01 || Math.Abs(r.Foot.Y-seat.Y)>.01 ||
                       r.Path.Scale!=g.OutsideScale(p) || !g.Floor.Work.Contains(g.Ink(p.Lane)) ||
                       spacious && !room.Contains(g.Ink(p.Lane)))
                        throw new Exception($"drift after moving the room, tick {j}, seat {seats[p.Lane]}");
                }
            }
            Check(true,"six occupants follow moving seats while retaining their outdoor scale "+side);
            g.Pets[0].EndMenu(false);
            g.Plan.Choose(DayMode.Free,null,g.Now);
            g.For(3);
            Check(g.Pets.All(w=>!w.InHome),"a suspended room releases all walkers onto the physical floor");
        }
        var one=new Room(1);
        one.Plan.HomeScreen=one.Floor.Work;
        one.Plan.SetHomeOffset(new Point(.3,0));
        one.Plan.SetAppearance(65,false);
        var above=HomeRoom.Bounds(one.Plan,one.Floor);
        var site=HomeRoom.Seat(above,4);
        one.Drag(0,site);
        one.For(2);
        Check(one.Pets[0].IndoorSeat==4 && Math.Abs(one.Results[0].Foot.Y-site.Y)<.01 &&
            one.Floor.Work.Contains(one.Ink(0)) && one.Results[0].Path.Scale==one.OutsideScale(one.Pets[0]),"manual placement uses the elevated bench's physical height");
        one.Plan.SetHomeOffset(new Point(1,.5));
        one.Plan.SetAppearance(180,false);
        one.Tick();
        var now=HomeRoom.Seat(HomeRoom.Bounds(one.Plan,one.Floor),4);
        Check(one.Pets[0].IndoorSeat==4 && Math.Abs(one.Results[0].Foot.Y-now.Y)<.01 &&
            Math.Abs(one.Results[0].Foot.X-now.X)<.01,"a manual visitor rides the same moving seat");
    }

    private static void SleepFrames()
    {
        int requests=0;
        var f=new RestFrames(new Library(),loadFace:()=>requests++);
        f.SetActive(true);
        while(f.Next() is {} slot)f.Store(slot,Sample.Make(slot));
        Check(f.Prone.Pending && f.ProneEyes.All(s=>s.Pending),"ordinary seat loading does not request prone faces");
        f.BeginSleep(0,true);
        Check(requests==1 && f.Next()==f.Prone,"a prone nap starts one on-demand queue");
        f.Store(f.Prone,Sample.Make(f.Prone));
        Check(f.Next()==f.ProneEyes[0],"only the chosen prone blink is requested");
        f.Store(f.ProneEyes[0],Sample.Make(f.ProneEyes[0]));
        Check(f.Next()==null && f.ProneEyes[1].Pending && f.Sleeping(0,false)?.Art==4 &&
            f.Sleeping(0,false)!=f.Sleeping(0,true),"the prone sleeper can open its eyes in place");
        f.EndSleep();
        f.BeginSleep(0,true);
        Check(requests==1 && f.Next()==null,"a cached sleep never starts a second request");
        f.BeginSleep(1,true);
        f.Store(f.ProneEyes[1],Sample.Make(f.Seat));
        Check(f.ProneEyes[1].Frame==null && f.Sleeping(1,false)==f.Expressions[1].Frame &&
            f.Sleeping(1,true)==f.Sitting,"a substituted pose falls back to the matching seated eyes");
        f.EndSleep();
        f.Clear();
    }

    private static void RoomSleep()
    {
        var g=new Room(6);
        g.Shelter();
        g.Plan.HomeScreen=g.Floor.Work;
        foreach(var p in g.Pets)
        {
            var f=g.Frames[p.Lane];
            f.Store(f.Prone,Sample.Make(f.Prone,p.Lane));
            foreach(var eye in f.ProneEyes)f.Store(eye,Sample.Make(eye,p.Lane));
        }
        g.Plan.Choose(DayMode.Work,null,g.Now);
        g.Settle();
        var working=g.Results.Select(r=>r.Action.Extra).ToArray();
        g.For(12);
        Check(working.All(f=>f is {Art:4 or 7,Expression:0}) &&
            g.Results.Select(r=>r.Action.Extra).SequenceEqual(working),
            "work stays awake in a stable seated or prone posture");
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.For(2);
        Check(g.Results.All(r=>r.Action.Extra is {Art:7,Expression:0}),"sit quietly before choosing a sleep posture");
        g.For(4);
        var chosen=new Frame[6];
        var ages=new double[6];
        var glanced=new bool[6];
        var reclosed=new bool[6];
        int postures=0;
        // This room has no local E08 artwork. Both postures must fall back
        // to their fully shut E06.1, never either half of a normal blink.
        for(int episode=0;episode<8;episode++)
        {
            if(episode>0)
            {
                g.Plan.Choose(DayMode.Work,null,g.Now);
                g.Tick();
                g.Plan.Choose(DayMode.Rest,null,g.Now);
                g.For(6);
            }
            foreach(var p in g.Pets)
            {
                int i=p.Lane;
                var f=chosen[i]=g.Results[i].Action.Extra!;
                var kit=g.Frames[i];
                var lids=f.Art==4 ? kit.ProneEyes:kit.Expressions;
                if(f.Expression!=6 || f!=lids[1].Frame || f.Art is not (4 or 7) || !p.RestSleeping)
                    throw new Exception($"invalid fallback sleeper {i}/{f.Art}/{f.Expression}");
                postures|=f.Art==4 ? 1:2;
            }
            if(postures==3 && chosen.Any(f=>f.Art==4))break;
        }
        Check(postures==3,"without local companion art both postures use fully shut eyes");
        for(int t=0;t<40*185;t++)
        {
            if(t==440)g.Plan.SetHomeOffset(new Point(.19,.19));
            if(t==840)g.Plan.SetAppearance(155,false);
            if(t==1200)g.Idle=1000000;
            if(t==3600)g.Idle=0;
            g.Tick();
            for(int i=0;i<6;i++)
            {
                var r=g.Results[i];
                var f=r.Action.Extra;
                if(!g.Pets[i].GroupSeated || f?.Art!=chosen[i].Art || r.Sitting!=(f.Art==7) ||
                    f!=chosen[i] && f.Expression!=0)
                    throw new Exception($"indoor pose changed during sleep {i}/{t}");
                if(g.Pets[i].RestSleeping!=(f.Expression==6))
                    throw new Exception($"sleep state differs from the displayed eyes {i}/{t}");
                if(f.Expression==0)
                {
                    if(t<40*55 || ages[i]>.91)throw new Exception("frequent or long waking");
                    if(!glanced[i]) {glanced[i]=true;ages[i]=0;}
                    ages[i]+=.025;
                }
                else if(glanced[i])
                {
                    if(ages[i]<.45-.001)throw new Exception("glance ended too soon");
                    glanced[i]=false;
                    reclosed[i]=true;
                }
            }
        }
        Check(reclosed.All(x=>x) && g.Separate(),"occasional short glances return to the same posture and eyelids");
        int prone=Array.FindIndex(chosen,f=>f.Art==4);
        g.Drag(prone,default,tap:true);
        g.Tick();
        Check(g.Results[prone].Action.Extra is {Art:7,Expression:not 6},"touch wakes a prone sleeper in its own chair");
        g.For(8);
        Check(g.Pets[prone].GroupSeated && g.Results[prone].Action.Extra?.Expression==6,
            "an undisturbed sleeper dozes again after the tap");
    }

    private static void WakeDepartures()
    {
        // Staggered manual drops give each seat a different elapsed time.
        // Stay longer than a normal visit before asking to resume walking.
        Room Rest(int count,int seed)
        {
            var g=new Room(count,seed:seed);
            g.Shelter();
            g.Plan.HomeScreen=g.Floor.Work;
            g.Plan.SetHomeOffset(new Point(.5,.39));
            g.Plan.Automatic=true;
            g.Tick();
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            for(int i=0;i<count;i++)
            {
                var f=g.Frames[i];
                foreach(var slot in new[]{f.Prone,f.ProneEyes[1]})f.Store(slot,Sample.Make(slot,i));
                foreach(int art in new[]{5,6,8,9})
                    foreach(var slot in f.MotionFrames(art))f.Store(slot,Sample.Make(slot,i));
                g.Drag(i,HomeRoom.Seat(room,i));
                g.For(.5);
            }
            g.Plan.Choose(DayMode.Rest,null,g.Now);
            g.For(15);
            if(g.Pets.Any(w=>!w.RestSleeping || w.IndoorSeat!=w.Lane))
                throw new Exception("missing indoor sleepers");
            return g;
        }

        var orders=new HashSet<string>();
        bool prone=false,ladder=false,rope=false;
        foreach(int seed in new[]{74,151,276})
        {
            var g=Rest(6,seed);
            var art=g.Results.Select(r=>r.Action.Extra!.Art).ToArray();
            prone|=art.Contains(4);
            g.WithThought(0,0);
            g.For(1);
            var dream=g.WithThought(0,0).Image;
            if(dream.DreamArt<0)throw new Exception("missing pre-wake dream");
            _=dream.Image;
            g.Plan.Choose(DayMode.Free,null,g.Now);
            int[] left=new int[6];
            for(int t=1;t<=40*16 && g.Pets.Any(p=>p.InHome);t++)
            {
                g.Tick();
                foreach(var p in g.Pets)
                {
                    int i=p.Lane;
                    var frame=g.Results[i];
                    if(!p.GroupSeated && left[i]==0)left[i]=t;
                    if(left[i]==0 && (frame.Action.Extra?.Art!=art[i] || frame.Action.Extra.Expression!=0))
                        throw new Exception("changed posture or closed eyes while waiting");
                    if(p.InHome && (p.RestSleeping || g.WithThought(i,0).Image.DreamArt>=0 ||
                       frame.Path.Scale!=g.OutsideScale(p)))throw new Exception("stale sleep or scale change");
                    ladder|=p.InHome && frame.Action.Extra?.Art==8;
                    rope|=p.InHome && frame.Climbing!=null;
                }
                if(t==1 && dream.Resident!=null)throw new Exception("dream survived the first waking tick");
            }
            int[] ticks=left.Order().ToArray();
            if(ticks[0]<=1 || ticks[^1]>80 || ticks.Zip(ticks.Skip(1)).Any(p=>p.Second-p.First<4) ||
               g.Pets.Any(p=>p.InHome))throw new Exception("invalid departure ticks "+string.Join(",",left));
            orders.Add(string.Join(",",Enumerable.Range(0,6).OrderBy(i=>left[i])));
        }
        Check(orders.Count>1 && prone && ladder && rope,
            "rest clears dreams at once, then friends leave in varying order by the stairs or rope");

        var pair=Rest(2,84);
        pair.Plan.Choose(DayMode.Free,null,pair.Now);
        pair.Tick();
        pair.Plan.Choose(DayMode.Rest,null,pair.Now);
        pair.For(8);
        Check(pair.Pets.All(p=>p.InHome && p.RestSleeping),"choosing rest again cancels both departures");
        pair.Plan.Choose(DayMode.Free,null,pair.Now);
        pair.Tick();
        pair.Plan.SetHome(1,false);
        pair.Tick();
        Check(pair.Pets.All(p=>!p.GroupSeated && !p.RestSleeping),"a hidden room cancels departure delays");
        var boss=Rest(2,74);
        boss.Plan.Choose(DayMode.Free,null,boss.Now);
        boss.Tick();
        var old=boss.Positions;
        boss.Plan.Choose(DayMode.Boss,boss.Video(1250,700),boss.Now);
        boss.Tick();
        Check(boss.Pets.All(p=>!p.GroupSeated && !p.RestSleeping && p.X!=old[p.Lane]),
            "choosing a boss interrupts all waiting seats on the first tick");
        var one=Rest(1,74);
        one.Plan.Choose(DayMode.Free,null,one.Now);
        one.Tick();
        Check(!one.Pets[0].GroupSeated,"one sleeper still leaves immediately");
    }

    private static void StablePortraits()
    {
        // A one-pixel hat difference can change the limiting dimension at
        // the smallest size. Equipment on either side must not set scale.
        static Frame Wide(Slot slot)
        {
            bool sit=slot.Motion.Id==7,open=slot.Emotion=="E00";
            var pixels=new int[300*300];
            int x=sit ? 117:114,y=(sit ? 129:136)+(open ? 1:0);
            for(int row=y;row<(sit ? 201:213);row++)
            for(int col=x;col<300-x;col++)pixels[row*300+col]=open ? -5:-12;
            pixels[12*300+1]=pixels[255*300+290]=-1;
            var bitmap=System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
                System.Windows.Media.PixelFormats.Bgra32,null,pixels,1200);
            return new Frame(bitmap,true);
        }
        var g=new Room(6,1920,monitorHeight:810);
        g.Shelter();
        g.Plan.SetHomeOffset(new Point(1,0));
        foreach(var f in g.Frames)
        {
            f.Seat.Frame=Wide(f.Seat);
            f.Prone.Frame=Wide(f.Prone);
            foreach(var s in f.Expressions.Take(3).Concat(f.ProneEyes))s.Frame=Wide(s);
        }
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.Settle();
        g.For(6);
        var room=HomeRoom.Bounds(g.Plan,g.Floor);
        var original=g.Results.ToArray();
        int glanced=0;
        for(int t=0;t<180*40;t++)
        {
            g.Tick();
            for(int i=0;i<6;i++)
            {
                var r=g.Results[i];
                if(r.Action.Extra?.Expression==0)glanced|=1<<i;
                if(r.Path!=original[i].Path || r.Foot.Y!=original[i].Foot.Y ||
                    r.Action.Extra?.Art!=original[i].Action.Extra?.Art ||
                    r.Path.Scale!=g.OutsideScale(g.Pets[i]))
                    throw new Exception($"indoor scale changed on lane {i}, tick {t}");
            }
        }
        Check(glanced==63 && g.Separate() && g.Pets.All(p=>room.Contains(g.Ink(p.Lane))) &&
            g.Frames.All(f=>f.Seat.Frame!.Bounds.Width>280 && f.Prone.Frame!.Bounds.Width>280),
            "all eyes reopen without changing the outdoor size, pivot or original wide artwork");
    }

    private static void IndoorThoughts()
    {
        // Hold the seated pose still and advance only the thought clocks,
        // checking both sides of the room and both kinds of content.
        DeviceEmoji.Clear();
        try
        {
            var tile=Enumerable.Repeat((byte)255,DeviceEmoji.Bytes).ToArray();
            foreach(var feeling in Enum.GetValues<ThoughtFeeling>().Skip(1))
                if(!DeviceEmoji.Set(feeling,tile))throw new Exception("room emoji registration failed");
            foreach(int side in new[]{-1,1})
            foreach(int height in new[]{810,1080,2160})
            foreach(int size in new[]{70,80})
            {
                var g=new Room(6,height*2,monitorHeight:height);
                // Check both a roomy fit and the fixed-size demo roster.
                g.Shelter(size,145);
                g.Plan.Automatic=false; // deliberately fill every bench before checking bubble geometry
                g.Plan.SetHome(side,true);
                // A settled indoor rest is now genuine sleep. Exercise the
                // ordinary action/emoji sequence on the awake work benches.
                g.Plan.Choose(DayMode.Work,null,g.Now);
                g.For(10.2);
                g.Settle();
                int seen=0;
                foreach(var p in g.Pets)
                {
                    int i=p.Lane,seat=p.IndoorSeat;
                    var bare=g.Drawing(i,false);
                    var pose=g.Results[i].Action.Pose;
                    double scale=g.Results[i].Path.Scale;
                    g.WithThought(i,0);
                    foreach(double time in new[]{28.0,84.0})
                    {
                        var art=g.WithThought(i,time);
                        var image=art.Image;
                        if(!p.GroupSeated || p.RestSleeping || seat<0 || scale!=g.OutsideScale(p) ||
                           bare.Ink!=art.Ink || bare.ContactY!=art.ContactY || image.Body!=bare.Image.Body ||
                           image.DreamArt>=0)
                            throw new Exception($"indoor thought changed the body at {side}/{height} seat {seat}, t={time}");
                        if(size==80 && !art.Decorated && bare.Box==art.Box &&
                           SpriteLayout.Beside(HomeRoom.Bounds(g.Plan,g.Floor),seat,bare.Image,
                               bare.Center,bare.ContactY,scale,pose.Right)==null)continue;
                        if(!art.Decorated || (image.ThoughtArt>=0)==(image.Feeling!=ThoughtFeeling.None))
                            throw new Exception($"invalid indoor thought at {side}/{height} seat {seat}, t={time}");
                        var b=SpriteLayout.Pixels(image.BubbleBounds,art.Center,art.ContactY,scale,pose.Right);
                        var mid=new Point(b.Left+b.Width/2,b.Top+b.Height/2);
                        if(!art.Box.Contains(b) || !art.OverDecoration(mid) ||
                           DirectDrag.Hits(art,mid,scale,pose.Right,new int[1]) ||
                           g.Pets.Any(other=>b.IntersectsWith(g.Ink(other.Lane))) ||
                           !HomeRoom.Bounds(g.Plan,g.Floor).Contains(b) ||
                           b.Top>=art.Ink.Bottom || b.Bottom<=art.Ink.Top ||
                           !(seat%2==0 ? b.Right<=art.Ink.Left : b.Left>=art.Ink.Right))
                            throw new Exception($"indoor bubble geometry at {side}/{height} seat {seat}, t={time}");
                        seen|=1<<(seat+(image.ThoughtArt>=0 ? 0:6));
                    }
                }
                Check((seen>>6)==(seen&63) && (size==70 ? seen==4095 :
                    System.Numerics.BitOperations.PopCount((uint)seen)>=8),
                    $"individual actions and emoji avoid all six bodies and clicks, {side}/{height}/{size}%");
            }
        }
        finally { DeviceEmoji.Clear(); }
    }

    private static void ScreenScale()
    {
        foreach(var (shortSide,auto,dpi) in new[]{
            (810,.75,1.0),(720,.75,2.0),(1350,1.25,1.25),(1350,1.25,1.5),
            (2160,2.0,1.25),(2700,2.5,1.0)})
        {
            var g=new Room(6,(int)(shortSide*1.4*dpi),dpi,monitorHeight:(int)(shortSide*dpi));
            g.Shelter(50,100);
            g.Plan.HomeScreen=g.Floor.Work;
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.Settle();
            var house=HomeRoom.Frame(g.Floor,1);
            double unit=dpi*auto;
            Check(Math.Abs(house.Width-336*unit)<.01 && Math.Abs(house.Height-360*unit)<.51 &&
                g.Separate() && g.Pets.All(w=>w.InHome && w.GroupSeated && house.Contains(g.Ink(w.Lane))),
                $"room aligns with physical monitor at {auto}x and desktop scale {dpi}x");
            foreach(var w in g.Pets)
            {
                int seat=w.IndoorSeat,row=seat/2;
                var ink=g.Ink(w.Lane);
                double x=house.Left+2*CottageChecks.SeatX[seat]*unit;
                double y=g.Floor.Work.Bottom-(34+104*row)*house.Height/360;
                if(Math.Abs(w.X-x)>.01 || Math.Abs(g.Results[w.Lane].Foot.Y-y)>.01 ||
                   ink.Left<x-46*unit || ink.Right>x+46*unit ||
                   ink.Top<y-80*unit || ink.Bottom>y+18*unit)
                    throw new Exception($"misaligned physical seat {seat}, {auto}x {dpi}x");
            }
            // Release on the physical upper-left deck after DPI conversion.
            var one=new Room(1,(int)(shortSide*1.4*dpi),dpi,monitorHeight:(int)(shortSide*dpi));
            one.Plan.HomeScreen=one.Floor.Work;
            one.Drag(0,HomeRoom.Seat(house,4));
            one.For(2);
            Check(one.Pets[0].IndoorSeat==4 && one.Pets[0].GroupSeated,
                $"the physical room accepts a scaled manual drop at {auto}x");
        }
    }

    private static void EnterAndLeave()
    {
        // Exercise all three tiers even though the destination now varies.
        var g=new Room(1,seed:70);
        var w=g.Pets[0];
        w.SizePercent=150;
        g.Tick();
        double full=g.Results[0].Path.Scale;
        g.Plan.SetHome(-1,true);
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.Choose(DayMode.Work,null,g.Now);
        int levels=0;
        bool outside=false,stood=false;
        double standAt=0;
        for(int i=0;i<40*32 && !w.GroupSeated;i++)
        {
            g.Tick();
            var r=g.Results[0];
            if(r.Path.Scale!=full)throw new Exception("body resized on entry");
            if(!w.InHome)
            {
                outside|=r.Action.Pose.Index>=3;
                continue;
            }
            if(w.X<g.Floor.Work.Left+10 || w.X>g.Floor.Work.Left+346)
                throw new Exception("entry outside the room");
            for(int row=0;row<3;row++)
                if(Math.Abs(r.Foot.Y-(926-row*104))<.01)levels|=1<<row;
            if(levels==7 && !r.Sitting && !stood) {stood=true;standAt=g.Now;}
        }
        Check(outside && levels==7 && stood && w.GroupSeated && g.Now-standAt>=.6,
            "constant size on approach and entry, three real contacts and a standing pause");
        var here=g.Drawing(0);
        w.BeginMenu();
        g.For(.3);
        Check(w.Checking && g.Drawing(0).ContactY==here.ContactY && g.Drawing(0).Center==here.Center,
            "the indoor menu does not return a pet to the floor");
        w.EndMenu(false);
        g.Plan.Choose(DayMode.Free,null,g.Now);
        double previous=g.Results[0].Foot.Y;
        bool midway=false;
        for(int i=0;i<100 && w.InHome;i++)
        {
            g.Tick();
            if(g.Results[0].Path.Scale!=full)throw new Exception("body resized on exit");
            double y=g.Results[0].Foot.Y;
            if(y<previous-.01 || y-previous>30)throw new Exception("abrupt exit from a bench");
            midway|=y>728 && y<920;
            previous=y;
        }
        Check(midway && !w.InHome && w.IndoorSeat==-1 && previous==g.Floor.Work.Bottom &&
            g.Results[0].Path.Scale==full,"free mode descends the steps without resizing");
        g.Plan.Choose(DayMode.Work,null,g.Now);
        g.Settle();
        w.BeginMenu();
        g.Plan.HomeScreen=Rect.Empty;
        g.For(.15);
        Check(w.InHome && !w.Checking && !w.GroupSeated && g.Results[0].Foot.Y>718,
            "loss of the room breaks the menu hold and initiates a real descent");
        g.Plan.HomeScreen=new Rect(0,0,2400,1020);
        g.Settle();
        Check(!w.InHome && g.Results[0].Foot.Y==960,"other displays have no floating seats");
    }

    private static void DirectSeats()
    {
        var target=new Point(-173,718); // Left end of the upper-right deck seat.
        foreach(string reason in new[]{"hidden","unknown display","different display","covered","popup","unverified","video"})
        {
            var g=new Room(1);
            g.Plan.HomeScreen=g.Floor.Work;
            switch(reason)
            {
                case "hidden":g.Plan.SetHome(1,false);break;
                case "unknown display":g.Plan.HomeScreen=null;break;
                case "different display":g.Plan.HomeScreen=new Rect(0,0,2400,1020);break;
                case "covered":g.Obstacle=new Rect(-92,650,80,120);break;
                case "popup":g.Block=new ScreenBlock(true,new Rect(-155,632,10,70));break;
                case "unverified":g.Inventory=false;break;
                case "video":g.Plan.Choose(DayMode.Video,g.Video(400,1300),g.Now);break;
            }
            g.Drag(0,target);
            Check(!g.Pets[0].InHome && g.Pets[0].IndoorSeat==-1,"manual drop requires a visible seat "+reason);
        }
        var pair=new Room(2);
        pair.Plan.HomeScreen=pair.Floor.Work;
        pair.Drag(0,target);
        pair.For(2);
        var visitor=pair.Pets[0];
        Check(visitor.InHome && visitor.GroupSeated && visitor.IndoorSeat==5 && visitor.X==-128 &&
            pair.Results[0].Foot.Y==718,"a real pointer release chooses the upper right bench");
        pair.For(5.95);
        Check(visitor.GroupSeated && pair.Space.Other(pair.Pets[1])==null,"an indoor visitor leaves the free walker independent");
        pair.Drag(1,target);
        Check(pair.Pets[1].IndoorSeat==4 && visitor.IndoorSeat==5,
            "an occupied bench redirects the second grip to the nearest free seat");
        pair.For(4);
        Check(!visitor.InHome && !visitor.GroupSeated && visitor.IndoorSeat==-1 && visitor.Walked>0,
            "a temporary free-mode visit ends with a walk");
        var work=new Room(1);
        work.Plan.HomeScreen=work.Floor.Work;
        work.Plan.Choose(DayMode.Work,null,work.Now);
        work.Drag(0,HomeRoom.Seat(HomeRoom.Bounds(work.Plan,work.Floor),0));
        work.For(16);
        Check(work.Pets[0].IndoorSeat==0 && work.Pets[0].GroupSeated,
            "a manual work seat lasts past the free-mode stay");
        work.Drag(0,target);
        work.For(2);
        Check(work.Pets[0].IndoorSeat==5 && work.Pets[0].GroupSeated,
            "a seated body can be grabbed and moved to another tier");
        work.Drag(0,new Point(-1360,620));
        Check(!work.Pets[0].InHome && !work.Space.Moving,"an outside drop releases the seat and grip");
    }

    private static void Exceptions()
    {
        var g=new Room(5);
        g.Shelter();
        var fixedPet=g.Pets[2];
        fixedPet.Options=fixedPet.Options with {Walking=Intensity.Off};
        double fixedX=fixedPet.X;
        g.Plan.Choose(DayMode.Work,null,g.Now);
        g.Settle();
        Check(g.Separate() && fixedPet.X==fixedX,"a stationary pet divides the available floor");
        var moved=g.Pets[0];
        Check(g.Space.BeginDrag(moved,moved.X,g.Now),"a seated walker can be picked up");
        g.Space.Move(moved,-1800);
        double after=moved.X;
        g.For(.2);
        Check(moved.X==after && !moved.LastSitting && !moved.GroupSeated,"the hand overrides the row");
        g.Space.Drop(moved,after,g.Now);
        g.Settle();
        Check(g.Separate() && fixedPet.X==fixedX,"the new physical order is respected on release");
        var cold=new Room(1,cold:true);
        cold.Plan.Choose(DayMode.Work,null,cold.Now);
        cold.For(24);
        Check(!cold.Pets[0].GroupSeated && !cold.Results[0].Sitting,"a missing seat is not a false sitting pose");
        var frames=cold.Frames[0];
        frames.Store(frames.Seat,Sample.Make(frames.Seat));
        cold.Tick();
        Check(cold.Pets[0].GroupSeated && cold.Results[0].Sitting,"late art can fill the same seat");
        cold.Pets[0].Options=cold.Pets[0].Options with {Lifestyle=Intensity.Off};
        cold.Tick();
        Check(!cold.Pets[0].GroupSeated && !cold.Results[0].Sitting,"disabling lifestyle removes the pose");
    }
}

internal static partial class Checks
{
    internal static void CheckBedtimeQueue()
    {
        var previous=SynchronizationContext.Current;
        var queue=new UIQueue();
        SynchronizationContext.SetSynchronizationContext(queue);
        try
        {
            // Exercise the actual serial loader with a local feed having
            // the same prefetch policy and timing controls as a connected pet.
            var clock=new Clock();
            var feed=new RecoveryFeed(connected:true);
            using var group=new PetGroup(feeds:_=>feed,windows:(_,_)=>new HomeSurface(),
                scheduleFactory:_=>new ScheduleStub(),time:clock);
            group.Configure(PetSpec.Samples(false),false,true);
            var pet=group.Current;
            void Drain()
            {
                var watch=System.Diagnostics.Stopwatch.StartNew();
                while(pet.Loading || pet.Homework.Loading)
                {
                    if(watch.Elapsed>TimeSpan.FromSeconds(5))throw new TimeoutException("sleep pose queue");
                    queue.Pump();
                    Thread.Yield();
                }
            }
            Drain();
            pet.SetRest(true);
            Drain();
            var f=pet.Rest;
            int before=feed.Reads.Count;
            f.BeginSleep(0,true);
            Drain();
            Check(feed.Reads.Skip(before).SequenceEqual(new[]{f.Prone,f.ProneEyes[0]}) &&
                f.Sleeping(0,false) is {Art:4,Expression:6},"group rest one prone body and one selected expression");
            f.EndSleep();
            feed.Respond=(_,_)=>Task.FromException<Frame>(new LoadError("offline",Problem.Limit));
            f.BeginSleep(1,true);
            Drain();
            clock.Now=clock.Now.AddMinutes(3);
            for(int i=0;i<120;i++)f.Sleeping(1,false);
            Drain();
            Check(pet.Walking && pet.Failure==null && f.Sleeping(1,false)==f.Expressions[1].Frame &&
                feed.Reads.Count==before+3 && f.Blocked,"group rest missing prone eyes keep a cached seated pose without polling");
            f.EndSleep();
            pet.Retry();
            Drain();
            Check(feed.Reads.Count==before+3,"group rest no replay of a sleeper's old expression after waking");
            feed.Respond=null;
            f.BeginSleep(1,true);
            Drain();
            Check(feed.Reads.Count==before+4 && f.Sleeping(1,false)==f.ProneEyes[1].Frame &&
                feed.Reads[^1]==f.ProneEyes[1],"group rest a later visit can recover its selected eyelids");
        }
        finally {SynchronizationContext.SetSynchronizationContext(previous);}
    }
}
