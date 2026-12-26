using System.Globalization;

namespace Avatar;

public static partial class Mac
{
    // Read only the already-open subject as part of the ordinary Changed
    // snapshot. No account identifiers, URLs, images or credentials in JSON.
    internal static object? PartnerState(PetSession pet)
    {
        if(!pet.MenuOpen && !pet.ManualActive)return null;
        var stories=pet.Rest.Stories;
        var wardrobe=pet.Wardrobe;
        var now=stories.Now;
        return new {
            manual=pet.ManualActive, canManual=pet.CanManual, manualStatus=pet.ManualStatus,
            reply=pet.ReplyStatus,
            generation=stories.Generation,
            topics=stories.Topics.Where(t=>t.CanPin && t.Live(now)).Select(t=>new {
                key=t.Key,name=t.Name,until=t.Until?.ToUnixTimeMilliseconds()
            }),
            pinned=stories.Pinned?.Key,
            asOf=stories.Profile.Live(now) ? stories.Profile.AsOf.ToOffset(TimeSpan.FromHours(9))
                .ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture) : null,
            canRefresh=pet.Spec.Character!=null && pet.StoryCanRefresh,
            busy=pet.StoryBusy, status=pet.StoryStatus,
            wardrobe=new {
                available=pet.Spec.Character!=null && wardrobe.Available,
                busy=wardrobe.Busy, expired=wardrobe.Expired,
                date=wardrobe.Date, requestedDate=wardrobe.RequestedDate,
                first=wardrobe.FirstDate, last=wardrobe.LastDate,
                fetched=wardrobe.FetchedAt?.ToOffset(TimeSpan.FromHours(9))
                    .ToString("yyyy-MM-dd HH:mm",CultureInfo.InvariantCulture),
                status=wardrobe.Status, revision=wardrobe.Revision
            }
        };
    }

    // Changes to a running drive (including a hidden walker) do not require
    // a new command. Publish edges only, without another native polling loop.
    private static PetSession? driving;
    private static string driveHint="";
    private static void StopPartnerDrive()
    {
        driving?.EndManual();
        driving=null;
        driveHint="";
    }
    private static void ObservePartnerDrive()
    {
        if(driving is not {} pet)return;
        if(!pet.ManualActive || !group.Pets.Contains(pet))
        {
            StopPartnerDrive();
            Notify();
        }
        else if(pet.ManualStatus!=driveHint)
        {
            driveHint=pet.ManualStatus;
            Notify();
        }
    }

    // The numeric lane and the local, revocable session ticket are always
    // checked together. Every action except release requires a live owner.
    private static int PartnerCommand(int op,ReadOnlySpan<double> values,Span<byte> input)
    {
        if(group==null || values.Length<2 || !Index(values[0],MeetingSpace.MaxPets) ||
            !Index(values[1],int.MaxValue) || values[1]==0 || op is not (172 or 175) && !input.IsEmpty)return -1;
        if(Match(values[0],values[1]) is not {} pet)return 0;
        var args=values[2..];
        if(op==192 && args.IsEmpty)
        {
            if(pet!=driving)return 0;
            StopPartnerDrive();Notify();return 1;
        }
        if(op==191 && args.Length==1 && pet==driving)
        {
            if(Index(args[0],64) && pet.SetManual((int)args[0]))return 1;
            StopPartnerDrive();Notify();return 0;
        }
        if(!pet.MenuOpen || !pet.Walking || !group.Space.DirectDrag || pet.BlockedByPresence)return 0;
        bool done;
        switch(op)
        {
            case 171 when args.Length==1 && Index(args[0]-1,5):
                done=pet.Answer((PartnerAsk)(int)args[0]);
                // Answer releases the ordinary menu before attempting the
                // response. Keep its explanation visible on a safe refusal.
                if(!done && !pet.MenuOpen)pet.OpenMenu(homework:false);
                break;
            case 172 when args.Length==1:
                done=PinPartnerTopic(pet.Rest.Stories,args[0],input);
                break;
            case 173 when args.IsEmpty:
                done=pet.Spec.Character!=null && !pet.StoryBusy && pet.StoryCanRefresh && pet.RefreshStories();
                break;
            case 174 when args.IsEmpty && pet.StoryBusy:
                pet.CancelStories();done=true;
                break;
            case 175 when args.Length==2:
                return PartnerPicture(pet.Rest.Stories,args[0],args[1],input) ? 1:0;
            case 180 when args.Length<=1:
                done=ChangePartnerOutfit(pet,args);
                break;
            case 181 when args.IsEmpty:
                done=pet.Spec.Character!=null && pet.Wardrobe is {Available:true,Busy:false} && pet.RefreshOutfit();
                break;
            case 182 when args.IsEmpty && pet.Wardrobe.Busy:
                pet.CancelOutfit();done=true;
                break;
            case 190 when args.IsEmpty && driving==null:
                done=pet.CanManual && pet.BeginManual();
                if(done){driving=pet;driveHint=pet.ManualStatus;}
                else if(!pet.MenuOpen)pet.OpenMenu(homework:false);
                break;
            default:return -1;
        }
        Notify();
        return done ? 1:0;
    }

    internal static bool PinPartnerTopic(PartnerStories stories,double generation,ReadOnlySpan<byte> input)
    {
        if(input.IsEmpty)return generation==stories.Generation && stories.Pinned!=null && stories.Pin(null);
        return PartnerGoal(stories,generation,input) is {} goal && stories.Pin(goal.Key);
    }

    private static PartnerTopic? PartnerGoal(PartnerStories stories,double generation,ReadOnlySpan<byte> input)
    {
        if(generation!=stories.Generation || input.Length is 0 or >512)return null;
        // A malformed or outdated key cannot select another list row.
        foreach(var topic in stories.Topics)
            if(topic.CanPin && input.SequenceEqual(System.Text.Encoding.UTF8.GetBytes(topic.Key)) &&
                stories.Has(topic))return topic;
        return null;
    }

    // Op 175 returns width, height, then the original tightly packed BGRA
    // rows. The 32pt layout limit must not clip a larger source on Retina.
    internal static bool PartnerPicture(PartnerStories stories,double generation,double length,Span<byte> buffer)
    {
        const int side=IconTile.MaxSide,edge=(300-side)/2;
        if(buffer.Length!=2+IconTile.BufferSize || !Index(length,513) || length==0 ||
            PartnerGoal(stories,generation,buffer[..(int)length]) is not {} goal ||
            goal.Icon is not {Walkable:false,IsSample:false,VerifiedBody:false,Expression:0,
                Art:-1 or DreamLoot.MotionId,StoredBytes:>0} icon || icon.Body!=icon)return false;
        var box=icon.Bounds;
        if(box.X<edge || box.Y<edge || box.X+box.Width>edge+side || box.Y+box.Height>edge+side)return false;
        var pool=System.Buffers.ArrayPool<byte>.Shared;
        var sheet=pool.Rent(300*300*4);
        bool release=icon.Resident==null;
        try
        {
            icon.Image.Write(sheet);
            if(stories.Generation!=generation || !stories.Has(goal))return false;
            buffer[0]=(byte)box.Width;
            buffer[1]=(byte)box.Height;
            int stride=box.Width*4;
            for(int y=0;y<box.Height;y++)
                sheet.AsSpan(((box.Y+y)*300+box.X)*4,stride).CopyTo(buffer[(2+y*stride)..]);
            return true;
        }
        finally
        {
            if(release)icon.ReleaseImage();
            pool.Return(sheet,clearArray:true);
        }
    }

    internal static bool PartnerDate(double value,DateOnly first,DateOnly last,out DateOnly date)
    {
        date=default;
        if(!Index(value,100000000))return false;
        var number=(int)value;
        int year=number/10000,month=number/100%100,day=number%100;
        if(year<1 || month is <1 or >12 || day<1 || day>DateTime.DaysInMonth(year,month))return false;
        date=new(year,month,day);
        return first<=date && date<=last;
    }

    private static bool ChangePartnerOutfit(PetSession pet,ReadOnlySpan<double> args)
    {
        if(pet.Spec.Character==null || pet.Wardrobe is not {Available:true,Busy:false} wardrobe)return false;
        if(args.IsEmpty)return pet.ChangeOutfit(null);
        return PartnerDate(args[0],wardrobe.FirstDate,wardrobe.LastDate,out var date) && pet.ChangeOutfit(date);
    }
}
