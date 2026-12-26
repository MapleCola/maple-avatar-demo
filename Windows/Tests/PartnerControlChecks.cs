using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckPartnerControls()
    {
        Key[] movement=[Key.Left,Key.Right,Key.Up,Key.Down,Key.Space,Key.X];
        for (int mask=0;mask<64;mask++)
        {
            PartnerKeys keys=default;
            for (int i=0;i<movement.Length;i++)
                if ((mask & 1<<i)!=0) keys.Accept(movement[i],true,false,ModifierKeys.None);
            // Every repeat is ignored, even if the first press happened
            // before the drive started. Ctrl/Alt cannot create a held bit.
            foreach (var key in movement)
            {
                keys.Accept(key,true,true,ModifierKeys.None);
                keys.Accept(key,true,false,ModifierKeys.Control);
                keys.Accept(key,true,false,ModifierKeys.Alt);
            }
            bool right=(int)keys.Held==mask && !keys.Accept(Key.P,true,false,ModifierKeys.None);
            for (int i=movement.Length-1;i>=0;i--)
            {
                bool claimed=keys.Accept(movement[i],false,false,ModifierKeys.Alt);
                right&=claimed==((mask & 1<<i)!=0);
                right&=(int)keys.Held==(mask & ((1<<i)-1));
            }
            Check(right && keys.Held==ManualKeys.None,"manual input carries a full snapshot and releases only the requested bit");
        }

        var range=default(WardrobeState) with {FirstDate=new DateOnly(2024,2,28),LastDate=new DateOnly(2024,3,1)};
        Check(PartnerControls.ReadDate("2024-02-28",range,out var low) && low==range.FirstDate &&
            PartnerControls.ReadDate("20240229",range,out var leap) && PartnerControls.Format(leap)=="2024-02-29" &&
            PartnerControls.ReadDate("2024-03-01",range,out var high) && high==range.LastDate &&
            PartnerControls.Format(null)=="최신",
            "wardrobe dates stay on Korean calendar days, including both limits and leap day");
        Check(new[]{"","2024-02-30","2024-03-02","2024-02-27","02/29/24","2024-2-29","202402291"}
            .All(text=>!PartnerControls.ReadDate(text,range,out _)),
            "an invalid or stale date cannot silently become a latest-outfit action");

        foreach (double dpi in new[]{1,1.25,1.5,1.75,2,2.5})
        foreach (double factor in new[]{.15,.5,1,1.5})
        foreach (double h in new[]{0,.5,1})
        foreach (double v in new[]{0,.5,1})
        {
            var area=new DesktopArea(new Rect(-1720*dpi,-220*dpi,1600*dpi,850*dpi),dpi);
            var work=area.Work;
            double w=90*dpi*factor, tall=110*dpi*factor;
            var ink=new Rect(work.X+(work.Width-w)*h,work.Y+(work.Height-tall)*v,w,tall);
            var arc=ActivityBubbles.Arrange(area,ink,false,[]);
            var canvas=new Rect(new Point(),arc.Canvas);
            var pieces=arc.Parts.ToArray();
            bool ok=arc.LeftTools.Width==60 && pieces.Length==7 && pieces.All(canvas.Contains) &&
                pieces.All(piece=>pieces.Count(piece.IntersectsWith)==1);
            var cover=new Rect(h<.5 ? work.Right-400*dpi : work.Left,work.Top,400*dpi,work.Height);
            foreach (bool manual in new[]{false,true})
            {
                var chosen=PartnerControls.Position(area,ink,[cover],[],manual);
                ok&=!chosen.IsEmpty && work.Contains(chosen) && !GameMask.Overlaps(chosen,cover) &&
                    !GameMask.Overlaps(chosen,ink) && chosen.Width>=222*dpi && chosen.Height>=136*dpi;
            }
            Check(ok,"both tools, all modes and the partner panel fit at monitor edges without crossing the selected pet or a protected window");
        }
        var screen=new DesktopArea(new Rect(0,0,1366,730),1);
        var sprite=new Rect(626,640,90,90);
        var guide=PartnerControls.Position(screen,sprite,[],[],true);
        var normal=PartnerControls.Position(screen,sprite,[],[],false);
        var alternate=PartnerControls.Position(screen,sprite,[],[normal],false);
        Check(!guide.IsEmpty && guide.Bottom<sprite.Top && !GameMask.Overlaps(alternate,normal) &&
            PartnerControls.Position(screen,sprite,[screen.Work],[],false).IsEmpty,
            "the guide leaves a walking lane open, a nearby pet is spared and a fully covered screen has no panel");
        Check(!GameMask.Overlaps(guide,new Rect(sprite.Left,sprite.Top-155,sprite.Width,sprite.Height)),
            "ordinary jumps have room below the guide without a moving input surface");
        var tight=PartnerControls.Position(screen,sprite,[new Rect(0,0,1366,540),new Rect(270,540,1096,190)],[],false);
        Check(tight==new Rect(0,540,270,190),"a small protected corner can use scrolling without shrinking letters");
        var strip=ActivityBubbles.ClearLayout(screen,new Rect(20,640,75,90),false,[],[new Rect(115,0,1251,730)]);
        Check(strip!=null && strip.Frame.Right<=115 && strip.LeftTools.Width==60 && strip.Canvas.Height>strip.Canvas.Width,
            "a narrow protected strip retains both home controls");
        var compact=ActivityBubbles.ClearLayout(screen,new Rect(10,640,56,90),false,[],[new Rect(76,0,1290,730)]);
        Check(compact!=null && compact.Frame.Right<=76 && compact.LeftTools.Width==60 &&
            compact.RightTools.Top>compact.LeftTools.Bottom && compact.Parts.All(p=>compact.Parts.Count(p.IntersectsWith)==1),
            "a very narrow vertical strip stacks the tool pairs above the existing five choices");
        foreach (double dpi in new[]{1.0,1.25,1.5,2,2.5})
        {
            var area=new DesktopArea(new Rect(-1600*dpi,0,1600*dpi,900*dpi),dpi);
            var ink=new Rect(-830*dpi,800*dpi,70*dpi,90*dpi);
            var cut=new Rect(-670*dpi+.25,126.2,500*dpi,670*dpi);
            var result=PartnerControls.Position(area,ink,[cut],[],true);
            Check(!result.IsEmpty && area.Work.Contains(result) && !GameMask.Overlaps(result,cut) &&
                !GameMask.Overlaps(result,ink) && result.X==Math.Floor(result.X) && result.Y==Math.Floor(result.Y),
                "fractional protection bounds round outward at negative display origins");
        }
    }
}
