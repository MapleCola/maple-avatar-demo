using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    private static void PartnerBridgeChecks()
    {
        var first=new DateOnly(2023,12,21);
        var last=new DateOnly(2026,12,26);
        bool Valid(double d)=>Mac.PartnerDate(d,first,last,out _);
        Check(Valid(20231221) && Valid(20261226) &&
              Mac.PartnerDate(20240229,first,last,out var leap) && leap==new DateOnly(2024,2,29),
            "partner bridge accepts only explicitly selected Gregorian days including both Korean endpoints");
        Check(new double[] {0,-1,20231220,20261227,20240229.5,20250229,20241200,20241410,20240010,
                  20240230,100000000,double.NaN,double.PositiveInfinity,double.NegativeInfinity}.All(d=>!Valid(d)),
            "invalid, unavailable and non-integral wardrobe requests cannot become a latest-day read");

        var start=ItemDreamPolicy.Winter;
        var clock=new StoryClock(start);
        var faces=new GreetingFrames(new RestFrames(new Library(),clock));
        var album=faces.Rest.Stories;
        var pixels=new byte[360000];
        for(int y=142;y<160;y++)for(int x=140;x<161;x++)pixels[4*(300*y+x)+3]=255;
        pixels[4*(300*142+140)]=17;
        pixels[4*(300*159+160)+2]=211;
        var icon=Frame.FromIcon(pixels);
        var body=new Frame(BitmapSource.Create(300,300,96,96,PixelFormats.Pbgra32,null,pixels,1200),true);
        var goal=new PartnerTopic("몽환의 벨트",TopicKind.Goal,icon,Until:start.AddHours(1));
        var other=new PartnerTopic("다른 목표",TopicKind.Goal,icon);
        var equipped=new PartnerTopic("장착 기록",TopicKind.Equipment,icon);
        var profile=new PartnerProfile("비숍",290,true,2,start,start.AddDays(10));
        album.Replace(faces,profile,[goal,equipped,other]);
        byte[] Key(PartnerTopic t)=>Encoding.UTF8.GetBytes(t.Key);
        var generation=album.Generation;
        var tile=new byte[2+IconTile.BufferSize];
        bool Read(double version,byte[] key,double? size=null)
        {
            tile.AsSpan().Fill(0xac);
            key.CopyTo(tile,0);
            return Mac.PartnerPicture(album,version,size??key.Length,tile);
        }
        bool Exact(int x,int y,int w,int h)=>tile[0]==w && tile[1]==h && Enumerable.Range(0,h).All(row=>
            tile.AsSpan(2+row*w*4,w*4).SequenceEqual(pixels.AsSpan(((y+row)*300+x)*4,w*4)));
        Check(Read(generation,Key(goal)) && Exact(140,142,21,18) &&
            icon.Resident==null && album.Generation==generation && album.Pinned==null,
            "visible goal transfers exact unscaled BGRA rows, releases the sheet and never pins on read");
        Check(!Read(generation,Key(equipped)) && !Read(generation,[0xff]) && !Read(generation,[]) &&
              !Read(generation,new byte[513]) && !Read(generation,Key(goal),double.NaN) &&
              !Read(generation,Key(goal),Key(goal).Length+0.5) && !Read(double.NaN,Key(goal)) &&
              !Mac.PartnerPicture(album,generation,1,tile.AsSpan(1)),
            "picture requests reject equipment, malformed keys, bad lengths, invalid versions and short buffers");
        Check(!Mac.PinPartnerTopic(album,generation,[]) && !Mac.PinPartnerTopic(album,generation,Key(equipped)) &&
              !Mac.PinPartnerTopic(album,generation,[0xff,0xff]) &&
              !Mac.PinPartnerTopic(album,generation,new byte[513]) && album.Pinned==null &&
              Mac.PinPartnerTopic(album,generation,Key(goal)) && album.Pinned==goal,
            "only a live pin candidate accepts its exact UTF-8 key");
        Check(!Read(generation,Key(goal)) && !Mac.PinPartnerTopic(album,generation,[]) && !Mac.PinPartnerTopic(album,generation,Key(other)) &&
              album.Pinned==goal && Mac.PinPartnerTopic(album,album.Generation,Key(other)) && album.Pinned==other,
            "replayed releases and a stale menu cannot clear or replace the current single goal");
        generation=album.Generation;
        album.Replace(faces,profile,[other,goal,equipped]);
        Check(!Read(generation,Key(goal)) && !Mac.PinPartnerTopic(album,generation,Key(goal)) && album.Pinned==other &&
              Mac.PinPartnerTopic(album,album.Generation,[]) && album.Pinned==null,
            "replacement with the same keys invalidates old clicks and supports explicit unpin");
        clock.At=start.AddHours(1);
        Check(!Read(album.Generation,Key(goal)) && !Mac.PinPartnerTopic(album,album.Generation,Key(goal)) && album.Pinned==null,
            "topic expiry between display and activation does not require a new generation");
        pixels[4*(300*159+214)+3]=255;
        album.Replace(faces,profile,[other with {Icon=body},goal with {Icon=Frame.FromIcon(pixels),Until=null}]);
        Check(!Read(album.Generation,Key(other)) && !Read(album.Generation,Key(goal)),
            "never export a walker or clip an oversized goal to fill the button");
        bool OriginalRows(int width,int height)
        {
            int x=(300-width)/2,y=(300-height)/2;
            pixels.AsSpan().Clear();
            for(int row=0;row<height;row++)for(int col=0;col<width;col++)
            {
                int i=((y+row)*300+x+col)*4;
                pixels[i]=(byte)col;
                pixels[i+1]=(byte)row;
                pixels[i+3]=255;
            }
            album.Replace(faces,profile,[other with {Icon=Frame.FromIcon(pixels)}]);
            return Read(album.Generation,Key(other)) && Exact(x,y,width,height);
        }
        Check(OriginalRows(36,35) && OriginalRows(34,34) && OriginalRows(32,33) && OriginalRows(38,35) &&
              OriginalRows(32,29) && OriginalRows(23,29) && OriginalRows(64,64) && OriginalRows(128,128),
            "goals larger than 32pt retain every original edge pixel up to the dedicated icon limit");
        album.Replace(faces,profile,[other]);
        clock.At=profile.Expires;
        Check(!Read(album.Generation,Key(other)),"an expired profile has no visible goal pictures");
        faces.Rest.Clear();
    }
}
