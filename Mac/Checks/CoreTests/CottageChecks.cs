namespace Avatar;

internal static class CottageChecks
{
    public static void Run()
    {
        static void Check(bool ok,string label)=>Checks.Check(ok,"home art "+label);
        Check(Cottage.Width==168 && Cottage.Height==180 && HomeRoom.Width==336 && HomeRoom.Height==360,
            "one authored pixel occupies two layout units");
        Parallel.For(0,64,i=>
        {
            var pixels=Cottage.PixelsFor(i%4);
            if(pixels.Length!=168*180*4 || pixels!=Cottage.PixelsFor(i%4))
                throw new Exception("room art did not reuse its phase");
        });
        var night=Cottage.Pixels;
        Check(night==Cottage.PixelsFor(0),"the legacy art request returns the cached night scene");
        for(int phase=0;phase<4;phase++)
        {
            var pixels=Cottage.PixelsFor(phase);
            for(int other=0;other<phase;other++)
                if(pixels.SequenceEqual(Cottage.PixelsFor(other))) throw new Exception("indistinguishable room scenes");
            bool clear=false,solid=false;
            for(int i=0;i<pixels.Length;i+=4)
            {
                byte a=pixels[i+3];
                if(a!=night[i+3] || a is not (0 or 255) || (a==0 && (pixels[i]|pixels[i+1]|pixels[i+2])!=0))
                    throw new Exception("time of day changed the room mask");
                clear|=a==0;
                solid|=a==255;
            }
            for(int row=0;row<3;row++)
            for(int seat=0;seat<2;seat++)
            {
                int x=52+6*row+52*seat,y=163-52*row;
                var anchor=HomeRoom.Anchor(2*row+seat);
                if(anchor.X!=2*x || anchor.Y!=2*y)
                    throw new Exception("seat registration changed");
                for(int i=-18;i<=18;i++)
                    if(pixels[4*(y*168+x+i)+3]!=255) throw new Exception("transparent seat");
            }
            Check(clear && solid,$"same cutaway and six opaque seat contacts for phase {phase}");
        }
    }
}
