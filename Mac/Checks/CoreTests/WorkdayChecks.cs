using System.Windows;
using Room=Avatar.GroupRestChecks.Room;

namespace Avatar;

// Drive real walk cycles, cached geometry, indoor rendering and the tap/drop
// path. No host survey, artwork download or window is involved in these checks.
internal static class WorkdayChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"workday "+label);
    private static Room Start(int n,int seed=52,int width=1840)
    {
        var g=new Room(n,width,seed:seed);
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.Automatic=true;
        g.Plan.Choose(DayMode.Work,null,g.Now);
        return g;
    }
    private static void Still(Room g)
    {
        foreach(var p in g.Pets)p.Options=p.Options with {Lifestyle=Intensity.Off};
    }
    public static void Run()
    {
        var g=Start(4);
        Still(g);
        double[] initial=[-1710,-1380,-883,-151];
        for(int i=0;i<4;i++)g.Pets[i].X=initial[i];
        g.Obstacle=new(-1100,-60,1100,1020);
        g.For(11);
        Check(g.Pets.All(p=>!p.InHome && g.Ink(p.Lane).Right<=-1100) && g.Separate() &&
            g.Pets[0].X==initial[0] && g.Pets[1].X==initial[1],
            "only covered walkers seek open floor, never the covered house");
        var stationary=g.Positions;
        g.Obstacle=new(-650,-60,650,1020);
        g.For(4);
        g.Obstacle=new(-970,-60,970,1020);
        g.For(3);
        Check(stationary.SequenceEqual(g.Positions),"unaffected positions survive focus changes");
        Switches();
        Narrow();
        Fragmented();
        Outfits();
        House();
        WindowSeat();
        Doorway();
        Invitations();
        Activity();
        Friendship();
        Interruption();
        Hopping();
        InterruptHops();
        MidHopModeChange();
        WorkRhythm();
        TightStretch();
    }
    private static void Switches()
    {
        var g=Start(1);
        Still(g);
        var w=g.Pets[0];
        w.X=-1520;
        g.For(.4);
        var left=new Rect(-1840,-60,750,1020);
        var right=new Rect(-800,-60,800,1020);
        for(int i=0;i<4;i++)
        {
            g.Obstacle=left;
            g.For(.7);
            g.Obstacle=right;
            g.For(.7);
        }
        Check(w.X==-1520,"briefly covered places do not chase alternating windows");
        g.Obstacle=left;
        g.For(1.2);
        Check(w.X==-1520,"mask before relocating a settled pet");
        g.For(8);
        double clear=w.X;
        Check(g.Ink(0).Left>=left.Right && !w.InHome,"sustained cover frees a new visible spot");
        g.Obstacle=g.Floor.Work;
        g.For(4);
        g.Obstacle=new Rect(clear-180,-60,360,1020);
        g.Inventory=false;
        g.For(4);
        Check(w.X==clear,"full cover or unavailable inventory never invents a destination");
        g.Inventory=true;
        w.Options=w.Options with {Walking=Intensity.Off};
        g.For(5);
        Check(w.X==clear,"walking off takes precedence over a covered position");
        w.Options=w.Options with {Walking=Intensity.Auto};
        g.For(7);
        Check(w.X!=clear && !g.Ink(0).IntersectsWith(g.Obstacle),"walking on reconsiders a blocked place");
    }
    private static void Narrow()
    {
        // A full body fits on only one side. One walker can show most of
        // its body on the other side without inviting a masked reaction.
        var g=Start(2,width:1512);
        g.Plan.SetHome(1,false);
        g.Obstacle=new Rect(-1294,-60,1179,1020);
        for(int i=0;i<2;i++)
        {
            g.Pets[i].SizePercent=80;
            g.Pets[i].X=-460-180*i;
        }
        int[] first=[-1,-1];
        for(int tick=0;tick<11*40;tick++)
        {
            g.Tick();
            foreach(var p in g.Pets)
                if(p.Walked>0 && first[p.Lane]<0)first[p.Lane]=tick;
        }
        Check(first.Min()>=0 && first.Max()-first.Min()>=10,
            "simultaneously covered walkers stagger their first steps");
        var left=g.Pets.OrderBy(p=>p.X).First();
        var right=g.Pets[1-left.Lane];
        var b=g.Ink(right.Lane);
        Check(g.Ink(left.Lane).Right<=g.Obstacle.Left &&
            b.Right-g.Obstacle.Right>=b.Width*.70 && g.Separate(),
            "a second pet may show at the edge without piling onto the only complete seat");
        double x=right.X;
        g.For(30);
        Check(right.X==x && g.Results[right.Lane].Sitting,
            "a partly covered edge does not invite a stroll or gesture");
    }
    private static void Fragmented()
    {
        // Positions just before the foreground window covers three pets.
        // The six walk boxes fit as four and two only when a friend can
        // make a little room without leaving its original neighbourhood.
        var g=Start(6,width:1800);
        g.Plan.SetHome(1,false);
        g.Plan.Choose(DayMode.Free,null,g.Now);
        foreach(var p in g.Pets)p.SizePercent=80;
        g.Tick();
        g.Idle=24000;
        double[] initial=[1711,1383,1053,759,416,106];
        foreach(var p in g.Pets)p.X=initial[p.Lane]-1800;
        g.Obstacle=new Rect(-1224,241,936,719);
        g.Plan.Choose(DayMode.Work,null,g.Now);
        int clear=0;
        bool[] moving=new bool[6];
        for(int tick=0;tick<24*40;tick++)
        {
            if(tick==6*40)g.Idle=0;
            var was=g.Positions;
            g.Tick();
            int starts=0;
            foreach(var p in g.Pets)
            {
                int i=p.Lane;
                if(!moving[i] && p.X!=was[i])starts++;
                moving[i]=p.X!=was[i];
                if(i is 0 or 4 or 5 && Math.Abs(p.X-(initial[i]-1800))>1.9*p.Route.Radius+1)
                    throw new Exception("workday displaced a settled neighbour");
            }
            if(starts>1)throw new Exception("workday simultaneous steps out of fragmented space");
            if(g.Pets.All(p=>!p.InHome && !g.Ink(p.Lane).IntersectsWith(g.Obstacle)) && g.Separate())clear++;
        }
        Console.WriteLine($"WORKDAY fragmented 1800x1020 visible={clear}/960 x="+string.Join(",",g.Pets.Select(p=>$"{p.X+1800:F0}")));
        Check(clear>8*40,"a short voluntary step restores a full place in split margins");
        var none=Start(6,width:1512);
        none.Plan.SetHome(1,false);
        none.Obstacle=new Rect(-1294,-60,1179,1020);
        foreach(var p in none.Pets)
        {
            p.SizePercent=80;
            p.X=-250-155*p.Lane;
        }
        none.For(24);
        Check(none.Separate() && none.Pets.Count(p=>!none.Ink(p.Lane).IntersectsWith(none.Obstacle))==1 &&
            none.Pets.All(p=>!p.InHome),"insufficient room never packs six friends into the only clear margin");
    }

    private static void Outfits()
    {
        // Synthetic solid rectangles only. A wide walking pose can become
        // a narrow seated one, and some outfits are wider on one side.
        static Frame Box(int x,int y,int w,int h)
        {
            byte[] pixels=new byte[300*300*4];
            for(int j=y;j<y+h;j++)
            for(int i=x;i<x+w;i++)pixels[4*(j*300+i)+3]=255;
            return new Frame(new System.Windows.Media.Imaging.BitmapSource(pixels));
        }
        Frame[] walk=[Box(118,116,103,85),Box(124,129,47,71),Box(120,114,53,87),
            Box(107,130,86,90),Box(122,130,63,70),Box(122,128,54,73)];
        Frame[] sit=[Box(117,120,75,79),Box(127,133,47,66),Box(123,118,53,80),
            Box(113,134,82,88),Box(125,134,63,63),Box(125,132,53,69)];
        double[] initial=[1645,778,386,1165,179,580];
        foreach(bool reverse in new[]{true,false})
        {
            int Lane(int i)=>reverse ? 5-i:i;
            var g=new Room(6,1800,cold:true);
            g.Plan.SetHome(1,false);
            g.Plan.Automatic=true;
            for(int i=0;i<6;i++)
            {
                g.Pets[Lane(i)].SizePercent=80;
                g.SetBody(Lane(i),walk[i],sit[i]);
            }
            g.Tick();
            for(int i=0;i<6;i++)g.Pets[Lane(i)].X=initial[i]-1800;
            g.Idle=24000;
            g.Obstacle=new Rect(-1224,241,936,719);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            int clear=0;
            for(int tick=0;tick<24*40;tick++)
            {
                if(tick==6*40)g.Idle=0;
                g.Tick();
                foreach(int i in new[]{0,2,4})
                    if(g.Ink(Lane(i)).IntersectsWith(g.Obstacle) ||
                        Math.Abs(g.Pets[Lane(i)].X-(initial[i]-1800))>1.9*g.Pets[Lane(i)].Route.Radius+1)
                        throw new Exception("workday lost a visible friend while opening a tight gap");
                if(g.Separate() && g.Pets.All(p=>!p.InHome && !g.Ink(p.Lane).IntersectsWith(g.Obstacle)))clear++;
            }
            Console.WriteLine($"WORKDAY outfits reverse={reverse} visible={clear}/960 x="+
                string.Join(",",Enumerable.Range(0,6).Select(i=>$"{g.Pets[Lane(i)].X+1800:F1}")));
            Check(clear>4*40,$"unequal outfits can share split margins, reverse={reverse}");
        }

        // A small opening between two unequal silhouettes. The guest needs
        // 238 points between their centres. At 231, moving just 7 points
        // into the same margin helps. A normal 14-point step cannot fit.
        foreach(bool room in new[]{true,false})
        {
            var g=new Room(6,1800,cold:true);
            g.Plan.SetHome(1,false);
            g.Plan.Automatic=true;
            double[] positions=[1659,516,285,1172,69,184];
            for(int i=0;i<6;i++)
            {
                var p=g.Pets[i];
                p.SizePercent=80;
                p.Options=WalkOptions.Default with {Lifestyle=Intensity.Low};
                g.SetBody(i,walk[i],sit[i]);
            }
            g.Tick();
            for(int i=0;i<6;i++)g.Pets[i].X=positions[i]-1800;
            g.Idle=24000;
            double edge=room ? 576:565;
            g.Obstacle=new Rect(edge-1800,241,1512-edge,719);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.For(1.7);
            Check(g.Pets.All(p=>p.X==positions[p.Lane]-1800),
                "a brief wait does not move a neighbour, room="+room);
            g.For(12);
            bool others=g.Pets.Where(p=>p.Lane is not (1 or 3)).All(p=>p.X==positions[p.Lane]-1800);
            Check(others && (room ? g.Pets[1].X==523-1800 && g.Pets[3].X==407-1800 &&
                g.Separate() && g.Pets.All(p=>!g.Ink(p.Lane).IntersectsWith(g.Obstacle)):
                g.Pets[1].X==516-1800 && g.Pets[3].X==1172-1800),
                "one voluntary step opens a whole place only when it fits, room="+room);
        }

        // Keep the original choice of side. With one neighbour standing
        // beside the walker, an extra sliver at the end of the existing
        // stroll is enough to admit the larger guest across the gap.
        int towardFriend=0,towardRight=0,full=0;
        for(int k=0;k<16;k++)
        {
            var g=new Room(6,1800,cold:true,seed:13007+k*7919);
            g.Plan.SetHome(1,false);
            g.Plan.Automatic=true;
            double[] positions=[1644,526,368,1156,163,55];
            for(int i=0;i<6;i++)
            {
                var p=g.Pets[i];
                p.SizePercent=80;
                p.Options=WalkOptions.Default with {Walking=i is 2 or 3 ? Intensity.Auto:Intensity.Off};
                g.SetBody(i,walk[i],sit[i]);
            }
            // A walker still waiting for its seated frame can stroll
            // but cannot yet volunteer the separate seated adjustment.
            g.Frames[2].Seat.Frame=null;
            g.Tick();
            for(int i=0;i<6;i++)g.Pets[i].X=positions[i]-1800;
            g.Idle=24000;
            g.Obstacle=new Rect(-1224,241,936,719);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            int start=-1;
            for(int tick=0;tick<18*40;tick++)
            {
                if(tick==4*40)g.Idle=0;
                var p=g.Pets[2];
                double before=p.X;
                g.Tick();
                if(g.Ink(2).IntersectsWith(g.Obstacle) || p.X<280-1800-.001 ||
                    g.Pets.Where(w=>!w.CanWalk).Any(w=>w.X!=positions[w.Lane]-1800))
                    throw new Exception("workday a narrow stroll crossed a boundary or moved another walker");
                if(p.X!=before)
                {
                    if(start<0)start=tick;
                    continue;
                }
                if(start<0)continue;
                // A stroll already under way before sustained cover
                // should not change its destination to help a new wait.
                if(start<1.8*40)break;
                if(p.X<positions[2]-1800)
                {
                    towardFriend++;
                    // At x=282 the remaining 244 points exactly fit
                    // both distances, 55+73 and 73+43.
                    if(p.X<=282-1800+.001)full++;
                }
                else towardRight++;
                break;
            }
        }
        Console.WriteLine($"WORKDAY narrow choices left={towardFriend} right={towardRight} room={full}");
        Check(towardFriend>0 && towardRight>0 && full==towardFriend,
            "a stroll beside a neighbour leaves room while preserving both directions");
    }

    private static void House()
    {
        var g=Start(2);
        var house=HomeRoom.Bounds(g.Plan,g.Floor);
        for(int i=0;i<2;i++)
        {
            var kit=g.Frames[i];
            kit.Store(kit.Prone,Sample.Make(kit.Prone,i));
            foreach(var face in new[]{Greeting.Wink,Greeting.Smile})
            {
                var slot=kit.SeatedSlot(face)!;
                kit.Store(slot,Sample.Make(slot,i));
            }
            g.Drag(i,HomeRoom.Seat(house,2+i));
            g.For(1.4);
        }
        var slots=g.Pets.Select(p=>p.IndoorSeat).ToArray();
        int stretches=0,looks=0;
        for(int k=0;k<90*40;k++)
        {
            g.Tick();
            if(g.Results.Any(r=>r.Action.Extra is {Art:4,Expression:0}))stretches++;
            if(g.Results[0].Action.Pose.Right && !g.Results[1].Action.Pose.Right)looks++;
            foreach(var p in g.Pets)
            {
                var action=g.Results[p.Lane].Action;
                if(!p.GroupSeated || p.IndoorSeat!=slots[p.Lane] || !house.Contains(g.Ink(p.Lane)) ||
                   action.Extra is not {Art:4 or 7,Expression:0 or 1 or 2})
                    throw new Exception("workday awake chair moved, slept or left the room");
            }
        }
        Check(stretches>0 && looks>0,"two awake bench neighbours can stretch and turn to each other");
        var at=g.Positions;
        g.Obstacle=house;
        g.For(9);
        Check(g.Positions.SequenceEqual(at) && g.Pets.All(w=>w.InHome),"direct choices survive a covered house");
        g.Obstacle=Rect.Empty;
        g.Pets[0].Tap(g.Pets[0].X,g.Now);
        g.Tick();
        Check(g.Results[0].Action.Gesture && g.Results[0].Sitting,"a direct bench tap wins");
        g.For(3);
        Check(g.Pets[0].IndoorSeat==slots[0],"the tapped pet returns to its own bench");

        var hidden=Start(1);
        hidden.Plan.Automatic=false;
        hidden.Plan.Choose(DayMode.Rest,null,hidden.Now);
        hidden.Settle();
        Check(hidden.Pets[0].InHome,"automatic work can start from an occupied room");
        hidden.Obstacle=HomeRoom.Bounds(hidden.Plan,hidden.Floor);
        hidden.Plan.Automatic=true;
        hidden.Plan.Choose(DayMode.Work,null,hidden.Now);
        hidden.For(10);
        Check(!hidden.Pets[0].InHome && !hidden.Obstacle.IntersectsWith(hidden.Ink(0)),
            "an unchosen hidden chair does not trap its visitor");
    }

    private static void WindowSeat()
    {
        var g=Start(2);
        var house=HomeRoom.Bounds(g.Plan,g.Floor);
        var chair=HomeRoom.Seat(house,1);
        g.Pets[1].SizePercent=80;
        g.Drag(0,chair);
        g.For(1.1);
        g.Pets[1].X=chair.X-29;
        g.Tick();
        Check(g.Pets[0].InHome && g.Pets[0].IndoorSeat==1 && g.Ink(0).IntersectsWith(g.Ink(1)),
            "an outdoor walker can pass in front of an occupied window seat");
        g.For(6);
        Check(g.Pets[0].InHome && g.Pets[0].IndoorSeat==1 && !g.Pets[1].InHome &&
            !g.Ink(0).IntersectsWith(g.Ink(1)),
            "a free floor spot leaves the occupied low chair visible without moving its visitor");
        g.For(6);
        Check(g.Pets[0].IndoorSeat==1 && !g.Ink(0).IntersectsWith(g.Ink(1)),
            "the low seat stays visible even when the friend later visits a different chair");
        var high=Start(2);
        var upstairs=HomeRoom.Seat(house,5);
        high.Pets[1].Options=high.Pets[1].Options with {Lifestyle=Intensity.Off};
        high.Drag(0,upstairs);
        high.For(1.1);
        high.Pets[1].X=upstairs.X;
        high.For(6);
        Check(high.Pets[0].IndoorSeat==5 && high.Pets[1].X==upstairs.X &&
              !high.Ink(0).IntersectsWith(high.Ink(1)),
            "a high chair leaves the ground underneath it available");
    }

    private static void Doorway()
    {
        var g=Start(3);
        foreach(var p in g.Pets){p.SizePercent=80;p.X=-250-300*p.Lane;}
        g.Plan.Automatic=false;
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.Settle();
        Check(g.Pets.All(p=>p.InHome),"three unpinned visitors start inside");
        // Only one place is available before the obstructing window shrinks.
        // All three see that place while still seated on separate floors.
        g.Obstacle=new Rect(-1660,-60,1660,1020);
        g.Plan.Automatic=true;
        g.Plan.Choose(DayMode.Work,null,g.Now);
        g.For(18);
        Check(g.Pets.Count(p=>!p.InHome)==1 &&
            g.Pets.Any(p=>!p.InHome && g.Ink(p.Lane).Right<=g.Obstacle.Left),
            "one visible place admits just one departure, with no idle stack at the door");
        g.Obstacle=new Rect(-1260,-60,1260,1020);
        g.For(24);
        Check(g.Separate() && g.Pets.All(p=>!p.InHome && g.Ink(p.Lane).Right<=g.Obstacle.Left),
            "other visitors can depart when more clear places open");

        // A place can also disappear during a descent. Even if the final
        // foot position itself is visible, retry only after more room opens.
        var stacked=Start(3);
        Still(stacked);
        foreach(var p in stacked.Pets)
        {
            p.SizePercent=80;
            p.X=-90;
        }
        stacked.Obstacle=new Rect(-1840,-60,1660,1020);
        stacked.For(5);
        Check(stacked.Pets.All(p=>p.X==-90),"a full margin causes no forced displacement");
        stacked.Obstacle=new Rect(-1840,-60,1260,1020);
        stacked.For(1.2);
        Check(stacked.Pets.All(p=>p.X==-90),"briefly wider margins do not scatter seated friends");
        stacked.For(12);
        Check(stacked.Separate() && stacked.Pets.Count(p=>p.X==-90)==1 &&
            stacked.Pets.All(p=>stacked.Ink(p.Lane).Left>=stacked.Obstacle.Right),
            "a lasting overlap clears without displacing the last settled friend");
    }

    private static void Invitations()
    {
        int visits=0;
        for(int seed=80;seed<92;seed++)
        foreach(bool covered in new[]{false,true})
        {
            var g=Start(1,seed);
            g.Pets[0].X=-160;
            // The suspended house can be fully covered while the floor
            // directly below its open door is completely unobstructed.
            g.Plan.SetHomeOffset(new Point(1,.36));
            if(covered)g.Obstacle=HomeRoom.Bounds(g.Plan,g.Floor);
            for(int i=0;i<30*40;i++)
            {
                g.Tick();
                if(!g.Pets[0].InHome)continue;
                if(covered)throw new Exception("workday entered a covered chair above a clear floor");
                visits++;
                break;
            }
        }
        Check(visits is >0 and <12,"open homes are optional and covered chairs stay unclaimed");
    }

    private static (int Legs,int Retraced,int Walkers) SampleActivity(uint idle)
    {
        var g=Start(6);
        g.Idle=idle;
        g.Plan.SetHome(1,false);
        var old=new double[6];
        var moving=new bool[6];
        var visited=new HashSet<int>();
        var stops=Enumerable.Range(0,6).Select(_=>new List<double>()).ToArray();
        for(int i=0;i<6;i++)
        {
            var p=g.Pets[i];
            p.Options=p.Options with {Lifestyle=Intensity.Auto};
            old[i]=p.X=-1700+i*281;
        }
        int legs=0,retraced=0;
        for(int i=0;i<120*40;i++)
        {
            g.Tick();
            int starts=0;
            foreach(var p in g.Pets)
            {
                int j=p.Lane;
                if(Math.Abs(p.X-(-1700+j*281))>Math.Max(115,1.9*p.Route.Radius)+1)
                    throw new Exception("workday drifted out of its first safe neighbourhood");
                bool now=p.X!=old[j];
                if(now && !moving[j])
                {
                    legs++;
                    starts++;
                    visited.Add(j);
                }
                else if(!now && moving[j])
                {
                    var history=stops[j];
                    if(history.Count>=2 && Math.Abs(history[^2]-p.X)<7)retraced++;
                    history.Add(p.X);
                }
                moving[j]=now;
                old[j]=p.X;
            }
            if(starts>1)throw new Exception("workday synchronised departures");
        }
        return (legs,retraced,visited.Count);
    }

    private static void Activity()
    {
        var active=SampleActivity(0);
        var quiet=SampleActivity(40000);
        Console.WriteLine($"WORKDAY 120s six walkers (legs, retraced, walkers) active={active} quiet={quiet}");
        Check(active.Walkers>=4 && active.Legs>quiet.Legs && active.Retraced*4<active.Legs,
            "sustained activity brings more short walks without automatic returns");
    }

    private static void Friendship()
    {
        var g=Start(2);
        g.Plan.SetHome(1,false);
        foreach(var p in g.Pets)
        {
            p.X=-1050+151*p.Lane;
            p.Options=p.Options with {Walking=Intensity.Off,Lifestyle=Intensity.Auto};
        }
        var last=new int[]{-200,-200};
        bool delayed=false;
        for(int k=0;k<120*40;k++)
        {
            bool a=g.Results[0].Sitting,b=g.Results[1].Sitting;
            g.Tick();
            if(a && !g.Results[0].Sitting)last[0]=k;
            if(b && !g.Results[1].Sitting)last[1]=k;
            if(last[0]==k && last[1]==k)throw new Exception("workday simultaneous greetings");
            if(g.Results[0].Action.Pose.Right && !g.Results[1].Action.Pose.Right &&
                !g.Results[0].Sitting && !g.Results[1].Sitting &&
                Math.Abs(last[0]-last[1]) is >=14 and <=32)delayed=true;
        }
        Check(delayed && g.Pets[0].X==-1050 && g.Pets[1].X==-899,
            "even without cached seated faces a friend can turn and answer a beat later");
    }

    private static void Interruption()
    {
        var g=Start(1);
        g.Plan.SetHome(1,false);
        var p=g.Pets[0];
        p.X=-970;
        for(int n=0;n<80*40 && p.Remaining<=35;n++)g.Tick();
        if(p.Remaining<=35)throw new Exception("workday never began a short walk");
        double x=p.X,r=p.Route.Radius+4;
        g.Obstacle=p.FacingRight ? new Rect(x+r,-60,500,1020):new Rect(x-r-500,-60,500,1020);
        g.For(.4);
        Check(p.X==x && p.Remaining==0,"a newly blocked route stops without walking into a window");
        g.Plan.Choose(DayMode.Free,null,g.Now);
        g.For(5);
        Check(!p.GroupSeated && p.X!=x,"ending work releases the local destination");
    }

    // Synthetic cached artwork, real WalkMotion and Transit at 40Hz.
    private static Room Active(bool jump=true,bool breath=true,bool walk=false)
    {
        var g=Start(1,318);
        g.Plan.SetHome(1,false);
        var w=g.Pets[0];
        w.SizePercent=80;
        w.X=-900;
        w.Options=WalkOptions.Default with {Walking=walk ? Intensity.Auto:Intensity.Off,
            Jumping=Intensity.High,Lifestyle=Intensity.High};
        var frames=g.Frames[0];
        foreach(var art in new[]{4,6,10,11})
        foreach(var slot in frames.MotionFrames(art))
        {
            if(art==6 && !jump || art==11 && !breath && slot==frames.MotionFrames(art)[^1])continue;
            frames.Store(slot,Sample.Make(slot));
        }
        return g;
    }

    private static void Hopping()
    {
        var g=Active();
        var w=g.Pets[0];
        var image=g.Frames[0].MotionFrames(6)[0].Frame;
        int takeoffs=0,series=0,recovery=0;
        double start=-10,last=-10,apex=0;
        var heights=new HashSet<int>();
        var gaps=new HashSet<int>();
        bool flying=false;
        for(int t=0;t<160*40;t++)
        {
            g.Tick();
            var r=g.Results[0];
            if(w.X!=-900 || r.Foot.Ground.Id!=0 || r.Action.Extra?.Art==10 ||
                w.Booking!=null || r.Foot.Flying && (r.Foot.Mode!=TravelMode.Skip ||
                r.Picture(image)?.Art!=6 || !r.AirFrame || r.Sitting))
                throw new Exception("workday hop changed support, body or floor position");
            if(r.Foot.Flying)
            {
                if(!flying)
                {
                    if(takeoffs>0)gaps.Add((int)Math.Round((g.Now-start)*40));
                    takeoffs++;
                    start=g.Now;
                    apex=0;
                }
                last=g.Now;
                apex=Math.Max(apex,r.Foot.Ground.Y-r.Foot.Y);
            }
            else if(flying)
            {
                if(apex<24 || apex>56 || r.Foot.Y!=r.Foot.Ground.Y)
                    throw new Exception("workday hop did not make a low arc back to the same floor");
                heights.Add((int)Math.Round(apex));
            }
            if(r.Action.Extra?.Art==11)
            {
                if(g.Now-last>.8 || takeoffs<2)throw new Exception("workday breath without recent exertion");
                recovery++;
            }
            if(takeoffs>0 && g.Now-last>1.2)
            {
                if(takeoffs is <2 or >3)throw new Exception($"workday unexpected jump series of {takeoffs}");
                series++;
                takeoffs=0;
            }
            flying=r.Foot.Flying;
        }
        Console.WriteLine($"WORKDAY still feet 160s series={series}, heights={heights.Count}, rhythms={gaps.Count}, breath={recovery/40.0:F1}s");
        Check(series>=2 && heights.Count>1 && gaps.Count>1 && recovery>0,
            "short varied A06 series land in place and only then pause for breath");
    }

    private static void InterruptHops()
    {
        // The floor pose fits, but a ceiling intersects the arc.
        var ceiling=new Rect(-1030,750,260,64);
        foreach(var reason in new[]{"ceiling","option","life","tap","mode"})
        {
            var g=Active();
            var w=g.Pets[0];
            for(int t=0;t<80*40 && !g.Results[0].Foot.Flying;t++)g.Tick();
            if(!g.Results[0].Foot.Flying)throw new Exception("workday missing first jump");
            switch(reason)
            {
                case "ceiling": g.Obstacle=ceiling;break;
                case "option": w.Options=w.Options with {Jumping=Intensity.Off};break;
                case "life": w.Options=w.Options with {Lifestyle=Intensity.Off};break;
                case "tap": w.Tap(w.X,g.Now);break;
                case "mode": g.Plan.Automatic=false;break;
            }
            bool landed=false,tapped=false;
            for(int t=0;t<80;t++)
            {
                g.Tick();
                var result=g.Results[0];
                if(landed && result.Foot.Flying || result.Foot.Ground.Id!=0)
                    throw new Exception("workday another launch after "+reason);
                if(!result.Foot.Flying)landed=true;
                if(landed && result.Action.Gesture)tapped=true;
            }
            Check(landed && (reason!="tap" || tapped),"stop a series after "+reason);
        }
        foreach(var reason in new[]{"ceiling","uncached","partial","option","life"})
        {
            var g=Active(reason!="uncached",reason!="partial");
            var w=g.Pets[0];
            if(reason=="ceiling")g.Obstacle=ceiling;
            if(reason=="option")w.Options=w.Options with {Jumping=Intensity.Off};
            if(reason=="life")w.Options=w.Options with {Lifestyle=Intensity.Off};
            bool jumped=false;
            for(int t=0;t<80*40;t++)
            {
                g.Tick();
                var r=g.Results[0];
                jumped|=r.Foot.Flying;
                if(r.Action.Extra?.Art is 10 or 11 || w.X!=-900 || w.InHome)
                    throw new Exception("workday invalid gesture or displacement with "+reason);
            }
            Check(jumped==(reason=="partial"),"honour artwork, space and options before launch with "+reason);
        }
    }

    private static void MidHopModeChange()
    {
        var g=Active(walk:true);
        for(int t=0;t<160*40;t++)
        {
            g.Tick();
            var launch=g.Results[0];
            if(launch.Foot.Mode!=TravelMode.Skip || launch.Foot.Ms>50 || launch.Action.Pose.Right)continue;
            g.Plan.Choose(DayMode.Free,null,g.Now);
            for(int i=0;i<40;i++)
            {
                g.Tick();
                var current=g.Results[0];
                if(current.Action.Pose.Right || current.Foot.X!=launch.Foot.X)
                    throw new Exception("an in-place jump turned or moved when leaving work");
                if(current.Foot.Mode!=TravelMode.Land)continue;
                Check(true,"switching modes during a left-facing hop keeps the heading through landing");
                return;
            }
            throw new Exception("the interrupted work hop never landed");
        }
        throw new Exception("the fixture never started a left-facing work hop");
    }

    private static void WorkRhythm()
    {
        static (int Travel,int Face,int Recovery) Measure(int period)
        {
            var g=Active(walk:true);
            var p=g.Pets[0];
            p.Options=WalkOptions.Default;
            int travel=0,face=0,recovery=0;
            double lastMove=-10;
            for(int t=0;t<160*40;t++)
            {
                g.Idle=period==0 ? 40_000u:(uint)((t%(period*40))*25);
                double previous=p.X;
                g.Tick();
                var r=g.Results[0];
                if(r.Foot.Flying || previous!=p.X)
                {
                    travel++;
                    lastMove=g.Now;
                }
                if(r.Action.Extra?.Expression>0)face++;
                if(r.Action.Extra?.Art==10)throw new Exception("workday used recovery A10");
                if(r.Action.Extra?.Art==11)
                {
                    if(g.Now-lastMove>.8)throw new Exception("workday lingering breath");
                    recovery++;
                }
            }
            return (travel,face,recovery);
        }
        var active=Measure(1);
        var regular=Measure(5);
        var still=Measure(0);
        Console.WriteLine($"WORKDAY 160s motion frames (travel,face,breath) active={active} regular={regular} still={still}");
        Check(active.Travel>regular.Travel && regular.Travel>still.Travel &&
            active.Travel>active.Face && active.Recovery>0,
            "frequent input shows more physical motion than expressions or quiet use");
    }

    // No elbow room for a step or for the long prone pose. Keep the
    // same upright footprint, never start a gesture on an incomplete clip.
    private static void TightStretch()
    {
        foreach(bool complete in new[]{true,false})
        {
            var g=Active(walk:true,breath:complete);
            var w=g.Pets[0];
            w.Options=w.Options with {Jumping=Intensity.Off};
            double left=g.Floor.Work.Left;
            w.X=left+73;
            g.Obstacle=new Rect(left+146,-60,g.Floor.Work.Width-146,1020);
            int seated=0,upright=0,show=0,rises=0,lastStretch=-1,previousStart=-1000;
            var durations=new HashSet<int>();
            for(int i=0;i<100*40;i++)
            {
                g.Tick();
                var r=g.Results[0];
                if(r.Foot.Flying || w.X!=left+73 || g.Ink(0).IntersectsWith(g.Obstacle) ||
                   r.Action.Extra?.Art is 4 or 10)
                    throw new Exception("workday tight pose changed position, clipped, or ignored a disabled jump");
                if(r.Sitting)seated=i;
                if(r.Action.Extra?.Art==11)
                {
                    if(show==0)
                    {
                        if(i-previousStart<11*40)
                            throw new Exception("workday repeated a tight stretch too soon");
                        previousStart=i;
                    }
                    show++;
                    if(upright==0 || i-seated>36 || show>26)
                        throw new Exception("workday tight stretch needs a short standing transition");
                }
                else
                {
                    if(show>0)
                    {
                        if(r.Sitting || show<17 || rises-lastStretch<2)
                            throw new Exception("workday interrupted or repeated tight stretch");
                        lastStretch=rises;
                        durations.Add(show);
                    }
                    show=0;
                    if(!r.Sitting && upright==0)rises++;
                    upright=r.Sitting ? 0:upright+1;
                }
            }
            Console.WriteLine($"WORKDAY tight complete={complete} rises={rises} durations={string.Join(",",durations)}");
            Check(complete ? durations.Count>1:durations.Count==0,
                "only a complete A11 sequence can follow a tight rise, complete="+complete);
        }
    }
}
