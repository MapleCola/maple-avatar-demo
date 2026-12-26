using System;
using System.Buffers;
using System.Buffers.Binary;
using System.IO;
using System.IO.Compression;
#if !PET_MAC
using System.Windows.Media;
using System.Windows.Media.Imaging;
#endif

namespace Avatar;

// Memory only. Neither a character sheet nor an animation can be an icon.
// Native decoders return tightly packed Pbgra32. Use one placement rule so
// an odd width or height always leaves the spare pixel on the right/bottom.
internal static class IconTile
{
    internal const int MaxBytes=128*1024, MaxSide=128;
    internal const int BufferSize=MaxSide*MaxSide*4;
    private static LoadError Invalid()=>new("아이콘 이미지 형식 오류");

    internal static Frame Decode(byte[] png)
    {
        try
        {
            if(png==null || png.Length is <57 or >MaxBytes)throw Invalid();
            var (width,height)=Validate(png);
            var pool=ArrayPool<byte>.Shared;
            var pixels=pool.Rent(BufferSize);
            var sheet=pool.Rent(300*300*4);
            try
            {
                pixels.AsSpan(0,width*height*4).Clear();
#if PET_MAC
                Mac.DecodeIcon(png,pixels);
#else
                using var input=new MemoryStream(png,false);
                var decoder=new PngBitmapDecoder(input,BitmapCreateOptions.IgnoreColorProfile,BitmapCacheOption.OnLoad);
                if(decoder.Frames.Count!=1)throw Invalid();
                BitmapSource image=decoder.Frames[0];
                if(image.PixelWidth!=width || image.PixelHeight!=height)throw Invalid();
                if(image.Format!=PixelFormats.Pbgra32)
                    image=new FormatConvertedBitmap(image,PixelFormats.Pbgra32,null,0);
                image.CopyPixels(pixels,width*4,0);
#endif
                sheet.AsSpan(0,300*300*4).Clear();
                int left=(300-width)/2,top=(300-height)/2;
                for(int row=0;row<height;row++)
                    pixels.AsSpan(row*width*4,width*4).CopyTo(sheet.AsSpan(((top+row)*300+left)*4));
                return Frame.FromIcon(sheet);
            }
            finally {pool.Return(pixels,true);pool.Return(sheet,true);}
        }
        catch(Exception e) when(e is not LoadError and not OutOfMemoryException)
        {
            throw Invalid();
        }
    }

    // Limit the input to ordinary non-interlaced 8-bit RGB/RGBA icon PNGs.
    // Check every chunk before ImageIO or WIC can tolerate damage, silently
    // select an APNG poster or inflate an unrelated metadata block.
    private static (int Width,int Height) Validate(byte[] png)
    {
        ReadOnlySpan<byte> data=png;
        if(!data.StartsWith((ReadOnlySpan<byte>)[137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82]) ||
            data[24]!=8 || data[25] is not (2 or 6) || data[26]!=0 || data[27]!=0 || data[28]!=0)
            throw Invalid();
        int width=BinaryPrimitives.ReadInt32BigEndian(data[16..]);
        int height=BinaryPrimitives.ReadInt32BigEndian(data[20..]);
        if(width is <1 or >MaxSide || height is <1 or >MaxSide)throw Invalid();
        using var compressed=new ImageData(data.Length);
        int metadata=0;
        bool inData=false;
        for(int start=8;start<=data.Length-12;)
        {
            int size=BinaryPrimitives.ReadInt32BigEndian(data[start..]);
            if(size<0 || size>data.Length-start-12)throw Invalid();
            var type=data.Slice(start+4,4);
            var bytes=data.Slice(start+8,size);
            uint crc=uint.MaxValue;
            foreach(byte b in data.Slice(start+4,4+size))
            {
                crc^=b;
                for(int i=0;i<8;i++)crc=(crc&1)!=0 ? (crc>>1)^0xedb88320u : crc>>1;
            }
            if(~crc!=BinaryPrimitives.ReadUInt32BigEndian(data[(start+8+size)..]))throw Invalid();
            int previous=start;
            start+=size+12;
            if(previous==8)continue; // The IHDR fields were checked above.
            if(type.SequenceEqual("IDAT"u8))
            {
                inData=true;
                compressed.Write(bytes);
            }
            else if(type.SequenceEqual("IEND"u8))
            {
                if(size!=0 || start!=data.Length || compressed.Length<6)throw Invalid();
                CheckRows(compressed,height,1+width*(data[25]==6 ? 4:3));
                return (width,height);
            }
            else
            {
                int bit=type.SequenceEqual("sRGB"u8) && size==1 && bytes[0]<=3 ? 1 :
                    type.SequenceEqual("gAMA"u8) && size==4 && BinaryPrimitives.ReadUInt32BigEndian(bytes)>0 ? 2 :
                    type.SequenceEqual("pHYs"u8) && size==9 && bytes[8]<=1 ? 4 :
                    type.SequenceEqual("cHRM"u8) && size==32 ? 8 : 0;
                if(inData || bit==0 || (metadata&bit)!=0)throw Invalid();
                metadata|=bit;
            }
        }
        throw Invalid();
    }

    // ZLibStream normally reads ahead and can consume a second stream into
    // its private buffer. Offer the last checksum byte separately so that
    // a completed first stream leaves any trailing data detectable.
    private sealed class ImageData(int capacity) : MemoryStream(capacity)
    {
        private int Limit(int count)=>(int)Math.Min(count,Math.Max(1,Length-Position-1));
        public override int Read(byte[] buffer,int offset,int count)=>base.Read(buffer,offset,Limit(count));
        public override int Read(Span<byte> buffer)=>base.Read(buffer[..Limit(buffer.Length)]);
    }

    // A well-formed envelope can still contain a truncated deflate stream.
    // Request exactly one filtered row at a time, then require the end.
    private static void CheckRows(MemoryStream compressed,int height,int stride)
    {
        compressed.Position=0;
        using var deflate=new ZLibStream(compressed,CompressionMode.Decompress);
        Span<byte> row=stackalloc byte[stride];
        uint a=1,b=0;
        for(int y=0;y<height;y++)
        {
            deflate.ReadExactly(row);
            if(row[0]>4)throw Invalid();
            foreach(byte value in row){a=(a+value)%65521;b=(b+a)%65521;}
        }
        uint checksum=BinaryPrimitives.ReadUInt32BigEndian(compressed.GetBuffer().AsSpan((int)compressed.Length-4));
        if(deflate.ReadByte()!=-1 || compressed.Position!=compressed.Length || checksum!=((b<<16)|a))throw Invalid();
    }
}
