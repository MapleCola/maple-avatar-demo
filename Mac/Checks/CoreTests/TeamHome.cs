using System.Windows;

namespace Avatar;

internal static class TeamHome
{
    // Drive the shared Mac screen packet and the ordinary direct-drop path.
    // The active desktop can stay on display 17 while the house on 42 moves.
    private sealed class Guest
    {
        private readonly WindowsSource source=new() {DropPixel=true};
        private readonly Scene scene;
        private readonly WalkMotion motion=new(new Rect(111,116,78,84),0,new Random(119));
        private readonly MeetingSpace space=new(new Random(312));
        internal readonly Walker Pet;
        internal ActivityPlan Plan=>space.Plan;
        internal DesktopArea Floor=>source.Display(42)!.Value;
        internal Rect Room=>HomeRoom.Bounds(Plan,Floor);
        internal WalkResult At;
        internal double Now;
        private readonly bool foreground;

        internal void Screens(double origin,double height=842)
        {
            double[] other=[0,24,1440,842,0,0,1440,900];
            double[] home=[origin,24,1440,height,origin,0,1440,900];
            if(!source.Sync([0,0,2,0,0,0,0,0,..(foreground?home:other),..(foreground?other:home),
                0,foreground?42:17,foreground?17:42]))throw new Exception("home packet");
            Plan.HomeScreen=Floor.Work;
            scene.Update(Now,force:true);
        }

        internal Guest(bool foreground=false,bool rope=false)
        {
            this.foreground=foreground;
            scene=new(source);
            var library=new Library();
            var frames=new RestFrames(library);
            frames.Store(frames.Seat,Sample.Make(frames.Seat));
            if(rope)
                foreach(int art in new[]{6,8,9})
                    foreach(var slot in frames.MotionFrames(art))frames.Store(slot,Sample.Make(slot));
            Pet=new Walker(0,space,new GreetingFrames(frames),()=>{},new Random(611)){SizePercent=70};
            space.Attach(Pet);
            Plan.Automatic=true;
            Plan.Choose(rope ? DayMode.Free:DayMode.Rest,null,Now);
            Plan.SetHomeOffset(rope ? new Point(.08,0):new Point(.5,.5));
            Screens(1440);
            Tick();
            var draw=SpriteLayout.Plan(motion.DisplayArea,At,Sample.Make(library.Groups[0][0]),null);
            if(!space.BeginDrag(Pet,draw.Center,Now))throw new Exception("home grip");
            motion.Grab(new Point(draw.Center,draw.ContactY),draw,At.Path.Scale,At.Action.Pose);
            int index=rope ? 1:4;
            var seat=HomeRoom.Seat(Room,index);
            motion.Move(new Point(seat.X,seat.Y-20));
            motion.Drop(scene,Pet,Now);
            space.SetMove(false,Now);
            if(Pet.IndoorSeat!=index)throw new Exception("home release missed the intended seat");
        }

        internal void Tick(int frames=1)
        {
            for(int i=0;i<frames;i++)
            {
                Now+=.025;
                scene.Update(Now);
                At=motion.Advance(scene,scene.Area!.Value,Pet,default,false,false,.025,Now);
                motion.RecordDrawing(At.Foot.X,At.Foot.Y);
            }
        }

        internal void Settle()
        {
            Tick(64);
            if(!Pet.GroupSeated || Pet.IndoorSeat!=4)throw new Exception("home did not settle");
        }
    }

    internal static void Run()
    {
        foreach(bool foreground in new[]{true,false})
        {
            var g=new Guest(foreground);
            g.Settle();
            var before=g.At.Foot;
            g.Pet.BeginMenu();
            g.Screens(1440,786);
            g.Tick();
            // The house is halfway down the available space. A 56-point
            // smaller work area moves every deck up by exactly 28 points.
            Checks.Check(g.Pet.InHome && g.Pet.IndoorSeat==4 && g.Pet.Checking &&
                g.At.Foot.Mode==TravelMode.Walking && g.At.Foot.X==before.X &&
                Math.Abs(g.At.Foot.Y-before.Y+28)<.001,
                $"a Dock resize carries an occupied upper seat and its menu, foreground={foreground}");
            g.Pet.EndMenu(false);
            g.Tick(40);
            Checks.Check(g.Pet.GroupSeated && g.Pet.IndoorSeat==4 &&
                Math.Abs(g.At.Foot.Y-before.Y+28)<.001,"the delayed floor refresh keeps the same guest");
        }

        var entry=new Guest();
        entry.Tick(3);
        entry.Screens(-1440);
        for(int i=0;i<64;i++)
        {
            entry.Tick();
            if(!entry.Pet.InHome || !entry.Floor.Work.Contains(new Point(entry.At.Foot.X,entry.At.Foot.Y)))
                throw new Exception("old screen contact leaked into an in-progress home placement");
        }
        Checks.Check(entry.Pet.GroupSeated && entry.Pet.IndoorSeat==4,"the room and both entry endpoints follow a rearranged display");
        entry.Plan.Choose(DayMode.Free,null,entry.Now);
        double threshold=entry.Room.Bottom+10;
        for(int i=0;i<200 && entry.Pet.InHome && entry.At.Foot.Y<threshold;i++)entry.Tick();
        if(!entry.Pet.InHome || entry.At.Foot.Y<threshold)throw new Exception("did not reach the final descent");
        entry.Screens(1440);
        entry.Tick();
        Checks.Check(entry.Pet.InHome && entry.At.Foot.Y<entry.Floor.Work.Bottom &&
            entry.Floor.Work.Contains(new Point(entry.At.Foot.X,entry.At.Foot.Y)),
            "display rearrangement keeps the final descent in the live work area");
        for(int i=0;i<90 && entry.Pet.InHome;i++)entry.Tick();
        Checks.Check(!entry.Pet.InHome && entry.Pet.IndoorSeat==-1 && entry.At.Foot.Y==entry.Floor.Work.Bottom &&
            entry.At.Foot.Ground.Supports(entry.At.Foot.X),"the departing guest lands on the same physical display");

        var rope=new Guest(rope:true);
        for(int i=0;i<800 && rope.At.Climbing is not {Route.Rope:true};i++)rope.Tick();
        rope.Tick(4);
        if(rope.At.Climbing is not {Route.Rope:true})throw new Exception("no supported rope departure");
        var grip=rope.At.Foot;
        rope.Screens(-1440);
        for(int i=0;i<8;i++)
        {
            rope.Tick();
            if(rope.At.Climbing!=null || Math.Abs(rope.At.Foot.X-(grip.X-2880))>1)
                throw new Exception("a released rope contact changed its screen origin twice");
        }
        Checks.Check(rope.At.Foot.Y>grip.Y+1,"a relocated rope releases into one local fall");

        var lost=new Guest();
        lost.Settle();
        lost.Pet.BeginMenu();
        lost.Plan.HomeScreen=new Rect(0,24,1440,842);
        lost.Tick();
        Checks.Check(!lost.Pet.Checking && !lost.Pet.GroupSeated,"moving only the house away still releases its menu");
        lost.Tick(80);
        Checks.Check(!lost.Pet.InHome && lost.Pet.IndoorSeat==-1 && lost.At.Foot.X>=1440 &&
            lost.At.Foot.Y==lost.Floor.Work.Bottom,"a relocated house never carries a guest to another screen");
    }
}
