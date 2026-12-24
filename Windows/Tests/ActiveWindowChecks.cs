using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Focus and the first boardable frame can deliberately differ. All test
    // handles share an owner, as two windows from one real application would.
    private sealed class FocusSource(World world) : IEnvironmentSource, IDropSource, ILedgeProbe, IGallerySource
    {
        public nint Active;
        public bool Moving, FixedFloor;
        public int Reads;
        public nint ActiveWindow(double now)=>Active;
        public bool HasWindowInventory=>false;
        public uint? WindowOwner(nint id)=>19;
        public bool IsGallery(nint id)=>world.IsGallery(id);
        public bool IsMoving(nint id)=>Moving;
        public Reading Read() { Reads++; return FixedFloor ? new(world.Floor,0,world.Block) : world.Read(); }
        public DesktopArea? At(Point cursor)=>world.At(cursor);
        public DesktopArea? Follow(nint id)=>world.Follow(id);
        public bool Available(nint id)=>world.Available(id);
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>world.Supports(floor);
        public IEnumerable<DesktopArea> Through(DesktopArea target)=>world.Through(target);
    }

    private static void CheckActiveWindow()
    {
        var w=Layout12();
        var a=w.Edge(71,200,480,920,330);
        var b=w.Edge(72,1550,680,1120,250);
        var rear=w.Edge(73,230,710,860,240);
        w.Windows=[a,b,rear];
        var focus=new FocusSource(w){Active=71};
        var scene=new Scene(focus);
        scene.Update(1);
        bool Contains(nint id)=>VisibleEdges.All(scene,w.Floor,body71,0,true,100).Any(edge=>edge.Area.Target==id);
        var floor=Ground.Of(Corridor.For(w.Floor,WalkTrack.Place(w.Floor,body71,0,out _,true),false));
        bool Climb(nint id)=>FrameRoute.Routes(scene,w.Floor,body71,0,100,floor,true,sideOnly:true).Any(route=>route.Area.Target==id);
        Check(scene.ActiveWindow==71 && scene.Area?.Target==0 && scene.Follow(71)==null &&
            !scene.Available(71) && scene.Follow(72)==b && scene.Available(72),
            "only the OS focus handle is omitted, even with the same owner");
        using(scene.Survey(w.Floor))
            Check(!Contains(71) && Contains(72) && !Contains(73) && !Climb(71) &&
                scene.Supports(w.Floor).First() is {CoverOnly:true} cover && cover.Frame==a.Frame &&
                VisibleEdges.At(scene,a,600,body71,0,true,100)==null,
                "the active frame hides rear edges without offering jumps, rails or a landing");
        int reads=focus.Reads;
        focus.Active=72;
        scene.Update(1.025);
        scene.Update(1.025);
        using(scene.Survey(w.Floor))
            Check(Contains(71) && !Contains(72) && Climb(71) && focus.Reads==reads+1,
                "a focus switch restores the previous surface on the very next shared tick");
        focus.Active=910;
        scene.Update(1.05);
        Check(Contains(71) && Contains(72) && scene.Front==a,
            "a fallback window is not mistaken for the OS foreground handle");
        w.Gallery=71;
        focus.Active=71;
        scene.Update(1.075);
        Check(!Contains(71) && scene.IsGallery(71),"the focused pet gallery is not a walking target");
        focus.Active=0;
        scene.Update(1.1);
        Check(Contains(71) && scene.IsGallery(71),"a visible inactive pet gallery still supports walking");
        w.Windows=[];
        focus.FixedFloor=true;
        scene.Update(1.3);
        using(scene.Survey(w.Floor)) Check(scene.NoCandidates,"empty inventory is cached");
        w.Windows=[a];
        scene.Update(2.31);
        using(scene.Survey(w.Floor)) Check(scene.NoCandidates,"ordinary surveys keep their empty backoff");
        using(scene.Survey(w.Floor,true)) Check(Contains(71),"a waiting pet refreshes an empty survey within a second");

        CheckFocusPlacement();
        foreach(var phase in new[]{"approach","prepare","jump","rail approach","rail","crest","standing","moving"})
            CheckFocusTransfer(phase);
    }

    private static void CheckFocusPlacement()
    {
        var w=Layout12();
        var target=w.Edge(71,400,440,1200,160);
        var lower=w.Edge(72,400,1000,1200,200);
        w.Windows=[target,lower];
        var focus=new FocusSource(w){Active=71};
        var t=new Tour(w,510,scene:new Scene(focus));
        t.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        var image=Sample.Make(new Library().Groups[0][0]);
        t.Tick();
        t.Drop(915,440,image);
        t.WaitFor(()=>t.At.Foot.Mode==TravelMode.Walking,45);
        Check(t.At.Foot.Ground.Id==72 && t.At.Foot.Y==1000 && !t.Space.Avoids(71),
            "a manual drop at the active title lands on the next exposed support");
        focus.Active=72;
        t.Tick(.025);
        Check(t.At.Foot.Mode==TravelMode.Falling && t.At.Foot.Y==1000 && !t.Space.Avoids(72),
            "switching focus while standing drops from the current contact without a timer");
        t.WaitFor(()=>t.At.Foot.Mode==TravelMode.Walking,45);
        Check(t.At.Foot.Ground.Id==0 && t.At.Foot.Y==1392,"the floor catches the pet when no lower edge remains");
        focus.Active=71;
        t.Tick(.025);
        focus.Moving=true;
        w.Windows=[w.Edge(71,400,1366,1200,190)];
        t.Tick(.2);
        focus.Moving=false;
        for(int n=0;n<12;n++) t.Tick();
        Check(t.At.Foot.Ground.Id==0 && t.Scene.Placement==0,
            "placing the active title under the feet does not board it");
        focus.Active=0;
        for(int n=0;n<14;n++) t.Tick();
        Check(t.At.Foot.Ground.Id==0,"defocusing alone does not replay a former window placement");
        t.Drop(915,1366,image);
        Check(t.At.Foot.Ground.Id==71 && !t.Space.Avoids(71),"an inactive title accepts a new deliberate drop");
    }

    private static void CheckFocusTransfer(string phase)
    {
        var w=Layout12();
        bool rail=phase is "rail" or "crest" or "rail approach";
        w.Windows=[rail ? w.Edge(81,840,306,1170,762) : w.Edge(81,0,1220,3439,150)];
        var focus=new FocusSource(w);
        var t=new Tour(w,77,scene:new Scene(focus));
        t.Actor.Options=new(true,8,Intensity.High,rail ? Intensity.Off : Intensity.High,
            Intensity.Off,rail ? Intensity.High : Intensity.Off);
        var library=new Library();
        bool Ready()=>phase switch {
            "approach"=>t.Actor.Booking.HasValue && t.At.Foot.Mode==TravelMode.Walking,
            "prepare"=>t.At.Foot.Mode==TravelMode.Prepare,
            "jump"=>t.At.Foot.Mode==TravelMode.Jump && t.At.Foot.Ms>180,
            "rail approach"=>t.Actor.Rail.HasValue && t.At.Foot.Mode==TravelMode.Walking,
            "rail"=>t.At.Climbing?.Pose.Phase is RailPhase.Rope or RailPhase.Ladder,
            "crest"=>t.At.Climbing?.Pose.Phase==RailPhase.Crest,
            _=>t.At.Foot.Mode==TravelMode.Walking && t.At.Foot.Ground.Id==81
        };
        for(int i=0;i<2200 && !Ready();i++)
        {
            t.Tick();
            while(t.Actor.Rails.Next is { } slot) library.Store(slot,Sample.Make(slot));
        }
        if (!Ready()) throw new Exception("missing focus fixture "+phase);
        if(phase=="moving")
        {
            w.Windows=[w.Edge(81,0,1170,3439,150)];
            t.WaitFor(()=>t.At.Foot.Mode==TravelMode.Riding,10);
        }
        var before=t.At.Foot;
        if(phase is "rail" or "standing")
        {
            // The renderer has the final pixel-accurate anchor. It may not
            // match the planned foot during an expression or a rail pose.
            before=before with {X=before.X+.25,Y=before.Y-.5};
            t.Motion.RecordDrawing(before.X,before.Y);
        }
        focus.Active=81;
        var result=t.Tick(.025);
        var foot=result.Foot;
        bool below=phase is "approach" or "prepare" or "rail approach";
        Check(result.Climbing==null && t.Actor.Booking==null && t.Actor.Rail==null &&
            !t.Space.Avoids(81) && foot.Ground.Id==0 &&
            (below ? foot.Y==1392 : foot.Mode==TravelMode.Falling &&
                Math.Abs(foot.X-before.X)<.001 && Math.Abs(foot.Y-before.Y)<.001),
            "focus releases the route immediately from the visible position during "+phase);
        for(int n=0;n<160;n++)
        {
            var frame=t.Tick(.025);
            if(frame.Climbing!=null || frame.Foot.Ground.Id==81 || t.Actor.Booking?.Id==81 ||
                t.Actor.Rail?.Area.Target==81 || t.Space.Avoids(81))
                throw new Exception("active target regained during "+phase);
        }
        Check(!t.Actor.InTransit && t.At.Foot.Y==1392,"safe return without reboarding after "+phase);
    }
}
