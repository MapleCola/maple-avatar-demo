using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

internal sealed class Frame
{
    public BitmapSource Image { get; }
    public Int32Rect Bounds { get; }
    public string Fingerprint { get; }
    public bool Walkable { get; }
    public bool IsSample { get; init; }

    public Frame(BitmapSource source)
    {
        if (source.PixelWidth != 300 || source.PixelHeight != 300) throw new LoadError("이미지 크기 오류");
        var converted = new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
        byte[] raw = new byte[300 * 300 * 4];
        converted.CopyPixels(raw, 1200, 0);
        int left = 300, top = 300, right = -1, bottom = -1, solid = 0, clear = 0;
        for (int i = 0; i < 90000; i++)
        {
            var a = raw[4 * i + 3];
            if (a == 0) { clear++; continue; }
            if (a > 64) solid++;
            int x = i % 300, y = i / 300;
            left = Math.Min(left, x);
            top = Math.Min(top, y);
            right = Math.Max(right, x);
            bottom = Math.Max(bottom, y);
        }
        if (right < 0) throw new LoadError("빈 이미지");
        Walkable = solid > 100 && clear > 100;
        Bounds = new(left, top, right - left + 1, bottom - top + 1);
        Fingerprint = Convert.ToHexString(SHA256.HashData(raw));
        Image = BitmapSource.Create(300, 300, 96, 96, PixelFormats.Pbgra32, null, raw, 1200);
        Image.Freeze();
    }

    public static Frame Decode(byte[] data)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10];
        if (data.Length is < 33 or >= 2_000_000 || !data.AsSpan().StartsWith(signature)
            || !data.AsSpan(12, 4).SequenceEqual("IHDR"u8)
            || BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(16)) != 300
            || BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(20)) != 300)
            throw new LoadError("이미지 형식 오류");
        try
        {
            using var stream = new MemoryStream(data, false);
            var decoder = new PngBitmapDecoder(stream, BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
            if (decoder.Frames.Count != 1) throw new LoadError("이미지 형식 오류");
            return new Frame(decoder.Frames[0]);
        }
        catch (Exception ex) when (ex is not LoadError and not OutOfMemoryException)
        {
            throw new LoadError("이미지 디코딩 오류");
        }
    }

    public static Rect Union(IEnumerable<Frame> frames)
    {
        var result = Rect.Empty;
        foreach (var f in frames)
        {
            var b = f.Bounds;
            result.Union(new Rect(b.X, b.Y, b.Width, b.Height));
        }
        return result;
    }
}

internal sealed class Slot(Motion motion, int index)
{
    public string Code => motion.Action(index);
    public Motion Motion => motion;
    public int Index => index;
    public Frame? Frame { get; set; }
    public string? Error { get; set; }
    public string? Duplicate { get; set; }
    public bool Pending => Frame == null && Error == null;
}

internal sealed class Library
{
    public Slot[][] Groups { get; } = Motion.All.Select(m =>
        Enumerable.Range(0, m.Count).Select(i => new Slot(m, i)).ToArray()).ToArray();
    public IEnumerable<Slot> WalkSlots => Groups[0].Concat(Groups[2]);
    public Rect Bounds { get; private set; } = Rect.Empty;
    public int Loaded { get; private set; }
    public int Failed { get; private set; }
    public int Duplicates => Loaded - seen.Count;
    private readonly Dictionary<string, Slot> seen = new();

    public Slot? Next(int current, bool walking)
    {
        if (walking && WalkSlots.FirstOrDefault(s => s.Pending) is { } step) return step;
        for (int i = 0; i < Groups.Length; i++)
            foreach (var slot in Groups[(current + i) % Groups.Length])
                if (slot.Pending) return slot;
        return null;
    }

    public void Store(Slot slot, Frame frame)
    {
        if (!slot.Pending) return;
        if (seen.TryGetValue(frame.Fingerprint, out var original))
        {
            slot.Duplicate = original.Code;
            slot.Frame = original.Frame;
        }
        else
        {
            seen.Add(frame.Fingerprint, slot);
            slot.Frame = frame;
            Bounds = Rect.Union(Bounds, Frame.Union([frame]));
        }
        Loaded++;
    }

    public void Fail(Slot slot, string message)
    {
        if (!slot.Pending) return;
        slot.Error = message;
        Failed++;
    }

    public Frame[] ForWalk()
    {
        var frames = WalkSlots.Select(s => s.Frame).OfType<Frame>().ToArray();
        if (frames.Length != 7 || frames.Any(f => !f.Walkable))
            throw new LoadError("산책에 필요한 투명 이미지 7장을 확인해 주세요.");
        if (frames.DistinctBy(f => f.Fingerprint).Count() != 7)
            throw new LoadError("서기와 걷기에 중복된 프레임이 있어요.");
        return frames;
    }
}
