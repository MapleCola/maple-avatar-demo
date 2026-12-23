using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

// Shared by WPF and the Mac bridge. Only a foreground button press creates a job.
internal sealed class PetUpdate
{
#if PET_MAC
    private const string Platform = "mac-arm64";
    internal const string Product = "메이플 펫.app";
#else
    private const string Platform = "win-x64";
    internal const string Product = "메이플 펫.exe";
#endif
    private const string Repo = "MapleCola/maple-avatar-demo";
    private const string Latest = "https://api.github.com/repos/" + Repo + "/releases/latest";
    internal sealed record Asset(string Version, string Url, long Size, string Digest)
    {
        public string Root => $"Maple-Pet-{Version}-{Platform}/";
    }

    internal sealed record Status(string State, string Text, string Stage = "", string Version = "");
    private volatile Status status = new("busy", "확인 중");
    public Status Progress => status;
    private readonly CancellationTokenSource cancel = new();
    public Task Completion { get; }
    public void Cancel() => cancel.Cancel();

    public PetUpdate(Version current, string parent)
    {
        Completion = Task.Run(() => Run(current, parent));
    }

    internal static Asset? Select(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        var release = doc.RootElement;
        var tag = release.GetProperty("tag_name").GetString();
        if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean() ||
            tag == null || !tag.StartsWith('v') || !Version.TryParse(tag[1..], out var next) ||
            next.Build < 0 || next.Revision >= 0 || tag != "v" + next)
            throw new InvalidDataException();
        if (next <= current) return null;
        var name = $"Maple-Pet-{next}-{Platform}.zip";
        var url = $"https://github.com/{Repo}/releases/download/{tag}/{name}";
        Asset? result = null;
        foreach (var entry in release.GetProperty("assets").EnumerateArray())
        {
            if (entry.GetProperty("name").GetString() != name) continue;
            long bytes = entry.GetProperty("size").GetInt64();
            string? digest = entry.GetProperty("digest").GetString();
            if (result != null || bytes is <= 0 or > 192 * 1024 * 1024 ||
                entry.GetProperty("state").GetString() != "uploaded" ||
                entry.GetProperty("browser_download_url").GetString() != url ||
                digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException();
            result = new(next.ToString(), url, bytes, digest[7..]);
        }
        return result ?? throw new InvalidDataException();
    }

    private static async Task<HttpResponseMessage> Fetch(HttpClient client, string url, CancellationToken token)
    {
        var uri = new Uri(url);
        for (int hop = 0; hop < 4; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token);
            if (response.StatusCode == System.Net.HttpStatusCode.OK) return response;
            using (response)
            {
                if ((int)response.StatusCode is not (301 or 302 or 303 or 307 or 308) ||
                    response.Headers.Location is not Uri location) throw new HttpRequestException();
                uri = new Uri(uri, location);
                if (url == Latest || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo != "" ||
                    uri.Host is not ("release-assets.githubusercontent.com" or "objects.githubusercontent.com" or "github.com"))
                    throw new InvalidDataException();
            }
        }
        throw new HttpRequestException();
    }

    private static HttpClient Client(Version current, HttpMessageHandler? handler = null)
    {
        var http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        http.DefaultRequestHeaders.UserAgent.ParseAdd("Maple-Pet/" + current);
        return http;
    }

    private static async Task<Asset?> LatestAsset(HttpClient http, Version current, CancellationToken token)
    {
        using var response = await Fetch(http, Latest, token);
        await response.Content.LoadIntoBufferAsync(1024 * 1024).WaitAsync(token);
        return Select(await response.Content.ReadAsStringAsync(token), current);
    }

    // Owned by the app, not a view. Only the metadata request runs off the UI context.
    internal sealed class StartupNotice
    {
        private CancellationTokenSource? pending;
        private bool started;
        public string? Available { get; private set; } // null until a release has been checked successfully

        public void Cancel()
        {
            started = true;
            pending?.Cancel();
        }

        public async Task CheckOnce(Version current, Action notify, HttpMessageHandler? handler = null)
        {
            if (started) return;
            started = true;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            pending = timeout;
            Asset? asset;
            try
            {
                asset = await Task.Run(async () =>
                {
                    using var http = Client(current, handler);
                    return await LatestAsset(http, current, timeout.Token);
                }, timeout.Token);
            }
            catch (Exception) { return; } // The button can retry explicitly, even if launch was offline.
            finally { pending = null; }
            if (timeout.IsCancellationRequested) return;
            Available = asset?.Version ?? "";
            notify();
        }

        // Manual checks take priority. Keep a known update if the download fails or is cancelled.
        public bool Observe(Status result)
        {
            if (result.State != "current" && result.Version.Length == 0) return false;
            if (Available == result.Version) return false;
            Available = result.Version;
            return true;
        }
    }

    private async Task Run(Version current, string parent)
    {
        string? stage = null;
        string available = "";
        Status Failure(string text) => new("error", text, Version: available);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var http = Client(current);
            var asset = await LatestAsset(http, current, timeout.Token);
            if (asset == null) { status = new("current", "새 버전 없음"); return; }
            available = asset.Version;
            timeout.CancelAfter(TimeSpan.FromMinutes(4));
            status = new("busy", "받는 중 0%");
            string temp = Path.Combine(parent, ".maple-pet-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(temp)) throw new IOException();
            if (OperatingSystem.IsWindows()) Directory.CreateDirectory(temp);
            else Directory.CreateDirectory(temp, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            stage = temp;
            using (var zip = new FileStream(Path.Combine(stage, "download.zip"), FileMode.CreateNew,
                       FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose))
            {
                using var response = await Fetch(http, asset.Url, timeout.Token);
                if (response.Content.Headers.ContentLength is long n && n != asset.Size) throw new InvalidDataException();
                using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
                await CopyVerified(source, zip, asset, p => status = new("busy", $"받는 중 {p}%"), timeout.Token);
                status = new("busy", "파일 확인 중");
                Extract(zip, asset, stage, timeout.Token);
            }
            timeout.Token.ThrowIfCancellationRequested();
            status = new("ready", "설치 준비 중", stage, asset.Version);
            stage = null; // The platform installer owns this directory from here.
        }
        catch (OperationCanceledException) { status = cancel.IsCancellationRequested ? new("cancelled", "", Version: available) : Failure("응답 시간 초과"); }
        catch (HttpRequestException) { status = Failure("연결 실패 · 다시 시도"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { status = Failure("설치 폴더·공간 확인"); }
        catch (Exception) { status = Failure("업데이트 파일 확인 실패"); }
        finally
        {
            if (stage != null) Discard(stage);
        }
    }

    internal static async Task CopyVerified(Stream input, Stream output, Asset asset, Action<int> progress, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[65536];
        long total = 0;
        int last = -1, read;
        while ((read = await input.ReadAsync(buffer, token)) > 0)
        {
            total += read;
            if (total > asset.Size) throw new InvalidDataException();
            hash.AppendData(buffer, 0, read);
            await output.WriteAsync(buffer.AsMemory(0, read), token);
            int pct = (int)(total * 100 / asset.Size);
            if (pct != last) progress(last = pct);
        }
        if (total != asset.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(asset.Digest, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException();
        output.Position = 0;
    }

    // Only create regular files belonging to the one expected app. Never unpack
    // release notes, links, device nodes or paths supplied outside the package.
    internal static void Extract(Stream stream, Asset asset, string stage, CancellationToken token)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen:true);
        if (zip.Entries.Count is 0 or > 2048) throw new InvalidDataException();
        long remaining = 512L * 1024 * 1024;
        var buffer = new byte[65536];
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string path = entry.FullName.Normalize(NormalizationForm.FormC);
            if (!path.StartsWith(asset.Root, StringComparison.Ordinal) || path.Contains('\\') ||
                path.Contains(':') || path.Contains('\0') || path.Split('/').Any(x => x is "" or "." or "..") ||
                ((entry.ExternalAttributes >> 16) & 0xf000) is not (0 or 0x8000)) throw new InvalidDataException();
            var relative = path[asset.Root.Length..];
#if PET_MAC
            if (!relative.StartsWith(Product + "/Contents/", StringComparison.Ordinal)) continue;
#else
            if (relative != Product) continue;
#endif
            if (entry.Length > remaining) throw new InvalidDataException();
            remaining -= entry.Length;
            var target = Path.Combine(stage, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var file = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var input = entry.Open();
            long count = 0;
            int size;
            while ((size = input.Read(buffer)) > 0)
            {
                token.ThrowIfCancellationRequested();
                if ((count += size) > entry.Length) throw new InvalidDataException();
                file.Write(buffer, 0, size);
            }
            if (count != entry.Length) throw new InvalidDataException();
#if PET_MAC
            if ((entry.ExternalAttributes & (0x40 << 16)) != 0 && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                    UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
#endif
        }
#if PET_MAC
        if (!File.Exists(Path.Combine(stage, Product, "Contents", "MacOS", "MapleAvatar")) ||
            !File.Exists(Path.Combine(stage, Product, "Contents", "Info.plist"))) throw new InvalidDataException();
#else
        if (!File.Exists(Path.Combine(stage, Product))) throw new InvalidDataException();
#endif
    }

    internal static void Discard(string stage)
    {
        try { Directory.Delete(stage, recursive:true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
