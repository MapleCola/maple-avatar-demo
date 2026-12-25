using System;
using System.Windows;
using System.Windows.Media;

namespace Avatar;

// A single local drawing, underneath the sprite. No additional HWND or input surface.
// Rungs are anchored to the window, so a moving overlay does not carry them with it.
internal readonly record struct GuideLayout(bool Rope,double X,double First,double Last,double Rung,double Pitch)
{
    // The rope is attached to the lower edge, never to the moving grip.
    // Above it the same hand-over-hand animation grips the window itself.
    private static bool Visible(ClimbDrawing d,double scale) =>
        !d.Pose.Finished && d.Pose.Phase!=RailPhase.Crest && scale>0 && double.IsFinite(scale) &&
        double.IsFinite(d.Route.Start) && double.IsFinite(d.Route.Join) && d.Route.Start>d.Route.Join;

    public static Rect View(ClimbDrawing? drawing,Rect host,Rect work,double scale)
    {
        if (drawing is not { } d || !Visible(d,scale) || host.IsEmpty || work.IsEmpty)return host;
        // Keep the current monitor as the bound even for long spans. Union
        // changes neither the sprite's world-space origin nor its hit area.
        double top=Math.Max(work.Top,Math.Floor(d.Route.Join-180*scale));
        double end=Math.Min(work.Bottom,Math.Ceiling(d.Route.Start));
        if(top<end)host.Union(new Rect(host.Left,top,host.Width,end-top));
        return host;
    }
    public static GuideLayout? Plan(ClimbDrawing? drawing,Rect host,double scale)
    {
        if(drawing is not { } d || !Visible(d,scale) || host.IsEmpty)return null;
        double top=Math.Max(host.Top,d.Route.Join);
        double bottom=Math.Min(host.Bottom,d.Route.Start);
        if(top>=bottom || d.Route.X<host.Left || d.Route.X>host.Right) return null;
        double spacing=d.Route.Rope ? 6:12;
        double pitch=spacing*scale;
        double rung=d.Route.Join+Math.Ceiling((top-d.Route.Join)/pitch)*pitch;
        return new(d.Route.Rope,(d.Route.X-host.Left)/scale,(top-host.Top)/scale,
            (bottom-host.Top)/scale,(rung-host.Top)/scale,spacing);
    }
}

internal sealed class ClimbGuide : FrameworkElement
{
    private static Pen Stroke(uint rgb,double width)
    {
        var pen=new Pen(new SolidColorBrush(Color.FromRgb((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb)),width);
        pen.Freeze();
        return pen;
    }
    private static readonly Pen Outline=Stroke(0x423126,3.5), Core=Stroke(0xF2B960,2),
        Twine=Stroke(0xFFF1B9,1), Shade=Stroke(0xA8592C,1);
    private readonly ScaleTransform transform=new();
    private readonly RectangleGeometry outside=new();
    private GuideLayout? layout;
    public ClimbGuide()
    {
        IsHitTestVisible=Focusable=false;
        Visibility=Visibility.Collapsed;
        RenderTransform=transform;
    }
    public void Update(ClimbDrawing? drawing,Rect host,double scale,double dpi)
    {
        var next=GuideLayout.Plan(drawing,host,scale);
        if (next==null && layout==null) return;
        if (next!=null)
        {
            double zoom=scale/dpi;
            if (transform.ScaleX!=zoom) transform.ScaleX=transform.ScaleY=zoom;
            if (Width!=host.Width/scale) Width=host.Width/scale;
            if (Height!=host.Height/scale) Height=host.Height/scale;
        }
        if (next==layout) return;
        Visibility=next.HasValue ? Visibility.Visible : Visibility.Collapsed;
        layout=next;
        InvalidateVisual();
    }
    protected override void OnRender(DrawingContext dc)
    {
        if(layout is not { } g) return;
        // A rung is centered on the join. Clip its upper half as well as
        // any twist at the foot so the ornament never crosses either end.
        outside.Rect=new Rect(0,g.First,Width,g.Last-g.First);
        dc.PushClip(outside);
        void Line(Pen p,double x1,double y1,double x2,double y2) =>
            dc.DrawLine(p,new Point(g.X+x1,y1),new Point(g.X+x2,y2));
        void Cable(double x)
        {
            Line(Outline,x,g.First,x,g.Last);
            Line(Core,x,g.First,x,g.Last);
            Line(Twine,x-.5,g.First,x-.5,g.Last);
        }
        if(g.Rope) Cable(0);
        else { Cable(-12); Cable(12); }
        for(double y=g.Rung;y<g.Last;y+=g.Pitch)
        {
            if(g.Rope)
            {
                Line(Shade,-1,y,1,y+1.5);
                Line(Twine,-1,y+1.5,1,y+3);
            }
            else
            {
                Line(Outline,-12,y,12,y);
                Line(Core,-12,y,12,y);
                Line(Twine,-11,y-.5,11,y-.5);
            }
        }
        dc.Pop();
    }
}
