using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private sealed class PopupProbe(World world) : IEnvironmentSource, IDropSource, IPopupObservationSource
    {
        public PopupObservation Current;
        public int Reads;
        public Reading Read()=>world.Read();
        public DesktopArea? At(Point cursor)=>world.At(cursor);
        public DesktopArea? Follow(nint id)=>world.Follow(id);
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>world.Supports(floor);
        public PopupObservation ObservePopup(double now,ScreenBlock block) { Reads++; return Current; }
        public void Show(Tour pet,double height,nint id=71,double dt=.025,double? left=null,double width=640)
        {
            var work=world.Floor.Work;
            Current=new(id,new Rect(left??work.Left+640,work.Bottom-height,width,360),pet.Time+dt);
        }
    }

    private static (Tour pet,PopupProbe probe) LiftFixture(bool walking=true)
    {
        var world=new World();
        var probe=new PopupProbe(world);
        var pet=new Tour(world,135,scene:new Scene(probe));
        pet.Actor.Options=new(false,8,walking ? Intensity.High : Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        pet.Tick(.025);
        pet.Actor.X=950;
        if (walking) pet.WaitFor(()=>pet.Actor.Walked>0);
        return (pet,probe);
    }

    private static void CheckPopupLift()
    {
        var (pet,probe)=LiftFixture();
        double floor=pet.World.Floor.Work.Bottom;
        foreach (double height in new[]{4d,8d})
        {
            probe.Show(pet,height);
            int reads=probe.Reads;
            var before=pet.Tick(.025);
            pet.Scene.Update(pet.Time);
            Check(!before.OnPopup && before.Foot.Y==floor && probe.Reads==reads+1 &&
                pet.Scene.Block.Bounds==probe.Current.Bounds,
                "one shared menu sample per tick and no lift before two upward steps");
        }
        foreach (double height in new[]{12d,52d,92d,132d,172d,212d})
        {
            probe.Show(pet,height);
            var r=pet.Tick(.025);
            Check(r.OnPopup && r.Foot.Mode==TravelMode.Riding && r.Foot.Ground.Id==71 &&
                r.Foot.Y==floor-height && r.RenderY(0)+r.Path.AnchorY==r.Foot.Y &&
                r.Foot.X==pet.Actor.X && pet.Actor.DragWindow==71,
                "the measured foot and the actual drag target follow the same moving menu");
        }
        double start=pet.Actor.Walked;
        for(int i=0;i<36;i++)
        {
            if (i%6==0) probe.Show(pet,212);
            pet.Tick(.025);
            if(!pet.At.OnPopup || pet.At.Foot.Y!=floor-212) throw new Exception("lost a stationary menu");
        }
        Check(pet.Actor.Walked>start,"horizontal walking continues across the measured top");
        probe.Show(pet,212);
        pet.World.Block=new ScreenBlock(true,probe.Current.Bounds){PopupId=71};
        pet.Scene.Update(pet.Time+.025,true);
        pet.Tick(.025);
        var held=pet.At.Foot;
        probe.Current=default;
        pet.World.Block=default;
        var drop=pet.Tick(.025);
        Check(!pet.Scene.Block.Present,"a closed menu cannot hide the beginning of the fall behind its old frame");
        Check(!drop.OnPopup && !pet.Space.Avoids(71) && drop.Foot.Mode==TravelMode.Falling && drop.Foot.Y==held.Y &&
            drop.Foot.X==held.X,"closing a menu drops from the last measured contact without a warp");
        pet.WaitFor(()=>pet.At.Foot.Mode==TravelMode.Walking,45);
        Check(pet.At.Foot.Ground.Id==0 && pet.At.Foot.Y==floor,"the pet lands on the original work floor");

        foreach (var test in new[]{"static","reverse","switch","wide jump","too slow","stationary pet",
            "other monitor","outside","stale","cached","late growth","ordinary block","idle","pointer",
            "intermittent","subpixel","paused"})
        {
            (pet,probe)=LiftFixture(test!="stationary pet");
            if(test=="paused") pet.Space.PulledDown(71,pet.Time,pet.Scene,null);
            foreach (double h in new[]{4d,8d,12d,16d,20d,24d})
            {
                var dt=test=="too slow" ? .125 : .025;
                var y=test switch {
                    "static"=>260, "reverse" when h==12=>5, "wide jump" when h>=12=>h+200,
                    "late growth" when h<=12=>4,
                    "intermittent"=>Math.Floor(h/8)*4+4,
                    "subpixel"=>Math.Floor(h/8)*4+4+h/32, _=>h
                };
                if(test=="late growth") dt=.075;
                if(test!="cached" || h<=8) probe.Show(pet,y,test=="switch" && h==12 ? 72 : 71,dt,
                    test=="other monitor" ? 2560 : test=="outside" ? 0 : 640);
                if(test=="stale") probe.Current=probe.Current with { Time=pet.Time-.25 };
                if(test=="pointer") pet.Actor.PointerDown=true;
                if(test=="ordinary block")
                {
                    pet.World.Block=new(true,probe.Current.Bounds);
                    probe.Current=default;
                    pet.Scene.Update(pet.Time+dt,true);
                }
                var result=pet.Tick(dt,test=="idle");
                if(result.OnPopup || result.Foot.Y!=floor) throw new Exception("false lift: "+test);
            }
            Check(true,"no false lift for "+test);
        }

        (pet,probe)=LiftFixture();
        foreach (var h in new[]{4,24,44,64,84,104})
        {
            probe.Show(pet,h);
            pet.Tick(.025);
        }
        Check(pet.At.OnPopup && pet.At.Foot.Y==floor-104,"a measured constant-speed opening can board");
        probe.Show(pet,180,72);
        drop=pet.Tick(.025);
        Check(!drop.OnPopup && drop.Foot.Mode==TravelMode.Falling && drop.Foot.Y==floor-104,
            "a different menu cannot capture the last contact");

        (pet,probe)=LiftFixture();
        foreach (var h in new[]{4,8,12,70,128})
        {
            probe.Show(pet,h);
            pet.Tick(.025);
        }
        var sample=Sample.Make(new Library().Groups[0][0]);
        var draw=SpriteLayout.Plan(pet.Motion.DisplayArea,pet.At,sample,null);
        var point=new Point(draw.Center,draw.ContactY-32*pet.At.Path.Scale);
        var drag=new DirectDrag();
        Check(drag.Press(pet.Actor,point,draw,pet.At.Path.Scale,pet.At.Action.Pose,1,pet.Time,new int[1]),
            "the raised pet's visible body can be grabbed");
        var lower=new Point(800,point.Y+128);
        drag.Track(pet.Actor,pet.Motion,lower,pet.Time);
        pet.Tick(.025);
        Check(pet.At.Foot.Mode==TravelMode.Held && drag.FromPopup(pet.Scene.Block.PopupId) &&
            !drag.FromPopup(72) && !pet.Space.Avoids(71),
            "crossing the original menu while held neither cancels the drag nor arms the timer");
        drag.Finish(pet.Actor,pet.Motion,pet.Scene,lower,pet.Time);
        pet.Tick(.025);
        Check(!pet.At.OnPopup && pet.Space.Avoids(71) && !pet.Space.Avoids(72) &&
            pet.At.Foot.X==800 && pet.At.Foot.Y==floor,
            "pulling down the raised pet pauses just that menu");
        CheckMenuExit(sample);
        CheckMenuPair(sample);
    }

    private static void CheckMenuExit(Frame sample)
    {
        foreach (var scenario in new[]{"edge","press","stale","teleport","reversal","sideways","gesture"})
        {
            var (pet,probe)=LiftFixture();
            foreach (var h in new[]{4,8,12,68,124})
            {
                probe.Show(pet,h);
                pet.Tick(.025);
            }
            if (!pet.At.OnPopup) throw new Exception("missing lift for "+scenario);
            double y=pet.At.Foot.Y;
            if (scenario=="edge")
            {
                pet.Actor.X=probe.Current.Bounds.Right-.1;
                pet.Actor.Aim(pet.Actor.X+140);
                for(int i=0;i<10 && pet.At.OnPopup;i++)
                {
                    probe.Show(pet,124);
                    var r=pet.Tick(.025);
                    Check(!r.OnPopup || r.Foot.Ground.Supports(r.Foot.X),"no walking frame beyond the menu edge");
                }
            }
            else if (scenario=="gesture")
            {
                pet.Actor.Greet(false,pet.Time,1,Bond.Shy);
                for(int i=0;i<42;i++){probe.Show(pet,124);pet.Tick(.025);}
                var contact=pet.At.Foot.X;
                double before=pet.Actor.X;
                probe.Current=default;
                pet.Tick(.025);
                Check(Math.Abs(before-contact)>3 && pet.At.Foot.X==contact,
                    "a shy sidestep falls from the visible foot, not the planned path");
            }
            else if (scenario=="press" || scenario=="sideways")
            {
                var draw=SpriteLayout.Plan(pet.Motion.DisplayArea,pet.At,sample,null);
                var point=new Point(draw.Center,draw.ContactY-32*pet.At.Path.Scale);
                var drag=new DirectDrag(pet.Scene);
                if (!drag.Press(pet.Actor,point,draw,pet.At.Path.Scale,pet.At.Action.Pose,1,pet.Time,new int[1]))
                    throw new Exception("visible body missed");
                if (scenario=="press")
                {
                    probe.Current=default;
                    pet.Tick(.025);
                    drag.Finish(pet.Actor,pet.Motion,pet.Scene,new(point.X,point.Y+128),pet.Time);
                }
                else
                {
                    drag.Finish(pet.Actor,pet.Motion,pet.Scene,new(point.X+18,point.Y),pet.Time);
                    Check(!pet.Space.Avoids(71),"a sideways drag is not a pull-down");
                    continue;
                }
            }
            else
            {
                if (scenario!="stale") probe.Show(pet,scenario=="reversal" ? 104 : 320);
                pet.Tick(scenario=="stale" ? .25 : .025);
            }
            Check(!pet.At.OnPopup && pet.At.Foot.Mode==TravelMode.Falling && pet.At.Foot.Y==y &&
                !pet.Space.Avoids(71),"drop at the last real height without a pause on "+scenario);
        }
        var (ledge,source)=LiftFixture();
        ledge.World.Windows=[ledge.World.Edge(93,480,610,910,340)];
        ledge.Drop(950,610,sample);
        ledge.WaitFor(()=>ledge.At.Foot.Mode==TravelMode.Walking,25);
        foreach(var height in new[]{4,8,12,44,76})
        {
            source.Show(ledge,height);
            ledge.Tick(.025);
        }
        Check(!ledge.At.OnPopup && ledge.At.Foot.Ground.Id==93 && ledge.At.Foot.Y==610,
            "a menu below an existing ledge leaves its walker on the original support");
    }

    private static void CheckMenuPair(Frame sample)
    {
        var world=new World();
        var probe=new PopupProbe(world);
        var a=new Tour(world,136,scene:new Scene(probe));
        var b=new Tour(world,137,space:a.Space,lane:1,scene:a.Scene);
        a.Actor.Options=b.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.Off);
        void Tick() { a.Tick(.025); b.Tick(.025); }
        Tick();
        a.Actor.X=1220; b.Actor.X=700;
        for(int n=0;n<160;n++)
        {
            double x=a.Actor.Walked, y=b.Actor.Walked;
            Tick();
            if (a.Actor.Walked>x && b.Actor.Walked>y) break;
        }
        int before=probe.Reads;
        foreach(var h in new[]{4,8,12,52,92})
        {
            probe.Show(a,h,left:240,width:1440);
            Tick();
        }
        Check(a.At.OnPopup && b.At.OnPopup && probe.Reads-before==5,
            "two walkers can share one moving menu with one native read per frame");
        var draw=SpriteLayout.Plan(a.Motion.DisplayArea,a.At,sample,null);
        var grip=new Point(draw.Center,draw.ContactY-32*a.At.Path.Scale);
        var drag=new DirectDrag(a.Scene);
        if(!drag.Press(a.Actor,grip,draw,a.At.Path.Scale,a.At.Action.Pose,1,a.Time,new int[1]))
            throw new Exception("pair grip missed");
        drag.Finish(a.Actor,a.Motion,a.Scene,new(grip.X,grip.Y+92),a.Time);
        Tick();
        Check(!a.At.OnPopup && b.At.OnPopup && b.Space.Avoids(71),
            "pulling one pet down pauses the next approach without ejecting a companion");
        probe.Current=default;
        for(int n=0;n<40;n++) Tick();
        foreach(var h in new[]{4,8,12,52,92})
        {
            probe.Show(a,h,left:240,width:1440);
            Tick();
        }
        Check(!a.At.OnPopup && !b.At.OnPopup,"neither pet reboards a paused menu");
    }
}
