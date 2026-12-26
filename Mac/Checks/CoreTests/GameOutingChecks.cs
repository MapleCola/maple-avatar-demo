using System.Windows;

namespace Avatar;

internal static class GameOutingChecks
{
    private static readonly DesktopArea Area=new(new Rect(-1600,0,1600,900),1);
    private static readonly DesktopArea Game=Area with {Target=17,Frame=new Rect(-1000,100,1000,800)};
    private static readonly Rect Body=new(120,110,60,90);

    private sealed class Desk:IEnvironmentSource,IDropSource
    {
        internal Rect? Active;
        public Rect? ActiveWorkFrame(double now)=>Active;
        public Reading Read()=>new(Area,0);
        public DesktopArea? At(Point cursor)=>Area;
        public DesktopArea? Follow(nint handle)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
    }

    private sealed class Trial
    {
        internal readonly Desk Desk=new();
        internal readonly Scene Scene;
        internal readonly Walker Pet;
        internal readonly ActivityPlan Plan;
        private readonly WalkMotion driver;
        private double now=1;
        internal Trial(DayMode mode,int seed=3)
        {
            Scene=new(Desk);
            var room=new MeetingSpace(new Random(192));
            Plan=room.Plan;
            Plan.Automatic=true;
            Plan.Choose(mode,Game,now);
            var rng=new Random(seed);
            Pet=new Walker(0,room,new GreetingFrames(new RestFrames(new Library())),()=>{},rng);
            room.Attach(Pet);
            driver=new(Body,0,rng);
            Step();
        }

        internal WalkResult Step()
        {
            now+=.025;
            Scene.Update(now);
            return driver.Advance(Scene,Area,Pet,default,false,false,.025,now);
        }
    }

    private static void NarrowEdge()
    {
        var space=new MeetingSpace(new Random(81));
        space.Plan.Automatic=true;
        var path=WalkTrack.Place(Area,Body,0,out _);
        var floor=Corridor.For(Area,path,false);
        var game=Game with {Frame=new Rect(-1380,100,1380,800)};
        space.Plan.Choose(DayMode.Boss,game,1);
        Walker Add(int lane,double x)
        {
            var actor=new Walker(lane,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(17));
            space.Attach(actor);
            actor.Advance(floor,path,default,false,0,1);
            actor.Place(floor,x,false);
            return actor;
        }
        var first=Add(1,-1510);
        var behind=Add(0,-500);
        behind.PassingBehind=true;
        for(int i=0;i<500;i++)
        {
            first.Advance(floor,path,default,false,.025,1+i*.025);
            behind.Advance(floor,path,default,false,.025,1+i*.025);
        }
        Checks.Check(behind.X==-500 && first.X==-1510,
            "a boss window with one sliver does not pull a hidden friend onto someone else");
        space.Plan.UpdateTarget(Game);
        for(int i=0;i<320;i++)behind.Advance(floor,path,default,false,.025,15+i*.025);
        Checks.Check(behind.X+floor.Radius<Game.Frame.Left && Math.Abs(first.X-behind.X)>2*floor.Radius,
            "a hidden boss watcher can emerge when the margin expands");
        behind.PassingBehind=false; // The first watcher has now emerged.
        var edge=Add(2,-90);
        var hidden=Add(3,-370);
        hidden.PassingBehind=true;
        var covered=Game with {Frame=new Rect(-920,100,700,800)};
        space.Plan.UpdateTarget(covered);
        // The nearer edge holds only one friend. There is room across
        // the covered portion, with no need to move an existing watcher.
        for(int i=0;i<720;i++)
        {
            hidden.PassingBehind=hidden.X+floor.Radius>covered.Frame.Left && hidden.X-floor.Radius<covered.Frame.Right;
            hidden.Advance(floor,path,default,false,.025,24+i*.025);
        }
        Checks.Check(hidden.X+floor.Radius<=covered.Frame.Left && edge.X==-90 &&
            Math.Abs(hidden.X-behind.X)>=MeetingSpace.Threshold(hidden,behind)-.01,
            "a fully hidden boss watcher can leave through a free far side instead of waiting indefinitely");
        double quiet=hidden.X;
        for(int i=0;i<160;i++)hidden.Advance(floor,path,default,false,.025,42+i*.025);
        Checks.Check(Math.Abs(quiet-hidden.X)<.01,"a boss watcher stays settled after finding the far side");
    }

    private static void DifferentWidths()
    {
        var space=new MeetingSpace(new Random(18));
        var desk=new DesktopArea(new Rect(0,0,1800,1024),1);
        var boss=desk with {Target=17, Frame=new Rect(756,300,792,724)};
        space.Plan.Automatic=true;
        space.Plan.Choose(DayMode.Boss,boss,1);
        // A wide outfit has the narrow side to itself. Four smaller
        // walkers on the left have two usable gaps between them.
        var path=WalkTrack.Place(desk,Body,0,out _);
        var floor=Corridor.For(desk,path,false);
        Walker Add(int lane,double x,double radius)
        {
            var track=floor with {Radius=radius};
            var actor=new Walker(lane,space,new GreetingFrames(new RestFrames(new Library())),()=>{},new Random(81+lane));
            space.Attach(actor);
            actor.Advance(track,path,default,false,0,1);
            actor.Place(track,x,false);
            return actor;
        }
        var right=Add(0,1680,120);
        var others=new[]{Add(1,680,50),Add(2,380,55),Add(4,180,63),Add(5,575,52)};
        var hidden=Add(3,1180,75);
        for(int i=0;i<640;i++)
        {
            hidden.PassingBehind=hidden.X+75>boss.Frame.Left && hidden.X-75<boss.Frame.Right;
            hidden.Advance(floor with {Radius=75},path,default,false,.025,1+i*.025);
        }
        Checks.Check(hidden.X+75<=boss.Frame.Left && right.X==1680 &&
            others.All(other=>Math.Abs(hidden.X-other.X)>=.8*MeetingSpace.Threshold(hidden,other)),
            "a wide costume can use a visible gap without taking a neighbour's place");
    }

    internal static void Run()
    {
        NarrowEdge();
        DifferentWidths();
        var t=new Trial(DayMode.Boss);
        var pet=t.Pet;
        double threshold=Game.Frame.Left-1.5*pet.Route.Radius;
        bool steady=true;
        for(int i=0;i<1600;i++)
        {
            var tick=t.Step();
            steady&=tick.Action.Rise==0 && !tick.Action.Gesture && tick.Foot.Mode==TravelMode.Walking &&
                tick.Action.Extra==null && !pet.Booking.HasValue && !pet.Rail.HasValue;
        }
        Checks.Check(steady && Math.Abs(pet.X-threshold)<.01 && pet.FacingRight,
            "boss watches from outside the selected edge without jumping or showing an attack");
        double saved=pet.X;
        t.Plan.UpdateTarget(Game with {Frame=new Rect(-380,100,380,800)});
        for(int i=0;i<160;i++)t.Step();
        Checks.Check(pet.X==saved,"boss does not follow the game across clear space");
        t.Desk.Active=new Rect(-1200,650,400,250);
        for(int i=0;i<200;i++)t.Step();
        Checks.Check(pet.X+pet.Route.Radius<=-1200,"boss also leaves newly protected foreground space");
        t.Plan.UpdateTarget(null);
        double last=pet.X;
        for(int i=0;i<120;i++)t.Step();
        Checks.Check(pet.X==last && !pet.WatchingGame,"a missing boss target never attracts a walker");
        t.Plan.Choose(DayMode.Hunt,Game,60);
        bool moved=false;
        for(int i=0;i<600;i++) {t.Step();moved|=Math.Abs(pet.X-last)>15;}
        Checks.Check(pet.CanJump && moved,"a hunt releases the quiet posture and restores ordinary travel");
        bool peek=false,continued=false;
        for(int seed=0;seed<5 && !peek;seed++)
        {
            var g=new Trial(DayMode.Game,seed);
            for(int i=0;i<640;i++)
            {
                g.Step();
                if(g.Pet.WatchingGame)throw new Exception("unknown window order is not a visible edge");
            }
            g.Plan.SetTargetCovers([Game.Frame]);
            for(int i=0;i<640;i++)
            {
                g.Step();
                if(g.Pet.WatchingGame)throw new Exception("covered game edge invited a glance");
            }
            g.Plan.SetTargetCovers([]);
            for(int i=0;i<2400 && !peek;i++)
            {
                var step=g.Step();
                if(!g.Pet.WatchingGame)continue;
                double space=Game.Frame.Left-g.Pet.X-g.Pet.Route.Radius;
                if(!step.Action.Pose.Right || step.Action.Pose.Index>=3 || space<0 || space>56)
                    throw new Exception("glance faced the wrong edge or interrupted an unrelated route");
                peek=true;
                double here=g.Pet.X;
                g.Plan.SetTargetCovers([Game.Frame]);
                g.Step();
                if(g.Pet.WatchingGame)throw new Exception("a newly covered edge kept a watcher");
                for(int j=0;j<400;j++) {g.Step();continued|=Math.Abs(g.Pet.X-here)>10;}
            }
        }
        Checks.Check(peek && continued,"a passing walker can watch a visible edge then go back to walking");
    }
}
