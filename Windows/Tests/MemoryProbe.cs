using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
    private readonly record struct ImageUsage(int PackedFrames,long PackedBytes,int Decoded,long Pixels);
    private static IEnumerable<Slot> SeatedSlots(PetSession pet) =>
        Enum.GetValues<Greeting>().Select(pet.Rest.SeatedSlot).OfType<Slot>();
    private static IEnumerable<Slot> MemorySlots(PetSession pet) =>
        pet.Library.Groups.SelectMany(g=>g).Concat(pet.Rest.Expressions).Concat(pet.Greetings.Slots)
            .Concat(pet.Actor.Faces.Slots).Concat(SeatedSlots(pet));

    // Slots can alias one another. Count the retained frame and bitmap objects,
    // and never request .Image just to find out whether it is resident.
    private static ImageUsage ReadUsage(IEnumerable<Slot> slots,byte[] pixels)
    {
        var frames=slots.Select(s=>s.Frame).OfType<Frame>()
            .Distinct<Frame>(ReferenceEqualityComparer.Instance).ToArray();
        var bitmaps=frames.Select(f=>f.Resident).OfType<BitmapSource>()
            .Distinct<BitmapSource>(ReferenceEqualityComparer.Instance).ToArray();
        long copied=0;
        foreach(var image in bitmaps)
        {
            int stride=image.PixelWidth*4; // Frame always exposes Pbgra32.
            image.CopyPixels(pixels,stride,0);
            copied+=stride*image.PixelHeight;
        }
        return new(frames.Count(f=>f.StoredBytes>0),frames.Sum(f=>(long)f.StoredBytes),bitmaps.Length,copied);
    }

    private static async Task MeasureSeatedFaces(PetGroup group,byte[] pixels,Func<string,ImageUsage> report)
    {
        // Load the four optional faces through the usual sample queue. Only
        // this last stress step deliberately opens them all at the same time.
        foreach(var kind in Enum.GetValues<Greeting>())
        {
            foreach(var pet in group.Pets)
                if(pet.Rest.SeatedSlot(kind)!=null) pet.Rest.SeatedFace(kind);
            await Until(()=>group.Pets.All(p=>!p.Loading));
        }
        foreach(var pet in group.Pets)pet.Rest.ReleaseSeatedFace();
        var faces=group.Pets.SelectMany(SeatedSlots).ToArray();
        if(faces.Length!=8 || faces.Any(s=>s.Frame is not { Art:7, StoredBytes:>0, Resident:null }))
            throw new Exception("missing or already decoded seated sample");
        var all=group.Pets.SelectMany(MemorySlots);
        var baseline=ReadUsage(all.Except(faces),pixels);
        var packed=report("seated-packed");
        if(packed!=baseline with { PackedFrames=baseline.PackedFrames+faces.Length,
            PackedBytes=baseline.PackedBytes+faces.Sum(s=>(long)s.Frame!.StoredBytes) })
            throw new Exception("seated storage count");
        foreach(var slot in faces)_=slot.Frame!.Image;
        var decoded=report("seated-decoded");
        if(decoded!=packed with { Decoded=packed.Decoded+faces.Length, Pixels=packed.Pixels+faces.Length*360_000L } ||
            decoded!=ReadUsage(all.Concat(faces),pixels))
            throw new Exception("seated bitmap count or duplicate alias");
        foreach(var slot in faces)slot.Frame!.ReleaseImage();
        if(report("seated-released")!=packed)throw new Exception("seated bitmap retained after release");
    }

    // Run in a fresh test process. Do not force collection or show a window.
    private static async Task MeasureMemory()
    {
        using var proc = Process.GetCurrentProcess();
        using var group = new PetGroup(windows: (frames, lane) =>
        {
            foreach (var f in frames) _ = f.Image;
            return new Surface(frames, lane);
        }, encounters:new GreetingRoll(0));
        var gallery = new Gallery(group, (_, _) => new TrayProbe());
        var pixels = new byte[360000];
        ImageUsage Report(string stage)
        {
            if (group.Pets.Any(p => p.Homework.Scheduled))
                throw new Exception("scheduler ran without a home page or open menu");
            var usage=ReadUsage(group.Pets.SelectMany(MemorySlots),pixels);
            proc.Refresh();
            Console.WriteLine($"MEM {stage} unique={usage.Decoded} pixels={usage.Pixels} packed={usage.PackedBytes} private={proc.PrivateMemorySize64} packedFrames={usage.PackedFrames}");
            return usage;
        }
        try
        {
            group.Configure(PetSpec.Samples(true), false, true);
            await Until(() => group.Pets.All(p => !p.Loading && !p.Homework.Loading));
            Report("walk");
            gallery.Navigate(StudioPage.Motions);
            for (int round = 1; round <= 6; round++)
            {
                gallery.ResumeViewer();
                for (int index = 0; index < 2; index++)
                {
                    gallery.FocusPet(index);
                    await Until(() => group.Pets.All(p => !p.Loading && !p.Homework.Loading));
                    gallery.Select(31);
                    foreach (var s in gallery.Library.Groups[31]) _ = s.Frame!.Image;
                }
                if (round == 1) Report("viewer");
                gallery.SuspendViewer();
                if (!gallery.ReleasedViewer) throw new Exception("viewer still retained");
                Report("hidden-" + round);
                if (round % 2 == 0)
                {
                    group.Configure(PetSpec.Samples(false), false, true);
                    Report("solo-" + round);
                    group.Configure(PetSpec.Samples(true), false, true);
                    await Until(() => group.Pets.All(p => !p.Loading && !p.Homework.Loading));
                    Report("replaced-" + round);
                }
            }
            foreach (var pet in group.Pets) pet.SetRest(true);
            await Until(() => group.Pets.All(p => !p.Loading && !p.Homework.Loading));
            foreach (var pet in group.Pets)
                foreach (var slot in pet.Rest.Expressions.Append(pet.Rest.Seat)) _ = slot.Frame!.Image;
            Report("both-rest");
            foreach (var pet in group.Pets) pet.SetRest(false);
            Report("both-resumed");
            for (int round=1;round<=30;round++)
            {
                foreach(var pet in group.Pets) pet.SetAirborne(true);
                await Until(()=>group.Pets.All(p=>!p.Loading));
                foreach(var pet in group.Pets) _=pet.Library.Groups[6][0].Frame!.Image;
                if (round==1) Report("both-in-flight");
                foreach(var pet in group.Pets) pet.SetAirborne(false);
                if(group.Pets.Any(p=>p.Library.Groups[6][0].Frame!.Resident!=null))
                    throw new Exception("decoded flight retained");
            }
            Report("landed-30");
            var stage = new Patrol(group, true);
            stage.Tick();
            for (int i = 0; i < 100; i++)
            {
                var a = group.Pets[i%2].Actor;
                group.Space.SetMove(true,i);
                if (!group.Space.Grab(a,a.X,i)) throw new Exception("no grip");
                await Until(()=>group.Pets.All(p=>!p.Loading));
                _ = a.Faces.Selected!.Frame!.Image;
                if (i==99) Report("held-100");
                group.Space.SetMove(false,i);
                if (a.Faces.Slots.Any(s=>s.Frame?.Resident!=null))
                    throw new Exception("decoded face retained");
            }
            Report("released-100");
            for (int i = 0; i < 72; i++)
            {
                // Exercise multiple greetings before moving on to the next relationship.
                group.SetSocial((Temper)((i / 9) % 3), (Temper)((i / 9 + 1) % 3), (Bond)((i / 3) % 3));
                stage.Meet();
                await Until(() => group.Pets.All(p => !p.Loading && !p.Homework.Loading));
                stage.Finish();
                if (i is 8 or 26 or 44 or 71) Report("meet-" + (i+1));
                foreach (var p in group.Pets)
                {
                    if (p.Greetings.Slots.Any(s => s.Frame?.Resident != null) || p.Actor.Reaction != null)
                        throw new Exception("gesture retained");
                }
            }
            for (int i = 0; i < 24; i++)
            {
                group.Configure(PetSpec.Samples(false), false, true);
                group.Configure(PetSpec.Samples(true), false, true);
                await Until(() => group.Pets.All(p => !p.Loading && !p.Homework.Loading));
                if (group.Space.Registered != 2) throw new Exception("extra actor");
                if (i is 0 or 11 or 23) Report("swap-" + (i+1));
            }
            await MeasureSeatedFaces(group,pixels,Report);
        }
        finally { gallery.SetAll(false); gallery.Close(); }
    }
}
