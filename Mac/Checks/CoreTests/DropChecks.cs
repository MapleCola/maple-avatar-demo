using System.Windows;
namespace Avatar;
internal static partial class Checks
{
    private static Tour Still(World world)
    {
        var t=new Tour(world,118);
        t.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off);
        t.Tick();
        return t;
    }
    private static void CheckRelease()
    {
        var w=new World();
        var ledge=w.Edge(19,280,540,900,340);
        var low=w.Edge(20,220,880,1100);
        w.Windows=[ledge,low];
        var t=Still(w);
        var image=Sample.Make(new Library().Groups[0][0]);
        t.Drop(710,566,image);
        Check(t.At.Foot is {Mode:TravelMode.Land,Ground.Id:19,Y:540,X:710},
            "drop 26 points into the title strip lands at the feet, even with all activities off");
        for(int i=0;i<30;i++) t.Tick();
        Check(t.At.Foot is {Mode:TravelMode.Walking,Ground.Id:19,Y:540,X:710},
            "drop stays on selected ledge after the first recheck");
        w.Windows=[ledge with {Frame=new(325,565,900,340)},low];
        for(int i=0;i<12;i++)t.Tick();
        Check(t.At.Foot is {Ground.Id:19,Y:565,X:755},"drop follows moving support in window coordinates");
        w.Windows=[low];
        t.WaitFor(()=>t.At.Foot is {Mode:TravelMode.Walking,Ground.Id:20},50);
        Check(t.At.Foot.Y==880 && t.At.Foot.X==755,"drop recovers to next visible support after close");
        w.Windows=[ledge with {Frame=new Rect(280,540,900,80)},low];
        DropSite At(double x,double y)=>DropPlacement.Choose(t.Scene,w.Floor,new(x,y),body71,0,solo:true);
        Check(At(720,340) is {Near:false,Area.Target:19} && At(720,573).Area.Target==20,
            "drop from above falls naturally and a deep overlap never pulls up");
        w.Windows=[w.Edge(11,500,320,340,250),ledge,low];
        Check(At(710,550).Area.Target==0,"drop rejects both a covered torso and a covered landing below");
        w.Windows=[ledge];
        w.Block=new(true,new(615,430,120,120));
        for(int i=0;i<5;i++) t.Tick();
        Check(At(715,555).Area.Target==0,"drop avoids a foreground popup over the body");
        w.Block=default;
        for(int i=0;i<5;i++) t.Tick();
        w.Windows=[w.Edge(12,300,540,380,230)];
        t.WaitFor(()=>t.At.Foot.Mode==TravelMode.Walking && t.At.Foot.Ground.Id==0,50);
        t.Drop(490,540,image);
        for(int i=0;i<15;i++)t.Tick();
        Check(t.At.Foot is {Ground.Id:12,Y:540,X:490} && t.At.Path.Scale==2,
            "manual ledge fits full body and a short walk without shrinking");
        w.Windows=[w.Edge(12,300,540,230,230)];
        Check(At(405,540).Area.Target==0,"drop refuses a ledge narrower than the body");
        var highDpi=new World {Floor=new(new Rect(-2560,-120,2560,1500),1.5)};
        highDpi.Windows=[highDpi.Edge(77,-2240,545,1280,380)];
        var s=Still(highDpi);
        s.Drop(-1700,593,image);
        Check(s.At.Foot is {Ground.Id:77,Y:545,X:-1700},
            "drop handles exactly 32 logical pixels on a negative-origin 150% display");
        Check(DropPlacement.Choose(s.Scene,highDpi.Floor,new(-1700,594),body71,0).Area.Target==0,
            "drop rejects deeper overlaps even at 150 percent");
        Check(DropPlacement.Choose(s.Scene,highDpi.Floor,new(-1700,561),body71,0,false).Area.Target==0,
            "drop tolerance never pulls an accidental fall upwards");
        var popup=new World {Windows=[ledge]};
        var late=Still(popup);
        popup.Block=new(true,new(600,480,180,100));
        late.Drop(700,546,image);
        Check(late.At.Foot.Ground.Id==0,"drop samples a new popup even before the usual read interval");
    }

    private static void CheckMovedWindow()
    {
        var w=new World();
        w.Windows=[w.Edge(71,90,650,1000)];
        var t=Still(w);
        for(int i=0;i<8;i++)t.Tick();
        var x=t.Actor.X;
        w.Moving=true;
        w.Windows=[w.Edge(71,x-410,1008,820)];
        t.Tick(.2);
        Check(t.At.Foot.Ground.Id==0,"moving window does not grab on the first moving frame");
        for(int i=0;i<10;i++)t.Tick();
        Check(t.At.Foot.Ground.Id==0,"moving window paused with mouse held is not a drop");
        w.Moving=false;
        for(int i=0;i<10;i++)t.Tick();
        Check(t.At.Foot.Ground.Id==71 && t.At.Foot.Y==1008 && t.At.Foot.X==x,
            "settled window directly under stationary feet becomes the new support");
        var scans=w.Scans;
        for(int i=0;i<40;i++)t.Tick();
        Check(w.Scans==scans,"settled window placement is consumed once without polling the window list");
        w.Windows=[w.Edge(73,x-410,985,820)];
        for(int i=0;i<30;i++)t.Tick();
        Check(t.At.Foot.Ground.Id==0,"focus and support loss never snap to an unrelated higher window");
        w.Windows=[w.Edge(74,x-410,1011,820),w.Windows[0]];
        for(int i=0;i<20;i++)t.Tick();
        Check(t.At.Foot.Ground.Id==0,"a new foreground window does not by itself pick up a pet");
    }
}
