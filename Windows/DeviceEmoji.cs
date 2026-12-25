using System;

namespace Avatar;

// Both renderers supply their own operating system glyphs on the UI thread.
// They stay in memory for this session. No font or emoji bitmap is shipped.
internal static class DeviceEmoji
{
    internal const int Side = 40, Bytes = Side * Side * 4;
    private static readonly byte[]?[] tiles = new byte[]?[(int)ThoughtFeeling.Curious + 1];

    internal static string Symbol(ThoughtFeeling feeling) => feeling switch
    {
        ThoughtFeeling.Joy      => "😊",
        ThoughtFeeling.Wink     => "😉",
        ThoughtFeeling.Cheer    => "😆",
        ThoughtFeeling.Stern    => "😠",
        ThoughtFeeling.Surprise => "😮",
        ThoughtFeeling.Focus    => "🤔",
        ThoughtFeeling.Sleepy   => "😴",
        ThoughtFeeling.Curious  => "🤨",
        _ => ""
    };

    internal static byte[]? Get(ThoughtFeeling feeling) =>
        (uint)feeling < tiles.Length ? tiles[(int)feeling] : null;

    internal static bool Set(ThoughtFeeling feeling, ReadOnlySpan<byte> pixels)
    {
        if (Symbol(feeling).Length == 0 || pixels.Length != Bytes) return false;
        bool visible = false;
        for (int i = 0; i < pixels.Length; i += 4)
        {
            int a = pixels[i + 3];
            if (pixels[i] > a || pixels[i + 1] > a || pixels[i + 2] > a) return false;
            visible |= a != 0;
        }
        if (!visible) return false;
        tiles[(int)feeling] = pixels.ToArray();
        return true;
    }

    internal static void Clear() => Array.Clear(tiles);
}
