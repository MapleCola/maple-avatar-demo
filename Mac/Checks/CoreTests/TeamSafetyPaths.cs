namespace Avatar;

internal static partial class Checks
{
    // kms-0.yaml 6823, 6914, 7005. A null name means the world link is absent.
    // The unrelated icon and a null expiration do not establish a live link.
    private static void TeamSafetyPaths()=>WithStoryQueue(ui=>
    {
        var wire=new StoryWire();
        var clock=new StoryClock(StoryAt);
        using var p=StorySession(wire,clock);
        var album=p.Rest.Stories;
        string[] Refresh(string? linked)
        {
            wire.Write("pet-equipment",new {
                pet_activate_flag="2",
                pet_1_icon=StoryItem+"Local",pet_1_date_expire=(string?)null,
                world_share_pet_1_icon=StoryItem+"Shared",world_share_pet_1_date_expire=(string?)null,
                world_link_pet_1_name=(string?)null,world_link_pet_1_icon=StoryItem+"GoneOne",
                world_link_pet_1_date_expire=(string?)null,
                world_link_pet_2_name=linked,world_link_pet_2_icon=StoryItem+"ValidTwo",
                world_link_pet_2_date_expire=(string?)null,
                world_link_pet_3_name=(string?)null,world_link_pet_3_icon=StoryItem+"GoneThree",
                world_link_pet_3_date_expire="2027-01-01T00:00+09:00"});
            int start=wire.Calls.Count;
            if(!p.RefreshStories())throw new Exception("mock world-link refresh rejected");
            DrainStory(ui,()=>!p.StoryBusy);
            var calls=wire.Calls.Skip(start).ToArray();
            if(!wire.Valid || calls.Length>33 || !calls.Take(9).Order().SequenceEqual(StoryWire.Required.Order()) ||
               !album.Topics.Any(t=>t.Kind==TopicKind.Equipment))
                throw new Exception("mock refresh lost expected route or equipped gear");
            return calls;
        }
        var first=Refresh("모의 펫 종류");
        var valid=album.Topics.SingleOrDefault(t=>t.Kind==TopicKind.Pet && t.Slot=="펫2");
        Check(first.Contains("ValidTwo") && valid is {Name:"장착 펫 2"} && album.Has(valid),
            "a live second link remains anonymous and uses its own image");
        bool omitted=!first.Intersect(["Local","Shared","GoneOne","GoneThree"]).Any() &&
            album.Topics.Count(t=>t.Kind==TopicKind.Pet)==1;
        clock.At=clock.At.AddMinutes(1);
        var cleared=Refresh(null);
        Check(omitted && !cleared.Intersect(["Local","Shared","GoneOne","ValidTwo","GoneThree"]).Any() &&
            !album.Topics.Any(t=>t.Kind==TopicKind.Pet) && !album.Has(valid!),
            "null world-link names skip stale pet icons and retire an earlier active link");
    });

    // Optional consistency check for the same minimum levels as GrowthHistory.Read.
    private static void TeamSafetyPathLevels()=>WithStoryQueue(ui=>
    {
        foreach(var (level,stage,wantSymbol,wantSkill) in new[]{
            (199,"4",false,false),(200,"5",true,false),(259,"5",true,false),
            (260,"5",true,false),(260,"6",true,true)})
        {
            var wire=new StoryWire();
            wire.Write("basic",new {character_name=StoryOwner.Name,world_name=StoryOwner.World,
                character_class="히어로",character_level=level,character_class_level=stage});
            wire.Write("skill",new {character_skill_grade="6",character_skill=new[]{
                new {skill_name="모의 기술",skill_level=2,skill_icon=StorySkill+"SkillSix"}}});
            wire.Write("symbol-equipment",new {symbol=new[]{
                new {symbol_name="모의 심볼",symbol_level=1,symbol_icon=StoryItem+"TestSymbol"}}});
            using var p=StorySession(wire,new StoryClock(StoryAt));
            if(!p.RefreshStories())throw new Exception("mock level refresh rejected");
            DrainStory(ui,()=>!p.StoryBusy);
            var topics=p.Rest.Stories.Topics;
            Check(wire.Valid && topics.Any(t=>t.Kind==TopicKind.Equipment) &&
                wire.Calls.Contains("SkillSix")==wantSkill && topics.Any(t=>t.Kind==TopicKind.Skill)==wantSkill &&
                wire.Calls.Contains("TestSymbol")==wantSymbol && topics.Any(t=>t.Kind==TopicKind.Symbol)==wantSymbol,
                $"story picture eligibility follows basic level {level} and stage {stage}");
        }
    });
}
