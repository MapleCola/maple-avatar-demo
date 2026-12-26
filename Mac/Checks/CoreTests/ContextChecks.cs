using System.Windows;
using Phase=Avatar.Walker.PointerPhase;

namespace Avatar;

internal static class ContextChecks
{
    private sealed class Desk(DesktopArea area):IEnvironmentSource
    {
        internal uint? Idle=0;
        internal WorkKind Kind=WorkKind.Writing;
        internal Rect? Bounds=area.Work;
        internal nint Focus=1;
        internal Point? Cursor;
        internal bool Protected;
        internal int Reads,Positions,Kinds,Frames;
        public Reading Read(){Reads++;return new(area,Idle);}
        public nint ActiveWindow(double now)=>Focus;
        public WorkKind ActiveWork(double now){Kinds++;return Kind;}
        public Rect? ActiveWorkFrame(double now){Frames++;return Bounds;}
        public Point? OpenPointer(double now){Positions++;return Cursor;}
        public bool PointerBlocked(Rect area)=>Protected;
    }

    private static void Classification()
    {
        foreach(var (name,kind) in new[]{
            ("winword",WorkKind.Writing),("Code.EXE",WorkKind.Development),
            ("Photoshop.exe",WorkKind.Drawing),("Adobe Premiere Pro",WorkKind.Editing),
            ("Minecraft.Windows.exe",WorkKind.Game),("MapleStory",WorkKind.Maple)})
            Checks.Check(WorkContext.Windows(name)==kind,"context · exact process category "+kind);
        Checks.Check(new string?[]{null,"","chrome","msedge.exe","firefox","steam","NexonLauncher",
            @"C:\Tools\Code.exe","Code.exe.exe","MapleStoryHelper","notepad++","Photoshop Helper"}
            .All(name=>WorkContext.Windows(name)==WorkKind.Unknown),
            "context · unavailable, browser, launcher, path and substring matches stay unknown");
    }

    private static void Evidence()
    {
        var pace=new UserPace();
        pace.Observe(10.5,450);
        bool initial=pace.HasRecentInput(10.5,10);
        pace.Observe(10.6,100);
        bool fresh=pace.HasRecentInput(10.6,10) && !pace.HasRecentInput(10.59,10) &&
            !pace.HasRecentInput(11.11,10);
        pace.Observe(10.7,null);
        Checks.Check(!initial && fresh && !pace.HasRecentInput(10.7,10),
            "context · a stop alone, stale samples, clock reversal and missing input cannot imply activity");

        var d=new Desk(new DesktopArea(new Rect(-2000,0,2000,1200),2)){Bounds=new Rect(-900,100,400,300)};
        var scene=new Scene(d);
        double now=1;
        bool Yield(double x=-600,double y=200)=>WorkContext.YieldPointer(scene,new Point(x,y),now,0);
        scene.Update(now);
        Checks.Check(Yield() && Yield(-308) && !Yield(-307) && !Yield(-350,550),
            "context · 96 DIP around the actual frame, with scaled edges and round corners");
        foreach(var kind in Enum.GetValues<WorkKind>())
        {
            d.Kind=kind;
            d.Focus++;
            scene.Update(now+=.01);
            bool expected=kind is WorkKind.Writing or WorkKind.Development or WorkKind.Drawing or WorkKind.Editing;
            if(Yield()!=expected || scene.Work!=kind)throw new Exception("focus swap lost "+kind);
        }
        d.Kind=WorkKind.Development;
        d.Bounds=new Rect(-1800,100,400,300);
        d.Focus++;
        scene.Update(now+=.01);
        bool moved=!Yield() && Yield(-1600);
        d.Bounds=null;
        scene.Update(now+=.01);
        Checks.Check(moved && !Yield(-1600),"context · foreground changes replace the old frame immediately, including lost bounds");
    }

    // Reuse the existing real walker and its initial frame. Keep the feet
    // planted while observing so a timeout cannot pass merely by walking away.
    private sealed class Stop
    {
        internal readonly PointerPlayChecks.Stage Stage;
        internal readonly Desk Input;
        private readonly Scene scene;
        internal Walker Pet=>Stage.Pet;
        internal Stop(bool automatic=true)
        {
            Stage=new PointerPlayChecks.Stage(automatic:automatic);
            Input=new Desk(Stage.Area){Cursor=Stage.At(-135,65)};
            scene=new Scene(Input);
        }
        internal bool Observe(int count)
        {
            bool played=false;
            for(int i=0;i<count;i++)
            {
                Stage.Now+=.025;
                scene.Update(Stage.Now);
                Pet.ObservePointer(scene,Stage.Area,Stage.Now,true);
                played|=Pet.PlayingPointer;
            }
            return played;
        }
    }

    private static void Visits()
    {
        var group=new PointerPlayChecks.Stage(6,warm:false);
        var input=new Desk(group.Area){Cursor=group.At(-135,65)};
        var scene=new Scene(input);
        foreach(var pet in group.Pets)pet.Place(group.Pet.Route,group.Pet.X,false);
        for(int i=0;i<40;i++)
        {
            group.Now+=.025;
            scene.Update(group.Now);
            foreach(var pet in group.Pets)pet.ObservePointer(scene,group.Area,group.Now,true);
        }
        Checks.Check(group.Pets.All(p=>p.PointerCue.Id!=0 && !p.PlayingPointer) &&
            input.Positions==40 && input.Reads<=7 && input.Kinds is >0 and <=7 && input.Frames==input.Kinds,
            "context · six observers share one cursor sample per tick and one foreground decision per poll");

        var brief=new Stop();
        bool held=!brief.Observe(32);
        brief.Input.Idle=1000;
        bool released=brief.Observe(16);
        brief.Input.Idle=0;
        brief.Observe(12);
        Checks.Check(held && released && brief.Pet.PlayingPointer,
            "context · a short pause defers one new visit without canceling a visit already underway");

        var longStop=new Stop();
        bool quiet=!longStop.Observe(112);
        longStop.Input.Idle=null;
        Checks.Check(quiet && !longStop.Observe(50) && longStop.Input.Reads<30 &&
            longStop.Input.Kinds is >0 and <35 && longStop.Input.Frames<=longStop.Input.Kinds,
            "context · sustained input expires the invitation with shared idle sampling and bounded focus checks");

        var again=new Stop();
        again.Input.Kind=WorkKind.Unknown;
        bool first=again.Observe(24);
        again.Input.Cursor=null;
        again.Observe(2);
        again.Input.Kind=WorkKind.Editing;
        again.Input.Cursor=again.Stage.At(-90,65);
        bool deferred=!again.Observe(120);
        again.Input.Idle=1000;
        Checks.Check(first && deferred && !again.Observe(120),
            "context · a deferred stop during revisit cooldown cannot return after expiry");

        var swipe=new Stop();
        swipe.Observe(1);
        swipe.Input.Cursor=swipe.Stage.At(20,65);
        swipe.Observe(1);
        var manual=new Stop(false);
        var game=new Stop();
        game.Input.Protected=true;
        var missing=new Stop();
        missing.Input.Idle=null;
        Checks.Check(swipe.Pet.PointerState==Phase.Flinch && !manual.Observe(40) && manual.Input.Positions==0 &&
            !game.Observe(40) && game.Input.Kinds==0 && missing.Observe(40),
            "context · fast passes, manual mode, game masks and ordinary fallback retain priority");
    }

    private static void SampleAge()
    {
        const double time=-0x54494D45;
        double[] Packet(double idle,params double[] suffix) =>
            [idle,0,1,1,0,0,0,0, -1000,30,1000,720,-1000,0,1000,780,
             42,0,-700,80,300,400, 0,17,11,42,-0x46524F4E,1,-0x574F524B,2, ..suffix];
        var src=new WindowsSource();
        var scene=new Scene(src);
        var frame=new Rect(-700,80,300,400);
        Checks.Check(src.Sync(Packet(0)) && src.Read().IdleMs==0 && src.Sync([]) &&
            src.Read().IdleMs==null && src.Foreground==frame && !src.HasWindowInventory,
            "context · failed inventory keeps the mask and revokes old input");
        Checks.Check(src.Sync(Packet(-1,time,9)) && src.Read().IdleMs==null &&
            src.ActiveWork(9)==WorkKind.Development && src.ActiveWorkFrame(9)==frame,
            "context · unavailable idle age is not a fresh input event");
        Checks.Check(src.Sync(Packet(0,time,10)) && src.ActiveWorkFrame(9.99)==null &&
            src.ActiveWork(10)==WorkKind.Development && src.SyncPointer([10.1,-370,150]) &&
            src.OpenPointer(10.1).HasValue,"context · clock reversal does not qualify a future observation");
        scene.Update(10);
        scene.Update(10.2);
        Checks.Check(!scene.HasRecentInput(10.2,10) && scene.HasRecentInput(10.2,9.8) &&
            !WorkContext.YieldPointer(scene,new Point(-370,150),10.2,10),
            "context · a delayed second read does not turn the stop itself into more input");
        scene.Update(10.55);
        Checks.Check(!scene.HasRecentInput(10.55,9.8) && scene.Work==WorkKind.Unknown && scene.WorkFrame==null &&
            src.Foreground==frame && src.SyncPointer([10.55,-370,150]) && src.OpenPointer(10.55)==null,
            "context · expired desktop sample cannot grant work, input or pointer evidence");
        Checks.Check(src.Sync(Packet(20,time,10.56)) && src.SyncPointer([10.56,-370,150]) &&
            src.OpenPointer(10.56).HasValue && !src.Sync(Packet(0,time,-1)) &&
            src.ActiveWork(10.56)==WorkKind.Unknown && src.OpenPointer(10.56)==null &&
            !src.Sync(Packet(0,time)), "context · fresh packet recovers and malformed timestamps revoke evidence");

        double[] geometry=Packet(150)[..^5];
        double[] popup=[39,8,75,170,214,20,1];
        double[][] focus=[[],[42,-0x46524F4E,1],[42,-0x46524F4E,1,-0x574F524B,2]];
        foreach(var menu in new[]{Array.Empty<double>(),popup})
        foreach(var front in focus)
            Checks.Check(src.Sync([..geometry,..menu,..front,time,20]) &&
                src.Read(20.125).IdleMs==275 && src.Read(20.5).IdleMs==null &&
                src.ObservePopup(20,default).Id==(menu.Length==0?0:39) &&
                src.Foreground==(front.Length>0 ? frame:null) &&
                src.ActiveWork(20)==(front.Length==5 ? WorkKind.Development:WorkKind.Unknown),
                $"context · timestamped desktop preserves popup={menu.Length>0} and focus fields={front.Length}");
        Checks.Check(src.SyncPointer([20,-370,150]) && src.OpenPointer(20).HasValue &&
            src.SyncPointer([20,0,150]) && src.OpenPointer(20)==null &&
            src.SyncPointer([20,-370,750]) && src.OpenPointer(20)==null &&
            src.SyncPointer([20,-700,80]) && src.OpenPointer(20)==null &&
            src.SyncPointer([19.99,-370,150]) && src.OpenPointer(20)==null,
            "context · right and bottom edges, foreground and pre-inventory cursor samples stay unavailable");
    }

    internal static void Run()
    {
        Classification();
        SampleAge();
        Evidence();
        Visits();
    }
}
