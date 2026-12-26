using System.Windows;

namespace Avatar;
internal static partial class Checks
{
    private static void TeamDreamOverlay()
    {
        // PairIcon supplies only two abstract rectangles. The same sleeping
        // body must remain visible through a movement or item dream.
        var sleeper=PairIcon(33);
        sleeper.Art=7;
        sleeper.Expression=6;
        const double scale=1.6;
        int tested=0;
        foreach(int motion in new[]{5,DreamLoot.MotionId})
        {
            var inset=PairIcon(171);
            inset.Art=motion;
            var image=DreamBubble.Compose(sleeper,inset,motion,true,reflect:motion==DreamLoot.MotionId);
            if(image.Body!=sleeper || image.Expression!=6 || image.DreamArt!=motion ||
               image.DreamPicture!=inset || image.Feeling!=ThoughtFeeling.None || image.FaceEmote ||
               image.Speech || image.TopicPicture!=null)
                throw new Exception("a synthetic dream acquired a second overlay or changed the sleeper");
            foreach(double center in new[]{500d,-1420d})
            {
                var ink=SpriteLayout.Pixels(sleeper.Bounds,center,500,scale,true);
                var drawing=new SpriteLayout(new Rect(center-100,225,200,300),ink,image,500,true,false)
                    {Center=center};
                var dream=default(BubbleOrder).Next(drawing,scale,true,0,2,false);
                // The right edge is +43 * 1.6. A neighbour whose left
                // edge is 88 - 12 * 1.6 or 128 - 37 * 1.6 is tangent.
                foreach(double shift in new[]{0d,-.001,.001,-1d,1d})
                {
                    var body=SpriteLayout.Pixels(new Int32Rect(138,116,24,84),center+88+shift,500,scale,false);
                    var side=SpriteLayout.Pixels(BubbleSite.Above(sleeper,false).Bounds,
                        center+128+shift,500,scale,true);
                    var speech=new BubbleOrder(side,1,1,false,false,true);
                    // A third thought touches the opposite half of this dream.
                    // It stays clear of the neighbour even on true intrusion.
                    var later=new BubbleOrder(new Rect(center-36,350,52,42),3,2,false,false,true);
                    bool overlap=shift<0;
                    bool hitsBody=drawing.CoversPeer(body,scale,true);
                    bool hitsSpeech=dream.YieldsTo([speech],[]);
                    bool olderKeepsPriority=later.YieldsTo([dream],[ink,body,Rect.Empty]);
                    if(hitsBody!=overlap || hitsSpeech!=overlap || olderKeepsPriority==overlap)
                        throw new Exception($"dream tangent center={center} shift={shift} body={hitsBody} speech={hitsSpeech} prior={olderKeepsPriority}");
                    tested++;
                }
                var hand=new BubbleOrder(dream.Bounds,4,1,false,true);
                if(!dream.YieldsTo([hand],[]) || hand.YieldsTo([dream],[]))
                    throw new Exception("paired hand priority changed");
            }
            image.ReleaseImage();
            inset.ReleaseImage();
        }
        sleeper.ReleaseImage();
        Check(tested==20,"dream movement and item overlays respect peer tangency, genuine overlap and paired hands across two display origins");
    }
}
