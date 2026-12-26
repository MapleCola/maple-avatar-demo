using System.Windows;
using Room=Avatar.GroupRestChecks.Room;

namespace Avatar;

internal static class HouseVisitChecks
{
    private static void Check(bool ok,string label)=>Checks.Check(ok,"home visits "+label);
    public static void Run()
    {
        BossThreshold();
        Destinations();
        Direct();
        TappedDescent();
        WayOut();
        SuspendedExit();
        AliasCheck();
        RopeTouch();
        ChangedRoute();
        Visits();
        PassingGuest();
        SeatRecovery();
        Interruptions();
        Departures();
        SeparateDepartures();
        Porch();
        VoluntaryRest();
    }

    private static Room Home(int count=1,int width=1840,int seed=74)
    {
        var g=new Room(count,width,seed:seed);
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.Automatic=true;
        return g;
    }

    private static void BossThreshold()
    {
        foreach(int count in new[]{2,6})
        {
            var g=Home(count,1920);
            var target=g.Video(400,670);
            g.HasWindowInventory=true;
            g.Obstacle=target.Frame;
            g.Plan.SetHome(-1,true);
            g.Plan.SetHomeOffset(new Point(0,0));
            foreach(var p in g.Pets)p.SizePercent=80;
            g.Tick();
            var house=HomeRoom.Bounds(g.Plan,g.Floor);
            for(int i=0;i<count;i++)
            {
                var foot=HomeRoom.Seat(house,6-count+i);
                g.Drag(i,foot);
                g.Tick();
            }
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.For(2);
            Check(g.Pets.All(p=>p.InHome && p.GroupSeated),"all guests start inside");
            g.Plan.Choose(DayMode.Free,null,g.Now);
            g.For(.125);
            g.Plan.Choose(DayMode.Boss,target,g.Now);
            int same=0;
            var a=g.Pets[^2];
            var b=g.Pets[^1];
            for(int i=0;i<40*8;i++)
            {
                double x=a.X,y=b.X;
                g.Tick();
                if(a.VisibleOnPath && b.VisibleOnPath && x==a.X && y==b.X &&
                    Math.Abs(x-y)<2 && !a.InHome && !b.InHome)
                {
                    if(++same>=80)throw new Exception($"stationary boss guests at {x:F1}/{y:F1}, count={count}");
                }
                else same=0;
            }
            Check(g.Pets.All(p=>!p.InHome) && g.Plan.Protects(target.Target),
                $"boss guests leave the house without standing on top of each other, count={count}");
        }
    }

    private static void Destinations()
    {
        int seats=0,poses=0;
        for(int seed=70;seed<94;seed++)
        {
            var g=Home(seed:seed);
            var kit=g.Frames[0];
            kit.Store(kit.Prone,Sample.Make(kit.Prone));
            // Exercise every bench and pose in the manual room queue.
            g.Plan.Automatic=false;
            g.Plan.SetHome(-1,true);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.Settle();
            var w=g.Pets[0];
            int seat=w.IndoorSeat;
            var art=g.Results[0].Action.Extra;
            if(seat<0 || art is not {Art:4 or 7,Expression:0})
                throw new Exception("working pose is not awake");
            seats|=1<<seat;
            poses|=1<<art.Art;
            g.Plan.SetHome(1,true);
            g.Plan.SetHomeOffset(new Point(.51,.77));
            g.Plan.SetAppearance(seed%2==0 ? 65:180,false);
            g.For(1);
            if(w.IndoorSeat!=seat || g.Results[0].Action.Extra!=art || !w.GroupSeated)
                throw new Exception("moving the room changed the chosen position");
        }
        Check(seats==63 && poses==((1<<4)|(1<<7)),"all six positions and both awake poses across seeded work visits");
        var cold=Home();
        cold.Plan.Automatic=false;
        cold.Plan.Choose(DayMode.Work,null,cold.Now);
        cold.Settle();
        var frames=cold.Frames[0];
        frames.Store(frames.Prone,Sample.Make(frames.Prone));
        cold.For(1);
        Check(cold.Results[0].Action.Extra==frames.Sitting && frames.ProneEyes.All(e=>e.Pending),
            "late artwork never rerolls the work pose or requests sleeping eyes");
    }

    private static void Direct()
    {
        var g=Home(3);
        var house=HomeRoom.Bounds(g.Plan,g.Floor);
        Point At(int x,int y)=>new(house.Left+x,house.Top+y);
        g.Drag(0,At(66,222));
        g.Drag(1,At(154,222));
        g.For(2);
        Check(g.Pets[0].IndoorSeat==2 && g.Pets[1].IndoorSeat==3 && g.Separate(),
            "the outer deck picks a nearby seat and an occupied seat redirects without displacing anyone");
        g.Drag(0,HomeRoom.Seat(house,5));
        g.For(2);
        Check(g.Pets[0].IndoorSeat==5 && g.Pets[0].GroupSeated && g.Pets[1].IndoorSeat==3,
            "an indoor pet can be reseated while a neighbour keeps its chair");
        g.Drag(2,At(154,222));
        g.For(2);
        Check(g.Pets[2].IndoorSeat==2 && g.Pets[2].GroupSeated,"a moved pet immediately releases its former seat");
        g.Drag(0,HomeRoom.Seat(house,5),cancel:true);
        g.For(.5);
        Check(!g.Pets[0].InHome && !g.Space.Moving,"a cancelled drag over the room cannot claim a seat");
        var solo=Home();
        solo.Drag(0,At(1,1));
        Check(!solo.Pets[0].InHome,"a transparent roof corner is not a drop target");
        solo.For(2);
        solo.Obstacle=new Rect(At(64,220).X,At(64,220).Y,6,6);
        solo.Drag(0,At(66,222));
        Check(!solo.Pets[0].InHome,"a covered deck does not redirect to a visible chair");
        solo.For(2);
        solo.Obstacle=HomeRoom.Zone(house,2);
        solo.Drag(0,At(66,222));
        Check(solo.Pets[0].InHome && solo.Pets[0].IndoorSeat!=2,"a clear deck skips a covered neighbour");
        foreach(var mode in new[]{DayMode.Game,DayMode.Video,DayMode.Hunt,DayMode.Boss})
        {
            var busy=Home();
            busy.Plan.Choose(mode,busy.Video(200,900),busy.Now);
            busy.Drag(0,HomeRoom.Seat(house,5));
            if(busy.Pets[0].InHome || busy.Plan.Mode!=mode)
                throw new Exception("drop replaced window activity "+mode);
        }
        Check(true,"game, video, boss and hunt take precedence over a house drop");
    }

    private static void TappedDescent()
    {
        var g=Home();
        var p=g.Pets[0];
        var room=HomeRoom.Bounds(g.Plan,g.Floor);
        g.Drag(0,HomeRoom.Seat(room,5));
        g.For(2);
        Check(p.GroupSeated && p.IndoorSeat==5,"tap test starts on the upper right bench");
        for(int i=0;i<40*12 && g.Results[0].Foot.Y<=room.Top+138;i++)g.Tick();
        var foot=g.Results[0].Foot;
        Check(p.InHome && foot.Y>room.Top+138 && foot.Y<room.Top+222,"tap catches a real descent");
        g.Drag(0,new Point(foot.X,foot.Y),tap:true);
        foreach(bool resize in new[]{false,true})
        {
            if(resize)g.Plan.SetAppearance(180,false);
            else g.Plan.SetHomeOffset(new Point(.32,.25));
            g.Tick();
            var next=HomeRoom.Bounds(g.Plan,g.Floor);
            var held=g.Results[0].Foot;
            Check(p.Touching && p.InHome && p.IndoorSeat==5 &&
                Math.Abs(held.X-next.Left-(foot.X-room.Left)*next.Width/room.Width)<.01 &&
                Math.Abs(held.Y-next.Top-(foot.Y-room.Top)*next.Height/room.Height)<.01,
                "a tapped walker keeps the same point inside the "+(resize ? "resized":"moved")+" house");
        }
        for(int i=0;i<40*10 && p.InHome;i++)g.Tick();
        Check(!p.InHome && p.IndoorSeat==-1 && g.Results[0].Foot.Y==g.Floor.Work.Bottom,
            "the interrupted descent releases the seat and reaches the floor");
    }

    private static void WayOut()
    {
        foreach(int side in new[]{-1,1})
        foreach(int percent in new[]{65,100,180})
        foreach(int seat in new[]{0,1,2,3,4,5})
        {
            var g=Home();
            g.Plan.SetHome(side,true);
            g.Plan.SetAppearance(percent,false);
            g.Plan.SetHomeOffset(new Point(side<0 ? .3:.7,.6));
            var p=g.Pets[0];
            var kit=g.Frames[0];
            foreach(int art in new[]{6,8})
                foreach(var slot in kit.MotionFrames(art))kit.Store(slot,Sample.Make(slot));
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            var bench=HomeRoom.Seat(room,seat);
            g.Drag(0,bench);
            g.For(2);
            if(!p.GroupSeated || p.IndoorSeat!=seat)throw new Exception("wrong starting bench");
            int rails=0,grips=0;
            bool walked=false,edge=false,air=false;
            for(int i=0;i<17*40 && p.InHome;i++)
            {
                g.Tick();
                if(!p.InHome)break;
                var f=g.Results[0];
                double x=(f.Foot.X-room.Left)*336/room.Width;
                double y=(f.Foot.Y-room.Top)*360/room.Height;
                if(y is >138 and <202 || y is >242 and <306)
                {
                    bool top=y<222;
                    double mid=top ? 268+(y-118)*14/104 : 64-(y-222)*12/104;
                    if(Math.Abs(x-mid)>3 || f.Action.Extra?.Art!=8)
                        throw new Exception($"off painted rail at x={x:F1}, y={y:F1}, art={f.Action.Extra?.Art}");
                    rails|=top ? 2:1;
                    grips|=f.Action.Extra==kit.MotionFrames(8)[0].Frame ? 1:2;
                }
                if(f.Action.Pose.Index>=3 && f.Action.Extra==null && Math.Abs(y-(326-seat/2*104))<.5)walked=true;
                if(Math.Abs(y-326)<.5 && (side<0 ? x>295:x<41))edge=true;
                if(edge && f.Action.Extra?.Art==6 && y>=300)air=true;
            }
            Check(walked && edge && air && rails==(1<<(seat/2))-1 && (rails==0 || grips==3) &&
                !p.InHome && p.IndoorSeat==-1 && g.Results[0].Foot.Y==g.Floor.Work.Bottom,
                $"bench {seat}, {side}/{percent}% uses the painted route and lands");
        }
    }

    private static void ChangedRoute()
    {
        foreach(int side in new[]{-1,1})
        foreach(string change in new[]{"move","stop","hide","no-jump","no-rail","missing"})
        {
            var g=Home();
            var p=g.Pets[0];
            g.Plan.SetHome(side,true);
            g.Plan.SetHomeOffset(new Point(side<0 ? .01:.99,.72));
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            var kit=g.Frames[0];
            if(change!="missing")
                foreach(int art in new[]{6,8})
                    foreach(var slot in kit.MotionFrames(art))kit.Store(slot,Sample.Make(slot));
            p.Options=p.Options with {
                Climbing=change=="no-rail" ? Intensity.Off:Intensity.Normal,
                Jumping=change=="no-jump" ? Intensity.Off:Intensity.Normal
            };
            g.Drag(0,HomeRoom.Seat(room,5));
            g.For(2);
            if(!p.GroupSeated)throw new Exception("no starting seat");
            g.Plan.Choose(DayMode.Game,g.Video(800,220),g.Now);
            bool changed=false,onSill=false,air=false,rail=false;
            double handX=0;
            for(int i=0;i<5*40 && p.InHome;i++)
            {
                g.Tick();
                var r=g.Results[0];
                double x=r.Foot.X-room.Left,y=r.Foot.Y-room.Top;
                if(changed && change=="stop" && (Math.Abs(r.Foot.X-handX)>1 ||
                    p.InHome && r.Action.Pose.Index>=3))throw new Exception("kept walking after walking disabled");
                if(!changed)
                {
                    if(change=="move" && Math.Abs(y-326)<1)
                    {
                        g.Plan.SetHomeOffset(new Point(side<0 ? .99:.01,.72));
                        room=HomeRoom.Bounds(g.Plan,g.Floor);
                        changed=true;
                        continue;
                    }
                    if(change=="stop" && x>225)
                    {
                        handX=r.Foot.X;
                        p.Options=p.Options with {Walking=Intensity.Off};
                        changed=true;
                    }
                    if(change=="hide" && y>152)
                    {
                        g.Plan.SetHome(side,false);
                        changed=true;
                    }
                }
                if(changed && change=="move" && Math.Abs(y-326)<1 && Math.Abs(x-(side<0 ? 32:304))<=1)
                    onSill=true;
                if(r.Action.Extra?.Art==6)air=true;
                if(r.Action.Extra?.Art==8)rail=true;
            }
            bool correct=change switch
            {
                "move"=>changed && onSill,
                "stop" or "hide"=>changed,
                "no-jump"=>rail && !air,
                "no-rail"=>air && !rail,
                _=>!air && !rail
            };
            Check(correct && !p.InHome && p.IndoorSeat==-1 && g.Results[0].Foot.Y==g.Floor.Work.Bottom,
                $"safe exit after {change}, side {side}");
        }
    }

    private static void SuspendedExit()
    {
        foreach(int side in new[]{-1,1})
        foreach(string change in new[]{"rope","low","off","missing","resize","move","hide","interrupt","switch","grab"})
        {
            var g=Home();
            var p=g.Pets[0];
            g.Plan.SetHome(side,true);
            g.Plan.SetHomeOffset(new Point(side<0 ? .31:.69,change=="low" ? .86:.23));
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            var kit=g.Frames[0];
            foreach(int art in new[]{6,8,9})
                if(art!=9 || change!="missing")
                    foreach(var slot in kit.MotionFrames(art))kit.Store(slot,Sample.Make(slot));
            if(change=="off")p.Options=p.Options with {Climbing=Intensity.Off};
            g.Drag(0,HomeRoom.Seat(room,1));
            g.For(2);
            if(!p.GroupSeated)throw new Exception("missing suspended bench");
            bool expected=change is not ("low" or "off" or "missing");
            int hands=0,ticks=0;
            double last=0;
            bool interrupted=false;
            for(int i=0;i<18*40 && p.InHome;i++)
            {
                g.Tick();
                var r=g.Results[0];
                if(p.Rail!=null || p.Booking!=null || p.Rails.Active)throw new Exception("indoor rope claimed an outside window");
                if(r.Action.Extra?.Art!=9)
                {
                    if(r.Climbing!=null)throw new Exception("guide without its grip");
                    continue;
                }
                if(interrupted || !expected || r.Climbing is not {Route.Rope:true} c)
                    throw new Exception("orphan indoor grip");
                var draw=g.Drawing(0);
                var box=GuideLayout.View(c,draw.Box,g.Floor.Work,r.Path.Scale);
                var plan=GuideLayout.Plan(c,box,r.Path.Scale);
                double x=side<0 ? room.Right-32:room.Left+32;
                if(Math.Abs(r.Foot.X-x)>.01 || r.Foot.Y<=last || !p.InHome || p.IndoorSeat!=1 ||
                    plan is not {Rope:true} line || Math.Abs(box.Left+line.X*r.Path.Scale-x)>.01 ||
                    !g.Floor.Work.Contains(box) || DirectDrag.Hits(draw,new Point(x,g.Floor.Work.Bottom-60),r.Path.Scale,false,new int[1]) && ticks<3)
                    throw new Exception("rope contact, guide or hit region");
                last=r.Foot.Y;
                hands|=r.Action.Extra==kit.MotionFrames(9)[0].Frame ? 1:2;
                if(++ticks!=16 || change=="rope")continue;
                interrupted=true;
                switch(change)
                {
                    case "resize":g.Plan.SetAppearance(180,false);break;
                    case "move":g.Plan.SetHomeOffset(new Point(.9,.8));break;
                    case "hide":g.Plan.SetHome(side,false);break;
                    case "interrupt":p.Options=p.Options with {Climbing=Intensity.Off};break;
                    case "switch":g.Plan.Choose(DayMode.Boss,g.Video(740,400),g.Now);break;
                    case "grab":g.Drag(0,new Point(-440,g.Floor.Work.Bottom-60));break;
                }
            }
            g.For(1);
            Check((expected ? hands==3 && ticks>=16:hands==0) && !p.InHome && p.IndoorSeat==-1 &&
                !g.Space.Moving && g.Results[0].Climbing==null && g.Results[0].Foot.Y==g.Floor.Work.Bottom,
                $"suspended house, {change}, side {side}, release and floor");
        }
    }

    private static void AliasCheck()
    {
        int failures=0;
        foreach(int alias in new[]{-1,0,1,2})
        {
            var g=Home();
            var p=g.Pets[0];
            g.Plan.SetHome(-1,true);
            g.Plan.SetHomeOffset(new Point(.31,.23));
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            var kit=g.Frames[0];
            var book=g.Books[0];
            foreach(int art in new[]{0,2,6,8,9})
                foreach(var slot in book.Groups[art])
                {
                    // Load actual E00 slots and go through the same deduplicating
                    // library as Pets.cs. Return an earlier ladder image as one
                    // or both of the rope grips. Do not set Art or Duplicate.
                    bool same=art==9 && (alias==slot.Index || alias==2);
                    book.Store(slot,Sample.Make(same ? book.Groups[8][slot.Index]:slot));
                    kit.CheckPose(slot);
                }
            var pair=book.Groups[9];
            if(pair.Count(s=>s.Duplicate!=null)!=(alias<0 ? 0:alias==2 ? 2:1))
                throw new Exception("rope alias fixture lost its duplicate");
            g.Drag(0,HomeRoom.Seat(room,1));
            g.For(2);
            if(!p.GroupSeated)throw new Exception("missing suspended bench");
            int grip=0,drawn=0,missing=0,toggles=0;
            bool? previous=null;
            for(int i=0;i<18*40 && p.InHome;i++)
            {
                g.Tick();
                var r=g.Results[0];
                if(r.Action.Extra is not {Art:8 or 9})continue;
                // Starting on the ground floor means no ladder should be needed.
                grip++;
                bool shown=r.Climbing is {Route.Rope:true};
                if(shown)drawn++;else missing++;
                if(previous.HasValue && previous!=shown)toggles++;
                previous=shown;
            }
            Console.WriteLine($"ALIAS {alias}: A09 labels={pair[0].Frame?.Art}/{pair[1].Frame?.Art} enabled={p.Rails.Enabled(true)} grips={grip} drawn={drawn} missing={missing} toggles={toggles} landed={!p.InHome && g.Results[0].Foot.Y==g.Floor.Work.Bottom}");
            if(p.InHome || p.IndoorSeat!=-1 || g.Results[0].Foot.Y!=g.Floor.Work.Bottom ||
               missing!=0 || drawn<16)failures++;
        }
        Check(failures==0,"a duplicated rope grip never suspends a body without its guide");
    }

    private static void RopeTouch()
    {
        foreach(bool menu in new[]{false,true})
        foreach(string change in new[]{"move","off","boss"})
        {
            var g=Home();
            var p=g.Pets[0];
            g.Plan.SetHome(-1,true);
            g.Plan.SetHomeOffset(new Point(.08,0));
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            var kit=g.Frames[0];
            foreach(int art in new[]{6,8,9})
                foreach(var slot in kit.MotionFrames(art))kit.Store(slot,Sample.Make(slot));
            g.Drag(0,HomeRoom.Seat(room,1));
            int grips=0;
            for(int i=0;i<16*40 && grips<16;i++)
            {
                g.Tick();
                if(g.Results[0] is {Climbing.Route.Rope:true,Action.Extra.Art:9})grips++;
            }
            if(grips<16)throw new Exception("missing rope before contact");
            var foot=g.Results[0].Foot;
            if(menu)p.BeginMenu();
            else g.Drag(0,new Point(foot.X,foot.Y),tap:true);
            for(int i=0;i<4;i++)
            {
                g.Tick();
                var held=g.Results[0];
                if(held.Climbing is not {Route.Rope:true} rope || held.Action.Extra?.Art!=9 ||
                    Math.Abs(held.Foot.X-rope.Route.X)>.01)
                    throw new Exception($"lost rope while supported, menu={menu}");
            }
            var before=g.Results[0].Foot;
            if(change=="move")g.Plan.SetHomeOffset(new Point(.84,.6));
            if(change=="off")p.Options=p.Options with {Climbing=Intensity.Off};
            if(change=="boss")g.Plan.Choose(DayMode.Boss,g.Video(740,400),g.Now);
            for(int i=0;i<8;i++)
            {
                g.Tick();
                var r=g.Results[0];
                if(r.Climbing!=null || r.Action.Extra?.Art==9 || Math.Abs(r.Foot.X-before.X)>1)
                    throw new Exception($"stale grip or moved with lost support, {change}, menu={menu}");
            }
            Check(g.Results[0].Foot.Y>before.Y+1,$"fall starts during contact, {change}, menu={menu}");
            for(int i=0;i<80 && p.InHome;i++)g.Tick();
            Check(!p.InHome && p.IndoorSeat==-1 && g.Results[0].Foot.Y==g.Floor.Work.Bottom,
                $"support loss releases the seat and lands, {change}, menu={menu}");
            if(menu)p.EndMenu(false);
        }
    }

    private static void Visits()
    {
        foreach(int count in new[]{1,6})
        {
            var g=Home(count);
            g.HasWindowInventory=count==6;
            g.For(32);
            Check(g.Pets.All(p=>!p.InHome && !p.HeadingHome) && g.Probes==0,
                "no reservation or coverage polling during the invitation delay "+count);
            int current=-1,seat=-1,visits=0,completed=0;
            double arrival=0;
            bool seated=false;
            for(int j=0;j<40*200;j++)
            {
                g.Tick();
                if(g.Pets.Count(p=>p.InHome || p.HeadingHome)>1)throw new Exception("concurrent automatic visits");
                if(current<0)
                {
                    var entrant=g.Pets.FirstOrDefault(p=>p.InHome);
                    if(entrant==null)continue;
                    if(g.Now<36 || visits>0 && g.Now-arrival<40)throw new Exception("repeated early visits");
                    current=entrant.Lane;
                    seat=entrant.IndoorSeat;
                    arrival=g.Now;
                    seated=false;
                    visits++;
                }
                var visitor=g.Pets[current];
                if(visitor.GroupSeated)
                {
                    if(visitor.IndoorSeat!=seat)throw new Exception("one visit changed chairs");
                    seated=true;
                }
                if(!visitor.InHome)
                {
                    if(!seated || visitor.IndoorSeat!=-1 || g.Now-arrival is <12 or >32)
                        throw new Exception("visit never settled or failed to release the chair");
                    current=-1;
                    completed++;
                }
            }
            Check(visits>=2 && completed>=1 && g.Probes<=72,
                $"occasional individual visits end in a return to the floor {count}, visits={visits}, completed={completed}, probes={g.Probes}");
        }
    }

    private static void PassingGuest()
    {
        var g=Home(2,1920);
        var guest=g.Pets[0];
        var neighbour=g.Pets[1];
        guest.X=-960;
        neighbour.X=-610;
        neighbour.Options=neighbour.Options with {Walking=Intensity.Off,Lifestyle=Intensity.Off};
        var house=HomeRoom.Bounds(g.Plan,g.Floor);
        Check(guest.CanReachDoor(house) && guest.Invite(g.Scene,g.Now),
            "a resting friend is not a barrier to an automatic visitor");
        bool crossed=false;
        for(int i=0;i<16*40 && !guest.InHome;i++)
        {
            g.Tick();
            crossed|=!guest.InHome && guest.X>neighbour.X;
            if(neighbour.X!=-610)throw new Exception("guest displaced a stationary neighbour");
        }
        Check(crossed && guest.InHome,"a guest passes a stationary friend and reaches the doorway");
        var far=Home(1,5400);
        far.Pets[0].X=-4900;
        Check(!far.Pets[0].CanReachDoor(HomeRoom.Bounds(far.Plan,far.Floor)),
            "an unreachable doorway is not offered during a short invitation");
    }

    private static void SeatRecovery()
    {
        var g=Home(1,1920);
        var p=g.Pets[0];
        p.SizePercent=80;
        g.Plan.SetHome(-1,true);
        var needs=p.Life.Needs;
        for(int t=0;t<116*40 && !p.HeadingHome;t++)g.Tick();
        double urge=needs.SeatUrge;
        bool climbing=false;
        for(int t=0;t<20*40 && !p.GroupSeated;t++)
        {
            g.Tick();
            climbing|=p.InHome && !p.GroupSeated && g.Results[0].Foot.Y<g.Floor.Work.Bottom;
            if(!p.GroupSeated && needs.SeatUrge<urge)
                throw new Exception("the walk or stair climb counted as a seat");
        }
        Check(urge>0 && climbing && p.InHome && p.GroupSeated && !g.Scene.Resting,
            "a visitor carries the urge to sit up the stairs");
        needs.Prime(.67,.90);
        g.For(5);
        Check(p.GroupSeated && !g.Scene.Resting && needs.SeatUrge==0 && needs.Fatigue<.65,
            "an occupied bench restores energy without desktop inactivity");
        if(!g.Space.BeginDrag(p,p.X,g.Now))throw new Exception("could not lift a resting visitor");
        double held=needs.Fatigue;
        g.For(.5);
        Check(!p.GroupSeated && !p.InHome && needs.Fatigue==held,
            "the hand releases the chair and pauses recovery");
        g.Space.Drop(p,p.X,g.Now);
    }

    private static void Interruptions()
    {
        foreach(int reason in new[]{0,1,2,3})
        {
            var g=Home();
            if(reason==0)g.Plan.HomeScreen=null;
            if(reason==1)g.Inventory=false;
            if(reason==2)g.Obstacle=g.Floor.Work;
            if(reason==3)g.Plan.SetHome(1,false);
            for(int t=0;t<40*90;t++)
            {
                g.Tick();
                if(g.Pets[0].InHome || g.Pets[0].HeadingHome)
                    throw new Exception("an unavailable room issued an invitation "+reason);
            }
        }
        Check(true,"unconfirmed, hidden and fully covered rooms never invite walkers");
        var h=Home();
        for(int t=0;t<40*116 && !h.Pets[0].HeadingHome;t++)h.Tick();
        Check(h.Pets[0].HeadingHome,"a visitor first walks toward the room");
        h.Obstacle=h.Floor.Work;
        h.For(18);
        Check(!h.Pets[0].HeadingHome && !h.Pets[0].InHome,"check visibility again on arrival");
        var busy=Home();
        for(int t=0;t<40*120 && !busy.Pets[0].InHome;t++)busy.Tick();
        Check(busy.Pets[0].InHome,"a visible house admits one automatic guest");
        busy.Plan.Choose(DayMode.Game,busy.Video(490,620),busy.Now);
        busy.For(3);
        Check(!busy.Pets[0].InHome && !busy.Pets[0].HeadingHome && busy.Pets[0].IndoorSeat==-1,
            "a window activity interrupts the visit without a stale seat");
    }

    private static void Porch()
    {
        const int coverAt=180*40;
        foreach(int side in new[]{-1,1})
        foreach(bool coverUpper in new[]{false,true})
        {
            var g=Home(6,1920);
            g.HasWindowInventory=true;
            g.Plan.SetHome(side,true);
            foreach(var p in g.Pets)p.SizePercent=80;
            var house=HomeRoom.Bounds(g.Plan,g.Floor);
            int seated=-1;
            var visitors=new HashSet<int>();
            double x=0;
            bool linedUp=false,checkNewVisits=false,downstairs=false;
            for(int tick=0;tick<360*40;tick++)
            {
                g.Tick();
                if(coverUpper && tick==coverAt)
                {
                    var lower=HomeRoom.Zone(house,0);
                    g.Obstacle=new Rect(house.Left,house.Top,house.Width,lower.Top-house.Top);
                }
                // A guest already inside when the upper floors disappear
                // keeps the original seat. Only count a fresh visit below.
                if(coverUpper && tick>=coverAt && !checkNewVisits && g.Pets.All(p=>!p.InHome))
                    checkNewVisits=true;
                if(g.Pets.All(p=>p.Corner.Waiting))linedUp=true;
                foreach(var p in g.Pets)
                {
                    if(!p.InHome && p.Corner.Waiting && g.Ink(p.Lane).IntersectsWith(house))
                        throw new Exception($"resting in front of the house at {side}/{p.Lane}");
                    if(checkNewVisits && p.InHome && p.IndoorSeat>1)
                        throw new Exception($"selected a covered upper seat at {side}/{p.Lane}");
                    if(p.InHome && p.GroupSeated)
                    {
                        seated=p.Lane;
                        if(checkNewVisits && !downstairs && p.IndoorSeat is 0 or 1 && g.Pets.Any(q=>q!=p && q.Corner.Seated))
                            downstairs=true;
                    }
                    if(seated!=p.Lane)continue;
                    if(!p.GroupSeated && Math.Abs(p.X-x)>HomeRoom.Radius)
                        throw new Exception($"skipped the way out at {side}/{p.Lane}");
                    x=p.X;
                    if(p.InHome)continue;
                    var foot=g.Results[p.Lane].Foot;
                    if(p.IndoorSeat!=-1 || foot.Ground.Id!=0 || Math.Abs(foot.Y-g.Floor.Work.Bottom)>.001)
                        throw new Exception($"failed to return to the floor at {side}/{p.Lane}");
                    visitors.Add(seated);
                    seated=-1;
                }
            }
            Check(linedUp && visitors.Count>=2,
                $"six walkers queue and two or more return from the house, side={side}, cover={coverUpper}, guests={visitors.Count}");
            if(coverUpper)Check(downstairs,$"a new visitor sits downstairs after the upper floors are covered, side={side}");
        }

        var nap=Home(2,1920);
        nap.For(3);
        void LocateHouse()
        {
            var work=nap.Floor.Work;
            double ratio=(nap.Pets[0].X-work.Left-HomeRoom.Width*.5)/(work.Width-HomeRoom.Width);
            nap.Plan.SetHomeOffset(new Point(Math.Clamp(ratio,0,1),1));
        }
        LocateHouse();
        nap.Idle=61_000;
        nap.For(17);
        var room=HomeRoom.Bounds(nap.Plan,nap.Floor);
        Check(nap.Pets.All(p=>p.LastSitting && !nap.Ink(p.Lane).IntersectsWith(room)) && nap.Separate(),
            "new naps leave the front of a floor-level house free");
        nap.Idle=UserPace.DozeAfter;
        nap.For(4);
        var asleep=nap.Positions;
        LocateHouse();
        nap.For(3);
        Check(nap.Positions.SequenceEqual(asleep),"moving a house cannot drag someone already asleep");

        var pair=Home(2,1920);
        pair.HasWindowInventory=true;
        pair.Inventory=false;
        pair.Plan.SetHomeOffset(new Point(.5,1));
        pair.For(95);
        Check(pair.Space.CornerGreetings>0 && pair.Separate(),"a centered house still allows corner greetings");

        foreach(var location in new[]{"hidden","remote","raised"})
        {
            var g=Home(6,1920);
            var footprint=HomeRoom.Bounds(g.Plan,g.Floor);
            g.HasWindowInventory=true;
            if(location=="hidden")g.Plan.SetHome(1,false);
            if(location=="remote")g.Plan.HomeScreen=new Rect(0,0,1920,1080);
            if(location=="raised")g.Plan.SetHomeOffset(new Point(1,0));
            g.For(32);
            if(!g.Pets.All(p=>p.Corner.Waiting) || !g.Separate() ||
               !g.Pets.Any(p=>g.Ink(p.Lane).IntersectsWith(footprint)))
                throw new Exception($"blocked the right corner for a {location} house");
            if(location=="raised")continue;
            g.For(65);
            if(g.Probes>0 || g.Pets.Any(p=>p.HeadingHome || p.InHome))
                throw new Exception($"invited someone to a {location} house");
        }
        Check(true,"hidden, remote and raised houses leave the ordinary corner available");

        var narrow=Home(6,1280);
        narrow.HasWindowInventory=true;
        narrow.Plan.SetAppearance(180,false);
        foreach(var p in narrow.Pets)p.SizePercent=80;
        narrow.For(35);
        Check(narrow.Pets.All(p=>p.Corner.Waiting) && narrow.Separate(),
            "short floors preserve body spacing ahead of porch clearance");
    }

    // Simulate the full sample silhouettes and both host callback orders.
    private sealed class PorchFloor : IEnvironmentSource,IDropSource,IHomeSeatProbe
    {
        internal readonly DesktopArea Floor=new(new Rect(0,0,1920,990),1,Monitor:new Rect(0,0,1920,1080));
        public bool HasWindowInventory {get;set;}
        public bool HomeSeatClear(Rect seat,double now)=>true;
        public Reading Read()=>new(Floor,0,default);
        public DesktopArea? At(Point point)=>Floor;
        public DesktopArea? Follow(nint id)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
        public IEnumerable<DesktopArea> Through(DesktopArea window)=>[];
    }

    private static void Doorway(int seed,bool reverse)
    {
        var source=new PorchFloor();
        var scene=new Scene(source);
        var space=new MeetingSpace(new Random(153));
        var pets=Enumerable.Range(0,6).Select(i=>
        {
            var book=new Library();
            var ordinary=Sample.Make(book.Groups[0][0],i);
            var frames=new RestFrames(book);
            foreach(var slot in new[]{frames.Prone,frames.Seat}.Concat(frames.ProneEyes).Concat(frames.Expressions))
                frames.Store(slot,Sample.Make(slot,i));
            var p=new Walker(i,space,new GreetingFrames(frames),()=>{},new Random(seed+i))
                {SizePercent=80,SpeedPercent=125,Options=new(true)};
            space.Attach(p);
            var bounds=Frame.Union(book.Groups[0].Concat(book.Groups[2]).Select(s=>Sample.Make(s,i)).ToArray());
            return (p,ordinary,frames,driver:new WalkMotion(bounds,i,new Random(234+i)),cycle:new WalkCycle(i,new Random(825+i)));
        }).ToArray();
        if(reverse)Array.Reverse(pets);
        const double dt=.025;
        double now=0;
        bool settled=false,visited=false;
        for(int tick=-2;tick<40*100;tick++)
        {
            if(tick==-1)
            {
                source.HasWindowInventory=true;
                space.Plan.Automatic=true;
                space.Plan.HomeScreen=source.Floor.Work;
                space.Plan.SetHome(-1,true);
            }
            if(tick==0)space.SetDirectDrag(true);
            scene.Update(now+=dt);
            foreach(var (p,ordinary,frames,driver,cycle) in pets)
            {
                var pose=cycle.Advance(dt,false,frames,p.Tempo.Scale,p.Options.Lifestyle,false,p.LastSitting);
                var r=driver.Advance(scene,source.Floor,p,pose,false,false,dt,now);
                driver.RecordDrawing(r.Foot.X,r.Foot.Y);
                if(p.InHome) {visited|=p.GroupSeated;continue;}
                if(!r.Sitting && p.Life.Current is not (BreakPose.Sprawl or BreakPose.Nap))continue;
                var ink=SpriteLayout.Plan(source.Floor,r,ordinary,r.Action.Extra,false).Ink;
                if(ink.IntersectsWith(HomeRoom.Bounds(space.Plan,source.Floor)))
                    throw new Exception($"outdoor rest at the door, seed {seed}, lane {p.Lane}, t={now:F3}");
            }
            settled|=pets.All(t=>t.p.Corner.Waiting);
        }
        if(!settled || !visited)throw new Exception($"missing corner queue or invitation, seed {seed}");
    }

    private static void VoluntaryRest()
    {
        Doorway(1419,true);
        Check(true,"ordinary sitting before the corner wait leaves the doorway clear");
        Doorway(52,false);
        Check(true,"waiting neighbors leave room for the next walker and visitor");

        var g=Home(1,1920);
        var p=g.Pets[0];
        var faces=new GreetingFrames(g.Frames[0]);
        var route=p.Route;
        p.X=route.Center;
        g.Plan.SetHomeOffset(new Point(.5,1));
        foreach(int motion in new[]{4,5,13})
            foreach(var slot in faces.Cached(motion))faces.Store(slot,Sample.Make(slot));
        var closed=faces.Rest.ProneEyes[1];
        faces.Store(closed,Sample.Make(closed));
        p.Trait=Temper.Calm;
        HashSet<BreakPose> Choices(bool visible)
        {
            g.Plan.SetHome(1,visible);
            var poses=new HashSet<BreakPose>();
            for(int i=0;i<512;i++)
            {
                var life=new LocalLife(new Random(i));
                life.Pause(p,faces,2,g.Now);
                if(life.Current is {} pose)poses.Add(pose);
            }
            return poses;
        }
        var old=Choices(false);
        var clear=Choices(true);
        BreakPose[] longRests=[BreakPose.Sit,BreakPose.Sprawl,BreakPose.Nap];
        Check(longRests.All(old.Contains) && !longRests.Any(clear.Contains) &&
            clear.Contains(BreakPose.Fidget) && clear.Contains(BreakPose.Look) &&
            !old.Contains(BreakPose.Swing) && !clear.Contains(BreakPose.Swing),
            "a porch filters all three long pauses, retaining short looks and fidgets without solo swings");
        bool Start()=>p.Life.TryRestAtRefuge(p,faces,true);
        Check(!Start() && !p.Life.Busy,"a favorite stop at the door does not start a long rest");
        g.Plan.SetHome(1,false);
        if(!Start())throw new Exception("hidden house blocked the favorite seat");
        g.Plan.SetHome(1,true);
        var before=p.X;
        p.Life.Play(p,faces,true,.1,g.Now+.1,true,false);
        Check(p.Life.Current==BreakPose.Sit && p.X==before,"a newly visible house leaves an existing seat alone");
        p.Life.End();
        bool Allowed()
        {
            bool allowed=Start();
            p.Life.End();
            return allowed;
        }
        g.Plan.HomeScreen=new Rect(0,0,1920,1080);
        bool remote=Allowed();
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.SetHomeOffset(new Point(.5,0));
        bool high=Allowed();
        g.Plan.SetHomeOffset(new Point(.5,1));
        p.Place(route with {Platform=route.Platform with {Window=72,Floor=800}},before,false);
        bool ledge=Allowed();
        var tiny=Home(1,380);
        tiny.Pets[0].X=tiny.Pets[0].Route.Center;
        Check(remote && high && ledge && tiny.Pets[0].Life.TryRestAtRefuge(tiny.Pets[0],
            new GreetingFrames(tiny.Frames[0]),true),"remote, raised, ledge and tight-floor rests remain available");
    }

    private static void SeparateDepartures()
    {
        // Two manual visits have their own clocks. The second visitor
        // has just reached the ladder when the first one touches down.
        foreach(bool raised in new[]{false,true})
        foreach(bool mixed in new[]{false,true})
        {
            var g=Home(2);
            g.Plan.SetHome(-1,true);
            g.Plan.SetHomeOffset(new Point(.27,raised ? .23:.85));
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            for(int lane=0;lane<2;lane++)
            {
                var kit=g.Frames[lane];
                foreach(int art in new[]{6,8,9})
                    foreach(var slot in kit.MotionFrames(art))kit.Store(slot,Sample.Make(slot));
                var foot=HomeRoom.Seat(room,lane==0 ? 1:5);
                g.Drag(lane,foot);
                g.Tick();
            }
            g.For(2);
            if(!g.Pets.All(p=>p.GroupSeated))throw new Exception("independent visitors not seated");
            if(mixed)
            {
                g.Plan.Choose(DayMode.Work,null,g.Now);
                g.For(2);
                g.Plan.Choose(DayMode.Free,null,g.Now);
                g.Tick();
                var upper=HomeRoom.Seat(room,5);
                g.Drag(1,upper);
                g.Tick();
                g.Pets[0].BeginMenu();
                g.For(9.6);
                g.Pets[0].EndMenu(false);
            }
            int wait=0;
            for(int i=0;i<18*40 && g.Pets[0].InHome;i++)
            {
                g.Tick();
                if(g.Pets[0].InHome && Math.Abs(g.Results[0].Foot.Y-g.Floor.Work.Bottom)<.01)wait++;
            }
            bool firstFree=!g.Pets[0].InHome && g.Pets[0].IndoorSeat<0 && g.Pets[1].InHome;
            for(int i=0;i<10*40 && g.Pets[1].InHome;i++)g.Tick();
            Check(firstFree && !g.Pets[1].InHome && wait<=1,
                $"independent visits release the first arrival without waiting, raised={raised}, mixed={mixed}, held ticks={wait}");
        }
    }

    private static void Departures()
    {
        foreach(int side in new[]{-1,1})
        foreach(int count in new[]{2,6})
        foreach(int width in new[]{1280,1840})
        {
            var g=Home(count,width);
            if(count==2)g.Shelter();
            if(count==6)
            {
                foreach(var p in g.Pets)p.SizePercent=150;
                g.Tick();
                g.Plan.SetAppearance(65,false);
                g.Plan.SetHomeOffset(new Point(.43,.14));
            }
            g.Plan.Automatic=false;
            g.Plan.SetHome(side,true);
            g.Plan.Choose(DayMode.Work,null,g.Now);
            g.Settle();
            // Oversized visitors in the minimum room may overlap. The
            // separate landing guarantee still applies to every departure.
            if((count==2 && !g.Separate()) || !g.Pets.All(p=>p.InHome && p.GroupSeated &&
                g.Results[p.Lane].Path.Scale==g.OutsideScale(p)) ||
                g.Pets.Select(p=>p.IndoorSeat).Distinct().Count()!=count)
                throw new Exception("crowded doorway failed to release its queue");
            g.Plan.Choose(DayMode.Free,null,g.Now);
            g.Plan.Automatic=true;
            // Earlier arrivals can already walk past a neighbour. Compare
            // the first floor contact of each guest, before any free steps.
            var landings=new List<Rect>(count);
            for(int t=0;t<120 && g.Pets.Any(p=>p.InHome);t++)
            {
                var leaving=g.Pets.Where(p=>p.InHome).ToArray();
                g.Tick();
                foreach(var p in leaving.Where(p=>!p.InHome))
                {
                    var ink=g.Ink(p.Lane);
                    if(p.Route.Clamp(p.X)!=p.X || p.Route.Platform.Window!=0 ||
                       g.Results[p.Lane].Foot.Y!=g.Floor.Work.Bottom || ink.IsEmpty ||
                       landings.Any(ink.IntersectsWith))
                        throw new Exception($"invalid first landing {count}/{side}/{width} lane {p.Lane}");
                    landings.Add(ink);
                }
            }
            if(landings.Count!=count || g.Pets.Any(p=>p.InHome || p.IndoorSeat!=-1))
                throw new Exception($"stacked group landing at {count}/{side}");
        }
        Check(true,"simultaneous departures from low and suspended rooms spread out at landing");
    }
}
