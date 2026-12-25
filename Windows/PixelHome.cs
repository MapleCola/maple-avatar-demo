using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal sealed class PixelHome : Image
{
    public const int PixelWidth=HomeRoom.Width, PixelHeight=HomeRoom.Height;
    private static readonly BitmapSource?[] artwork=new BitmapSource?[4];
    internal int Phase {get;private set;}=-1;

    public PixelHome()
    {
        Width=PixelWidth;
        Height=PixelHeight;
        IsHitTestVisible=false;
        Focusable=false;
        Stretch=Stretch.Fill;
        SnapsToDevicePixels=true;
        // The two corners move the room, never mirror its numbered seats.
        FlowDirection=FlowDirection.LeftToRight;
        ShowPhase(HomeRoom.SkyPhase(DateTime.Now.Hour));
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.NearestNeighbor);
    }

    internal void ShowPhase(int phase)
    {
        if(Phase==phase)return;
        Source=artwork[phase]??=CreateArtwork(phase);
        Phase=phase;
    }

    private static BitmapSource CreateArtwork(int phase)
    {
        var image=BitmapSource.Create(Cottage.Width,Cottage.Height,96,96,PixelFormats.Pbgra32,
            null,Cottage.PixelsFor(phase).ToArray(),4*Cottage.Width);
        image.Freeze();
        return image;
    }
}
