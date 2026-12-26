namespace Avatar;

internal static class ReleaseProfileChecks
{
    // Fixed IDs for the original mint/violet sample pair. Do not derive these
    // from the current writer: a change in either lookup would go unnoticed.
    private const string Mint="135100661EFA26B03749ADBEFCD30B93859B98936ED268554D8CABCF73D70F49";
    private const string Violet="2FCFFEEDD054E1BA13BBC9E9C9C61CDB6D10AC480F4F55FF2B7C88030C08D87F";
    private const string Pair="EE4AC0C810E1CA9FA736AA70C71B6D499C9094BDCAAB60EF21E9DB1097D07B32";
    private const string Room="2800000000000000000001";

    internal static void Run()
    {
        // Literal fields from the Pet 1.23.0 format and the optional fields
        // added in Partner 0.23.0. No local profile, credentials or installer.
        var folder=Directory.CreateTempSubdirectory("partner-profiles-");
        var file=Path.Combine(folder.FullName,"social-v1.json");
        try
        {
            foreach(bool partner in new[]{false,true})
            {
                string extra=partner ?
                    """ "SpeedPercent":105,"SizePercent":85,"HomePercent":110,"UseFaceEmotes":false,"AutoUpdate":true, """ : "";
                string profile=$$"""
                    {
                      {{extra}}
                      "Salt":"0123456789ABCDEF0123456789ABCDEF","MotionFps":6,"SkipTrayNotice":true,
                      "Speeds":{"{{Mint}}":90,"{{Violet}}":90},"Sizes":{"{{Mint}}":70,"{{Violet}}":70},
                      "Options":{"{{Mint}}":{"HighJump":false,"FramesPerSecond":8,"Jumping":1} },
                      "Traits":{"{{Mint}}":1},"Pairs":{"{{Pair}}":1},"Ranges":{"{{Pair}}":2},
                      "Refuges":{"{{Mint}}":"{{Room}}"}
                    }
                    """;
                File.WriteAllText(file,profile);
                var prefs=new Preferences(file);
                using(var group=new PetGroup(preferences:prefs,automatic:true))
                {
                    group.Configure(PetSpec.Samples(2),false,false);
                    Checks.Check(prefs.Saved && prefs.AutoUpdate==partner && prefs.UseFaceEmotes==!partner &&
                        group.Pets[0].ProfileId==Mint && group.Pets[1].ProfileId==Violet &&
                        group.Pets.All(p=>p.Actor.SpeedPercent==(partner?105:90) && p.Actor.SizePercent==(partner?85:70)) &&
                        group.Space.Plan.HomePercent==(partner?110:100) && group.Space.MotionFps==6,
                        "load frozen "+(partner?"Partner 0.23.0":"Pet 1.23.0")+" sample settings before first edit");
                    group.Space.Plan.Choose(DayMode.Rest,null,2);
                    group.SetMotionFps(10);
                    // Block the final rename, not the temporary file creation.
                    File.Move(file,file+".prior");
                    Directory.CreateDirectory(file);
                    prefs.Save();
                    Checks.Check(!prefs.Saved && !folder.EnumerateFiles("*.tmp").Any() &&
                        File.ReadAllText(file+".prior")==profile,
                        "a failed profile replacement stays pending and cleans up its own temporary file");
                    Directory.Delete(file);
                    File.Move(file+".prior",file);
                    prefs.Save();
                }
                var restored=new Preferences(file);
                Checks.Check(restored.Saved && restored.MotionFps==10 && !restored.RememberNewKey &&
                    !restored.ShowTrayNotice && restored.AutoUpdate==partner && restored.UseFaceEmotes==!partner &&
                    restored.Speed(Mint)==90 && restored.Size(Mint)==70 && restored.Personality(Mint)==Temper.Calm &&
                    restored.StoredRelation(Violet,Mint)==Bond.Rival && restored.Distance(Mint,Violet)==NoticeRange.Wide &&
                    restored.Options(Mint).RailLevel==Intensity.Off && restored.Refuge(Mint).Snapshot==Room,
                    "retry persists only the edit and retains the original preferences and sample identities");
            }
        }
        finally { folder.Delete(true); }
    }
}
