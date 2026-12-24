using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckSurfaceOcclusion()
    {
        // The same screen and high window as the original 40-minute flight report.
        // A body with a zero handle and non-empty frame obscures, never supports.
        Rect screen=new(0,39,1800,1056), high=new(288,335,1224,570);
        Rect west=new(-1920,39,1920,1056);
        var src=new WindowsSource();
        void Load(params (int id,int monitor,Rect frame)[] list)
        {
            var data=new List<double>{0,0,2,list.Length,0,0,0,0,
                0,39,1800,1056,0,0,1800,1169,-1920,39,1920,1056,-1920,0,1920,1169};
            foreach(var (id,monitor,f) in list) data.AddRange([id,monitor,f.Left,f.Top,f.Width,f.Height]);
            data.Add(0);
            src.Sync(data.ToArray());
        }
        Load((2,0,high),(0,0,screen));
        var home=src.At(new Point(640,560))!.Value;
        var other=src.At(new Point(-620,560))!.Value;
        var target=src.Follow(2)!.Value;
        var scene=new Scene(src);
        var path=WalkTrack.Place(home,Profile12,0,out _,false,100);
        var baseLine=Ground.Of(Corridor.For(home,path,false));
        OpenEdge[] Edges()=>VisibleEdges.All(scene,home,Profile12,0,true,100).ToArray();
        FrameRoute[] Rails()=>FrameRoute.Routes(scene,home,Profile12,0,100,baseLine,true,sideOnly:true).ToArray();
        bool CanStay(double x)=>VisibleEdges.At(scene,target,x,Profile12,0,true,100)!=null;
        nint Drop(double x)=>DropPlacement.Choose(scene,home,new(x,high.Top),Profile12,0,true,0,true).Area.Target;
        Check(Edges().Length==1 && Rails().Length==2 && CanStay(900) && Drop(900)==2,
            "front window remains walkable and climbable over a complete background cover");
        var trail=Rails().OrderBy(r=>r.X).ToArray();
        var hiker=new Hiker(new World{Floor=home});
        var planner=new ClimbPlanner(Profile12,0,new Random(77));
        Load((0,0,high),(0,0,screen));
        Check(!src.Available(0) && src.Read().Area==home && Edges().Length==0 && Rails().Length==0 &&
            !CanStay(900) && Drop(900)==0,"an input-transparent helper cannot support a pet, a route or a drag");
        Load((0,0,screen),(2,0,high));
        Check(Edges().Length==0 && Rails().Length==0 && !CanStay(900) && Drop(900)==0,
            "opaque non-boarding full cover invalidates an old contact and a new survey");
        Load((0,0,new Rect(0,140,610,700)),(2,0,high));
        Check(!CanStay(485) && CanStay(1010) && Drop(485)==0 && Drop(1010)==2 &&
            Edges().All(e=>e.Part.Left>610) && Rails().Length==1 && Rails()[0].X>1000,
            "partial foreground blocks the left edge and rail but leaves the right one usable");
        Check(!planner.Safe(scene,hiker.Actor,trail[0],baseLine,100) &&
            planner.Safe(scene,hiker.Actor,Rails()[0],baseLine,100),
            "live rail validation sees coverage even with an unboardable front window");
        Load((0,0,new Rect(0,39,100,78)),(2,0,high));
        Check(src.Read().Area==target && CanStay(900),
            "a small raised toolbar does not steal foreground movement tracking");
        Load((0,1,west),(2,0,high));
        Check(Edges().Length==1 && Rails().Length==2 && CanStay(900) && Drop(900)==2,
            "full cover on an adjacent screen does not disable this screen");
        Load((3,1,new Rect(-1700,100,2375,800)),(2,0,high));
        Check(!CanStay(510) && CanStay(1010) && Drop(510)==0 && Drop(1010)==2 &&
            Rails().Length==1 && Edges().All(e=>e.Area.Target==2 && e.Part.Left>675),
            "a straddling front window covers only its overlap on another display");
        Check(!VisibleEdges.All(scene,other,Profile12,0,true,100).Any(e=>e.Area.Target==2),
            "the rear ledge stays on the correct display");
        Load((0,0,new Rect(0,39,800,215)),(2,0,high));
        Check(!CanStay(505) && CanStay(1140) && Drop(505)==0,
            "a cover that would intersect the pet head is not a valid drop");
        Load((2,0,new Rect(470,760,820,241)),(0,0,screen));
        Check(Edges().Length==1 && Edges()[0].Area.Target==2,
            "a small ordinary window over a maximized app remains visible");
        Load();
        Check(Edges().Length==0 && Rails().Length==0 && !CanStay(900) && Drop(900)==0,
            "closing all windows leaves the real floor");
    }
}
