using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    // Exercise the actual WPF clip, including geometry reused on the next
    // frame. No HWND, screen capture, game data or network access is needed.
    private static void CheckWindowMaskPixels()
    {
        const int w=210,h=105;
        var host=new Rect(-243,-71,w,h);
        Rect At(int x,int y,int width,int height) => new(host.X+x,host.Y+y,width,height);
        var clear=new Occlusion(false,Rect.Empty);
        var clip=new WindowMask();
        var canvas=new Canvas { ClipToBounds=true };
        var root=new Border { Background=Brushes.Transparent,Child=canvas };
        var body=new Border { Background=Brushes.Purple };
        var guide=new Border { Background=Brushes.Brown };
        canvas.Children.Add(body);
        canvas.Children.Add(guide);
        foreach (double dpi in new[] {1,1.25,1.5,1.75,2})
        {
            var size=new Size(w/dpi,h/dpi);
            body.Width=size.Width;
            body.Height=size.Height;
            guide.Width=9/dpi;
            guide.Height=size.Height;
            Canvas.SetLeft(guide,65/dpi);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            void Verify(string name,Occlusion popup,params Rect[] cuts)
            {
                clip.Apply(canvas,popup,host,dpi,cuts);
                // A detached visual does not get a layout pass between changing
                // Clip and RenderTargetBitmap.Render. Match the on-screen frame.
                root.UpdateLayout();
                var bitmap=new RenderTargetBitmap(w,h,96*dpi,96*dpi,PixelFormats.Pbgra32);
                bitmap.Render(root);
                var pixels=new byte[w*h*4];
                bitmap.CopyPixels(pixels,4*w,0);
                for (int y=0;y<h;y++)
                for (int x=0;x<w;x++)
                {
                    double px=host.Left+x+.5,py=host.Top+y+.5;
                    bool In(Rect r) => px>=r.Left && px<r.Right && py>=r.Top && py<r.Bottom;
                    bool hidden=popup.Full || In(popup.Cut);
                    foreach (var cut in cuts) hidden|=In(cut);
                    byte alpha=pixels[4*(w*y+x)+3];
                    if (alpha!=(hidden ? 0 : 255))
                        throw new Exception($"WPF {name} at {dpi:P0}, pixel ({x},{y}) alpha {alpha}, hidden={hidden}");
                }
                Check(true,$"WPF {name} at {dpi:P0} preserves exact masked and visible alpha");
            }
            Verify("overlapping cuts",new(false,At(37,6,42,50)),At(17,-3,65,76),At(65,21,52,67),At(130,38,116,79));
            Verify("one visible column",clear,At(-2,-3,73,h+4),At(72,0,w-72,h));
            Verify("adjacent cuts",clear,At(0,0,72,h),At(72,0,w-72,h));
            Verify("one hidden column",clear,At(68,0,1,h));
            Verify("whole popup",new(true,Rect.Empty));
            var passage=new WindowPassage();
            var foreground=new CoverWindow(3,30,At(40,15,90,61));
            var large=new CoverWindow(4,40,At(1,0,w-1,h-8),Maximized:true,Monitor:host);
            var full=passage.Update([foreground,large],3,host,behindWithoutExit:false);
            Check(full.Length==1 && full[0]==host,"maximized display includes guide and bottom strip");
            Verify("maximized below a smaller window",clear,full);
            var excluded=large with {Maximized=false,Excluded=true,Bounds=At(63,0,10,h)};
            var narrow=passage.Update([foreground,excluded],3,host,behindWithoutExit:false);
            Check(narrow.Length==1 && narrow[0]==excluded.Bounds,"excluded window remains a continuous strip");
            Verify("excluded strip crossing the guide",clear,narrow);
            Verify("restored after closing",clear,passage.Update([],0,host));
            Verify("no residual clip",clear,At(w,0,10,h));
        }
        clip.Clear(canvas);
        Check(canvas.Clip==null && canvas.Opacity==1,"WPF mask releases all drawing state");
    }
}
