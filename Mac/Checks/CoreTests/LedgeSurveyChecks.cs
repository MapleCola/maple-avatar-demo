using System.Windows;

namespace Avatar;

internal static class LedgeSurveyChecks
{
    private sealed class Desk : IEnvironmentSource, IDropSource
    {
        public DesktopArea Front=new(new Rect(0,0,3200,1800),2,11,new Rect(400,100,1800,1400));
        public bool Held;
        public int Reads;
        public nint ActiveWindow(double now)=>Front.Target;
        public Reading Read()=>new(Front,0);
        public bool IsMoving(nint handle)
        {
            Reads++;
            return Held && handle==Front.Target;
        }
        public DesktopArea? At(Point cursor)=>Front.Floor;
        public DesktopArea? Follow(nint handle)=>handle==Front.Target ? Front:null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[Front];
    }

    public static void Run()
    {
        var desk=new Desk();
        var scene=new Scene(desk);
        scene.Update(10);
        desk.Front=desk.Front with {Frame=new Rect(400,100,1773,1400)};
        scene.Update(10.2);
        Checks.Check(scene.NewLedge(10.6,0)==null && desk.Reads==0,
            "ledge survey skips native motion checks below 14 logical pixels");

        // The last pixel of a continuous resize reaches the threshold at 2x.
        desk.Held=true;
        desk.Front=desk.Front with {Frame=new Rect(400,100,1772,1400)};
        scene.Update(10.7);
        scene.Update(11.1);
        Checks.Check(Enumerable.Range(0,6).All(_=>scene.NewLedge(11.1,0)==null) && desk.Reads==1,
            "six walkers share one motion check while the resized window is held");

        desk.Held=false;
        scene.Update(11.125);
        var found=scene.NewLedge(11.125,0);
        Checks.Check(found is {} reveal && reveal.Before.Width-reveal.After.Width==28 &&
            scene.NewLedge(11.125,0)==found && scene.NewLedge(11.15,reveal.Serial)==null && desk.Reads==2,
            "ledge survey sees release on the next draw before another desktop sample");
    }
}
