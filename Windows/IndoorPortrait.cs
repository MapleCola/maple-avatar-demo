using System;
using System.Buffers;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

// Both clients receive a 300 x 300 premultiplied canvas with a fixed foot
// pin at (150,200). The outer alpha rectangle also contains equipment and
// particles. It is deliberately not a measure of the character's size.
internal static class IndoorPortrait
{
    private const int Stride=1200, Bytes=300*Stride, Side=40;
    private sealed class Portrait
    {
        internal Frame? Chair;
        internal bool Measured;
        internal byte[]? Face;
    }
    // Artwork is owned by an individual library. Drop derived images along
    // with their source on logout, character replacement or library eviction.
    private static readonly ConditionalWeakTable<Frame,Portrait> images=new();
    private static Portrait Entry(Frame frame)=>images.GetValue(frame,static _=>new());
    private static byte[] Read(Frame frame)
    {
        var raw=ArrayPool<byte>.Shared.Rent(Bytes);
        bool release=frame.Resident==null;
        try { frame.Image.CopyPixels(raw,Stride,0);return raw; }
        catch { ArrayPool<byte>.Shared.Return(raw,true);throw; }
        finally { if(release)frame.ReleaseImage(); }
    }
    private const int ProneRadius=36, SeatRadius=33;
    internal const double ProneScale=1.20, SeatScale=1.30;
    internal static double ChairScale(Frame frame,double unit)
    {
        double scale=unit*(frame.IsSample ? 1.04 : frame.Art==4 ? ProneScale : SeatScale);
        if(frame.Art is not (4 or 7))return scale;
        var b=frame.Bounds;
        double shift=frame.Art==7 ? MotionV4.Seat:0;
        double radius=Math.Max(150-b.X,b.X+b.Width-150);
        double above=Math.Max(0,200-b.Y);
        double below=Math.Max(0,b.Y+b.Height-200);
        // Keep the original chair footprint and the adjacent bubble space.
        // A longer hat reduces the scale of the whole pose, never its pixels.
        double limit=HomeRoom.Radius*unit-1;
        if(!frame.IsSample)limit=Math.Min(limit,scale*(frame.Art==4 ? ProneRadius:SeatRadius));
        return Math.Min(scale,Math.Min(limit/Math.Max(1,radius),
            Math.Min((HomeRoom.Above*unit-1)/Math.Max(1,above-shift),
                     (HomeRoom.Below*unit-1)/Math.Max(1,below+shift))));
    }

    internal static Frame Fit(Frame source)
    {
        var frame=source.Body;
        if(frame.IsSample || frame.Art is not (4 or 7) || !frame.Walkable)return frame;
        var entry=Entry(frame);
        lock(entry)
        {
            if(entry.Chair!=null)return entry.Chair;
            bool prone=frame.Art==4;
            int x=150-(prone ? ProneRadius:SeatRadius), y=prone ? 136:129;
            int right=300-x, bottom=prone ? 213:201;
            var b=frame.Bounds;
            if(b.X>=x && b.X+b.Width<=right && b.Y>=y && b.Y+b.Height<=bottom)
                return entry.Chair=frame;
            var pixels=Read(frame);
            try
            {
                // These are starting bounds, not a crop. Hats, tails and
                // ribbons may cross any of the four edges in either pose.
                // Only a clear strip can separate art from distant effects.
                Span<byte> rows=stackalloc byte[300],columns=stackalloc byte[300];
                rows.Clear();
                columns.Clear();
                for(int row=b.Y;row<b.Y+b.Height;row++)
                for(int col=b.X;col<b.X+b.Width;col++)
                    if(pixels[row*Stride+col*4+3]!=0)rows[row]=columns[col]=1;
                while(y>0 && rows[y-1]!=0)y--;
                while(bottom<300 && rows[bottom]!=0)bottom++;
                while(x>0 && columns[x-1]!=0)x--;
                while(right<300 && columns[right]!=0)right++;
                int start=x;
                if(prone)
                {
                    // Preserve the established centring of the prone pose.
                    // No resampling: translate the entire visible silhouette.
                    while(x<right && columns[x]==0)x++;
                    while(right>x && columns[right-1]==0)right--;
                    start=150-(right-x)/2;
                }
                if(start==x && b.X>=x && b.X+b.Width<=right && b.Y>=y && b.Y+b.Height<=bottom)
                    return entry.Chair=frame;
                int end=start+right-x;
                Array.Clear(pixels,0,y*Stride);
                Array.Clear(pixels,bottom*Stride,Bytes-bottom*Stride);
                int count=0;
                for(int row=y;row<bottom;row++)
                {
                    int at=row*Stride;
                    if(start!=x)Buffer.BlockCopy(pixels,at+4*x,pixels,at+4*start,4*(right-x));
                    Array.Clear(pixels,at,4*start);
                    Array.Clear(pixels,at+4*end,Stride-4*end);
                    for(int i=at+4*start+3;i<at+4*end;i+=4)if(pixels[i]>64)count++;
                }
                if(count<=100)return entry.Chair=frame;
                var bitmap=BitmapSource.Create(300,300,96,96,PixelFormats.Pbgra32,null,pixels,Stride);
                bitmap.Freeze();
                var chair=new Frame(bitmap,true){Art=frame.Art,Expression=frame.Expression};
                entry.Chair=chair;
                images.Add(chair,entry);
                return chair;
            }
            finally { ArrayPool<byte>.Shared.Return(pixels,true); }
        }
    }

    // Warm one tile as soon as an expression is accepted. Compare it with
    // the same neutral pose when available. A color or skin-tone classifier
    // would fail for masks, unusual hair colors and fantasy skin tones.
    internal static void Prepare(Frame frame,Frame? neutral=null)
    {
        frame=frame.Body;
        if(frame.Art is not (0 or 6 or 7) || !frame.Walkable || frame.Expression==0)return;
        var entry=Entry(frame);
        lock(entry)
        {
            if(entry.Measured)return;
            var raw=Read(frame);
            try
            {
                // A06 artwork is already anchored at the feet. The host applies
                // the upward jump offset after decoding, outside this sheet.
                int cx=145,cy=frame.Art switch {7=>165,6=>162,_=>156};
                int w=40,h=38;
                if(frame.IsSample)
                {
                    // Only the helmet and visor of the built-in offline robot.
                    cx=150;cy=frame.Art switch {7=>152,6=>124,_=>144};
                    w=60;h=40;
                }
                else
                {
                    if(neutral is {Walkable:true,Expression:0} && neutral.Art==frame.Art)
                    {
                        var plain=Read(neutral);
                        try { Locate(raw,plain,ref cx,ref cy); }
                        finally { ArrayPool<byte>.Shared.Return(plain,true); }
                    }
                    cy-=5;
                }
                entry.Face=Cut(raw,cx,cy,w,h);
                entry.Measured=true;
            }
            finally { ArrayPool<byte>.Shared.Return(raw,true); }
        }
    }
    private static void Locate(byte[] a,byte[] b,ref int cx,ref int cy)
    {
        int n=0,sx=0,sy=0,lo=300,hi=0;
        for(int y=cy-12;y<=cy+12;y++)
            for(int x=cx-19;x<=cx+19;x++)
            {
                int i=y*Stride+x*4;
                if(a[i+3]<128 || b[i+3]<128 ||
                    Math.Abs(a[i]-b[i])+Math.Abs(a[i+1]-b[i+1])+Math.Abs(a[i+2]-b[i+2])<56)continue;
                lo=Math.Min(lo,x);hi=Math.Max(hi,x);
                sx+=x;sy+=y;n++;
            }
        // A wink changes one eye. Do not let it pull the whole crop aside.
        if(n is <8 or >610)return;
        if(hi-lo>=12)cx=Math.Clamp((sx+n/2)/n,cx-5,cx+5);
        cy=Math.Clamp((sy+n/2)/n,cy-7,cy+7);
    }
    private static byte[]? Cut(byte[] raw,int cx,int cy,int w,int h)
    {
        byte[] tile=new byte[Side*Side*4];
        int top=(Side-(int)Math.Round((double)h*Side/w))/2, height=Side-2*top;
        int solid=0,center=0;
        for(int y=top;y<Side-top;y++)
        {
            double dy=(2*(y-top)+1.0)/height-1;
            int sy=cy-h/2+(2*(y-top)+1)*h/(2*height);
            for(int x=0;x<Side;x++)
            {
                double dx=(2*x+1.0)/Side-1;
                // A rounded forehead, full cheeks and a tapered chin.
                if(dx*dx+dy*dy>1.0)continue;
                int sx=cx-w/2+(2*x+1)*w/(2*Side);
                int i=sy*Stride+4*sx;
                if(raw[i+3]>64)
                {
                    solid++;
                    if(x>=12 && x<28 && y>=14 && y<28)center++;
                }
                raw.AsSpan(i,4).CopyTo(tile.AsSpan((y*Side+x)*4,4));
            }
        }
        return solid>=300 && center>=90 ? tile:null;
    }
    internal static byte[]? Tile(Frame frame)
    {
        frame=frame.Body;
        Prepare(frame);
        return images.TryGetValue(frame,out var entry) ? entry.Face:null;
    }
}
