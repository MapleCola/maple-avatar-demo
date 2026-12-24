namespace Avatar;
internal static partial class Checks
{
    static void CheckKeyDefault()
    {
        var dir = Directory.CreateTempSubdirectory("pet-key-option-");
        var path = Path.Combine(dir.FullName, "social-v1.json");
        try
        {
            var prefs = new Preferences(path);
            Check(prefs.RememberNewKey && !File.Exists(path), "new profile preselects saving without writing a key");
            prefs.MotionFps=10;
            prefs.Save();
            var next = new Preferences(path);
            Check(next.RememberNewKey, "initial selection survives unrelated changes");
            next.SetRememberNewKey(false);
            var legacy = File.ReadAllText(path);
            Check(!legacy.Contains("RememberNewKey") && !new Preferences(path).RememberNewKey,
                "opt-out and old profiles stay unchecked on reopen");
            next.SetRememberNewKey(true);
            var again = new Preferences(path);
            Check(again.RememberNewKey && again.MotionFps==10, "re-enabling preserves other settings");
            File.WriteAllText(path, "{lost");
            var damaged = new Preferences(path);
            damaged.SetRememberNewKey(true);
            Check(!damaged.RememberNewKey && !damaged.Saved && File.ReadAllText(path)=="{lost",
                "damaged preferences never default to saving credentials");
        }
        finally { File.Delete(path); dir.Delete(); }
    }
}
