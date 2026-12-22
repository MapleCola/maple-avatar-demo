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
            File.WriteAllText(path, "{lost");
            var error=new Preferences(path);
            error.SetTrayNotice(false);
            Check(!error.Saved && !error.ShowTrayNotice && File.ReadAllText(path)=="{lost", "preserves damaged file and reports session-only change");
        }
        finally
        {
            File.Delete(path);
            dir.Delete();
        }
    }
}
