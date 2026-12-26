namespace Avatar;

internal static partial class Checks
{
    // Drive the same Mac walk and layout path, including actual bitmap recovery.
    // Exclude fixture generation and use identical geometry / seeds in each build.
    private static void CheckStories()
    {
        int choices=0,immediate=0,abab=0,repeat3=0,walk=0,seats=0,frames=0;
        var seen=new SortedSet<int>();
        var dreams=new SortedSet<int>();
        var visible=new SortedSet<string>();
        long bytes=0;
        var pixels=new byte[360000];
        int transfers=0;
        var timer=new System.Diagnostics.Stopwatch();
        var lib=new Library();
        foreach(var group in lib.Groups)foreach(var slot in group)lib.Store(slot,Sample.Make(slot));
        var rest=new RestFrames(lib);
        var faces=new GreetingFrames(rest);
        rest.Store(rest.ProneEyes[1],Sample.Make(rest.ProneEyes[1]));
        foreach(var s in rest.Expressions.Concat(faces.Slots))if(s.Pending)s.Frame=Sample.Make(s);
        var ids=new Dictionary<Frame,int>();
        foreach(var group in lib.Groups)foreach(var slot in group)ids.TryAdd(slot.Frame!,slot.Motion.Id);
        var emotions=new Dictionary<Frame,string>();
        foreach(var s in rest.Expressions.Concat(faces.Slots))emotions[s.Frame!]=s.Emotion;
        var steps=lib.ForWalk();
        int start=int.TryParse(Environment.GetEnvironmentVariable("PET_SEED"),out int v)?v:731;
        for(int j=0;j<12;j++) {
            var world=new World();
            var scene=new Scene(world);
            var space=new MeetingSpace(new Random(start+j));
            var pet=new Walker(0,space,faces,()=>{},new Random(start+j)){
                Trait=(Temper)(j%3),Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Auto,Intensity.High)};
            space.Attach(pet);
            var motion=new WalkMotion(Frame.Union(steps),0,new Random(3*start+j));
            var cycle=new WalkCycle(0);
            var history=new List<BreakPose>(128);
            // Model the 22-entry native texture cache with an exact LRU.
            var textures=new List<Frame>(22);
            Frame? last=null;
            long before=GC.GetAllocatedBytesForCurrentThread();
            int count=0;
            timer.Start();
            for(int i=1;i<=24000;i++){
                if(i%2000==1)world.Windows=((i/2000+j)%4) switch {
                    0=>[],1=>[world.Edge(17,410,960,1060,72)],
                    2=>[world.Edge(19,432,690,936,342)],_=>[world.Edge(22,320,420,960,590)] };
                double now=i*.025;scene.Update(now);
                var r=motion.Advance(scene,scene.Area!.Value,pet,cycle.Advance(.025,false,rest),false,false,.025,now);
                var draw=SpriteLayout.Plan(motion.DisplayArea,r,steps[r.Action.Pose.Index],r.Picture(lib.Groups[6][0].Frame));
                motion.RecordDrawing(draw.Center,draw.ContactY);
                var bitmap=pet.Images.Show(draw.Image);
                if(last!=draw.Image){
                    last=draw.Image;
                    if(!textures.Remove(last)){
                        bitmap.CopyPixels(pixels,1200,0);
                        if(textures.Count>=22)textures.RemoveAt(0);
                        transfers++;
                    }
                    textures.Add(last);
                }
                frames++;
                if(ids.TryGetValue(draw.Image,out int id))seen.Add(id);
                if(emotions.TryGetValue(draw.Image,out string? e))visible.Add(e);
                if(draw.Image.DreamArt>=0)
                {
                    if(draw.Image.Body!=rest.ProneEyes[1].Frame || pet.Life.Current!=BreakPose.Nap)
                        throw new Exception("a free-walking story leaked onto an awake pose");
                    pet.Life.ConfirmNapDream(draw.Image);
                    dreams.Add(draw.Image.DreamArt);
                }
                if(draw.Seated)seats++;
                if(pet.Life.Decisions!=count && pet.Life.Current is {} act){
                    count=pet.Life.Decisions;
                    choices++;history.Add(act);
                    if(history.Count>=2 && history[^1]==history[^2])immediate++;
                    if(history.Count>=4 && history[^1]==history[^3] && history[^2]==history[^4])abab++;
                    if(history.Count>=6 && history[^1]==history[^4] && history[^2]==history[^5] && history[^3]==history[^6])repeat3++;
                }
            }
            timer.Stop();
            bytes+=GC.GetAllocatedBytesForCurrentThread()-before;
            walk+=(int)pet.Walked;
            space.Detach(pet);
        }
        Console.WriteLine($"STORY ticks={frames} transfers={transfers} choices={choices} adjacent={immediate} ABAB={abab} ABCABC={repeat3} walk={walk} seated={seats} ms={timer.Elapsed.TotalMilliseconds:F1} bytes={bytes} motions={string.Join(',',seen)} dreams={string.Join(',',dreams)} expressions={string.Join(',',visible)}");
        Check(seen.Contains(4) && seen.Contains(10) && seen.Contains(11) && seen.Count>=20,"varied grounded poses and gestures actually reach sprite layout");
        Check(visible.Contains("E01.0") && visible.Contains("E02.0") && visible.Contains("E06.1"),"smile, wink and sitting blink visible");
        Check(dreams.Count>0,"free-walking dreams reach the sleeping body in the rendered story");
        CheckStoryImages(lib,rest,faces,pixels);
    }

    private static void CheckStoryImages(Library lib,RestFrames rest,GreetingFrames faces,byte[] pixels)
    {
        int[] pixel=new int[1];
        foreach(var slot in lib.Groups.SelectMany(g=>g).Concat(rest.Expressions).Concat(faces.Slots)) {
            var f=slot.Frame!;
            f.ReleaseImage();
            f.Image.CopyPixels(pixels,1200,0);
            if(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels))!=f.Fingerprint)
                throw new Exception($"corrupt restored sprite {slot.Motion.Id}");
            var loc=new System.Windows.Int32Rect(150, f.Bounds.Y+f.Bounds.Height/2,1,1);
            f.Image.CopyPixels(loc,pixel,4,0);
            if(pixel[0]!=BitConverter.ToInt32(pixels,(loc.Y*300+loc.X)*4))
                throw new Exception("pointer alpha changed");
            f.ReleaseImage();
        }
        Check(true,"all offline sprite and face bytes and pointer samples survive restore");
        var dream=new DreamBubble();
        var body=lib.Groups[4][0].Frame!;
        int count=0;
        foreach(int id in Enumerable.Range(30,12).Prepend(5)) {
            dream.Begin(body,lib.Groups[id]);
            var composite=dream.Picture(.1)!;
            if(composite.DreamArt!=id || composite.Art!=4 || composite!=dream.Picture(.15))
                throw new Exception($"incorrect dream reuse {id}");
            var scanned=new Frame(composite.Image);
            if(scanned.Bounds!=composite.Bounds || !scanned.Walkable || scanned.Fingerprint==body.Fingerprint)
                throw new Exception($"invalid dream bounds {id}");
            dream.End();
            if(dream.Picture(.1)!=null || composite.Resident!=null)throw new Exception("stale dream");
            count++;
        }
        Check(count==13,"all dream variants are visible and cleared when interrupted");
        dream.Begin(body,[]);
        Check(dream.Picture(.2)==null,"missing dream leaves the body untouched");
    }

    // Detect synchronized starts using two independent clocks and the same
    // desktop. Count a match once, when the second actor starts its action.
    private static void CheckPairTiming()
    {
        var lib=new[]{new Library(),new Library()};
        for(int l=0;l<2;l++)
            foreach(var slot in lib[l].Groups.SelectMany(g=>g))
                lib[l].Store(slot,Sample.Make(slot,l==1));
        int total=0,coincident=0,same=0,sameSeat=0,doubleSwing=0;
        for(int run=0;run<12;run++) {
            var world=new World();
            var scene=new Scene(world);
            int seed=1071+run*13;
            var space=new MeetingSpace(new Random(seed));
            var walkers=new Walker[2];
            var motion=new WalkMotion[2];
            var cycle=new WalkCycle[2];
            var steps=new Frame[2][];
            var rest=new RestFrames[2];
            var starts=new[]{-99,-99};
            var swings=new[]{-99,-99};
            var actions=new BreakPose?[2];
            var counts=new int[2];
            for(int l=0;l<2;l++) {
                steps[l]=lib[l].ForWalk();
                rest[l]=new RestFrames(lib[l]);
                var faces=new GreetingFrames(rest[l]);
                foreach(var slot in rest[l].Expressions.Concat(faces.Slots))
                    if(slot.Pending)slot.Frame=Sample.Make(slot,l==1);
                walkers[l]=new Walker(l,space,faces,()=>{},new Random(seed+3+l)){
                    Trait=l==0?Temper.Lively:Temper.Calm,SizePercent=125,
                    Options=new WalkOptions(true,10,Intensity.Auto,Intensity.Auto,Intensity.High)};
                space.Attach(walkers[l]);
                motion[l]=new WalkMotion(Frame.Union(steps[l]),l,new Random(seed+8+l));
                cycle[l]=new WalkCycle(l);
            }
            for(int i=1;i<=24000;i++) {
                int phase=i%4560;
                if(phase==840)world.Windows=[world.Edge(11,150,652,768,352)];
                if(phase==2120)world.Windows=[world.Edge(21,1056,630,730,340),world.Windows[0]];
                if(phase==3280)world.Windows=[world.Windows[0]];
                if(phase==4080)world.Windows=[];
                double now=i*.025;
                scene.Update(now);
                for(int l=0;l<2;l++) {
                    var actor=walkers[l];
                    var r=motion[l].Advance(scene,scene.Area!.Value,actor,cycle[l].Advance(.025,false,rest[l]),false,false,.025,now);
                    var draw=SpriteLayout.Plan(motion[l].DisplayArea,r,steps[l][r.Action.Pose.Index],r.Picture(lib[l].Groups[6][0].Frame));
                    motion[l].RecordDrawing(draw.Center,draw.ContactY);
                    if(counts[l]!=actor.Life.Decisions && actor.Life.Current is {} action) {
                        counts[l]=actor.Life.Decisions;
                        starts[l]=i;
                        actions[l]=action;
                        total++;
                        if(i-starts[1-l]<=20){
                            coincident++;
                            if(action==actions[1-l]){
                                same++;
                                if(action==BreakPose.Sit)sameSeat++;
                            }
                        }
                    }
                    if(draw.Image.Art is >=13 and <=23 && actor.Life.Current==BreakPose.Sit && swings[l]<starts[l]) {
                        swings[l]=i;
                        if(Math.Abs(starts[0]-starts[1])<=20 && i-swings[1-l]<=20)doubleSwing++;
                    }
                }
            }
            foreach(var actor in walkers)space.Detach(actor);
        }
        Console.WriteLine($"PAIR 12x600s decisions={total} within500ms={coincident} same={same} sit={sameSeat} sitThenSwing={doubleSwing}");
        Check(total>600 && same*10<total,"distinct activity clocks in the two-pet scene");
    }
}
