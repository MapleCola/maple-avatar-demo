using System;
using System.Collections.Generic;
using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // All owners, handles and monitor coordinates are synthetic. Neither
    // this test nor the binding it instantiates enumerates an actual desktop.
    private static class ActivityWindowChecks
    {
        private sealed class Desk:IActivityWindows
        {
            public ActivityKey Foreground;
            public CoverWindow[] Entries=[];
            public int Probes,Scans;
            public ActivityKey CaptureForeground()=>Foreground;
            public IReadOnlyList<CoverWindow> Inventory(double now) {Scans++;return Entries;}
            public ActivityWindow? Probe(ActivityKey key)
            {
                Probes++;
                foreach(var item in Entries)
                {
                    // Deliberately return a mismatched owner after handle reuse.
                    if(item.Id==key.Id)
                        return new(item,new(new Rect(-900,-200,1800,1000),1.5,item.Id,item.Bounds));
                }
                return null;
            }
        }

        internal static void Run()
        {
            TargetBindingChecks.Run();
            var first=new CoverWindow(4,40,new(-140,10,500,420));
            var other=new CoverWindow(7,70,new(-120,45,150,90));
            var game=new CoverWindow(9,90,new(-200,-30,700,570),Game:true,Ordinary:false);
            var desk=new Desk {Foreground=new(first.Id,first.Owner),Entries=[other,first,game]};
            var plan=new ActivityPlan();
            var activity=new DesktopActivities();
            var passage=new WindowPassage();
            var ink=new Rect(-90,60,40,60);
            activity.Remember(desk);
            desk.Foreground=new(other.Id,other.Owner);
            Check(activity.Choose(plan,DayMode.Video,desk,1,out var message) && message.Length==0 &&
                plan.Target?.Target==first.Id && desk.Scans==0,
                "video retains the external foreground from before opening the menu");
            int prior=desk.Probes;
            for(int i=0;i<6;i++)
            {
                activity.Follow(plan,desk,2);
                var list=activity.WithTarget(desk.Entries,2);
                var cuts=passage.Update(list,other.Id,ink,first.Id,held:true,behindWithoutExit:false);
                Check(passage.CoversBody && GameMask.PassThrough(cuts,new Point(-75,68),false) &&
                    !GameMask.PassThrough(cuts,new Point(-75,68),true) && !desk.Entries[1].Excluded,
                    $"activity bounds always mask pet {i+1} and new input even under another app");
            }
            Check(desk.Probes==prior+1 && desk.Scans==0,"six overlays share one target probe and no desktop rescan");
            var ledge=new CoverWindow(32,first.Owner,new(-120,115,140,190));
            var protectedRear=activity.WithTarget([ledge,first],2.5);
            var supported=new WindowPassage();
            var onLedge=supported.Update(protectedRear,ledge.Id,ink,ledge.Id,behindWithoutExit:false);
            Check(supported.CoversBody && GameMask.PassThrough(onLedge,new(-75,68),false),
                "the selected activity remains protected even behind a support owned by the same app");
            var activeTarget=activity.WithTarget([first with {Active=true}],2.7);
            Check(activeTarget[0].Excluded && DesktopActivities.ActiveFrame(activeTarget)==first.Bounds,
                "pinning a focused activity retains the current foreground for thoughts and dreams");
            var moved=first with {Bounds=new(185,-95,540,590)};
            desk.Entries=[other,moved];
            activity.Follow(plan,desk,3);
            var refreshed=activity.WithTarget([other,first],3);
            Check(plan.Target?.Frame==moved.Bounds && refreshed[1].Mask==moved.Bounds &&
                !GameMask.Covers(passage.Update(refreshed,other.Id,ink),new(-75,68)),
                "the selected window moves and resizes before the slower inventory refresh");
            desk.Entries=[other];
            activity.Follow(plan,desk,4);
            Check(plan.Mode==DayMode.Video && plan.Target==null && activity.WithTarget([other,moved],4).Count==1,
                "minimizing clears stale geometry without switching to the foreground");
            var protectedWindow=moved with {Excluded=true};
            Check(activity.WithTarget([protectedWindow],4.1)[0]==protectedWindow &&
                activity.WithTarget([moved with {Game=true}],4.2)[0].Game &&
                activity.WithTarget([moved with {Maximized=true}],4.3)[0].Maximized,
                "independent explicit, game and display rules survive a lost activity target");
            desk.Entries=[other,moved];
            activity.Follow(plan,desk,4.5);
            Check(plan.Target?.Target==first.Id && activity.WithTarget([other],4.5).Count==2,
                "the original owner restores its target even between scans");
            var unrelated=moved with {Owner=400};
            desk.Entries=[other,unrelated];
            activity.Follow(plan,desk,5);
            Check(plan.Target==null && !activity.WithTarget(desk.Entries,5)[1].Excluded,
                "a recycled handle cannot pin another process");
            desk.Entries=[other,moved];
            activity.Follow(plan,desk,6);
            Check(plan.Target==null && activity.WithTarget([other],6).Count==1,
                "after a confirmed owner change the previous handle cannot resume");
            desk.Foreground=new(first.Id,first.Owner);
            activity.Remember(desk);
            Check(activity.Choose(plan,DayMode.Video,desk,6.5,out _) && plan.Target?.Target==first.Id,
                "explicit selection can pin the original owner again");
            desk.Foreground=default;
            activity.Remember(desk);
            Check(!activity.Choose(plan,DayMode.Game,desk,7,out message) && message.Length>0 &&
                plan.Mode==DayMode.Video && plan.Target?.Target==first.Id && desk.Scans==0,
                "missing external foreground does not substitute a different window or cancel the previous mode");
            Check(!activity.Choose(plan,DayMode.Hunt,desk,8,out message) && message.Length>0 &&
                plan.Mode==DayMode.Video && desk.Scans==1,"Maple-only activity rejects unrelated windows");
            desk.Entries=[other,game];
            Check(activity.Choose(plan,DayMode.Boss,desk,9,out _) && plan.Target?.Target==game.Id,
                "boss mode selects the actual game behind an unrelated app");
            desk.Entries=[other,game with {Id=11}];
            activity.Follow(plan,desk,10);
            Check(plan.Mode==DayMode.Boss && plan.Target==null && desk.Scans==2,
                "a vanished game never silently follows a different game window");
            desk.Foreground=new(other.Id,other.Owner);
            activity.Remember(desk);
            Check(activity.Choose(plan,DayMode.Game,desk,11,out _) && plan.Target?.Target==other.Id,
                "generic game mode follows the selected external app");
            foreach(var mode in new[]{DayMode.Work,DayMode.Rest,DayMode.Free})
            {
                Check(activity.Choose(plan,mode,desk,12,out _) && plan.Mode==mode && plan.Target==null &&
                    ReferenceEquals(activity.WithTarget(desk.Entries,12),desk.Entries),
                    $"{mode} releases the pin without changing saved window rules");
            }
            var floor=new DesktopArea(new(-1920,-200,1920,1000),1.5);
            var second=new DesktopArea(new(0,0,1600,900),1);
            var display=new HomeDisplay();
            Check(display.Choose([second,floor,floor],1)==floor &&
                display.Choose([second,floor],1.1)==floor &&
                display.Choose([second,second,floor],1.2)==floor &&
                display.Choose([second,floor],1.3)==floor,
                "a majority chooses the home display and a brief crossing or tie keeps it there");
            Check(display.Choose([second,second,floor],2)==floor &&
                display.Choose([second,floor,second],2.26)==second,
                "a sustained move switches one shared home to the new majority display");
            plan.SetHome(-1,true);
            var left=HomeLayout.Place(plan,floor);
            plan.SetHome(1,true);
            var right=HomeLayout.Place(plan,floor);
            Check(left==new Rect(-1905,260,504,540) && right==new Rect(-519,260,504,540) &&
                plan.HomeScreen==floor.Work && HomeRoom.Bounds(plan,second).IsEmpty,
                "one 336 by 360 DIP room, aligned to either corner of the chosen work area");
            Check(!HomeLayout.Place(plan,second).IsEmpty && plan.HomeScreen==second.Work &&
                HomeRoom.Bounds(plan,floor).IsEmpty,"a display change immediately retires all previous anchors");
            plan.SetHome(1,false);
            Check(HomeLayout.Place(plan,second).IsEmpty && plan.HomeScreen==Rect.Empty,
                "hiding the room cannot leave an automatic seating area");
            plan.SetHome(1,true);
            Check(HomeLayout.Place(plan,new(new Rect(0,0,500,400),2)).IsEmpty &&
                plan.HomeScreen==Rect.Empty && HomeRoom.Bounds(plan,second).IsEmpty,
                "an undersized work area never creates floating indoor seats");
            CheckDisplaySizing();
            CheckRoomMask();
            CheckRoomInput();
            CheckRoomDrag();
            CheckFocus();
        }

        private static void CheckFocus()
        {
            var old=new ActivityKey(12,22);
            var next=new ActivityKey(13,22);
            Check(DesktopActivities.SelectFocus(next,false,false,old)==next &&
                DesktopActivities.SelectFocus(default,false,false,old)==old &&
                DesktopActivities.SelectFocus(next,true,false,old)==old &&
                DesktopActivities.SelectFocus(next,true,false,default)==default &&
                DesktopActivities.SelectFocus(next,false,true,old)==default,
                "focus follows the actual selected window and survives only temporary overlays");

            var area=new DesktopArea(new(-1800,-80,1800,1080),1.25);
            var ink=new Rect(-1220,600,83,112);
            var active=new CoverWindow(12,22,new(-1450,240,650,630),Active:true);
            var center=new Point(-1190,660);
            var passage=new WindowPassage();
            var frames=new[]{active};
            Check(GameMask.PassThrough(passage.Update(frames,active.Id,ink,active.Id,
                    behindWithoutExit:false),center,false) && passage.CoversBody &&
                !passage.Passing && DesktopActivities.ActiveFrame(frames)==active.Bounds,
                "a focused window covers on the first frame, even if it used to be a support");
            for(int i=0;i<3;i++)
            {
                var away=new Rect(-1600,600,80,112);
                passage.Update(frames,active.Id,away);
                Check(!passage.OverlapsBody && GameMask.Covers(passage.MenuCuts,center),
                    "an exposed body does not unprotect distant menus and thought bubbles");
                passage.Update(frames,active.Id,ink,held:i==1,room:new(-1400,-1000),behindWithoutExit:false);
                Check(passage.CoversBody && GameMask.Covers(passage.MenuCuts,center),
                    "every repeated crossing, jump or held drag stays behind the focused window");
            }
            var moved=active with {Bounds=new(-900,250,600,400)};
            var movedCuts=passage.Update([moved],active.Id,ink);
            Check(!GameMask.Covers(movedCuts,center) && GameMask.Covers(movedCuts,new(-850,450)),
                "moving and resizing the foreground releases old pixels and protects the new area");
            var loose=moved with {Active=false};
            Check(passage.Update([loose],0,ink).Length==0 && DesktopActivities.ActiveFrame([loose])==null,
                "focus protection does not become a saved or permanent exclusion");
            foreach(bool maple in new[]{false,true})
            foreach(bool issue in new[]{false,true})
            {
                var first=ActivityBubbles.Arrange(area,ink,maple,[],issue);
                var cut=new Rect(first.Frame.Left+4,first.Frame.Top-30,40,first.Frame.Height+60);
                var protectedMenu=ActivityBubbles.ClearLayout(area,ink,maple,[],[cut],issue,keepShape:true);
                Check(protectedMenu!=null && area.Work.Contains(protectedMenu.Frame) &&
                    !GameMask.Overlaps(cut,protectedMenu.Frame) && first.Canvas==protectedMenu.Canvas &&
                    first.Frame.Width==protectedMenu.Frame.Width && first.Frame.Height==protectedMenu.Frame.Height &&
                    first.LeftTools==protectedMenu.LeftTools && first.RightTools==protectedMenu.RightTools &&
                    first.Choices.AsSpan().SequenceEqual(protectedMenu.Choices),
                    "move the unchanged activity layout clear of the foreground, including a notice");
                Check(ActivityBubbles.ClearLayout(area,ink,maple,[],[area.Work],issue,keepShape:true)==null,
                    "an entirely blocked display cannot open a menu or retain its input region");
            }
        }

        private static void CheckRoomInput()
        {
            var host=new Rect(-1700,-150,336,360);
            var seat=HomeRoom.Seat(host,1);
            var clear=new Occlusion(false,Rect.Empty);
            Check(HomeLayout.Swallow(0x0204) && HomeLayout.Swallow(0x0205) &&
                HomeLayout.Swallow(0x0206) && HomeLayout.Swallow(0x007b) &&
                !HomeLayout.Swallow(0x0201) && !HomeLayout.Swallow(0x0202) && !HomeLayout.Swallow(0x0200),
                "the room consumes right-clicks and context menus but keeps left dragging");
            foreach(var (hour,phase) in new[]{(0,0),(5,0),(6,1),(8,1),(9,2),(16,2),(17,3),(19,3),(20,0),(23,0)})
                Check(HomeRoom.SkyPhase(hour)==phase,$"local hour {hour} chooses room art {phase}");
            for(int phase=0;phase<4;phase++)
            {
                var pixels=Cottage.PixelsFor(phase);
                int visible=0;
                for(int i=0;i<Cottage.Width*Cottage.Height;i++)
                {
                    var point=new Point(host.Left+2*(i%Cottage.Width)+1,host.Top+2*(i/Cottage.Width)+1);
                    bool hit=HomeLayout.Hit(host,phase,clear,[],point);
                    if(hit)visible++;
                    if(hit!=(pixels[4*i+3]>0))throw new InvalidOperationException("hit outside the visible house");
                }
                Check(visible>0 && visible<Cottage.Width*Cottage.Height &&
                    HomeLayout.Hit(host,phase,clear,[],seat) &&
                    !HomeLayout.Hit(host,phase,clear,[],new(host.Right,seat.Y)) &&
                    !HomeLayout.Hit(host,phase,clear,[],new(seat.X,host.Bottom)),
                    $"phase {phase} uses the drawn alpha and half-open physical bounds");
                var pixel=new Rect(seat.X,seat.Y,1,1);
                Check(!HomeLayout.Hit(host,phase,new(false,pixel),[],seat) &&
                    !HomeLayout.Hit(host,phase,new(true,Rect.Empty),[],seat) &&
                    !HomeLayout.Hit(host,phase,clear,[pixel],seat) &&
                    HomeLayout.Hit(host,phase,clear,[pixel],new(seat.X+1,seat.Y)),
                    "popup, application and opaque room clicks share one clipped boundary");
            }
        }

        private static void CheckRoomDrag()
        {
            var floor=new DesktopArea(new(-1920,-90,1920,1020),1.25);
            var plan=new ActivityPlan();
            int notices=0;
            void Changed(ActivityPlan current) {if(current==plan)notices++;}
            DesktopActivities.HomeMoved+=Changed;
            try
            {
                foreach(int percent in new[]{65,100,180})
                foreach(int side in new[]{-1,1})
                {
                    plan.SetHome(side,true);
                    plan.SetHomeOffset(null);
                    plan.SetAppearance(percent,false);
                    var host=HomeLayout.Place(plan,floor);
                    var grab=HomeRoom.Seat(host,2);
                    int count=notices;
                    var drag=new HomeDrag();
                    drag.Begin(plan,floor,host,grab);
                    drag.Move(plan,floor,host,new(grab.X+1,grab.Y-1));
                    Check(drag.Pressed && !plan.HomeOffset.HasValue && notices==count,
                        "a click with one pixel of jitter keeps the chosen corner");
                    double dx=side<0 ? 87 : -87;
                    var target=new Point(grab.X+dx,grab.Y-139);
                    drag.Move(plan,floor,host,target);
                    var moved=HomeLayout.Place(plan,floor);
                    Check(moved.Left==host.Left+dx && moved.Top==host.Top-139 && notices==count+1 &&
                        HomeRoom.Seat(moved,2)==target,$"drag keeps the same grabbed seat at {percent}%");
                    foreach(var end in new[]{new Point(0,0),new Point(1,0),new Point(0,1),new Point(1,1)})
                    {
                        drag.Move(plan,floor,moved,new(end.X==0 ? -9000 : 9000,end.Y==0 ? -9000 : 9000));
                        moved=HomeLayout.Place(plan,floor);
                        Check(plan.HomeOffset==end && floor.Work.Contains(moved) && notices==count+1,
                            "drag clamps to both edges even on a negative-origin display");
                    }
                    drag.End();
                    drag.Move(plan,floor,moved,grab);
                    plan.SetHome(side,false);
                    Check(HomeLayout.Place(plan,floor).IsEmpty && plan.HomeOffset==new Point(1,1),
                        "release and hide preserve the session position");
                    plan.SetHome(side,true);
                    Check(HomeLayout.Place(plan,floor)==moved,"show restores the chosen position");
                    drag.Begin(plan,floor,moved,HomeRoom.Seat(moved,1));
                    plan.SetHomeOffset(null);
                    drag.Move(plan,floor,moved,grab);
                    Check(!drag.Pressed && !plan.HomeOffset.HasValue && HomeLayout.Place(plan,floor)==host,
                        "choosing a corner cancels an older grip and resets free placement");
                }
                plan.SetAppearance(100,false);
                var tight=new DesktopArea(new(0,0,336,620),1);
                var house=HomeLayout.Place(plan,tight);
                var grip=new HomeDrag();
                grip.Begin(plan,tight,house,HomeRoom.Seat(house,2));
                grip.Move(plan,tight,house,new(-900,60));
                Check(plan.HomeOffset==new Point(1,0) && HomeLayout.Place(plan,tight)==new Rect(0,0,336,360),
                    "an exact-fit axis remains finite while the other axis moves");
                grip.Move(plan,floor,HomeLayout.Place(plan,floor),new(-1400,520));
                Check(!grip.Pressed && plan.HomeOffset==new Point(1,0) && new ActivityPlan().HomeOffset==null,
                    "a display change drops capture and a new session starts at its default corner");
            }
            finally {DesktopActivities.HomeMoved-=Changed;}
        }

        private static void CheckDisplaySizing()
        {
            var plan=new ActivityPlan();
            plan.SetHome(1,true);
            // Foot positions on the three decks of the maple shelter at 336 by 360.
            (int X,int Y)[] seats=[(98,326),(226,326),(118,222),(228,222),(96,118),(218,118)];
            Check(seats.Length==HomeRoom.Seats,"one reference anchor per shelter seat");
            foreach(var (w,h,dpi,scale,width,height,inset) in new[]{
                (1280,720,1d,.75,252,270,8), (1920,1080,1d,1d,336,360,10),
                (1920,1215,1d,1.25,420,450,13), (1440,2560,1d,1.25,420,450,13),
                (2560,1440,1.25,1d,420,450,13), (3840,2160,1.5,1.25,630,675,19),
                (3840,2160,2d,1d,672,720,20), (3840,2160,1d,2d,672,720,20),
                (7680,4320,1d,2.5,840,900,25)})
            {
                var full=new Rect(-w,-100,w,h);
                var work=new Rect(-w,-100,w,h-90);
                var floor=new DesktopArea(work,dpi,Monitor:full);
                var peer=new Corridor(new(38,work,work.Bottom-80),work.Left,work.Right,15,dpi) {Monitor=full};
                var display=new HomeDisplay();
                var host=HomeLayout.Place(plan,display.Choose([floor,peer.FloorArea,peer.FloorArea],1));
                Check(peer.FloorArea==floor && floor.DisplayScale==scale &&
                    host==new Rect(-width-inset,work.Bottom-height,width,height) &&
                    HomeRoom.Bounds(plan,peer.FloorArea)==host,
                    $"room on {w}x{h} at {dpi}x keeps the full monitor for every peer");
                for(int seat=0;seat<seats.Length;seat++)
                {
                    var (x,y)=seats[seat];
                    Check(HomeRoom.Seat(host,seat)==new Point(host.Left+x*width/336d,host.Top+y*height/360d),
                        $"shelter seat {seat} aligns with its deck at {w}x{h}, {dpi}x");
                }
            }
            var primary=new DesktopArea(new(0,0,1920,1040),1,Monitor:new(0,0,1920,1080));
            var taskbar=primary with {Work=new(0,0,1920,900)};
            var resized=new DesktopArea(new(0,0,3840,2080),1,Monitor:new(0,0,3840,2160));
            var zoomed=resized with {Dpi=1.5};
            var adjacent=new DesktopArea(new(3840,0,1280,680),1,Monitor:new(3840,0,1280,720));
            var selection=new HomeDisplay();
            Check(selection.Choose([primary],1)==primary && selection.Choose([taskbar],1.01)==taskbar &&
                taskbar.DisplayScale==1 && selection.Choose([resized],1.02)==resized &&
                selection.Choose([zoomed],1.03)==zoomed &&
                HomeLayout.Place(plan,zoomed)==new Rect(3191,1405,630,675),
                "taskbar, resolution and DPI changes on one display have no crossing delay");
            Check(selection.Choose([adjacent],1.04)==zoomed && selection.Choose([adjacent],1.30)==adjacent &&
                HomeLayout.Place(plan,adjacent)==new Rect(4860,410,252,270) &&
                HomeRoom.Bounds(plan,zoomed).IsEmpty,
                "adjoining monitors keep crossing debounce then replace both room and anchors");
            Check(new DesktopArea(zoomed.Work,zoomed.Dpi).DisplayScale==1,
                "a missing full-monitor measurement preserves the original scale");
        }

        private static void CheckRoomMask()
        {
            var plan=new ActivityPlan();
            Check(Cottage.Width*2==HomeRoom.Width && Cottage.Height*2==HomeRoom.Height &&
                Cottage.Pixels.Length==Cottage.Width*Cottage.Height*4,
                "the shared room artwork exactly matches the native pixel scale");
#if WINDOWS
            var art=new PixelHome();
            Check(!art.IsHitTestVisible && !art.Focusable && art.Width==HomeRoom.Width &&
                art.Height==HomeRoom.Height && art.Source is System.Windows.Media.Imaging.BitmapSource bitmap &&
                bitmap.IsFrozen && bitmap.PixelWidth==Cottage.Width && bitmap.PixelHeight==Cottage.Height,
                "the house HWND handles input while the art itself stays decorative");
            var frames=new System.Windows.Media.ImageSource[4];
            for(int phase=0;phase<4;phase++)
            {
                art.ShowPhase(phase);
                frames[phase]=art.Source;
                art.ShowPhase(phase);
                Check(art.Phase==phase && ReferenceEquals(frames[phase],art.Source) &&
                    (phase==0 || !ReferenceEquals(frames[phase-1],art.Source)),
                    "the room changes its frozen bitmap only at a phase change");
            }
            art.ShowPhase(0);
            Check(ReferenceEquals(frames[0],art.Source),"night reuses the original frozen bitmap");
#endif
            foreach(double scale in new[]{1,1.25,1.5,2})
            foreach(int side in new[]{-1,1})
            {
                var floor=new DesktopArea(new(-1800,-150,1800,1100),scale);
                plan.SetHome(side,true);
                var room=HomeLayout.Place(plan,floor);
                for(int seat=0;seat<HomeRoom.Seats;seat++)
                {
                    var p=HomeRoom.Seat(room,seat);
                    int u=(int)Math.Round((p.X-room.Left)*Cottage.Width/room.Width);
                    int v=(int)Math.Round((p.Y-room.Top)*Cottage.Height/room.Height);
                    var anchor=HomeRoom.Anchor(seat);
                    if(2*u!=anchor.X || 2*v!=anchor.Y || Cottage.Pixels[(v*Cottage.Width+u)*4+3]!=255)
                        throw new InvalidOperationException("Room seat is off the rendered seat pixel");
                    var body=new Rect(p.X-37*scale,p.Y-70*scale,74*scale,82*scale);
                    var ordinary=new CoverWindow(5,50,new(body.Left,body.Top,body.Width/2,body.Height));
                    var adjacent=new CoverWindow(6,60,new(p.X,body.Top,body.Width/2,body.Height),Ordinary:false);
                    var full=ordinary with {Maximized=true,Monitor=floor.Work};
                    var passage=new WindowPassage();
                    var half=HomeLayout.Covers([ordinary],[]);
                    var halfMask=passage.Update([ordinary],0,body,behindWithoutExit:false,indoorCuts:half);
                    var inside=new Point(p.X-1,p.Y);
                    Check(room.Contains(body) && passage.OverlapsBody && !passage.CoversBody &&
                        passage.PartialCover==0 && GameMask.PassThrough(halfMask,inside,false) &&
                        !GameMask.PassThrough(halfMask,p,false) && passage.MenuCuts.Length==0 &&
                        ReferenceEquals(half,HomeLayout.Covers([ordinary],half)),
                        $"indoor seat {seat} at {scale}x on side {side} clips only the covered pixels and input");
                    var all=HomeLayout.Covers([ordinary,adjacent],half);
                    var mask=passage.Update([ordinary,adjacent],0,body,held:true,indoorCuts:all);
                    Check(passage.CoversBody && GameMask.PassThrough(mask,p,false) &&
                        !GameMask.PassThrough(mask,p,true) && !HomeLayout.SeatClear(body,[ordinary],true) &&
                        GameMask.Covers(HomeLayout.Covers([full],all),p),
                        "adjacent app and utility windows hide the room and occupant together");
                    var outside=passage.Update([ordinary,adjacent],0,body,behindWithoutExit:false);
                    Check(!passage.CoversBody && outside.Length==0 &&
                        GameMask.Covers(passage.Update([full],0,body,behindWithoutExit:false),p),
                        "leaving the room restores normal passing without weakening full-display protection");
                }
            }
            var seatBox=new Rect(100,200,70,80);
            var edge=new CoverWindow(16,160,new(170,200,15,80),Ordinary:false);
            Check(HomeLayout.SeatClear(seatBox,[edge],true) &&
                !HomeLayout.SeatClear(seatBox,[edge with {Bounds=new(169,200,15,80)}],true) &&
                !HomeLayout.SeatClear(seatBox,[],false) && !HomeLayout.SeatClear(Rect.Empty,[],true),
                "one pixel of overlap or an incomplete inventory prevents dropping into a seat");
            foreach(var required in new[]{edge with {Game=true},edge with {Excluded=true},
                edge with {Maximized=true,Monitor=seatBox}})
            {
                var window=required with {Bounds=seatBox};
                var passage=new WindowPassage();
                passage.Update([window],0,seatBox,indoorCuts:HomeLayout.Covers([window],[]));
                Check(passage.CoversBody && GameMask.Covers(passage.MenuCuts,new(110,210)),
                    "room occupancy keeps game, selected, excluded and full-monitor menu protections");
            }
        }
    }
}
