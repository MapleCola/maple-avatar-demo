using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckClimbClearance()
    {
        var art=new Library();
        foreach(int id in new[]{6,8,9})
            foreach(var slot in art.Groups[id]) art.Store(slot,Sample.Make(slot));
        var rails=new ClimbFrames(art);
        int boundaries=0;
        foreach(double dpi in new[]{1d,1.25,1.5,1.75,2})
        foreach(int size in new[]{50,80,100,125,150})
        foreach(bool rope in new[]{false,true})
        {
            var work=new Rect(-3439*dpi,-1400*dpi,3439*dpi,1392*dpi);
            var monitor=new Rect(work.Left,work.Top,work.Width,1439*dpi);
            var w=new World{Floor=new(work,dpi,Monitor:monitor)};
            var body=WalkTrack.Place(w.Floor,Profile12,0,out _,true,size);
            var floor=Ground.Of(Corridor.For(w.Floor,body,false));
            FrameRoute[] Survey(double y)
            {
                w.Windows=[w.Edge(6,work.Left+900*dpi,y,1300*dpi,600*dpi)];
                return FrameRoute.Routes(new Scene(w),w.Floor,Profile12,0,size,floor,rope,sideOnly:true).ToArray();
            }
            // A one-pixel difference at the actual display origin must be
            // respected by both the geometry survey and the loaded artwork.
            double scale=body.TravelScale;
            double above=work.Top+4*dpi;
            double walk=above+body.AnchorY+12*scale;
            double jump=above+Math.Ceiling((200-rails.Jump!.Bounds.Y)*body.Scale)+10*scale;
            double grip=above+Math.Ceiling((200-art.Groups[rope?9:8].Min(s=>s.Frame!.Bounds.Y))*body.Scale)-22*scale;
            double fit=Math.Max(walk,Math.Max(jump,grip));
            if(Survey(walk-1).Length!=0 || Survey(walk).Length!=2 ||
                Survey(fit-1).Any(r=>rails.Fit(r,body.Scale)!=null) ||
                Survey(fit).Count(r=>rails.Fit(r,body.Scale)?.Exit?.Y==fit)!=2)
                throw new Exception($"clearance boundary {dpi} {size} {rope} {walk} {fit}");
            boundaries++;
        }
        Check(boundaries==50,"both rails require the last pixel of walking and crest headroom at five sizes and five display scales");

        var ledges=Layout12();
        var track=WalkTrack.Place(ledges.Floor,Profile12,0,out _,true,80);
        var baseGround=Ground.Of(Corridor.For(ledges.Floor,track,false));
        FrameRoute[] Edges()=>FrameRoute.Routes(new Scene(ledges),ledges.Floor,Profile12,0,80,baseGround,true,sideOnly:true).ToArray();
        ledges.Windows=[ledges.Edge(6,840,306,270,525)];
        Check(Edges().Length==0,"a tall side with no usable walking width never gets a rail");
        ledges.Windows=[ledges.Edge(7,800,296,310,9),ledges.Edge(6,840,306,1170,525)];
        Check(Edges() is [{X:>1900,Exit:not null}],"only the exposed side remains available when a foreground strip covers one landing");

        Hiker WalkerFor(World world,int size)
        {
            var h=new Hiker(world);
            h.Actor.SizePercent=size;
            h.Actor.Options=new(false,8,Intensity.High,Intensity.Off,Intensity.Off,Intensity.High);
            return h;
        }
        foreach(int size in new[]{50,80,100,125,150})
        {
            var w=Layout12();
            w.Windows=[w.Edge(6,840,69,1170,762)];
            var h=WalkerFor(w,size);
            for(int i=0;i<1200;i++)
                if(h.Tick().Climbing!=null || h.Actor.Rail!=null || h.Actor.Booking!=null || h.Actor.Rails.Active)
                    throw new Exception($"booked an unreachable top at {size}");
            Check(h.Actor.Walked>0 && w.Scans>0 && new[]{6,8,9}.All(id=>h.Library.Groups[id].All(s=>s.Pending)),
                $"blocked top at {size}% keeps walking without requesting a jump, ladder or rope");
        }

        // This top supports a walk but not the taller jump picture. With
        // a cold cache only a provisional approach is allowed, never a grip.
        foreach(bool cached in new[]{false,true})
        {
            var w=Layout12();
            w.Windows=[w.Edge(6,840,280,1170,551)];
            var h=WalkerFor(w,100);
            var air=h.Library.Groups[6][0];
            if(cached) h.Library.Store(air,Sample.Make(air));
            int approach=0;
            for(int i=0;i<1200;i++)
            {
                if(h.Tick().Climbing!=null || h.At.Foot.Mode==TravelMode.Climb || cached && h.Actor.Rail!=null)
                    throw new Exception($"unusable jump picture reached a rail, cached={cached}");
                if(h.Actor.Rail!=null) approach++;
            }
            Check(approach<=12 && !air.Pending && new[]{8,9}.All(id=>h.Library.Groups[id].All(s=>s.Pending))==cached,
                $"jump clearance checked before any climb and before requesting more known-unusable art, cached={cached}");
            w.Windows=[w.Edge(6,840,306,1170,525)];
            h.Wait(()=>h.At.Climbing!=null);
            h.Wait(()=>h.At.Climbing==null);
            for(int i=0;i<20;i++)
                if(h.Tick().Foot.Ground.Id!=6 || h.At.Foot.Mode==TravelMode.Falling)
                    throw new Exception("lost the ledge immediately after a valid crest");
            Check(h.At.Foot.Y==306,"lowering the same window permits a real crest and walk");
        }

        var scene=Layout12();
        var target=scene.Edge(6,840,306,1170,525);
        scene.Windows=[target];
        var approaching=WalkerFor(scene,80);
        approaching.Wait(()=>approaching.Actor.Rail!=null && approaching.At.Climbing==null);
        // The target itself is unchanged. A thin foreground strip now
        // intersects the landing body while leaving the side wall free.
        scene.Windows=[scene.Edge(7,800,296,1300,9),target];
        for(int i=0;i<600;i++)
            if(approaching.Tick().Climbing!=null) throw new Exception("started a climb behind a new head obstruction");
        Check(approaching.Actor.Rail==null && approaching.Actor.Booking==null && !approaching.Actor.Rails.Active,
            "a last-moment head obstruction cancels the reservation without a guide");
    }
}
