namespace Avatar;
internal static partial class Checks {
  static int passed;
  static void Check(bool ok,string msg) { if(!ok)throw new Exception(msg);passed++;Console.WriteLine("PASS "+msg); }
  public static void Run(){
     var cases=new Dictionary<string,Action>{
         ["surface-occlusion"]=CheckSurfaceOcclusion,
         ["display-retention"]=CheckDisplayRetention,
         ["frame-visibility"]=CheckFrameVisibility,
         ["tap-gate"]=CheckTapGate,["tap-variety"]=CheckTapVariety,
         ["dream-supply"]=CheckDreamSupply,["dream-fallback"]=CheckDreamFallback,
         ["load-recovery"]=CheckLoadRecovery,
         ["checklist"]=CheckChecklist,
         ["scheduler"]=CheckScheduler,["home-gestures"]=CheckHomeGestures,["key-default"]=CheckKeyDefault,["update"]=CheckUpdate,["tray-notice"]=CheckTrayNotice,["drop"]=CheckRelease,["window-drop"]=CheckMovedWindow,["tempo"]=CheckTempo,["stories"]=CheckStories,["pair-timing"]=CheckPairTiming,["motivation"]=CheckMotivation,["life-frequency"]=CheckLifeFrequency,
         ["distance"]=CheckDistantWalk,["encounters"]=CheckEncounters,["cooldown"]=CheckGreetingCooldown,["storage"]=CheckDistanceStorage,["pass"]=CheckPassing,["life"]=CheckLifeRelations,["roam"]=CheckPairRoam,["skips"]=CheckSkips,
         ["size"]=CheckSizedWalk,["jump"]=CheckHighJump,["tap"]=CheckTap,["levels"]=CheckLevels,["intensity"]=CheckSwitches,["sequence"]=CheckLifeSequences,
         ["wander"]=CheckWander,["boarding"]=CheckBoarding,["interruption"]=CheckRouteInterruptions,
         ["crest"]=CheckHighEdge,["rope-drop"]=CheckRopeDrop,["railMath"]=CheckRailMath,["recover"]=CheckRailRecovery,["bridge"]=CheckGuideBridge,["single"]=CheckSingleWidth,
         ["layout1"]=()=>CheckLayout12(false),["layout2"]=()=>CheckLayout12(true),["layout3"]=()=>CheckLayout12(false,true),
         ["layout4"]=()=>CheckLayout12(true,true),["layout5"]=()=>CheckLayout12(false,true,false),["layout6"]=()=>CheckLayout12(true,true,false)
     };
     foreach(var (name,test) in cases){
       if(Environment.GetEnvironmentVariable("PET_STORIES_ONLY")=="1" && name!="stories")continue;
       try{test();}catch(Exception ex){Console.WriteLine("BAD "+name+" "+ex);Environment.ExitCode=1;}
     }
     Console.WriteLine("passed "+passed);
  }
}
