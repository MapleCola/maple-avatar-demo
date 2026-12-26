using System.Windows;
using Room=Avatar.GroupRestChecks.Room;

namespace Avatar;

internal static class IndividualRestChecks
{
    public static void Run()
    {
        QuietFloor();
        Door();
        LastBench();
        CachedNod();
        HiddenFloor();
        NarrowMargin();
        WideMargin();
        SharedOrigin();
        NearbyGap();
        KeepNap();
        Direct();
        Sleep();
    }

    private static void QuietFloor()
    {
        var g=new Room(6);
        g.Plan.Automatic=true;
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.SetHome(-1,false);
        var positions=g.Positions;
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.For(15);
        Checks.Check(g.Pets.All(p=>p.GroupSeated && !p.InHome) && g.Separate() &&
            g.Positions.SequenceEqual(positions) && g.Space.Encounters==0,
            "resting starts from the six safe places, without a gathering walk or new greeting");
        g.Plan.SetHome(1,true);
        g.For(30);
        Checks.Check(g.Pets.All(p=>p.GroupSeated && !p.InHome) && g.Positions.SequenceEqual(positions),
            "showing the house leaves the six outdoor sleepers where they settled");
    }

    private static Room Walking(double start,double goal)
    {
        var g=new Room(1);
        g.Plan.Automatic=true;
        g.Plan.HomeScreen=g.Floor.Work;
        var w=g.Pets[0];
        w.NewPath();
        w.Place(w.Route,start,false);
        w.Aim(goal);
        g.Tick();
        if(g.Results[0].Action.Pose.Index<3 || w.Remaining<=0 || w.FacingRight!=(goal>start))
            throw new Exception($"test walker did not start {start} to {goal}");
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        return g;
    }

    private static void Door()
    {
        foreach(var (start,target,obstacle,expected) in new[]{
            (-338d,-150d,"none",true),(-338d,-150d,"covered",false),
            (-338d,-150d,"unknown",false),(-338d,-150d,"moved",false),
            (-255d,-550d,"none",false),(-1210d,-150d,"none",false)})
        {
            var g=Walking(start,target);
            var w=g.Pets[0];
            double x=w.X;
            var house=HomeRoom.Bounds(g.Plan,g.Floor);
            if(obstacle=="covered")g.Obstacle=house;
            if(obstacle=="unknown")g.Inventory=false;
            if(obstacle=="moved")g.Plan.SetHome(-1,true);
            g.For(15);
            if(w.InHome!=expected || !w.GroupSeated || w.Approach.HasValue)
                throw new Exception($"unexpected automatic return {start}/{target} {obstacle} {x} to {w.X}");
            if(obstacle=="none" && !expected &&
                (!(Math.Abs(w.X-x) is >0 and <45) || Math.Sign(w.X-x)!=Math.Sign(target-start)))
                throw new Exception("a walker turned or continued to the original far destination");
            x=w.X;
            g.Obstacle=Rect.Empty;
            g.Inventory=true;
            g.Plan.SetHome(1,true);
            g.For(15);
            Checks.Check(w.InHome==expected && w.GroupSeated && x==w.X,
                $"rest only enters a visible doorstep on the same step {start} to {target} {obstacle}");
        }
    }

    private static void LastBench()
    {
        foreach(bool blocked in new[]{true,false})
        {
            var g=new Room(6);
            g.Plan.Automatic=true;
            g.Plan.HomeScreen=g.Floor.Work;
            var house=HomeRoom.Bounds(g.Plan,g.Floor);
            for(int i=0;i<5;i++)
            {
                var seat=HomeRoom.Seat(house,i);
                g.Drag(i,seat);
            }
            g.For(2);
            var w=g.Pets[5];
            w.NewPath();
            w.Place(w.Route,-338,false);
            w.Aim(-150);
            g.Tick();
            if(g.Results[5].Action.Pose.Index<3 || !w.FacingRight || w.Remaining<=0)
                throw new Exception("sixth friend could not take the last step");
            if(blocked)g.Obstacle=HomeRoom.Zone(house,5);
            g.Plan.Choose(DayMode.Rest,null,g.Now);
            g.For(10);
            g.Obstacle=Rect.Empty;
            g.For(8);
            Checks.Check(g.Pets.Take(5).All(p=>p.IndoorSeat==p.Lane && p.GroupSeated) &&
                w.GroupSeated && w.IndoorSeat==(blocked ? -1:5),
                $"the very last bench must be exposed at entry, with no later retry, blocked={blocked}");
        }
    }

    private static void CachedNod()
    {
        foreach(bool faces in new[]{true,false})
        {
            int seen=0;
            for(int seed=74;seed<78;seed++)
            {
                var g=new Room(6,seed:seed);
                g.Plan.Automatic=true;
                g.Plan.SetAppearance(100,faces);
                foreach(var kit in g.Frames)
                    while(kit.NextReaction() is {} slot)slot.Frame=Sample.Make(slot);
                g.Plan.Choose(DayMode.Rest,null,g.Now);
                int[] nods=new int[6];
                for(int i=0;i<80;i++)
                {
                    g.Tick();
                    foreach(var w in g.Pets)
                    {
                        var result=g.Results[w.Lane];
                        if(result.Action.Extra is not {Art:0,Expression:8})continue;
                        if(result.Sitting || w.GroupSeated || w.RestSleeping)throw new Exception("standing nod lost its anchor");
                        nods[w.Lane]++;
                    }
                }
                if(nods.Any(n=>n!=0 && (n<32 || n>60)))throw new Exception("unbounded nod");
                seen+=nods.Count(n=>n>0);
            }
            Checks.Check(faces ? seen>0 && seen<24:seen==0,
                $"only some friends use an existing standing expression before sitting, faces={faces}");
        }
    }

    private static void HiddenFloor()
    {
        var g=new Room(1);
        g.Plan.Automatic=true;
        g.Plan.SetHome(1,false);
        g.Pets[0].X=-1100;
        g.Obstacle=new Rect(-1300,100,400,860);
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.For(10);
        var w=g.Pets[0];
        Checks.Check(w.GroupSeated && !g.Ink(0).IntersectsWith(g.Obstacle) && Math.Abs(w.X+1100)<400,
            "a covered body walks out to a nearby visible resting place");
        double x=w.X;
        g.Obstacle=g.Floor.Work;
        w.PassingBehind=true;
        g.For(4);
        Checks.Check(w.GroupSeated && x==w.X,"no exposed floor means no extra journey under a full cover");
    }

    private static void NarrowMargin()
    {
        var g=new Room(6,1512,monitorHeight:982);
        g.Plan.Automatic=true;
        g.Plan.HomeScreen=g.Floor.Work;
        g.Obstacle=new Rect(g.Floor.Work.Left+218,g.Floor.Work.Top+10,1179,g.Floor.Work.Height-12);
        foreach(var w in g.Pets)
        {
            w.SizePercent=80;
            w.Options=w.Options with {Walking=Intensity.Off};
            w.X=g.Floor.Work.Left+78+233*w.Lane;
        }
        g.Tick();
        foreach(var w in g.Pets)w.Options=w.Options with {Walking=Intensity.High};
        var x=g.Positions;
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.For(15);
        Checks.Check(g.Pets.All(w=>w.GroupSeated && !w.InHome) && g.Separate() &&
            g.Pets[0].X==x[0] && g.Pets.Count(w=>w.X<g.Obstacle.Left)==1,
            "the single visible margin does not draw all six friends through the window");
    }

    private static Room ReadyFloor(double[] starts)
    {
        var g=new Room(starts.Length,1920,monitorHeight:1080);
        g.Plan.Automatic=true;
        g.Plan.HomeScreen=g.Floor.Work;
        foreach(var w in g.Pets)
        {
            w.SizePercent=80;
            w.Options=w.Options with {Walking=Intensity.Off};
            var f=g.Frames[w.Lane];
            f.Store(f.Prone,Sample.Make(f.Prone,w.Lane));
            foreach(var e in f.ProneEyes)f.Store(e,Sample.Make(e,w.Lane));
        }
        g.Tick();
        foreach(var w in g.Pets)
        {
            w.Options=w.Options with {Walking=Intensity.High};
            w.X=g.Floor.Work.Left+starts[w.Lane];
        }
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        return g;
    }

    private static void WideMargin()
    {
        var g=ReadyFloor([1840,1488,1136,784,432,80]);
        var work=g.Floor.Work;
        g.Obstacle=new Rect(work.Left+500,work.Top+54,880,work.Height-54);
        g.For(12);
        Checks.Check(g.Separate() && g.Pets.All(p=>p.GroupSeated && !p.InHome &&
            g.Floor.Monitor.Contains(g.Ink(p.Lane)) && !g.Obstacle.IntersectsWith(g.Ink(p.Lane))),
            "a covered newcomer finds the open gap between friends beyond a short step");
        var w=g.Pets[2];
        double x=w.X;
        var pose=g.Results[2].Action.Extra;
        g.Obstacle=g.Ink(2);
        for(int i=0;i<240;i++){w.PassingBehind=true;g.Tick();}
        Checks.Check(w.X==x && w.RestSleeping && g.Results[2].Action.Extra==pose,
            "a new cover does not wake or move someone already asleep");
    }

    private static void SharedOrigin()
    {
        var g=ReadyFloor([960,960,960,960,960,960]);
        g.For(12);
        Checks.Check(g.Separate() && g.Pets.All(p=>p.GroupSeated && !p.InHome),
            "friends finishing a crossing can pass and take separate resting places");
    }

    private static void NearbyGap()
    {
        // This room steps in reverse, so a farther friend sees the opening
        // before the one just inside the window on the other side.
        var g=ReadyFloor([80,432,784,1136,1488,1840]);
        var work=g.Floor.Work;
        g.Obstacle=new Rect(work.Left+344,work.Top+36,1393,work.Height-36);
        g.For(15);
        Checks.Check(g.Separate() && !g.Ink(1).IntersectsWith(g.Obstacle) &&
            g.Pets.All(w=>w.GroupSeated && w.Walked<200),
            "a nearby gap is not claimed from across the display by an earlier callback");
    }

    private static void KeepNap()
    {
        var g=new Room(1);
        g.Plan.Automatic=true;
        var kit=g.Frames[0];
        kit.Store(kit.Prone,Sample.Make(kit.Prone));
        foreach(var e in kit.ProneEyes)kit.Store(e,Sample.Make(e));
        g.Idle=UserPace.DozeAfter;
        g.For(1.5);
        var before=g.Results[0];
        if(!before.Sitting || before.Action.Extra?.Expression!=6)throw new Exception("no prior dozing pose");
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.Tick();
        Checks.Check(g.Pets[0].RestSleeping && g.Results[0].Action.Extra==before.Action.Extra &&
            g.Results[0].Foot.X==before.Foot.X && g.Results[0].Sitting,
            "a seated doze stays seated with the same closed eyes when rest is selected");
    }

    private static void Direct()
    {
        var g=new Room(2);
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.Automatic=true;
        var house=HomeRoom.Bounds(g.Plan,g.Floor);
        var seat=HomeRoom.Seat(house,5);
        g.Drag(0,seat);
        g.For(.225);
        double x=g.Pets[1].X;
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.For(8);
        Checks.Check(g.Pets[0].IndoorSeat==5 && g.Pets[0].GroupSeated &&
            !g.Pets[1].InHome && g.Pets[1].GroupSeated && Math.Abs(x-g.Pets[1].X)<45,
            "an indoor placement finishes beside an independent outdoor friend");
        g.Plan.SetHome(1,false);
        g.Tick();
        if(!g.Pets[0].InHome || g.Pets[0].GroupSeated)throw new Exception("a lost house skipped the descent");
        g.For(5);
        g.Plan.SetHome(1,true);
        g.For(8);
        Checks.Check(g.Pets.All(w=>!w.InHome && w.GroupSeated),"a lost room releases its guest and stays optional");
        g.Drag(0,new Point(-990,330));
        g.Tick();
        if(!g.Results[0].Foot.Flying || g.Pets[0].GroupSeated)throw new Exception("a held pet sat before landing");
        g.For(8);
        Checks.Check(!g.Pets[0].InHome && g.Pets[0].GroupSeated && Math.Abs(g.Pets[0].X+990)<120,
            "a direct outdoor drop lands before resting and does not trigger a visit");
    }

    private static void Sleep()
    {
        var g=new Room(6);
        g.Plan.Automatic=true;
        foreach(var f in g.Frames)
        {
            f.Store(f.Prone,Sample.Make(f.Prone));
            foreach(var e in f.ProneEyes)f.Store(e,Sample.Make(e));
        }
        g.Plan.Choose(DayMode.Rest,null,g.Now);
        g.For(2);
        Checks.Check(g.Pets.All(w=>!w.RestSleeping),"rest is not itself evidence of sleep");
        g.For(6);
        var x=g.Positions;
        var pictures=g.Results.Select(r=>r.Action.Extra).ToArray();
        if(!g.Pets.All(w=>w.RestSleeping) || pictures.Any(f=>f is not {Expression:6}))
            throw new Exception("closed eyes must match sleeping state");
        g.Plan.SetHome(-1,false);
        g.Tick();
        g.Plan.SetHome(1,true);
        g.Tick();
        Checks.Check(x.SequenceEqual(g.Positions) && g.Results.Select(r=>r.Action.Extra).SequenceEqual(pictures) &&
            g.Pets.All(w=>w.RestSleeping),"house visibility preserves every outdoor posture and closed eyelid");
        g.Pets[0].Tap(g.Pets[0].X,g.Now);
        g.Tick();
        Checks.Check(!g.Pets[0].RestSleeping && g.Results[0].Action.Gesture,
            "a tap immediately wakes a sleeping outdoor friend");
        g.Plan.Choose(DayMode.Free,null,g.Now);
        g.For(6);
        Checks.Check(g.Pets.All(w=>!w.RestSleeping && !w.GroupSeated) && !x.SequenceEqual(g.Positions),
            "leaving rest releases all seats and resumes ordinary walking");
    }
}
