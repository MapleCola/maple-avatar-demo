using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckPlacement()
    {
        int initial=passed;
        var library=new Library();
        var walking=library.WalkSlots.Select(slot=>Sample.Make(slot)).ToArray();
        var seat=Sample.Make(library.Groups[7][0]);
        var bounds=Frame.Union(walking);
        var screen=new Rect(-2560,-120,2560,1440);
        DesktopArea Area(double dpi,int bar)=>new(new Rect(-2560,-120,2560,1440-bar),dpi,Monitor:screen);
        WalkResult PoseAt(DesktopArea area,bool sit,bool right)
        {
            var path=WalkTrack.Place(area,bounds,0,out bool onWindow);
            var route=Corridor.For(area,path,onWindow);
            var g=Ground.Of(route);
            return new(path,new Performance(route.Center,0,new Pose(0,right,0),sit?seat:null),
                new TransitPoint(g,route.Center,g.Y,TravelMode.Walking,0),false,sit);
        }
        int samples=0;
        foreach(double dpi in new[] {1d,1.25,1.5,1.75,2,2.5})
        foreach(int size in new[] {0,1,2,12,22,40,48,64,96})
        foreach(bool right in new[] {false,true})
        {
            var area=Area(dpi,size);
            var r=PoseAt(area,true,right);
            var layout=SpriteLayout.Plan(area,r,walking[0],seat);
            double scale=r.Path.Scale;
            double shift=size<=2 ? 0 : Math.Min(size,MotionV4.Pixel(11*scale));
            if(!layout.Seated || layout.ContactY!=area.Work.Bottom+shift || !layout.Box.Contains(layout.Ink) ||
                layout.Ink.Bottom>screen.Bottom || layout.Box.Bottom>screen.Bottom ||
                layout.OverBottom!=(shift>0)) throw new Exception($"seat bounds {dpi} / {size}");
            var stand=SpriteLayout.Plan(area,PoseAt(area,false,right),walking[0],null);
            if(stand.Seated || stand.OverBottom || stand.ContactY!=area.Work.Bottom)
                throw new Exception("standing still shifted");
            samples++;
        }
        Check(samples==108,"108 bottom reservations, DPI and mirror combinations stay inside the physical display");
        var bottom=Area(1,48);
        var sit=PoseAt(bottom,true,false);
        var draw=SpriteLayout.Plan(bottom,sit,walking[0],seat);
        int[] pixel=new int[1];
        Check(draw.ContactY==bottom.Work.Bottom+22 && draw.Ink.Bottom==draw.ContactY &&
            Grip.Hit(draw,new Point(draw.Center-10,draw.ContactY-5),2,false,pixel) &&
            Grip.Hit(draw,new Point(draw.Center+10,draw.ContactY-5),2,false,pixel),
            "both sample boot pixels lie in the reserved strip at 2x before shell compositing");
        var withBadge=BadgePlan.Place(bottom.Work,draw.Box,draw.Ink,new Size(190,28),1,0,Rect.Empty,Rect.Empty);
        var origin=draw.Origin(withBadge.Host,2,1.5);
        Check(!withBadge.Badge.IsEmpty && withBadge.Badge.Bottom<draw.Ink.Top &&
            CloseTo(withBadge.Host.Top+origin.Y*1.5+400,draw.ContactY) && withBadge.Host.Contains(draw.Ink),
            "badge host and device-DIP conversion preserve the source seat anchor");
        var side=bottom with {Work=new Rect(screen.Left+55,screen.Top,screen.Width-55,screen.Height)};
        Check(side.BottomSpace==0 && (bottom with {Monitor=default}).BottomSpace==0 &&
            SpriteLayout.Plan(side,PoseAt(side,true,false),walking[0],seat).ContactY==screen.Bottom,
            "side taskbar and unknown monitor never move feet offscreen");
        var ledge=bottom with {Target=42,Frame=new Rect(-2260,540,1690,310)};
        var above=SpriteLayout.Plan(ledge,PoseAt(ledge,true,false),walking[0],seat);
        Check(above.ContactY==562 && !above.OverBottom && ledge.Floor.Monitor==screen,
            "ordinary window correction is independent from bottom Z order");
        var missing=SpriteLayout.Plan(bottom,sit,walking[0],null);
        Check(!missing.Seated && missing.ContactY==bottom.Work.Bottom && missing.Image==walking[0],
            "pending or failed A07 cannot shift a standing sprite");
        var largePixels=new int[90000];
        for(int y=100;y<206;y++)
            for(int x=92;x<209;x++)largePixels[300*y+x]=unchecked((int)0xff9988aa);
        var large=new Frame(BitmapSource.Create(300,300,96,96,PixelFormats.Pbgra32,null,largePixels,1200));
        var full=SpriteLayout.Plan(bottom,sit,walking[0],large);
        Check(full.Seated && full.Image==large && full.Box.Contains(full.Ink) &&
            full.Box.Width>sit.Path.Width && full.Center==draw.Center && full.ContactY==draw.ContactY &&
            (large.Bounds.Y+large.Bounds.Height-200)*2 > sit.Path.Height-sit.Path.AnchorY,
            "wider and deeper A07 exceeds old walk canvas yet now remains fully visible");
        var order=new SeatOrder();
        Check(!order.Enter(true,true,true,false) && !order.Enter(true,true,false,true) &&
            order.Enter(true,true,false,false) && Enumerable.Range(1,2500).All(_=>!order.Enter(true,true,false,false)) &&
            !order.Enter(true,false,false,false) && !order.Enter(true,true,false,false) &&
            !order.Enter(false,false,false,false) && order.Enter(true,true,false,false),
            "seat order cannot override popup or drag and fires once per inactivity period");
        var both=new Rect(300,400,100,140);
        var tag=new Rect(240,330,215,35);
        var padded=new Rect(160,320,390,260);
        var onlyPad=new ScreenBlock(true,new Rect(165,402,51,92));
        var onlyTag=new ScreenBlock(true,new Rect(250,340,15,7));
        Check(onlyPad.Covers(padded) && !Occlusion.For(onlyPad,both,tag).BodyHit &&
            onlyTag.Covers(padded) && !Occlusion.For(onlyTag,both,tag).BodyHit &&
            Occlusion.For(onlyTag,both,tag).HideBadge,"old host intersection reproduced, padding or badge alone no longer hides body");
        var menu=new ScreenBlock(true,new Rect(390,430,100,300));
        var mask=Occlusion.For(menu,both,tag);
        Check(!mask.Full && mask.Cut==new Rect(390,430,10,110) &&
            !Occlusion.For(menu,new Rect(160,400,100,140),Rect.Empty).BodyHit,
            "only physically covered portion is excluded, second walker remains present");
        Check(Occlusion.For(new(true,padded),both,tag).Full && Occlusion.For(new(true,null),both,tag).Full &&
            !Occlusion.For(default,both,tag).BodyHit && !Occlusion.For(default,both,tag).HideBadge &&
            !Occlusion.For(new(true,new Rect(400,420,10,15)),both,tag).BodyHit,
            "full and unknown popup bounds clear on restore, merely touching an edge never hides");
        Check(!WindowsSource.PopupStyle(0x00C00000,0x08) && !WindowsSource.PopupStyle(0x00C00000,0x80) &&
            WindowsSource.PopupStyle(unchecked((int)0x90000000),0) &&
            WindowsSource.FullScreen(screen,screen,false) && !WindowsSource.FullScreen(screen,screen,true) &&
            !WindowsSource.FullScreen(bottom.Work,screen,false),
            "captioned normal and topmost windows are not Start-like popups, borderless fullscreen stays unobstructed");
        Check(!Grip.Hit(draw,new Point(draw.Box.Left,draw.Box.Top),2,false,pixel) &&
            !Grip.Hit(draw,new Point(draw.Ink.Left+1,draw.Ink.Top+1),2,false,pixel) &&
            !Grip.Hit(draw,new Point(withBadge.Badge.Left+2,withBadge.Badge.Top+2),2,false,pixel) &&
            Grip.Hit(draw,new Point(draw.Center-10,draw.ContactY-5),2,true,pixel),
            "hit test excludes alpha holes, host padding and badge and handles mirrored pixels");
        var source = new MotionSource { Value = new(ledge,0) };
        var scene = new Scene(source);
        scene.Update(0);
        source.Value = new(ledge with { Target=43 },0);
        scene.Update(.2);
        Check(scene.Area?.Target==43 && !scene.Block.Present &&
            !Occlusion.For(scene.Block,above.Ink,Rect.Empty).BodyHit,
            "ordinary foreground window switch never invokes popup suppression");
        source.Value = new(ledge,0,new ScreenBlock(true,null));
        scene.Update(.4);
        bool hidden=Occlusion.For(scene.Block,above.Ink,Rect.Empty).Full;
        source.Value = new(ledge,0);
        scene.Update(.6);
        Check(hidden && !Occlusion.For(scene.Block,above.Ink,Rect.Empty).Full,
            "next successful scene sample recovers both bodies when unknown popup disappears");
        CheckFreeDrag(bounds,walking);
        Console.WriteLine($"PLACEMENT {passed-initial} checks");
    }

    private sealed class DropSource : IEnvironmentSource, IDropSource, ILedgeProbe
    {
        public DesktopArea Primary=new(new Rect(0,0,1920,1040),1,Monitor:new Rect(0,0,1920,1080));
        public DesktopArea Left=new(new Rect(-2400,-160,2400,1300),1.5,Monitor:new Rect(-2400,-160,2400,1360));
        public DesktopArea[] Windows=[];
        public Reading Read()=>new(Primary,0);
        public DesktopArea? At(Point cursor)=>cursor.X<0?Left:Primary;
        public DesktopArea? Follow(nint handle)=>Windows.FirstOrDefault(w=>w.Target==handle) is {Target:not 0} area?area:null;
        public bool Available(nint handle)=>Follow(handle)!=null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>Windows.Where(w=>w.Work==floor.Work);
    }

    private static void CheckFreeDrag(Rect bounds, Frame[] walking)
    {
        var source=new DropSource();
        var scene=new Scene(source);
        var home=source.Primary;
        var upper=home with {Target=101,Frame=new Rect(220,455,1220,150)};
        var lower=home with {Target=102,Frame=new Rect(270,770,1100,140)};
        var narrow=home with {Target=103,Frame=new Rect(390,350,125,120)};
        var behind=home with {Target=104,Frame=new Rect(210,570,1260,200)};
        var off=home with {Target=105,Frame=new Rect(1150,340,720,300)};
        source.Windows=[narrow,off,upper,behind,lower];
        DropSite Choose(double x,double y)=>DropPlacement.Choose(scene,home,new Point(x,y),bounds,0);
        Check(Choose(800,460) is {Near:true,Area.Target:101} && Choose(800,446).Near &&
            Choose(800,290) is {Near:false,Area.Target:101},
            "release near either side snaps to eligible upper edge, higher release falls");
        Check(Choose(800,565).Area.Target==0,"a seam at the feet does not clear a completely covered torso");
        source.Windows=[upper with { Frame=new Rect(220,455,1220,45) },lower];
        Check(Choose(800,565).Area.Target==102 && Choose(800,830).Area.Target==0 &&
            Choose(770,1037) is {Near:true,Area.Target:0},
            "reject hidden, too high or unrelated surface and find nearest lower target");
        source.Windows=[narrow,off,upper,behind,lower];
        var space=new MeetingSpace();
        Walker Actor(int lane)
        {
            var actor=new Walker(lane,space,new GreetingFrames(new RestFrames(new Library())),()=>{}){Trait=Temper.Steady};
            space.Attach(actor);
            return actor;
        }
        var a=Actor(0);
        var b=Actor(1);
        var driver=new WalkMotion(bounds,0);
        var peer=new WalkMotion(bounds,1);
        var step=new WalkStep(new Pose(0,false,0),null);
        double now=1;
        bool on=false, other=false;
        a.Interactive+=active=>{on=active;if(!active)driver.Release();};
        b.Interactive+=active=>other=active;
        WalkResult Tick(double dt,bool peerIdle=false)
        {
            now+=dt;
            scene.Update(now);
            var r=driver.Advance(scene,home,a,step,false,false,dt,now);
            peer.Advance(scene,home,b,step,peerIdle,false,dt,now);
            driver.RecordDrawing(r.Foot.X,r.Foot.Y);
            return r;
        }
        WalkResult at=Tick(0);
        for(int i=0;i<5;i++)at=Tick(.1);
        void Take()
        {
            space.SetMove(true,now);
            var current=SpriteLayout.Plan(driver.DisplayArea,at,walking[at.Action.Pose.Index],null);
            var pointer=new Point(current.Center+8,current.ContactY-40);
            if(!on || !other || !space.Grab(a,pointer.X,now)) throw new Exception("unavailable grip");
            driver.Grab(pointer,current,at.Path.Scale,at.Action.Pose);
        }
        double original=a.Walked, companion=b.Walked;
        Take();
        driver.Move(new Point(808,245));
        at=Tick(.1);
        Check(at.Foot.X==800 && at.Foot.Y==285 && on && !other && space.IsHeld(a) && a.Walked==original &&
            b.Walked>companion && !space.Reacting,
            "two-axis offset follows cursor, only held actor pauses, other regains click-through");
        companion=b.Walked;
        driver.Move(new Point(858,281));
        at=Tick(.06,true);
        Check(at.Foot.X==850 && at.Foot.Y==321 && b.Idle && b.Walked==companion && space.IsHeld(a),
            "resting peer neither moves nor cancels the other grip");
        space.SetMove(false,now);
        at=Tick(.02);
        Check(!on && !other && !space.Dragging && !space.Moving && at.Foot.Mode==TravelMode.Falling &&
            at.Foot.Y==321 && at.Foot.X==850,"capture release starts vertical fall precisely at release point");
        for(int i=0;i<30 && at.Foot.Flying;i++) at=Tick(.04);
        Check(at.Foot.Mode==TravelMode.Land && at.Foot.Ground.Id==101 && at.Foot.Y==455 &&
            at.Foot.X==850 && a.Walked==original,"free drop lands at same X on the selected support without stride");
        for(int i=0;i<10;i++) at=Tick(.05);
        Check(a.Walked>original && at.Foot.Ground.Id==101 && driver.DisplayArea.Target==101,
            "resume on pinned ledge instead of reverting to foreground");
        source.Windows=[upper with {Frame=new Rect(233,468,1200,145)},lower];
        double x=a.X;
        at=Tick(.2);
        Check(at.Foot.Mode==TravelMode.Riding && at.Foot.Y==468 && CloseTo(at.Foot.X,x+13),
            "pinned ledge follows real movement in synthetic geometry");
        source.Windows=[lower];
        at=Tick(.2);
        Check(at.Foot.Mode==TravelMode.Falling && at.Foot.Y==468 && at.Foot.Ground.Id==102,
            "removed support falls to next exposed lower window");
        source.Windows=[];
        for(int i=0;i<35;i++)at=Tick(.05);
        Check(at.Foot.Mode==TravelMode.Walking && at.Foot.Y==home.Work.Bottom,
            "second disappearing support during descent recovers at bottom");
        Take();
        driver.Move(new Point(-1000,460));
        at=Tick(.04);
        Check(driver.DisplayArea==source.Left && at.Path.Scale==3 && at.Foot.X==-1012 && at.Foot.Y==520,
            "negative-origin 150% monitor rescales grip offset in original units");
        driver.Move(new Point(-99999,-99999));
        at=Tick(.04);
        Check(at.Foot.X>=source.Left.Work.Left+at.Path.Width/2 &&
            at.Foot.Y>=source.Left.Work.Top+at.Path.AnchorY,
            "up-left offscreen grip stays in monitor work area");
        driver.Move(new Point(-900,source.Left.Work.Bottom-60));
        space.SetMove(false,now);
        at=Tick(.02);
        Check(at.Foot.Mode==TravelMode.Land && at.Foot.Y==source.Left.Work.Bottom && at.Foot.X==-912 &&
            !on && !other,"release near second monitor taskbar stays on that monitor");
        for(int i=0;i<12;i++)at=Tick(.05);
        Check(at.Foot.Ground.Id==0 && at.Foot.X<0 && !a.InTransit,"floor placement does not jump back to foreground screen");
        Take();
        driver.Move(new Point(990,500));
        at=Tick(.03);
        at=Tick(21);
        Check(!space.Moving && !space.Dragging && !on && !other && at.Foot.Mode==TravelMode.Falling &&
            at.Foot.X>0 && at.Foot.Y<home.Work.Bottom,"timeout during capture releases at last known location");
        for(int i=0;i<30;i++)at=Tick(.06);
        Take();
        driver.Move(new Point(820,400));
        at=Tick(.02);
        var last=at.Foot;
        space.SetMove(false,now);
        driver.Move(new Point(50,100));
        at=Tick(.03);
        Check(!on && !other && at.Foot.X==last.X && at.Foot.Y==last.Y,
            "capture loss or cancel restores default pass-through and ignores late pointer updates");
        space.Detach(a);
        space.Detach(b);
    }
}
