using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    // Capture the actual opaque body while both displays still show it.
    // An eight-pixel vertical pull must not move it to an unrelated X.
    internal static void TeamDepth()
    {
        var image=Sample.Make(new Library().Groups[0][0]);
        var high=east with {Work=new(0,-1180,3840,2046),Monitor=new(0,-1240,3840,2160),Dpi=2};
        foreach(var other in new[]{east,high})
        foreach(int sign in new[]{1,-1})
        foreach(int distance in new[]{8,75})
        {
            var desk=sign>0 ? new SideBySide(west,other):new SideBySide(other,west);
            string tag=$"sign={sign} dpi={other.Dpi} distance={distance}";
            var t=NearSeam(desk,sign);
            for(int i=0;i<120 && sign*t.Actor.X < -10;i++)
                if(!KeyStep(t,sign))throw new Exception("could not start seam walk");
            var original=SpriteLayout.Plan(t.Motion.DisplayArea,t.At,image,null);
            var offset=other==east ? 0:sign*7*t.At.Path.Scale;
            var anchor=new Point(original.Center+offset,original.ContactY-32*t.At.Path.Scale);
            var pull=new Point(anchor.X,anchor.Y-distance);
            var drag=new DirectDrag(t.Scene);
            if(!t.Motion.CrossingDisplay || original.Ink.Left>=0 || original.Ink.Right<=0 ||
                !drag.Press(t.Actor,anchor,original,t.At.Path.Scale,t.At.Action.Pose,1,t.Time,[0]) ||
                !drag.Track(t.Actor,t.Motion,pull,t.Time))
                throw new Exception("invalid visible seam grip fixture");
            var held=t.Tick(.025);
            var painted=SpriteLayout.Plan(t.Motion.DisplayArea,held,image,null);
            Check(held.Foot.Mode==TravelMode.Held && t.Space.IsHeld(t.Actor) &&
                Math.Abs(painted.Center-original.Center)<=.51 &&
                Math.Abs(painted.ContactY-original.ContactY+distance)<=.51 &&
                DirectDrag.Hits(painted,pull,held.Path.Scale,held.Action.Pose.Right,[0]),
                $"seam grip keeps the same body under a vertical drag {tag} start={original.Center} held={painted.Center}");
            if(!held.Foot.Ground.Supports(held.Foot.X))
                throw new Exception("held seam foot fell outside its own temporary corridor");
            if(distance==75 && sign<0)drag.End(t.Actor,t.Motion);
            else drag.Finish(t.Actor,t.Motion,t.Scene,pull,t.Time);
            double x=painted.Center;
            for(int i=0;i<180;i++)
            {
                var step=t.Tick(.025);
                if(Math.Abs(step.Foot.X-x)>(other==east ? 5:6) || !double.IsFinite(step.Foot.X+step.Foot.Y))
                    throw new Exception($"seam release {tag} jumped from {x} to {step.Foot.X}");
                x=step.Foot.X;
                if(!t.Motion.CrossingDisplay && !t.Actor.InTransit && step.Foot.Mode==TravelMode.Walking)break;
            }
            Check(!t.Motion.CrossingDisplay && !t.Space.Moving && !t.Actor.InTransit &&
                t.At.Foot.Mode==TravelMode.Walking && t.At.Foot.Ground.Supports(x) &&
                t.Motion.DisplayArea==desk.Live[0] && t.At.Foot.Y==west.Work.Bottom,
                $"releasing the seam grip settles on the original floor {tag}");
        }
        // Losing the other monitor revokes the temporary corridor. A later
        // ordinary grip on the remaining desktop must not inherit the pass.
        foreach(var keep in new[]{west,east})
        {
            var desk=new SideBySide(west,east);
            var t=NearSeam(desk);
            for(int i=0;i<120 && t.Actor.X < -10;i++)
                if(!KeyStep(t,1))throw new Exception("seam detach setup failed");
            var draw=SpriteLayout.Plan(t.Motion.DisplayArea,t.At,image,null);
            var p=new Point(draw.Center,draw.ContactY-32*t.At.Path.Scale);
            var q=new Point(p.X,p.Y-10);
            var drag=new DirectDrag(t.Scene);
            if(!drag.Press(t.Actor,p,draw,t.At.Path.Scale,t.At.Action.Pose,1,t.Time,[0]) ||
                !drag.Track(t.Actor,t.Motion,q,t.Time))throw new Exception("seam detach press missed");
            desk.Live=[keep];
            // Release before the following render tick.
            drag.Finish(t.Actor,t.Motion,t.Scene,q,t.Time);
            for(int i=0;i<80;i++)t.Tick(.025);
            Check(!t.Motion.CrossingDisplay && !t.Space.Moving && !t.Actor.InTransit &&
                t.Motion.DisplayArea==keep && t.At.Foot.Ground.Supports(t.At.Foot.X) &&
                keep.Work.Contains(new Point(t.At.Foot.X,t.At.Foot.Y-1)),
                $"lost display cannot retain a captured seam on survivor {keep.DisplayId}");
            desk.Live=[west,east];
            var target=keep==west ? east:west;
            var x=target.Work.Left+target.Work.Width/2;
            t.Drop(x,west.Work.Bottom,image);
            for(int i=0;i<80;i++)t.Tick(.025);
            Check(t.Motion.DisplayArea==target && t.At.Foot.X==x && !t.Motion.CrossingDisplay &&
                !t.Space.Moving && !t.Actor.InTransit,
                "ordinary cross-display drag after reconnect retains the real cursor");
        }
    }
}
