using System;
using System.Buffers;
using System.Windows;

namespace Avatar;

// All dimensions are in the original 300 x 300 sheet. Side is relative
// to the sheet before the host reflects it. Keep the tail inside the bounds.
internal readonly record struct BubbleSite(int X,int Y,int Side,int Diameter)
{
    internal static BubbleSite Above(Frame body,bool dream) =>
        new(dream ? 149:158,body.Bounds.Y-36,0,42);
    internal int Glyph => Side==0 ? 28:(int)Math.Round(Diameter*.68);
    internal int Portrait => Side==0 ? 38:(int)Math.Round(Diameter*.90);
    internal Int32Rect Bounds => Side==0 ? new(X-28,Y-21,57,56)
        : new(X-Diameter/2,Y-Diameter/2,Diameter,Diameter);
}

// A miniature in a thought bubble, never a change to the real pose or physics.
// Keep at most one clip, and paint each distinct frame only on first use.
internal sealed class DreamBubble
{
    private readonly Frame?[] cells=new Frame?[5];
    private Frame? sleeper;
    private Slot[]? arc;

    internal static bool Fits(Frame body) => body.Bounds.Y>=57;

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
        return cells[index]??=Compose(sleeper,miniature,arc[index].Motion.Id,true);
    }

    // Recall a climb on its own type of rail, flying after jumping, or
    // practising a shot after an attack. Activity and expression break ties.
    internal static int Relevance(int id,DayMode mode,ThoughtCue memory)
    {
        bool matches=memory.Motion switch {
            8=>id==38, 9=>id==39, 5 or 6=>id is 5 or 36 or 40,
            2 or 3=>id==34, 4 or 7=>id==41, 11=>id==35,
            12=>id==37, >=13 and <=32=>id is 30 or 31 or 32 or 37,
            _=>false
        };
        bool activity=mode switch {
            DayMode.Work or DayMode.Video=>id is 35 or 41,
            DayMode.Game=>id is 5 or 35 or 36,
            DayMode.Boss=>id is 30 or 31 or 32,
            DayMode.Hunt=>id is 30 or 34 or 37,
            DayMode.Rest=>id is 41 or 5 or 40,
            _=>false
        };
        bool feeling=memory.Feeling switch {
            ThoughtFeeling.Wink or ThoughtFeeling.Joy=>id is 5 or 36 or 40,
            ThoughtFeeling.Cheer=>id is 5 or 30 or 36,
            ThoughtFeeling.Focus or ThoughtFeeling.Stern=>id is 30 or 31 or 32 or 35,
            ThoughtFeeling.Surprise=>id is 33 or 36,
            ThoughtFeeling.Curious=>id is 34 or 35 or 38 or 39,
            _=>id is 41 or 40
        };
        // Falling over only fits a startled reaction. A sitting dream is a
        // gentler fallback if the preferred action has not finished loading.
        return (matches?8:0)+(activity?6:0)+(feeling?4:0)+(id==41?1:id==33 && !feeling?-6:0);
    }

    internal static Frame Compose(Frame body,Frame miniature,int id,bool dream,BubbleSite? location=null) =>
        Paint(body,miniature,id,dream,ThoughtFeeling.None,null,false,location??BubbleSite.Above(body,dream),null);

    internal static Frame Emoji(Frame body,ThoughtFeeling feeling,byte[] pixels,bool right,
        BubbleSite? location=null,Frame? portrait=null) =>
        Paint(body,null,-1,false,feeling,pixels,right,location??BubbleSite.Above(body,false),portrait);

    private static Frame Paint(Frame body,Frame? miniature,int id,bool dream,
        ThoughtFeeling feeling,byte[]? glyph,bool right,BubbleSite site,Frame? portrait)
    {
        int cx=site.X,cy=site.Y,side=site.Side;
        var b=site.Bounds;
        if(b.X<0 || b.Y<0 || b.X+b.Width>300 || b.Y+b.Height>300 ||
           glyph!=null && glyph.Length!=DeviceEmoji.Bytes)return body;
        var pool=ArrayPool<byte>.Shared;
        var sheet=pool.Rent(360000);
        try {
            body.Image.CopyPixels(sheet,1200,0);
            void Dot(int x,int y,int color) {
                int p=4*((cy+y)*300+cx+x);
                sheet[p]=(byte)color;sheet[p+1]=(byte)(color>>8);sheet[p+2]=(byte)(color>>16);sheet[p+3]=255;
            }
            void Disc(int x,int y,int radius,int color) {
                for(int i=-radius;i<=radius;i++)for(int j=-radius;j<=radius;j++)
                    if(i*i+j*j<=radius*radius)Dot(x+i,y+j,color);
            }
            const int rim=0x213357, pearl=0xfff5dd, sky=0x425594;
            int edge=glyph==null ? pearl : portrait==null ? 0xffffff:0xc8e6f2;
            if(side==0)
            {
                Disc(-8,32,2,rim);Disc(-8,32,1,edge);
                Disc(-3,25,4,rim);Disc(-3,25,2,edge);
                for(int layer=0;layer<(glyph==null ? 3 : 2);layer++) {
                    int color=layer==0 ? rim : layer==1 ? edge : sky;
                    int border=layer==2 ? 3:layer;
                    Disc(0,0,21-border,color);
                    Disc(-14,2,14-border,color);
                    Disc(14,2,14-border,color);
                }
            }
            else
            {
                // Tuck the trail into the lower corner. Even on the two
                // seats nearest the posts, the face keeps the full disc.
                int d=site.Diameter,half=d/2;
                int dot=Math.Max(1,d/19);
                int corner=(d-1)/2-dot;
                Disc(-side*corner,corner,dot,rim);
                Disc(-side*corner,corner,dot-1,edge);
                int inner=(int)Math.Round(.38*d);
                Disc(-side*inner,inner,dot+1,rim);
                Disc(-side*inner,inner,dot,edge);
                // A half-pixel centre permits odd and even diameters alike.
                // Quantizing only the radius would double the size variation.
                int border=Math.Max(1,d/30);
                for(int j=0;j<d;j++)for(int i=0;i<d;i++) {
                    int x=2*i+1-d,y=2*j+1-d;
                    int distance=x*x+y*y;
                    if(distance>d*d)continue;
                    int inside=d-2*border,field=d-6*border;
                    Dot(i-half,j-half,distance>inside*inside ? rim :
                        glyph==null && distance<=field*field ? sky:edge);
                }
            }
            if(glyph!=null) {
                // Counter the host's sheet reflection only inside the glyph.
                // A rounded portrait has transparent corners and can fill
                // the inner disc. Keep more padding around rectangular OS tiles.
                int d=portrait==null ? site.Glyph:site.Portrait;
                Blit(sheet,cx,cy,d,d,glyph,DeviceEmoji.Side,new(0,0,DeviceEmoji.Side,DeviceEmoji.Side),right);
            }
            else {
                if(side==0)
                    for(int j=-2;j<=2;j++) {
                        Dot(21,j,0xffdb88);Dot(21+j,0,0xffdb88);
                        Dot(-21,4+j,pearl);Dot(-21+j,4,pearl);
                    }
                var sprite=pool.Rent(360000);
                try {
                    miniature!.Image.CopyPixels(sprite,1200,0);
                    if(miniature!=body)miniature.ReleaseImage();
                    var art=miniature.Bounds;
                    double scale=Math.Min((side==0 ? 32.0:site.Glyph)/art.Width,
                                          (side==0 ? 30.0:site.Glyph)/art.Height);
                    int w=Math.Max(1,(int)(scale*art.Width)),h=Math.Max(1,(int)(scale*art.Height));
                    Blit(sheet,cx,cy,w,h,sprite,300,art,false);
                } finally {pool.Return(sprite,true);}
            }
            return new Frame(sheet,body,miniature,id,site,feeling,dream,right,portrait);
        } finally {pool.Return(sheet,true);}
    }

    // Average each source footprint in premultiplied BGRA. A one-pixel eye
    // or a narrow weapon should not vanish when a room leaves only a small gap.
    private static void Blit(byte[] sheet,int cx,int cy,int w,int h,byte[] pixels,int stride,
        Int32Rect source,bool reflect)
    {
        int sw=source.Width,sh=source.Height,area=sw*sh;
        for(int y=0;y<h;y++)for(int x=0;x<w;x++) {
            int dst=4*((cy+y-h/2)*300+cx+(reflect ? w-1-x:x)-w/2);
            if(sheet[dst+3]==0)continue;
            int x0=x*sw,x1=x0+sw,y0=y*sh,y1=y0+sh;
            int b=0,g=0,r=0,a=0;
            for(int j=y0/h;j*h<y1;j++) {
                int weight=Math.Min((j+1)*h,y1)-Math.Max(j*h,y0);
                for(int i=x0/w;i*w<x1;i++) {
                    int count=weight*(Math.Min((i+1)*w,x1)-Math.Max(i*w,x0));
                    int p=4*((source.Y+j)*stride+source.X+i);
                    b+=count*pixels[p];g+=count*pixels[p+1];r+=count*pixels[p+2];a+=count*pixels[p+3];
                }
            }
            int Blend(int value,int background) =>
                Math.Min(255,(value+(int)((255L*area-a)*background/255)+area/2)/area);
            sheet[dst]=(byte)Blend(b,sheet[dst]);
            sheet[dst+1]=(byte)Blend(g,sheet[dst+1]);
            sheet[dst+2]=(byte)Blend(r,sheet[dst+2]);
        }
    }
}
