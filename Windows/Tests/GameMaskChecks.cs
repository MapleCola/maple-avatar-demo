using System;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckGameMask()
    {
        var game=new GameLayer(new Rect(-12,-6,16,10),true);
        var other=new GameLayer(new Rect(-9,-4,7,6),false);
        var popup=new GameLayer(new Rect(-8,-3,2,2),true);
        var second=new GameLayer(new Rect(1,0,8,8),true);
        var cuts=GameMask.Visible([game]);
        Check(GameMask.Covers(cuts,new(-12,-6)) && GameMask.Covers(cuts,new(3.99,3.99)) &&
            !GameMask.Covers(cuts,new(4,1)) && !GameMask.Covers(cuts,new(-6,4)) &&
            !GameMask.Covers(cuts,new(-12.01,1)),
            "game edges use half-open physical pixels across negative desktop coordinates");
        Check(GameMask.Local(new(-180,-45,75,120),new(-150,-60,120,90),1.5)==new Rect(0,10,30,50) &&
            GameMask.Local(game.Bounds,new(-20,-8,8,15),1).IsEmpty &&
            GameMask.Local(game.Bounds,new(0,4,8,15),1).IsEmpty,
            "clip to the moving pet host before converting to local DIPs and skip touching edges");
        foreach (double dpi in new[]{0,-1,double.NaN,double.PositiveInfinity})
            Check(GameMask.Local(game.Bounds,game.Bounds,dpi).IsEmpty,"ignore invalid display scale "+dpi);

        Check(GameMask.Visible([]).Length==0 && GameMask.Visible([other]).Length==0 &&
            GameMask.Visible([new GameLayer(Rect.Empty,true),new GameLayer(new(0,0,0,7),true)]).Length==0,
            "empty, non-game and zero-width windows do not conceal the pet");
        Check(GameMask.Visible([new GameLayer(game.Bounds,false),game]).Length==0 &&
            GameMask.Covers(GameMask.Visible([game,other]),new(-7,-2)) &&
            !GameMask.Covers(GameMask.Visible([other,game]),new(-7,-2)),
            "only a foreground app removes covered pixels from the game mask");
        var layers=GameMask.Visible([popup,other,game,second]);
        Check(GameMask.Covers(layers,new(-7,-2)) && !GameMask.Covers(layers,new(-5,-2)) &&
            GameMask.Covers(layers,new(2,2)) && GameMask.Covers(layers,new(8,7)),
            "a game popup stays in front of another app and multiple game windows form one mask");
        var moved=GameMask.Visible([second]);
        Check(!GameMask.Covers(moved,new(-7,-2)) && GameMask.Covers(moved,new(2,2)) &&
            !GameMask.Covers(GameMask.Visible([]),new(2,2)) && GameMask.Covers(GameMask.Visible([game]),new(-7,-2)),
            "movement, minimization and restoration replace the previous visible regions");
        Check(GameMask.PassThrough(layers,new(-7,-2),false) && !GameMask.PassThrough(layers,new(-5,-2),false) &&
            !GameMask.PassThrough(layers,new(-7,-2),true),
            "concealment passes new clicks through but preserves an already captured drag");

        // Sample the same sprite moving both ways. A foreground strip must
        // hide only the overlapping columns, including on the return trip.
        var strip=GameMask.Visible([new GameLayer(new(0,0,8,8),true)]);
        for(int pass=0;pass<4;pass++)
        {
            for(int i=0;i<=12;i++)
            {
                int x=(pass%2==0?i:12-i)-4;
                var host=new Rect(x,2,4,4);
                double hidden=0;
                foreach(var cut in strip)
                {
                    var r=GameMask.Local(cut,host,1.25);
                    if(!r.IsEmpty)hidden+=r.Width*r.Height;
                }
                int columns=Math.Min(4,Math.Min(x+4,8-x));
                if(Math.Abs(hidden*1.25*1.25-4*columns)>.0001)
                    throw new Exception($"wrong overlap on pass {pass}, x={x}");
            }
        }
        Check(true,"each crossing clips progressively, disappears fully, and comes out on the other side");

        // A per-pixel frontmost-window oracle is independent of rectangle
        // subtraction, fragment order and the number of resulting pieces.
        var random=new Random(153);
        for(int run=0;run<48;run++)
        {
            var windows=new GameLayer[random.Next(1,14)];
            for(int i=0;i<windows.Length;i++)
                windows[i]=new(new Rect(random.Next(-18,10),random.Next(-12,6),
                    random.Next(1,20),random.Next(1,16)),random.Next(2)==0);
            CheckMaskPixels(windows,run,1+.25*(run%5));
        }
        Check(true,"drawing and click-through agree with the frontmost window in 48 mixed-DPI layouts");
        CheckBodyCoverage();
        CheckGameMaskTravel();
        CheckWindowPassage();
        CheckCoverActivation();
        CheckPassageRoom();
        CheckPriorityMasks();
        CheckSupportDepth();
        CheckFocusedCover();
        CheckDisplaySeams();
    }

    private static void CheckDisplaySeams()
    {
        var first=new Rect(-100,-10,100,100);
        var extended=new CoverWindow(4,15,new(-100,-10,101,90),Maximized:true,Monitor:first);
        var seam=new Rect(0,10,1,10);
        var front=new CoverWindow(5,18,new(0,11,1,9));
        var walker=new WindowPassage();
        var active=walker.Update([front,extended with {Active=true}],0,seam,held:true);
        Check(walker.CoversBody && GameMask.Covers(active,new(0,15)) &&
            !GameMask.Covers(active,new(1,15)) && !GameMask.Covers(active,new(0,85)),
            "a maximized active window protects its one-pixel overhang without filling the neighbouring taskbar");
        var game=walker.Update([front,extended with {Game=true}],0,seam,held:true);
        Check(walker.OverlapsBody && !walker.CoversBody && GameMask.Covers(game,new(0,10)) &&
            !GameMask.Covers(game,new(0,11)) && GameMask.Covers(game,new(-1,85)),
            "a one-pixel opening exposes the game beyond its maximized display");
        var rear=front with {Id=6,Game=true,Bounds=seam};
        var ordinary=walker.Update([extended,rear],0,seam,held:true);
        Check(!walker.OverlapsBody && !GameMask.Covers(ordinary,new(0,10)),
            "an ordinary overhang occludes a game but adds no new protection itself");
        var workA=new Rect(-100,-10,100,90);
        var second=new Rect(0,-10,110,90);
        var workB=new Rect(0,-10,110,80);
        var third=new Rect(110,-10,100,90);
        var span=new CoverWindow(7,23,new(-60,-10,171,80),Game:true)
            .OnDisplay(workA,first,true).OnDisplay(workB,second,false).OnDisplay(third,third,false);
        var fresh=GameMask.Protected([span]);
        Check(GameMask.Covers(fresh,new(-95,85)) && GameMask.Covers(fresh,new(106,78)) &&
            GameMask.Covers(fresh,new(110,60)) && !GameMask.Covers(fresh,new(110,78)) &&
            !GameMask.Covers(fresh,new(111,50)) && span.LayerCount==3,
            "forced and work-filling screens expand independently while a third screen keeps only the visible column");
        // A changing row of the work area can expose a whole taskbar.
        var resized=new CoverWindow(7,23,span.Bounds,Game:true)
            .OnDisplay(workA,first,true).OnDisplay(new(0,-10,110,81),second,false);
        walker.Update([span],0,seam,held:true);
        var now=walker.Update([resized],0,seam,held:true);
        Check(!GameMask.Covers(now,new(106,78)) && GameMask.Covers(now,new(106,69)) &&
            GameMask.Covers(now,new(-95,85)), "a one-row work area change removes only the second display's expansion");
        int cells=0;
        foreach(var role in new[]{extended,extended with {Active=true},extended with {Excluded=true},
            extended with {Game=true},extended with {Game=true,Active=true}})
        foreach(bool closer in new[]{true,false})
        foreach(int width in new[]{1,21,100})
        {
            var current=role with {Bounds=new(-100,-10,100+width,90)};
            var nearer=front with {Bounds=new(0,11,7,56)};
            CoverWindow[] windows=closer ? [nearer,current] : [current,nearer];
            var visual=walker.Update(windows,0,seam,held:true);
            fresh=GameMask.Protected(windows);
            foreach(double x in new double[]{-101,-100,-1,0,.5,1,6.99,7,width-.5,width})
            foreach(double y in new double[]{-11,-10,10,11,66.99,67,79,80,89.5,90})
            {
                bool expected=x>=-100 && x<0 && y>=-10 && y<90 ||
                    x>=0 && x<width && y>=-10 && y<80 && (role.Active || role.Excluded ||
                    role.Game && !(closer && x<7 && y>=11 && y<67));
                if(GameMask.Covers(visual,new(x,y))!=expected || GameMask.Covers(fresh,new(x,y))!=expected)
                    throw new Exception($"display seam mismatch at {x},{y} for role {role} width {width} closer {closer}");
                cells++;
            }
        }
        Check(cells==3000,"3,000 boundary probes match an independent visible-layer oracle for painting and new input");
    }

    private static void CheckFocusedCover()
    {
        var policy=new CoverPolicy(false,false);
        Check(CoverPolicy.CanFocus(unchecked((int)0x80000000),0x80000) &&
            CoverPolicy.CanFocus(0,0x80) && !CoverPolicy.CanFocus(0x40000000,0) &&
            !CoverPolicy.CanFocus(0,0x08000000),
            "a focused custom frame or tool is protected without promoting children or nonactivating overlays");
        Check(policy.AcceptLayer(false,0,0,out bool full,active:true) && !full &&
            policy.AcceptLayer(true,255,1,out _,active:true) &&
            !policy.AcceptLayer(true,0,2,out _,active:true) &&
            !policy.AcceptLayer(false,0,0,out _),
            "irregular active shapes protect the outer frame, while zero alpha leaves it clear");
        var monitor=new Rect(-1920,-80,1920,1080);
        var active=new CoverWindow(11,91,new(-1450,20,610,770),Active:true);
        var ledge=new CoverWindow(12,91,new(-1440,230,480,182));
        var passage=new WindowPassage();
        for(int run=0;run<4;run++)
        {
            // Move both axes, resize on every frame, cross twice in each
            // direction, and repeat under capture and a raised ledge.
            for(int i=0;i<=180;i++)
            {
                double x=run%2==0 ? -1600+5*i : -700-5*i;
                var ink=new Rect(x-27,200-i,54,102);
                var moving=active with {Bounds=new(-1450+i,20+i/2,610-i,770-i)};
                var cuts=passage.Update([ledge,moving],active.Id,ink,
                    support:ledge.Id,held:run>=2,behindWithoutExit:false);
                if(passage.CoversBody!=moving.Bounds.Contains(ink) ||
                    passage.OverlapsBody!=GameMask.Overlaps(ink,moving.Bounds) ||
                    !GameMask.PassThrough(cuts,new(moving.Bounds.Left,moving.Bounds.Top),false) ||
                    GameMask.PassThrough(cuts,new(moving.Bounds.Right,moving.Bounds.Top),false) ||
                    GameMask.PassThrough(cuts,new(moving.Bounds.Left,moving.Bounds.Top),true))
                    throw new Exception($"active cover mismatch on crossing {run} at {i}");
            }
            Check(true,$"moving foreground clips both axes without breaking held input, crossing {run}");
        }
        var fullscreen=active with {Maximized=true,Monitor=monitor};
        var corner=new Rect(-1919,-78,20,20);
        foreach(bool focused in new[]{true,false})
        {
            var cuts=passage.Update([ledge,fullscreen with {Active=focused}],focused ? 11:12,
                corner,held:true,behindWithoutExit:false);
            Check(passage.CoversBody && GameMask.PassThrough(cuts,new(-1918,-77),false) &&
                GameMask.Covers(passage.MenuCuts,new(-2,998)) && !GameMask.Covers(cuts,new(.5,500)),
                "maximized focus covers only its own monitor, also after a focus change");
        }
    }

    private static void CheckSupportDepth()
    {
        // A 568 by 294 physical-pixel crop at 2x. Most of the body crosses
        // the rear window's edge at x=388 while a tassel remains on its right.
        foreach(int y in new[]{159,160})
        foreach(uint owner in new uint[]{29,30})
        {
            var ledge=new CoverWindow(201,29,new(200,y,368,294-y));
            var rear=new CoverWindow(202,owner,new(0,0,388,163));
            var frontToBack=new[]{ledge,rear};
            Rect Ink(int x)=>new(x-63,y-126,175,132);
            var body=new Point(315,y-45);
            var tassel=new Point(400,y-62);
            var walker=new WindowPassage();
            foreach(int x in new[]{480,425,390,360,315,360,390,425,480,390,315,390,480})
            {
                var cuts=walker.Update(frontToBack,ledge.Id,Ink(x),ledge.Id,clicked:rear.Id);
                if(cuts.Length!=0 || walker.Passing || walker.OverlapsBody || walker.PartialCover!=0 ||
                   GameMask.PassThrough(cuts,new(x,y-45),false))
                    throw new Exception($"rear ordinary window clipped a supported pass at {x},{y}");
            }
            Check(true,$"supported round trips ignore a rear window at y={y}, owner={owner}");
            var first=walker.Update([rear,ledge],rear.Id,Ink(315),ledge.Id);
            Check(GameMask.Covers(first,body) && !GameMask.Covers(first,tassel) &&
                walker.Passing && walker.PartialCover==rear.Id,
                "bringing the ordinary window above the support still clips the crossing");
            var released=walker.Update(frontToBack,ledge.Id,Ink(315),ledge.Id);
            Check(!GameMask.Covers(released,body) && !GameMask.Covers(released,tassel) &&
                !walker.Passing && !walker.OverlapsBody && walker.PartialCover==0 &&
                !GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315)),body),
                "returning behind the support releases an already active pass without reviving it later");
            var small=new PassageRoom(230,380);
            Check(!GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315),ledge.Id,room:small),body) &&
                GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315),room:small),body) &&
                !GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315),ledge.Id,room:small),body),
                "a narrow ledge has priority over the no-exit option both on arrival and mid-passage");
            Check(GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315),999,clicked:rear.Id),body) &&
                !GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315),ledge.Id,held:true),body) &&
                GameMask.Covers(walker.Update(frontToBack,ledge.Id,Ink(315),ledge.Id,clicked:rear.Id,onSupport:false),body),
                "a missing support and airborne destination do not alter the normal rule or drag behaviour");
            foreach(var protectedRear in new[]{rear with {Game=true},rear with {Excluded=true},rear with {Active=true},
                rear with {Maximized=true,Monitor=new(0,0,568,294)}})
            {
                var cuts=walker.Update([ledge,protectedRear],ledge.Id,Ink(315),ledge.Id,behindWithoutExit:false);
                Check(GameMask.PassThrough(cuts,body,false) && walker.OverlapsBody && walker.PartialCover==0,
                    "protected rear window remains above the supported pet for display and new input");
            }
            var indoor=walker.Update(frontToBack,ledge.Id,Ink(315),ledge.Id,
                indoorCuts:[ledge.Mask,rear.Mask]);
            Check(GameMask.PassThrough(indoor,body,false) && !GameMask.Covers(walker.MenuCuts,body),
                "indoor masking stays below all apps without changing menu placement");
        }
    }

    private static void CheckMaskPixels(GameLayer[] windows,int run,double dpi)
    {
        static bool Inside(Rect r,double x,double y)=>x>=r.Left && x<r.Right && y>=r.Top && y<r.Bottom;
        var host=new Rect(-12,-8,24,16);
        var cuts=GameMask.Visible(windows);
        var local=Array.ConvertAll(cuts,r=>GameMask.Local(r,host,dpi));
        int covered=0;
        for(double x=host.Left+.5;x<host.Right;x++)
            for(double y=host.Top+.5;y<host.Bottom;y++)
            {
                bool game=false;
                foreach(var w in windows)
                    if(Inside(w.Bounds,x,y)) { game=w.Game; break; }
                foreach(var w in windows)
                    if(w.Priority && Inside(w.Bounds,x,y)) { game=true; break; }
                if(game)covered++;
                int hits=0;
                foreach(var r in local)
                    if(Inside(r,(x-host.Left)/dpi,(y-host.Top)/dpi)) hits++;
                if(hits!=(game?1:0) || GameMask.PassThrough(cuts,new(x,y),false)!=game)
                    throw new Exception($"game mask mismatch at run={run}, point={x},{y}, dpi={dpi}");
            }
        var observed=new CoverWindow[windows.Length];
        for(int i=0;i<observed.Length;i++) observed[i]=new(i+1,1,windows[i].Bounds,windows[i].Game,false,
            Excluded:windows[i].Priority);
        var passage=new WindowPassage();
        passage.Update(observed,0,host);
        if(passage.OverlapsBody!=(covered>0) || passage.CoversBody!=(covered==host.Width*host.Height))
            throw new Exception($"whole-body coverage mismatch at run={run}, pixels={covered}");
    }

    private static void CheckBodyCoverage()
    {
        var host=new Rect(-90,-30,160,60);
        var passage=new WindowPassage();
        var left=new CoverWindow(1,2,new(-90,-30,72,60),Game:true);
        var right=new CoverWindow(2,3,new(-18,-30,88,60),Game:true);
        passage.Update([left,right],1,host);
        Check(passage.OverlapsBody && passage.CoversBody,"two adjoining windows disable all new pet input");
        passage.Update([left,right with { Bounds=new(-17,-30,87,60) }],1,host);
        Check(passage.OverlapsBody && !passage.CoversBody,"one visible column retains pet input");
        passage.Update([],0,host);
        Check(!passage.OverlapsBody && !passage.CoversBody,"closing both windows restores pet input");
    }

    private static void CheckGameMaskTravel()
    {
        var w=new World();
        var h=new Hiker(w);
        h.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.Off);
        h.Wait(()=>DirectDrag.Available(h.Actor));
        var state=new WindowPassage();
        var game=new CoverWindow(22,77,w.Floor.Monitor,true);
        var frame=Sample.Make(h.Library.Groups[0][0]);
        // Feed the previous frame's overlap back to the actual walk engine
        // just as WalkWindow does. Check each half second, not just the exit.
        double previous=h.Actor.Walked;
        for(int i=1;i<=80;i++)
        {
            var foot=h.Tick().Foot;
            var draw=SpriteLayout.Plan(h.Motion.DisplayArea,h.At,frame,null);
            var view=state.Update([game],22,draw.Ink,foot.Ground.Id);
            h.Actor.PassingBehind=state.OverlapsBody;
            if(!h.Actor.PassingBehind || !GameMask.Covers(view,new(foot.X,foot.Y-1)))
                throw new Exception("missed a hidden walking frame");
            if(i%10!=0)continue;
            if(h.Actor.Walked<=previous)throw new Exception($"walk stopped behind the game at tick {i}");
            previous=h.Actor.Walked;
        }
        Check(true,"the walk engine keeps advancing throughout four seconds behind a full-screen game");
        var settings=h.Actor.Options;
        h.Actor.Options=settings with {Walking=Intensity.Off};
        double stopped=h.Actor.Walked;
        for(int i=0;i<20;i++)h.Tick();
        Check(h.Actor.Walked==stopped,"concealment respects a disabled walking setting");
        h.Actor.Options=settings;
        state.Update([],0,Rect.Empty);
        h.Actor.PassingBehind=false;
        var (drag,from)=PressBody(h);
        var to=new Point(from.X+(from.X<960?180:-180),from.Y-40);
        game=game with {Bounds=new Rect(to.X-70,to.Y-80,140,160)};
        var cuts=state.Update([game],22,new Rect(to.X-20,to.Y-20,40,40),held:true);
        Check(!GameMask.PassThrough(cuts,from,false) && GameMask.PassThrough(cuts,to,false) &&
            !GameMask.PassThrough(cuts,to,drag.Pressed) && drag.Track(h.Actor,h.Motion,to,h.Time) &&
            h.Tick().Foot.Mode==TravelMode.Held && h.Space.IsHeld(h.Actor),
            "dragging from a visible pixel into the game keeps the active grip");
        drag.Finish(h.Actor,h.Motion,h.Scene,to,h.Time);
        Check(!drag.Pressed && !h.Space.IsHeld(h.Actor) && GameMask.PassThrough(cuts,to,false),
            "after mouse-up behind the game, fresh input passes through");
    }

    private static void CheckWindowPassage()
    {
        var app=new CoverWindow(7,77,new(0,0,120,80));
        var other=new CoverWindow(8,88,new(-300,-200,50,40));
        var game=app with {Game=true};
        var ink=new Rect(40,10,20,20);
        var outside=new Rect(120,10,20,20);
        var inside=new Point(50,20);

        var calm=new WindowPassage();
        Check(!GameMask.Covers(calm.Update([app],7,ink),inside) &&
            !GameMask.Covers(calm.Update([app],7,outside),new(125,20)) &&
            !GameMask.Covers(calm.Update([app],7,ink),inside) && !calm.Passing,
            "an existing foreground window and a stationary window approached by a pet stay behind it");

        WindowPassage Overlap()
        {
            var state=new WindowPassage();
            state.Update([other,app],8,ink);
            var cuts=state.Update([app,other],7,ink);
            if(!state.Passing || !GameMask.PassThrough(cuts,inside,false))
                throw new Exception("bringing an overlapping window forward did not cover the pet");
            return state;
        }
        var first=Overlap();
        var peer=new WindowPassage();
        peer.Update([other,app],8,outside);
        peer.Update([app,other],7,outside);
        Check(!GameMask.Covers(peer.Update([app,other],7,ink),inside) && !peer.Passing &&
            GameMask.Covers(first.Update([app,other],7,ink),inside),
            "activation affects only pets it covers and a second pet can walk in front");
        var partial=first.Update([app],7,new(119,10,20,20));
        Check(first.Passing && GameMask.Covers(partial,new(119.5,20)) && !GameMask.Covers(partial,new(120,20)),
            "the final overlapping pixel stays behind the activated window");
        first.Update([app],7,outside);
        Check(!first.Passing && !GameMask.Covers(first.Update([app],7,ink),inside),
            "after a complete exit the next passage is in front of the same ordinary window");

        var moving=new WindowPassage();
        moving.Update([app with {Bounds=new(60,0,120,80)}],7,ink);
        Check(GameMask.Covers(moving.Update([app],7,ink),inside) && moving.Passing,
            "moving the same foreground window over a stationary pet starts a passage");
        var shifted=moving.Update([app with {Bounds=new(50,0,120,80)}],7,ink);
        Check(!GameMask.Covers(shifted,new(49,20)) && GameMask.Covers(shifted,new(51,20)) &&
            moving.Update([],0,ink).Length==0 && !moving.Passing,
            "coverage follows the moved window and clears on minimize or close");

        var switched=Overlap();
        var tool=new CoverWindow(9,99,new(44,0,8,60),false,false);
        var overlap=switched.Update([tool,other,app],8,ink);
        Check(switched.Passing && GameMask.Covers(overlap,new(43,20)) && !GameMask.Covers(overlap,inside),
            "a change of focus preserves the passage but removes pixels behind a foreground tool");
        var replacement=app with {Owner=177};
        switched.Update([replacement],7,outside);
        Check(!GameMask.Covers(switched.Update([replacement],7,ink),inside) && !switched.Passing,
            "a new owner first seen away from a pet cannot inherit the old window's passage");
        var created=new WindowPassage();
        created.Update([other],8,ink);
        Check(GameMask.Covers(created.Update([app,other],7,ink),inside) && created.Passing,
            "a newly opened window in front of a pet covers that crossing");
        created.Update([app],7,outside);
        created.Update([app],0,ink);
        var wider=app with {Bounds=new(0,0,135,80)};
        Check(!GameMask.Covers(created.Update([wider],7,ink),inside) && !created.Passing,
            "a transient missing focus and a resize away from the pet do not start another passage");
        // Each half is covered by a different app. Neither app alone hides
        // the whole intersection, and removing them cannot reveal a stale pass.
        var rear=new WindowPassage();
        var left=new CoverWindow(11,111,new(35,0,15,50));
        var right=new CoverWindow(12,112,new(50,0,15,50));
        rear.Update([other,left,right],8,ink);
        rear.Update([other,left,right,app],8,ink);
        Check(!rear.Passing && !GameMask.Covers(rear.Update([other,app],8,ink),inside),
            "a new window hidden by two foreground apps does not arm a future passage");
        var held=Overlap();
        var standing=Overlap();
        Check(!GameMask.Covers(held.Update([app],7,ink,held:true),inside) && !held.Passing &&
            !GameMask.Covers(standing.Update([app],7,ink,support:7),inside) && !standing.Passing,
            "a direct grip or the pet's own support releases ordinary window coverage");

        var permanent=new WindowPassage();
        for(int pass=0;pass<3;pass++)
        {
            permanent.Update([game],7,outside);
            var cuts=permanent.Update([game],7,ink,pass==1?7:0,pass==2);
            if(!GameMask.Covers(cuts,inside) || permanent.Passing)
                throw new Exception($"game lost permanent coverage on pass {pass}");
        }
        Check(true,"the game hides every crossing even on its own support or while dragging");
    }

    private static void CheckCoverActivation()
    {
        var initial=new WindowPress();
        Check(!initial.Began(true) && !initial.Began(true) && !initial.Began(false) &&
            initial.Began(true) && !initial.Began(true) && !initial.Began(false) && initial.Began(true),
            "starting with a held button is silent and each new press produces one pulse");

        var app=new CoverWindow(7,77,new(0,0,120,80));
        var ink=new Rect(40,10,20,20);
        var outRight=new Rect(120,10,20,20);
        var center=new Point(50,20);
        var same=new WindowPassage();
        var button=new WindowPress();
        bool Press(bool down,Rect body)
        {
            var clicked=button.Began(down)?app.Id:0;
            return GameMask.Covers(same.Update([app],app.Id,body,clicked:clicked),center);
        }
        Check(!Press(false,ink) && Press(true,ink) && Press(true,ink) &&
            !Press(true,outRight) && !Press(true,ink) && !Press(false,ink) && Press(true,ink),
            "a second click on the focused window starts another pass but a held button cannot rearm it");

        var focus=new CoverWindow(8,88,new(-300,-200,50,40));
        var edges=new WindowPassage();
        edges.Update([focus,app],8,ink);
        Check(!GameMask.Covers(edges.Update([focus,app],8,ink,clicked:8),center) &&
            !GameMask.Covers(edges.Update([focus,app],8,outRight,clicked:7),center) &&
            !GameMask.Covers(edges.Update([focus,app],8,ink),center),
            "clicks elsewhere or at zero overlap do not arm a future ordinary pass");
        var corner=edges.Update([focus,app],8,new(119,79,20,20),clicked:7);
        Check(GameMask.PassThrough(corner,new(119.5,79.5),false) &&
            !GameMask.PassThrough(corner,new(120,79.5),false) &&
            !GameMask.PassThrough(corner,new(119.5,80),false),
            "a click while one corner overlaps clips that pixel and respects both open edges");

        // Identical bounds make identity and relative order the only signal.
        var front=app with {Id=9,Owner=99};
        var raised=new WindowPassage();
        raised.Update([focus,front,app],8,ink);
        Check(GameMask.Covers(raised.Update([focus,app,front],8,ink),center) && raised.Passing,
            "a nonactivating window moved above another window covers the pet without taking focus");
        raised.Update([focus,app,front],8,outRight);
        Check(!GameMask.Covers(raised.Update([focus,app,front],8,ink),center) && !raised.Passing,
            "a nonactivating promotion still ends at the first complete exit");
        var removed=new WindowPassage();
        removed.Update([focus,front,app],8,ink);
        Check(!GameMask.Covers(removed.Update([focus,app],8,ink),center) && !removed.Passing,
            "removing a preceding window changes an index without promoting the window behind it");
        var occluder=new CoverWindow(11,121,ink,false,false);
        var hidden=new WindowPassage();
        hidden.Update([focus,occluder,front,app],8,ink);
        hidden.Update([focus,occluder,app,front],8,ink,clicked:7);
        Check(!hidden.Passing && !GameMask.Covers(hidden.Update([focus,app,front],8,ink),center),
            "a promotion and click completely hidden by a tool leave no pending pass");
        var inserted=focus with {Id=10,Owner=100};
        var unchangedIndex=new WindowPassage();
        unchangedIndex.Update([focus,front,app],8,ink);
        Check(GameMask.Covers(unchangedIndex.Update([focus,inserted,app,front],8,ink),center),
            "a real order reversal is detected even if an unrelated insertion preserves the index");

        var game=app with {Game=true};
        var permanent=new WindowPassage();
        permanent.Update([focus,front,game],8,ink);
        Check(GameMask.Covers(permanent.Update([focus,game],8,ink),center) && !permanent.Passing &&
            GameMask.Covers(permanent.Update([focus,game],8,ink,clicked:7),center) && !permanent.Passing,
            "uncovering the game immediately masks the pet without a click or a one-pass event");
    }

    private static void CheckPassageRoom()
    {
        // Extreme silhouette edges are 20 and 100. A single physical
        // pixel of overlap at each end is enough to prevent a full exit.
        var room=new PassageRoom(20,100);
        var ink=new Rect(40,10,20,20);
        var p=new Point(50,20);
        var app=new CoverWindow(31,310,new(19,0,82,80));
        var left=app with {Bounds=new(20,0,81,80)};
        var right=app with {Bounds=new(19,0,81,80)};
        Check(!room.HasExit(app.Bounds) && room.HasExit(left.Bounds) && room.HasExit(right.Bounds),
            "the full body must fit at one end and exact edge contact leaves an exit");
        foreach(var edge in new[]{left,right})
        {
            var fitting=new WindowPassage();
            Check(!GameMask.Covers(fitting.Update([edge],31,ink,room:room),p) &&
                GameMask.Covers(fitting.Update([edge],31,ink,clicked:31,room:room,behindWithoutExit:false),p),
                $"a {(edge==left?"left":"right")} exit still allows a click-triggered pass when the option is off");
        }

        var stuck=new WindowPassage();
        Check(GameMask.PassThrough(stuck.Update([app],31,ink,room:room),p,false) &&
            GameMask.Covers(stuck.Update([app],31,ink,room:room),p),
            "the default hides a pet from the first frame when it cannot fully exit");
        Check(!GameMask.Covers(stuck.Update([app],31,ink,room:room,behindWithoutExit:false),p) &&
            !GameMask.Covers(stuck.Update([app],31,ink,clicked:31,room:room,behindWithoutExit:false),p) &&
            GameMask.Covers(stuck.Update([app],31,ink,room:room,behindWithoutExit:true),p),
            "the no-exit preference takes effect immediately in both directions and overrides repeat clicks");
        Check(stuck.Update([],0,ink,room:room).Length==0 && !stuck.Passing,
            "closing or minimizing an inescapable ordinary window restores the pet");

        var shrink=new WindowPassage();
        shrink.Update([app],31,ink,room:room);
        Check(GameMask.Covers(shrink.Update([left],31,ink,room:room),p),
            "shrinking an ordinary window while still covered keeps the current passage");
        shrink.Update([left],31,new Rect(0,10,20,20),room:room);
        Check(!GameMask.Covers(shrink.Update([left],31,ink,room:room),p),
            "once fully clear of the restored window the pet can walk in front again");
        var shortWindow=app with {Bounds=new(19,0,21,80)};
        var clear=new WindowPassage();
        clear.Update([app],31,ink,room:room);
        Check(!GameMask.Covers(clear.Update([shortWindow],31,ink,room:room),p) &&
            !GameMask.Covers(clear.Update([shortWindow],31,new(20,10,20,20),room:room),new(25,20)),
            "a resize exposing the whole pet ends the passage before it walks back in");
        var exempt=new WindowPassage();
        exempt.Update([app],31,ink,room:room,behindWithoutExit:false);
        Check(!GameMask.Covers(exempt.Update([left],31,ink,room:room,behindWithoutExit:false),p),
            "restoring a previously exempt window does not start an ordinary passage");

        // The OS maximized flag overrides an apparent gap in the measured bounds.
        var maximized=left with {Maximized=true};
        var full=new WindowPassage();
        Check(GameMask.Covers(full.Update([maximized],31,ink,room:room),p) &&
            GameMask.Covers(full.Update([maximized],31,ink,room:room,behindWithoutExit:false),p) &&
            GameMask.Covers(full.Update([maximized],31,ink,room:room),p),
            "a maximized ordinary window masks independently of the no-exit preference");
        var tool=maximized with {Ordinary=false};
        Check(GameMask.Covers(new WindowPassage().Update([tool],31,ink,room:room,behindWithoutExit:false),p),
            "a maximized tool masks even without an ordinary walking surface");

        var game=app with {Game=true,Ordinary=false};
        var always=new WindowPassage();
        foreach(bool enabled in new[]{false,true,false})
            if(!GameMask.PassThrough(always.Update([game],31,ink,room:room,behindWithoutExit:enabled),p,false))
                throw new Exception($"no-exit game lost permanent masking, preference={enabled}");
        Check(GameMask.PassThrough(always.Update([game with {Maximized=true}],31,ink,
            room:room,behindWithoutExit:false),p,false),
            "a game with no exit always masks drawing and new clicks even with the preference off");
    }

    private static void CheckPriorityMasks()
    {
        var monitor=new Rect(-1280,-30,1280,800);
        var work=new Rect(-1240,-30,1240,740);
        var normal=new Rect(-1239,-30,1239,740);
        var ink=new Rect(-140,677,56,48);
        var pointer=new Point(-100,696);
        var front=new CoverWindow(4,13,ink);
        var body=new WindowPassage();
        var full=new CoverWindow(5,14,normal,Maximized:true,Monitor:monitor);
        Check(CoverWindow.FillsDisplay(normal,work,monitor,true) &&
            !CoverWindow.FillsDisplay(normal,work,monitor,false) &&
            CoverWindow.FillsDisplay(work,work,monitor,false) &&
            CoverWindow.FillsDisplay(monitor,work,monitor,false) &&
            !CoverWindow.FillsDisplay(new(0,-30,1280,800),work,monitor,true) &&
            !CoverWindow.FillsDisplay(normal,default,monitor,false),
            "maximize flag, exact work area and borderless screens qualify but a one-pixel gap or neighbour does not");
        var cuts=body.Update([front,full],4,ink,5,held:true,behindWithoutExit:false);
        Check(body.CoversBody && body.PartialCover==0 && !body.Passing &&
            GameMask.PassThrough(cuts,pointer,false) && !GameMask.PassThrough(cuts,pointer,true) &&
            GameMask.Covers(cuts,new(-1280,-30)) && GameMask.Covers(cuts,new(-1,769)) &&
            !GameMask.Covers(cuts,new(0,769)) && !GameMask.Covers(cuts,new(-1281,0)),
            "a smaller foreground app, current support and drag never punch holes in the maximized display or its taskbar");
        var restored=full with {Maximized=false};
        Check(body.Update([front,restored],4,ink,behindWithoutExit:false).Length==0 &&
            !body.CoversBody && !body.OverlapsBody,"restoring a maximized app drops its mask without a stale one-pass event");
        var other=new Rect(0,0,1920,1080);
        var moved=full with {Bounds=other,Monitor=other};
        cuts=body.Update([moved,full],4,ink,behindWithoutExit:false);
        Check(GameMask.Covers(cuts,pointer) && GameMask.Covers(cuts,new(2,1060)) &&
            !GameMask.Covers(cuts,new(-1,780)),"two maximized monitors retain distinct edges and origins");
        cuts=body.Update([moved],4,ink,behindWithoutExit:false);
        Check(!body.OverlapsBody && !GameMask.Covers(cuts,pointer) && GameMask.Covers(cuts,new(2,1060)) &&
            body.Update([],0,ink).Length==0,"minimizing or closing one maximized window leaves the other monitor alone");

        var none=new CoverPolicy(false,false);
        var selected=none.ForOwner(14,14);
        var app=new CoverPolicy(false,true);
        var game=new CoverPolicy(true,false);
        Check(selected.Excluded && selected.Blocks(false) && !none.ForOwner(15,14).Blocks(true) &&
            !none.ForOwner(0,0).Excluded && app.ForOwner(15,14).Excluded && app.Blocks(false) &&
            game.Blocks(true) && !game.Blocks(false) && !game.Excluded && game.ForOwner(14,14).Blocks(false),
            "per-window selection checks its owner while app rules and game-only climbing stay independent");
        Check(none.AcceptLayer(true,254,2,out var needsFull) && needsFull &&
            none.AcceptLayer(true,230,2,out needsFull) && needsFull &&
            none.AcceptLayer(true,255,2,out needsFull) && !needsFull,
            "uniform opacity below 255 requires a full ordinary window instead of discarding it");
        Check(!none.AcceptLayer(true,10,2,out _) && !none.AcceptLayer(true,254,3,out _) &&
            !none.AcceptLayer(false,0,0,out _) && !game.AcceptLayer(true,0,2,out _) &&
            game.AcceptLayer(false,0,0,out needsFull) && !needsFull &&
            selected.AcceptLayer(true,230,2,out needsFull) && !needsFull,
            "unknown, keyed and near-invisible layers stay out without changing game or manual cover policy");
        var excluded=restored with {Excluded=selected.Excluded,Bounds=new(-120,658,62,79)};
        var plain=excluded with {Excluded=false};
        var room=new PassageRoom(-110,-85);
        body.Update([front,plain],4,ink,room:room,behindWithoutExit:false);
        for(int pass=0;pass<4;pass++)
        {
            var outside=new Rect(pass%2==0 ? -260:-51,677,42,48);
            body.Update([front,excluded],4,outside,behindWithoutExit:false);
            cuts=body.Update([front,excluded],4,ink,pass==1?5:0,pass==2,room:room,behindWithoutExit:false);
            if (!body.OverlapsBody || body.CoversBody || body.PartialCover!=0 ||
                !GameMask.PassThrough(cuts,pointer,false) || GameMask.Covers(cuts,new(-121,696)))
                throw new Exception("excluded window failed to clip crossing "+pass);
        }
        Check(true,"an explicitly excluded window clips exactly its own rectangle on every pass, behind a foreground window too");
        Check(body.Update([front,plain],4,ink,room:room,behindWithoutExit:false).Length==0 &&
            !body.OverlapsBody,"removing a rule while overlapping restores ordinary behaviour immediately");

        var random=new Random(88);
        for(int run=0;run<48;run++)
        {
            var windows=new GameLayer[random.Next(3,14)];
            for(int i=0;i<windows.Length;i++)
            {
                bool forced=i==1 || random.Next(4)==0;
                windows[i]=new(new Rect(random.Next(-18,10),random.Next(-12,6),
                    random.Next(1,20),random.Next(1,16)),forced || random.Next(2)==0,forced);
            }
            CheckMaskPixels(windows,run,1+.25*(run%5));
        }
        Check(true,"48 mixed-DPI priority layouts agree pixel for pixel with the independent input and coverage oracle");
    }
}
