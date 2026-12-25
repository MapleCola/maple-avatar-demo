using System;
using System.Collections.Generic;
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

// WPF and the Mac bridge share the same catalog for notifications and installation.
internal sealed class PetUpdate
{
    internal const string Title = "메이플 파트너";
    internal const string LegacyTitle = "메이플 펫";
#if PET_MAC
    private const string Platform = "mac-arm64";
    private const string Extension = ".app";
#else
    private const string Platform = "win-x64";
    private const string Extension = ".exe";
#endif
    internal const string Product = Title + Extension;
    internal const string LegacyProduct = LegacyTitle + Extension;
    private const string Repo = "MapleCola/maple-avatar-demo";
    private const int PageSize = 50, MaxPages = 8;
    private const string Releases = "https://api.github.com/repos/" + Repo + "/releases?per_page=";
    private static string Package(string version) => $"Maple-Partner-{version}-{Platform}";
    internal sealed record Asset(string Version, string Url, long Size, string Digest, bool Legacy=false)
    {
        public string Root => Package(Version) + "/";
    }

    internal sealed record Status(string State, string Text, string Stage = "", string Version = "")
    {
        internal bool Legacy { get; init; }
    }
    private volatile Status status = new("busy", "확인 중");
    public Status Progress => status;
    private readonly CancellationTokenSource cancel = new();
    public Task Completion { get; }
    public void Cancel() => cancel.Cancel();

    public PetUpdate(Version current, string parent) : this(current, parent, null) { }

    internal PetUpdate(Version current, string parent, HttpMessageHandler? handler)
    {
        Completion = Task.Run(() => Run(current, parent, handler));
    }

    internal static Asset? Select(string json, Version current)
    {
        using var doc = JsonDocument.Parse(json);
        // Keep a strict single-release check for the offline packaging probe.
        if (doc.RootElement.ValueKind == JsonValueKind.Object) return ReadRelease(doc.RootElement, current);
        var catalog = new Catalog(current);
        catalog.Add(doc.RootElement);
        return catalog.Best;
    }

    private sealed class Catalog(Version current)
    {
        private readonly Dictionary<Version, Asset?> versions = new();
        public Asset? Best => versions.OrderByDescending(x => x.Key).Select(x => x.Value).FirstOrDefault(x => x != null);

        public void Add(JsonElement page)
        {
            if (page.ValueKind != JsonValueKind.Array) throw new InvalidDataException();
            foreach (var row in page.EnumerateArray())
            {
                Asset? candidate;
                try { candidate = ReadRelease(row, current); }
                catch (InvalidDataException) { continue; } // Unrelated or incomplete historical entries.
                if (candidate == null) continue;
                var version = Version.Parse(candidate.Version);
                // Publishing during pagination can repeat a row. Never choose between conflicting copies.
                if (!versions.TryAdd(version, candidate) && versions[version] != candidate)
                    versions[version] = null;
            }
        }
    }

    private static string? Text(JsonElement row, string key) =>
        row.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static Asset? ReadRelease(JsonElement release, Version current)
    {
        if (release.ValueKind != JsonValueKind.Object ||
            !release.TryGetProperty("draft", out var draft) || draft.ValueKind != JsonValueKind.False ||
            !release.TryGetProperty("prerelease", out var preview) || preview.ValueKind != JsonValueKind.False ||
            release.TryGetProperty("published_at", out _) && string.IsNullOrEmpty(Text(release, "published_at")) ||
            Text(release, "tag_name") is not string tag || !tag.StartsWith('v') ||
            !Version.TryParse(tag[1..], out var next) || next.Build < 0 || next.Revision >= 0 || tag != "v" + next)
            throw new InvalidDataException();
        // Pet 1.x owns /latest and v1.23.1 is its transition build. Other Partner 1.x tags remain valid.
        if (next <= current || tag == "v1.23.1") return null;
        if (!release.TryGetProperty("assets", out var entries) || entries.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException();
        var name = Package(next.ToString()) + ".zip";
        var url = $"https://github.com/{Repo}/releases/download/{tag}/{name}";
        bool pet = false;
        Asset? result = null;
        foreach (var entry in entries.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object) continue;
            string? leaf = Text(entry, "name");
            if (leaf == $"Maple-Pet-{next}-{Platform}.zip") pet = true;
            if (leaf != name) continue;
            string? digest = Text(entry, "digest");
            if (result != null || !entry.TryGetProperty("size", out var size) ||
                size.ValueKind != JsonValueKind.Number || !size.TryGetInt64(out long bytes) ||
                bytes is <= 0 or > 192 * 1024 * 1024 || Text(entry, "state") != "uploaded" ||
                Text(entry, "browser_download_url") != url ||
                digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal) ||
                !digest[7..].All(Uri.IsHexDigit)) throw new InvalidDataException();
            result = new(next.ToString(), url, bytes, digest[7..]);
        }
        if (result == null && !pet) throw new InvalidDataException();
        return result;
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
                if (url.StartsWith(Releases, StringComparison.Ordinal) || uri.Scheme != "https" || !uri.IsDefaultPort || uri.UserInfo != "" ||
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
        var catalog = new Catalog(current);
        for (int page = 1; page <= MaxPages; page++)
        {
            token.ThrowIfCancellationRequested();
            // Reconstruct each URL. A Link header never controls the host or query parameters.
            string url = Releases + PageSize + (page == 1 ? "" : "&page=" + page);
            using var response = await Fetch(http, url, token);
            await response.Content.LoadIntoBufferAsync(2 * 1024 * 1024).WaitAsync(token);
            using var doc = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
            catalog.Add(doc.RootElement);
            bool more = response.Headers.TryGetValues("Link", out var links)
                ? links.Any(x => x.Contains("rel=\"next\"", StringComparison.OrdinalIgnoreCase))
                : doc.RootElement.GetArrayLength() == PageSize;
            if (!more) return catalog.Best;
        }
        throw new InvalidDataException(); // Don't install from an incomplete or looping catalog.
    }

    // Owned by the app, not a view. Only the metadata request runs off the UI context.
    internal sealed class StartupNotice
    {
        private readonly CancellationTokenSource cancelled = new();
        private int started;
        public string? Available { get; private set; } // null until a release has been checked successfully

        public void Cancel() => cancelled.Cancel();

        public async Task CheckOnce(Version current, Action notify, HttpMessageHandler? handler = null)
        {
            if (cancelled.IsCancellationRequested || Interlocked.Exchange(ref started, 1) != 0) return;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancelled.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(8));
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

    private async Task Run(Version current, string parent, HttpMessageHandler? handler)
    {
        string? stage = null;
        string available = "";
        Status Failure(string text) => new("error", text, Version: available);
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel.Token);
            timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var http = Client(current, handler);
            var asset = await LatestAsset(http, current, timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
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
            status = new("ready", "설치 준비 중", stage, asset.Version) { Legacy=asset.Legacy };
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
        if (asset.Legacy) throw new InvalidDataException();
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, leaveOpen:true);
        if (zip.Entries.Count is 0 or > 2048) throw new InvalidDataException();
        long remaining = 512L * 1024 * 1024;
        var root = asset.Root;
        var buffer = new byte[65536];
        foreach (var entry in zip.Entries)
        {
            token.ThrowIfCancellationRequested();
            string path = entry.FullName.Normalize(NormalizationForm.FormC);
            if (!path.StartsWith(root, StringComparison.Ordinal) || path.Contains('\\') ||
                path.Contains(':') || path.Contains('\0') || path.Split('/').Any(x => x is "" or "." or "..") ||
                ((entry.ExternalAttributes >> 16) & 0xf000) is not (0 or 0x8000)) throw new InvalidDataException();
            var relative = path[root.Length..];
#if PET_MAC
            if (!relative.StartsWith(Product + "/Contents/", StringComparison.Ordinal)) continue;
#else
            if (relative != Product) continue;
#endif
            if (entry.Length > remaining) throw new InvalidDataException();
            remaining -= entry.Length;
            // Both installers read exactly one canonical staged product.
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
