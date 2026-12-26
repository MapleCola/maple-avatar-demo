using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Avatar;

internal static partial class Checks
{
    // Synthetic PNGs only. Native hosts are not present in the shared test process.
    private static int iconReads;
    [UnmanagedCallersOnly(CallConvs=new[]{typeof(CallConvCdecl)})]
    private static unsafe int ReadTestIcon(byte* png,int size,byte* pixels)
    {
        iconReads++;
        int width=png[19],height=png[23];
        if(width==1 && height==1)return 1; // Fully clear, including after the pooled red square.
        if(width!=11 || height!=11)return 0;
        for(int i=0;i<width*height;i++)
            pixels[i*4+2]=pixels[i*4+3]=255;
        return 1;
    }

    private static unsafe void CheckIconTile()
    {
        static bool Reject(Action action)
        {
            try {action();return false;}
            catch(LoadError) {return true;}
        }
        var square=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAsAAAALCAYAAACprHcmAAAAFUlEQVR4nGP4z8Dwn1jMMKp4iCsGAByf8Q9BA145AAAAAElFTkSuQmCC");
        var corrupt=(byte[])square.Clone();
        corrupt[43]^=1;
        var animation=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAACGFjVEwAAAABAAAAALQt6aAAAAARSURBVHicY/jPwABEGOB/AwAxaQN+gfFbIwAAAABJRU5ErkJggg==");
        var shortRows=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAD0lEQVR4nGP4z8AARFAAABb3Af/8uw83AAAAAElFTkSuQmCC");
        var excessRows=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAsAAAALCAYAAACprHcmAAAAFUlEQVR4nGP4z8Dwn1jMMKp4JCkGAGvnBwhb9s+GAAAAAElFTkSuQmCC");
        var truncated=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAsAAAALCAYAAACprHcmAAAAEUlEQVR4nGP4z8Dwn1jMMKp4iCsGAEPUIpcAAAAASUVORK5CYII=");
        var concatenated=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAsAAAALCAYAAACprHcmAAAAKklEQVR4nGP4z8Dwn1jMMKp4iCsGAByf8Q94nGP4z8Dwn1jMMKp4iCsGAByf8Q9pVd1VAAAAAElFTkSuQmCC");
        var blank=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAAC0lEQVR4nGNgAAIAAAUAAXpeqz8AAAAASUVORK5CYII=");
        var badFilter=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAMAAAACCAYAAACddGYaAAAAEUlEQVR4nGP9z8AARBjgfwMAMesDgyTvdAEAAAAASUVORK5CYII=");
        var tooWide=Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAIEAAAABCAYAAAD5EM2IAAAADklEQVR4nGP4PwpGPAAAIWQCG9fh+/sAAAAASUVORK5CYII=");
        delegate* unmanaged[Cdecl]<int,double*,int,byte*,int,int> dispatch=&Mac.Dispatch;
        delegate* unmanaged[Cdecl]<byte*,int,byte*,int> read=&ReadTestIcon;
        double target=1;
        iconReads=0;
        Check(Reject(()=>IconTile.Decode(square)) && dispatch(20,&target,1,(byte*)read,0)==1,
            "icons fail closed until their dedicated decoder is ready");
        try
        {
            byte[][] broken=[null!,[],corrupt,square[..^1],[..square,0],animation,shortRows,excessRows,truncated,badFilter,tooWide,new byte[131073]];
            Check(broken.All(bytes=>Reject(()=>IconTile.Decode(bytes))) &&
                Reject(()=>Frame.Decode(square)) && iconReads==0,
                "malformed, oversize, animated and small body PNGs never enter the icon callback");
            Check(Reject(()=>IconTile.Decode(concatenated)) && iconReads==0,
                "a second zlib stream with a matching checksum is not a single picture");
            var tile=IconTile.Decode(square);
            Check(iconReads==1 && tile is {Art:-1,VerifiedBody:false,IsSample:false,Walkable:false,
                Resident:null,StoredBytes:>0,Bounds:{X:144,Y:144,Width:11,Height:11}} && tile.Body==tile,
                "a compact dedicated icon cannot qualify as walking art");
            var pixels=new byte[360000];
            tile.Image.CopyPixels(pixels,1200,0);
            tile.ReleaseImage();
            Check(tile.Resident==null && Enumerable.Range(0,90000).All(i=>
                BitConverter.ToUInt32(pixels,4*i)==
                (i%300 is >=144 and <155 && i/300 is >=144 and <155 ? 0xffff0000u:0u)),
                "odd-sized icons keep a pixel-aligned centre and transparent margins");
            Check(Reject(()=>IconTile.Decode(blank)) && iconReads==2,
                "a blank icon fails even when the previous pooled surface held visible pixels");
            var faces=new GreetingFrames(new RestFrames(new Library()));
            Check(DreamLoot.SetItems(faces,[tile,IconTile.Decode(square)])==1 &&
                tile.Art==DreamLoot.MotionId && DreamLoot.SetItems(faces,[])==0 && !DreamLoot.Available(faces),
                "the shelf accepts a decoded icon once and releases it when cleared");
        }
        finally { dispatch(20,&target,1,null,0); }
    }
}
