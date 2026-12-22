namespace System.Windows {
 internal record struct Point(double X,double Y) {
  public static Vector operator-(Point a,Point b)=>new(a.X-b.X,a.Y-b.Y);
  public static Point operator-(Point a,Vector v)=>new(a.X-v.X,a.Y-v.Y);
 }
 internal record struct Vector(double X,double Y) {
  public static Vector operator*(Vector a,double b)=>new(a.X*b,a.Y*b);
  public static Vector operator/(Vector a,double b)=>new(a.X/b,a.Y/b);
 }
 internal record struct Int32Rect(int X,int Y,int Width,int Height);
 internal record struct Rect(double X,double Y,double Width,double Height) {
  public static Rect Empty => new(double.PositiveInfinity,double.PositiveInfinity,double.NegativeInfinity,double.NegativeInfinity);
  public bool IsEmpty => Width<0;
  public double Left=>X; public double Top=>Y; public double Right=>IsEmpty?double.NegativeInfinity:X+Width; public double Bottom=>IsEmpty?double.NegativeInfinity:Y+Height;
  public bool Contains(Point p)=>!IsEmpty&&p.X>=X&&p.X<=Right&&p.Y>=Y&&p.Y<=Bottom;
  public bool Contains(Rect b)=>!IsEmpty&&!b.IsEmpty&&b.X>=X&&b.Right<=Right&&b.Y>=Y&&b.Bottom<=Bottom;
  public bool IntersectsWith(Rect b)=>!IsEmpty&&!b.IsEmpty&&b.X<=Right&&b.Right>=X&&b.Top<=Bottom&&b.Bottom>=Y;
  public static Rect Intersect(Rect a,Rect b) {
   if(!a.IntersectsWith(b)) return Empty;
   double l=Math.Max(a.X,b.X),t=Math.Max(a.Y,b.Y);
   return new(l,t,Math.Min(a.Right,b.Right)-l,Math.Min(a.Bottom,b.Bottom)-t);
  }
  public static Rect Union(Rect a,Rect b){a.Union(b);return a;}
  public void Union(Rect other){if(other.IsEmpty)return;if(IsEmpty){this=other;return;}double x=Math.Min(X,other.X),y=Math.Min(Y,other.Y);this=new(x,y,Math.Max(Right,other.Right)-x,Math.Max(Bottom,other.Bottom)-y);}
 }
}
namespace System.Windows.Media {
 internal static class PixelFormats {public const int Pbgra32=1,Bgra32=1;}
}
namespace System.Windows.Media.Imaging {
 internal class BitmapSource(byte[] pixels) {
    public int PixelWidth=>300;
    public int PixelHeight=>300;
    public int Format=>1;
    private readonly byte[] bytes=pixels;
    private bool compressed;
    internal static BitmapSource Packed(byte[] packed)=>new(packed){compressed=true};
    internal void Write(Span<byte> target){
      var s=target[..360000];
      if(!compressed){ bytes.CopyTo(s);return; }
      if(!System.IO.Compression.BrotliDecoder.TryDecompress(bytes,s,out int n)||n!=s.Length)
         throw new InvalidDataException("손상된 동작 그림");
    }
    public static BitmapSource Create(int w,int h,double dpiX,double dpiY,int fmt,object? palette, Array input,int stride){
      if(w!=300||h!=300||stride!=1200) throw new Exception();
      byte[] b=new byte[stride*h]; Buffer.BlockCopy(input,0,b,0,b.Length);
      return new BitmapSource(b);
    }
    public void CopyPixels(byte[] output,int stride,int at)=>Write(output.AsSpan(at));
    public void CopyPixels(Int32Rect r,int[] p,int stride,int at){
      int k=(r.Y*300+r.X)*4;
      if(!compressed){p[at]=BitConverter.ToInt32(bytes,k);return;}
      var pool=System.Buffers.ArrayPool<byte>.Shared;
      var temp=pool.Rent(360000);
      try {Write(temp);p[at]=BitConverter.ToInt32(temp,k);}
      finally {pool.Return(temp,true);}
    }
    public void Freeze(){}
 }
 internal class FormatConvertedBitmap:BitmapSource {public FormatConvertedBitmap(BitmapSource orig,int format,object? p,double k):base(Array.Empty<byte>()){throw new NotSupportedException();}}
}
namespace System.Windows.Threading {
 internal enum DispatcherPriority { Background }
 // Mac.Pump services these deadlines on the AppKit thread.
 internal sealed class DispatcherTimer {
    public DispatcherTimer(DispatcherPriority priority){}
    private static readonly HashSet<DispatcherTimer> active=new();
    private long due;
    public bool IsEnabled=>active.Contains(this);
    public TimeSpan Interval{get;set;}
    public event EventHandler? Tick;
    public void Stop()=>active.Remove(this);
    public void Start(){due=Environment.TickCount64+(long)Interval.TotalMilliseconds;active.Add(this);}
    public static void Run(){
        if(active.Count==0)return;
        long now=Environment.TickCount64;
        foreach(var t in active)if(now>=t.due){t.Stop();t.Tick?.Invoke(t,EventArgs.Empty);break;}
    }
 }
}
