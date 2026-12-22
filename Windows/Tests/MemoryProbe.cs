using System;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media.Imaging;

namespace Avatar;

internal static partial class Checks
{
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
        var badges = new[] {new TaskBadge(), new TaskBadge()};
        void Report(string stage)
        {
            foreach (var pet in group.Pets)
            {
                if (!pet.Homework.Scheduled || pet.Homework.Boss.Kind != ProgressKind.Fresh)
                    throw new Exception("sample badge unavailable");
                badges[pet.Lane].Update(pet.Homework);
            }
            var frames = group.Pets.SelectMany(p => p.Library.Groups.SelectMany(g => g).Concat(p.Rest.Expressions).Concat(p.Greetings.Slots).Concat(p.Actor.Faces.Slots))
                .Select(s => s.Frame).OfType<Frame>().Distinct().ToArray();
            var bitmaps = frames.Select(f => f.Resident).OfType<BitmapSource>().Distinct().ToArray();
            long copied = 0;
            foreach (var image in bitmaps)
            {
                int stride = (image.PixelWidth * image.Format.BitsPerPixel + 7) / 8;
                image.CopyPixels(pixels, stride, 0);
                copied += stride * image.PixelHeight;
            }
            proc.Refresh();
            Console.WriteLine($"MEM {stage} unique={bitmaps.Length} pixels={copied} packed={frames.Sum(f => f.StoredBytes)} private={proc.PrivateMemorySize64}");
        }
        try
        {
            group.Configure(PetSpec.Samples(true), false, true);
            foreach (var p in group.Pets) p.Homework.Configure(ShowBoth);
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
        }
        finally { gallery.SetAll(false); gallery.Close(); }
    }
}
