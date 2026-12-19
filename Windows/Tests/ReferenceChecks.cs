using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Avatar;

internal static partial class Checks
{
    private static Segment[] ReadSteps(JsonElement scene) => scene.GetProperty("steps").EnumerateArray().Select(s =>
        new Segment(s.GetProperty("state").GetString()!, s.GetProperty("ms").GetInt32(),
            s.GetProperty("x").GetInt32(),s.GetProperty("y").GetInt32(),
            s.GetProperty("X").GetInt32(),s.GetProperty("Y").GetInt32(),
            s.GetProperty("height").GetInt32(),s.TryGetProperty("frame",out var frame) ? frame.GetInt32() : 0)).ToArray();

    private static void CheckReference()
    {
        using var doc = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "motion-v4.json")));
        var spec = doc.RootElement;
        Check(spec.GetProperty("version").GetInt32() == 4 &&
            spec.GetProperty("walkUnitsPerSecond").GetInt32() == MotionV4.ReferenceUnitsPerSecond &&
            spec.GetProperty("walkCyclePx").GetInt32() == MotionV4.Cycle &&
            spec.GetProperty("climbStepPx").GetInt32() == MotionV4.ClimbStep &&
            spec.GetProperty("standHoldMs").GetInt32() == MotionV4.StandMs &&
            spec.GetProperty("drawOffsetY").GetProperty("sit").GetInt32() == MotionV4.Seat,
            "reference motion v4 constants");
        var rows = new List<string>();
        foreach (var scene in spec.GetProperty("scenes").EnumerateArray())
        {
            string id = scene.GetProperty("id").GetString()!;
            var steps = ReadSteps(scene);
            var sequence = new SceneSequence(steps);
            foreach (int set in new[] {1,2})
            foreach (int speed in id == "stride" ? new[] {75,100,120,125} : new[] {100})
            {
                var times = new SortedSet<int>();
                int start = 0;
                foreach (var step in steps)
                {
                    double d = step.Duration(speed);
                    foreach (double ms in new[] {0,1,d/4,d/2,3*d/4,d-1,d}) times.Add(start + (int)Math.Floor(ms));
                    if (step.State == "walk")
                        for (int j = 1; j <= 4; j++)
                        {
                            int boundary = (int)Math.Ceiling(d * j * 12 / Math.Abs(step.EndX - step.Left));
                            times.Add(start + boundary);
                            times.Add(start + boundary - 1);
                        }
                    start += (int)d;
                }
                foreach (int ms in times)
                {
                    var p = sequence.Sample(ms,set,speed,out int idx);
                    string image = Motion.All[p.Pose].Action(p.Frame);
                    rows.Add(FormattableString.Invariant($"{id}|{set}|{speed}|{ms}|{idx}|{p.State}|{MotionV4.Pixel(p.X)}|{MotionV4.Pixel(p.Y)}|{image}|{(p.Mirror ? "true" : "false")}|{p.OffsetY}"));
                }
            }
        }
        var bytes = Encoding.UTF8.GetBytes(string.Join('\n',rows));
        string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        Console.WriteLine($"REFERENCE count={rows.Count} sha256={hash}");
        Console.WriteLine(rows[0]);
        Console.WriteLine(rows[^1]);
        Check(rows.Count == 878 && rows[0] == "menu|1|100|0|0|walk|100|320|A02.0|true|0" &&
            rows[^1] == "stride|2|125|4128|0|walk|750|218|A03.1|true|0", "reference boundaries");
        Check(hash == "bb4c4c04fda66156b34e7bf046b2828c2dfc677f22a188df8fe9d12bf7f3b61d", "v4 cross-platform reference hash");
    }
}
