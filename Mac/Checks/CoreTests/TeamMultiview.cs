using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckTeamMultiview()
    {
        var image=Sample.Make(new Library().Groups[0][0]);
        // X is a logical distance from the working area's origin. None of
        // these expected values use the adaptive margin or Ground.Left.
        double? replacementX=null;
        foreach(bool ids in new[]{true,false})
        {
            var start=west with {DisplayId=ids?17u:0u};
            var big=start with {Work=new(-2560,-1416,2560,1380),Monitor=new(-2560,-1440,2560,1440)};
            var hidpi=start with {Work=new(1440,24,3840,2032),Monitor=new(1440,0,3840,2160),Dpi=2};
            if(!ids)
            {
                // Geometry-only desktops may resize in place. Disjoint
                // anonymous monitors are checked separately below.
                big=big with {Work=new(-1440,-516,2560,1382),Monitor=new(-1440,-540,2560,1440)};
                hidpi=hidpi with {Work=new(-1440,-1236,3840,2102),Monitor=new(-1440,-1260,3840,2160)};
            }
            var desk=new SideBySide(start);
            var t=new Tour(new World(),177,scene:new Scene(desk));
            t.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
            t.Tick();
            t.Drop(-840,700,image);
            void Expect(DesktopArea current,double expected,double scale)
            {
                desk.Live=[current];
                for(int i=0;i<32;i++)t.Tick();
                var foot=t.At.Foot;
                if(t.Motion.DisplayArea!=current || !CloseTo(foot.X,expected) ||
                   !CloseTo(t.Actor.X,expected) || foot.Y!=current.Work.Bottom ||
                   foot.Mode!=TravelMode.Walking || !foot.Ground.Supports(foot.X) ||
                   t.At.Path.Scale!=scale || t.Actor.SizePercent!=100)
                    throw new Exception($"floor relocation ids={ids} wanted X={expected}, Y={current.Work.Bottom}, scale={scale}, got {foot}, scale={t.At.Path.Scale}");
            }
            Expect(start,-840,1.5);
            Expect(big,ids?-1960:-840,2.5);
            Expect(hidpi,ids?2640:-240,4);
            Expect(start,-840,1.5);
            // The new half-width is larger than the old free margin.
            t.Drop(-1320,700,image);
            Expect(start,-1320,1.5);
            Expect(big,ids?-2375:-1255,2.5);
            Expect(start,-1255,1.5);
            t.Drop(-840,700,image);
            Expect(start,-840,1.5);
            var replacement=big with {DisplayId=ids?42u:0u,Work=new(0,24,2560,1380),Monitor=new(0,0,2560,1440)};
            desk.Live=[replacement];
            for(int i=0;i<32;i++)t.Tick();
            if(t.Motion.DisplayArea!=replacement || !t.At.Foot.Ground.Supports(t.Actor.X) ||
               t.At.Foot.Mode!=TravelMode.Walking || replacementX is {} known && !CloseTo(known,t.Actor.X))
                throw new Exception("disjoint anonymous display must recover like a known replacement");
            replacementX=t.Actor.X;
            Check(true,$"display change holds local foot across negative origins, visual zoom and DPI and clamps unsafe contact, ids={ids}");
        }
    }
}
