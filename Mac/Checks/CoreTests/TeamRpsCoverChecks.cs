using System.Windows;

namespace Avatar;

internal static partial class FriendlyRoundChecks
{
    internal static void RunRpsCover()
    {
        DeviceEmoji.Clear();
        try
        {
            Register();
            foreach(bool cover in new[]{false,true})
            foreach(int heldAt in new[]{0,1,2})
            foreach(int which in new[]{0,1})
            {
                var p=new Pair(count:3);
                p.Ready();
                var round=p.Round;
                var first=p.Render(which,3.15);
                p.Render(1-which,3.15);
                var hand=first.DecorationPixels(Path.Scale,which==0);
                var s=p.Space;
                var held=p.Pets[2];
                if(!s.BeginDrag(held,held.X,p.Clock+3.2))throw new Exception("cannot grab the bystander");
                double when=p.Clock+3.25;
                for(int i=0;i<3;i++)
                {
                    if(i!=heldAt)
                    {
                        p.Render(i<heldAt ? i:i-1,3.25);
                        continue;
                    }
                    // Place a real held-body layout over one sign or directly
                    // above it. A horizontal-only check cannot tell these apart.
                    var frame=p.Ordinary[2];
                    var b=frame.Bounds;
                    double x=hand.Left+hand.Width*.5-(b.X+b.Width*.5-150)*Path.Scale;
                    double y=hand.Top+hand.Height*.5-(b.Y+b.Height*.5-200)*Path.Scale-(cover ? 0:360);
                    var motion=new WalkResult(Path,new Performance(x,0,new Pose(0,false,0),frame),
                        new(Ground.Of(Floor),x,y,TravelMode.Held,0),true,false);
                    var rendered=SpriteLayout.Plan(Area,motion,frame,frame,actor:held,now:when);
                    if((Rect.Intersect(rendered.Ink,hand) is {Width:>0,Height:>0})!=cover)
                        throw new Exception("bad held body placement");
                }
                if(round.BothConfirmed(when)==cover)
                    throw new Exception($"wrong visibility with dragged body in callback {heldAt} over hand {which}");
                s.Drop(held,1900,p.Clock+3.3);
                if(cover)
                {
                    s.Evaluate(p.Pets[0],p.Clock+3.35);
                    if(round.Scored || s.Reacting)throw new Exception("covered play survived release");
                }
                else
                {
                    for(int i=2;i<=13;i++) {p.Render(0,3.15+i*.1);p.Render(1,3.15+i*.1);}
                    p.Render(0,4.73);p.Render(1,4.73);
                    if(round.Result(0)!=1 || round.Result(1)!=-1)throw new Exception("clear hands lost their result");
                }
            }
            Check(true,"only actual sign overlap interrupts a third-party drag, either hand and every held callback order");
        }
        finally{DeviceEmoji.Clear();}
    }
}
