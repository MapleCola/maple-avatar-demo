using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    private static void TeamPartnerPinExpiry()
    {
        var start=ItemDreamPolicy.Winter;
        var clock=new StoryClock(start);
        var faces=new GreetingFrames(new RestFrames(new Library(),clock));
        var album=faces.Rest.Stories;
        var pixels=new byte[360000];
        for(int y=142;y<160;y++)for(int x=140;x<161;x++)pixels[4*(300*y+x)+3]=255;
        var icon=new Frame(BitmapSource.Create(300,300,96,96,PixelFormats.Pbgra32,null,pixels,1200),true);
        var until=start.AddHours(1);
        var goal=new PartnerTopic("한시 목표",TopicKind.Goal,icon,Until:until);
        var other=new PartnerTopic("다른 목표",TopicKind.Goal,icon);
        var profile=new PartnerProfile("테스트",280,true,2,start,start.AddDays(1));
        album.Replace(faces,profile,[goal,other]);
        bool Set(PartnerTopic t)=>Mac.PinPartnerTopic(album,album.Generation,Encoding.UTF8.GetBytes(t.Key));
        bool Clear(int generation)=>Mac.PinPartnerTopic(album,generation,[]);
        clock.At=until.AddTicks(-1);
        Check(Set(goal) && album.Pinned==goal,"a goal remains selectable just before expiration");
        int old=album.Generation;
        clock.At=until;
        Check(album.Pinned==null && !Clear(old) && album.Generation==old,
            "an expired release with unchanged generation is refused without mutating the catalog");
        Check(Set(other) && !Clear(old) && album.Pinned==other && Clear(album.Generation) && album.Pinned==null,
            "a stale release leaves another selection intact, and a live release still succeeds");
        int empty=album.Generation;
        Check(!Clear(empty) && album.Generation==empty,
            "an empty selection cannot report a successful unpin");
        Check(Set(other),"the remaining goal can be selected again");
        int selected=album.Generation;
        clock.At=profile.Expires;
        Check(album.Pinned==null && !Clear(selected) && album.Generation==selected,
            "a profile expiring before its menu closes also rejects the release");
        faces.Rest.Clear();
    }
}
