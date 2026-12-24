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
        foreach(bool ids in new[]{false,true})
        {
            Load(upper,ids);
            foreach(int x in new[]{-1,0,750,1512,1513})
            {
                t.Drop(x,-350,image);
                Settle();
                Check(OnFloor(0) && t.At.Foot.X==x,$"upper floor keeps the dropped position x={x}, IDs={ids}");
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

        Load(upper,true,[18,1,300,-400,900,320]);
        t.Drop(750,-700,image);
        Settle();
        Check(t.At.Foot is {Ground.Id:18,Y:-400,X:750},"upper window supports a drop");
        Load(upper,true,[18,0,300,470,900,320]);
        Settle();
        Check(t.At.Foot is {Ground.Id:18,Y:470,X:750},"the window can carry the walker across screens");
        Load(upper,true,[18,1,300,-400,900,320]);
        Settle();
        Load(upper,true);
        Settle();
        Check(OnFloor(0) && t.At.Foot.X==750,"closing an upper window lands on its own floor");
    }
}
