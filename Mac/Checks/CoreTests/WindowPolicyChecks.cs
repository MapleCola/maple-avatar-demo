namespace Avatar;

internal static partial class Checks
{
    private static void CheckWindowPolicy()
    {
        var source=new WindowsSource();
        // One foreground window stays unchanged. A separate window (22)
        // covers the whole edge of window 33 even while excluded (handle 0).
        void Load(bool excluded,int revision) => source.Sync([
            0,0,1,3,0,0,0,0, 0,39,1800,1056,0,0,1800,1169,
            11,0,0,650,520,300, excluded?0:22,0,680,335,950,585,
            33,0,875,610,610,210, 0,17,revision]);
        Load(false,1);
        var scene=new Scene(source);
        var home=source.Display(17)!.Value;
        var path=WalkTrack.Place(home,body71,0,out _,true);
        var floor=Ground.Of(Corridor.For(home,path,false));
        bool Survey(double now,bool excluded)
        {
            scene.Update(now);
            using var survey=scene.Survey(home);
            var edges=VisibleEdges.All(scene,home,body71,0,true,100).ToArray();
            var rails=FrameRoute.Routes(scene,home,body71,0,100,floor,true,sideOnly:true);
            var drop=DropPlacement.Choose(scene,home,new(1130,335),body71,0,solo:true);
            return scene.Area?.Target==11 && edges.Any(e=>e.Area.Target==11) &&
                !edges.Any(e=>e.Area.Target==33) && edges.Any(e=>e.Area.Target==22)!=excluded &&
                rails.Any(r=>r.Area.Target==22)!=excluded && scene.Available(22)!=excluded &&
                drop.Area.Target==(excluded?0:22);
        }
        Check(Survey(1,false),"initial background window offers a jump, rail and direct drop");
        Load(true,2);
        Check(Survey(1.025,true),"a rule edit invalidates the cached survey while retaining rear occlusion");
        Load(false,3);
        Check(Survey(1.050,false),"removing the rule restores a usable edge on the next frame");

        var pet=new Tour(new World(),118,time:1.05,scene:scene);
        pet.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        pet.Tick();
        pet.Drop(1130,335,Sample.Make(new Library().Groups[0][0]));
        pet.WaitFor(()=>pet.At.Foot is {Mode:TravelMode.Walking,Ground.Id:22},20);
        Load(true,4);
        pet.WaitFor(()=>pet.At.Foot is {Mode:TravelMode.Walking,Ground.Id:0},40);
        Check(pet.At.Foot.Y==1095 && !pet.Space.Avoids(22),
            "excluding an occupied window releases support without recording a manual pull-down");
        CheckForegroundGeometry();
    }

    private static void CheckForegroundGeometry()
    {
        const double marker=-0x46524F4E;
        double[] a=[42,0,-350.5,210,336.75,140],b=[0,0,-800,160,505,520];
        double[] popup=[39,8,75,170,214,2.5,1];
        double[] Packet(double[] first,double[] second,params double[] suffix) =>
            [0,0,1,2,0,0,0,0, -1000,30,1000,720,-1000,0,1000,780, ..first, ..second, 0,17,11, ..suffix];
        var source=new WindowsSource();
        var scene=new Scene(source);
        var normal=new System.Windows.Rect(-350.5,210,336.75,140);
        var excluded=new System.Windows.Rect(-800,160,505,520);
        Check(source.Sync(Packet(a,b)) && scene.ForegroundFrame==null &&
              source.Sync(Packet(a,b,42)) && scene.ForegroundFrame==normal && source.ActiveWindow(0)==42,
              "legacy snapshots with and without active window ID remain readable");
        Check(source.Sync(Packet(a,b,[..popup,42,marker,1])) && source.ObservePopup(2.5,default).Id==39 &&
              scene.ForegroundFrame==normal && source.Follow(42)?.Frame==normal &&
              source.Sync(Packet(b,a,42,marker,2)) && scene.ForegroundFrame==normal,
              "an explicit front slot follows the same document through reordering and a popup");
        Check(source.Sync(Packet(b,a,0,marker,1)) && scene.ForegroundFrame==excluded &&
              source.ActiveWindow(0)==0 && source.Follow(42)?.Frame==normal &&
              source.Sync(Packet(a,b,0,marker,2)) && scene.ForegroundFrame==excluded,
              "an active non-boardable window still protects its rectangle without excluding a sibling");
        Check(!source.Sync(Packet(a,b,42,marker,2)) && !source.Sync(Packet(a,b,42,marker)) &&
              !source.Sync(Packet(a,b,42,marker,0)) && !source.Sync(Packet(a,b,42,marker,1.5)) &&
              !source.Sync(Packet(a,b,42,marker,3)) && !source.Sync(Packet(a,b,42,marker,double.NaN)) &&
              !source.Sync(Packet(a,b,42,marker,double.MaxValue)) && scene.ForegroundFrame==excluded,
              "stale IDs, truncated, fractional and out-of-range foreground slots are rejected");
        Check(!source.Sync(Packet([42,1,0,0,40,40],b,42,marker,1)) &&
              !source.Sync(Packet([42,0,0,0,0,40],b,42,marker,1)) &&
              !source.Sync(Packet([42,0,double.MaxValue,0,double.MaxValue,40],b,42,marker,1)) &&
              !source.Sync(Packet([42.5,0,0,0,40,40],b,42.5,marker,1)) && scene.ForegroundFrame==excluded,
              "invalid front display, dimensions, overflowing extent and noninteger ID preserve the last frame");
        Check(source.Sync(Packet(a,b,42,marker+1,1)) && scene.ForegroundFrame==null &&
              source.Sync(Packet(a,b,[..popup,42])) && scene.ForegroundFrame==normal &&
              source.Sync(Packet(a,b)) && scene.ForegroundFrame==null,
              "only the marked extension resolves a front slot, and losing focus clears the rectangle");
        const double work=-0x574F524B;
        Check(source.Sync(Packet(a,b,[..popup,42,marker,1,work,2])) &&
              source.ActiveWork(0)==WorkKind.Development && source.ActiveWorkFrame(0)==normal &&
              source.ObservePopup(2.5,default).Id==39 && source.ActiveWindow(0)==42 &&
              source.Sync(Packet(a,b,0,marker,2,work,6)) && source.ActiveWindow(0)==0 &&
              source.ActiveWork(0)==WorkKind.Maple && source.ActiveWorkFrame(0)==excluded,
              "work follows the verified foreground including protected zero-handle slots and popup trailers");
        Check(source.Sync(Packet(a,b,42,marker,1,work,0)) && source.ActiveWork(0)==WorkKind.Unknown &&
              source.ActiveWorkFrame(0)==normal && source.Sync(Packet(a,b,42,marker,1)) &&
              source.ActiveWork(0)==WorkKind.Unknown && source.ActiveWorkFrame(0)==null && scene.ForegroundFrame==normal,
              "an unclassified front app and an unverified retained foreground have distinct frame validity");
        Check(source.Sync(Packet(a,b,42,marker,1,work,1)) && source.ActiveWork(0)==WorkKind.Writing &&
              !source.Sync(Packet(a,b,42,marker,2,work,1)) && source.ActiveWork(0)==WorkKind.Unknown &&
              source.ActiveWorkFrame(0)==null && !source.Sync(Packet(a,b,42,marker,1,work)) &&
              !source.Sync(Packet(a,b,42,marker,1,work,7)) && !source.Sync(Packet(a,b,42,marker,1,work,-1)) &&
              !source.Sync(Packet(a,b,42,marker,1,work,2.5)) && !source.Sync(Packet(a,b,42,work,1)) &&
              source.Sync(Packet(a,b,42,marker,1,work,5)) && source.Sync([]) &&
              source.ActiveWork(0)==WorkKind.Unknown && source.ActiveWorkFrame(0)==null,
              "invalid and missing snapshots revoke work without guessing a category or reusing a rear window");
    }
}
