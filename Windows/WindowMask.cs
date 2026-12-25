using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Avatar;

// The transparent layered HWND must render zero alpha at every covered pixel.
// HTTRANSPARENT alone cannot route a hit to another process. Clip the common
// ancestor of the pet, its bubble and the climbing guide before composition.
internal sealed class WindowMask
{
    private RectangleGeometry? clipHost;
    private readonly GeometryGroup clipCuts=new() { FillRule=FillRule.Nonzero };
    private CombinedGeometry? visiblePart;

    public void Apply(Canvas canvas,Occlusion mask,Rect host,double device,ReadOnlySpan<Rect> windowCuts)
    {
        bool hidden=mask.Full;
        // A full display covers the entire overlay, including the guide.
        // Use zero opacity to avoid a fractional-DPI fringe at its borders.
        foreach(var cut in windowCuts)
            if (cut.Contains(host)) { hidden=true; break; }
        double opacity=hidden ? 0 : 1;
        if (canvas.Opacity!=opacity) canvas.Opacity=opacity;
        int count=0;
        void Cut(Rect global)
        {
            // Subtract the physical origin before scaling to WPF units.
            var local=GameMask.Local(global,host,device);
            if (local.IsEmpty) return;
            if (clipCuts.Children.Count==count) clipCuts.Children.Add(new RectangleGeometry(local));
            else if (clipCuts.Children[count] is RectangleGeometry item && item.Rect!=local) item.Rect=local;
            count++;
        }
        if (!hidden)
        {
            if (!mask.Cut.IsEmpty) Cut(mask.Cut);
            foreach (var cut in windowCuts) Cut(cut);
        }
        while (clipCuts.Children.Count>count) clipCuts.Children.RemoveAt(clipCuts.Children.Count-1);
        if (count==0)
        {
            if (canvas.Clip!=null) canvas.Clip=null;
            return;
        }
        clipHost ??= new RectangleGeometry();
        // A nonzero union keeps overlapping popup and game cuts transparent.
        visiblePart ??= new CombinedGeometry(GeometryCombineMode.Exclude,clipHost,clipCuts);
        var outer=new Rect(0,0,host.Width/device,host.Height/device);
        if (clipHost.Rect!=outer) clipHost.Rect=outer;
        if (canvas.Clip!=visiblePart) canvas.Clip=visiblePart;
    }

    public void Clear(Canvas canvas)
    {
        canvas.Clip=null;
        canvas.Opacity=1;
        visiblePart=null;
        clipHost=null;
        clipCuts.Children.Clear();
    }
}
