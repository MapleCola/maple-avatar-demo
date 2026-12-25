using System;
using System.Windows;

namespace Avatar;

// Coordinates in the room artwork are logical units. One source pixel is
// two units. The floor contacts are shared by the art and both walk engines.
internal static class HomeRoom
{
    internal const int Width=336,Height=360,Levels=3,Seats=Levels*2;
    internal const double Radius=46,Above=80,Below=18;
    internal static bool ValidPercent(int percent)=>percent is >=65 and <=180 && percent%5==0;
    internal static int SkyPhase(int hour)=>hour switch
    {
        >=6 and <9=>1, >=9 and <17=>2, >=17 and <20=>3, _=>0
    };
    internal static Rect Frame(DesktopArea floor,int side,int percent=100,Point? offset=null)
    {
        var work=floor.Work;
        double dpi=floor.Dpi*floor.DisplayScale;
        if(!double.IsFinite(dpi) || dpi<=0 || work.IsEmpty || !double.IsFinite(work.Right) ||
           !double.IsFinite(work.Bottom) || side is not (-1 or 1) ||
           !ValidPercent(percent))return Rect.Empty;
        double zoom=dpi*percent/100;
        if(percent>100)
        {
            // A larger setting must not make an otherwise usable room disappear.
            double limit=Math.Min(Math.Floor(work.Width)/Width,Math.Floor(work.Height)/Height);
            zoom=Math.Max(dpi,Math.Min(zoom,limit));
        }
        double w=Math.Round(Width*zoom),h=Math.Round(Height*zoom);
        if(w<1 || h<1 || work.Width<w || work.Height<h)return Rect.Empty;
        if(offset is {} p)
        {
            if(!(p.X>=0 && p.X<=1) || !(p.Y>=0 && p.Y<=1))return Rect.Empty;
            double Spare(double available,double ratio)=>Math.Min(available,Math.Round(available*ratio));
            return new(work.Left+Spare(work.Width-w,p.X),work.Top+Spare(work.Height-h,p.Y),w,h);
        }
        double inset=Math.Min(Math.Round(10*dpi,MidpointRounding.AwayFromZero),work.Width-w);
        return new(side<0 ? work.Left+inset : work.Right-w-inset,work.Bottom-h,w,h);
    }

    internal static Rect Bounds(ActivityPlan plan,DesktopArea floor) =>
        !plan.HomeVisible || plan.HomeScreen is {} home && (home.IsEmpty || home!=floor.Work)
            ? Rect.Empty:Frame(floor,plan.HomeSide,plan.HomePercent,plan.HomeOffset);
    internal static double Unit(Rect room)=>room.Width/Width;

    // Pointer coordinates address a screen pixel. Test that pixel's centre
    // against the same nearest-neighbour cutaway the native panels display.
    internal static bool Hit(Rect house,Point point,int phase=0)
    {
        if(!(point.X>=house.Left && point.X<house.Right &&
             point.Y>=house.Top && point.Y<house.Bottom))return false;
        int x=(int)((Math.Floor(point.X-house.Left)+.5)*Cottage.Width/house.Width);
        int y=(int)((Math.Floor(point.Y-house.Top)+.5)*Cottage.Height/house.Height);
        return (uint)x<Cottage.Width && (uint)y<Cottage.Height &&
            Cottage.PixelsFor(phase)[(y*Cottage.Width+x)*4+3]!=0;
    }

    internal static Rect Zone(Rect room,int seat)
    {
        var p=Seat(room,seat);
        double unit=Unit(room);
        return new(p.X-Radius*unit,p.Y-Above*unit,Radius*2*unit,(Above+Below)*unit);
    }

    internal static double Door(Rect house,double x)
    {
        double inset=14*Unit(house);
        return Math.Clamp(x,house.Left+inset,house.Right-inset);
    }

    // Count rows from the floor. Stagger every pair by six source pixels
    // to leave a stairway and a clear silhouette for the back row.
    internal static Point Anchor(int seat)
    {
        if((uint)seat>=Seats)throw new ArgumentOutOfRangeException(nameof(seat));
        int row=seat/2;
        return new(104+12*row+104*(seat%2),326-104*row);
    }
    internal static Point Seat(Rect room,int seat)
    {
        var p=Anchor(seat);
        return new(room.Left+p.X*room.Width/Width,room.Top+p.Y*room.Height/Height);
    }
}
