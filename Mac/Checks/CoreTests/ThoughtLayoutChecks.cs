using System.Windows;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static class ThoughtLayoutChecks
{
    private static void Check(bool ok,string message)=>Checks.Check(ok,"thought layout "+message);

    // A narrow, asymmetric body with a transparent hole inside its bounds.
    private static Frame Body()
    {
        var raw=new byte[300*300*4];
        for(int y=118;y<203;y++)
        for(int x=133;x<175;x++)
            if(x!=151 || y!=150)raw[4*(300*y+x)+3]=255;
        return new Frame(new BitmapSource(raw)){Art=0,Expression=2};
    }

    private static Point PointAt(double center,double contact,double scale,bool right,int x,int y) =>
        new(center+(right ? 149.5-x : x-149.5)*scale,contact+(y-199.5)*scale);

    private static WalkResult Still(DesktopArea area,Frame body,int size,bool right,bool seated)
    {
        var path=WalkTrack.Place(area,Frame.Union([body]),0,out _,true,size);
        var route=Corridor.For(area,path,false);
        var ground=Ground.Of(route);
        return new(path,new Performance(route.Center,0,new Pose(0,right,0),body,seated),
            new TransitPoint(ground,route.Center,ground.Y,TravelMode.Walking,0),false,seated);
    }

    public static void Run()
    {
        var body=Body();
        var thought=DreamBubble.Compose(body,body,0,false);
        var dream=DreamBubble.Compose(body,body,4,true);
        var pixel=new int[1];
        int cases=0;
        foreach(double dpi in new[]{1,1.25,2})
        foreach(int size in new[]{50,85,100,150})
        foreach(bool right in new[]{false,true})
        foreach(bool seated in new[]{false,true})
        foreach(bool reserve in new[]{false,true})
        foreach(var art in new[]{thought,dream})
        {
            var area=new DesktopArea(new Rect(-3600,-1720,3100,1512),dpi,Monitor:new Rect(-3600,-1720,3100,1620));
            var result=Still(area,body,size,right,seated);
            var plain=SpriteLayout.Plan(area,result,body,body,reserve);
            var draw=SpriteLayout.Plan(area,result,body,art,reserve);
            double scale=result.Path.Scale;
            var offset=draw.Origin(draw.Box,scale,dpi);
            if(draw.Image!=art || !draw.Decorated || draw.Ink!=plain.Ink ||
                draw.ContactY!=plain.ContactY || draw.Center!=plain.Center ||
                draw.Seated!=plain.Seated || draw.OverBottom!=plain.OverBottom ||
                !area.Monitor.Contains(draw.Box) || !draw.Box.Contains(plain.Box) ||
                draw.Box.Top>=plain.Box.Top ||
                Math.Abs(draw.Box.X+offset.X*dpi+150*scale-plain.Center)>1e-7 ||
                Math.Abs(draw.Box.Y+offset.Y*dpi+200*scale-plain.ContactY)>1e-7)
                throw new Exception($"decoration moved pose dpi={dpi} size={size} right={right} seat={seated} reserve={reserve}");
            Point At(int x,int y)=>PointAt(draw.Center,draw.ContactY,scale,right,x,y);
            bool Hit(Point p)=>DirectDrag.Hits(draw,p,scale,right,pixel);
            var cloud=At(art.Bubble.X,art.Bubble.Y);
            if(!draw.OverDecoration(cloud) || Hit(cloud) || Hit(At(151,150)) ||
                !Hit(At(140,155)) || draw.OverDecoration(At(140,155)))
                throw new Exception("a bubble or a transparent body pixel changed pointer capture");
            cases++;
        }
        Check(cases==192,"192 size, direction, seated, monitor and Dock combinations preserve the body and its alpha");
        Boundaries(body,thought);
        SixSeats(true);
        SixSeats(false);
        Surface(body);
        Placement(body);
    }

    private static void SixSeats(bool sample)
    {
        int count=0;
        var sizes=new Dictionary<(int height,int percent),List<double>>();
        foreach(int pose in new[]{7,4})
        {
            var bodies=Enumerable.Range(0,HomeRoom.Seats).Select(i=>{
                if(!sample)
                {
                    // A solid oversized silhouette forces the normal portrait
                    // crop to use every possible pixel near the timber post.
                    var pixels=new byte[360000];
                    for(int y=80;y<240;y++)for(int x=80;x<220;x++)pixels[4*(300*y+x)+3]=255;
                    return IndoorPortrait.Fit(new Frame(new BitmapSource(pixels)){Art=pose});
                }
                var slot=new Slot(Motion.All[pose],0);
                slot.Frame=Sample.Make(slot,i);
                return IndoorPortrait.Fit(slot.Frame);
            }).ToArray();
            foreach(var (dpi,height,offset) in new[]{(1.0,810,0.0),(1.0,1080,1.0),(1.25,1350,.5),(2.0,4320,1.0)})
            for(int percent=65;percent<=180;percent+=5)
            foreach(bool right in new[]{false,true})
            {
                var monitor=new Rect(-2*height,-height,2*height,height);
                var area=new DesktopArea(monitor,dpi,Monitor:monitor);
                var plan=new ActivityPlan();
                plan.SetAppearance(percent,false);
                plan.SetHomeOffset(new Point(offset,1-offset));
                var room=HomeRoom.Bounds(plan,area);
                double unit=HomeRoom.Unit(room);
                if(!sizes.TryGetValue((height,percent),out var group))
                    sizes[(height,percent)]=group=[];
                var ink=new Rect[HomeRoom.Seats];
                var bubbles=new Rect[HomeRoom.Seats];
                for(int i=0;i<HomeRoom.Seats;i++)
                {
                    var body=bodies[i];
                    var anchor=HomeRoom.Seat(room,i);
                    double center=Math.Round(anchor.X);
                    // Match AtBench: a prone sample is wider than its chair
                    // and cannot actually be drawn at its nominal scale.
                    var bounds=body.Bounds;
                    double radius=Math.Max(150-bounds.X,bounds.X+bounds.Width-150);
                    double scale=Math.Min(IndoorPortrait.ChairScale(body,unit),
                        (HomeRoom.Radius*unit-1)/radius);
                    double contact=Math.Round(anchor.Y)+(pose==7 ? Math.Round(MotionV4.Seat*scale):0);
                    var site=SpriteLayout.Beside(room,i,body,center,contact,scale,right);
                    if(site is not {} where)
                        throw new Exception($"no side slot at seat {i} in {percent}% room, pose {pose} right {right}");
                    var b=bubbles[i]=SpriteLayout.Pixels(where.Bounds,center,contact,scale,right);
                    var person=ink[i]=SpriteLayout.Pixels(body.Bounds,center,contact,scale,right);
                    group.Add(b.Width);
                    if(b.Width!=b.Height || b.Left<room.Left+15*unit-.001 || b.Right>room.Right-15*unit+.001 ||
                       b.Top<anchor.Y-HomeRoom.Above*unit || b.Bottom>anchor.Y ||
                       !room.Contains(b) || b.Top>=person.Bottom || b.Bottom<=person.Top ||
                       (i%2==0 ? b.Right>=person.Left:b.Left<=person.Right))
                        throw new Exception($"side bubble left its row or covered seat {i} in {percent}% room");
                    if(height==1350 && percent==100)
                    {
                        var jump=new Slot(Motion.All[5],0);
                        jump.Frame=Sample.Make(jump,i);
                        var dream=DreamBubble.Compose(body,jump.Frame,jump.Motion.Id,true,where);
                        var scan=new Frame(dream.Image);
                        var raw=new byte[360000];
                        var composed=new byte[360000];
                        body.Image.CopyPixels(raw,1200,0);
                        dream.Image.CopyPixels(composed,1200,0);
                        if(scan.Bounds!=dream.Bounds || dream.DreamArt!=jump.Motion.Id || dream.Body!=body)
                            throw new Exception("a side dream changed the original pose or clipped the cloud");
                        var allowed=new Rect(where.Bounds.X,where.Bounds.Y,where.Bounds.Width,where.Bounds.Height);
                        for(int p=0;p<raw.Length;p+=4)
                            if(!raw.AsSpan(p,4).SequenceEqual(composed.AsSpan(p,4)) &&
                                !allowed.Contains(new Point(p/4%300+.5,p/4/300+.5)))
                                throw new Exception("a side dream painted outside its allocated footprint");
                    }
                    count++;
                }
                for(int i=0;i<bubbles.Length;i++)
                    for(int j=0;j<ink.Length;j++)
                        if(bubbles[i].IntersectsWith(ink[j]) || i!=j && bubbles[i].IntersectsWith(bubbles[j]))
                            throw new Exception($"seats {i} and {j} intersect, room {percent}% pose {pose}");
            }
        }
        string kind=sample ? "sample":"cropped";
        Check(count==2304,$"six {kind} bodies keep sitting and lying thoughts beside them across 24 room sizes and directions");
        Check(sizes.Count==96 && sizes.Values.All(group=>group.Count==24 && group.Max()-group.Min()<=2.000001),
            $"all {kind} postures, seats and facings in one room share the same diameter within two display pixels");
    }

    private static void Boundaries(Frame body,Frame art)
    {
        var area=new DesktopArea(new Rect(0,0,1536,920),1);
        var pose=Still(area,body,100,false,false);
        var plain=SpriteLayout.Plan(area,pose,body,body);
        var draw=SpriteLayout.Plan(area,pose,body,art);
        var cap=new ScreenBlock(true,new Rect(draw.Box.Left,draw.Box.Top,draw.Box.Width,28));
        Check(!Occlusion.For(cap,draw.Ink).BodyHit &&
            SpriteLayout.Plan(area,pose,body,art,block:cap)==plain,
            "a panel touching only the thought leaves the body visible and clickable");
        var cloud=SpriteLayout.Pixels(art.BubbleBounds,draw.Center,draw.ContactY,pose.Path.Scale,false);
        var front=new Rect(cloud.Right-1,cloud.Top,300,cloud.Height);
        Check(SpriteLayout.Plan(area,pose,body,art,foreground:front)==plain &&
            SpriteLayout.Plan(area,pose,body,art,foreground:new Rect(cloud.Right,cloud.Top,300,cloud.Height))==draw,
            "one pixel of active window hides the entire thought, a shared edge does not");
        var space=new MeetingSpace();
        var pet=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{});
        space.Attach(pet);
        foreach(var mode in new[]{DayMode.Video,DayMode.Game})
        {
            space.Plan.Choose(mode,area with {Target=5,Frame=cap.Bounds!.Value},1);
            if(SpriteLayout.Plan(area,pose,body,art,actor:pet,now:1)!=plain)
                throw new Exception("decoration crossed selected window "+mode);
            space.Plan.UpdateTarget(area with {Target=5,Frame=new Rect(0,0,350,100)});
            if(SpriteLayout.Plan(area,pose,body,art,actor:pet,now:2)!=draw)
                throw new Exception("decoration did not return after the window moved "+mode);
        }
        space.Detach(pet);
        Check(true,"a video or game touching only the thought suppresses it until the window clears");
        var passage=new WindowPassage();
        var cuts=passage.Update([new(5,17,draw.Ink,Game:true)],5,draw.Ink);
        var mask=Occlusion.For(default,draw.Ink);
        Check(passage.CoversBody && draw.PaintMask(mask,passage.CoversBody).Full &&
            !mask.BodyHit && !plain.PaintMask(mask,true).Full &&
            GameMask.PassThrough(cuts,new Point(draw.Center,draw.ContactY-30),false),
            "a game hiding only the body also masks its decoration without interrupting the walk");
        var high=pose with {Foot=pose.Foot with {Y=pose.Path.AnchorY+1}};
        var side=pose with {Action=pose.Action with {Center=area.Work.Left+26*pose.Path.Scale,
            Pose=pose.Action.Pose with {Right=true}}};
        Check(SpriteLayout.Plan(area,high,body,art)==SpriteLayout.Plan(area,high,body,body) &&
            SpriteLayout.Plan(area,side,body,art)==SpriteLayout.Plan(area,side,body,body),
            "insufficient room above or at a monitor seam removes only the bubble");
        foreach(var mode in Enum.GetValues<TravelMode>())
        {
            if(mode==TravelMode.Walking)continue;
            var moving=pose with {Foot=pose.Foot with {Mode=mode}};
            if(SpriteLayout.Plan(area,moving,body,art)!=SpriteLayout.Plan(area,moving,body,body))
                throw new Exception("thought overrode travel "+mode);
        }
        Check(!SpriteLayout.Plan(area,pose with {OnPopup=true},body,art).Decorated,
            "motion, held poses, the rail and rising panels take precedence");

        // Defend the input path even against an accidental opaque pixel
        // in a future compositor. Body alpha, not the painted layer, wins.
        var bytes=new byte[360000];
        art.Image.CopyPixels(bytes,1200,0);
        bytes[4*(300*150+151)+3]=255;
        var altered=new Frame(bytes,body,body,4,art.Bubble);
        var hole=PointAt(draw.Center,draw.ContactY,pose.Path.Scale,false,151,150);
        Check(!DirectDrag.Hits(draw with {Image=altered},hole,pose.Path.Scale,false,new int[1]),
            "decorative pixels inside a hole are never accepted as a body press");
    }

    private static void Surface(Frame body)
    {
        const int lane=5;
        var source=new WindowsSource();
        source.Sync([0,0,1,0,0,0,0,0, 0,0,1536,900,0,0,1536,950]);
        var space=new MeetingSpace(new Random(97));
        var rest=new RestFrames(new Library());
        var pet=new Walker(lane,space,new GreetingFrames(rest),()=>{},new Random(83)){
            Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Auto,Intensity.Off)};
        space.Attach(pet);
        var window=new WalkWindow(Enumerable.Repeat(body,7).ToArray(),lane,new Scene(source));
        window.Bind(pet);
        window.Bind(rest,rest.SetActive);
        window.BindFlight(rest.MotionFrames(6)[0],_=>{});
        window.Show();
        try
        {
            var packet=new double[266];
            int k=WalkPacket.Body(lane), ink=WalkPacket.Ink(lane);
            void Tick(double t)
            {
                Array.Clear(packet);
                window.Tick(t,packet.AsSpan(k,24));
                window.WriteCover(packet);
            }
            Tick(1);
            double key=packet[k],x=packet[k+1],y=packet[k+2],z=packet[k+3];
            bool right=packet[k+4]!=0;
            var center=BubbleSite.Above(body,false);
            var point=PointAt(x,y,z,right,center.X,center.Y);
            Check(key>0 && packet[260+lane]==1 && packet[k+6]<packet[ink+1] && packet[k+9]==1 &&
                !window.Pointer(7,point.X,point.Y,1) && !window.Pointer(31,point.X,point.Y,1),
                "lane six emits a thought without enabling taps or menus on it");
            var old=new double[260];
            window.WriteCover(old);
            Tick(1.025);
            Check(packet[k]==key && packet[k+1]==x && packet[k+2]==y &&
                old.AsSpan(ink,4).SequenceEqual(packet.AsSpan(ink,4)) && pet.Images.Count==0,
                "consecutive frames reuse a texture and the legacy packet keeps the same body");
            var press=PointAt(x,y,z,right,140,155);
            Check(window.Pointer(7,press.X,press.Y,1.03),"body accepts a press immediately after a miss on the thought");
            window.Pointer(30,press.X,press.Y,1.04);
            pet.Options=pet.Options with {Lifestyle=Intensity.Off};
            Tick(1.05);
            Check(packet[k]>0 && packet[k]!=key && packet[260+lane]==0 && packet[k+2]==y,
                "turning life off removes only the decoration");
            pet.Options=pet.Options with {Lifestyle=Intensity.Auto};
            foreach(var mode in new[]{DayMode.Video,DayMode.Work,DayMode.Rest,DayMode.Free})
            {
                space.Plan.Choose(mode,null,2);
                Tick(2);
                if(rest.Active!=(mode!=DayMode.Free))throw new Exception("rest frame activation "+mode);
            }
            Check(true,"video, work and rest activate the sitting frames until free walking resumes");
        }
        finally {window.Close();space.Detach(pet);}
    }

    private static void Placement(Frame body)
    {
        var source=new WindowsSource();
        source.Sync([0,0,1,2,0,0,0,0, 0,0,1536,900,0,0,1536,950,
            41,0,220,370,950,80, 42,0,220,710,950,100]);
        var scene=new Scene(source);
        scene.Update(1);
        var space=new MeetingSpace();
        var pet=new Walker(0,space,new GreetingFrames(new RestFrames(new Library())),()=>{});
        space.Attach(pet);
        nint Drop(bool manual)=>DropPlacement.Choose(scene,scene.Area!.Value.Floor,new Point(600,370),
            Frame.Union([body]),0,manual,solo:true,actor:pet).Ground.Id;
        var target=source.Follow(41);
        Check(Drop(true)==41,"ordinary deliberate release accepts a visible title");
        foreach(var mode in new[]{DayMode.Game,DayMode.Boss,DayMode.Hunt})
        {
            space.Plan.Choose(mode,target,2);
            if(Drop(true)!=42 || Drop(false)!=42)throw new Exception("protected drop "+mode);
        }
        Check(true,"protected windows remain excluded on deliberate and accidental release");
        foreach(var mode in new[]{DayMode.Work,DayMode.Video,DayMode.Rest})
        {
            space.Plan.Choose(mode,target,3);
            if(Drop(true)!=0 || Drop(false)!=0)throw new Exception("floor release "+mode);
        }
        Check(true,"video, work and rest keep releases on the floor");
        space.Plan.Choose(DayMode.Free,null,4);
        space.PulledDown(41,4,scene,17);
        Check(Drop(true)==41 && Drop(false)==42 && space.Avoids(41),
            "manual placement still overrides a pull-down pause without clearing it");
        space.Detach(pet);
    }
}
