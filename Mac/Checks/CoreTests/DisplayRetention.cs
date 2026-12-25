using System.Windows;
namespace Avatar;

internal static partial class Checks
{
    private static void CheckDisplayRetention()
    {
        // Engine coordinates from a 1512x982 internal display with a wider
        // monitor above it. The external floor and internal top share y=0.
        double[] main=[0,33,1512,876,0,0,1512,982];
        double[] upper=[-914,-1440,3440,1440,-914,-1440,3440,1440];
        double[] east=[1512,0,3440,1440,1512,0,3440,1440];
        var src=new WindowsSource();
        var image=Sample.Make(new Library().Groups[0][0]);
        void Load(double[]? other, bool ids, double[]? window=null)
        {
            var packet=new List<double>{0,0,other==null?1:2,window==null?0:1,0,0,0,0};
            packet.AddRange(main);
            if(other!=null) packet.AddRange(other);
            if(window!=null) packet.AddRange(window);
            if(ids) {
                packet.Add(0); // released mouse button
                packet.Add(17);
                if(other!=null) packet.Add(42);
            }
            src.Sync(packet.ToArray());
        }
        var t=new Tour(new World(),118,scene:new Scene(src));
        t.Actor.Options=new(false,8,Intensity.Off,Intensity.Off,Intensity.Off,Intensity.Off);
        void Settle(int ticks=60) { for(int i=0;i<ticks;i++)t.Tick(); }
        bool OnFloor(double bottom) => t.At.Foot is { Mode:TravelMode.Walking,Ground.Id:0 }
            && t.At.Foot.Y==bottom && t.Motion.DisplayArea.Work.Bottom==bottom;
        Load(upper,false);
        Settle();
        Check(t.At.Path.Scale==2,"the built-in display uses the full screen even with the Dock visible");
        foreach(bool ids in new[]{false,true})
        {
            Load(upper,ids);
            foreach(int x in new[]{-1,0,750,1512,1513})
            {
                t.Drop(x,-350,image);
                Settle();
                Check(OnFloor(0) && t.At.Foot.X==x,$"upper floor keeps the dropped position x={x}, IDs={ids}");
                Check(t.At.Path.Scale==2.5 && t.Actor.SizePercent==100,
                    $"the upper display applies its own zoom without rewriting the pet, x={x}, IDs={ids}");
            }
            // Start one point to the right of the seam and walk into it.
            t.Actor.Options=t.Actor.Options with {Walking=Intensity.Brisk};
            bool crossed=false, retained=true;
            for(int frame=0;frame<1200;frame++)
            {
                t.Tick();
                crossed |= t.At.Foot.X is >0 and <1512;
                retained &= OnFloor(0);
            }
            Check(crossed && retained,$"walking across an adjacent display's top stays on the upper floor, IDs={ids}");
            t.Actor.Options=t.Actor.Options with {Walking=Intensity.Off};
            t.Drop(1750,-350,image);
            Settle();
            Load(null,ids);
            Settle();
            Check(OnFloor(909) && t.At.Foot.X is >0 and <1512,$"removed screen cannot strand a walker, IDs={ids}");
        }

        Load(upper,true);
        t.Drop(750,-350,image);
        Settle();
        Load(east,true);
        Settle();
        Check(OnFloor(1440) && t.At.Foot.X==3176,"attached display moves from above to the right without losing local X");
        Load(upper,true);
        Settle();
        Check(OnFloor(0) && t.At.Foot.X==750,"returning the display restores its original local position");
        t.Drop(750,350,image);
        Settle();
        Check(OnFloor(909) && t.At.Foot.X==750,"the actual drag cursor can still switch screens");
        Check(t.At.Path.Scale==2,"the original zoom returns when the pet comes back");

        Load(upper,true,[18,1,300,-400,900,320]);
        t.Drop(750,-700,image);
        Settle();
        Check(t.At.Foot is {Ground.Id:18,Y:-400,X:750},"upper window supports a drop");
        Check(t.At.Path.Scale==2.5,"a window uses the monitor, not the width of the ledge");
        Load(upper,true,[18,0,300,470,900,320]);
        Settle();
        Check(t.At.Foot is {Ground.Id:18,Y:470,X:750},"the window can carry the walker across screens");
        Check(t.At.Path.Scale==2,"a moving ledge also changes to the destination's zoom");
        Load(upper,true,[18,1,300,-400,900,320]);
        Settle();
        Load(upper,true);
        Settle();
        Check(OnFloor(0) && t.At.Foot.X==750,"closing an upper window lands on its own floor");
        CheckDisplayScale();
    }

    private static void CheckDisplayScale()
    {
        (int W,int H,double Dpi,double Factor)[] cases=[
            (1280,720,1,.75), (1366,768,1,.75), (1512,982,1,1), (1920,1080,1,1),
            (1080,1920,1,1), (2560,1440,1,1.25), (3440,1440,1,1.25),
            (2560,1440,1.25,1), (3840,2160,1.5,1.25), (3840,2160,1,2),
            (3840,2160,2,1), (5120,2880,2,1.25), (7680,4320,1,2.5)];
        foreach(var (w,h,dpi,z) in cases)
        {
            var screen=new Rect(-w,-h,w,h);
            var a=new DesktopArea(new Rect(-w,-h+24,w,h-76),dpi,Monitor:screen);
            var taller=a with { Work=screen };
            if(a.DisplayScale!=z || taller.DisplayScale!=z)throw new Exception("display scale with Dock");
            var art=new Rect(110,112,80,88);
            double speed=0;
            foreach(int size in new[]{50,75,100,125,150})
            {
                var track=WalkTrack.Place(a,art,1,out _,true,size);
                var other=WalkTrack.Place(taller,art,1,out _,true,size);
                if(track.Scale!=2*z*dpi*size/100 || track.Scale!=other.Scale ||
                    track.Top+track.AnchorY!=a.Work.Bottom || speed>0 && speed!=track.TravelScale)
                    throw new Exception($"monitor {w}x{h} dpi={dpi} size={size}");
                speed=track.TravelScale;
                var corridor=Corridor.For(a,track,false);
                if(corridor.FloorArea.Monitor!=screen || corridor.FloorArea.DisplayScale!=z)
                    throw new Exception("corridor lost its display");
                foreach(int side in new[]{-1,1})
                {
                    var room=HomeRoom.Frame(corridor.FloorArea,side);
                    if(!a.Work.Contains(room) || room.Width!=Math.Round(336*z*dpi) ||
                        room.Height!=Math.Round(360*z*dpi) || room.Bottom!=a.Work.Bottom)
                        throw new Exception("indoor monitor mismatch");
                }
            }
            Check(true,$"independent monitor scale {w}x{h} at {dpi}, personal sizes and both room positions");
        }
    }
}
