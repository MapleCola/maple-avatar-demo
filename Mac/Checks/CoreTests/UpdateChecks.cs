using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Avatar;
internal static partial class Checks
{
    sealed class ReleaseHandler(Func<CancellationToken,Task<string>> payload) : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            return new(System.Net.HttpStatusCode.OK) { Content=new StringContent(await payload(token)) };
        }
    }

    static async Task CheckNotice(Version current, string good)
    {
        var notice=new PetUpdate.StartupNotice();
        int changes=0;
        void Changed()=>changes++;
        var handler=new ReleaseHandler(_=>Task.FromResult(good));
        await notice.CheckOnce(current,Changed,handler);
        await notice.CheckOnce(current,Changed,handler);
        Check(handler.Requests.SequenceEqual(new[]{"GET https://api.github.com/repos/MapleCola/maple-avatar-demo/releases/latest"}),
            "startup reads release metadata once and never downloads");
        Check(notice.Available=="1.20.0" && changes==1,"notify once for a compatible newer release");
        Check(!notice.Observe(new("cancelled","")) && notice.Available=="1.20.0","manual cancellation keeps the known update");
        Check(notice.Observe(new("current","")) && notice.Available=="","manual check clears outdated notice");
        Check(notice.Observe(new("error","",Version:"1.21.0")) && notice.Available=="1.21.0",
            "a failed download still reports a newer compatible release");

        foreach (string? payload in new[]{good.Replace("1.20.0","1.19.0"),good.Replace("1.20.0","1.9.9"),
                 good.Replace("mac-arm64","win-x64"),"broken",null}) {
            var silent=new PetUpdate.StartupNotice();
            await silent.CheckOnce(current,Changed,new ReleaseHandler(_=>Task.FromResult(payload ?? throw new HttpRequestException())));
            bool valid = payload != null && (payload.Contains("v1.19.0") || payload.Contains("v1.9.9"));
            Check(silent.Available==(valid ? "" : null),"no dot for same, older, mismatched, invalid or offline");
        }
        var pending=new PetUpdate.StartupNotice();
        var requested=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var response=new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var check=pending.CheckOnce(current,Changed,new ReleaseHandler(_=>{requested.SetResult();return response.Task;}));
        await requested.Task.WaitAsync(TimeSpan.FromSeconds(3));
        pending.Cancel();
        pending.Observe(new("current",""));
        response.SetResult(good);
        await check;
        Check(pending.Available=="","stale startup response cannot override a manual check");
        var quitting=new PetUpdate.StartupNotice();
        quitting.Cancel();
        await quitting.CheckOnce(current,Changed,handler);
        Check(handler.Requests.Count==1 && quitting.Available==null,"no request after shutdown");
    }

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
        CheckNotice(current,good).GetAwaiter().GetResult();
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
