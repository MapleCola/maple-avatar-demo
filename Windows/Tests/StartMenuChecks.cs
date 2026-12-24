using System;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // No OS calls or real foreground windows in these observation tests.
    private static void CheckStartMenuObserver()
    {
        Check(StartMenuObserver.IsFamily("Microsoft.Windows.StartMenuExperienceHost_cw5n1h2txyewy\0") &&
            !StartMenuObserver.IsFamily("Microsoft.Windows.ShellExperienceHost_cw5n1h2txyewy") &&
            !StartMenuObserver.IsFamily("Microsoft.Windows.StartMenuExperienceHost_other") &&
            StartMenuObserver.IsImage(@"C:\sample\StartMenuExperienceHost.exe") &&
            !StartMenuObserver.IsImage(@"C:\sample\NotStartMenuExperienceHost.exe"),
            "only the dedicated Start package and exact image can qualify");
        var work=new Rect(-1920,-100,1920,1040);
        DesktopArea? area=null;
        uint owner=80;
        int reads=0,lookups=0;
        var probe=new StartMenuObserver(h=>{reads++; return (owner,area);},
            pid=>{lookups++; return pid==81;});
        DesktopArea At(nint h,double y)=>new(work,1.5,h,new(-1400,y,810,930-y));
        area=At(12,925);
        for (int i=0;i<40;i++) CheckEmpty(probe.Observe(i*.025,12));
        Check(reads==1 && lookups==1,"other popup owners never trigger repeated Start queries");

        owner=81;
        area=null;
        CheckEmpty(probe.Observe(1,13));
        area=At(13,920);
        var first=probe.Observe(1.025,13);
        Check(first.Id==13 && first.Bounds==area.Value.Frame && first.Time==1.025 &&
            probe.Observe(1.025,13)==first && reads==3 && lookups==2,
            "two pets share the real first DWM rectangle after a delayed opening");
        for (int i=2;i<=16;i++)
        {
            area=At(13,920-i*20);
            var sample=probe.Observe(1+.025*i,13);
            if (sample.Bounds!=area.Value.Frame) throw new Exception("lost a live Start edge");
        }
        int burst=reads;
        var cached=probe.Observe(1.475,13);
        Check(burst==reads && Math.Abs(cached.Time-1.4)<.001 &&
            probe.Observe(1.55,13).Time==1.55 && reads==burst+1 && lookups==2,
            "only the opening has a short burst, cached observations retain the original time");
        owner=82;
        CheckEmpty(probe.Observe(1.7,13));
        owner=81;
        CheckEmpty(probe.Observe(1.85,13));
        CheckEmpty(probe.Observe(1.9,0));
        Check(probe.Observe(2,13).Id==13 && lookups==3,
            "a reused handle needs a fresh foreground entry and host validation");
        area=At(13,420) with { Work=new Rect(0,0,1920,1040) };
        CheckEmpty(probe.Observe(2.05,13));
        area=At(14,500) with { Frame=new Rect(-1600,0,810,430) };
        CheckEmpty(probe.Observe(2.1,14));
        area=At(15,-100);
        CheckEmpty(probe.Observe(2.2,15));
        area=At(16,920) with { Frame=new Rect(-1400,945,810,80) };
        CheckEmpty(probe.Observe(2.3,16));
        area=At(17,920);
        Check(probe.Observe(2.4,17).Id==17 && probe.Observe(2.425,0).Id==0,
            "negative-origin and scaled screens work while misplaced, stale or closed panels do not");

        static void CheckEmpty(PopupObservation value)
        {
            if (value.Id!=0) throw new Exception("an unconfirmed popup was identified as Start");
        }
    }
}
