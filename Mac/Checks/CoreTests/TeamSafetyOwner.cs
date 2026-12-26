namespace Avatar;

internal static partial class Checks
{
    private static void TeamSafetyOwner()=>WithStoryQueue(ui=>
    {
        var failures=new List<string>();
        foreach(string key in StoryWire.Required)
        {
            var wire=new StoryWire();
            wire.Pages[key]=wire.Pages[key][..^1]+",\"ocid\":\"other\"}";
            using var pet=StorySession(wire,new StoryClock(StoryAt));
            if(!pet.RefreshStories())throw new Exception("unexpected refusal to refresh source");
            DrainStory(ui,()=>!pet.StoryBusy);
            if(!wire.Valid || pet.Rest.Stories.Present || wire.Calls.Except(StoryWire.Required).Any() ||
                wire.Calls.Count!=Array.IndexOf(StoryWire.Required,key)+1)
                failures.Add("wrong-owner-"+key);
        }
        foreach(string id in new[]{"null","42","[]","{}","false"})
        {
            var wire=new StoryWire();
            wire.Pages["basic"]=wire.Pages["basic"][..^1]+",\"ocid\":"+id+"}";
            using var pet=StorySession(wire,new StoryClock(StoryAt));
            if(!pet.RefreshStories())throw new Exception("unexpected refusal to refresh source");
            DrainStory(ui,()=>!pet.StoryBusy);
            if(!wire.Valid || pet.Rest.Stories.Present || wire.Calls.Count!=1)failures.Add("non-string-id");
        }
        {
            var wire=new StoryWire();
            wire.Pages["basic"]=wire.Pages["basic"][..^1]+",\"ocid\":\"unit_A-19\"}";
            using var pet=StorySession(wire,new StoryClock(StoryAt));
            if(!pet.RefreshStories())throw new Exception("unexpected refusal to refresh owner");
            DrainStory(ui,()=>!pet.StoryBusy);
            Check(wire.Valid && pet.Rest.Stories.Present && wire.Calls.Count>9,
                "explicit matching owner and optional omitted ownership fields remain valid");
        }
        {
            var wire=new StoryWire();
            using var pet=StorySession(wire,new StoryClock(StoryAt));
            pet.Spec=new PetSpec(new Selection(StoryOwner.Name,StoryOwner.Key,StoryOwner.World,"unit_B-19"));
            bool enabled=pet.StoryCanRefresh, started=pet.RefreshStories();
            DrainStory(ui,()=>!pet.StoryBusy);
            if(enabled || started || wire.Calls.Count!=0 || pet.Rest.Stories.Present)failures.Add("feed-owner");
        }
        Check(failures.Count==0,"mismatched feed or page identity fails before data adoption and further requests "+string.Join(",",failures));
    });
}
