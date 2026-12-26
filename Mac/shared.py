# Project the UI-independent parts of the Windows source into the build directory.
from pathlib import Path
import sys,shutil
src=Path('../Windows')
out=Path(sys.argv[1])
out.mkdir(exist_ok=True,parents=True)
for name in 'ActivityPlan Attention Cottage DeviceEmoji Checklist CornerRest CornerMeeting Climb ClimbFrames DirectDrag DragPlacement Excursion FavoritePlace FrameRoute GripFaces GroupRest HomeRoom HouseVisit LedgeFriends PointerPlay FriendlyRound IndoorPortrait IndoorWalk LedgeRepeat HomeResponse Homework Intensity LocalLife LifeScenes Dream SleepFaces DreamContent DreamItems PartnerStories StorySources StoryFeed Thought Motivation Meeting MapleMeeting MotionTempo MotionV4 NapSpacing Nexon Pets Playback Preferences Presence PetUpdate Rest RoutePicker Sample Schedule SpriteLayout Transit UserPace WorkContext VisibleEdges WalkGoals PopupLift WalkMotion WalkPolicy WalkTrack Desktop ClimbGuide Frames Workday IndividualRest TargetView VideoAudience FriendGesture GameOuting FriendExchange FreeSpace IconTile GrowthHistory Conversation OutfitSource Wardrobe OutfitNotice PartnerReplies DisplayWalk ManualControl ManualMotion'.split():
    f=name+'.cs'
    t=(src/f).read_text()
    if name=='Desktop':
        t=t.replace('using System.Windows.Threading;', '')
        t=t[:t.index('internal sealed class DrawClock')]+t[t.index('internal interface IEnvironmentSource'):t.index('internal sealed class WindowsSource')]
        t=t.replace('    public DrawClock Clock { get; } = new();','')
    if name=='ClimbGuide': t=t[:t.index('internal sealed class ClimbGuide')]
    if name=='Frames':
        a=t.index('            using var stream = new MemoryStream(data')
        b=t.index('        }',a)
        t=t[:a]+'''            return new Frame(Mac.Decode(data),compact);
'''+t[b:]
    (out/f).write_text(t)
