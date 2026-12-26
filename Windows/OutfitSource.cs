using System;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace Avatar;

// Only a candidate's coordinates and retrieval time survive parsing. A look
// must never carry level, equipment, scheduler state or API credentials.
internal sealed class CharacterLook(string path, string weapon, DateOnly? date, DateTimeOffset fetched)
{
    internal DateOnly? Date => date;
    internal DateTimeOffset FetchedAt => fetched;
    internal bool Live(DateTimeOffset now) => now>=fetched && now-fetched<TimeSpan.FromDays(30);
    internal static readonly DateOnly First = new(2023,12,21);
    internal static DateOnly Last(DateTimeOffset now) =>
        KoreanCalendar.Day(now).AddDays(KoreanCalendar.Local(now).Hour<2 ? -2:-1);
    internal static bool Available(DateOnly? day,DateTimeOffset now) =>
        day is not {} d || d>=First && d<=Last(now);
    internal static string Format(DateOnly day) => day.ToString("yyyy-MM-dd",CultureInfo.InvariantCulture);

    internal string Address(Slot slot)
    {
        // Neither a caller nor a query string from the server may inject a
        // second option. Keep frame validation in lockstep with Motion.All.
        int id=slot.Motion.Id;
        var e=slot.Emotion;
        if((uint)id>=Motion.All.Length || (uint)slot.Index>=Motion.All[id].Count ||
           e.Length is not (3 or 5) || e[0]!='E' || !char.IsAsciiDigit(e[1]) || !char.IsAsciiDigit(e[2]))
            throw new LoadError("지원하지 않는 동작이나 표정이에요.");
        int emotion=(e[1]-'0')*10+e[2]-'0';
        int last=emotion switch { 6=>2, 7 or 8 or 11 or 12 or 13 or 15 or 16 or 17 or 24=>1, _=>0 };
        if(emotion>24 || e.Length==5 && (e[3]!='.' || e[4]<'0' || e[4]>'0'+last))
            throw new LoadError("지원하지 않는 표정이에요.");
        return $"{path}?action={slot.Code}&emotion={e}{weapon}";
    }
}

internal sealed partial class Nexon
{
    // Only production clients and clients explicitly testing the shared pool
    // need the real inter-frame delay.
    internal int PictureDelay => requests==null ? 0:RequestIntervalMs;

    private static DateOnly? LookDay(JsonElement value)
    {
        if(value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)return null;
        if(value.ValueKind==JsonValueKind.String && value.GetString() is {Length:>=10 and <=33} text)
        {
            var invariant=CultureInfo.InvariantCulture;
            if(DateOnly.TryParseExact(text,"yyyy-MM-dd",invariant,DateTimeStyles.None,out var day))return day;
            // An unspecified timestamp depends on the machine's time zone.
            if(Regex.IsMatch(text,@"(Z|[+-][0-9]{2}:[0-9]{2})\z",RegexOptions.CultureInvariant) &&
               DateTimeOffset.TryParseExact(text,["yyyy-MM-dd'T'HH:mmK","yyyy-MM-dd'T'HH:mm:ssK",
                    "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"],invariant,DateTimeStyles.None,out var time))
                return KoreanCalendar.Day(time);
        }
        throw new LoadError("코디 기록의 날짜를 확인할 수 없어요.");
    }

    // Reading a candidate cannot replace the image address used by the
    // walking pet. The active feed only adopts the fully verified candidate.
    internal async Task<CharacterLook> ReadLook(Selection owner,DateOnly? date,TimeProvider clock,CancellationToken token)
    {
        Selection.ValidateKey(owner.Key);
        if(!Selection.ValidId(owner.Id) || string.IsNullOrWhiteSpace(owner.Name) || string.IsNullOrWhiteSpace(owner.World))
            throw new LoadError("캐릭터 정보를 확인해 주세요.");
        if(!CharacterLook.Available(date,clock.GetUtcNow()))
            throw new LoadError("조회할 수 있는 날짜를 선택해 주세요.");
        var url=Host+"/maplestory/v1/character/basic?ocid="+owner.Id;
        if(date is {} day)url+="&date="+CharacterLook.Format(day);
        var bytes=await Fetch(url,owner.Key,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        var received=clock.GetUtcNow();
        try
        {
            using var json=JsonDocument.Parse(bytes);
            JsonElement Field(string name)
            {
                JsonElement result=default;
                foreach(var property in json.RootElement.EnumerateObject())
                {
                    if(!property.NameEquals(name))continue;
                    if(result.ValueKind!=JsonValueKind.Undefined)throw new JsonException();
                    result=property.Value;
                }
                return result;
            }
            var actual=LookDay(Field("date"));
            if(date!=null ? actual!=date : actual!=null && actual!=KoreanCalendar.Day(received))
                throw new LoadError("요청한 날짜와 코디 기록이 일치하지 않아요.");
            if(Field("character_name").GetString()!=owner.Name || Field("world_name").GetString()!=owner.World)
                throw new LoadError("선택한 캐릭터의 기록인지 확인할 수 없어요. 이름과 월드를 확인해 주세요.");
            if(Field("ocid") is {ValueKind:not JsonValueKind.Undefined} id && id.GetString()!=owner.Id)
                throw new LoadError("선택한 캐릭터의 기록인지 확인할 수 없어요.");
            string image=Field("character_image").GetString()??"";
            var parts=image.Split('?',2);
            var path=parts[0];
            if(!path.StartsWith(Look,StringComparison.Ordinal) || image.Contains('#') ||
               !Regex.IsMatch(path[Look.Length..],@"\A[A-Za-z0-9_-]+\z",RegexOptions.CultureInvariant))
                throw new LoadError("외형 이미지 주소가 올바르지 않아요.");
            string weapon="";
            if(parts.Length==2)
            {
                foreach(var part in parts[1].Split('&'))
                {
                    // Discard every supplied option except a single known
                    // weapon pose. Never forward a server-supplied query.
                    if(!part.StartsWith("wmotion=",StringComparison.Ordinal))continue;
                    if(weapon.Length!=0 || part is not ("wmotion=W00" or "wmotion=W01" or
                           "wmotion=W02" or "wmotion=W03" or "wmotion=W04"))
                        throw new LoadError("코디의 무기 동작을 확인할 수 없어요.");
                    weapon="&"+part;
                }
            }
            return new(path,weapon,date,received);
        }
        catch(Exception ex) when(ex is JsonException or InvalidOperationException or ArgumentException)
        {
            throw new LoadError("코디 기록을 읽을 수 없어요.");
        }
    }

    internal async Task<Frame> LoadLook(CharacterLook? look,Slot slot,CancellationToken token)
    {
        if(look==null)throw new LoadError("연결이 필요합니다.");
        var bytes=await Fetch(look.Address(slot),null,token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return await Task.Run(()=>Frame.Decode(bytes,slot.Compact),token).ConfigureAwait(false);
    }
}
