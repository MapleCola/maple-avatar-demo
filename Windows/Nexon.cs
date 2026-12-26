using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

internal enum Problem { Invalid, Connection, Limit, Account }
internal sealed class LoadError(string message, Problem kind = Problem.Invalid) : Exception(message)
{
    public Problem Kind => kind;
}

internal sealed record Character(string Id, string Name, string World, string Job, int Level)
{
    public string LevelLabel => $"Lv. {Level}";
    public string JobLabel => string.IsNullOrWhiteSpace(Job) || Job=="—" ? "직업 미확인" : Job;
}

// Keep the API key separate from the objects bound to list rows.
internal sealed class Roster(string key, Character[] members)
{
    public Character[] Members => members;
    public Selection Choose(Character member)
    {
        if (!Members.Contains(member)) throw new LoadError("목록에서 캐릭터를 선택해 주세요.");
        return new Selection(member.Name, key, member.World, member.Id, member.JobLabel, member.Level);
    }
}

internal sealed class Selection(string name, string key, string world, string id, string job = "", int level = 0)
{
    // Ephemeral identity for a schedule request. No key or character data is copied.
    internal object ScheduleOwner { get; } = new();
    public string Name => name;
    public string Key => key;
    public string World => world;
    public string Id => id;
    public string Job => job;
    public int Level => level;
    public static bool ValidId(string? value) => value is { Length: > 0 and <= 256 }
        && value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static void ValidateKey(string key)
    {
        if (key.Length is < 1 or > 512 || key.Any(c => c < 33 || c > 126))
            throw new LoadError("올바른 NEXON Open API 키를 입력해 주세요.");
    }

    public static string ReadKey(string path)
    {
        try
        {
            if (new FileInfo(path).Length > 4096) throw new LoadError("API 키 파일을 확인해 주세요.");
            var key = File.ReadAllText(path).Trim();
            ValidateKey(key);
            return key;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new LoadError("API 키 파일을 열 수 없습니다.");
        }
    }
}

internal sealed partial class Nexon : IDisposable
{
    // A group shares the two request streams available to a legacy pair.
    // Waiting for a slot is cancellable and does not consume HTTP timeout.
    internal const int RequestIntervalMs = 225;
    internal sealed class RequestPool
    {
        // All live clients in this process share the development-key budget.
        // Never use the key itself as a dictionary key or keep a call log.
        internal static readonly RequestPool Shared = new();
        private readonly SemaphoreSlim slots = new(2, 2);
        private readonly SemaphoreSlim authenticated = new(5, 5);
        public async Task Enter(bool usesKey, CancellationToken token)
        {
            // Queued roster reads must not occupy both network slots while
            // the app could still be drawing a previously selected avatar.
            if (usesKey) await authenticated.WaitAsync(token).ConfigureAwait(false);
            try { await slots.WaitAsync(token).ConfigureAwait(false); }
            catch
            {
                if (usesKey) authenticated.Release();
                throw;
            }
        }
        public async Task ReleaseAfterInterval(bool usesKey)
        {
            await Task.Delay(RequestIntervalMs).ConfigureAwait(false);
            slots.Release();
            if (!usesKey) return;
            // A slow response can only slow the next group down. Static
            // artwork still uses the original two throttled streams.
            await Task.Delay(1050 - RequestIntervalMs).ConfigureAwait(false);
            authenticated.Release();
        }
    }

    private const string Host = "https://open.api.nexon.com";
    private const string Look = Host + "/static/maplestory/character/look/";
    private readonly HttpClient client;
    private readonly RequestPool? requests;
    private CharacterLook? connected;
    public Nexon(HttpMessageHandler? handler = null, RequestPool? requests = null)
    {
        this.requests = requests ?? (handler == null ? RequestPool.Shared : null);
        client = new HttpClient(handler ?? new HttpClientHandler
        {
            UseCookies = false, AllowAutoRedirect = false, MaxConnectionsPerServer = 1
        }) { Timeout = TimeSpan.FromSeconds(16), MaxResponseContentBufferSize = 2_000_000 };
    }

    private async Task<byte[]> Fetch(string url, string? key, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (key != null) request.Headers.Add("x-nxopen-api-key", key);
        if (requests != null) await requests.Enter(key != null, ct).ConfigureAwait(false);
        try
        {
            ct.ThrowIfCancellationRequested();
            using var response = await client.SendAsync(request, ct).ConfigureAwait(false);
            switch ((int)response.StatusCode)
            {
                case 200: return await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
                case 429: throw new LoadError("호출 한도에 도달했습니다. 잠시 후 다시 시도하세요.", Problem.Limit);
                case 401 or 403 when key != null: throw new LoadError("API 키와 조회 권한을 확인해 주세요.",Problem.Account);
                case 408 or >= 500: throw Connection();
                default: throw new LoadError(key == null ? "이미지 누락" :
                    url.EndsWith("/character/list", StringComparison.Ordinal) ? "목록을 조회할 수 없습니다. 본인 계정의 API 키를 확인해 주세요." :
                    "캐릭터 기본 정보 조회에 실패했습니다.");
            }
        }
        catch (Exception ex) when (!ct.IsCancellationRequested && ex is HttpRequestException or TaskCanceledException or IOException)
        {
            throw Connection();
        }
        finally
        {
            // The existing character loader's own inter-frame pause overlaps
            // this one. A cancelled or failing read cannot bypass the limit.
            if (requests != null) _ = requests.ReleaseAfterInterval(key != null);
        }
        static LoadError Connection() => new("넥슨에 연결할 수 없습니다.", Problem.Connection);
    }

    public async Task<Roster> ListCharacters(string key, CancellationToken ct)
    {
        Selection.ValidateKey(key);
        ct.ThrowIfCancellationRequested();
        var data = await Fetch(Host + "/maplestory/v1/character/list", key, ct);
        ct.ThrowIfCancellationRequested();
        try
        {
            using var json = JsonDocument.Parse(data);
            var members = new List<Character>();
            var accounts = json.RootElement.GetProperty("account_list");
            foreach (var account in accounts.EnumerateArray())
            {
                var characters = account.GetProperty("character_list");
                if (characters.ValueKind == JsonValueKind.Null) continue;
                foreach (var item in characters.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object) continue;
                    string Field(string name) => item.TryGetProperty(name, out var v) &&
                        v.ValueKind == JsonValueKind.String ? v.GetString()!.Trim() : "";
                    string id = Field("ocid"), name = Field("character_name"), world = Field("world_name");
                    if (!Selection.ValidId(id) || name.Length is 0 or > 32 || world.Length == 0 ||
                        !item.TryGetProperty("character_level", out var value) ||
                        !int.TryParse(value.ToString(), NumberStyles.None, CultureInfo.InvariantCulture, out int level) ||
                        level <= 0) continue;
                    string job = Field("character_class");
                    members.Add(new(id, name, world, job.Length == 0 ? "—" : job, level));
                }
            }
            var korean = StringComparer.Create(CultureInfo.GetCultureInfo("ko-KR"), false);
            var top = members.OrderByDescending(c => c.Level).ThenBy(c => c.Name, korean)
                .ThenBy(c => c.World, korean).ThenBy(c => c.Id, StringComparer.Ordinal)
                .DistinctBy(c => c.Id).Take(10).ToArray();
            if (top.Length == 0) throw new LoadError("조회 가능한 캐릭터가 없습니다. 본인 계정의 키를 확인해 주세요.");
            return new Roster(key, top);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException)
        {
            throw new LoadError("캐릭터 목록 응답을 읽을 수 없습니다. 잠시 후 다시 시도해 주세요.");
        }
    }

    public async Task Connect(Selection input, CancellationToken ct)
    {
        connected = null;
        connected = await ReadLook(input, null, TimeProvider.System, ct);
    }

    public Task<Frame> Load(Slot slot, CancellationToken ct) =>
        LoadLook(connected, slot, ct);

    public async Task<ScheduleData> ReadScheduler(Selection input, CancellationToken ct)
    {
        Selection.ValidateKey(input.Key);
        if (!Selection.ValidId(input.Id)) throw new LoadError("캐릭터 정보를 확인해 주세요.");
        ct.ThrowIfCancellationRequested();
        var url = Host + "/maplestory/v1/scheduler/character-state?ocid=" + Uri.EscapeDataString(input.Id);
        var data = await Fetch(url, input.Key, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return SchedulerParser.Parse(data, input);
    }

    public void Dispose() => client.Dispose();
}
