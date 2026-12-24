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
    }
}
