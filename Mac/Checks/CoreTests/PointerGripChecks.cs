using System.Windows;
using Stage=Avatar.PointerPlayChecks.Stage;

namespace Avatar;

internal static class PointerGripChecks
{
    private enum Release { Tap, Drag, Cancel }

    private static void Exercise(Release release,bool warm,double dpi,int wait)
    {
        var s=new Stage(warm:warm,dpi:dpi);
        var pet=s.Pet;
        var driver=s.Drivers[0];
        var drag=new DirectDrag(s.Scene);
        var ordinary=Sample.Make(new Library().Groups[0][0]);
        Frame? air=null;
        SpriteLayout Draw()
        {
            var at=s.Last[0];
            var layout=SpriteLayout.Plan(driver.DisplayArea,at,ordinary,at.Picture(air),actor:pet,now:s.Now);
            driver.RecordDrawing(layout.Center,layout.ContactY);
            return layout;
        }
        s.Input.Position=s.At(-135,153);
        if(!s.Until(Walker.PointerPhase.Air))throw new Exception("pointer hop not reached");
        for(int i=0;i<7;i++)s.Frame();
        air=s.Last[0].Action.Extra;
        var before=Draw();
        var pose=s.Last[0].Action.Pose;
        var scale=s.Last[0].Path.Scale;
        var floor=pet.Route.Platform.Floor;
        Point point=default;
        int[] pixel=[0];
        for(double y=before.Ink.Top+.5;y<before.Ink.Bottom && !drag.Pressed;y++)
            for(double x=before.Ink.Left+.5;x<before.Ink.Right && !drag.Pressed;x++)
            {
                point=new Point(x,y);
                drag.Press(pet,point,before,scale,pose,dpi,s.Now,pixel);
            }
        if(floor-before.ContactY<20*dpi || !drag.Pressed)throw new Exception("missed visible midair body");
        s.Input.Position=null;
        for(int i=0;i<wait;i++)
        {
            if(!drag.Track(pet,driver,point with {X=point.X+2},s.Now))throw new Exception("lost press");
            s.Frame();
            var held=Draw();
            if(held.ContactY!=before.ContactY || held.Center!=before.Center || held.Image!=before.Image ||
               s.Last[0].Action.Pose.Right!=pose.Right || s.Space.Moving || pet.PlayingPointer || s.Loads!=0)
                throw new Exception($"press shifted before threshold on tick {i}: {before.ContactY} -> {held.ContactY}");
        }
        if(release==Release.Drag)
        {
            point=point with {X=point.X+8};
            if(!drag.Track(pet,driver,point,s.Now))throw new Exception("drag threshold missed");
            s.Frame();
            var grabbed=Draw();
            if(!s.Space.IsHeld(pet) || grabbed.ContactY!=before.ContactY || grabbed.Center!=before.Center+8)
                throw new Exception("grip did not retain the pressed pixel");
        }
        if(release==Release.Cancel)drag.End(pet,driver);
        else drag.Finish(pet,driver,s.Scene,point,s.Now);
        drag.End(pet,driver); // capture loss may follow button-up
        double previous=before.ContactY;
        bool fell=false,landed=false;
        for(int i=0;i<50;i++)
        {
            s.Frame();
            double y=Draw().ContactY;
            if(y<previous || y-previous>14*dpi || y>floor || pet.PlayingPointer || pet.PointerDown || s.Space.Moving)
                throw new Exception($"{release} interrupted descent on tick {i}: {previous} -> {y}");
            previous=y;
            fell|=y>before.ContactY && y<floor;
            if(!pet.InTransit && y==floor){landed=true;break;}
            if(s.Last[0].Action.Gesture)throw new Exception("tap responded before landing");
            if(release!=Release.Drag && s.Last[0].AirFrame)
                throw new Exception("pointer release requested ordinary flight art");
        }
        bool tap=release==Release.Tap;
        Checks.Check(fell && landed && !pet.AwaitingLanding && !pet.FinishingDrop && !drag.Pressed &&
            s.Last[0].Action.Gesture==tap && pet.Touching==tap && (release!=Release.Cancel || s.Loads==0),
            $"pointer · {release} during a hop preserves contact and lands before feedback (cached={warm}, dpi={dpi}, held ticks={wait})");
    }

    private sealed class Desk(DesktopArea area,WorkKind kind,Point point):IEnvironmentSource
    {
        internal Point? Cursor=point;
        internal uint Idle;
        public Reading Read()=>new(area,Idle);
        public Point? OpenPointer(double now)=>Cursor;
        public WorkKind ActiveWork(double now)=>kind;
        public Rect? ActiveWorkFrame(double now)=>area.Work;
        public nint ActiveWindow(double now)=>1;
    }

    // Mouse down, optional move and release all fit between two desktop
    // samples. The host never reports a missing cursor for that brief grip.
    private static void BetweenFrames(Release release,WorkKind kind)
    {
        var s=new Stage();
        var pet=s.Pet;
        var driver=s.Drivers[0];
        var at=s.Last[0];
        var draw=SpriteLayout.Plan(s.Area,at,Sample.Make(new Library().Groups[0][0]),null);
        var point=new Point(draw.Center,draw.ContactY-32*at.Path.Scale);
        var input=new Desk(s.Area,kind,point);
        var scene=new Scene(input);
        var drag=new DirectDrag(scene);
        // Keep the same body under the cursor during the initial observation.
        for(int i=0;i<63;i++)
        {
            scene.Update(s.Now+=.025);
            pet.ObservePointer(scene,s.Area,s.Now,true);
        }
        long stop=pet.PointerCue.Id;
        if(pet.PlayingPointer || !pet.PointerCue.Pending(stop,s.Now) ||
            !drag.Press(pet,point,draw,at.Path.Scale,at.Action.Pose,1,s.Now,new int[1]))
            throw new Exception("expected a visible pet and a deferred pointer visit");
        if(release==Release.Drag && (!drag.Track(pet,driver,point with {X=point.X+12},s.Now) ||
            !s.Space.IsHeld(pet)))throw new Exception("round trip never claimed the pet");
        if(release==Release.Cancel)drag.End(pet,driver);
        else drag.Finish(pet,driver,scene,point,s.Now);
        void Tick()
        {
            input.Idle+=25;
            scene.Update(s.Now+=.025);
            driver.Advance(scene,s.Area,pet,default,false,false,.025,s.Now);
        }
        for(int i=0;i<130;i++)
        {
            Tick();
            if(pet.PlayingPointer)throw new Exception($"{kind} · {release} restarted a deferred stop");
        }
        input.Cursor=null;
        Tick();
        input.Cursor=s.At(pet.X>pet.Route.Center ? -75:75,65);
        for(int i=0;i<45 && !pet.PlayingPointer;i++)Tick();
        Checks.Check(pet.PlayingPointer && pet.PointerCue.Id!=stop,
            $"pointer · {kind} · {release} between frames dismisses only the old stop");
    }

    internal static void Run()
    {
        foreach(var release in Enum.GetValues<Release>())
        {
            foreach(var kind in new[]{WorkKind.Writing,WorkKind.Development,WorkKind.Drawing,WorkKind.Editing})
                BetweenFrames(release,kind);
            Exercise(release,true,1,10);
            Exercise(release,false,1.5,0);
            Exercise(release,false,2,15);
        }
    }
}
