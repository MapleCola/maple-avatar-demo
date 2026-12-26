namespace Avatar;

internal static partial class Checks
{
    // Exercise the host's real walk, layout and confirmation paths using only
    // an abstract square and the built-in robot. No network or private art.
    private static void TeamDreamSleep()
    {
        var stale=new List<string>();
        foreach(var change in new[]{"steady","unpin","refresh","repin","off-on","off","menu"})
        {
            var room=new GroupRestChecks.Room(1);
            room.Shelter();
            room.Plan.SetHome(1,false);
            room.Plan.Automatic=true;
            room.Plan.Choose(DayMode.Rest,null,room.Now);
            room.For(9);
            var pet=room.Pets[0];
            var faces=new GreetingFrames(room.Frames[0]);
            var album=faces.Rest.Stories;
            var now=album.Now;
            var owner=new PartnerProfile("히어로",273,false,null,now,now.AddHours(1));
            var pixels=new byte[360000];
            for(int y=144;y<156;y++)for(int x=144;x<156;x++)
            {
                int k=(y*300+x)*4;
                pixels[k]=41;
                pixels[k+3]=255;
            }
            var wish=new PartnerTopic("몽환의 벨트",TopicKind.Goal,Frame.FromIcon(pixels),"벨트");
            album.Replace(faces,owner,[wish]);
            if(!pet.RestSleeping || !album.Pin(wish.Key) || room.WithThought(0,0).Decorated)
                throw new Exception("missing sleeping fixture "+change);
            room.For(.9);
            var old=room.WithThought(0,0,displayed:false).Image;
            if(old.DreamPicture!=wish.Icon || old.DreamArt!=DreamLoot.MotionId || !pet.RestSleeping)
                throw new Exception("missing active wish "+change);
            _=old.Image;
            var options=pet.Options;
            switch(change)
            {
                case "steady":album.Pin(wish.Key);break;
                case "unpin":album.Pin(null);break;
                case "refresh":album.Replace(faces,owner,[wish]);break;
                case "repin":album.Pin(null);album.Pin(wish.Key);break;
                case "off-on":
                case "off":
                    pet.Options=options with {Lifestyle=Intensity.Off};
                    if(change=="off-on")pet.Options=options;
                    break;
                case "menu":pet.BeginMenu();break;
            }
            // A late receipt after a source change cannot consume the only
            // available item. The same selection with no change must count.
            pet.Thought.ConfirmDream(pet,old,room.Now);
            room.Tick();
            var next=room.WithThought(0,0,displayed:false).Image;
            if(change=="steady")
            {
                if(next.DreamPicture!=wish.Icon || !pet.RestSleeping ||
                   pet.Life.PickDream(faces,DayMode.Rest,default)!=null)stale.Add("steady");
                continue;
            }
            if(next.DreamArt>=0 || next.DreamPicture!=null || old.Resident!=null)stale.Add(change+"-frame");
            if(change is "off-on" or "off" or "menu")
            {
                if(pet.RestSleeping || SleepFaces.IsSleeping(next.Body))stale.Add(change+"-sleep");
            }
            else if(!pet.RestSleeping || next.Body!=old.Body)stale.Add(change+"-body");
            if(change is "refresh" or "repin" &&
               pet.Life.PickDream(faces,DayMode.Rest,default)?[0].Frame!=wish.Icon)
                stale.Add(change+"-receipt");
            // Simulate a cached, already composited frame arriving late.
            if(pet.Thought.Show(pet,old,room.Now,false,old.Bubble).DreamArt>=0)
                stale.Add(change+"-replay");
        }
        Check(stale.Count==0,"sleep state, same-tick toggle, delayed item receipts and stale clips, stale="+
            string.Join(",",stale));
    }
}
