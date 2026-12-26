using System;
using System.Buffers;
using System.Windows;

namespace Avatar;

// All dimensions are in the original 300 x 300 sheet. Side is relative
// to the sheet before the host reflects it. Keep the tail inside the bounds.
internal readonly record struct BubbleSite(int X,int Y,int Side,int Diameter)
{
    internal static BubbleSite Above(Frame body,bool dream) =>
        dream && body.Bounds.Y>=81 ? new(149,body.Bounds.Y-50,0,62) :
        new(dream ? 149:158,body.Bounds.Y-36,0,42);
    internal bool Wide => Side==0 && Diameter==62;
    internal int Glyph => Side==0 ? 28:(int)Math.Round(Diameter*.68);
    internal int Portrait => Side==0 ? 38:(int)Math.Round(Diameter*.90);
    internal Int32Rect Bounds => Wide ? new(X-42,Y-31,85,80) :
        Side==0 ? new(X-28,Y-21,57,56)
        : new(X-Diameter/2,Y-Diameter/2,Diameter,Diameter);
}

// Keep a single camera for a whole clip. A raised hand or a long weapon
// must not move the camera, shrink the actor or change the landing point.
internal readonly record struct DreamShot(Frame Picture,int Id,Int32Rect Bounds,int Lift)
{
    internal static DreamShot? At(Slot[] slots,double seconds,double speed=1)
    {
        if(slots.Length is 0 or >5 || slots[0].Frame is not {} first)return null;
        int id=slots[0].Motion.Id;
        if(id==DreamLoot.MotionId && !DreamLoot.Current(slots,first))return null;
        var b=first.Bounds;
        int x=b.X,y=b.Y,r=x+b.Width,bottom=y+b.Height;
        for(int i=1;i<slots.Length;i++)
        {
            if(slots[i].Frame is not {} picture)return null;
            var a=picture.Bounds;
            x=Math.Min(x,a.X);y=Math.Min(y,a.Y);
            r=Math.Max(r,a.X+a.Width);bottom=Math.Max(bottom,a.Y+a.Height);
        }
        double t=Math.Max(0,seconds);
        int index=0,lift=0;
        if(id==6)
        {
            // A06 is a single airborne pose. Let A00 enter and leave the
            // jump on the same ground. The desktop jump clock is unchanged.
            double u=(t%1.1-.22)/MotionV4.JumpSeconds;
            if(u is >0 and <1)
                lift=Math.Clamp((int)Math.Round(-MotionV4.Arc(0,0,4,u)),1,4);
            else if(slots.Length>1 && slots[1].Motion.Id==0)index=1;
        }
        else if(id==DreamLoot.MotionId)
        {
            // One softly floating, full-colour item. No replacements mid-dream.
            lift=(int)Math.Round(2-2*Math.Cos(t*Math.PI/1.1));
        }
        else if(id is >=13 and <=23 && slots.Length is 3 or 4)
        {
            // Read the wind-up and follow-through at the sleeping clock's
            // low frame rate. A19 holds its highest pose on the third cel.
            double beat=t%1.1;
            index=slots.Length==3 ? beat<.32 ? 0 : beat<.54 ? 1:2 :
                id==19 ? beat<.20 ? 0 : beat<.40 ? 1 : beat<.64 ? 2:3 :
                beat<.26 ? 0 : beat<.46 ? 1 : beat<.66 ? 2:3;
        }
        else index=(int)(t*speed/.29)%slots.Length;
        return new(slots[index].Frame!,id,new(x,y,r-x,bottom-y),lift);
    }

    // Destination in sheet coordinates. Leave room for the entire arc even
    // on the ground. A round seat uses the diagonal, not just its diameter.
    internal Int32Rect Rect(BubbleSite site)
    {
        int sw=Bounds.Width,sh=Bounds.Height;
        int field=site.Side==0 ? (site.Wide ? 46:30) :
            site.Diameter-6*Math.Max(1,site.Diameter/30);
        int travel=Id==6 ? 2*Math.Max(1,(int)Math.Round(field*.12)) :
            Id==DreamLoot.MotionId && field>=18 ? (field>=36 ? 4:2) : 0;
        double scale=site.Side==0 ?
            Math.Min((site.Wide ? 54d:34d)/sw,(double)(field-travel)/sh) :
            (field-travel)/Math.Sqrt(sw*sw+sh*sh);
        // Round within the rectangular safe area. For the circle, round
        // inward instead so a corner can never cross the inner rim.
        int Size(int n)=>Math.Max(1,(int)(site.Side==0 ? Math.Round(scale*n):scale*n));
        int w=Size(sw),h=Size(sh);
        int dy=travel/2-(int)Math.Round(travel*Lift/4d);
        return new(site.X-w/2,site.Y-h/2+dy,w,h);
    }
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

    internal Frame? Picture(double t,double speed=1)
    {
        if(arc==null || sleeper==null || DreamShot.At(arc,t,speed) is not {} shot)return null;
        int index=0;
        while(index<cells.Length && cells[index] is {} cell)
        {
            if(cell.DreamStage==shot)return cell;
            index++;
        }
        if(index==cells.Length)
        {
            // A fully populated five-frame clip may acquire a new source
            // frame. Its crop can change every cell, so retire the old set.
            foreach(var stale in cells)stale?.ReleaseImage();
            Array.Clear(cells);
            index=0;
        }
        var painted=Compose(sleeper,shot.Picture,shot.Id,true,shot:shot);
        if(painted==sleeper)return null;
        return cells[index]=painted;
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

    internal static Frame Compose(Frame body,Frame miniature,int id,bool dream,BubbleSite? location=null,
        bool awake=false,DreamShot? shot=null,bool reflect=false,bool speech=false) =>
        Paint(body,miniature,id,dream,ThoughtFeeling.None,null,reflect,location??BubbleSite.Above(body,dream),null,
            night:dream || !awake && !speech,shot:dream ? shot ?? new DreamShot(miniature,id,miniature.Bounds,0):null,
            speech:speech);

    internal static Frame Emoji(Frame body,ThoughtFeeling feeling,byte[] pixels,bool right,
        BubbleSite? location=null,Frame? portrait=null,bool speech=false) =>
        Paint(body,null,-1,false,feeling,pixels,right,location??BubbleSite.Above(body,false),portrait,speech:speech);

    // Judge only the outline, not the bright fill of a dark-edged item.
    // The channels are premultiplied; compare against the summed opacity.
    private static int ItemSky(byte[] image,Int32Rect bounds)
    {
        long light=0,opacity=0;
        for(int y=bounds.Y;y<bounds.Y+bounds.Height;y++)
            for(int x=bounds.X;x<bounds.X+bounds.Width;x++)
            {
                int p=4*(300*y+x);
                if(image[p+3]<128)continue;
                if(x>0 && x<299 && y>0 && y<299 &&
                   image[p-4+3]>=128 && image[p+4+3]>=128 &&
                   image[p-1200+3]>=128 && image[p+1200+3]>=128)continue;
                light+=54*image[p+2]+183*image[p+1]+19*image[p];
                opacity+=image[p+3];
            }
        return light*255>=96*256*opacity ? 0x213357:0xc8e6f2;
    }

    private static Frame Paint(Frame body,Frame? miniature,int id,bool dream,
        ThoughtFeeling feeling,byte[]? glyph,bool right,BubbleSite site,Frame? portrait,bool night=false,
        DreamShot? shot=null,bool speech=false)
    {
        int cx=site.X,cy=site.Y,side=site.Side;
        var b=site.Bounds;
        if(b.X<0 || b.Y<0 || b.X+b.Width>300 || b.Y+b.Height>300 || side!=0 && site.Diameter<16 ||
           glyph!=null && glyph.Length!=DeviceEmoji.Bytes)return body;
        var pool=ArrayPool<byte>.Shared;
        var sheet=pool.Rent(360000);
        byte[]? sprite=null;
        try {
            body.Image.CopyPixels(sheet,1200,0);
            if(miniature!=null)
            {
                sprite=pool.Rent(360000);
                miniature.Image.CopyPixels(sprite,1200,0);
                if(miniature!=body)miniature.ReleaseImage();
            }
            void Dot(int x,int y,int color) {
                int p=4*((cy+y)*300+cx+x);
                sheet[p]=(byte)color;sheet[p+1]=(byte)(color>>8);sheet[p+2]=(byte)(color>>16);sheet[p+3]=255;
            }
            void Disc(int x,int y,int radius,int color) {
                for(int i=-radius;i<=radius;i++)for(int j=-radius;j<=radius;j++)
                    if(i*i+j*j<=radius*radius)Dot(x+i,y+j,color);
            }
            const int rim=0x213357, pearl=0xfff5dd;
            bool topic=id==Frame.TopicMotion && !dream;
            int sky=(topic || dream && id==DreamLoot.MotionId) && sprite!=null
                ? ItemSky(sprite,miniature!.Bounds) : 0x425594;
            // Automatic walks reserve the starry sky for a sleeping body.
            // Keep the original manual-mode illustration intact.
            int edge=night ? pearl : portrait==null ? 0xffffff:0xc8e6f2;
            // Use the same footprint and anchor as a thought. Speech has a
            // joined, tapered tail and a rounded panel, with no trailing dots.
            // The border stays readable on light and dark desktops alike.
            if(speech)
            {
                int d=side==0 ? 43:site.Diameter,half=d/2;
                if(side==0)
                {
                    for(int row=0;row<=14;row++)
                    {
                        int left=-8+Math.Min(1,(14-row)/5),last=-8+(14-row)*15/14;
                        for(int i=left;i<=last;i++)Dot(i,20+row,i==left || i==last ? rim:edge);
                    }
                }
                else
                {
                    // Keep the pointer on the side of the head, also when
                    // the host mirrors the entire 300-pixel sheet.
                    int n=Math.Max(5,(d+2)/3);
                    for(int row=0;row<n;row++)
                        for(int i=0;i<n-row;i++)
                            Dot(side>0 ? -half+i:d-1-half-i,d-1-half-row,
                                i==0 || row==0 ? rim:edge);
                }
                int w=side==0 ? 57:d, radius=side==0 ? 12:Math.Max(4,d*2/5);
                for(int row=0;row<d;row++)for(int col=0;col<w;col++)
                {
                    int x=Math.Max(0,2*radius-1-2*Math.Min(col,w-1-col));
                    int y=Math.Max(0,2*radius-1-2*Math.Min(row,d-1-row));
                    int distance=x*x+y*y,diameter=2*radius;
                    if(distance>diameter*diameter)continue;
                    int u=col-w/2,v=row-half;
                    bool join=side==0 ? row==d-1 && u is >-7 and <5 :
                        (side>0 ? col:w-1-col)>0 && row<d-1 &&
                        (side>0 ? col:w-1-col)+(d-1-row)<Math.Max(5,(d+2)/3);
                    bool outline=distance>(diameter-2)*(diameter-2) && !join;
                    bool inner=distance<=(diameter-6)*(diameter-6);
                    Dot(u,v,outline ? rim:topic && inner ? sky:edge);
                }
            }
            else if(side==0 && (dream || topic))
            {
                // Retain the cloud and its two trailing bubbles. Broaden the
                // middle so that even a solid square icon fits on the sky.
                bool large=site.Wide;
                int ax=large ? 18:12,ay=large ? 11:7,rad=large ? 18:13;
                int c=large ? 31:21,s=large ? 21:14;
                int tx=large ? -12:-8,ty=large ? 45:32,tr=large ? 3:2;
                int ix=large ? -5:-3,iy=large ? 38:25,ir=large ? 5:4;
                Disc(tx,ty,tr,rim);Disc(tx,ty,tr-1,edge);
                Disc(ix,iy,ir,rim);Disc(ix,iy,ir-2,edge);
                for(int layer=0;layer<3;layer++) {
                    int color=layer==0 ? rim : layer==1 ? edge : sky;
                    int border=layer==2 ? 3:layer;
                    int radius=rad-border;
                    for(int j=-ay-radius;j<=ay+radius;j++) {
                        int dy=Math.Max(0,Math.Abs(j)-ay);
                        int span=ax+(int)Math.Sqrt(radius*radius-dy*dy);
                        for(int i=-span;i<=span;i++)Dot(i,j,color);
                    }
                    Disc(0,0,c-border,color);
                    Disc(-s,2,s-border,color);
                    Disc(s,2,s-border,color);
                }
            }
            else if(side==0)
            {
                Disc(-8,32,2,rim);Disc(-8,32,1,edge);
                Disc(-3,25,4,rim);Disc(-3,25,2,edge);
                for(int layer=0;layer<(night ? 3 : 2);layer++) {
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
                int inner=Math.Min((int)Math.Round(.38*d),corner-1);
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
                        (night || topic) && distance<=field*field ? sky:edge);
                }
            }
            if(glyph!=null) {
                // Counter the host's sheet reflection only inside the glyph.
                // A rounded portrait has transparent corners and can fill
                // the inner disc. Keep more padding around rectangular OS tiles.
                int d=portrait==null ? site.Glyph:site.Portrait;
                Blit(sheet,cx,cy,d,d,glyph,DeviceEmoji.Side,new(0,0,DeviceEmoji.Side,DeviceEmoji.Side),right);
            }
            else if(sprite!=null && miniature!=null) {
                if(side==0 && night && !dream)
                    for(int j=-2;j<=2;j++) {
                        Dot(21,j,0xffdb88);Dot(21+j,0,0xffdb88);
                        Dot(-21,4+j,pearl);Dot(-21+j,4,pearl);
                    }
                if(shot is {} stage)
                {
                    var d=stage.Rect(site);
                    Blit(sheet,d.X+d.Width/2,d.Y+d.Height/2,d.Width,d.Height,sprite,300,stage.Bounds,right);
                }
                else
                {
                    var art=miniature.Bounds;
                    double scale=Math.Min((side==0 ? 32.0:site.Glyph)/art.Width,
                                          (side==0 ? 30.0:site.Glyph)/art.Height);
                    int w=Math.Max(1,(int)(scale*art.Width)),h=Math.Max(1,(int)(scale*art.Height));
                    Blit(sheet,cx,cy,w,h,sprite,300,art,topic && right);
                }
            }
            return new Frame(sheet,body,miniature,id,site,feeling,dream,right,portrait,shot,speech);
        } finally {
            if(sprite!=null)pool.Return(sprite,true);
            pool.Return(sheet,true);
        }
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
