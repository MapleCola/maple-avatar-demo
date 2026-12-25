using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;

namespace Avatar;
internal static partial class Checks
{
    private const string ReleasesEndpoint="https://api.github.com/repos/MapleCola/maple-avatar-demo/releases?per_page=50";
    sealed class ReleaseHandler(Func<CancellationToken,Task<string>> payload) : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Requests.Add($"{request.Method} {request.RequestUri}");
            return new(System.Net.HttpStatusCode.OK) { Content=new StringContent("["+await payload(token)+"]") };
        }
    }

    sealed class UpdateTransport(Func<int,CancellationToken,Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        public List<string> Requests { get; } = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
        {
            Requests.Add(request.RequestUri!.AbsoluteUri);
            return reply(Requests.Count,token);
        }
    }

    static async Task CheckPartnerPages(Version current,string old,string bridge,string next,string pending)
    {
        static HttpResponseMessage Page(string rows,bool more=false)
        {
            var response=new HttpResponseMessage {Content=new StringContent("["+rows+"]")};
            if(more)response.Headers.Add("Link","<https://api.github.com/repositories/42/releases?page=2>; rel=\"next\"");
            return response;
        }
        var client=new UpdateTransport((n,_)=>Task.FromResult(n==1 ? Page(old+","+bridge,true):Page(next)));
        var notice=new PetUpdate.StartupNotice();
        int notifications=0;
        await notice.CheckOnce(current,()=>notifications++,client);
        await notice.CheckOnce(current,()=>notifications++,client);
        Check(notice.Available=="0.23.1" && notifications==1 &&
            client.Requests.SequenceEqual(new[]{ReleasesEndpoint,ReleasesEndpoint+"&page=2"}),
            "one startup check scans past a bridge-only page using the fixed repository");

        var concurrent=new PetUpdate.StartupNotice();
        int requests=0,callbacks=0;
        var race=new UpdateTransport((_,_)=>{
            Interlocked.Increment(ref requests);
            return Task.FromResult(Page(next));
        });
        await Task.WhenAll(Enumerable.Range(0,12).Select(_=>Task.Run(()=>
            concurrent.CheckOnce(current,()=>Interlocked.Increment(ref callbacks),race))));
        Check(concurrent.Available=="0.23.1" && requests==1 && callbacks==1,
            "simultaneous startup signals trigger only one check and notification");

        var full=new UpdateTransport((n,_)=>Task.FromResult(n==1 ?
            Page(string.Join(",",Enumerable.Repeat(old,50))):Page(next)));
        var overflow=new PetUpdate.StartupNotice();
        await overflow.CheckOnce(current,()=>{},full);
        Check(overflow.Available=="0.23.1" && full.Requests.Count==2,
            "a full page without a next link cannot hide an older publication date");
        var overlap=new UpdateTransport((n,_)=>Task.FromResult(n==1 ? Page(pending,true) :
            Page(next+","+pending.Replace("1024","2048"))));
        var repeated=new PetUpdate.StartupNotice();
        await repeated.CheckOnce(current,()=>{},overlap);
        Check(repeated.Available=="0.23.1","conflicting release copies across pages cannot win");

        var interrupted=new UpdateTransport((n,_)=>n==1 ? Task.FromResult(Page(next,true)) :
            Task.FromException<HttpResponseMessage>(new HttpRequestException()));
        var offline=new PetUpdate.StartupNotice();
        await offline.CheckOnce(current,()=>notifications++,interrupted);
        await offline.CheckOnce(current,()=>notifications++,interrupted);
        Check(offline.Available==null && notifications==1 && interrupted.Requests.Count==2,
            "an interrupted list is never used or retried automatically");
        var endless=new UpdateTransport((_,_)=>Task.FromResult(Page(next,true)));
        var loop=new PetUpdate.StartupNotice();
        await loop.CheckOnce(current,()=>notifications++,endless);
        Check(loop.Available==null && notifications==1 && endless.Requests.Count==8,
            "a looping catalog stops without offering a partial result");
        var forwarded=new UpdateTransport((_,_)=>Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.Found){
            Headers={Location=new Uri("https://github.com/MapleCola/maple-avatar-demo/releases/latest")}
        }));
        var other=new PetUpdate.StartupNotice();
        await other.CheckOnce(current,()=>notifications++,forwarded);
        Check(forwarded.Requests.Count==1 && other.Available==null && notifications==1,
            "metadata requests never redirect to the legacy feed");

        var parent=Directory.CreateTempSubdirectory("partner-check-");
        try
        {
            using var stream=new MemoryStream();
            using(var archive=new ZipArchive(stream,ZipArchiveMode.Create,true))
                foreach(var leaf in new[]{"Info.plist","MacOS/MapleAvatar"}){
                    using var file=archive.CreateEntry("Maple-Partner-0.23.1-mac-arm64/메이플 파트너.app/Contents/"+leaf).Open();
                    file.Write([1,2,3]);
                }
            byte[] payload=stream.ToArray();
            string ready=next.Replace("1024",payload.Length.ToString())
                .Replace(new string('a',64),Convert.ToHexString(SHA256.HashData(payload)));
            var download=new UpdateTransport((n,_)=>Task.FromResult(n switch {
                1=>Page(bridge,true), 2=>Page(ready),
                _=>new HttpResponseMessage {Content=new ByteArrayContent(payload)}
            }));
            var job=new PetUpdate(current,parent.FullName,download);
            await job.Completion;
            var result=job.Progress;
            Check(result is {State:"ready",Version:"0.23.1",Legacy:false} &&
                File.Exists(Path.Combine(result.Stage,PetUpdate.Product,"Contents","MacOS","MapleAvatar")) &&
                download.Requests.SequenceEqual(new[]{ReleasesEndpoint,ReleasesEndpoint+"&page=2",
                "https://github.com/MapleCola/maple-avatar-demo/releases/download/v0.23.1/Maple-Partner-0.23.1-mac-arm64.zip"}),
                "the shared update job downloads and stages only the verified Partner archive");
            PetUpdate.Discard(result.Stage);
            var after=new UpdateTransport((_,_)=>Task.FromResult(Page(bridge+","+ready)));
            var restart=new PetUpdate(new Version(0,23,1),parent.FullName,after);
            await restart.Completion;
            Check(restart.Progress.State=="current" && after.Requests.Count==1 && !parent.EnumerateFileSystemInfos().Any(),
                "restarting the installed version never downloads itself or the Pet bridge");

            var started=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var delayed=new UpdateTransport(async(n,token)=>{
                if(n==1)return Page(ready);
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite,token);
                throw new InvalidOperationException();
            });
            var cancel=new PetUpdate(current,parent.FullName,delayed);
            await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
            cancel.Cancel();
            await cancel.Completion.WaitAsync(TimeSpan.FromSeconds(3));
            Check(cancel.Progress is {State:"cancelled",Version:"0.23.1"} && delayed.Requests.Count==2 &&
                !parent.EnumerateFileSystemInfos().Any(),"cancelling a download removes staging and never retries");
            payload[0]^=1;
            var tampered=new UpdateTransport((n,_)=>Task.FromResult(n==1 ? Page(ready):
                new HttpResponseMessage {Content=new ByteArrayContent(payload)}));
            var bad=new PetUpdate(current,parent.FullName,tampered);
            await bad.Completion;
            Check(bad.Progress is {State:"error",Version:"0.23.1"} && tampered.Requests.Count==2 &&
                !parent.EnumerateFileSystemInfos().Any(),"an invalid package cannot install or leave staged files");
        }
        finally {parent.Delete(true);}
    }

    static async Task CheckNotice(Version current, string good)
    {
        var notice=new PetUpdate.StartupNotice();
        int changes=0;
        void Changed()=>changes++;
        var handler=new ReleaseHandler(_=>Task.FromResult(good));
        await notice.CheckOnce(current,Changed,handler);
        await notice.CheckOnce(current,Changed,handler);
        Check(handler.Requests.SequenceEqual(new[]{"GET "+ReleasesEndpoint}),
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
            bool valid = payload != null && payload!="broken";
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
        static string Payload(string tag, string digest, bool draft=false, bool preview=false, string[]? packages=null) {
            var assets=(packages ?? ["Maple-Partner"]).Select(prefix=>{
                string name=$"{prefix}-{tag[1..]}-mac-arm64.zip";
                return new { name, size=1024, digest, state="uploaded",browser_download_url=$"https://github.com/MapleCola/maple-avatar-demo/releases/download/{tag}/{name}" };
            });
            return JsonSerializer.Serialize(new {tag_name=tag,draft,prerelease=preview,assets});
        }
        string hash="sha256:"+new string('a',64);
        var good=Payload("v1.20.0",hash);
        CheckNotice(current,good).GetAwaiter().GetResult();
        static bool Invalid(Action action) {
            try {action();return false;} catch(InvalidDataException){return true;}
        }
        Check(PetUpdate.Select(good,current)?.Version=="1.20.0","newer stable Mac release");
        var trial=new Version(0,23,0);
        Check(PetUpdate.Select(Payload("v1.23.0",hash,packages:["Maple-Pet"]),trial)==null &&
            PetUpdate.Select(Payload("v1.20.0",hash,packages:["Maple-Pet"]),trial)==null,
            "Partner 0.x never offers the old Pet 1.x release");
        foreach(string tag in new[]{"v0.23.0","v0.22.9"})
            Check(PetUpdate.Select(Payload(tag,hash,packages:["Maple-Partner"]),trial)==null,
                "Partner skips equal or earlier "+tag);
        foreach(string tag in new[]{"v0.23.1","v0.24.0","v1.0.0"})
            Check(PetUpdate.Select(Payload(tag,hash,packages:["Maple-Pet","Maple-Partner"]),trial)
                    is {Legacy:false} offered && offered.Version==tag[1..],
                "Partner accepts its own next version "+tag);
        Check(PetUpdate.Select(Payload("v0.24.0",hash,packages:["Maple-Partner"]),new Version(1,23,0))==null,
            "the numeric Pet version 1.23.0 cannot directly select a 0.x release");
        static string ListOf(params string[] rows) => "[" + string.Join(",", rows) + "]";
        string next=Payload("v0.23.1",hash);
        string bridge=Payload("v1.23.1",hash,packages:["Maple-Pet"]);
        string past=Payload("v1.23.0",hash,packages:["Maple-Pet"]);
        string newer=Payload("v0.23.10",hash);
        string legacy=Payload("v0.24.1",hash,packages:["Maple-Pet"]);
        Check(PetUpdate.Select(ListOf(past,bridge,legacy,next),trial)?.Version=="0.23.1",
            "a newer Pet bridge and Pet-only archives never outrank Partner");
        Check(PetUpdate.Select(ListOf(next,Payload("v1.23.1",hash)),trial)?.Version=="0.23.1",
            "the reserved migration tag cannot become a Partner update");
        Check(PetUpdate.Select(ListOf(newer,Payload("v0.23.9",hash),next),trial)?.Version=="0.23.10",
            "version ordering is numeric and independent of publication order");
        Check(PetUpdate.Select(ListOf(bridge,Payload("v1.0.0",hash),newer),trial)?.Version=="1.0.0",
            "a later genuine Partner 1.x release is eligible");
        Check(PetUpdate.Select(ListOf(bridge,past,legacy),trial)==null &&
            PetUpdate.Select(ListOf(bridge,legacy),current)==null,
            "Partner clients never select legacy-only packages");
        string pending=Payload("v0.25.0",hash);
        CheckPartnerPages(trial,past,bridge,next,pending).GetAwaiter().GetResult();
        foreach(var (reason,bad) in new[]{
            ("null entry","null"),("missing fields","{}"),("invalid tag type",pending.Replace("\"v0.25.0\"","7")),
            ("nonstandard old tag",Payload("v1.24.0-beta",hash)),("draft",Payload("v1.24.0",hash,true)),
            ("preview",Payload("v1.24.0",hash,false,true)),("incomplete upload",pending.Replace("uploaded","starter")),
            ("empty file",pending.Replace("1024","0")),("oversized file",pending.Replace("1024","201326593")),
            ("invalid file length",pending.Replace("1024","1.2")),("invalid digest",pending.Replace("sha256:","bad:")),
            ("other platform",pending.Replace("mac-arm64","win-x64")),("other host",pending.Replace("github.com","other.example")),
            ("pending publication",pending.Replace("\"assets\":","\"published_at\":null,\"assets\":")),
            ("duplicate attachment",Payload("v0.26.0",hash,packages:["Maple-Partner","Maple-Partner"]))})
            Check(PetUpdate.Select(ListOf(bad,next),trial)?.Version=="0.23.1",
                "the newest complete Partner release is still found after a "+reason);
        Check(PetUpdate.Select(ListOf(next,newer,newer),trial)?.Version=="0.23.10" &&
            PetUpdate.Select(ListOf(next,newer,newer.Replace("1024","2048")),trial)?.Version=="0.23.1",
            "identical overlapping rows deduplicate and conflicting versions are ineligible");
        var partner=PetUpdate.Select(Payload("v1.20.0",hash,packages:["Maple-Partner"]),current)!;
        Check(partner.Root=="Maple-Partner-1.20.0-mac-arm64/" && PetUpdate.Product=="메이플 파트너.app",
            "new Mac release uses the partner package and installed bundle name");
        foreach(var pair in new[]{new[]{"Maple-Pet","Maple-Partner"},new[]{"Maple-Partner","Maple-Pet"}})
            Check(PetUpdate.Select(Payload("v1.20.0",hash,packages:pair),current)==partner,
                "partner wins over its compatibility package in either order");
        var duplicate=Payload("v1.20.0",hash,packages:["Maple-Pet","Maple-Partner","Maple-Partner"]);
        Check(Invalid(()=>PetUpdate.Select(duplicate,current)),"duplicate primary packages cannot fall back to the legacy archive");
        var wrongUrl=Payload("v1.20.0",hash,packages:["Maple-Pet","Maple-Partner"])
            .Replace("/v1.20.0/Maple-Partner","/v1.20.0/unexpected");
        Check(Invalid(()=>PetUpdate.Select(wrongUrl,current)),"an invalid partner URL cannot downgrade to a valid legacy package");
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

        void Extract(string? extra=null, bool link=false, PetUpdate.Asset? release=null, string name="메이플 파트너.app") {
            release??=asset;
            using var bytes=new MemoryStream();
            string root=release.Root+name+"/Contents/";
            using (var zip=new ZipArchive(bytes,ZipArchiveMode.Create,leaveOpen:true)) {
                foreach (var path in new[]{root+"Info.plist",root+"MacOS/MapleAvatar",release.Root+"사용법.md"}) {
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
                PetUpdate.Extract(bytes,release,tmp.FullName,CancellationToken.None);
                Check(tmp.GetFiles("*",SearchOption.AllDirectories).Length==2 &&
                    File.Exists(Path.Combine(tmp.FullName,"메이플 파트너.app","Contents","MacOS","MapleAvatar")),
                    "stage only the requested app at the partner installer path");
            }
            finally {tmp.Delete(true);}
        }
        Extract();
        Extract(release:partner,name:"메이플 파트너.app");
        Extract(release:partner,name:"메이플 파트너.app".Normalize(System.Text.NormalizationForm.FormD));
        Check(Invalid(()=>Extract(release:partner,name:"메이플 펫.app")) &&
            Invalid(()=>Extract(release:partner with {Legacy=true},name:"메이플 펫.app")),
            "the bundle name must match its selected package");
        Check(Invalid(()=>Extract("../escape")),"reject parent path");
        Check(Invalid(()=>Extract(@"a\b")),"reject backslash");
        Check(Invalid(()=>Extract("link",true)),"reject linked file");
    }
}
