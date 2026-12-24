using System.IO;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckWindowRules()
    {
        var temp=Directory.CreateTempSubdirectory("window-rules-");
        try
        {
            var file=Path.Combine(temp.FullName,"settings.json");
            var rules=WindowRules.Load(file);
            var app=new WindowChoice(758391,"sample.exe","Sample.exe",-320,10,500,600,false);
            Check(rules.BlockMaple && WindowExclusions.BlocksApp("MapleStory.exe") &&
                !WindowExclusions.BlocksApp("MapleStoryGuide.exe"),"only the exact game name is excluded by default");
            static bool Hides(WindowRules preferences,bool game=false,bool maximized=false,bool excluded=false)
            {
                var window=new CoverWindow(12,300,new(-440,30,410,325),game,Ordinary:!game,
                    Maximized:maximized,Excluded:excluded);
                var cuts=new WindowPassage().Update([window],12,new(-200,80,60,60),
                    room:new PassageRoom(-350,-90),behindWithoutExit:preferences.BehindWithoutExit);
                return GameMask.PassThrough(cuts,new(-180,100),false);
            }
            static bool HidesGame(WindowRules preferences) =>
                Hides(preferences,game:WindowExclusions.GameName("MAPLESTORY.EXE"));
            Check(HidesGame(rules) && !WindowExclusions.GameName("MapleStoryGuide.exe"),
                "game masking recognizes the exact executable independently of case");
            Check(rules.BehindWithoutExit && Hides(rules),"ordinary windows without an exit cover by default");
            rules.SetBehindWithoutExit(false);
            Check(!rules.BehindWithoutExit && rules.BlockMaple && HidesGame(rules),
                "changing ordinary window visibility takes effect without changing game coverage");
            Check(!Hides(rules) && Hides(rules,maximized:true) && Hides(rules,excluded:true),
                "the ordinary switch never exposes pets through maximized or manually excluded windows");
            rules.SetMaple(false);
            Check(!WindowExclusions.BlocksApp("MapleStory.exe") && HidesGame(rules),
                "allowing game ledges never puts the pet above the game or swallows a game click");
            rules.AddApp(app);
            Check(Hides(rules,excluded:WindowExclusions.BlocksApp(app.AppKey)) && !Hides(rules),
                "app exclusion covers ordinary windows even with both checkboxes off");
            WindowExclusions.Apply(true,[],[]);
            var restored=WindowRules.Load(file);
            Check(!restored.BehindWithoutExit && HidesGame(restored),
                "ordinary foreground preference survives restart independently of the game");
            Check(!restored.BlockMaple && restored.Apps.Count==1 && restored.Apps[app.AppKey]==app.Name &&
                restored.Windows.Count==0 && !File.ReadAllText(file).Contains("758391") &&
                WindowExclusions.BlocksApp("SAMPLE.EXE") && !WindowExclusions.BlocksApp("MapleStory.exe"),
                "an explicit app exclusion and game switch survive without window IDs");
            restored.RemoveApp(app.AppKey);
            Check(!Hides(restored,excluded:WindowExclusions.BlocksApp(app.AppKey)) &&
                Hides(restored,maximized:true) && HidesGame(restored),
                "releasing an app restores ordinary coverage but keeps maximized and game coverage");
            restored.SetMaple(true);
            Check(WindowRules.Load(file).Apps.Count==0 && !WindowExclusions.BlocksApp("sample.exe"),
                "removing a blocked app takes effect now and after restart");
            File.WriteAllText(file,"""{"BlockMaple":false,"Apps":{"sample.exe":"Sample.exe"}}""");
            var legacy=WindowRules.Load(file);
            Check(legacy.BehindWithoutExit && !legacy.BlockMaple && legacy.Apps[app.AppKey]==app.Name &&
                legacy.Warning.Length==0,"old settings default to behind without losing app or game choices");
            legacy.SetBehindWithoutExit(false);
            var upgraded=WindowRules.Load(file);
            Check(!upgraded.BehindWithoutExit && !upgraded.BlockMaple && upgraded.Apps.Count==1,
                "turning off the new switch upgrades an old settings file");
            upgraded.SetBehindWithoutExit(true);
            Check(WindowRules.Load(file).BehindWithoutExit,"restoring default survives restart");
            File.WriteAllText(file,"damaged data");
            var damaged=WindowRules.Load(file);
            damaged.AddApp(app);
            Check(damaged.Warning.Length>0 && File.ReadAllText(file)=="damaged data",
                "a damaged settings file is preserved and cannot silence the warning");
        }
        finally
        {
            WindowExclusions.Apply(true,[],[]);
            temp.Delete(true);
        }
    }
}
