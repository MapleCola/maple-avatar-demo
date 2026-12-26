using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static class PartnerChecks
{
    private static void Check(bool ok,string msg)=>Checks.Check(ok,"partner "+msg);
    public static void Run()
    {
        int[] phases=[0,0,0,0,0,0,1,1,1,2,2,2,2,2,2,2,2,3,3,3,0,0,0,0];
        Check(Enumerable.Range(0,24).Select(HomeRoom.SkyPhase).SequenceEqual(phases),
            "24 local hours cover four skies without a gap");
        var area=new DesktopArea(new Rect(-2040,-200,1920,1020),1);
        var plan=new ActivityPlan();
        plan.Choose(DayMode.Rest,null,12.75);
        var revision=plan.Revision;
        var point=new Point(.283,.742);
        plan.SetHomeOffset(point);
        for(int zoom=65;zoom<=180;zoom+=5)
        {
            plan.SetAppearance(zoom,zoom%10==0);
            var rect=HomeRoom.Bounds(plan,area);
            if(!area.Work.Contains(rect) || Math.Abs(rect.Width-HomeRoom.Width*zoom/100.0)>.51 ||
               Math.Abs(rect.Left-area.Work.Left-(area.Work.Width-rect.Width)*point.X)>.51 ||
               Math.Abs(rect.Top-area.Work.Top-(area.Work.Height-rect.Height)*point.Y)>.51)
                throw new Exception("room jumped or left the secondary monitor");
            for(int i=0;i<6;i++)
            {
                var a=HomeRoom.Seat(rect,i);
                if(a.X<=rect.Left || a.X>=rect.Right || a.Y<=rect.Top || a.Y>=rect.Bottom)
                    throw new Exception("invalid indoor seat");
            }
        }
        Check(plan.Since==12.75 && plan.Revision==revision && plan.Mode==DayMode.Rest,
            "24 room sizes retain normalized placement on a negative-origin display without restarting sleep");
        var small=new DesktopArea(new Rect(11,23,433,502),1);
        var bounded=HomeRoom.Bounds(plan,small);
        Check(!bounded.IsEmpty && small.Work.Contains(bounded) && bounded.Width==433,
            "oversized room fills, without overflowing, a smaller desktop");
        foreach(var bad in new[]{double.NaN,double.NegativeInfinity,double.PositiveInfinity,-.1,1.001})
        {
            try {plan.SetHomeOffset(new Point(bad,.5));throw new Exception("invalid room x");}
            catch(ArgumentOutOfRangeException) { }
            try {plan.SetHomeOffset(new Point(.5,bad));throw new Exception("invalid room y");}
            catch(ArgumentOutOfRangeException) { }
        }
        Check(plan.HomeOffset is {} p && p.X==point.X && p.Y==point.Y,
            "invalid offsets cannot dislodge a visible room");
        plan.SetHomeOffset(null);
        Check(HomeRoom.Bounds(plan,area).Right==area.Work.Right-10,
            "explicit corner selection releases a manual position");
        CheckPortrait();
        GuideSpanChecks.Run();
    }
    private static Frame Fixture(int expression,bool effects,bool empty=false)
    {
        byte[] raw=new byte[360000];
        void Fill(int left,int top,int w,int h,byte color)
        {
            for(int y=top;y<top+h;y++)for(int x=left;x<left+w;x++)
            {
                int n=1200*y+4*x;
                raw[n]=color;raw[n+1]=76;raw[n+2]=24;raw[n+3]=255;
            }
        }
        if(!empty)
        {
            Fill(126,141,40,38,120);
            Fill(130,179,32,21,240);
            Fill(134,163,5,4,(byte)(expression==0 ? 32:205));
            Fill(150,163,5,4,(byte)(expression==0 ? 32:205));
        }
        if(effects) {Fill(7,8,15,16,255);Fill(278,271,18,14,255);}
        var art=BitmapSource.Create(300,300,96,96,PixelFormats.Pbgra32,null,raw,1200);
        art.Freeze();
        return new Frame(art,true){Art=7,Expression=expression};
    }
    private static void CheckPortrait()
    {
        var neutral=Fixture(0,true);
        var large=Fixture(2,true);
        var small=Fixture(2,false);
        IndoorPortrait.Prepare(large,neutral);
        var tile=IndoorPortrait.Tile(large);
        Check(tile is {Length:6400} && tile[3]==0 && tile[6399]==0 &&
              tile.Where((b,i)=>i%4==0).Contains((byte)205) &&
              !tile.Where((b,i)=>i%4==0).Any(v=>v>=240),
            "rounded portrait retains the expression and omits clothes and outer effects");
        var fit=IndoorPortrait.Fit(large);
        Check(fit!=large && fit.Fingerprint==small.Fingerprint &&
              large.Bounds.X==7 && large.Bounds.Y==8 && IndoorPortrait.Fit(small)==small,
            "detached decorative pixels cannot shrink a seated face or change gallery art");
        Check(fit==IndoorPortrait.Fit(fit) && fit==IndoorPortrait.Fit(large) &&
              IndoorPortrait.Tile(fit)==tile && IndoorPortrait.Tile(large)==tile &&
              large.Resident==null && neutral.Resident==null && fit.Resident==null,
            "a seat and its source share one tile and retain no decompressed originals");
        Check(IndoorPortrait.ChairScale(fit,1)==1.30 &&
              IndoorPortrait.ChairScale(fit,1.5)==IndoorPortrait.ChairScale(small,1.5),
            "identical body pixels retain an identical scale across accessories");
        // A06 is pinned at the feet in the downloaded frame. Place the
        // eyes below a tall opaque hat, so measuring any solid crop cannot pass.
        var jumping=Fixture(9,false);
        var normalJump=Fixture(0,false);
        jumping.Art=normalJump.Art=6;
        IndoorPortrait.Prepare(jumping,normalJump);
        var cheer=IndoorPortrait.Tile(jumping);
        Check(cheer!=null && cheer.Where((b,i)=>i%4==0).Count(v=>v==205)==40 &&
              !cheer.Where((b,i)=>i%4==0).Any(v=>v>=240),
            "jump portrait includes both eyes below the hat and excludes clothing");
        var noNeutral=Fixture(9,true);
        noNeutral.Art=6;
        Check(IndoorPortrait.Tile(noNeutral) is {} both &&
              both.Where((b,i)=>i%4==0).Count(v=>v==205)==40,
            "a cheer retains its eyes when the ordinary jump frame is not cached");
        var invalid=Fixture(2,true,true);
        Check(IndoorPortrait.Tile(invalid)==null && IndoorPortrait.Fit(invalid)==invalid &&
              IndoorPortrait.Tile(neutral)==null,
            "missing head pixels and neutral fallback art never masquerade as an expression");
        var ids=new HashSet<string>();
        for(int i=0;i<6;i++)
        {
            var s=new Slot(Motion.All[0],0,"E02.0");
            s.Frame=Sample.Make(s,i);
            var image=IndoorPortrait.Tile(s.Frame);
            if(image!=null)ids.Add(Convert.ToHexString(image));
        }
        Check(ids.Count==6,"six independently loaded robotic expressions remain distinct");
    }
}
