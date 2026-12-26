using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Avatar;

// Resolve only the installed emoji family. WPF's usual text fallback can silently
// substitute a square, which would suppress the character's own motion instead.
internal static class WindowsEmoji
{
    private const string Family = "Segoe UI Emoji";
    internal const uint NavyInk = 0xFF213357; // The inside of a thought balloon is white.
    internal readonly record struct Layer(ushort Glyph, uint Argb);

    // Keep the right-click artwork as vectors for mixed-DPI monitors. Opening
    // this menu never reads, replaces or rescales a thought or dream tile.
    private static readonly Lazy<Dictionary<string,DrawingImage>> menu = new(ReadMenu);
    internal static DrawingImage? MenuIcon(string symbol) => menu.Value.GetValueOrDefault(symbol);

    private static Dictionary<string,DrawingImage> ReadMenu()
    {
        var icons = new Dictionary<string,DrawingImage>();
        try
        {
            if (!new Typeface(Family).TryGetGlyphTypeface(out var font) || !font.FontUri.IsFile || font.FontUri.IsUnc ||
                !font.FamilyNames.Values.Contains(Family, StringComparer.OrdinalIgnoreCase)) return icons;
            Palette? palette = null;
            try
            {
                using var stream = font.GetFontStream();
                palette = Palette.Read(stream);
            }
            catch (Exception e) when (Unavailable(e)) { }
            foreach (var symbol in ActivityBubble.Main.Concat(ActivityBubble.Maple).Select(item=>item.Symbol)
                .Append(ActivityBubble.Tasks).Append(ActivityBubble.Release).Append(ActivityBubble.Back))
            {
                // U+FE0F requests emoji presentation of the back arrow. The
                // installed emoji face maps the preceding scalar to its glyph.
                var scalar = symbol.EndsWith('\uFE0F') ? symbol[..^1] : symbol;
                if (!Map(scalar,font.CharacterToGlyphMap,font.GlyphCount,out var glyph)) continue;
                var layers = palette?.Find(glyph,font.GlyphCount);
                var image = layers == null ? null : MenuDrawing(font,layers);
                image ??= MenuDrawing(font,[new(glyph,NavyInk)]);
                if (image != null) icons.Add(symbol,image);
            }
        }
        catch (Exception e) when (Unavailable(e)) { }
        return icons;
    }

    private static DrawingImage? MenuDrawing(GlyphTypeface font,Layer[] layers)
    {
        try
        {
            var picture = new DrawingGroup();
            using (var draw = picture.Open())
                foreach (var layer in layers)
                {
                    var shape = font.GetGlyphOutline(layer.Glyph,96,96);
                    if (shape.IsEmpty()) return null;
                    uint c = layer.Argb;
                    var color = Color.FromArgb((byte)(c>>24),(byte)(c>>16),(byte)(c>>8),(byte)c);
                    draw.DrawGeometry(new SolidColorBrush(color),null,shape);
                }
            var box=picture.Bounds;
            if (box.IsEmpty || box.Width<=0 || box.Height<=0 || !double.IsFinite(box.Width+box.Height)) return null;
            var image=new DrawingImage(picture);
            image.Freeze();
            return image;
        }
        catch (Exception e) when (Unavailable(e)) { return null; }
    }

    internal static int Initialize()
    {
        int count = 0;
        try
        {
            if (!new Typeface(Family).TryGetGlyphTypeface(out var font) || !font.FontUri.IsFile || font.FontUri.IsUnc ||
                !font.FamilyNames.Values.Contains(Family, StringComparer.OrdinalIgnoreCase)) return 0;
            Palette? palette = null;
            try
            {
                using var stream = font.GetFontStream();
                palette = Palette.Read(stream);
            }
            catch (Exception e) when (Unavailable(e)) { } // Monochrome outlines still work.

            for (int i=1;i<DeviceEmoji.Count;i++)
            {
                var feeling=(ThoughtFeeling)i;
                var scalar=DeviceEmoji.Symbol(feeling).TrimEnd('\uFE0F');
                if (!Map(scalar,font.CharacterToGlyphMap,font.GlyphCount,out var glyph)) continue;
                var layers = palette?.Find(glyph,font.GlyphCount);
                // Preserve the existing diagnostic count of emotion glyphs.
                if ((layers != null && Paint(font,layers,feeling) || Paint(font,[new(glyph,NavyInk)],feeling)) &&
                    !DeviceEmoji.IsHand(feeling))
                    count++;
            }
        }
        catch (Exception e) when (Unavailable(e)) { } // A font is optional, including at startup.
        return count;
    }

    private static bool Unavailable(Exception e) => e is IOException or FormatException or ArgumentException or
        NotSupportedException or InvalidOperationException or UnauthorizedAccessException or OverflowException or
        System.Security.SecurityException or System.Runtime.InteropServices.COMException;

    internal static bool Map(string text, IDictionary<int,ushort> map,int glyphCount,out ushort glyph)
    {
        glyph = 0;
        return text.Length != 0 && Rune.TryGetRuneAt(text,0,out var rune) && text.Length == rune.Utf16SequenceLength &&
            map.TryGetValue(rune.Value,out glyph) && glyph > 0 && glyph < glyphCount &&
            (!map.TryGetValue(0xFFFD,out var missing) || glyph != missing) &&
            (!map.TryGetValue(0x25A1,out var square) || glyph != square);
    }

    // Let WPF interpret and rasterize the outlines, retaining their shared
    // baseline and fitting the visible union rather than the font's advance.
    private static bool Paint(GlyphTypeface font,Layer[] layers,ThoughtFeeling feeling)
    {
        try
        {
            var picture = new DrawingGroup();
            using (var draw = picture.Open())
                foreach (var layer in layers)
                {
                    var shape = font.GetGlyphOutline(layer.Glyph,96,96);
                    if (shape.IsEmpty()) return false;
                    uint c = layer.Argb;
                    var brush = new SolidColorBrush(Color.FromArgb((byte)(c>>24),(byte)(c>>16),(byte)(c>>8),(byte)c));
                    draw.DrawGeometry(brush,null,shape);
                }
            var box = picture.Bounds;
            if (box.IsEmpty || box.Width<=0 || box.Height<=0 || !double.IsFinite(box.Width+box.Height)) return false;
            const int side = DeviceEmoji.Side;
            double scale = (side-4)/Math.Max(box.Width,box.Height);
            var visual = new DrawingVisual();
            using (var draw = visual.RenderOpen())
            {
                draw.PushTransform(new MatrixTransform(scale,0,0,scale,
                    (side-box.Width*scale)/2-box.X*scale,(side-box.Height*scale)/2-box.Y*scale));
                draw.DrawDrawing(picture);
                draw.Pop();
            }
            var target = new RenderTargetBitmap(side,side,96,96,PixelFormats.Pbgra32);
            target.Render(visual);
            byte[] pixels = new byte[DeviceEmoji.Bytes];
            target.CopyPixels(pixels,side*4,0);
            return DeviceEmoji.Set(feeling,pixels);
        }
        catch (Exception e) when (Unavailable(e)) { return false; }
    }

    // WPF exposes the glyph outlines but does not automatically paint their
    // OpenType color layers. Read only the bounded COLR v0 records and default
    // CPAL colors. Unsupported formats or incomplete records use NavyInk.
    internal sealed class Palette
    {
        private readonly byte[] colr, cpal;
        private Palette(byte[] layers,byte[] colors) => (colr,cpal)=(layers,colors);

        private static int U16(ReadOnlySpan<byte> b,int i) => BinaryPrimitives.ReadUInt16BigEndian(b[i..]);
        private static uint U32(ReadOnlySpan<byte> b,int i) => BinaryPrimitives.ReadUInt32BigEndian(b[i..]);

        internal static Palette? Read(Stream stream)
        {
            if (!stream.CanSeek || stream.Length < 12) return null;
            stream.Position=0;
            Span<byte> head=stackalloc byte[12];
            stream.ReadExactly(head);
            int tables=U16(head,4);
            if (U32(head,0) is not (0x00010000 or 0x4F54544F) || tables is <1 or >256 ||
                stream.Length < 12+16*tables) return null;
            byte[] directory=new byte[16*tables];
            stream.ReadExactly(directory);
            byte[]? Table(ReadOnlySpan<byte> tag)
            {
                for (int i=0;i<directory.Length;i+=16)
                {
                    if (!directory.AsSpan(i,4).SequenceEqual(tag)) continue;
                    uint offset=U32(directory,i+8), size=U32(directory,i+12);
                    if (size is <14 or >2_097_152 || offset < 12+directory.Length ||
                        (long)offset+size>stream.Length) return null;
                    stream.Position=offset;
                    byte[] data=new byte[size];
                    stream.ReadExactly(data);
                    return U16(data,0)<=1 ? data : null;
                }
                return null;
            }
            return Table("COLR"u8) is { } layers && Table("CPAL"u8) is { } colors ?
                new Palette(layers,colors) : null;
        }

        internal Layer[]? Find(ushort glyph,int glyphCount)
        {
            int bases=U16(colr,2), total=U16(colr,12);
            uint start=U32(colr,4), layers=U32(colr,8), colors=U32(cpal,8);
            int entries=U16(cpal,2), palettes=U16(cpal,4), records=U16(cpal,6), first=U16(cpal,12);
            if (start<14 || layers<14 || start+6L*bases>colr.Length || layers+4L*total>colr.Length ||
                palettes==0 || colors<12+2*palettes || colors+4L*records>cpal.Length || first+entries>records)
                return null;
            // BaseGlyphRecords are sorted by glyph id.
            int low=0, high=bases-1;
            while (low<=high)
            {
                int mid=(low+high)/2, at=(int)start+6*mid;
                int id=U16(colr,at);
                if (glyph<id) {high=mid-1;continue;}
                if (glyph>id) {low=mid+1;continue;}
                int index=U16(colr,at+2), count=U16(colr,at+4);
                if (count is <1 or >256 || index+count>total) return null;
                var result=new Layer[count];
                for (int i=0;i<count;i++)
                {
                    int pos=(int)layers+4*(index+i);
                    int part=U16(colr,pos), color=U16(colr,pos+2);
                    if (part<=0 || part>=glyphCount || color!=0xFFFF && color>=entries) return null;
                    // CPAL stores straight BGRA. The Pbgra32 render target premultiplies it once.
                    result[i]=new((ushort)part,color==0xFFFF ? NavyInk :
                        BinaryPrimitives.ReadUInt32LittleEndian(cpal.AsSpan((int)colors+4*(first+color))));
                }
                return result;
            }
            return null;
        }
    }
}
