using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Avatar;
internal static partial class Checks
{
    static void CheckUpdate()
    {
        var current=new Version(1,19,0);
        static string Payload(string tag, string digest, bool draft=false, bool preview=false) {
            string name=$"Maple-Pet-{tag[1..]}-mac-arm64.zip";
            return JsonSerializer.Serialize(new {tag_name=tag,draft,prerelease=preview,assets=new[] {
                new { name, size=1024, digest, state="uploaded",browser_download_url=$"https://github.com/MapleCola/maple-avatar-demo/releases/download/{tag}/{name}" }
            }});
        }
        string hash="sha256:"+new string('a',64);
        var good=Payload("v1.20.0",hash);
        static bool Invalid(Action action) {
            try {action();return false;} catch(InvalidDataException){return true;}
        }
        Check(PetUpdate.Select(good,current)?.Version=="1.20.0","newer stable Mac release");
        Check(PetUpdate.Select(Payload("v1.19.0",hash),current)==null,"skip same version");
        Check(PetUpdate.Select(Payload("v1.9.9",hash),current)==null,"compare numeric versions, never downgrade");
        foreach(var bad in new[]{Payload("v1.20.0",hash,true),Payload("v1.20.0",hash,false,true),Payload("v1.20.0-beta",hash),
            Payload("v1.20.0","sha256:abcd"),good.Replace("github.com","other.example"),good.Replace("mac-arm64","wrong-platform")})
            Check(Invalid(()=>PetUpdate.Select(bad,current)),"reject invalid release or incompatible package");
        byte[] body=[1,2,3,4];
        var asset=PetUpdate.Select(good,current)! with {Size=body.Length,Digest=Convert.ToHexString(SHA256.HashData(body))};
        void Transfer(byte[] input, CancellationToken token=default) {
            using var data=new MemoryStream(input);
            using var output=new MemoryStream();
            int pct=-1;
            PetUpdate.CopyVerified(data,output,asset,n=>pct=n,token).GetAwaiter().GetResult();
            Check(output.Position==0 && output.ToArray().SequenceEqual(body) && pct==100,"verified bytes rewind for extraction");
        }
        Transfer(body);
        Check(Invalid(()=>Transfer([4,3,2,1])),"reject changed payload of the same length");
        Check(Invalid(()=>Transfer([1,2,3])),"reject partial transfer");
        Check(Invalid(()=>Transfer([1,2,3,4,5])),"reject oversized transfer");
        bool stopped=false;
        try {Transfer(body,new CancellationToken(true));} catch(OperationCanceledException){stopped=true;}
        Check(stopped,"cancel before installation");

        void Extract(string? extra=null, bool link=false) {
            using var bytes=new MemoryStream();
            string root=asset.Root+PetUpdate.Product+"/Contents/";
            using (var zip=new ZipArchive(bytes,ZipArchiveMode.Create,leaveOpen:true)) {
                foreach (var path in new[]{root+"Info.plist",root+"MacOS/MapleAvatar",asset.Root+"사용법.md"}) {
                    var file=zip.CreateEntry(path);
                    using var output=file.Open();output.Write(body);
                }
                if (extra!=null) {
                    var item=zip.CreateEntry(root+extra);
                    if (link) item.ExternalAttributes=unchecked((int)0xa1ff0000);
                }
            }
            bytes.Position=0;
            var tmp=Directory.CreateTempSubdirectory("maple-extract-");
            try {
                PetUpdate.Extract(bytes,asset,tmp.FullName,CancellationToken.None);
                Check(tmp.GetFiles("*",SearchOption.AllDirectories).Length==2,"extract only the app");
            }
            finally {tmp.Delete(true);}
        }
        Extract();
        Check(Invalid(()=>Extract("../escape")),"reject parent path");
        Check(Invalid(()=>Extract(@"a\b")),"reject backslash");
        Check(Invalid(()=>Extract("link",true)),"reject linked file");
    }
}
