namespace Avatar;
internal static partial class Checks
{
    static void CheckTrayNotice()
    {
        var dir = Directory.CreateTempSubdirectory("pet-tray-");
        string path = Path.Combine(dir.FullName, "social-v1.json");
        try
        {
            var prefs = new Preferences(path);
            Check(prefs.ShowTrayNotice, "new install defaults on");
            prefs.MotionFps = 10;
            prefs.Save();
            var prior = File.ReadAllText(path);
            Check(!prior.Contains("SkipTrayNotice") && new Preferences(path).ShowTrayNotice, "old settings default on");
            prefs.SetTrayNotice(false);
            var next = new Preferences(path);
            Check(prefs.Saved && next.Saved && !next.ShowTrayNotice && next.MotionFps==10, "reload honors suppression");
            next.SetTrayNotice(true);
            Check(new Preferences(path).ShowTrayNotice && File.ReadAllText(path)==prior, "turn back on preserves prior profile exactly");
            CheckAutoUpdatePreference(path,prior);
            File.WriteAllText(path, "{lost");
            var error=new Preferences(path);
            error.SetTrayNotice(false);
            Check(!error.Saved && !error.ShowTrayNotice && File.ReadAllText(path)=="{lost", "preserves damaged file and reports session-only change");
            error.SetAutoUpdate(true);
            Check(!error.AutoUpdate && !error.Saved && File.ReadAllText(path)=="{lost",
                "a damaged profile never grants an automatic install");
        }
        finally
        {
            File.Delete(path);
            dir.Delete();
        }
    }

    private static void CheckAutoUpdatePreference(string path,string prior)
    {
        var old=new Preferences(path);
        Check(!old.AutoUpdate && !new Preferences().AutoUpdate && !prior.Contains("AutoUpdate"),
            "first launch and previous profiles notify only");
        old.SetAutoUpdate(true);
        var after=new Preferences(path);
        Check(old.Saved && after.AutoUpdate && after.Saved && after.MotionFps==10 &&
            after.ShowTrayNotice && after.RememberNewKey,
            "automatic restart is a separate saved opt-in");
        after.SetAutoUpdate(false);
        Check(!new Preferences(path).AutoUpdate && File.ReadAllText(path)==prior,
            "turning off automatic updates preserves the previous profile exactly");
        foreach(var json in new[]{"null","false","1","\"true\"","[]","{}"})
        {
            File.WriteAllText(path,prior[..^1]+",\"AutoUpdate\":"+json+"}");
            var malformed=new Preferences(path);
            Check(!malformed.AutoUpdate && malformed.Saved && malformed.MotionFps==10,
                "only a boolean true opts in, ignoring "+json);
        }
        File.WriteAllText(path,prior);
        var isolated=new Preferences();
        isolated.SetAutoUpdate(true);
        Check(isolated.AutoUpdate && !new Preferences().AutoUpdate && File.ReadAllText(path)==prior,
            "sample update settings do not affect the next launch");
    }
}
