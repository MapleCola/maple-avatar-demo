using System.Text;
using System.Text.Json;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckChecklist()
    {
        static ChecklistRow[] Rows(string title, params ProgressItem[] items) =>
            Checklist.Present(new(title,ProgressKind.Pending,"","",items:items));
        var lines=SchedulerParser.Parse(Encoding.UTF8.GetBytes("""
            {
              "weekly_boss_clear_count":7,"weekly_boss_clear_limit_count":12,
              "boss_contents":[
                {"cycle":"bossWeekly","content_name":"루시드","registration_flag":true,"complete_flag":true,"difficulty":"normal"},
                {"cycle":"bossWeekly","content_name":"윌","registration_flag":false,"complete_flag":true,"difficulty":"hard"},
                {"cycle":"bossWeekly","content_name":"스우","registration_flag":true,"difficulty":"extreme"},
                {"cycle":"bossWeekly","content_name":"루시드","registration_flag":true,"complete_flag":false,"difficulty":"hard"}],
              "daily_contents":[
                {"type":"quest","content_name":"[일일 퀘스트] 호텔 아르크스 주변 청소","registration_flag":true,"quest_state":"2"},
                {"type":"quest","content_name":"[일일 퀘스트] 오디움 일대 탐사","registration_flag":true,"quest_state":"1"},
                {"type":"contents","content_name":"몬스터파크 (월드)","registration_flag":true,"now_count":7,"max_count":14},
                {"type":"contents","content_name":"몬스터파크 (개인)","registration_flag":true,"now_count":7,"max_count":7}],
              "weekly_contents":[
                {"type":"contents","content_name":"[길드] 지하 수로","registration_flag":true,"now_count":5763,"max_count":0},
                {"type":"contents","content_name":"에픽 던전 : 악몽선경","registration_flag":true,"now_count":3,"max_count":0},
                {"type":"contents","content_name":"에픽 던전 : 아우룸 레기스","registration_flag":true,"now_count":5,"max_count":0,"clear_character_name":"로봇"}]
            }
            """), new Selection("로봇","unused","연습","sample")).Lines!;
        var boss=Checklist.Present(lines[0]);
        Check(boss is [{Icon:"",Difficulty:"하드",Status:"남음"},
                       {Icon:"",Difficulty:"익스트림",Tone:"unknown",Status:"미확인"},
                       {Icon:"",Difficulty:"노멀",Status:"완료"}] && lines[0].Note.Contains("7/12"),
            "same boss keeps each difficulty, status and the separate weekly cap");
        Check(boss[0].Accessible=="루시드, 하드, 남음" && boss[2].Accessible=="루시드, 노멀, 완료",
            "checklist communicates progress without relying on color or image");
        Check(Checklist.Present(lines[1]) is [
            {Icon:"KEIDIHOC",Name:"오디움 일대 탐사",Tone:"pending",Difficulty:""},
            {Icon:"KEIDIHOA",Name:"호텔 아르크스 주변 청소",Tone:"done"}],
            "region artwork accompanies the full objective and unfinished work comes first");
        Check(Checklist.Present(lines[2]) is [
            {Icon:"",Name:"월드",Value:"7/14회",Fraction:0.5,Tone:"pending"},
            {Icon:"",Name:"캐릭터",Value:"7/7회",Fraction:1,Tone:"done"}],
            "park text keeps world and character counters independent");
        Check(Checklist.Present(lines[3]) is [
            {Icon:"",Name:"수로",Status:"참여",Value:"5,763점",Fraction:null}],
            "guild score is text, not a completion ratio");
        Check(Checklist.Present(lines[4]) is [
            {Icon:"",Value:"3/5단계",Fraction:0.6,Detail:""},
            {Icon:"",Value:"5/5단계",Fraction:1,Detail:"클리어 캐릭터 로봇"}],
            "dungeon text keeps separate stage counts and known clearer");

        var bNames="가디언엔젤슬라임 감시자칼로스 더스크 데미안 듄켈 루시드 림보 매그너스 반반 발드릭스 벨로나 벨룸 블러디퀸 선택받은세렌 스우 시즌보스메이린 윌 유피테르 자쿰 진힐라 찬란한흉성 최초의대적자 카링 파풀라투스 피에르";
        var dNames="소멸의여로 츄츄아일랜드 레헬른 아르카나 모라스 에스페라 문브릿지 고통의미궁 리멘 세르니움 아르크스 오디움 도원경 아르테리아 카르시온 탈라하트 기어드락 울티마폴리스";
        var eNames="하이마운틴 앵글러컴퍼니 악몽선경 아우룸레기스";
        static string[] Art(string title,string names)=>Rows(title,names.Split(' ').Select(x=>
            new ProgressItem(x.Normalize(NormalizationForm.FormD),"","done")).ToArray()).Select(t=>t.Icon).ToArray();
        Check(Art("주간 보스", bNames).Concat(Art("에픽던전", eNames))
            .Concat(Art("몬스터파크","월드 개인")).All(x => x == ""),
            "all 25 weekly bosses, dungeons and park scopes use text only");
        static ChecklistRow[] Daily(string[] names, bool live)
        {
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new {
                daily_contents=names.Select(n=>new { type="quest",content_name="[일일 퀘스트] "+n,
                    registration_flag=true,quest_state="1" })
            });
            return Checklist.Present(SchedulerParser.Parse(bytes,live ? new Selection("로봇","unused","연습","sample") : null).Lines![1]);
        }
        var daily = dNames.Split(' ').Select(n => n.Normalize(NormalizationForm.FormD)).ToArray();
        var actual = Daily(daily,true);
        Check(actual.Select(i => i.Icon).SequenceEqual(new[] {
            "KEIDJHOA","KEIDJHOD","KEIDJHOC","KEIDJHOF","KEIDJHOE","KEIDJHOH",
            "","","","KEIDIHOB","KEIDIHOA","KEIDIHOC","KEIDIHOD","KEIDIHOF","KEIDIHOE",
            "KEIDPHOB","KEIDPHOA","KEIDOHOB" }),
            "15 API symbol codes match their regions and Tenebris is text only");
        Check(Daily(daily,false).All(r=>r.Icon=="" && r.IconSize==0),
            "offline sample rows never request a symbol");
        var mixed = Daily(["기어드락 주변 정리","문브릿지 조사","고통의 미궁 조사","리멘 조사",
            "울티마 폴리스 일대 탐사","[몬스터파크] 소멸의 여로","신규 지역",
            "../KEIDPHOA","https://untrusted.invalid/KEIDOHOB"],true);
        Check(mixed is [{Icon:"KEIDPHOA",IconSize:28},{Icon:"",IconSize:0},{Icon:"",IconSize:0},
                {Icon:"",IconSize:0},{Icon:"KEIDOHOB",IconSize:28},{Icon:""},{Icon:""},{Icon:""},{Icon:""}]
                && mixed.All(x=>x.Status=="남음" && x.Name.Length>0),
            "quest names, unknown regions and non-symbol tasks never become image paths");
        Check(actual.Where(t=>t.Icon.Length>0).Select(t=>t.Icon).Distinct().Count()==15,
            "decomposed Korean maps to distinct approved item icons");
        Check(actual.All(t=>Checklist.IsSymbol(t.Icon)==(t.Icon.Length>0)) &&
            !Checklist.IsSymbol("KEIDPHOA?extra") && !Checklist.IsSymbol("KEIDZZZZ"),
            "symbol fetcher only accepts known API item IDs");
        byte[] header=new byte[48];
        new byte[]{137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82}.CopyTo(header,0);
        new byte[]{73,69,78,68,174,66,96,130}.CopyTo(header,40);
        header[19]=35;header[23]=37;
        Check(Checklist.IsSymbolPng(header) && !Checklist.IsSymbolPng(header.AsSpan(0,24))
            && !Checklist.IsSymbolPng(new byte[32769]),"symbol header guard allows non-square sizes but rejects truncated or oversized input");
        header[17]=1;
        Check(!Checklist.IsSymbolPng(header),"reject excessive bitmap width before decoding");
        Check(Rows("주간 보스",new ProgressItem("../boss-lucid","easy","done"),
                new ProgressItem("자쿰","chaos","done"),new ProgressItem("추가 보스","","done"))
            is [{Icon:"",Difficulty:"이지"},{Icon:"",Difficulty:"카오스"},{Icon:"",Difficulty:"미확인"}],
            "no server-controlled file paths and no invented difficulty");
        Check(Rows("몬스터파크",new ProgressItem("미확인","","unknown",Current:7,Maximum:7),
            new ProgressItem("월드","","pending",Current:15,Maximum:14)).All(x=>x.Fraction==null),
            "invalid or ambiguous counts do not fill a bar");
        var partial=SchedulerParser.Parse(Encoding.UTF8.GetBytes("""
            {"daily_contents":[
              {"type":"quest","content_name":"[일일 퀘스트] 도원경 오염 정화","registration_flag":true,"quest_state":"0"},
              {"type":"contents","content_name":"몬스터파크","registration_flag":true,"now_count":7,"max_count":14}
            ]}
            """), new Selection("로봇","unused","연습","sample")).Lines!;
        Check(partial[2].Kind==ProgressKind.Unknown && Checklist.Present(partial[2]) is [
            {Icon:"",Name:"이용 횟수",Tone:"unknown",Value:"7/14회",Fraction:0.5,Detail:"월드·캐릭터 구분 미제공"}],
            "a registered unscoped park counter remains visible without asserting completion");
        Check(partial[1].Kind==ProgressKind.Unknown && Checklist.Present(partial[1]) is [
            {Icon:"KEIDIHOD",Tone:"unknown",Detail:"게임 기록상 기타"}],
            "a zero-state quest is not presented as cleared or as still pending");
        Check(Checklist.Present(new("주간 보스",ProgressKind.Old,"이전","",items:lines[0].Items)).Length==0 &&
            Checklist.Present(new("주간 보스",ProgressKind.None,"등록 없음","")).Length==0,
            "stale and unregistered records have no current checkmarks");
        var longList=Enumerable.Range(1,111).Select(i=>new ProgressItem($"항목 {i}","",i==111?"pending":"done")).ToArray();
        var many=new ProgressLine("일일 퀘스트",ProgressKind.Pending,"등록 110/111","",items:longList);
        var view=Checklist.Present(many);
        Check(view.Length==96 && view[0].Name=="항목 111" && many.Note.Contains("111") && many.Note.Contains("96"),
            "bounded display announces truncation and retains late unfinished work");
        using var flat=JsonDocument.Parse(JsonSerializer.SerializeToUtf8Bytes(boss));
        Check(flat.RootElement[0].EnumerateObject().Select(x=>x.Name).ToHashSet().SetEquals(
            ["icon","iconSize","name","difficulty","tone","status","value","detail","fraction"]) &&
            flat.RootElement[0].GetProperty("iconSize").GetInt32()==0,
            "Mac bridge exposes only the display contract");
    }
}
