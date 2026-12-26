using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Media;

namespace Avatar;

internal static partial class Checks
{
    private static void CheckEmojiTables()
    {
        // Synthetic two-layer glyph. Palette zero starts at its second BGRA record.
        byte[] data = Convert.FromHexString(
            "000100000002000000000000" +
            "434F4C52000000000000002C0000001C" +
            "4350414C000000000000004800000016" +
            "000000010000000E000000140002002500000002002800000029FFFF" +
            "00000001000100020000000E0001000000003862CC80");
        static WindowsEmoji.Layer[]? Read(byte[] source)
        {
            using var stream = new MemoryStream(source,false);
            return WindowsEmoji.Palette.Read(stream)?.Find(37,42);
        }
        var layers = Read(data);
        Check(layers is [{Glyph:40,Argb:0x80CC6238},{Glyph:41,Argb:WindowsEmoji.NavyInk}],
            "default palette preserves color channels, opacity, foreground and layer order");
        static double Linear(uint b)
        {
            double s=(b&255)/255.0;
            return s<=.04045 ? s/12.92 : Math.Pow((s+.055)/1.055,2.4);
        }
        uint ink=WindowsEmoji.NavyInk;
        double luminance=.2126*Linear(ink>>16) + .7152*Linear(ink>>8) + .0722*Linear(ink);
        Check((ink>>24)==255 && 1.05/(luminance+.05)>=7,
            "the monochrome emoji has strong contrast on a white thought balloon");
        Check(Enumerable.Range(0,data.Length).All(n=>Read(data[..n]) == null),
            "truncated color metadata leaves the monochrome fallback available");
        foreach (int offset in new[] { 20,24,44,48,52,58,62,64,66,72,80,84 })
        {
            byte[] broken = (byte[])data.Clone();
            broken[offset] = 0xFE;
            Check(Read(broken) == null,"reject invalid emoji table offsets, indices or versions");
        }
        var map = new Dictionary<int,ushort> { [0x1F60A]=37,[0xFFFD]=4,[0x25A1]=5 };
        Check(WindowsEmoji.Map(DeviceEmoji.Symbol(ThoughtFeeling.Joy),map,42,out var glyph) && glyph==37 &&
            !WindowsEmoji.Map("",map,42,out _) && !WindowsEmoji.Map("😊😊",map,42,out _) &&
            !WindowsEmoji.Map("🤨",map,42,out _), "an exact scalar mapping is required");
        foreach (ushort invalid in new ushort[] {0,4,5,42})
        {
            map[0x1F60A]=invalid;
            Check(!WindowsEmoji.Map("😊",map,42,out _),"no missing glyph, replacement box or out-of-range index");
        }
    }

    private static void CheckWindowsEmoji()
    {
        CheckEmojiTables();
        CheckFaceBalloons();
        DeviceEmoji.Clear();
        try
        {
            int loaded = WindowsEmoji.Initialize();
            var feelings = Enum.GetValues<ThoughtFeeling>().Where(f=>f!=ThoughtFeeling.None).ToArray();
            Check(feelings.Length == 8 && DeviceEmoji.Get(ThoughtFeeling.None) == null &&
                loaded == feelings.Count(f=>DeviceEmoji.Get(f)!=null), "register only available device emoji");
            var unique = new List<byte[]>();
            foreach (var f in feelings)
            {
                if (DeviceEmoji.Get(f) is not { } pixels) continue;
                bool visible = false, transparent = false, premultiplied = true;
                for (int i=0;i<pixels.Length;i+=4)
                {
                    int a = pixels[i+3];
                    visible |= a>32;
                    transparent |= a==0;
                    premultiplied &= pixels[i]<=a && pixels[i+1]<=a && pixels[i+2]<=a;
                }
                Check(pixels.Length == 6400 && visible && transparent && premultiplied &&
                    !unique.Any(other=>other.SequenceEqual(pixels)), $"distinct 40x40 Pbgra32 emoji for {f}");
                unique.Add(pixels);
            }
            if (new Typeface("Segoe UI Emoji").TryGetGlyphTypeface(out var face) && face.FontUri.IsFile &&
                !face.FontUri.IsUnc && face.FamilyNames.Values.Contains("Segoe UI Emoji", StringComparer.OrdinalIgnoreCase))
            {
                Check(loaded == feelings.Count(f=>WindowsEmoji.Map(DeviceEmoji.Symbol(f),face.CharacterToGlyphMap,
                    face.GlyphCount,out _)), "installed Segoe UI Emoji mappings produce visible tiles");
                var before = feelings.Select(DeviceEmoji.Get).ToArray();
                foreach (string symbol in new[]{"🎮","📺","💼","🍁","😴","🐉","💰","📋","🔄","↩️"})
                {
                    if (!WindowsEmoji.Map(symbol.TrimEnd('\uFE0F'),face.CharacterToGlyphMap,face.GlyphCount,out _)) continue;
                    var drawing = WindowsEmoji.MenuIcon(symbol);
                    Check(drawing is { IsFrozen:true, Width:>0, Height:>0 } &&
                        drawing==WindowsEmoji.MenuIcon(symbol), "available menu icons are cached as scalable vectors");
                }
                Check(WindowsEmoji.MenuIcon("😊")==null && feelings.Select(DeviceEmoji.Get).SequenceEqual(before),
                    "sleepy is a menu icon too, but the menu does not replace any thought or dream tile");
            }
        }
        finally { DeviceEmoji.Clear(); }
    }
}
