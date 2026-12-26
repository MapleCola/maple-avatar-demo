using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal readonly record struct ActivityBubble(string Symbol, string Label, string Hint, DayMode? Mode)
{
    internal const string Tasks = "📋", Release = "🔄", Back = "↩️";
    // The Maple choice only opens the two real activities.
    internal bool Selected(DayMode mode) => Mode == mode || Mode == null && mode is DayMode.Boss or DayMode.Hunt;
    internal DayMode? Action(DayMode mode) => Mode == mode ? DayMode.Free : Mode;

    internal static readonly ActivityBubble[] Main =
    [
        new("🎮", "게임할 거야", "고른 창 밖에서 산책하거나 게임을 구경해요", DayMode.Game),
        new("📺", "유튜브 볼 거야", "영상 창을 구경하다 다 가려지면 쉬거나 놀아요", DayMode.Video),
        new("💼", "일할 거야", "작업 창 밖에 자리를 잡고 틈틈이 움직여요", DayMode.Work),
        new("🍁", "메이플 할 거야", "보스와 재획 중 골라 주세요", null),
        new("😴", "나 쉴 거야", "집 안이나 바깥에서 각자 쉬어요", DayMode.Rest)
    ];
    internal static readonly ActivityBubble[] Maple =
    [
        new("🐉", "보스", "게임 창에서 조금 떨어져 조용히 구경해요", DayMode.Boss),
        new("💰", "재획", "게임 창 밖에서 자유롭게 뛰놀아요", DayMode.Hunt)
    ];
    internal static string Description(DayMode mode)
    {
        foreach (var item in Main) if (item.Mode == mode) return item.Hint;
        foreach (var item in Maple) if (item.Mode == mode) return item.Hint;
        return "자유롭게 산책해요";
    }
}

// Frame is in physical desktop pixels. The remaining rectangles are local to
// the Viewbox. Empty space between the bubbles stays transparent.
internal sealed record ActivityBubbles(Rect Frame, Size Canvas, Rect LeftTools, Rect RightTools,
    Rect[] Choices, Point Pet, Rect Notice)
{
    // Each slot includes eight transparent DIPs per side so the pointed
    // tail can rotate freely. Only the round body needs spacing from its peers.
    internal const double Radius = 26, Tail = 8;
    private const double Side = 2*(Radius+2+Tail), Pitch = 64, Gap = 4, Tool = 28, Pair = 2*Tool+Gap;
    internal static Rect Body(Rect slot) =>
        new(slot.X+Tail,slot.Y+Tail,slot.Width-2*Tail,slot.Height-2*Tail);

    internal static Point TailDirection(Rect slot, Point pet)
    {
        double x = pet.X-slot.X-slot.Width/2, y = pet.Y-slot.Y-slot.Height/2;
        double distance = Math.Sqrt(x*x+y*y);
        return distance > 0 ? new(x/distance,y/distance) : new(0,1);
    }

    // A narrow strip may put the pet between two facing buttons. Leave a
    // one-DIP gap even between the two widest outlines in that case.
    internal static double TailReach(Rect slot,Point dir,IReadOnlyList<Rect> choices)
    {
        double reach=Radius+Tail;
        foreach (var other in choices)
        {
            double x=other.X-slot.X, y=other.Y-slot.Y;
            double toward=x*dir.X+y*dir.Y;
            if (toward<=0) continue;
            double squared=x*x+y*y;
            reach=Math.Min(reach,(squared/2-2.5*Math.Sqrt(squared))/toward);
        }
        return reach;
    }

    internal IEnumerable<Rect> Parts
    {
        get
        {
            yield return LeftTools;
            yield return RightTools;
            if (!Notice.IsEmpty) yield return Notice;
            foreach (var item in Choices) yield return Body(item);
        }
    }
    // Subtract in both directions. A wide cut leaves full-height side strips
    // as well as the full-width areas above/below it. Keep physical pixel edges.
    internal static IEnumerable<Rect> ClearAreas(Rect work,IReadOnlyList<Rect> cuts)
    {
        static Rect Turn(Rect r) => new(r.Y,r.X,r.Height,r.Width);
        var wide = new List<Rect>{work};
        var tall = new List<Rect>{Turn(work)};
        foreach (var cut in cuts)
        {
            if (!GameMask.Overlaps(cut,work)) continue;
            double x = Math.Floor(cut.Left), y = Math.Floor(cut.Top);
            var actual = new Rect(x, y, Math.Ceiling(cut.Right)-x, Math.Ceiling(cut.Bottom)-y);
            GameMask.Subtract(wide,0,actual);
            GameMask.Subtract(tall,0,Turn(actual));
        }
        foreach (var r in wide) yield return r;
        foreach (var r in tall) yield return Turn(r);
    }

    internal static ActivityBubbles? ClearLayout(DesktopArea area, Rect sprite, bool maple,
        IReadOnlyList<Rect> neighbors, IReadOnlyList<Rect> cuts, bool issue=false,bool keepShape=false)
    {
        var first = Arrange(area,sprite,maple,neighbors,issue);
        bool clear = true;
        foreach (var cover in cuts) if (GameMask.Overlaps(first.Frame,cover)) {clear=false;break;}
        if (clear) return first;
        if (keepShape) return first.ShiftClear(area.Work,cuts);

        double best=double.PositiveInfinity;
        ActivityBubbles? result=null;
        foreach (var room in ClearAreas(area.Work,cuts))
        {
            if (room.Width < 64*area.Dpi || room.Height < 50*area.Dpi) continue;
            var fit=Find(room,area.Dpi,sprite,maple,neighbors,issue,false,out var cost);
            if (fit == null || cost>=best) continue;
            best=cost;
            result=fit;
        }
        return result;
    }

    // Move the existing arc intact. The nearest free origin is on the
    // original axes or an edge of a forbidden rectangle, also across two
    // intersecting cuts. A gap too small for the entire menu stays empty.
    private ActivityBubbles? ShiftClear(Rect work,IReadOnlyList<Rect> cuts)
    {
        var xs=new List<double>{Frame.Left};
        var ys=new List<double>{Frame.Top};
        foreach(var cut in cuts)
        {
            if(!GameMask.Overlaps(work,cut))continue;
            xs.Add(Math.Floor(cut.Left)-Frame.Width);
            xs.Add(Math.Ceiling(cut.Right));
            ys.Add(Math.Floor(cut.Top)-Frame.Height);
            ys.Add(Math.Ceiling(cut.Bottom));
        }
        double best=double.PositiveInfinity;
        Rect chosen=Rect.Empty;
        foreach(double x in xs)
        foreach(double y in ys)
        {
            var candidate=new Rect(x,y,Frame.Width,Frame.Height);
            double dx=x-Frame.Left,dy=y-Frame.Top;
            double cost=dx*dx+dy*dy;
            if(cost>=best || !work.Contains(candidate))continue;
            int i=0;
            while(i<cuts.Count && !GameMask.Overlaps(candidate,cuts[i]))i++;
            if(i<cuts.Count)continue;
            chosen=candidate;
            best=cost;
        }
        if(chosen.IsEmpty)return null;
        var pet=new Point(Pet.X+(Frame.Left-chosen.Left)*Canvas.Width/Frame.Width,
            Pet.Y+(Frame.Top-chosen.Top)*Canvas.Height/Frame.Height);
        return this with {Frame=chosen,Pet=pet};
    }

    internal static ActivityBubbles Arrange(DesktopArea area, Rect sprite, bool maple,
        IReadOnlyList<Rect> neighbors, bool issue=false) =>
        Find(area.Work,area.Dpi,sprite,maple,neighbors,issue,true,out _)!;

    // Keep the five centers on an arc through feet, ears and crown. All
    // offsets below use DIPs. Only the final window placement uses pixels.
    private static ActivityBubbles? Find(Rect room,double dpi,Rect sprite,bool maple,
        IReadOnlyList<Rect> neighbors,bool issue,bool tinyScreen,out double cost)
    {
        double cx=sprite.X+sprite.Width/2, cy=sprite.Y+sprite.Height/2;
        double floor=Math.Min(room.Bottom,sprite.Bottom+Side*dpi/2);
        double best=double.PositiveInfinity;
        ActivityBubbles? choice=null;
        // Main has Tasks + Together on the left, Maple still only needs Back.
        double leftSpan=maple ? Tool : Pair;
        double tools=leftSpan+Gap+Pair;
        static Rect Button(double x,double y) => new(x,y,Side,Side);
        Rect Left(double x,double y) => new(x,y,leftSpan,Tool);
        static Rect Right(double x,double y) => new(x,y,Pair,Tool);
        double Extra(double width) => !issue ? 0 : width < 152 ? 108 : width < 235 ? 64 : 48;

        void Try(double x,double y,double scale,double width,double height,
            Rect left,Rect right,Rect[] buttons,double rank)
        {
            double extra=Extra(width);
            double available=Math.Min(room.Width/width,room.Height/(height+extra));
            if (scale>available+1e-7 || !tinyScreen && scale<.70*dpi) return;
            var size=new Size(Math.Min(room.Width,Math.Ceiling(width*scale)),
                Math.Min(room.Height,Math.Ceiling((height+extra)*scale)));
            double wantedX=x, wantedY=y-extra*scale;
            x=Math.Clamp(Math.Round(wantedX),room.Left,room.Right-size.Width);
            y=Math.Clamp(Math.Round(wantedY),room.Top,room.Bottom-size.Height);
            double sx=size.Width/width, sy=size.Height/(height+extra);
            var notice=Rect.Empty;
            if (issue)
            {
                double box=Math.Min(width,338);
                notice=new Rect((width-box)/2,0,box,extra-4);
                left.Y+=extra;
                right.Y+=extra;
                for(int i=0;i<buttons.Length;i++)buttons[i].Y+=extra;
            }
            var layout=new ActivityBubbles(new Rect(new Point(x,y),size),new Size(width,height+extra),
                left,right,buttons,new Point((cx-x)/sx,(cy-y)/sy),notice);
            double score=rank*dpi + (Math.Abs(x-wantedX)+Math.Abs(y-wantedY))*.5 +
                Math.Max(0,dpi-scale)*240;
            if (scale<.70*dpi) score+=50000*dpi;
            foreach(var part in layout.Parts)
            {
                var actual=new Rect(x+part.X*sx,y+part.Y*sy,part.Width*sx,part.Height*sy);
                if (GameMask.Overlaps(actual,sprite)) score+=5000*dpi;
                foreach (var peer in neighbors) if (GameMask.Overlaps(actual,peer)) score+=300*dpi;
            }
            if (score>=best) return;
            best=score;
            choice=layout;
        }

        foreach (double factor in new[]{1,.90,.80,.72})
        {
            double s=dpi*factor, bodyWidth=sprite.Width/s, bodyHeight=sprite.Height/s;
            double footReach=bodyWidth/2+Side/2;
            if (maple)
            {
                double span=2*footReach+Side, top=Tool+Gap;
                Try(cx-span*s/2,cy-(top+Side/2)*s,s,span,top+Side,
                    Left(Side-Tool,0),Right(span-Side,0),[Button(0,top),Button(span-Side,top)],0);
                Try(cx-(Side+Gap/2)*s,sprite.Top-(top+Side)*s,s,2*Side+Gap,top+Side,
                    Left(Side-Tool,0),Right(Side+Gap,0),[Button(0,top),Button(Side+Gap,top)],65);
                continue;
            }

            // The outer arms can rise past the ears of a tiny indoor pet.
            // Keep a finger's width between centers even at the smallest size.
            double earReach=Math.Max(footReach+10,Pitch);
            double mid=earReach+Side/2;
            double feet=(floor-sprite.Top)/s;
            double ears=Math.Min(feet-Pitch,Side/2+Math.Min(20,bodyHeight*.2));
            double crown=Math.Min(0,ears-28);
            double tab=Math.Min(crown+(Side-Tool)/2,ears-Tool);
            double trim=Math.Min(tab,crown);
            crown-=trim; feet-=trim; ears-=trim; tab-=trim;
            Try(cx-mid*s,floor-(feet+Side)*s,s,mid*2,feet+Side,
                Left(mid-Side/2-leftSpan,tab),Right(mid+Side/2,tab),
                [Button(mid-Side/2,crown),Button(0,ears),Button(2*earReach,ears),
                 Button(mid-footReach-Side/2,feet),Button(mid+footReach-Side/2,feet)],0);

            // At an outer edge, bend the arc around the open side. The lower
            // choice stays beside the pet and the opposite arm curves overhead.
            double end=Math.Max(166,102+bodyHeight), wide=Math.Max(tools+Side+Gap,Side+Gap+bodyWidth);
            foreach (bool mirror in new[]{false,true})
            {
                double X(double pos) => mirror ? wide-Side-pos : pos;
                var a=Button(X(0),36);
                var b=Button(X(wide-Side),Pitch);
                var c=Button(X(0),36+Pitch);
                var d=Button(X(bodyWidth+Gap),end);
                var one=Button(X(tools+Gap),0);
                double t=mirror ? wide-tools : 0;
                Try(mirror?sprite.Right-wide*s:sprite.Left,floor-(end+Side)*s,s,wide,end+Side,
                    Left(t,0),Right(t+leftSpan+Gap,0),mirror ? [one,b,a,d,c] : [one,a,b,c,d],94);
            }
        }

        // On very short, high-DPI screens flatten the arc but keep the
        // center open. Put the two control groups outside the shoulders.
        if (!maple)
        {
            const double w=296, h=156;
            double s=Math.Min(dpi,Math.Min(room.Width/w,room.Height/(h+Extra(w))));
            Try(cx-140*s,floor-h*s,s,w,h,Left(8,0),Right(w-Pair,0),
                [Button(104,0),Button(40,22),Button(168,22),Button(16,84),Button(192,84)],250);
        }

        // A narrow protected strip can fit a column or a row but not an arc.
        int n=maple ? 2 : 5;
        foreach (bool vertical in new[]{true,false})
        {
            double run=Side+(n-1)*Pitch;
            double w=vertical ? tools : Pair+Gap+run;
            double h=vertical ? Tool+Gap+run : Side;
            double s=Math.Min(dpi,Math.Min(room.Width/w,room.Height/(h+Extra(w))));
            void Strip(double x,double y,double rank)
            {
                var items=new Rect[n];
                for (int i=0;i<n;i++)
                    items[i]=vertical ? Button((w-Side)/2,Tool+Gap+i*Pitch) : Button(Pair+Gap+i*Pitch,0);
                Try(x,y,s,w,h,Left(0,0),vertical?Right(leftSpan+Gap,0):Right(0,Tool+Gap),items,rank);
            }
            Strip(cx-s*w/2,cy-s*h/2,320);
            Strip(sprite.Left-s*w,cy-s*h/2,330);
            Strip(sprite.Right,cy-s*h/2,330);
            Strip(cx-s*w/2,sprite.Top-s*h,330);
            Strip(cx-s*w/2,sprite.Bottom,330);
        }
        // A narrow vertical gap that used to fit the single Task button
        // still fits both tools if the two pairs stack above the column.
        if (!maple && room.Width<tools*dpi)
        {
            const double top=2*(Tool+Gap);
            double height=top+Side+4*Pitch;
            double s=Math.Min(dpi,Math.Min(room.Width/Side,room.Height/(height+Extra(Side))));
            var column=new Rect[n];
            for (int i=0;i<n;i++) column[i]=Button(0,top+i*Pitch);
            Try(cx-s*Side/2,cy-s*height/2,s,Side,height,
                Left((Side-Pair)/2,0),Right((Side-Pair)/2,Tool+Gap),column,355);
        }
        cost=best;
        return choice;
    }
}
