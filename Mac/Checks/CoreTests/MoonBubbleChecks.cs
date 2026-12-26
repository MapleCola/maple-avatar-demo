using System.Windows;

namespace Avatar;

internal static partial class Checks
{
    // Test the rendered pixels and the same core layout/hit path used by the Mac host.
    // Generated shapes are fixtures only. No image library, profile or native panel is used.
    private static void CheckMoonBubble()
    {
        static void Require(bool ok,string what)
        {
            if(!ok)throw new InvalidOperationException("Moon bubble: "+what);
        }
        static Frame Fixture(bool pose)
        {
            var pixels=new byte[300*300*4];
            for(int y=pose?128:118;y<(pose?200:182);y++)
            for(int x=pose?139:118;x<(pose?161:182);x++)
            {
                if(pose && x>=146 && x<152 && y>=155 && y<163)continue;
                int p=(y*300+x)*4;
                pixels[p+(pose?2:1)]=255;
                pixels[p+3]=255;
            }
            return new Frame(System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
                System.Windows.Media.PixelFormats.Pbgra32,null,pixels,1200))
                {Art=pose?7:5,Expression=pose?6:0};
        }

        var body=Fixture(true);
        var flight=Fixture(false); // A05, square with a distinctive green fill.
        var image=DreamBubble.Compose(body,flight,5,true);
        Require(image!=body && image.Body==body && image.DreamArt==5,"valid sleeping pose must show flight");
        var b=image.BubbleBounds;
        Require(b.X>=0 && b.Y>=0 && b.X+b.Width<=300 && b.Y+b.Height<=body.Bounds.Y,
            "dream, including its trail, must clear the head and fit the sheet");
        var before=new byte[360000];
        var after=new byte[360000];
        body.Image.CopyPixels(before,1200,0);
        image.Image.CopyPixels(after,1200,0);
        int lo=300,hi=-1,top=300,bottom=-1,artLo=300,artHi=-1,artTop=300,artBottom=-1;
        int artCount=0,artX=-1,artY=-1;
        for(int y=0;y<300;y++)for(int x=0;x<300;x++)
        {
            int p=(300*y+x)*4;
            if(BitConverter.ToInt32(before,p)==BitConverter.ToInt32(after,p))continue;
            Require(x>=b.X && y>=b.Y && x<b.X+b.Width && y<b.Y+b.Height && after[p+3]!=0,
                "composition changed the body or drew outside the advertised bubble");
            lo=Math.Min(lo,x);hi=Math.Max(hi,x);top=Math.Min(top,y);bottom=Math.Max(bottom,y);
            if(after[p+1]<220 || after[p]>30 || after[p+2]>30)continue;
            artCount++;artX=x;artY=y;
            artLo=Math.Min(artLo,x);artHi=Math.Max(artHi,x);
            artTop=Math.Min(artTop,y);artBottom=Math.Max(artBottom,y);
        }
        Require(artCount>0,"opaque action pixels must actually survive composition");

        // The left display has a negative origin and different logical height.
        // Put it first so its inclusive maximum cannot claim the neighbouring pixel.
        var saved=WindowsSource.Live;
        DesktopArea left,main;
        try
        {
            var screens=new WindowsSource();
            Require(screens.Sync(new double[] {
                0,0,2,0,0,0,0,0,
                -1404,-96,1404,830,-1440,-120,1440,900,
                0,23,1920,1008,0,0,1920,1080,
                0,17,23,1
            }) && screens.HasWindowInventory,"two-display snapshot rejected");
            left=screens.At(new Point(-.01,375)) ?? throw new InvalidOperationException("missing left display");
            main=screens.At(new Point(0,375)) ?? throw new InvalidOperationException("missing main display");
            Require(left.DisplayId==17 && main.DisplayId==23,"shared display seam assigned incorrectly");
        }
        finally {WindowsSource.Live=saved;}

        const int size=80;
        int cases=0,indoor=0,fallbacks=0;
        var pixel=new int[1];
        foreach(var screen in new[]{left,main})
        foreach(bool right in new[]{false,true})
        {
            var work=screen.Work;
            string context=$"display={screen.DisplayId}, size={size}, right={right}";
            var path=WalkTrack.Place(screen,Frame.Union(new[]{body}),0,out _,solo:true,size:size);
            double scale=path.Scale;
            Require(Math.Abs(scale-(screen.DisplayId==17?1.5:2)*size/100d)<1e-8,context+" display scale");
            var floor=new Ground(0,work.Left,work.Right,work.Bottom,1);
            WalkResult At(double x,double y)=>new(path,new Performance(x,0,new Pose(0,right,0),body),
                new TransitPoint(floor,x,y,TravelMode.Walking,0),false,true);
            var at=At(work.Left+work.Width/2+.27,work.Bottom);
            SpriteLayout Draw(WalkResult r,Frame picture,ScreenBlock block=default,Rect? front=null)=>
                SpriteLayout.Plan(screen,r,body,picture,useBottomReserve:false,block:block,foreground:front);
            var plain=Draw(at,body);
            var shown=Draw(at,image);
            var priority=default(BubbleOrder).Next(shown,scale,right,0,3,false);
            Require(priority.Dream && !priority.Hand && priority.Since==3 &&
                priority.Next(shown,scale,right,0,4,true).Since==3 &&
                priority.Next(shown,scale,right,0,4,false).Since==4 &&
                priority.Next(shown,scale,right,0,2,true).Since==2 &&
                (priority with {Dream=false}).Next(shown,scale,right,0,4,true).Since==4 &&
                priority.Next(plain,scale,right,0,4,true)==default,
                context+" stale bubble start after hide, subject change or clock reset");
            Require(SpriteLayout.DreamSite(work,body,plain.Center,plain.ContactY,scale,right)==image.Bubble,
                context+" roomy display did not choose the largest cloud");
            // The Mac host retains ordinary four-point foot padding in the Dock strip.
            // Only the bubble must fit Work. The host must fit Monitor with the same bottom.
            Require(shown.Decorated && shown.Image==image && shown.Ink==plain.Ink &&
                shown.Center==plain.Center && shown.ContactY==plain.ContactY && shown.Seated &&
                shown.Box.Bottom==plain.Box.Bottom && screen.Monitor.Contains(shown.Box),
                context+" clipped or displaced the visible pose");
            Point Project(double x,double y)=>new(shown.Center+(right?150-x:x-150)*scale,
                shown.ContactY+(y-200)*scale);
            var corner=Project(right?b.X+b.Width:b.X,b.Y);
            var far=Project(right?b.X:b.X+b.Width,b.Y+b.Height);
            var bubble=shown.DecorationPixels(scale,right);
            // Compare independently projected endpoints before probing an exact tangent.
            // Only this comparison tolerates subpixel rounding. The hit tests stay strict.
            const double tolerance=2e-9;
            Require(Math.Abs(bubble.Left-corner.X)<tolerance && Math.Abs(bubble.Top-corner.Y)<tolerance &&
                Math.Abs(bubble.Right-far.X)<tolerance && Math.Abs(bubble.Bottom-far.Y)<tolerance,
                context+" projected decoration drifted from the sheet");
            Require(shown.Box.Contains(bubble) && work.Contains(bubble),context+" clipped the projected bubble");
            var stamp=Project(artX+.5,artY+.5);
            bool Hit(Point point)=>DirectDrag.Hits(shown,point,scale,right,pixel);
            Require(shown.OverDecoration(stamp) && !Hit(stamp) && !Hit(Project(149.5,158.5)) &&
                Hit(Project(143.5,183.5)),context+" decoration, alpha hole or solid body hit");
            Require(!DirectDrag.VisibleBody(shown,scale,right,new[]{shown.Ink}) &&
                DirectDrag.VisibleBody(shown,scale,right,new[]{bubble}),
                context+" only exposed body pixels can keep a tap active");
            var edge=new Rect(bubble.Right,bubble.Top,3,bubble.Height);
            var overlap=new Rect(bubble.Right-1,bubble.Top,3,bubble.Height);
            Require(!shown.CoversPeer(edge,scale,right),context+" exact tangent masked a peer");
            Require(shown.CoversPeer(overlap,scale,right),context+" one-point overlap failed to mask a peer");
            Require(!shown.CoversPeer(plain.Ink,scale,right),context+" peer test included the body");
            // Whole-point screen coverage uses only the independent source projection.
            double outside=Math.Ceiling(far.X),row=Math.Floor((corner.Y+far.Y)/2);
            Require(!shown.CoversPeer(new Rect(outside,row,1,1),scale,right) &&
                shown.CoversPeer(new Rect(outside-1,row,1,1),scale,right),
                context+" last occupied screen column disagreed with the painted bounds");
            Require(Draw(at,image,new ScreenBlock(true,edge)).Decorated &&
                Draw(at,image,front:edge).Decorated,context+" touching a boundary hid the bubble");
            void Hidden(WalkResult r,string cause,ScreenBlock block=default,Rect? front=null,Frame? picture=null)
            {
                var bare=Draw(r,body);
                var safe=Draw(r,picture??image,block,front);
                Require(!safe.Decorated && safe.Image==body && safe.Image.DreamArt<0 &&
                    safe.Box==bare.Box && safe.Ink==bare.Ink && safe.Center==bare.Center &&
                    safe.ContactY==bare.ContactY,context+" "+cause+" left a stale dream or moved the body");
            }
            Hidden(at,"popup overlap",new ScreenBlock(true,overlap));
            Hidden(at,"unknown popup",new ScreenBlock(true,null));
            Hidden(at,"foreground overlap",front:overlap);
            Hidden(at with {AirFrame=true},"air frame");
            Hidden(at with {OnPopup=true},"popup rider");
            Hidden(at with {Foot=at.Foot with {Mode=TravelMode.Held}},"held pose");
            double first=work.Left+Math.Ceiling((right?b.X+b.Width-150:150-b.X)*scale);
            double last=work.Right-Math.Ceiling((right?150-b.X:b.X+b.Width-150)*scale);
            Require(Draw(At(first,work.Bottom),image).Decorated && Draw(At(last,work.Bottom),image).Decorated,
                context+" last whole pixel on the current display");
            Hidden(At(first-1,work.Bottom),"left edge");
            Hidden(At(last+1,work.Bottom),"right edge");
            Hidden(At(at.Action.Center,work.Top+path.AnchorY),"top edge");
            // An already painted oversize frame must be withdrawn. A fresh layout may
            // recover in the smaller cloud or at a side, without borrowing monitor space.
            void Recover(WalkResult r,bool side)
            {
                var bare=Draw(r,body);
                var site=SpriteLayout.DreamSite(work,body,bare.Center,bare.ContactY,scale,right)
                    ?? throw new InvalidOperationException(context+" missed an available fallback");
                var scene=DreamBubble.Compose(body,flight,5,true,site);
                var visible=Draw(r,scene);
                var sb=scene.BubbleBounds;
                var bounds=new Rect(visible.Center+(right?150-sb.X-sb.Width:sb.X-150)*scale,
                    visible.ContactY+(sb.Y-200)*scale,sb.Width*scale,sb.Height*scale);
                var probe=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
                Require(site!=image.Bubble && (site.Side!=0)==side && visible.Decorated &&
                    visible.Ink==bare.Ink && visible.Center==bare.Center && visible.ContactY==bare.ContactY &&
                    screen.Monitor.Contains(visible.Box) && work.Contains(bounds) && visible.Box.Contains(bounds) &&
                    visible.OverDecoration(probe) && !DirectDrag.Hits(visible,probe,scale,right,pixel),
                    context+" unsafe fallback at "+site);
                Hidden(r,"protected fallback",front:new Rect(probe.X,probe.Y,1,1),picture:scene);
                fallbacks++;
            }
            Recover(At(first-1,work.Bottom),false);
            Recover(At(last+1,work.Bottom),false);
            Recover(At(work.Left+path.Width/2,work.Bottom),true);
            Recover(At(work.Right-path.Width/2,work.Bottom),true);
            Recover(At(at.Action.Center,work.Top+path.AnchorY),true);
            Require(SpriteLayout.DreamSite(plain.Ink,body,plain.Center,plain.ContactY,scale,right)==null,
                context+" a display with room only for the body must omit the dream");
            Require(Draw(at,image)==shown,context+" safe return failed to restore the same pose and dream");

            // The fixed 145% setting belongs to the shelter. The seated actor stays at 80%.
            foreach(int wall in new[]{-1,1})
            {
                var room=HomeRoom.Frame(screen,wall,145);
                Require(!room.IsEmpty && work.Contains(room),context+" shelter outside work area");
                for(int seat=0;seat<HomeRoom.Seats;seat++)
                {
                    var anchor=HomeRoom.Seat(room,seat);
                    var bench=At(anchor.X,anchor.Y);
                    var seated=Draw(bench,body);
                    var ordinarySite=SpriteLayout.Beside(room,seat,body,seated.Center,seated.ContactY,scale,right);
                    var site=SpriteLayout.Beside(room,seat,body,seated.Center,seated.ContactY,scale,right,dream:true)
                        ?? throw new InvalidOperationException(context+" no side bubble at seat "+seat);
                    var scene=DreamBubble.Compose(body,flight,5,true,site);
                    var beside=Draw(bench,scene);
                    string where=context+$" wall={wall}, seat={seat}";
                    Require(ordinarySite.HasValue && site.Diameter>ordinarySite.Value.Diameter,
                        where+" dream did not expand into spare side space");
                    Require(beside.Decorated && beside.Image==scene && beside.Ink==seated.Ink &&
                        beside.Center==seated.Center && beside.ContactY==seated.ContactY,where+" moved the seat");
                    var side=scene.BubbleBounds;
                    var bounds=new Rect(beside.Center+(right?150-side.X-side.Width:side.X-150)*scale,
                        beside.ContactY+(side.Y-200)*scale,side.Width*scale,side.Height*scale);
                    var probe=new Point(bounds.Left+bounds.Width/2,bounds.Top+bounds.Height/2);
                    Require(room.Contains(bounds) && beside.Box.Contains(bounds) && ((seat&1)==0 ?
                        bounds.Right<=seated.Ink.Left : bounds.Left>=seated.Ink.Right),where+" clipped side");
                    scene.Image.CopyPixels(new System.Windows.Int32Rect(site.X,site.Y,1,1),pixel,4,0);
                    Require(pixel[0]==unchecked((int)0xff00ff00) && beside.OverDecoration(probe) &&
                        !DirectDrag.Hits(beside,probe,scale,right,pixel),
                        where+" side bubble captured a click");
                    for(int peer=0;peer<HomeRoom.Seats;peer++)
                    {
                        if(peer==seat)continue;
                        var other=HomeRoom.Seat(room,peer);
                        Require(!beside.CoversPeer(Draw(At(other.X,other.Y),body).Ink,scale,right),
                            where+" covers neighbouring seat "+peer);
                    }
                    Hidden(bench,"protected side bubble",front:new Rect(probe.X,probe.Y,1,1),picture:scene);
                    indoor++;
                }
            }
            cases++;
        }
        Check(cases==4 && indoor==48 && fallbacks==20,
            "80% walkers and the 145% shelter preserve body clicks, masks and seams on two displays, "+
            $"including {fallbacks} safe edge fallbacks and {indoor} mirrored and wall-dependent seat layouts");
        // Measure painted pixels independently of BubbleSite.Bounds and the declared diameter.
        Check(hi-lo+1>57 && bottom-top+1>56 && artHi-artLo+1>32 &&
            artBottom-artTop+1>30 && artCount>32*30 && artCount==(artHi-artLo+1)*(artBottom-artTop+1),
            $"painted dream {hi-lo+1}x{bottom-top+1} and inset {artHi-artLo+1}x{artBottom-artTop+1} "+
            $"({artCount} opaque action pixels) must exceed the old 57x56 and 32x30 limits");
        MoonBubbleOrder();
        MoonBubbleSurface();
    }

    private static void MoonBubbleOrder()
    {
        // In a chain, only adjacent candidates intersect. With equal start
        // times the even lanes survive. Covering either the first or a
        // middle candidate should free the next slot, in every callback order.
        int[] order=[0,1,2,3,4,5];
        var chain=order.Select(i=>new BubbleOrder(new Rect(40*i,0,60,50),2,i,true,false)).ToArray();
        int tested=0;
        void Visit(int index)
        {
            if(index<6)
            {
                for(int j=index;j<6;j++)
                {
                    (order[index],order[j])=(order[j],order[index]);
                    Visit(index+1);
                    (order[index],order[j])=(order[j],order[index]);
                }
                return;
            }
            Span<BubbleOrder> peers=stackalloc BubbleOrder[5];
            Span<Rect> bodies=stackalloc Rect[6];
            for(int scenario=0;scenario<7;scenario++)
            {
                bodies.Clear();
                if(scenario==1)bodies[5]=new Rect(10,4,1,1);
                if(scenario==2)bodies[4]=new Rect(101,4,18,1);
                if(scenario==3)bodies[2]=new Rect(101,4,18,1);
                for(int i=0;i<6;i++)
                    chain[i]=chain[i] with {Since=scenario==4 ? 6-i:2,
                        Hand=scenario==5 && i==1,Dream=scenario==5 ? i!=1:scenario!=6 || i>1};
                int expected=scenario switch {
                    0 or 3=>0b010101, 1 or 4 or 5=>0b101010,
                    2=>0b101001, _=>0b101011
                };
                // The Mac array, reverse WPF window list and callback order
                // are not interchangeable. Vary them independently.
                for(int scan=0;scan<3;scan++)
                {
                    int visible=63;
                    foreach(int lane in order)
                    {
                        int n=0;
                        for(int k=0;k<6;k++)
                        {
                            int peer=scan switch {0=>k,1=>5-k,_=>order[k]};
                            if(lane!=peer && (visible&(1<<peer))!=0)peers[n++]=chain[peer];
                        }
                        if(scenario==1 && lane==0 || scenario==2 && lane==2 || chain[lane].YieldsTo(peers[..n],bodies))
                            visible&=~(1<<lane);
                    }
                    if(visible!=expected)
                        throw new Exception($"dream order changed with callbacks {string.Join(',',order)} case={scenario} scan={scan} mask={visible}");
                    tested++;
                }
            }
        }
        Visit(0);
        var first=chain[0] with {Dream=true};
        var follower=chain[1] with {Dream=true};
        var hand=follower with {Since=3,Hand=true,Dream=false};
        Check(tested==720*7*3 && !first.YieldsTo([follower],[]) &&
            first.YieldsTo([follower with {Since=1}],[]) &&
            !first.YieldsTo([follower with {Since=2.01,Dream=false}],[]) &&
            first.YieldsTo([follower with {Dream=false}],[]) && first.YieldsTo([hand],[]) &&
            !hand.YieldsTo([first],[]) && !follower.YieldsTo([first with {Bounds=new Rect(0,0,40,50)}],[]),
            "six overlapping proposals respect all 720 callback orders, three peer scans and seven age, body and gesture combinations");
    }

    // The managed surface publishes the same local coordinates that the
    // native panel uses to report masks. This test does not open a panel.
    private static void MoonBubbleSurface()
    {
        const int lane=0;
        var saved=WindowsSource.Live;
        var source=new WindowsSource();
        var space=new MeetingSpace(new Random(47));
        var rest=new RestFrames(new Library());
        var pet=new Walker(lane,space,new GreetingFrames(rest),()=>{},new Random(74)){SizePercent=80};
        space.Attach(pet);
        var body=new Slot(Motion.All[0],0);
        body.Frame=Sample.Make(body);
        var window=new WalkWindow(Enumerable.Repeat(body.Frame,7).ToArray(),lane,new Scene(source));
        window.Bind(pet);
        window.Bind(rest,rest.SetActive);
        window.BindFlight(rest.MotionFrames(6)[0],_=>{});
        window.Show();
        try
        {
            if(!source.Sync([0,0,1,0,0,0,0,0,-1920,-42,1920,995,-1920,-42,1920,1080]))
                throw new Exception("managed dream surface rejected the negative-origin display");
            foreach(var slot in new[]{rest.Seat,rest.Expressions[1]}.Concat(rest.MotionFrames(5)))
                rest.Store(slot,Sample.Make(slot));
            space.Plan.Automatic=true;
            space.Plan.SetHome(1,false);
            space.Plan.Choose(DayMode.Rest,null,0);
            const int thoughts=WalkPacket.Tickets+MeetingSpace.MaxPets;
            var packet=new double[thoughts+MeetingSpace.MaxPets];
            int k=WalkPacket.Body(lane),ink=WalkPacket.Ink(lane);
            var next=new GroupRestChecks.Room(1).Pets[0];
            for(int tick=1;tick<=800;tick++)
            {
                double now=tick*.025;
                Array.Clear(packet);
                window.Tick(now,packet.AsSpan(k,24));
                if(packet[k]<=0)continue;
                window.WriteCover(packet);
                if(window.VisibleDream(pet,now,[]) is not {} picture)continue;
                double scale=packet[k+3];
                var cloud=SpriteLayout.Pixels(picture.BubbleBounds,packet[k+1],packet[k+2],scale,packet[k+4]!=0);
                double x=cloud.Left+cloud.Width/2-packet[k+5];
                double y=cloud.Top+cloud.Height/2-packet[k+6];
                double ix=packet[ink]+packet[ink+2]/2-packet[k+5];
                double iy=packet[ink+1]+packet[ink+3]/2-packet[k+6];
                bool Visible(params double[] mask)=>window.VisibleDream(pet,now,mask)==picture;
                var bodyArea=new Rect(packet[ink],packet[ink+1],packet[ink+2],packet[ink+3]);
                var clear=(from dx in new[]{0d,packet[k+7]-1}
                    from dy in new[]{0d,packet[k+8]-1}
                    let pixel=new Rect(packet[k+5]+dx,packet[k+6]+dy,1,1)
                    where !pixel.IntersectsWith(cloud) && !pixel.IntersectsWith(bodyArea)
                    select new double[]{dx,dy,1,1}).First();
                var limit=Enumerable.Repeat(clear,64).SelectMany(c=>c).ToArray();
                if(picture.DreamArt!=5 || !pet.RestSleeping || packet[thoughts+lane]!=1 ||
                   !Visible() || !Visible(clear) || !Visible(limit) || Visible([..limit,..clear]) ||
                   window.VisibleDream(next,now,[])!=null || window.VisibleDream(pet,now-.025,[])!=null ||
                   Visible(x,y,1,1) || Visible(ix,iy,1,1) || Visible([..clear,x,y,1,1]) || Visible(x,y,1) ||
                   Visible(-1,0,1,1) || Visible(0,0,double.NaN,1) || Visible(0,0,0,1) ||
                   Visible(0,0,packet[k+7]+1,packet[k+8]))
                    throw new Exception("a misaddressed, malformed or masked dream frame was accepted");
                window.WithdrawBubble(packet);
                Check(!Visible() && packet[WalkPacket.Inspect(lane)+2]<0 && packet[thoughts+lane]==0,
                    "final Mac core masks reject cloud-only and body-only cover and withdrawn or stale frames");
                return;
            }
            throw new Exception("no dream reached the managed mask path");
        }
        finally
        {
            window.Close();
            space.Detach(pet);
            WindowsSource.Live=saved;
        }
    }
}
