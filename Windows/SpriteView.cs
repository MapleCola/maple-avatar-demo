using System;
using System.Windows;
using System.Windows.Media;

namespace Avatar;

public sealed class SpriteView : FrameworkElement
{
    internal bool Preview { get; init; }
    private readonly ImageDrawing drawing = new();
    private Frame? frame;
    internal bool Empty => frame == null && drawing.ImageSource == null;
    private Rect extent;

    internal void Show(Frame? next, Rect bounds)
    {
        if (frame == next && extent == bounds) return;
        // Hidden WPF visuals may keep the last drawing even without another render.
        if (frame != next) drawing.ImageSource = null;
        frame = next;
        extent = bounds;
        RenderOptions.SetBitmapScalingMode(this, Preview ? BitmapScalingMode.HighQuality : BitmapScalingMode.NearestNeighbor);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext context)
    {
        if (frame == null || extent.IsEmpty) return;
        double x = Math.Round(ActualWidth / 2), y = Math.Round(ActualHeight * 0.685);
        double fit = Math.Min(x / Math.Max(1, Math.Max(150 - extent.Left, extent.Right - 150)),
            Math.Min(y / Math.Max(1, 200 - extent.Top), (ActualHeight - y) / Math.Max(1, extent.Bottom - 200)));
        double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
        double scale = Math.Min(Preview ? 1 : 3, fit);
        if (!Preview && scale >= 1)
        {
            // The sample has 2 x 2 source pixels per cell, so half steps keep its edges sharp.
            double step = frame.IsSample ? 2 : 1;
            scale = Math.Floor(scale * dpi * step) / (dpi * step);
        }
        if (scale <= 0) return;
        var rect = new Rect(x - 150 * scale, y - 200 * scale, 300 * scale, 300 * scale);
        if (drawing.Rect != rect) drawing.Rect = rect;
        if (drawing.ImageSource != frame.Image) drawing.ImageSource = frame.Image;
        context.DrawDrawing(drawing);
    }
}
