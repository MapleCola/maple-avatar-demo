using System.Text.Json;
namespace Avatar;

internal static partial class Checks
{
    private static void TeamDreamSetExpiry()
    {
        const string ring="여명의 가디언 엔젤 링",pendant="데이브레이크 펜던트",ear="에스텔라 이어링";
        var at=ItemDreamPolicy.Winter.AddDays(1);
        var early=at.AddMinutes(1);
        var late=at.AddMinutes(2);
        static object Item(string name,string slot,string code,DateTimeOffset? end)=>new
        {
            item_name=name,item_equipment_slot=slot,item_icon=StorySelection.Static+"item/icon/"+code,
            date_expire=end?.ToString("O")
        };
        StorySelection Read(params object[] items)=>ReadReported(items.Length,items);
        StorySelection ReadReported(int count,params object[] items)
        {
            var active=Enumerable.Range(2,count-1).Select(n=>new {set_count=n}).ToArray();
            var pages=new Dictionary<string,JsonElement>
            {
                ["basic"]=JsonSerializer.SerializeToElement(new {character_class="히어로",character_level=273}),
                ["item-equipment"]=JsonSerializer.SerializeToElement(new {item_equipment=items}),
                ["set-effect"]=JsonSerializer.SerializeToElement(new {set_effect=new[]{
                    new {set_name="여명의 보스 세트",total_set_count=count,set_effect_info=active}
                }})
            };
            return StorySelection.Read(pages,at,at.AddDays(1),at);
        }
        var temp=Item(pendant,"펜던트","TestPendant",early);
        var permanent=Item(ring,"반지1","TestRing",null);
        var extra=Item(ear,"귀고리","TestEar",late);
        var data=new byte[360000];
        for(int y=140;y<160;y++)for(int x=140;x<160;x++)data[4*(y*300+x)+3]=255;
        var picture=Frame.FromIcon(data);
        var clock=new StoryClock(at);
        var rest=new RestFrames(new Library(),clock);
        var faces=new GreetingFrames(rest);
        var album=rest.Stories;
        var first=Read(temp);
        var target=first.Subjects.Single(t=>t.Kind==TopicKind.Goal && t.Name==ring).WithPicture(picture);
        album.Replace(faces,first.Profile,[target]);
        if(!album.Pin(target.Key))throw new Exception("missing one-piece wish");
        var old=DreamLoot.Pick(faces,new Random(12),null) ?? throw new Exception("missing wish dream");
        clock.At=early;
        Check(album.Pinned==null && !DreamLoot.Current(old,picture) && !DreamLoot.Available(faces),
            "one-piece Dawn goals and pinned clips retire with the last supporting piece");
        clock.At=at;
        var pair=Read(permanent,temp);
        var worn=pair.Subjects.Single(t=>t.Kind==TopicKind.Equipment && t.Name==ring).WithPicture(picture);
        album.Replace(faces,pair.Profile,[worn]);
        var before=DreamLoot.Pick(faces,new Random(13),null) ?? throw new Exception("missing two-piece dream");
        clock.At=early;
        Check(album.Has(worn) && !DreamLoot.Current(before,picture) && !DreamLoot.Available(faces) &&
            pair.Subjects.Single(t=>t.Kind==TopicKind.Goal && t.Name==ear).Until==null,
            "a permanent ring stays equipped after its two-piece bonus expires, with one-piece goals still valid");
        var triple=Read(extra,temp,permanent);
        Check(ItemDreamPolicy.Evaluate(triple.Profile,worn,false,early).Reason==ItemMemory.Familiar &&
            ItemDreamPolicy.Evaluate(triple.Profile,worn,false,late).Weight==0,
            "three pieces keep their two-piece bonus until the second timed accessory expires");
        var timed=Read(extra,temp);
        Check(timed.Subjects.Single(t=>t.Kind==TopicKind.Goal && t.Name==ring).Until==late,
            "a two-piece goal lasts until the later support expires, independent of equipment order");
        var noPicture=Item(pendant,"펜던트","Invalid?Item",early);
        var missing=Read(noPicture,permanent);
        Check(!missing.Subjects.Any(t=>t.Name==pendant) &&
            ItemDreamPolicy.Evaluate(missing.Profile,worn,false,early.AddTicks(-1)).Reason==ItemMemory.Familiar &&
            ItemDreamPolicy.Evaluate(missing.Profile,worn,false,early).Weight==0,
            "a missing picture does not turn the expiring partner of a permanent ring into permanent support");
        var one=ReadReported(1,Item("장갑","장갑","TestGlove",null),noPicture);
        Check(one.Subjects.Single(t=>t.Kind==TopicKind.Goal && t.Name==ring).Until==early,
            "a goal uses a verified one-piece expiry even when that item's picture cannot be loaded");
        var repeatedRing=Item(ring,"반지2","TestRing",early);
        var repeatedPendant=Item(pendant,"펜던트2","TestPendantCopy",late);
        var ambiguous=new[]{Read(permanent,repeatedRing),Read(repeatedRing,permanent),
            Read(permanent,temp,repeatedPendant),Read(permanent,repeatedPendant,temp)};
        Check(ambiguous.All(s=>s.Profile.Dawn==null &&
            s.Subjects.Any(t=>t.Name==ring && t.Kind==TopicKind.Equipment) &&
            !s.Subjects.Any(t=>t.Name==ear && t.Kind==TopicKind.Goal) &&
            ItemDreamPolicy.Evaluate(s.Profile,worn,false,at).Weight==0),
            "conflicting times on the same Dawn piece cancel the set evidence regardless of slot order or picture");
        var overfull=ReadReported(1,permanent,temp);
        Check(overfull.Profile.Dawn==null && !overfull.Subjects.Any(t=>t.Name==ear && t.Kind==TopicKind.Goal) &&
            overfull.Subjects.Count(t=>t.Kind==TopicKind.Equipment)==2,
            "more distinct Dawn pieces than reported invalidate the set only, retaining current equipment");
        var wrong=ReadReported(1,temp,Item(ring,"모자","WrongSlot",null));
        Check(wrong.Profile.Dawn==1 && wrong.Subjects.Single(t=>t.Kind==TopicKind.Goal && t.Name==ear).Until==early,
            "incompatible slots never count as support for a set goal");
        rest.Clear();
    }
}
