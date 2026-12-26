using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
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
    private const int Size = 300 * 300 * 4;
    private BitmapSource? image;
    private readonly byte[]? packed;
    internal BitmapSource? Resident => image;
    internal int StoredBytes => packed?.Length ?? 0;
    public BitmapSource Image
    {
        get
        {
            if (image != null) return image;
#if PET_MAC
            // Swift caches textures by frame identity. Decompress straight into
            // its existing buffer only when the native cache misses.
            return image = BitmapSource.Packed(packed ?? throw new InvalidDataException());
#else
            var buffer = ArrayPool<byte>.Shared.Rent(Size);
            try
            {
                if (!BrotliDecoder.TryDecompress(packed, buffer, out int length) || length != Size)
                    throw new LoadError("프레임을 복원할 수 없습니다.");
                return image = Create(buffer);
            }
            finally { ArrayPool<byte>.Shared.Return(buffer, true); }
#endif
        }
    }

    private static BitmapSource Create(byte[] bytes)
    {
        var bitmap = BitmapSource.Create(300, 300, 96, 96, PixelFormats.Pbgra32, null, bytes, 1200);
        bitmap.Freeze();
        return bitmap;
    }

    // One walker per library. Ordinary release requests (for instance when
    // changing gallery tabs) must not invalidate its small active working set.
    internal bool KeptForWalk { get; set; }
    internal void ReleaseImage()
    {
        if (packed != null && !KeptForWalk) image = null;
    }
    public Int32Rect Bounds { get; }
    public string Fingerprint { get; }
    public bool Walkable { get; }
    public bool IsSample { get; init; }
    // Identify the image that survived layout, including duplicate fallbacks.
    // A validated clip can share a held drawing with a different action.
    internal bool VerifiedBody { get; set; }
    internal int Art { get; set; } = -1;
    internal int Expression { get; set; }
    internal int DreamArt { get; init; } = -1;
    private readonly Frame? original;
    // Layout can expand the host for a thought. Feet, hit testing, travel
    // and masking decisions still refer to the original character only.
    internal Frame Body => original ?? this;
    internal int ThoughtArt { get; } = -1;
    internal ThoughtFeeling Feeling { get; }
    internal BubbleSite Bubble { get; }
    internal Int32Rect BubbleBounds => original==null ? default : Bubble.Bounds;
    internal bool FaceEmote { get; }
    internal Frame? DreamPicture { get; }
    internal const int TopicMotion=91;
    internal bool Speech { get; }
    internal Frame? TopicPicture { get; }
    // A seat or a screen edge may move the cloud after the clip was sampled.
    // Reuse the original crop and jump height when that happens.
    internal DreamShot? DreamStage { get; }
    internal void Label(Slot source)
    {
        if (Art >= 0) return;
        Art = source.Motion.Id;
        Expression = (source.Emotion[1]-'0')*10 + source.Emotion[2]-'0';
    }

    public Frame(BitmapSource source, bool compact = false) : this(source,compact,null) { }

    // The caller owns this borrowed sheet. Store only the compact result.
    internal static Frame FromIcon(byte[] sheet) => new(null,true,sheet);

    private Frame(BitmapSource? source,bool compact,byte[]? icon)
    {
        if (source is not {PixelWidth:300,PixelHeight:300} && icon is not {Length:>=Size})
            throw new LoadError("이미지 크기 오류");
        var raw = icon ?? ArrayPool<byte>.Shared.Rent(Size);
        try
        {
            if(source!=null)
            {
                var converted = source.Format == PixelFormats.Pbgra32 ? source : new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
                converted.CopyPixels(raw, 1200, 0);
            }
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
            Walkable = icon==null && solid > 100 && clear > 100;
            Bounds = new(left, top, right - left + 1, bottom - top + 1);
            Fingerprint = Convert.ToHexString(SHA256.HashData(raw.AsSpan(0, Size)));
            if (!compact) image = Create(raw);
            else packed=Pack(raw);
        }
        finally { if(icon==null)ArrayPool<byte>.Shared.Return(raw, true); }
    }

    private static byte[] Pack(byte[] raw)
    {
        var temp=ArrayPool<byte>.Shared.Rent(BrotliEncoder.GetMaxCompressedLength(Size));
        try {
            if(!BrotliEncoder.TryCompress(raw.AsSpan(0,Size),temp,out int length,1,19))
                throw new LoadError("프레임을 저장할 수 없습니다.");
            return temp.AsSpan(0,length).ToArray();
        }
        finally {ArrayPool<byte>.Shared.Return(temp,true);}
    }

    // An action or one emotion, never both. Decoration frames must not
    // enter the character's original art library.
    internal Frame(byte[] pixels,Frame sleeper,Frame? inset,int motion,BubbleSite site,
        ThoughtFeeling feeling=ThoughtFeeling.None,bool dream=true,bool right=false,Frame? portrait=null,
        DreamShot? shot=null,bool speech=false)
    {
        bool emoji=feeling!=ThoughtFeeling.None;
        if(emoji ? inset!=null || motion!=-1 || dream : inset==null || motion<0 || portrait!=null)
            throw new ArgumentException("잘못된 말풍선 그림입니다.");
        if(dream && speech)throw new ArgumentException("잠든 캐릭터의 말풍선은 사용할 수 없습니다.");
        Speech=speech;
        if(!dream && motion==TopicMotion)TopicPicture=inset;
        original=sleeper.Body;
        var b=original.Bounds;
        Bubble=site;
        FaceEmote=portrait!=null;
        int left=Math.Min(b.X,BubbleBounds.X),top=Math.Min(b.Y,BubbleBounds.Y);
        Bounds=new(left,top,Math.Max(b.X+b.Width,BubbleBounds.X+BubbleBounds.Width)-left,
            Math.Max(b.Y+b.Height,BubbleBounds.Y+BubbleBounds.Height)-top);
        Fingerprint=emoji ? $"{original.Fingerprint}/emoji/{(int)feeling}/{right}"
            : original.Fingerprint+(dream ? "/dream/" : "/action/")+inset!.Fingerprint;
        if(speech)Fingerprint+="/speech";
        if(TopicPicture!=null)Fingerprint+=$"/topic/{right}";
        if(portrait!=null)Fingerprint+="/face/"+portrait.Fingerprint;
        if(site.Side!=0)Fingerprint+=$"/side/{site.Side}/{site.X}/{site.Y}/{site.Diameter}";
        Walkable=original.Walkable;
        Art=original.Art; Expression=original.Expression; IsSample=original.IsSample;
        Feeling=feeling;
        ThoughtArt=motion;
        if(dream)
        {
            DreamArt=motion;
            DreamPicture=inset;
            DreamStage=shot;
            if(shot is {} stage)
            {
                var a=stage.Bounds;
                Fingerprint+=$"/{motion}/{a.X}/{a.Y}/{a.Width}/{a.Height}/{stage.Lift}/{right}";
                if(site.Side==0)Fingerprint+=$"/above/{site.X}/{site.Y}/{site.Diameter}";
            }
        }
        packed=Pack(pixels);
    }

    public static Frame Decode(byte[] data, bool compact = false)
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
            return new Frame(decoder.Frames[0], compact);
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

internal sealed class Slot(Motion motion, int index, string emotion = "E00")
{
    public string Code => motion.Action(index);
    public string Emotion => emotion;
    public bool Compact => emotion != "E00" || motion.Id is not (0 or 2);
    public Motion Motion => motion;
    public int Index => index;
    private Frame? contents;
    public Frame? Frame { get=>contents; set { value?.Label(this); contents=value; } }
    public string? Error { get; set; }
    public string? Duplicate { get; set; }
    public bool Fallback => Duplicate != null &&
        (Frame is not {VerifiedBody:true} original || original.Art!=Motion.Id);
    public bool Pending => Frame == null && Error == null && Duplicate == null;
    internal void Reset()
    {
        Frame?.ReleaseImage();
        Frame=null;
        Error=Duplicate=null;
    }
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

    // CharacterFeed already decoded this exact request. A match to some
    // other motion remains the ordinary gallery fallback, never a swing.
    // A repeated drawing within one motion can be an intentional hold.
    internal void StoreCharacterBody(Slot slot,Frame frame)
    {
        if(!slot.Pending)return;
        if(slot.Emotion=="E00" && frame.Art<0 && frame.Body==frame && !frame.IsSample && frame.Walkable &&
            (!seen.TryGetValue(frame.Fingerprint,out var first) ||
                first.Motion.Id==slot.Motion.Id && first.Frame?.VerifiedBody==true))
            frame.VerifiedBody=true;
        Store(slot,frame);
    }

    public void Store(Slot slot, Frame frame)
    {
        if (!slot.Pending) return;
        if (seen.TryGetValue(frame.Fingerprint, out var original))
        {
            slot.Duplicate = original.Code;
            // Preserve timing and Art on an audited authentic frame. Keep
            // Duplicate for gallery accounting and the original fallback path.
            slot.Frame = frame.VerifiedBody ? frame : original.Frame;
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

    public void ReopenFailures(bool retryWalk)
    {
        foreach (var slot in Groups.SelectMany(g => g))
        {
            if (slot.Error == null) continue;
            slot.Error = null;
            Failed--;
        }
        if (!retryWalk) return;
        var walk = WalkSlots.ToArray();
        var names = new HashSet<string>();
        foreach (var slot in walk)
        {
            if (slot.Frame is not { } f || f.Walkable && names.Add(f.Fingerprint)) continue;
            slot.Frame = null;
            slot.Duplicate = null;
        }
        seen.Clear();
        Loaded = 0;
        Bounds = Rect.Empty;
        foreach (var slot in Groups.SelectMany(g => g))
        {
            if (slot.Frame is not { } good) continue;
            slot.Frame = null;
            slot.Duplicate = null;
            Store(slot, good);
        }
    }

    private int displayed = -1;
    public void Display(int motion)
    {
        if (displayed == motion) return;
        if (displayed >= 0)
            foreach (var slot in Groups[displayed]) slot.Frame?.ReleaseImage();
        displayed = motion;
    }

    public void Clear()
    {
        Display(-1);
        foreach (var group in Groups)
            foreach (var slot in group) slot.Reset();
        seen.Clear();
        Loaded = Failed = 0;
        Bounds = Rect.Empty;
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

// Fixed-size per-walker cache. Only admit a compact frame on a second
// presentation, never for a long single pose or a viewer thumbnail.
internal sealed class WalkImageCache
{
    private readonly Frame?[] recent=new Frame?[16];
    private readonly Frame?[] hot=new Frame?[6];
    private Frame? current;
    private int cursor;
    internal int Count { get; private set; }

    public BitmapSource Show(Frame frame)
    {
        if(current!=frame)
        {
            current=frame;
            if(frame.StoredBytes!=0)
            {
                if(frame.KeptForWalk || Array.IndexOf(recent,frame)>=0)
                {
                    int pos=Array.IndexOf(hot,frame);
                    if(pos<0)
                    {
                        if(Count==hot.Length) Drop(--Count);
                        pos=Count++;
                        frame.KeptForWalk=true;
                    }
                    for(int i=pos;i>0;i--)hot[i]=hot[i-1];
                    hot[0]=frame;
                }
                else
                {
                    recent[cursor]=frame;
                    cursor=(cursor+1)%recent.Length;
                }
            }
        }
        return frame.Image;
    }

    private void Drop(int i)
    {
        var frame=hot[i]!;
        hot[i]=null;
        frame.KeptForWalk=false;
        frame.ReleaseImage();
    }

    public void Clear()
    {
        while(Count>0) Drop(--Count);
        current=null;
        cursor=0;
        Array.Clear(recent);
    }
}
