using System;
using System.Windows;

namespace Avatar;

internal sealed partial class Walker
{
    internal HomeRoom.Silhouette RoomOutfit=>frames.Rest.IndoorBounds();
}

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

    internal readonly record struct Silhouette(int Radius,int Above,int ProneBelow,int? SeatBelow)
    {
        internal Silhouette Include(Frame frame)
        {
            var b=frame.Bounds;
            int below=b.Y+b.Height-200;
            return new(Math.Max(Radius,Math.Max(150-b.X,b.X+b.Width-150)),
                Math.Max(Above,200-b.Y),frame.Art==4 ? Math.Max(ProneBelow,below):ProneBelow,
                frame.Art==7 ? Math.Max(SeatBelow??0,below):SeatBelow);
        }
    }

    // Project the requested position first. An outfit can extend outside the
    // little shelter, but it must not push a seated sprite off this display.
    // Move the panel and its seats as a unit, without editing HomeOffset.
    internal static Rect Panel(ActivityPlan? plan,DesktopArea floor,int side,Point? proposal=null)
    {
        var room=Frame(floor,side,plan?.HomePercent??100,proposal??plan?.HomeOffset);
        if(room.IsEmpty || plan?.HomeGroup is not {} group)return room;
        double radius=0,above=0,below=0;
        for(int i=0;i<MeetingSpace.MaxPets;i++)
        {
            if(group.At(i) is not {} actor || actor.Options.Lifestyle==Intensity.Off)continue;
            var b=actor.RoomOutfit;
            if(b.Radius==0)continue;
            double scale=WalkTrack.Place(floor.Floor,actor.LedgeBody,i,out _,group.Registered==1,actor.SizePercent).Scale;
            radius=Math.Max(radius,Math.Ceiling(b.Radius*scale));
            above=Math.Max(above,Math.Ceiling(b.Above*scale)+4);
            below=Math.Max(below,Math.Ceiling(b.ProneBelow*scale));
            if(b.SeatBelow is {} overhang)
                below=Math.Max(below,Math.Ceiling(overhang*scale)+MotionV4.Pixel(MotionV4.Seat*scale));
        }
        if(radius==0)return room;
        var work=floor.Work;
        // Seats can be reassigned. Reserve both directions at every seat
        // before a drop, so the accepted target cannot move on arrival.
        double left=work.Left-room.Left,right=work.Right-room.Right;
        double top=work.Top-room.Top,bottom=work.Bottom-room.Bottom;
        for(int i=0;i<Seats;i++)
        {
            var seat=Seat(room,i);
            double x=MotionV4.Pixel(seat.X),y=MotionV4.Pixel(seat.Y);
            left=Math.Max(left,Math.Ceiling(work.Left+radius-x));
            right=Math.Min(right,Math.Floor(work.Right-radius-x));
            top=Math.Max(top,Math.Ceiling(work.Top+above-y));
            bottom=Math.Min(bottom,Math.Floor(work.Bottom-below-y));
        }
        // If even the combined silhouettes exceed a very small desktop,
        // share the shortage, keeping the panel completely on its display.
        static double Shift(double lo,double hi,double start,double end) =>
            lo<=hi ? Math.Clamp(0,lo,hi):Math.Clamp(Math.Round((lo+hi)/2),start,Math.Max(start,end));
        return new(room.Left+Shift(left,right,work.Left-room.Left,work.Right-room.Right),
                   room.Top+Shift(top,bottom,work.Top-room.Top,work.Bottom-room.Bottom),room.Width,room.Height);
    }

    internal static Rect Bounds(ActivityPlan plan,DesktopArea floor) =>
        !plan.HomeVisible || plan.HomeScreen is {} home && (home.IsEmpty || home!=floor.Work)
            ? Rect.Empty:Panel(plan,floor,plan.HomeSide);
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

    // Follow the painted ladder centre from the upper deck to the one below.
    // Each rail has its own slope and the two ladders use opposite sides.
    internal static int LadderColumn(int upper)=>Cottage.Rails[2*(upper-1)];
    internal static int LadderRow(int upper)=>Cottage.Seats[4*upper+1];
    internal static Point LadderEnd(Rect house,int upper,bool bottom)
    {
        if(upper<1 || upper>=Levels)throw new ArgumentOutOfRangeException(nameof(upper));
        int x=bottom ? Cottage.Rails[2*(upper-1)+1]:LadderColumn(upper);
        int y=LadderRow(bottom ? upper-1:upper);
        return new(house.Left+x*house.Width/Cottage.Width,house.Top+y*house.Height/Cottage.Height);
    }

    internal static double Door(Rect house,double x)
    {
        double inset=14*Unit(house);
        return Math.Clamp(x,house.Left+inset,house.Right-inset);
    }

    // The cutaway and its occupants use the same source-pixel anchors.
    internal static Point Anchor(int seat)
    {
        if((uint)seat>=Seats)throw new ArgumentOutOfRangeException(nameof(seat));
        return new(2*Cottage.Seats[2*seat],2*Cottage.Seats[2*seat+1]);
    }
    internal static Point Seat(Rect room,int seat)
    {
        var p=Anchor(seat);
        return new(room.Left+p.X*room.Width/Width,room.Top+p.Y*room.Height/Height);
    }
}
