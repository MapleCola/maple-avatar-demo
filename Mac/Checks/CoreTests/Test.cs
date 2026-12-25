namespace Avatar;
internal static partial class Checks {
  static int passed;
  internal static void Check(bool ok,string msg) { if(!ok)throw new Exception(msg);passed++;Console.WriteLine("PASS "+msg); }
  public static void Run(){
     var cases=new Dictionary<string,Action>{
         ["activities"]=CheckActivities,
         ["cottage"]=CottageChecks.Run,
         ["partner"]=PartnerChecks.Run,
         ["group-rest"]=GroupRestChecks.Run,
         ["house-visit"]=HouseVisitChecks.Run,
         ["maple-meetings"]=MapleMeetingChecks.Run,
         ["thought"]=ThoughtChecks.Run,
         ["thought-layout"]=ThoughtLayoutChecks.Run,
         ["six-habits"]=SixHabitChecks.Run,
         ["six-routes"]=SixRouteChecks.Run,
         ["spacing"]=SpacingChecks.Run,
         ["greeting-step"]=GreetingStepChecks.Run,
         ["six-roster"]=SixRosterChecks.Run,
         ["six-rest"]=SixRestChecks.Run,
         ["six-meetings"]=SixMeetingChecks.Run,
         ["window-policy"]=CheckWindowPolicy,
         ["corner-meeting"]=CheckCornerMeeting,
         ["corner-rest"]=CornerRestChecks.Run,
         ["surface-occlusion"]=CheckSurfaceOcclusion,
         ["popup-lift"]=CheckPopupLift,
         ["climb-clearance"]=CheckClimbClearance,
         ["pull-down"]=CheckPullDown,
         ["pull-history"]=PullHistoryChecks.Run,
         ["active-window"]=CheckActiveWindow,
         ["game-mask"]=CheckGameMask,
         ["user-pace"]=CheckUserPace,
         ["display-retention"]=CheckDisplayRetention,
         ["ledge-repeat"]=LedgeRepeatChecks.Run,
         ["frame-visibility"]=CheckFrameVisibility,
         ["tap-gate"]=CheckTapGate,["tap-variety"]=CheckTapVariety,
         ["seated-faces"]=CheckSeatedFaces,
         ["seated-expressions"]=CheckSeatedExpressions,
         ["dream-supply"]=CheckDreamSupply,["dream-fallback"]=CheckDreamFallback,
         ["load-recovery"]=CheckLoadRecovery,
         ["favorite-place"]=CheckFavoritePlace,
         ["refuge-arrival"]=CheckRefugeArrival,
         ["refuge-seat"]=CheckRefugeSeat,
         ["nap-spacing"]=CheckNapSpacing,
         ["presence"]=CheckPresence,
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
