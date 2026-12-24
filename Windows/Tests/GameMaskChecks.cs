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
