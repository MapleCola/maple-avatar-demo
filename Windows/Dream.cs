using System;
using System.Buffers;

namespace Avatar;

// A miniature in a thought bubble, never a change to the real pose or physics.
// Keep at most one clip, and paint each distinct frame only on first use.
internal sealed class DreamBubble
{
    private readonly Frame?[] cells=new Frame?[5];
    private Frame? sleeper;
    private Slot[]? arc;

    internal static bool Fits(Frame body) => body.Bounds.Y>=83;

    internal void Begin(Frame body,Slot[] slots)
    {
        End();
        if(!Fits(body) || slots.Length is 0 or >5)return;
        sleeper=body;
        arc=slots;
    }

    internal void End()
    {
        if(arc==null)return;
        foreach(var cell in cells)cell?.ReleaseImage();
        Array.Clear(cells);
        sleeper=null; arc=null;
    }

    internal Frame? Picture(double t)
    {
        if(arc==null || sleeper==null)return null;
        int index=(int)(t/.29)%arc.Length;
        if(arc[index].Frame is not {} miniature)return null;
        return cells[index]??=Compose(sleeper,miniature,arc[index].Motion.Id);
    }

    private static Frame Compose(Frame body,Frame miniature,int id)
    {
        var pool=ArrayPool<byte>.Shared;
        var sheet=pool.Rent(360000);
        var sprite=pool.Rent(360000);
        try {
            body.Image.CopyPixels(sheet,1200,0);
            miniature.Image.CopyPixels(sprite,1200,0);
            miniature.ReleaseImage();
            int cx=149,cy=body.Bounds.Y-49;
            void Dot(int x,int y,int color) {
                int p=4*(y*300+x);
                sheet[p]=(byte)color;sheet[p+1]=(byte)(color>>8);
                sheet[p+2]=(byte)(color>>16);sheet[p+3]=255;
            }
            void Disc(int x,int y,int r,int color) {
                for(int i=-r;i<=r;i++)for(int j=-r;j<=r;j++)
                    if(i*i+j*j<=r*r)Dot(cx+x+i,cy+y+j,color);
            }
            const int rim=0x213357, pearl=0xfff5dd, sky=0x425594;
            Disc(-12,44,3,rim);Disc(-12,44,2,pearl);
            Disc(-5,36,5,rim);Disc(-5,36,3,pearl);
            for(int layer=0;layer<3;layer++) {
                int color=layer==0?rim:layer==1?pearl:sky;
                Disc(0,-1,30-2*layer,color);
                Disc(-19,3,21-2*layer,color);
                Disc(19,3,21-2*layer,color);
            }
            for(int j=-3;j<=3;j++) {
                Dot(cx+29,cy-1+j,0xffdb88);Dot(cx+29+j,cy-1,0xffdb88);
                Dot(cx-29,cy+6+j,pearl);Dot(cx-29+j,cy+6,pearl);
            }
            var b=miniature.Bounds;
            double scale=Math.Min(46.0/b.Width,44.0/b.Height);
            int w=Math.Max(1,(int)(scale*b.Width)),h=Math.Max(1,(int)(scale*b.Height));
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int p=4*((b.Y+y*b.Height/h)*300+b.X+x*b.Width/w);
                int a=sprite[p+3];if(a==0)continue;
                int dst=4*((cy-1+y-h/2)*300+cx+x-w/2);
                for(int c=0;c<3;c++)sheet[dst+c]=(byte)Math.Min(255,sprite[p+c]+(255-a)*sheet[dst+c]/255);
            }
            return new Frame(sheet,body,miniature,id,cx,cy);
        } finally { pool.Return(sheet,true);pool.Return(sprite,true); }
    }
}
