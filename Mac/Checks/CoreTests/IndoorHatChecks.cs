using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static class IndoorHatChecks
{
    private static Frame Tall(bool lying,int expression=0)
    {
        var pixels=new int[300*300];
        void Fill(int x,int y,int width,int height,int tint)
        {
            for(int row=y;row<y+height;row++)Array.Fill(pixels,tint,row*300+x,width);
        }
        if(lying)
        {
            Fill(109,154,79,51,-1);
            Fill(77,112,37,66,-256);
        }
        else
        {
            Fill(122,142,56,59,-1);
            Fill(118,92,64,62,-256);
        }
        if(expression!=0)Fill(130,160,8,2,expression==6 ? -50:-80);
        // Detached particles still belong to the gallery, outside the chair.
        pixels[12*300+1]=pixels[255*300+290]=-1;
        var bitmap=BitmapSource.Create(300,300,96,96,PixelFormats.Pbgra32,null,pixels,1200);
        var source=new Frame(bitmap,true){Art=lying ? 4:7,Expression=expression};
        var portrait=IndoorPortrait.Fit(source);
        int shift=portrait.Bounds.X-(lying ? 77:118);
        var copy=new byte[360000];
        portrait.Image.CopyPixels(copy,1200,0);
        if(IndoorPortrait.Fit(portrait)!=portrait || IndoorPortrait.Fit(source)!=portrait ||
           source.Bounds.Width!=290 || portrait.Bounds.Width!=(lying ? 111:64))
            throw new Exception("indoor hat silhouette or source cache changed");
        for(int y=0;y<300;y++)
        for(int x=0;x<300;x++)
        {
            int from=x-shift;
            int expected=y>=92 && y<213 && (uint)from<300u ? pixels[y*300+from]:0;
            if(BitConverter.ToInt32(copy,4*(y*300+x))!=expected)
                throw new Exception($"indoor hat lost artwork at {x},{y}");
        }
        return source;
    }

    internal static int CheckSeats(Frame[,] pictures)
    {
        int checkedPoses=0;
        foreach(var size in new[]{65,100,180})
        foreach(var side in new[]{-1,1})
        {
            var g=new GroupRestChecks.Room(6);
            g.Plan.Automatic=false;
            g.Plan.SetHome(side,true);
            g.Plan.SetAppearance(size,false);
            // Keep even the smallest shelter clear of screen edges. Oversized
            // hats may extend past the deck, but must keep every body pixel.
            g.Plan.SetHomeOffset(new Point(side<0 ? .25:.75,.5));
            var outside=g.Results.Select(r=>r.Path.Scale).ToArray();
            g.Plan.Choose(DayMode.Rest,null,g.Now);
            g.Settle();
            // Load the synthetic portraits once seated. Their remote
            // particles are deliberately wider than an entrance queue.
            int seated=pictures.GetLength(1)/2;
            for(int i=0;i<6;i++)
            {
                var frames=g.Frames[i];
                frames.Prone.Frame=pictures[i,0];
                frames.Seat.Frame=pictures[i,seated];
                for(int lid=0;lid<2;lid++)
                {
                    int index=seated==1 ? 0:lid+1;
                    frames.ProneEyes[lid].Frame=pictures[i,index];
                    frames.Expressions[lid].Frame=pictures[i,seated+index];
                }
            }
            g.For(6);
            var room=HomeRoom.Bounds(g.Plan,g.Floor);
            for(int i=0;i<6;i++)
            for(int j=0;j<pictures.GetLength(1);j++)
            foreach(bool right in new[]{false,true})
            {
                var pet=g.Pets[i];
                var r=g.Results[i];
                var source=pictures[i,j];
                var action=r.Action with {Extra=source,Pose=r.Action.Pose with {Right=right}};
                var at=pet.AtBench(r with {Action=action},new Rect(111,116,78,84));
                var d=SpriteLayout.Plan(g.Floor,at,source,at.Action.Extra,false);
                var body=IndoorPortrait.Fit(source);
                var ink=SpriteLayout.Pixels(body.Bounds,d.Center,d.ContactY,at.Path.Scale,right);
                var seat=HomeRoom.Seat(room,pet.IndoorSeat);
                if(d.Image!=body || d.Ink!=ink || !d.Box.Contains(ink) ||
                   at.Path.Scale!=outside[i] || !g.Floor.Work.Contains(ink) ||
                   Math.Abs(at.Foot.Y-seat.Y)>.01 || Math.Abs(at.Foot.X-seat.X)>.01 ||
                   new WindowPassage().Update([],0,ink,indoorCuts:[]).Length!=0)
                    throw new Exception($"hat clipped at {size}% seat {pet.IndoorSeat} pose {source.Art} {ink} {d.Box}");
                checkedPoses++;
            }
        }
        return checkedPoses;
    }

    private static void Edges(Frame prone,Frame seated)
    {
        var poses=new[]{prone,seated,Tall(true,6),Tall(false,6),Tall(true,8),Tall(false,8)};
        int total=0,failed=0,sleeping=0,dreams=0,directions=0;
        double maxDrift=0;
        var jump=new Slot(Motion.All[6],0);
        jump.Frame=Sample.Make(jump);
        foreach(double dpi in new[]{1d,1.25,1.5,2d})
        {
            // After the taskbar, the reference work area is 1920 x 1080.
            var g=new GroupRestChecks.Room(6,(int)(1920*dpi),dpi,monitorHeight:(int)(1128*dpi));
            g.Shelter(100,65);
            g.Plan.Automatic=false;
            g.Plan.HomeScreen=g.Floor.Work;
            g.Plan.SetHomeOffset(new Point(.5,.5));
            g.Plan.Choose(DayMode.Rest,null,g.Now);
            g.Settle();
            var seats=g.Pets.Select(p=>p.IndoorSeat).ToArray();
            foreach(var rest in g.Frames)
            {
                rest.Prone.Frame=prone;
                rest.Seat.Frame=seated;
                rest.ProneEyes[1].Frame=poses[2];
                rest.Expressions[1].Frame=poses[3];
                rest.ProneSleepFace.Frame=poses[4];
                rest.SeatedSleepFace.Frame=poses[5];
            }
            g.For(6);
            foreach(int size in new[]{80,100,150})
            foreach(int zoom in new[]{65,100,145,180})
            foreach(var offset in new[]{new Point(0,.5),new Point(1,.5),new Point(.5,0),
                new Point(0,0),new Point(1,0),new Point(.5,1),new Point(.5,.5),new Point(0,1),new Point(1,1)})
            {
                g.Shelter(size,zoom);
                var preview=HomeRoom.Panel(g.Plan,g.Floor,g.Plan.HomeSide,offset);
                g.Plan.SetHomeOffset(offset);
                g.Tick();
                var room=HomeRoom.Bounds(g.Plan,g.Floor);
                var raw=HomeRoom.Frame(g.Floor,g.Plan.HomeSide,zoom,offset);
                var work=g.Floor.Work;
                if(preview!=room || !work.Contains(room) || g.Plan.HomeOffset!=offset ||
                    raw.Width!=room.Width || raw.Height!=room.Height || offset==new Point(.5,.5) && room!=raw)
                    throw new Exception($"shelter placement changed {dpi}/{zoom}/{size} at {offset}");
                foreach(var pet in g.Pets)
                {
                    int i=pet.Lane;
                    var r=g.Results[i];
                    var seat=HomeRoom.Seat(room,seats[i]);
                    if(!pet.GroupSeated || pet.IndoorSeat!=seats[i] || r.Path.Scale!=g.OutsideScale(pet))
                        throw new Exception("moving a shelter changed the seated roster");
                    if(pet.RestSleeping && SleepFaces.IsSleeping(r.Action.Extra))
                    {
                        var current=g.WithThought(i,0);
                        if(!work.Contains(current.Ink) || current.Image.Body!=r.Action.Extra ||
                           current.Decorated && !work.Contains(current.DecorationPixels(r.Path.Scale,r.Action.Pose.Right)))
                            throw new Exception("shelter edge changed the live sleeping face or thought");
                        sleeping++;
                    }
                    foreach(var source in poses)
                    foreach(bool right in new[]{false,true})
                    {
                        var action=r.Action with {Extra=source,Pose=r.Action.Pose with {Right=right}};
                        var at=pet.AtBench(r with {Action=action},new Rect(111,116,78,84));
                        var d=SpriteLayout.Plan(g.Floor,at,source,at.Action.Extra,false);
                        var body=IndoorPortrait.Fit(source);
                        var b=body.Bounds;
                        double scale=g.OutsideScale(pet);
                        var want=new Rect(d.Center+(right ? 150-b.X-b.Width:b.X-150)*scale,
                            d.ContactY+(b.Y-200)*scale,b.Width*scale,b.Height*scale);
                        double error=d.ContactY-seat.Y-(source.Art==7 ? Math.Floor(11*scale+.50000001):0);
                        if(size==80 && zoom==145 && offset==new Point(0,0) && source.Expression==6 &&
                            SpriteLayout.Beside(room,pet.IndoorSeat,body,d.Center,d.ContactY,scale,right,true) is {} site)
                        {
                            var thought=DreamBubble.Compose(body,jump.Frame,6,true,site);
                            var view=SpriteLayout.Plan(g.Floor,at,body,thought,false);
                            var cloud=view.DecorationPixels(scale,right);
                            var mid=new Point(cloud.Left+cloud.Width/2,cloud.Top+cloud.Height/2);
                            if(!view.Decorated || !work.Contains(cloud) || !view.Box.Contains(cloud) ||
                                view.Ink!=d.Ink || view.ContactY!=d.ContactY || view.Center!=d.Center ||
                                cloud.IntersectsWith(view.Ink) || DirectDrag.Hits(view,mid,scale,right,new int[1]) ||
                                SpriteLayout.Plan(g.Floor,at,body,thought,false,foreground:cloud)!=d)
                                throw new Exception("a tall hat, pointer target or protected dream escaped the seat");
                            dreams++;
                            directions|=1<<((right ? 1:0)+(source.Art==4 ? 2:0));
                        }
                        total++;
                        // Intersect can recompute width from two negative
                        // endpoints. Keep exact containment at both edges.
                        double delta=Math.Max(Math.Abs(d.Ink.Width-want.Width),Math.Abs(d.Ink.Height-want.Height));
                        maxDrift=Math.Max(delta,maxDrift);
                        if(d.Image==body && d.Ink.X==want.X && d.Ink.Y==want.Y && delta<=1e-9 &&
                           d.Box.Contains(want) && work.Contains(want) &&
                           at.Path.Scale==scale && Math.Abs(d.Center-seat.X)<=.50001 && Math.Abs(error)<=.50001 &&
                           Math.Abs(at.Foot.Y-seat.Y)<.01 && Math.Abs(at.Foot.X-seat.X)<.01)continue;
                        if(++failed<=6)
                            Console.WriteLine($"hat edge {dpi}/{zoom}/{size} at ({offset.X},{offset.Y}) seat {pet.IndoorSeat} "+
                                $"A{source.Art} E{source.Expression} right={right} desired=({seat.X-work.Left:F2},{seat.Y-work.Top:F2}) "+
                                $"shown=({d.Center-work.Left:F2},{d.ContactY-work.Top:F2}) ink={want} dy={error:F2} delta={delta}");
                    }
                }
            }
        }
        Checks.Check(directions==15,$"{dreams} side dreams keep tall hats and yield to window covers and clicks");
        Checks.Check(failed==0 && sleeping>0,$"indoor hats at screen edges, {failed}/{total} failures, {sleeping} live sleep placements, max size drift {maxDrift:G4}");
    }

    private static void Reposition(Frame prone,Frame seated)
    {
        var g=new GroupRestChecks.Room(1,1920,monitorHeight:1128);
        g.Shelter(100,65);
        g.Plan.HomeScreen=g.Floor.Work;
        g.Plan.SetHomeOffset(new Point(0,0));
        var before=HomeRoom.Bounds(g.Plan,g.Floor);
        var rest=g.Frames[0];
        var ordinary=rest.Seat.Frame;
        rest.Prone.Frame=prone;
        rest.Seat.Frame=seated;
        var room=HomeRoom.Bounds(g.Plan,g.Floor);
        var tight=new DesktopArea(new Rect(-218,12,218,234),1);
        Checks.Check(HomeRoom.Panel(g.Plan,tight,1)==tight.Work,
            "an exact-fit shelter remains on its own display when there is no spare travel");
        var work=g.Floor.Work;
        var display=g.Floor.Monitor;
        double[] query=[work.X,work.Y,work.Width,work.Height,display.X,display.Y,display.Width,display.Height,1];
        double[] live=[..query],test=[..query,1,0];
        var next=HomeRoom.Panel(g.Plan,g.Floor,1,new Point(1,0));
        Checks.Check(Mac.QueryRoomFrame(g.Plan,live)==1 && Mac.QueryRoomFrame(g.Plan,test)==1 &&
            new Rect(live[0],live[1],live[2],live[3])==room &&
            new Rect(test[0],test[1],test[2],test[3])==next && next!=room &&
            Mac.QueryRoomFrame(g.Plan,[..query,double.NaN,0])==-1 &&
            Mac.QueryRoomFrame(g.Plan,[..query,1,1.01])==-1 && Mac.QueryRoomFrame(g.Plan,[..query,0])==-1 &&
            g.Plan.HomeOffset==new Point(0,0),"Mac preview and live shelter share limits without moving the requested anchor");
        var seat=HomeRoom.Seat(room,4);
        g.Obstacle=HomeRoom.Zone(room,4);
        g.Drag(0,seat);
        g.For(1);
        Checks.Check(!g.Pets[0].InHome,"the relocated shelter still respects an obstructed seat");
        g.Obstacle=Rect.Empty;
        g.Drag(0,seat);
        g.For(2);
        var pet=g.Pets[0];
        if(!pet.GroupSeated || pet.IndoorSeat!=4 || room.Left-g.Floor.Work.Left!=50)
            throw new Exception("the adjusted upper-left seat was not reachable");
        g.Plan.SetHomeOffset(new Point(1,0));
        g.Tick();
        var right=HomeRoom.Bounds(g.Plan,g.Floor);
        g.Drag(0,HomeRoom.Seat(right,5));
        g.For(2);
        if(!pet.GroupSeated || pet.IndoorSeat!=5)throw new Exception("moving a tall outfit to the right lost its seat");
        g.Plan.SetHomeOffset(new Point(0,0));
        g.Tick();
        rest.Prone.Frame=null;
        rest.Seat.Frame=ordinary;
        g.Tick();
        Checks.Check(HomeRoom.Bounds(g.Plan,g.Floor)==before && g.Plan.HomeOffset==new Point(0,0) &&
            pet.IndoorSeat==5 && Math.Abs(g.Results[0].Foot.X-HomeRoom.Seat(before,5).X)<.01,
            "replacing the outfit releases only the extra margin without resetting a moved seat");
    }

    internal static void Run()
    {
        var pictures=new Frame[6,2];
        var prone=Tall(true);
        var seated=Tall(false);
        Edges(prone,seated);
        Reposition(prone,seated);
        for(int i=0;i<6;i++){pictures[i,0]=prone;pictures[i,1]=seated;}
        Checks.Check(CheckSeats(pictures)==144,"indoor hats survive both directions at all six seats and three room sizes");
    }
}
