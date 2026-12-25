using System.Windows;

namespace Avatar;

internal static class GuideSpanChecks
{
    public static void Run()
    {
        static bool Close(double a,double b)=>Math.Abs(a-b)<1e-6;
        int plans=0,borders=0,empty=0;
        var work=new Rect(-3840,-2140,3840,2160);
        var landing=new Ground(19,-3300,-960,-1660,1);
        foreach(double dpi in new[]{1,1.25,1.5,2})
        foreach(double size in new[]{.50,.80,1,1.50})
        foreach(bool rope in new[]{false,true})
        foreach(int side in new[]{-1,1})
        foreach(double gap in new[]{0,.5,1,24,239,476,1024,1350})
        {
            var rect=new Rect(-3440,landing.Y,2600,work.Bottom-gap-landing.Y);
            var area=new DesktopArea(work,dpi,landing.Id,rect);
            double scale=dpi*size, pin=side<0 ? rect.Left+3*dpi:rect.Right-3*dpi;
            var route=new FrameRoute(area,pin,work.Bottom,rect.Top+22*scale,scale,rect.Bottom,
                rope,landing,landing.Clamp(pin-12*side*scale));
            foreach(double time in new[]{0,.14,.26,route.Summit*.25,route.Summit*.55,
                        route.Summit*.94,route.Summit-.001,route.Summit+.01,route.Duration})
            {
                var pose=route.At(time);
                var d=new ClimbDrawing(route,pose);
                var art=new Rect(Math.Floor(pose.X-45*scale),Math.Floor(pose.Y-91*scale),
                    Math.Ceiling(90*scale),Math.Ceiling(96*scale));
                var box=GuideLayout.View(d,art,work,scale);
                var g=GuideLayout.Plan(d,box,scale);
                if(gap==0 || pose.Phase==RailPhase.Crest || pose.Finished)
                {
                    if(box!=art || g!=null)throw new Exception("a line crossed into the window");
                    empty++;
                    continue;
                }
                if(g is not {} l || l.Rope!=rope || !box.Contains(art) || box.Width!=art.Width ||
                   !Close(box.Top+l.First*scale,rect.Bottom) ||
                   !Close(box.Top+l.Last*scale,work.Bottom) ||
                   !Close(box.Left+l.X*scale,pin) ||
                   !Close(l.Rung,l.First) || l.Pitch!=(rope?6:12))
                    throw new Exception($"detached line at {pose.Phase}, {gap} px, {scale}x");
                if(pose.Phase==RailPhase.Edge && gap>320*scale)
                {
                    if(box.Top+l.First*scale+1e-6<pose.Y)
                        throw new Exception("the guide followed the hands above the lower border");
                    borders++;
                }
                plans++;
            }
        }
        Checks.Check(plans==3136 && borders>0 && empty==1472,
            "full floor-to-window gap for both grips, including spans over 320, with no line inside the window");
        Console.WriteLine($"GUIDE-SPAN visible={plans} onBorderAfterLongGap={borders} absent={empty}");
    }
}
