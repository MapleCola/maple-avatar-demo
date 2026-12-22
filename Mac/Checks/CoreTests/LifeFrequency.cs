namespace Avatar;
internal static partial class Checks
{
    private static void CheckLifeFrequency()
    {
        // Count seated sprites after layout, not decisions. No real desktop, files or account.
        foreach(var walk in new[]{Intensity.High,Intensity.Off}) {
            var pet=SequenceWalker(new(),0,119,Intensity.Off);
            pet.Actor.Options=pet.Actor.Options with { Walking=walk };
            var scene=new Scene(new World());
            for(int i=1;i<=7200;i++)pet.Step(scene,i);
            Console.WriteLine($"natural life at walk={walk}: seats {pet.Seats}, distance {pet.Actor.Walked:F1}");
            Check(pet.Seats>0 && (walk==Intensity.Off?pet.Actor.Walked==0:pet.Actor.Walked>1000),
                $"autonomous sitting visible at walking {walk}");
        }
        CheckLifeOptions();
        CheckLifeChanges();
        // Ten simulated minutes per seed. Use the same seeds across levels.
        foreach(var walk in Enum.GetValues<Intensity>()) {
            int previous=0;
            foreach(var level in new[]{Intensity.Off,Intensity.Low,Intensity.Normal,Intensity.High,Intensity.Auto}) {
                int choices=0,seats=0,motions=0;
                double distance=0;
                for(int seed=84;seed<88;seed++) {
                    var pet=SequenceWalker(new(),0,seed,Intensity.Off);
                    pet.Actor.Options=pet.Actor.Options with { Walking=walk,Lifestyle=level };
                    var scene=new Scene(new World());
                    for(int i=1;i<=24000;i++) {
                        var result=pet.Step(scene,i);
                        if(result.Foot.Mode is TravelMode.Skip or TravelMode.Jump)
                            throw new Exception("unexpected jump with jumps disabled");
                    }
                    choices+=pet.Actor.Life.Decisions;
                    seats+=pet.Seats;
                    motions+=pet.Seats+pet.Swings+pet.Taps+pet.Fidgets+pet.Turns;
                    distance+=pet.Actor.Walked;
                }
                // After an early first action, a new decision must wait for the minimum
                // interval. Reaching a destination must never open another path.
                int ceiling=level switch { Intensity.Low=>4*(1+591/21), Intensity.Normal=>4*(1+596/9),
                    Intensity.High=>4*(1+(int)(598.7/2.8)), Intensity.Off=>0, _=>int.MaxValue };
                Console.WriteLine($"FREQ walk={walk} life={level} choices={choices} seats={seats} motions={motions} distance={distance:F1}");
                Check(choices<=ceiling && (walk==Intensity.Off?distance==0:distance>1000) &&
                      (level==Intensity.Off ? choices==0 && motions==0 : seats>0 && (level==Intensity.Auto || choices>previous)),
                      $"independent life {level} at walking {walk}");
                previous=choices;
            }
        }
    }

    private static void CheckLifeChanges()
    {
        var pet=SequenceWalker(new(),0,119,Intensity.Off);
        var scene=new Scene(new World());
        var actor=pet.Actor;
        actor.Options=actor.Options with { Walking=Intensity.Off, Lifestyle=Intensity.High };
        int i=0;
        while(i<7200 && pet.Seats==0)pet.Step(scene,++i);
        actor.Options=actor.Options with { Walking=Intensity.High };
        pet.Step(scene,++i);
        Check(actor.Life.Current==BreakPose.Sit && actor.Walked==0,"walking changes do not cut a seated pose short");
        actor.Options=actor.Options with { Lifestyle=Intensity.Off };
        int prior=actor.Life.Decisions;
        for(int k=0;k<1200;k++)pet.Step(scene,++i);
        Check(actor.Life.Current==null && actor.Life.Decisions==prior && actor.Walked>0,"lifestyle off cancels the pose and leaves the walk running");
        actor.Options=actor.Options with { Lifestyle=Intensity.Low };
        for(int k=0;k<2400;k++)pet.Step(scene,++i);
        Check(actor.Life.Decisions>prior && actor.Options.Walking==Intensity.High,"reenabling lifestyle does not reset walking");
    }

    private static void CheckLifeOptions()
    {
        var folder=Directory.CreateTempSubdirectory("pet-life-");
        string file=Path.Combine(folder.FullName,"prefs.json");
        try {
            string a=new('A',64),b=new('B',64);
            var pref=new Preferences(file);
            var off=new WalkOptions(false,10,Intensity.Off,Intensity.Normal,Intensity.High);
            var on=new WalkOptions(true,10,Intensity.High,Intensity.Low,Intensity.Off);
            pref.Options(a,off); pref.Options(b,on); pref.Save();
            var read=new Preferences(file);
            Check(read.Saved && read.Options(b)==on && read.Options(a)==off,"two independent life preferences survive reopen");
            var doc=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(file))!;
            var entries=doc["Options"]!;
            entries[a]!.AsObject().Remove("Lifestyle");
            entries[b]!["Lifestyle"]="invalid";
            File.WriteAllText(file,doc.ToJsonString());
            read=new Preferences(file);
            Check(read.Saved && read.Options(a)==(off with { Lifestyle=Intensity.Auto }) &&
                  read.Options(b)==(on with { Lifestyle=Intensity.Auto }),"missing or malformed lifestyle defaults to automatic, keeping walk and jump");
        } finally { File.Delete(file); folder.Delete(); }
    }
}
