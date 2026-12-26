using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckDisplayWalk()
    {
        var src=new WindowsSource();
        src.Sync([0,0,2,0,0,0,0,0,
             -1440,24,1440,842,-1440,0,1440,900,
             0,24,1440,842,0,0,1440,900,
             0,17,42]);
        var t=new Tour(new World(),181,scene:new Scene(src));
        t.Space.Plan.Automatic=true;
        t.Actor.Options=new(false,8,Intensity.Brisk,Intensity.Off,Intensity.Off,Intensity.Off);
        int passes=0, split=0;
        uint side=17;
        double changed=double.NegativeInfinity;
        for(int i=0;i<18000;i++)
        {
            double x=t.Actor.X;
            var r=t.Tick();
            if(i>0 && Math.Abs(x-t.Actor.X)>7.50001 || !r.Foot.Ground.Supports(r.Foot.X) ||
               r.Foot.Y!=866 || r.Foot.Mode!=TravelMode.Walking)throw new Exception("desktop step discontinuity");
            if(t.Motion.CrossingDisplay && Math.Abs(t.Actor.X)<40)split++;
            if(t.Motion.DisplayArea.DisplayId==side)continue;
            if(t.Time-changed<60 || Math.Abs(t.Actor.X)>7.50001)throw new Exception("seam ownership flicker");
            changed=t.Time;
            side=t.Motion.DisplayArea.DisplayId;
            passes++;
        }
        Console.WriteLine($"DISPLAY 900s passes={passes} near-seam={split}");
        Check(passes is >=2 and <=12 && split>0,"ordinary walking can cross a shared horizontal seam both ways without a drag");
        CheckDisplayDirect();
        CheckDisplayRejection();
        CheckDisplayChanged();
        CheckDisplaySteps();
        CheckDisplayMasks();
        CheckDisplayMidflight();
        CheckDisplayGroup();
    }

    private sealed class SideBySide(params DesktopArea[] displays):IEnvironmentSource,IDropSource
    {
        public DesktopArea[] Live=displays;
        public bool HasWindowInventory {get;set;}=true;
        public Rect Mask=Rect.Empty;
        public int Reads;
        public bool PointerBlocked(Rect area)=>Rect.Intersect(area,Mask) is {Width:>0,Height:>0};
        public Reading Read()=>new(Live[0],0);
        public DesktopArea? Display(uint id)
        {
            foreach(var a in Live)if(a.DisplayId==id)return a;
            return null;
        }
        public DesktopArea? At(Point p)
        {
            Reads++;
            foreach(var a in Live)
                if(a.Monitor.Contains(p) && p.X<a.Monitor.Right && p.Y<a.Monitor.Bottom)return a;
            // MonitorFromPoint may return the nearest screen inside a gap.
            return Live[^1];
        }
        public DesktopArea? Follow(nint handle)=>null;
        public IEnumerable<DesktopArea> Supports(DesktopArea floor)=>[];
    }
    private static readonly DesktopArea west=new(new Rect(-1440,24,1440,842),1,Monitor:new(-1440,0,1440,900),DisplayId:17);
    private static readonly DesktopArea east=west with {Work=new(0,24,1440,842),Monitor=new(0,0,1440,900),DisplayId=42};
    private static Tour NearSeam(SideBySide src,int sign=1)
    {
        var tour=new Tour(new World(),177,scene:new Scene(src));
        tour.Space.Plan.Automatic=true;
        tour.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        tour.Tick();
        var ground=tour.At.Foot.Ground;
        double x=sign>0 ? ground.Right:ground.Left;
        tour.Drop(x,ground.Y,Sample.Make(new Library().Groups[0][0]));
        for(int i=0;i<10;i++)tour.Tick();
        if(tour.At.Foot.X!=x || tour.At.Foot.Mode!=TravelMode.Walking)throw new Exception("bad seam fixture");
        return tour;
    }
    private static bool KeyStep(Tour t,int sign)
    {
        t.Time+=.025;
        t.Scene.Update(t.Time);
        if(!t.Motion.TryDisplayWalk(t.Scene,t.Actor,sign,.025,t.Time,out var r))return false;
        t.At=r;
        return true;
    }
    private static void CheckDisplayDirect()
    {
        var high=east with {Work=new(0,-1180,3840,2046),Monitor=new(0,-1240,3840,2160),Dpi=2};
        var image=Sample.Make(new Library().Groups[0][0]);
        foreach(int sign in new[]{1,-1})
        {
            var src=sign>0 ? new SideBySide(west,high):new SideBySide(high,west);
            var t=NearSeam(src,sign);
            int centered=0,hidden=0,returned=0;
            var depth=new WindowPassage();
            uint before=src.Live[0].DisplayId,after=src.Live[1].DisplayId;
            int flips=0;
            double prev=t.At.Foot.X,scale=t.At.Path.Scale;
            for(int i=0;i<210;i++)
            {
                if(!KeyStep(t,sign))throw new Exception("stopped inside a seam");
                var r=t.At;
                var draw=SpriteLayout.Plan(t.Motion.DisplayArea,r,image,null);
                if((r.Foot.X-prev)*sign<=0 || Math.Abs(r.Foot.X-prev)>5.62501 ||
                    Math.Abs(r.Path.Scale-scale)>.05 || r.Foot.Y!=866 || r.Foot.X!=t.Actor.X ||
                    !r.Foot.Ground.Supports(r.Foot.X) || Math.Abs(draw.Center-r.Foot.X)>.501 ||
                    Math.Abs(draw.ContactY-866)>.001 || draw.Ink.Width!=image.Bounds.Width*r.Path.Scale)
                    throw new Exception($"discontinuous DPI or clipped host at {r.Foot.X} scale={r.Path.Scale} ink={draw.Ink}");
                if(draw.Ink.Left<0 && draw.Ink.Right>0)centered++;
                double x=r.Foot.X;
                if((x*sign>=0 ? after:before)!=t.Motion.DisplayArea.DisplayId)
                    throw new Exception("wrong owner");
                if(prev*sign<0 && x*sign>=0)flips++;
                var w=new CoverWindow(81,4,new(-28,620,56,246));
                depth.Update([w],0,draw.Ink,clicked:Math.Abs(x)<25 ? 81:0);
                t.Actor.PassingBehind=depth.OverlapsBody;
                if(t.Actor.PassingBehind)hidden++;
                else if(hidden>0)returned++;
                prev=x;
                scale=r.Path.Scale;
                if(!t.Motion.CrossingDisplay)break;
            }
            Check(flips==1 && centered>10 && hidden>5 && returned>0 && !t.Motion.CrossingDisplay &&
                t.At.Path.Scale==(sign>0 ? 4:1.5) && t.Actor.SizePercent==100 && !t.Actor.InTransit &&
                t.Motion.DisplayArea.DisplayId==after && src.Reads<100,
                $"continuous mixed-DPI crossing, window depth and restored ink in direction {sign}");
            var arrived=t.At.Foot.X;
            for(int i=0;i<100;i++)t.Tick();
            Check(t.At.Foot.X==arrived && t.Motion.DisplayArea.DisplayId==after,
                "new support keeps the exact foot after manual release and focus change");
        }
        var hold=NearSeam(new(west,east));
        for(int i=0;i<35;i++)if(!KeyStep(hold,1))throw new Exception("right step denied");
        var paused=hold.Actor.X;
        for(int i=0;i<40;i++)if(!KeyStep(hold,0) || hold.Actor.X!=paused)
            throw new Exception("key release moved the foot");
        for(int i=0;i<45 && hold.Motion.CrossingDisplay;i++)
            if(!KeyStep(hold,-1))throw new Exception("reverse denied");
        Check(!hold.Motion.CrossingDisplay && hold.Motion.DisplayArea==west &&
            hold.At.Foot.X==hold.At.Foot.Ground.Right,"manual stop and reverse at a shared edge neither warp nor finish the old route");
    }

    private static void CheckDisplayRejection()
    {
        foreach(var b in new[]{
            east with {Work=new(1,24,1440,842),Monitor=new(1,0,1440,900)},
            east with {Work=new(30,24,1410,842)},
            east with {Work=new(0,900,1440,842),Monitor=new(0,900,1440,900)},
            east with {Work=new(-1440,900,1440,842),Monitor=new(-1440,900,1440,900)},
            east with {Work=new(0,724,1440,142),Monitor=new(0,700,1440,200)},
            east with {Work=new(0,380,1440,842),Monitor=new(0,360,1440,900)},
            east with {Work=new(-20,24,1460,842),Monitor=new(-20,0,1460,900)},
            west
        })
        {
            var src=new SideBySide(west,b);
            var t=NearSeam(src);
            int scans=src.Reads;
            double x=t.Actor.X;
            for(int i=0;i<80;i++)if(KeyStep(t,1))throw new Exception("unsafe seam admitted");
            if(src.Reads-scans>22 || t.Actor.X!=x)throw new Exception("blocked seam hammering monitors");
        }
        Check(true,"physical gap, side taskbar, corner, stacked, too short, cliff, overlap and duplicate screens all reject passage");
        foreach(var mode in Enum.GetValues<DayMode>())
        {
            if(mode==DayMode.Free)continue;
            var t=NearSeam(new(west,east));
            t.Space.Plan.Choose(mode,east with {Target=91,Frame=east.Work},t.Time);
            if(KeyStep(t,1))throw new Exception("restricted mode admitted passage");
        }
        Check(true,"all six activity modes keep their own protected floor");
        var protectedPair=new SideBySide(west,east);
        var guarded=NearSeam(protectedPair);
        protectedPair.Mask=new Rect(2,675,40,180);
        Check(!KeyStep(guarded,1),"a protected window beside the seam prevents a new crossing");
        protectedPair.Mask=Rect.Empty;
        protectedPair.HasWindowInventory=false;
        for(int i=0;i<12;i++)if(KeyStep(guarded,1))throw new Exception("unknown inventory treated as clear");
        Check(true,"missing window inventory fails closed");
    }

    private static void CheckDisplayChanged()
    {
        foreach(int side in new[]{1,-1})
        {
            var src=new SideBySide(west,east);
            var t=NearSeam(src);
            while(t.Actor.X < -side*30)if(!KeyStep(t,1))throw new Exception("cannot reach seam");
            var surviving=side>0 ? west:east;
            src.Live=[surviving];
            double before=t.Actor.X;
            for(int i=0;i<140 && t.Motion.CrossingDisplay;i++)
            {
                if(!KeyStep(t,1) || Math.Abs(t.Actor.X-before)>3.751)
                    throw new Exception($"monitor removal jumped from {before} to {t.Actor.X}");
                before=t.Actor.X;
            }
            Check(!t.Motion.CrossingDisplay && t.Motion.DisplayArea==surviving &&
                t.At.Foot.Ground.Supports(t.At.Foot.X),"a surviving display clears its seam one stride at a time");
            src.Live=[east,west];
            for(int i=0;i<80;i++)t.Tick();
            Check(t.Motion.DisplayArea==surviving && before==t.Actor.X,"reconnecting the former display never summons a stationary pet");
        }
    }

    private static void CheckDisplaySteps()
    {
        var upper=east with {Work=new Rect(0,24,1440,800)};
        foreach(var jump in new[]{false,true})
        {
            var src=new SideBySide(west,upper);
            var t=new Tour(new World(),163,scene:new Scene(src));
            t.Space.Plan.Automatic=true;
            t.Actor.Options=new(false,8,Intensity.Brisk,jump ? Intensity.Normal:Intensity.Off,Intensity.Off,Intensity.Off);
            var frames=new Library();
            var image=Sample.Make(frames.Groups[0][0]);
            var air=Sample.Make(frames.Groups[6][0]);
            uint owner=west.DisplayId;
            int passes=0,flight=0;
            double y=0,x=0,peak=0;
            for(int i=0;i<24000;i++)
            {
                var prior=t.At.Foot;
                var r=t.Tick();
                if(t.Motion.CrossingDisplay)
                {
                    if(flight++==0){x=prior.X;y=prior.Y;peak=y;}
                    var draw=SpriteLayout.Plan(t.Motion.DisplayArea,r,image,r.Picture(air));
                    if(!r.Foot.Flying || !r.AirFrame || draw.Image!=air ||
                        Math.Abs(draw.Ink.Width-air.Bounds.Width*r.Path.Scale)>.001 ||
                        Math.Abs(draw.Ink.Height-air.Bounds.Height*r.Path.Scale)>.001 ||
                        Math.Abs(draw.ContactY-r.Foot.Y)>.501 || Math.Abs(prior.X-r.Foot.X)>40)
                        throw new Exception($"unsafe or clipped step {prior} -> {r.Foot} {draw.Ink}");
                    double u=r.Foot.Ms/682.65;
                    double expected=y+((y==866?824:866)-y)*u-4*139.80330675*u*(1-u);
                    if(Math.Abs(r.Foot.Y-expected)>.001)throw new Exception("step lost its original jump impulse");
                    peak=Math.Min(peak,r.Foot.Y);
                }
                else if(flight>0)
                {
                    if(peak>y-100 || flight<12 || Math.Abs(r.Foot.X-x)>440 || r.Foot.Y==y ||
                        r.Foot.Ground.Id!=0 || !r.Foot.Ground.Supports(r.Foot.X))
                        throw new Exception("step landed on wrong surface");
                    flight=0;
                }
                if(t.Motion.DisplayArea.DisplayId!=owner)
                {
                    owner=t.Motion.DisplayArea.DisplayId;
                    passes++;
                }
            }
            Console.WriteLine($"DISPLAY-STEP 1200s jump={jump} passes={passes}");
            Check(jump ? passes>=2:passes==0,"a modest step between displays needs an enabled, reachable 123% jump");
        }
    }

    private static void CheckDisplayMasks()
    {
        var src=new WindowsSource();
        double[] geometry=[0,0,2,0,0,0,0,0,
             -1440,24,1440,842,-1440,0,1440,900,
             0,24,1440,842,0,0,1440,900,
             0,17,42,0,-0x54494D45,7];
        var band=new Rect(-240,610,480,256);
        const int mask=-0x4D41534B;
        Check(src.Sync(geometry) && !src.DisplayPassClear(band,7) &&
            src.SyncPointer([7,-425,648]) && src.OpenPointer(7)!=null && src.DisplayPassClear(band,7) &&
            src.SyncPointer([mask,12,650,670,180]) && !src.DisplayPassClear(band,7) && src.OpenPointer(7)==null,
            "a protected pointer is revoked without losing the seam's exclusion geometry");
        Check(src.SyncPointer([mask,242,650,625,180]) && src.DisplayPassClear(band,7) &&
            src.OpenPointer(7)==null && !src.DisplayPassClear(band,7.6) &&
            !src.SyncPointer([mask,2,3]) && !src.DisplayPassClear(band,7) &&
            !src.SyncPointer([mask,0,0,10,-1]) && !src.DisplayPassClear(band,7) &&
            src.SyncPointer([mask]) && src.DisplayPassClear(band,7) &&
            src.SyncPointer([]) && !src.DisplayPassClear(band,7),
            "mask-only geometry admits no stale, malformed, or revoked pass and never invents a cursor");
        foreach(int sign in new[]{-1,1})
        {
            var desk=new SideBySide(west,east);
            var t=NearSeam(desk);
            while(t.Actor.X<sign*34)if(!KeyStep(t,1))throw new Exception("blocked fixture");
            desk.Mask=new Rect(-16,645,34,210);
            double x=t.Actor.X;
            for(int i=0;i<180 && t.Motion.CrossingDisplay;i++)
            {
                if(!KeyStep(t,1) || (t.Actor.X-x)*sign<0 || Math.Abs(t.Actor.X-x)>3.751)
                    throw new Exception("unsafe protection change reversal");
                x=t.Actor.X;
            }
            Check(!t.Motion.CrossingDisplay && t.Motion.DisplayArea==(sign<0?west:east) &&
                t.At.Foot.Ground.Supports(x),"new protection clears the already occupied side without oscillation");
        }
    }

    private static void CheckDisplayMidflight()
    {
        var upper=east with {Work=new Rect(0,24,1440,800)};
        foreach(double elapsed in new[]{100,450})
        {
            var src=new SideBySide(west,upper);
            var t=new Tour(new World(),163,scene:new Scene(src));
            t.Space.Plan.Automatic=true;
            t.Actor.Options=new(false,8,Intensity.Brisk,Intensity.Normal,Intensity.Off,Intensity.Off);
            t.WaitFor(()=>t.Motion.CrossingDisplay && t.At.Foot.Flying && t.At.Foot.Ms>=elapsed,18000);
            var keep=t.Motion.DisplayArea;
            src.Live=[keep];
            bool falling=false;
            for(int i=0;i<250 && (t.Motion.CrossingDisplay || t.At.Foot.Hold);i++)
            {
                var prev=t.At.Foot;
                var next=t.Tick(.025).Foot;
                if(Math.Abs(prev.Y-next.Y)>24 || Math.Abs(prev.X-next.X)>20 ||
                    t.Motion.DisplayArea!=keep || !double.IsFinite(next.X))
                    throw new Exception($"midair display loss {prev} -> {next}");
                falling|=next.Mode==TravelMode.Falling;
            }
            Check(falling && !t.Motion.CrossingDisplay && t.Motion.DisplayArea==keep &&
                !t.Actor.InTransit && t.At.Foot.Y==keep.Work.Bottom && t.At.Foot.Ground.Supports(t.Actor.X),
                "an interrupted display hop keeps vertical velocity and lands on the surviving floor");
        }
    }

    private static void CheckDisplayGroup()
    {
        var desk=new SideBySide(west,east);
        var scene=new Scene(desk);
        var team=new MeetingSpace(new Random(221));
        team.Plan.Automatic=true;
        var tours=new Tour[6];
        var first=new double[6];
        var passes=new int[6];
        for(int i=0;i<6;i++)
        {
            tours[i]=new Tour(new World(),305+i,space:team,lane:i,scene:scene);
            tours[i].Actor.Options=new(false,8,i==5 ? Intensity.Off:Intensity.Brisk,
                Intensity.Off,Intensity.Off,Intensity.Off);
        }
        foreach(var t in tours)t.Tick();
        double held=tours[5].Actor.X;
        for(int frame=0;frame<12000;frame++)
        {
            for(int lane=0;lane<6;lane++)
            {
                int i=(frame&1)==0 ? lane:5-lane;
                var t=tours[i];
                var owner=t.Motion.DisplayArea;
                t.Tick();
                if(t.Motion.DisplayArea==owner)continue;
                if(Math.Abs(t.Actor.X)>7.501)throw new Exception("group actor moved without reaching the seam");
                if(passes[i]++==0)first[i]=t.Time;
            }
        }
        Console.WriteLine($"DISPLAY-GROUP 600s passes={string.Join(',',passes)} first={string.Join(',',first.Select(v=>v.ToString("F2")))}");
        Check(first.Where(t=>t>0).Distinct().Count()>=3 && passes[5]==0 && tours[5].Actor.X==held,
            "six walkers use independent display decisions and leave an immobile neighbour in place");

        var moving=NearSeam(desk);
        for(int i=0;i<34;i++)if(!KeyStep(moving,1))throw new Exception("seam benchmark");
        void Step(int count)
        {
            for(int i=0;i<count;i++)if(!KeyStep(moving,(i&1)==0?1:-1))throw new Exception("lost seam");
        }
        Step(2000);
        int reads=desk.Reads;
        long bytes=0;int events=0,firstAt=-1;
        for(int n=0;n<8000;n++)
        {
            long before=GC.GetAllocatedBytesForCurrentThread();
            if(!KeyStep(moving,(n&1)==0?1:-1))throw new Exception("lost seam");
            long delta=GC.GetAllocatedBytesForCurrentThread()-before;
            if(delta>0){events++;bytes+=delta;if(firstAt<0)firstAt=n;}
        }
        Console.WriteLine($"DISPLAY-COST frames=8000 reads={desk.Reads-reads} allocated={bytes} events={events} firstAt={firstAt}");
        Check(bytes==0 && desk.Reads-reads<=3202,
            "steady-state crossing uses no managed allocation and does not probe displays every frame");
    }
}
