namespace Avatar;

internal static partial class Checks
{
    // Deliberately abstract tiles and in-memory poses only. No loader is used.
    private static void MoonItemBoundary(Frame body)
    {
        static Frame Tile(byte value)
        {
            var data=new byte[360000];
            for(int y=140;y<160;y++)
                for(int x=140;x<160;x++)
                {
                    int i=4*(y*300+x);
                    data[i]=value;
                    data[i+3]=255;
                }
            return new Frame(System.Windows.Media.Imaging.BitmapSource.Create(300,300,96,96,
                System.Windows.Media.PixelFormats.Pbgra32,null,data,1200),true);
        }
        var book=new Library();
        var rest=new RestFrames(book);
        var faces=new GreetingFrames(rest);
        var peer=new GreetingFrames(new RestFrames(new Library()));
        var generator=new Random(718);
        var robot=Sample.Make(book.Groups[0][0]);
        var actor=Tile(100);
        book.StoreCharacterBody(book.Groups[0][0],actor);
        var otherPose=book.Groups[6][0];
        book.StoreCharacterBody(otherPose,Tile(100));
        Check(actor.VerifiedBody && otherPose.Fallback && otherPose.Frame==actor &&
            new LocalLife(generator).PickDream(faces,DayMode.Rest,default)==null,
            "an ordinary duplicate cannot turn a standing picture into a jump");
        var swing=book.Groups[13];
        for(int i=0;i<swing.Length;i++)book.StoreCharacterBody(swing[i],Tile(i==0 ? (byte)111:(byte)112));
        Check(swing.All(slot=>slot.Frame is {VerifiedBody:true,Art:13} && !slot.Fallback) &&
            swing.Last().Duplicate!=null && new LocalLife(generator).PickDream(faces,DayMode.Rest,default)==swing,
            "a complete character motion may hold its last drawing across two cells");

        var a=Tile(1);
        var b=Tile(2);
        var source=new[]{robot,actor,body,a,b,Tile(2)};
        Check(DreamLoot.SetItems(faces,source)==2 && DreamLoot.CandidateCount(faces)==2 &&
            DreamLoot.CandidateCount(peer)==0 && DreamLoot.Pick(peer,generator,null)==null &&
            DreamLoot.ItemId(peer,a)<0 && DreamLoot.ItemId(faces,a)==0 &&
            DreamLoot.ItemId(faces,b)==1 && actor.Art==0 && robot.Art!=DreamLoot.MotionId,
            "item shelf rejects samples and labelled poses, collapses duplicate pixels and stays per library");
        Array.Clear(source);
        Check(DreamLoot.Pick(faces,generator,a.Fingerprint)?[0].Frame==b &&
            DreamLoot.Pick(faces,generator,b.Fingerprint)?[0].Frame==a &&
            book.Loaded==2+swing.Length && Motion.Total==113,
            "a shelf snapshot survives caller changes without replacing any gallery slot");
        var life=new LocalLife(new Random(421));
        var bubble=new DreamBubble();
        DreamLoot.SetItems(faces,[a]);
        int shown=0,last=-3;
        for(int i=0;i<60;i++)
        {
            var clip=life.PickDream(faces,DayMode.Rest,default) ?? throw new Exception("missing fallback swing");
            bubble.Begin(body,clip);
            var composed=bubble.Picture(.75) ?? throw new Exception("missing composed story");
            if(composed.DreamArt==DreamLoot.MotionId)
            {
                if(i-last<3 || DreamLoot.ItemId(faces,composed)!=0 || composed.Body!=body)
                    throw new Exception("repeated, foreign or misplaced dream item");
                last=i;shown++;
            }
            else if(composed.DreamArt!=13)throw new Exception("foreign dream motion");
            life.RecordDream(composed);
            bubble.End();
        }
        Check(shown>=2 && shown<=20,"a single optional item leaves two confirmed dreams between appearances");
        Check(DreamLoot.SetItems(faces,[])==0 && !DreamLoot.Available(faces) &&
            life.PickDream(faces,DayMode.Rest,default)==swing && DreamLoot.ItemId(faces,a)==-1,
            "removing the last item restores action-only dreams immediately");
        DreamLoot.SetItems(faces,[a]);
        DreamLoot.SetItems(peer,[b]);
        var active=DreamLoot.Pick(faces,generator,null)!;
        var friend=DreamLoot.Pick(peer,generator,null)!;
        bubble.Begin(body,active);
        var original=bubble.Picture(.1);
        DreamLoot.SetItems(faces,[a]);
        Check(original!=null && bubble.Picture(.2)?.DreamPicture==a,
            "refreshing the same shelf preserves a current dream");
        DreamLoot.SetItems(faces,[b]);
        Check(bubble.Picture(.3)==null && DreamLoot.ItemId(faces,original)<0 &&
            friend[0].Frame==b && DreamLoot.Available(peer),
            "changing the optional shelf withdraws an obsolete picture, leaving a peer's shelf untouched");
        var newClip=DreamLoot.Pick(faces,generator,null)!;
        bubble.Begin(body,newClip);
        Check(bubble.Picture(.1)?.DreamPicture==b,
            "a new episode uses the replacement image, never a cached composite");
        rest.Clear();
        Check(!DreamLoot.Available(faces) && DreamLoot.ItemId(faces,b)==-1 &&
            bubble.Picture(.2)==null && friend[0].Frame==b && DreamLoot.ItemId(peer,b)==0,
            "clearing a character's frames also clears its optional item shelf");
        bubble.End();
    }
}
